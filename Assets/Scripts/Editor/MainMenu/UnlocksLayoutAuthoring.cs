using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public static class UnlocksLayoutAuthoring
{
    private const string ScenePath = "Assets/Scenes/TitleScreen.unity";
    private static readonly Color Ink = new(.105f, .132f, .128f);
    private static readonly Color Paper = new(.92f, .95f, .89f);
    private static readonly Color Orange = new(.95f, .42f, .13f);
    private static readonly Color Lime = new(.64f, .77f, .45f);

    [MenuItem("Tools/Scrap Waves/Author Unlocks Layout")]
    public static void Author()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Author Unlocks outside Play Mode.");

        Scene scene = SceneManager.GetSceneByPath(ScenePath);
        if (scene.IsValid() && scene.isLoaded && scene.isDirty)
            throw new InvalidOperationException("Save pending TitleScreen changes before authoring Unlocks.");
        if (!scene.IsValid() || !scene.isLoaded) scene = EditorSceneManager.OpenScene(ScenePath);
        var roots = scene.GetRootGameObjects();
        var menu = roots.SelectMany(root => root.GetComponentsInChildren<ObjectivesMenuUI>(true)).Single();
        var tutorial = roots.SelectMany(root => root.GetComponentsInChildren<TutorialMenuPresenter>(true)).Single();
        AuthorHeader(menu, tutorial);
        AuthorTrack(menu);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new InvalidOperationException("TitleScreen could not be saved.");
        Debug.Log("UNLOCKS_LAYOUT_AUTHORED");
    }

    private static void AuthorHeader(ObjectivesMenuUI menu, TutorialMenuPresenter tutorial)
    {
        var back = Read<Button>(menu, "_backButton");
        var header = (RectTransform)back.transform.parent;
        var help = Read<Button>(tutorial, "_info");
        var scrap = Read<TMP_Text>(menu, "_scrapText");
        var title = header.Find("Title").GetComponent<TMP_Text>();
        var stats = Read<Button>(menu, "_upgradesTabButton").GetComponentInChildren<TMP_Text>(true);
        stats.text = "Stats";
        var shop = Read<MetaUpgradeShopUI>(menu, "_metaUpgradeShop");
        var filters = Read<ScrollRect>(shop, "_scrollRect").transform.parent.Find("UpgradesFilterBar");
        if (filters != null)
        {
            filters.Find("HideStat")?.gameObject.SetActive(false);
            filters.Find("HideItem")?.gameObject.SetActive(false);
        }

        Fit(header, 0f, .819f, 1f, .952f);
        var band = header.GetComponent<Image>() ?? header.gameObject.AddComponent<Image>();
        SetPlate(band, Ink);
        band.raycastTarget = false;
        Fit(title.rectTransform, .036f, .16f, .64f, .84f);
        title.alignment = TextAlignmentOptions.MidlineLeft;
        Fit((RectTransform)back.transform, .84f, .22f, .978f, .78f);
        if (help.transform.parent != header) help.transform.SetParent(header, false);
        Fit((RectTransform)help.transform, .802f, .26f, .83f, .74f);
        var helpLabel = help.GetComponentInChildren<TMP_Text>(true);
        if (helpLabel != null)
        {
            Fit(helpLabel.rectTransform, 0f, 0f, 1f, 1f);
            helpLabel.text = "?";
            helpLabel.alignment = TextAlignmentOptions.Center;
            helpLabel.enableAutoSizing = false;
            helpLabel.fontSize = 36f;
        }
        var backLabel = back.GetComponentInChildren<TMP_Text>(true);
        if (backLabel != null)
        {
            Fit(backLabel.rectTransform, 0f, 0f, 1f, 1f);
            backLabel.text = "Main Menu";
            backLabel.alignment = TextAlignmentOptions.Center;
        }

        var edge = (RectTransform)header.Find("HeaderEdge");
        Fit(edge, 0f, 0f, 1f, 0f);
        edge.offsetMin = new Vector2(0f, -4f);
        edge.offsetMax = new Vector2(0f, 1f);
        SetPlate(edge.GetComponent<Image>(), Orange);

        var badge = (RectTransform)scrap.transform.parent;
        Fit(badge, .888f, -.27f, 1f, 0f);
        var badgeImage = badge.GetComponent<Image>();
        if (badgeImage != null) SetPlate(badgeImage, new Color(.25f, .09f, .025f));
        var border = badge.GetComponent<Outline>() ?? badge.gameObject.AddComponent<Outline>();
        border.effectColor = Orange;
        border.effectDistance = new Vector2(2f, -2f);
        var icon = badge.Find("ScrapCurrencyIcon");
        if (icon != null) icon.gameObject.SetActive(false);
        Fit(scrap.rectTransform, .035f, 0f, .965f, 1f);
        scrap.alignment = TextAlignmentOptions.Center;
        scrap.color = Paper;
    }

    private static void AuthorTrack(ObjectivesMenuUI menu)
    {
        if (Read<MenuAdvancementTrack>(menu, "_advancementTrack") != null)
            return;

        var scroll = Read<ScrollRect>(menu, "_objectivesScrollRect");
        var grid = scroll.content;
        var stack = Rect("Objective Scroll Content", grid.parent);
        Fit(stack, 0f, 1f, 1f, 1f);
        stack.pivot = new Vector2(.5f, 1f);
        var layout = stack.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = 14f;
        layout.childControlWidth = layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        stack.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        grid.SetParent(stack, false);
        var priorFitter = grid.GetComponent<ContentSizeFitter>();
        if (priorFitter != null) priorFitter.enabled = false;
        scroll.content = stack;
        Bind(menu, "_objectivesContent", stack);

        var detailName = Read<TMP_Text>(menu, "_objectiveNameText");
        TMP_FontAsset font = detailName.font;
        var row = Rect("Defeat the Scrapyard", stack);
        row.SetAsFirstSibling();
        row.gameObject.AddComponent<LayoutElement>().preferredHeight = 222f;
        var background = Plate(row, new Color(.09f, .12f, .095f, .97f));
        var button = row.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        button.navigation = new Navigation { mode = Navigation.Mode.None };
        button.transition = Selectable.Transition.None;
        var selection = Rect("Selected Accent", row);
        Fit(selection, 0f, 0f, .006f, 1f);
        Plate(selection, Lime, false);
        var title = Label("Title", row, font, "Defeat the Scrapyard", 30f);
        Fit(title.rectTransform, .052f, .77f, .97f, .98f);
        var track = Rect("Track", row);
        Fit(track, .095f, .54f, .905f, .54f);
        track.sizeDelta = new Vector2(0f, 5f);
        Plate(track, new Color(.37f, .41f, .34f), false);

        var nodes = new Button[VictoryTier.Max];
        var labels = new TMP_Text[nodes.Length];
        var locks = new GameObject[nodes.Length];
        Sprite circle = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
        for (int i = 0; i < nodes.Length; i++)
        {
            int tier = i + 1;
            var dot = Rect($"Advancement {tier}", row);
            Fit(dot, .095f + i * .10125f, .54f, .095f + i * .10125f, .54f);
            dot.sizeDelta = Vector2.one * (tier is 3 or 6 or 9 ? 66f : 48f);
            var image = Plate(dot, Ink);
            image.sprite = circle;
            nodes[i] = dot.gameObject.AddComponent<Button>();
            nodes[i].targetGraphic = image;
            labels[i] = Label("Tier", dot, font, string.Empty, 21f);
            Fit(labels[i].rectTransform, 0f, 0f, 1f, 1f);
            labels[i].alignment = TextAlignmentOptions.Center;
            dot.gameObject.AddComponent<MenuAdvancementNode>();
            var icon = Rect("Lock", dot);
            Fit(icon, .26f, .25f, .74f, .77f);
            LockPart(icon, .16f, .44f, .84f, .94f, false);
            LockPart(icon, 0f, 0f, 1f, .55f, true);
            locks[i] = icon.gameObject;
        }

        var marker = Label("Current Tier", row, font, "▼", 24f);
        Fit(marker.rectTransform, .095f, .54f, .095f, .54f);
        marker.rectTransform.sizeDelta = new Vector2(38f, 22f);
        marker.rectTransform.anchoredPosition = new Vector2(0, 46f);
        marker.alignment = TextAlignmentOptions.Center;
        marker.color = Lime;
        var tooltip = Label("Tier Tooltip", row, font, string.Empty, 17f);
        Fit(tooltip.rectTransform, .052f, .015f, .97f, .38f);
        tooltip.enableAutoSizing = true;
        tooltip.fontSizeMin = 13f;
        tooltip.fontSizeMax = 17f;
        tooltip.alignment = TextAlignmentOptions.MidlineLeft;
        tooltip.gameObject.SetActive(false);
        var summary = Label("Current Advancement Modifiers", detailName.rectTransform.parent, font, string.Empty, 25f);
        Fit(summary.rectTransform, .07f, .07f, .94f, .61f);
        summary.alignment = TextAlignmentOptions.TopLeft;
        summary.enableAutoSizing = true;
        summary.fontSizeMin = 16f;
        summary.fontSizeMax = 25f;
        summary.gameObject.SetActive(false);

        var view = row.gameObject.AddComponent<MenuAdvancementTrack>();
        Bind(view, "_rowButton", button);
        Bind(view, "_selection", selection.gameObject);
        Bind(view, "_currentMarker", marker.rectTransform);
        Bind(view, "_tooltip", tooltip);
        Bind(view, "_advancementProfile", AssetDatabase.LoadAssetAtPath<AdvancementBalanceProfile>("Assets/Data/Balance/AdvancementBalanceProfile.asset"));
        BindArray(view, "_nodes", nodes);
        BindArray(view, "_labels", labels);
        BindArray(view, "_locks", locks);
        Bind(menu, "_advancementTrack", view);
        Bind(menu, "_advancementSummary", summary);
        row.gameObject.SetActive(false);
    }

    private static void SetPlate(Image image, Color color)
    {
        image.gameObject.SetActive(true);
        image.enabled = true;
        image.sprite = null;
        image.material = null;
        image.type = Image.Type.Simple;
        image.color = color;
        image.raycastTarget = false;
    }

    private static void LockPart(RectTransform icon, float left, float bottom, float right, float top, bool filled)
    {
        var part = Rect(filled ? "Body" : "Shackle", icon);
        Fit(part, left, bottom, right, top);
        var graphic = Plate(part, filled ? Paper : new Color(.15f, .18f, .145f), false);
        if (!filled)
        {
            var outline = graphic.gameObject.AddComponent<Outline>();
            outline.effectColor = Paper;
            outline.effectDistance = new Vector2(2f, -2f);
            outline.useGraphicAlpha = false;
        }
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.gameObject.layer = parent.gameObject.layer;
        return rect;
    }

    private static void Fit(RectTransform rect, float left, float bottom, float right, float top)
    {
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one;
        rect.pivot = new Vector2(.5f, .5f);
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static Image Plate(RectTransform rect, Color color, bool raycast = true)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    private static TMP_Text Label(string name, Transform parent, TMP_FontAsset font, string value, float size)
    {
        var label = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = size;
        label.text = value;
        label.color = Paper;
        label.raycastTarget = false;
        return label;
    }

    private static T Read<T>(UnityEngine.Object obj, string key) where T : UnityEngine.Object =>
        (T)new SerializedObject(obj).FindProperty(key).objectReferenceValue;

    private static void Bind(UnityEngine.Object obj, string key, UnityEngine.Object value)
    {
        var data = new SerializedObject(obj);
        data.FindProperty(key).objectReferenceValue = value;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void BindArray(UnityEngine.Object obj, string key, UnityEngine.Object[] values)
    {
        var data = new SerializedObject(obj);
        var list = data.FindProperty(key);
        list.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        data.ApplyModifiedPropertiesWithoutUndo();
    }
}