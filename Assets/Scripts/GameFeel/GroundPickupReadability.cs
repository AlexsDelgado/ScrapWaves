using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class GroundPickupReadability
{
    public const int ProductionStyle = 6;
    public static readonly Color MaterialAccent = new(.24f, .7f, 1f);

    private const string ResourcePath = "VFX/";
    private static readonly Dictionary<(Material, int, Color), Material> Surfaces = new();
    private static readonly Dictionary<(bool, Color), Material> Auras = new();
    private static Shader _surfaceShader, _auraShader;
    private static Mesh _quad;

    private readonly Transform _owner;
    private readonly Dictionary<Transform, (Renderer renderer, Material[] originals)[]> _visuals = new();
    private (Renderer renderer, Material[] originals)[] _slots;
    private Transform _visual;
    private MeshRenderer _aura;
    private Color _accent;
    private bool _powerup;
    private int _style = ProductionStyle;
    private bool _hasGround, _inRange;
    private Vector3 _groundPoint, _groundNormal, _anchorPosition;
    private float _size;

    public GroundPickupReadability(Transform owner) => _owner = owner;

    public static Color PowerupAccent(TemporaryPowerupType type) => type switch
    {
        TemporaryPowerupType.ExtraDamage => new Color(1f, .32f, .12f),
        TemporaryPowerupType.ExtraSpeed => new Color(.3f, .7f, 1f),
        TemporaryPowerupType.ExtraScavenging => new Color(.45f, 1f, .2f),
        TemporaryPowerupType.Invulnerability => new Color(.8f, .6f, 1f),
        TemporaryPowerupType.FullHeal => new Color(.18f, 1f, .52f),
        TemporaryPowerupType.Nuke => new Color(1f, .42f, .12f),
        _ => Color.white
    };

    public void Bind(Transform visual, Color accent, bool powerup)
    {
        _hasGround = _inRange = false;
        HideAura();
        if (_visual == visual && _accent == accent && _powerup == powerup) return;
        _visual = visual;
        _accent = accent;
        _powerup = powerup;
        _slots = null;
        if (visual != null && !_visuals.TryGetValue(visual, out _slots))
        {
            var slots = new List<(Renderer, Material[])>();
            foreach (var renderer in visual.GetComponentsInChildren<Renderer>())
                if (renderer.enabled && renderer != _aura && (renderer is MeshRenderer or SkinnedMeshRenderer))
                    slots.Add((renderer, renderer.sharedMaterials));
            _slots = slots.ToArray();
            _visuals.Add(visual, _slots);
        }
        ApplySurfaces();
        if (_aura != null) _aura.sharedMaterial = AuraMaterial();
    }

    public void SetStyle(int style)
    {
        if (_style == style) return;
        _style = style;
        ApplySurfaces();
        if (!HasAura) HideAura();
    }

    public void SetGround(Vector3 position, RaycastHit hit)
    {
        _anchorPosition = position;
        _groundPoint = hit.point;
        _groundNormal = hit.normal;
        _hasGround = true;
        Measure();
    }

    public void UpdateAura(Vector3 position, bool inRange, LayerMask groundMask)
    {
        if (inRange) { _inRange = true; HideAura(); return; }
        if (!HasAura || _slots == null || _slots.Length == 0) return;

        if (_inRange && (_anchorPosition - position).sqrMagnitude > .01f)
        {
            _hasGround = Physics.Raycast(position + Vector3.up * .3f, Vector3.down, out var hit,
                1.8f, groundMask, QueryTriggerInteraction.Ignore);
            if (_hasGround) SetGround(position, hit);
        }
        _inRange = false;
        if (!_hasGround) return;

        if (_aura == null && !CreateAura()) return;
        var location = _groundPoint + _groundNormal * .018f;
        if (_aura.transform.position != location) _aura.transform.position = location;
        if (!_aura.enabled) _aura.enabled = true;
    }

    public void ResetGround() { _hasGround = _inRange = false; HideAura(); }

    public void HideAura()
    {
        if (_aura != null && _aura.enabled) _aura.enabled = false;
    }

    private bool HasAura => _style is 4 or 6 or 7;

    private void ApplySurfaces()
    {
        if (_slots == null) return;
        foreach (var (renderer, originals) in _slots)
        {
            if (renderer == null) continue;
            if (_style is 0 or 4)
            {
                renderer.sharedMaterials = originals;
                continue;
            }
            var materials = new Material[originals.Length];
            for (int i = 0; i < materials.Length; i++)
                materials[i] = originals[i] == null ? null : Surface(originals[i]);
            renderer.sharedMaterials = materials;
        }
    }

    private Material Surface(Material source)
    {
        var key = (source, _style, _accent);
        if (Surfaces.TryGetValue(key, out var mat)) return mat;
        if (_surfaceShader == null) _surfaceShader = Resources.Load<Shader>(ResourcePath + "PickupReadability");
        if (_surfaceShader == null) return source;
        mat = new Material(_surfaceShader) { hideFlags = HideFlags.HideAndDontSave, name = source.name + " (Pickup Readability)" };
        string texture = source.HasProperty("_BaseMap") ? "_BaseMap" : source.HasProperty("_MainTex") ? "_MainTex" : null;
        if (texture != null)
        {
            mat.SetTexture("_BaseMap", source.GetTexture(texture));
            mat.SetTextureScale("_BaseMap", source.GetTextureScale(texture));
            mat.SetTextureOffset("_BaseMap", source.GetTextureOffset(texture));
        }
        if (source.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", source.GetColor("_BaseColor"));
        else if (source.HasProperty("_Color")) mat.SetColor("_BaseColor", source.GetColor("_Color"));
        mat.SetColor("_Accent", _accent);
        mat.SetFloat("_Rim", _style == 1 || _style >= 5 ? 1.5f : 0f);
        mat.SetFloat("_Cel", _style is 2 or 7 ? 1f : 0f);
        mat.SetFloat("_Glow", _style is 3 or 5 ? .9f : 0f);
        Surfaces.Add(key, mat);
        return mat;
    }

    private Material AuraMaterial()
    {
        var key = (_powerup, _accent);
        if (Auras.TryGetValue(key, out var mat)) return mat;
        if (_auraShader == null) _auraShader = Resources.Load<Shader>(ResourcePath + "PickupAura");
        if (_auraShader == null) return null;
        mat = new Material(_auraShader) { hideFlags = HideFlags.HideAndDontSave, name = "Pickup Aura" };
        mat.SetColor("_Color", _accent);
        mat.SetFloat("_Intensity", _powerup ? 1.2f : .55f);
        Auras.Add(key, mat);
        return mat;
    }

    private bool CreateAura()
    {
        var material = AuraMaterial();
        if (material == null) return false;
        if (_quad == null)
        {
            _quad = new Mesh { name = "Pickup Aura Quad", hideFlags = HideFlags.HideAndDontSave };
            _quad.vertices = new[] { new Vector3(-.5f, -.5f), new Vector3(-.5f, .5f), new Vector3(.5f, .5f), new Vector3(.5f, -.5f) };
            _quad.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            _quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _quad.RecalculateBounds();
        }

        var aura = new GameObject("Ground Pickup Aura", typeof(MeshFilter), typeof(MeshRenderer));
        aura.transform.SetParent(_owner, false);
        aura.GetComponent<MeshFilter>().sharedMesh = _quad;
        _aura = aura.GetComponent<MeshRenderer>();
        _aura.shadowCastingMode = ShadowCastingMode.Off;
        _aura.receiveShadows = false;
        _aura.sharedMaterial = material;
        Place();
        return true;
    }

    private void Measure()
    {
        if (_slots == null || _slots.Length == 0) return;
        Bounds bounds = _slots[0].renderer.bounds;
        foreach (var (renderer, _) in _slots) bounds.Encapsulate(renderer.bounds);
        _size = Mathf.Clamp(Mathf.Max(bounds.size.x, bounds.size.z) * 2f, .75f, 2.5f);
        if (_aura != null) Place();
    }

    private void Place()
    {
        _aura.transform.SetPositionAndRotation(_groundPoint + _groundNormal * .018f,
            Quaternion.FromToRotation(Vector3.back, _groundNormal));
        _aura.transform.localScale = Vector3.one * (_size / Mathf.Max(.001f, Mathf.Abs(_owner.lossyScale.x)));
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache()
    {
        foreach (var material in Surfaces.Values) if (material != null) Object.Destroy(material);
        foreach (var material in Auras.Values) if (material != null) Object.Destroy(material);
        if (_quad != null) Object.Destroy(_quad);
        Surfaces.Clear();
        Auras.Clear();
        _quad = null;
        _surfaceShader = _auraShader = null;
    }
}
