using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public class BossHealthBarHud : MonoBehaviour
{
    [SerializeField] private BossManager _bossManager;

    [Header("Authored UI")]
    [SerializeField] private GameObject _root;
    [SerializeField] private Image _fill;
    [SerializeField] private TextMeshProUGUI _nameText;

    [Header("Damage feedback")]
    [SerializeField, Min(0f)] private float _trailHoldSeconds = .4f;
    [SerializeField, Min(.01f)] private float _trailDrainRate = 7f;
    [SerializeField, Min(.01f)] private float _mainDrainRate = 10f;
    [SerializeField, Min(.01f)] private float _flashSeconds = .13f;
    [SerializeField] private Color _damageTrailColor = new(1f, .62f, .24f, 1f);
    [SerializeField] private Color _damageFlashColor = new(1f, .72f, .59f, 1f);

    private readonly List<BossRow> _rows = new(2);
    private readonly List<EnemyHealth> _visible = new(2);
    private Vector2 _firstPosition;
    private Vector3 _firstScale;
    private float _rowSpacing;

    private sealed class BossRow
    {
        public RectTransform Root;
        public Image Fill;
        public Image Trail;
        public TextMeshProUGUI Label;
        public EnemyHealth Boss;
        public Color RestingFillColor;
        public TextMeshProUGUI Value;
        public int TrueHealth;
        public int MaxHealth;
        public float Hold;
        public float Flash;
    }

    private void Awake()
    {
        if (_bossManager == null)
            _bossManager = FindAnyObjectByType<BossManager>();
        TryWireFromHierarchy();
    }

    private void OnEnable()
    {
        if (_bossManager == null)
            _bossManager = FindAnyObjectByType<BossManager>();
        if (_bossManager != null)
        {
            _bossManager.OnActiveBossesChanged += RefreshTargets;
            _bossManager.OnEndlessBossesChanged += RefreshTargets;
        }
        RefreshTargets();
    }

    private void OnDisable()
    {
        if (_bossManager != null)
        {
            _bossManager.OnActiveBossesChanged -= RefreshTargets;
            _bossManager.OnEndlessBossesChanged -= RefreshTargets;
        }
        foreach (BossRow row in _rows)
        {
            row.Boss = null;
            row.Root.gameObject.SetActive(false);
        }
    }

    private void Update()
    {
        bool missingTarget = false;
        float dt = GameplayPause.IsUiPaused ? 0f : Time.unscaledDeltaTime;
        foreach (BossRow row in _rows)
        {
            if (!row.Root.gameObject.activeSelf) continue;
            if (!IsAlive(row.Boss)) missingTarget = true;
            else TickRow(row, dt);
        }
        if (missingTarget) RefreshTargets();
    }

    private bool TryWireFromHierarchy()
    {
        if (_root == null)
            _root = transform.Find("BossHealthBar")?.gameObject;
        if (_root == null)
            return false;
        if (_nameText == null)
            _nameText = HudUiWire.FindTmp(_root.transform, "BossName");
        if (_fill == null)
            _fill = FindFill(_root.transform);
        return _fill != null && _nameText != null;
    }

    private static Image FindFill(Transform root) => root.Find("Bar/HealthFill/Fill")?.GetComponent<Image>();

#if UNITY_EDITOR
    public void AuthorUi()
    {
        if (Application.isPlaying)
            throw new System.InvalidOperationException("Author boss UI outside Play Mode.");
        if (TryWireFromHierarchy())
            return;
        if (_root != null)
            throw new System.InvalidOperationException("The existing boss health hierarchy is incomplete; repair its references before authoring.");
        BuildUi();
    }

    private void BuildUi()
    {
        _root = new GameObject("BossHealthBar", typeof(RectTransform));
        _root.transform.SetParent(transform, false);
        var rootRt = _root.GetComponent<RectTransform>();
        rootRt.anchorMin = new Vector2(0.5f, 1f);
        rootRt.anchorMax = new Vector2(0.5f, 1f);
        rootRt.pivot = new Vector2(0.5f, 1f);
        rootRt.anchoredPosition = new Vector2(0f, -24f);
        rootRt.sizeDelta = new Vector2(1152f, 56f);

        _nameText = HudUiFactory.CreateLabel(_root.transform, "BossName", "BOSS", 18f, TextAlignmentOptions.Center);
        var nameRt = _nameText.GetComponent<RectTransform>();
        nameRt.anchorMin = new Vector2(0f, 1f);
        nameRt.anchorMax = new Vector2(1f, 1f);
        nameRt.pivot = new Vector2(0.5f, 1f);
        nameRt.anchoredPosition = Vector2.zero;
        nameRt.sizeDelta = new Vector2(0f, 22f);
        _nameText.fontStyle = FontStyles.Bold;
        _nameText.color = new Color(1f, 0.4f, 0.35f, 1f);

        var barRoot = new GameObject("Bar", typeof(RectTransform));
        barRoot.transform.SetParent(_root.transform, false);
        var barRt = barRoot.GetComponent<RectTransform>();
        barRt.anchorMin = new Vector2(0.5f, 0f);
        barRt.anchorMax = new Vector2(0.5f, 0f);
        barRt.pivot = new Vector2(0.5f, 0f);
        barRt.anchoredPosition = new Vector2(0f, 4f);
        barRt.sizeDelta = new Vector2(1152f, 28f);

        (_, _fill) = HudUiFactory.CreateHorizontalBar(barRoot.transform, "HealthFill", new Vector2(1152f, 28f), new Color(0.85f, 0.2f, 0.18f, 1f));
        _root.SetActive(false);
    }
#endif

    private void RefreshTargets()
    {
        if (!TryWireFromHierarchy()) return;
        _visible.Clear();
        if (_bossManager != null)
        {
            CollectAlive(_bossManager.ActiveBosses);
            CollectAlive(_bossManager.EndlessBosses);
        }

        while (_rows.Count < _visible.Count)
            AddRow();

        // Keep a surviving boss on its existing row so a death or respawn
        // doesn't reset the other boss's hit animation.
        foreach (BossRow row in _rows)
        {
            if (row.Boss != null && _visible.Contains(row.Boss)) continue;
            row.Boss = null;
            row.Root.gameObject.SetActive(false);
        }

        for (int i = 0; i < _visible.Count; i++)
        {
            EnemyHealth boss = _visible[i];
            BossRow row = _rows.Find(candidate => candidate.Boss == boss);
            if (row == null)
            {
                row = _rows.Find(candidate => candidate.Boss == null);
                BindRow(row, boss);
            }
            row.Root.anchoredPosition = _firstPosition + Vector2.down * (_rowSpacing * i);
            row.Root.localScale = _firstScale * (_visible.Count > 1 ? .92f : 1f);
            row.Root.gameObject.SetActive(true);
        }
        if (_rows.Count == 0) _root.SetActive(false);
    }

    private void CollectAlive(IReadOnlyList<EnemyHealth> bosses)
    {
        foreach (EnemyHealth boss in bosses)
            if (IsAlive(boss) && !_visible.Contains(boss)) _visible.Add(boss);
    }

    private void AddRow()
    {
        bool first = _rows.Count == 0;
        GameObject rowRoot = first ? _root : Instantiate(_root, _root.transform.parent, false);
        rowRoot.name = first ? _root.name : $"BossHealthBar_Additional_{_rows.Count}";
        var rect = (RectTransform)rowRoot.transform;
        if (first)
        {
            _firstPosition = rect.anchoredPosition;
            _firstScale = rect.localScale;
            _rowSpacing = Mathf.Max(1f, rect.rect.height) + 6f;
        }
        Image fill = first ? _fill : FindFill(rowRoot.transform);
        TextMeshProUGUI label = first ? _nameText : HudUiWire.FindTmp(rowRoot.transform, "BossName");
        Image trail = fill.transform.parent.Find("DamageTrail")?.GetComponent<Image>();
        if (trail == null)
        {
            trail = Instantiate(fill, fill.transform.parent, false);
            trail.name = "DamageTrail";
            trail.transform.SetSiblingIndex(fill.transform.GetSiblingIndex());
        }
        trail.color = _damageTrailColor;
        trail.raycastTarget = false;
        TextMeshProUGUI value = EnsureBarDetails(fill);
        _rows.Add(new BossRow
        {
            Root = rect,
            Fill = fill,
            Trail = trail,
            Label = label,
            Value = value,
            RestingFillColor = first ? _fill.color : _rows[0].RestingFillColor
        });
    }

    private static TextMeshProUGUI EnsureBarDetails(Image fill)
    {
        Transform track = fill.transform.parent;
        TextMeshProUGUI existing = HudUiWire.FindTmp(track, "BossHealthValue");
        if (existing != null) return existing;

        // Small translucent divisions behind the numbers, noninteractive.
        for (int i = 1; i < 4; i++)
        {
            var line = new GameObject($"Division_{i}", typeof(RectTransform), typeof(Image));
            line.transform.SetParent(track, false);
            var rect = (RectTransform)line.transform;
            float x = i * .25f;
            rect.anchorMin = new Vector2(x, 0f);
            rect.anchorMax = new Vector2(x, 1f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = new Vector2(2f, 0f);
            var image = line.GetComponent<Image>();
            image.color = new Color(.065f, .033f, .028f, .5f);
            image.raycastTarget = false;
        }

        TextMeshProUGUI value = HudUiFactory.CreateLabel(track, "BossHealthValue", "", 17f, TextAlignmentOptions.Center);
        value.rectTransform.anchorMin = Vector2.zero;
        value.rectTransform.anchorMax = Vector2.one;
        value.rectTransform.offsetMin = Vector2.zero;
        value.rectTransform.offsetMax = Vector2.zero;
        value.fontStyle = FontStyles.Bold;
        value.color = Color.white;
        value.raycastTarget = false;
        var outline = value.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(.06f, .025f, .02f, 1f);
        outline.effectDistance = new Vector2(1f, -1f);
        return value;
    }

    private static void BindRow(BossRow row, EnemyHealth boss)
    {
        row.Boss = boss;
        row.Label.text = boss.GetComponent<GigaWormBehavior>() != null ? "The Stalker"
            : boss.GetComponent<DestroyerBehavior>() != null ? "The Destroyer"
            : boss.gameObject.name.Replace("(Clone)", string.Empty).Trim();
        row.TrueHealth = boss.CurrentHealth;
        row.MaxHealth = boss.MaxHealth;
        row.Value.text = $"{row.TrueHealth} / {row.MaxHealth}";
        row.Fill.fillAmount = row.Trail.fillAmount = Fraction(boss);
        row.Fill.color = row.RestingFillColor;
        row.Hold = row.Flash = 0f;
    }

    private void TickRow(BossRow row, float dt)
    {
        int current = row.Boss.CurrentHealth;
        int max = row.Boss.MaxHealth;
        float hp = Fraction(row.Boss);
        if (current != row.TrueHealth || max != row.MaxHealth)
        {
            if (hp < (float)row.TrueHealth / Mathf.Max(1, row.MaxHealth))
            {
                row.Hold = _trailHoldSeconds;
                row.Flash = _flashSeconds;
            }
            else
            {
                // Heal back to the actual value; never leave a stale damage chunk.
                row.Trail.fillAmount = hp;
                row.Hold = row.Flash = 0f;
            }
            row.TrueHealth = current;
            row.MaxHealth = max;
            row.Value.text = $"{current} / {max}";
        }

        row.Fill.fillAmount = EaseTo(row.Fill.fillAmount, hp, _mainDrainRate, dt);
        if (row.Hold > 0f) row.Hold = Mathf.Max(0f, row.Hold - dt);
        else row.Trail.fillAmount = Mathf.Max(row.Fill.fillAmount, EaseTo(row.Trail.fillAmount, hp, _trailDrainRate, dt));

        row.Fill.color = Color.Lerp(row.RestingFillColor, _damageFlashColor,
            Mathf.Clamp01(row.Flash / Mathf.Max(.01f, _flashSeconds)) * .75f);
        row.Flash = Mathf.Max(0f, row.Flash - dt);
    }

    private static float EaseTo(float from, float to, float rate, float dt)
    {
        float value = Mathf.Lerp(from, to, 1f - Mathf.Exp(-rate * dt));
        return Mathf.Abs(value - to) < .001f ? to : value;
    }

    private static bool IsAlive(EnemyHealth health) => health != null && health.CurrentHealth > 0;
    private static float Fraction(EnemyHealth health) => Mathf.Clamp01((float)health.CurrentHealth / Mathf.Max(1, health.MaxHealth));
}
