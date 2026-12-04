using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(MeshRenderer))]
public sealed class GroundFogWake : MonoBehaviour
{
    private const float UpdatesPerSecond = 10f;
    private const float RecoverySeconds = 1.4f;
    private static readonly int WakeMap = Shader.PropertyToID("_WakeMap");
    private static readonly int WakeActive = Shader.PropertyToID("_WakeActive");
    private static readonly int WakeMapping = Shader.PropertyToID("_WakeMapping");
    private static readonly int PlayerWake = Shader.PropertyToID("_PlayerWake");
    private static readonly int PlayerHalfHeight = Shader.PropertyToID("_PlayerWakeHalfHeight");
    private const float CellSize = 0.45f;
    private static readonly List<Transform> Enemies = new(256);
    private static readonly List<Vector3> LivePositions = new(256);
    private static int snapshotTick = -1;

    private MeshRenderer bank;
    private MaterialPropertyBlock properties;
    private Texture2D wakeMap;
    private byte[] field;
    private byte[] scrollBuffer;
    private Vector2Int windowOrigin;
    private Vector4 mapping;
    private Vector4 playerWake;
    private float playerHalfHeight;
    private Transform trackedPlayer;
    private CapsuleCollider playerCapsule;
    private int lastTick = -1;
    private bool hasWake;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSnapshot()
    {
        snapshotTick = -1;
        Enemies.Clear();
        LivePositions.Clear();
    }

    private void Awake()
    {
        bank = GetComponent<MeshRenderer>();
        properties = new MaterialPropertyBlock();
    }

    private void LateUpdate()
    {
        Transform player = PlayerMovement.PlayerTransform;
        if (player != trackedPlayer)
        {
            trackedPlayer = player;
            playerCapsule = player != null ? player.GetComponent<CapsuleCollider>() : null;
        }
        Vector4 contact = Vector4.zero;
        float halfHeight = 0f;
        if (player != null && player.gameObject.activeInHierarchy)
        {
            Bounds body = playerCapsule != null && playerCapsule.enabled
                ? playerCapsule.bounds : new Bounds(player.position, new Vector3(1f, 2f, 1f));
            float radius = Mathf.Max(2.1f, body.extents.x * 3.5f);
            float reach = radius * 1.4f + body.extents.y;
            if (bank.bounds.SqrDistance(body.center) < reach * reach)
            {
                contact = new Vector4(body.center.x, body.center.y, body.center.z, radius);
                halfHeight = body.extents.y;
            }
        }
        if (contact != playerWake || halfHeight != playerHalfHeight)
        {
            playerWake = contact;
            playerHalfHeight = halfHeight;
            BindWake();
        }

        int tick = Mathf.FloorToInt(Time.time * UpdatesPerSecond);
        if (tick == lastTick || !bank.isVisible)
            return;

        int elapsed = lastTick < 0 ? 1 : Mathf.Max(1, tick - lastTick);
        lastTick = tick;
        if (snapshotTick != tick)
        {
            snapshotTick = tick;
            LivePositions.Clear();
            EnemyRegistry.CollectActive(Enemies);
            foreach (Transform enemy in Enemies)
                if (enemy.gameObject.activeInHierarchy && enemy.TryGetComponent(out EnemyHealth health) && health.CurrentHealth > 0)
                    LivePositions.Add(enemy.position);
            Enemies.Clear();
        }

        bool occupied = false;
        if (hasWake)
        {
            int fade = Mathf.CeilToInt(255f * elapsed / (UpdatesPerSecond * RecoverySeconds));
            for (int i = 0; i < field.Length; i += 2)
            {
                int previous = field[i];
                if (previous == 0) continue;
                int remaining = Mathf.Max(0, previous - fade);
                field[i + 1] = (byte)((field[i + 1] * remaining + previous / 2) / previous);
                field[i] = (byte)remaining;
                occupied |= remaining != 0;
            }
        }

        Matrix4x4 worldToBank = transform.worldToLocalMatrix;
        Vector3 scale = transform.lossyScale;
        Vector3 size = new(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        if (Mathf.Min(size.x, Mathf.Min(size.y, size.z)) > 0.001f)
        {
            Vector3 mapCenter = player != null ? worldToBank.MultiplyPoint3x4(player.position) : Vector3.zero;
            UpdateWindow(size, mapCenter);
            if (player != null && player.gameObject.activeInHierarchy)
                occupied |= Stamp(mapCenter, size, 2.1f);
            foreach (Vector3 position in LivePositions)
                occupied |= Stamp(worldToBank.MultiplyPoint3x4(position), size, 1.05f);
        }

        if (occupied)
        {
            wakeMap.SetPixelData(field, 0);
            wakeMap.Apply(false, false);
        }
        if (occupied != hasWake)
        {
            hasWake = occupied;
            BindWake();
        }
    }

    // A large bank keeps a local window around the observer. Integer shifts preserve trails in world space.
    private void UpdateWindow(Vector3 size, Vector3 center)
    {
        int width = Mathf.Clamp(Mathf.CeilToInt(size.x / CellSize), 8, 96);
        int height = Mathf.Clamp(Mathf.CeilToInt(size.z / CellSize), 8, 96);
        float xCells = size.x / CellSize;
        float zCells = size.z / CellSize;
        Vector2Int next = new(
            Mathf.RoundToInt(Mathf.Clamp((center.x + 0.5f) * xCells - width * 0.5f, 0f, Mathf.Max(0f, xCells - width))),
            Mathf.RoundToInt(Mathf.Clamp((center.z + 0.5f) * zCells - height * 0.5f, 0f, Mathf.Max(0f, zCells - height))));
        if (wakeMap == null || wakeMap.width != width || wakeMap.height != height)
        {
            if (wakeMap != null) Destroy(wakeMap);
            // R stores strength, G stores strength-weighted height so filtering keeps the trail at body level.
            wakeMap = new Texture2D(width, height, TextureFormat.RG16, false, true)
            {
                name = "Ground fog wake", filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.DontSave
            };
            field = new byte[2 * width * height];
            scrollBuffer = new byte[field.Length];
        }
        else if (hasWake && next != windowOrigin)
        {
            Vector2Int shift = next - windowOrigin;
            int left = Mathf.Max(0, -shift.x);
            int right = Mathf.Min(width, width - shift.x);
            System.Array.Clear(scrollBuffer, 0, scrollBuffer.Length);
            if (right > left)
                for (int z = Mathf.Max(0, -shift.y); z < Mathf.Min(height, height - shift.y); ++z)
                    System.Array.Copy(field, 2 * ((z + shift.y) * width + left + shift.x), scrollBuffer, 2 * (z * width + left), 2 * (right - left));
            (field, scrollBuffer) = (scrollBuffer, field);
        }
        windowOrigin = next;
        Vector4 nextMapping = new(xCells / width, zCells / height, (0.5f * xCells - next.x) / width, (0.5f * zCells - next.y) / height);
        if (nextMapping != mapping)
        {
            mapping = nextMapping;
            if (hasWake) BindWake();
        }
    }

    // Paint only texels within the actor's world-space radius on this bank.
    private bool Stamp(Vector3 local, Vector3 size, float radius)
    {
        float dy = Mathf.Max(0f, Mathf.Abs(local.y) - 0.5f) * size.y;
        float radiusSq = radius * radius - dy * dy;
        if (radiusSq <= 0f || Mathf.Abs(local.x) > 0.5f + radius / size.x || Mathf.Abs(local.z) > 0.5f + radius / size.z)
            return false;

        int width = wakeMap.width;
        int height = wakeMap.height;
        float dx = CellSize;
        float dz = CellSize;
        float cx = (local.x + 0.5f) * size.x / dx - windowOrigin.x - 0.5f;
        float cz = (local.z + 0.5f) * size.z / dz - windowOrigin.y - 0.5f;
        int xMin = Mathf.Max(0, Mathf.CeilToInt(cx - radius / dx));
        int xMax = Mathf.Min(width - 1, Mathf.FloorToInt(cx + radius / dx));
        int zMin = Mathf.Max(0, Mathf.CeilToInt(cz - radius / dz));
        int zMax = Mathf.Min(height - 1, Mathf.FloorToInt(cz + radius / dz));
        bool stamped = false;
        for (int z = zMin; z <= zMax; ++z)
        {
            float offsetZ = (z - cz) * dz;
            for (int x = xMin; x <= xMax; ++x)
            {
                float offsetX = (x - cx) * dx;
                float influence = 1f - (offsetX * offsetX + offsetZ * offsetZ + dy * dy) / (radius * radius);
                if (influence <= 0f) continue;
                int index = 2 * (z * width + x);
                int strength = Mathf.RoundToInt(255f * influence);
                if (strength >= field[index])
                {
                    field[index] = (byte)strength;
                    field[index + 1] = (byte)Mathf.RoundToInt(Mathf.Clamp01(local.y + 0.5f) * strength);
                }
                stamped = true;
            }
        }
        return stamped;
    }

    private void BindWake()
    {
        bank.GetPropertyBlock(properties);
        properties.SetFloat(WakeActive, hasWake ? 1f : 0f);
        properties.SetVector(WakeMapping, mapping);
        properties.SetVector(PlayerWake, playerWake);
        properties.SetFloat(PlayerHalfHeight, playerHalfHeight);
        if (hasWake) properties.SetTexture(WakeMap, wakeMap);
        bank.SetPropertyBlock(properties);
    }

    private void OnDisable()
    {
        if (hasWake || playerWake.w > 0f)
        {
            hasWake = false;
            playerWake = Vector4.zero;
            playerHalfHeight = 0f;
            BindWake();
        }
        if (wakeMap != null) Destroy(wakeMap);
        wakeMap = null;
        field = null;
        scrollBuffer = null;
        lastTick = -1;
    }
}
