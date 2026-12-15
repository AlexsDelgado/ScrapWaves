using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Shown only when a newly earned tier is claimed from the run summary.</summary>
public sealed class VictoryAdvancementUI : MonoBehaviour
{
    private static readonly Color Gold = new(.96f, .64f, .23f);
    private static readonly Color Earned = new(.62f, .76f, .49f);
    private static readonly Color Locked = new(.22f, .24f, .23f);
    private static Sprite _disk;
    private static Sprite _triangle;

    public void Present(int tier, Action continueToDestination)
    {
        // Cover other HUD canvases as well as the world behind the modal.
        Canvas modalCanvas = gameObject.AddComponent<Canvas>();
        modalCanvas.overrideSorting = true;
        modalCanvas.sortingOrder = short.MaxValue;
        gameObject.AddComponent<GraphicRaycaster>();

        Image veil = HudUiFactory.CreatePanel(transform, "Backdrop", Vector2.zero);
        veil.rectTransform.anchorMin = Vector2.zero;
        veil.rectTransform.anchorMax = Vector2.one;
        veil.rectTransform.offsetMin = veil.rectTransform.offsetMax = Vector2.zero;
        veil.color = Color.black;
        veil.raycastTarget = true;
        var panel = (RectTransform)new GameObject("Advancement track", typeof(RectTransform)).transform;
        panel.SetParent(transform, false);
        panel.anchorMin = panel.anchorMax = new Vector2(.5f, .5f);
        panel.sizeDelta = new Vector2(940, 395);
        panel.anchoredPosition = Vector2.zero;
        Label(panel, "SCRAPYARD ADVANCEMENT", 39, 130, 860, 66).color = Earned;
        Label(panel, $"TIER {tier} UNLOCKED", 24, 80, 850, 42).color = Gold;
        Image line = HudUiFactory.CreatePanel(panel, "Track", new Vector2(800f, 4f));
        line.color = Locked;
        line.rectTransform.anchoredPosition = new Vector2(0f, 14f);
        TextMeshProUGUI details = Label(panel, "", 21, -81, 860, 110);
        details.enableAutoSizing = true;
        details.fontSizeMin = 15f;
        details.fontSizeMax = 21f;
        details.name = "Advancement tooltip";
        details.gameObject.SetActive(false);
        int hoveredNode = 0;
        Image marker = HudUiFactory.CreatePanel(panel, "Current tier marker", new Vector2(19, 16));
        marker.sprite = _triangle != null ? _triangle : (_triangle = MakeSymbol(true));
        marker.rectTransform.anchoredPosition = new Vector2(Position(tier - 1), 58f);
        marker.color = Gold;
        var controls = new Button[VictoryTier.Max];
        Image unlocked = null;
        TextMeshProUGUI unlockedLabel = null;

        for (int i = 0; i < controls.Length; i++)
        {
            int node = i + 1;
            bool milestone = node == VictoryTier.StalkerEnrageTier || node == 6 || node == 9;
            float size = milestone ? 66f : 51f;
            Image plate = HudUiFactory.CreatePanel(panel, $"Tier {node}", new Vector2(size, size));
            plate.rectTransform.anchoredPosition = new Vector2(Position(node), 14);
            plate.sprite = _disk != null ? _disk : (_disk = MakeSymbol(false));
            plate.color = node < tier ? (milestone ? Gold : Earned) : Locked;
            plate.raycastTarget = true;
            Button button = plate.gameObject.AddComponent<Button>();
            button.targetGraphic = plate;
            button.transition = Selectable.Transition.ColorTint;
            ColorBlock colors = button.colors;
            colors.highlightedColor = colors.selectedColor = new Color(1f, 1f, .75f);
            button.colors = colors;
            controls[i] = button;
            TextMeshProUGUI number = Label(plate.transform, node < tier ? node.ToString() : "LOCK",
                node < tier ? 22 : 13, 0, size, size);
            if (node == tier) { unlocked = plate; unlockedLabel = number; }
            string detail = node <= tier ? VictoryTier.Describe(node, GameManager.Instance != null ? GameManager.Instance.AdvancementProfile : null)
                : $"Win {node - tier} more runs to unlock!";
            EventTrigger events = plate.gameObject.AddComponent<EventTrigger>();
            AddEvent(events, EventTriggerType.PointerEnter, () =>
            {
                hoveredNode = node;
                details.text = detail;
                details.gameObject.SetActive(true);
            });
            AddEvent(events, EventTriggerType.PointerExit, () =>
            {
                if (hoveredNode != node) return;
                hoveredNode = 0;
                details.gameObject.SetActive(false);
            });
        }

        Image buttonPlate = HudUiFactory.CreatePanel(panel, "Continue", new Vector2(260, 48));
        buttonPlate.rectTransform.anchoredPosition = new Vector2(0, -165);
        buttonPlate.color = new Color(.30f, .41f, .26f);
        buttonPlate.raycastTarget = true;
        Label(buttonPlate.transform, "CONTINUE", 22, 0, 260, 42);
        Button done = buttonPlate.gameObject.AddComponent<Button>();
        done.targetGraphic = buttonPlate;
        done.onClick.AddListener(() => { done.interactable = false; continueToDestination(); });
        for (int i = 0; i < controls.Length; i++)
            controls[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnLeft = i > 0 ? controls[i - 1] : null,
                selectOnRight = i + 1 < controls.Length ? controls[i + 1] : null,
                selectOnDown = done
            };
        done.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = controls[tier - 1] };
        EventSystem.current?.SetSelectedGameObject(done.gameObject);
        StartCoroutine(Reveal(marker.rectTransform, unlocked, unlockedLabel, tier));
    }

    private static float Position(int tier) => (tier - 5) * 100f;

    private static IEnumerator Reveal(RectTransform marker, Image plate, TMP_Text nodeLabel, int tier)
    {
        float elapsed = 0f;
        while (elapsed < .62f)
        {
            float t = Mathf.SmoothStep(0, 1, elapsed / .62f);
            marker.anchoredPosition = new Vector2(Mathf.Lerp(Position(tier - 1), Position(tier), t), 58f);
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        marker.anchoredPosition = new Vector2(Position(tier), 58f);
        nodeLabel.text = tier.ToString();
        nodeLabel.fontSize = 22f;
        var shards = new Image[6];
        for (int i = 0; i < shards.Length; i++)
        {
            shards[i] = HudUiFactory.CreatePanel(plate.transform.parent, "Lock fragment", new Vector2(5, 8));
            shards[i].rectTransform.localRotation = Quaternion.Euler(0, 0, 60f * i);
        }
        elapsed = 0f;
        while (elapsed < .26f)
        {
            float t = Mathf.Clamp01(elapsed / .26f);
            plate.color = Color.Lerp(Color.white, Gold, t);
            plate.rectTransform.localScale = Vector3.one * (1f + .20f * Mathf.Sin(t * Mathf.PI));
            for (int i = 0; i < shards.Length; i++)
            {
                float angle = i * Mathf.PI / 3f;
                shards[i].rectTransform.anchoredPosition = plate.rectTransform.anchoredPosition +
                    new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Mathf.Lerp(9f, 54f, t);
                shards[i].color = new Color(1f, .65f, .25f, 1f - t);
            }
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }
        plate.color = Gold;
        plate.rectTransform.localScale = Vector3.one;
        foreach (Image shard in shards) Destroy(shard.gameObject);
    }

    private static Sprite MakeSymbol(bool triangle)
    {
        const int size = 32;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 point = new((x + .5f) / size - .5f, (y + .5f) / size - .5f);
                bool fill = triangle ? Mathf.Abs(point.x) < (point.y + .5f) * .5f : point.sqrMagnitude < .24f;
                pixels[y * size + x] = new Color32(255, 255, 255, fill ? (byte)255 : (byte)0);
            }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        Sprite symbol = Sprite.Create(tex, new Rect(0, 0, size, size), Vector2.one * .5f);
        symbol.hideFlags = HideFlags.HideAndDontSave;
        return symbol;
    }

    private static TextMeshProUGUI Label(Transform parent, string text, float size, float y, float width, float height)
    {
        TextMeshProUGUI label = HudUiFactory.CreateLabel(parent, text, text, size, TextAlignmentOptions.Center);
        RectTransform rt = label.rectTransform;
        rt.anchorMin = rt.anchorMax = new Vector2(.5f, .5f);
        rt.sizeDelta = new Vector2(width, height);
        rt.anchoredPosition = new Vector2(0, y);
        return label;
    }

    private static void AddEvent(EventTrigger trigger, EventTriggerType type, Action action)
    {
        var entry = new EventTrigger.Entry { eventID = type };
        entry.callback.AddListener(_ => action());
        trigger.triggers.Add(entry);
    }
}
