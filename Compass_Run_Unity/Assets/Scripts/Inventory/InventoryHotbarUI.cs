using System;
using System.Collections.Generic;
using CompassRun.Survival;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CompassRun.Inventory
{
    public struct InventorySlotDisplayData
    {
        public bool IsOccupied;
        public bool IsSelected;
        public bool IsEquippedInHand;
        public string ShortName;
        public InventoryItemIconType IconType;
        public Sprite CustomIcon;
        public Color IconTint;
    }

    /// <summary>
    /// Renders and updates the Roblox-inspired horizontal square-slot Inventory Hotbar
    /// styled to match Compass Run's modern dark-translucent forest glassmorphism HUD.
    /// Can be used either via the baked Assets/Prefabs/UI/InventoryHUD.prefab or
    /// auto-constructed cleanly at runtime if absent from the scene.
    /// </summary>
    [DisallowMultipleComponent]
    public class InventoryHotbarUI : MonoBehaviour
    {
        public const float DefaultSlotSize = 74f;
        public const float DefaultSlotSpacing = 9f;
        public const float DefaultDockPaddingX = 11f;
        public const float DefaultDockPaddingTop = 10f;
        public const float DefaultDockPaddingBottom = 24f;

        [Header("Referințe Canvas & Dock")]
        [SerializeField] private Canvas hotbarCanvas;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform canvasRect;
        [SerializeField] private RectTransform slotsContainer;
        [SerializeField] private TextMeshProUGUI hintLabel;
        [SerializeField] private InventoryHotbarAnchor hudAnchor;

        [Header("Sprite-uri (auto-generate la runtime dacă sunt goale)")]
        [SerializeField] private TMP_FontAsset fontAsset;
        [SerializeField] private Sprite dockBgSprite;
        [SerializeField] private Sprite dockBorderSprite;
        [SerializeField] private Sprite slotBgSprite;
        [SerializeField] private Sprite slotBorderSprite;
        [SerializeField] private Sprite accentPillSprite;
        [SerializeField] private Sprite equippedDotSprite;
        [SerializeField] private Sprite compassIconSprite;
        [SerializeField] private Sprite mapIconSprite;
        [SerializeField] private Sprite whistleIconSprite;
        [SerializeField] private Sprite sprayIconSprite;
        [SerializeField] private Sprite ringIconSprite;
        [SerializeField] private Sprite genericIconSprite;

        [Header("Sloturi Curente")]
        [SerializeField] private List<InventorySlotView> slotViews = new List<InventorySlotView>();

        [Header("Dimensiuni & Opțiuni")]
        [SerializeField] private float slotSize = DefaultSlotSize;
        [SerializeField] private float slotSpacing = DefaultSlotSpacing;
        [SerializeField] private bool showControlHints = true;

        private SurvivalManager survivalManager;
        private Action<int> onSlotClicked;

        public void SetClickHandler(Action<int> handler)
        {
            onSlotClicked = handler;
            for (int i = 0; i < slotViews.Count; i++)
            {
                if (slotViews[i] != null)
                    slotViews[i].Initialize(i, HandleSlotClicked);
            }
        }

        public void SetHintText(string text)
        {
            if (hintLabel == null)
                return;

            bool visible = showControlHints && !string.IsNullOrEmpty(text);
            hintLabel.gameObject.SetActive(visible);
            if (visible)
                hintLabel.text = text;
        }

        public void SetShowControlHints(bool show)
        {
            showControlHints = show;
            if (hintLabel != null)
                hintLabel.gameObject.SetActive(show && !string.IsNullOrEmpty(hintLabel.text));
        }

        private void Awake()
        {
            EnsureSpritesAndFont();
            ResolveSurvivalManager();
            ResolveWorldCamera();
        }

        private void Start()
        {
            ResolveWorldCamera();
        }

        private void ResolveWorldCamera()
        {
            if (hotbarCanvas == null || hotbarCanvas.worldCamera != null)
                return;

            XROrigin origin = FindAnyObjectByType<XROrigin>();
            Camera cam = origin != null && origin.Camera != null ? origin.Camera : Camera.main;
            if (cam != null)
            {
                hotbarCanvas.worldCamera = cam;
                if (hudAnchor != null)
                    hudAnchor.SetTargetCamera(cam);
            }
        }

        private void Update()
        {
            if (canvasGroup == null)
                return;

            if (survivalManager == null && SurvivalManager.Instance != null)
                survivalManager = SurvivalManager.Instance;

            bool hiddenForGameOver = survivalManager != null && survivalManager.IsDead;
            float targetAlpha = hiddenForGameOver ? 0f : 1f;
            canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, 4.5f * Time.unscaledDeltaTime);
        }

        public void RefreshSlots(IReadOnlyList<InventorySlotDisplayData> slots, bool instant = false)
        {
            if (slots == null)
                return;

            EnsureSpritesAndFont();
            EnsureSlotCount(slots.Count);

            for (int i = 0; i < slots.Count; i++)
            {
                InventorySlotDisplayData data = slots[i];
                Sprite icon = data.CustomIcon != null ? data.CustomIcon : GetIconSprite(data.IconType);
                slotViews[i].SetSlotState(
                    occupied: data.IsOccupied,
                    selected: data.IsSelected,
                    equippedInHand: data.IsEquippedInHand,
                    shortName: data.ShortName,
                    iconSprite: icon,
                    iconTint: data.IconTint,
                    instant: instant);
            }
        }

        private void EnsureSlotCount(int count)
        {
            count = Mathf.Max(1, count);

            // Eliminăm sloturile în plus dacă s-a micșorat
            while (slotViews.Count > count)
            {
                int last = slotViews.Count - 1;
                if (slotViews[last] != null)
                    Destroy(slotViews[last].gameObject);
                slotViews.RemoveAt(last);
            }

            // Adăugăm sloturi pătrate noi dacă sunt necesare
            while (slotViews.Count < count)
            {
                int idx = slotViews.Count;
                InventorySlotView view = CreateSlotObject(
                    slotsContainer,
                    idx,
                    slotSize,
                    fontAsset,
                    slotBgSprite,
                    slotBorderSprite,
                    accentPillSprite,
                    equippedDotSprite);
                view.Initialize(idx, HandleSlotClicked);
                slotViews.Add(view);
            }

            UpdateCanvasDimensions(count);
        }

        private void UpdateCanvasDimensions(int count)
        {
            if (canvasRect == null)
                return;

            float width = count * slotSize + Mathf.Max(0, count - 1) * slotSpacing + DefaultDockPaddingX * 2f;
            float bottomPad = showControlHints ? DefaultDockPaddingBottom : DefaultDockPaddingTop;
            float height = slotSize + DefaultDockPaddingTop + bottomPad;
            canvasRect.sizeDelta = new Vector2(width, height);
        }

        private Sprite GetIconSprite(InventoryItemIconType iconType)
        {
            switch (iconType)
            {
                case InventoryItemIconType.Compass: return compassIconSprite != null ? compassIconSprite : InventoryUISpriteGenerator.GetRuntimeIcon(iconType);
                case InventoryItemIconType.Map: return mapIconSprite != null ? mapIconSprite : InventoryUISpriteGenerator.GetRuntimeIcon(iconType);
                case InventoryItemIconType.Whistle: return whistleIconSprite != null ? whistleIconSprite : InventoryUISpriteGenerator.GetRuntimeIcon(iconType);
                case InventoryItemIconType.Spray: return sprayIconSprite != null ? sprayIconSprite : InventoryUISpriteGenerator.GetRuntimeIcon(iconType);
                case InventoryItemIconType.Ring: return ringIconSprite != null ? ringIconSprite : InventoryUISpriteGenerator.GetRuntimeIcon(iconType);
                case InventoryItemIconType.Water: return InventoryUISpriteGenerator.GetRuntimeIcon(iconType);
                default: return genericIconSprite != null ? genericIconSprite : InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Generic);
            }
        }

        private void EnsureSpritesAndFont()
        {
            if (fontAsset == null)
                fontAsset = ResolveFontAsset();

            if (dockBgSprite == null) dockBgSprite = InventoryUISpriteGenerator.GetRuntimeDockBg();
            if (dockBorderSprite == null) dockBorderSprite = InventoryUISpriteGenerator.GetRuntimeDockBorder();
            if (slotBgSprite == null) slotBgSprite = InventoryUISpriteGenerator.GetRuntimeSlotBg();
            if (slotBorderSprite == null) slotBorderSprite = InventoryUISpriteGenerator.GetRuntimeSlotBorder();
            if (accentPillSprite == null) accentPillSprite = InventoryUISpriteGenerator.GetRuntimePill();
            if (equippedDotSprite == null) equippedDotSprite = InventoryUISpriteGenerator.GetRuntimeDot();
            if (compassIconSprite == null) compassIconSprite = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Compass);
            if (mapIconSprite == null) mapIconSprite = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Map);
            if (whistleIconSprite == null) whistleIconSprite = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Whistle);
            if (sprayIconSprite == null) sprayIconSprite = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Spray);
            if (ringIconSprite == null) ringIconSprite = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Ring);
            if (genericIconSprite == null) genericIconSprite = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Generic);
        }

        private void ResolveSurvivalManager()
        {
            if (survivalManager == null)
                survivalManager = SurvivalManager.Instance != null ? SurvivalManager.Instance : FindAnyObjectByType<SurvivalManager>();
        }

        private void HandleSlotClicked(int index)
        {
            onSlotClicked?.Invoke(index);
        }

        private static TMP_FontAsset ResolveFontAsset()
        {
            if (TMP_Settings.defaultFontAsset != null)
                return TMP_Settings.defaultFontAsset;

            TMP_FontAsset loaded = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
            return loaded;
        }

        /// <summary>
        /// Builds the complete Roblox-inspired glassmorphism hotbar hierarchy (either at runtime
        /// or from the Editor setup tool to save as Assets/Prefabs/UI/InventoryHUD.prefab).
        /// </summary>
        public static InventoryHotbarUI BuildHotbarHierarchy(
            int initialSlotCount,
            TMP_FontAsset font = null,
            Sprite dockBg = null,
            Sprite dockBorder = null,
            Sprite slotBg = null,
            Sprite slotBorder = null,
            Sprite accentPill = null,
            Sprite equippedDot = null,
            Sprite compassIcon = null,
            Sprite mapIcon = null,
            Sprite whistleIcon = null,
            Sprite sprayIcon = null,
            Sprite ringIcon = null,
            Sprite genericIcon = null,
            bool showHints = true)
        {
            initialSlotCount = Mathf.Clamp(initialSlotCount, 1, 9);

            if (font == null) font = ResolveFontAsset();
            if (dockBg == null) dockBg = InventoryUISpriteGenerator.GetRuntimeDockBg();
            if (dockBorder == null) dockBorder = InventoryUISpriteGenerator.GetRuntimeDockBorder();
            if (slotBg == null) slotBg = InventoryUISpriteGenerator.GetRuntimeSlotBg();
            if (slotBorder == null) slotBorder = InventoryUISpriteGenerator.GetRuntimeSlotBorder();
            if (accentPill == null) accentPill = InventoryUISpriteGenerator.GetRuntimePill();
            if (equippedDot == null) equippedDot = InventoryUISpriteGenerator.GetRuntimeDot();
            if (compassIcon == null) compassIcon = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Compass);
            if (mapIcon == null) mapIcon = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Map);
            if (whistleIcon == null) whistleIcon = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Whistle);
            if (sprayIcon == null) sprayIcon = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Spray);
            if (ringIcon == null) ringIcon = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Ring);
            if (genericIcon == null) genericIcon = InventoryUISpriteGenerator.GetRuntimeIcon(InventoryItemIconType.Generic);

            GameObject root = new GameObject("InventoryHUD");

            // World Space Canvas (compatibil atât cu PC / XR Device Simulator, cât și cu cască VR reală)
            GameObject canvasGo = new GameObject(
                "BottomCenterHotbarCanvas",
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasGroup),
                typeof(GraphicRaycaster),
                typeof(TrackedDeviceGraphicRaycaster));
            canvasGo.layer = 5; // UI
            canvasGo.transform.SetParent(root.transform, false);

            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.sortingOrder = 12;

            float width = initialSlotCount * DefaultSlotSize + Mathf.Max(0, initialSlotCount - 1) * DefaultSlotSpacing + DefaultDockPaddingX * 2f;
            float height = DefaultSlotSize + DefaultDockPaddingTop + (showHints ? DefaultDockPaddingBottom : DefaultDockPaddingTop);

            RectTransform cRect = canvasGo.GetComponent<RectTransform>();
            cRect.sizeDelta = new Vector2(width, height);
            cRect.localScale = Vector3.one * 0.00066f;

            CanvasGroup cGroup = canvasGo.GetComponent<CanvasGroup>();
            cGroup.alpha = 1f;
            cGroup.interactable = true;
            cGroup.blocksRaycasts = true;

            InventoryHotbarAnchor anchor = canvasGo.AddComponent<InventoryHotbarAnchor>();

            // Fundal discret glassmorphism pentru bara de hotbar (potrivit cu SurvivalHUD)
            Image dockBgImg = CreateImage("HotbarDockBackground", canvasGo.transform, dockBg, new Color(0.042f, 0.058f, 0.070f, 0.56f), Image.Type.Sliced);
            StretchFull(dockBgImg.rectTransform);
            dockBgImg.raycastTarget = false;

            Image dockBorderImg = CreateImage("HotbarDockBorder", canvasGo.transform, dockBorder, new Color(1f, 1f, 1f, 0.13f), Image.Type.Sliced);
            StretchFull(dockBorderImg.rectTransform);
            dockBorderImg.raycastTarget = false;

            // Container orizontal pentru casetele pătrate (stil Roblox)
            GameObject slotsGo = new GameObject("SlotsRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            slotsGo.layer = 5;
            slotsGo.transform.SetParent(canvasGo.transform, false);
            RectTransform slotsRect = slotsGo.GetComponent<RectTransform>();
            StretchFull(slotsRect, DefaultDockPaddingX, DefaultDockPaddingX, DefaultDockPaddingTop, showHints ? DefaultDockPaddingBottom : DefaultDockPaddingTop);

            HorizontalLayoutGroup hlg = slotsGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = DefaultSlotSpacing;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = false;
            hlg.childControlHeight = false;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            // Hint subtil în partea de jos a barei (tastele rapide)
            TextMeshProUGUI hintTmp = CreateTmpText(
                "ControlHintText",
                canvasGo.transform,
                "Tab/1-5 Select  •  E Scoate  •  I Pune",
                font,
                9.5f,
                FontStyles.Normal,
                new Color(0.68f, 0.76f, 0.82f, 0.74f),
                TextAlignmentOptions.Center);
            hintTmp.rectTransform.anchorMin = new Vector2(0f, 0f);
            hintTmp.rectTransform.anchorMax = new Vector2(1f, 0f);
            hintTmp.rectTransform.pivot = new Vector2(0.5f, 0f);
            hintTmp.rectTransform.sizeDelta = new Vector2(-16f, 16f);
            hintTmp.rectTransform.anchoredPosition = new Vector2(0f, 4f);
            hintTmp.raycastTarget = false;
            hintTmp.gameObject.SetActive(showHints);

            // Construim sloturile pătrate inițiale
            var createdSlots = new List<InventorySlotView>(initialSlotCount);
            for (int i = 0; i < initialSlotCount; i++)
            {
                InventorySlotView slotView = CreateSlotObject(
                    slotsRect,
                    i,
                    DefaultSlotSize,
                    font,
                    slotBg,
                    slotBorder,
                    accentPill,
                    equippedDot);
                createdSlots.Add(slotView);
            }

            InventoryHotbarUI ui = root.AddComponent<InventoryHotbarUI>();
            ui.hotbarCanvas = canvas;
            ui.canvasGroup = cGroup;
            ui.canvasRect = cRect;
            ui.slotsContainer = slotsRect;
            ui.hintLabel = hintTmp;
            ui.hudAnchor = anchor;
            ui.fontAsset = font;
            ui.dockBgSprite = dockBg;
            ui.dockBorderSprite = dockBorder;
            ui.slotBgSprite = slotBg;
            ui.slotBorderSprite = slotBorder;
            ui.accentPillSprite = accentPill;
            ui.equippedDotSprite = equippedDot;
            ui.compassIconSprite = compassIcon;
            ui.mapIconSprite = mapIcon;
            ui.whistleIconSprite = whistleIcon;
            ui.sprayIconSprite = sprayIcon;
            ui.ringIconSprite = ringIcon;
            ui.genericIconSprite = genericIcon;
            ui.slotSize = DefaultSlotSize;
            ui.slotSpacing = DefaultSlotSpacing;
            ui.showControlHints = showHints;
            ui.slotViews = createdSlots;

            return ui;
        }

        private static InventorySlotView CreateSlotObject(
            Transform parent,
            int index,
            float size,
            TMP_FontAsset font,
            Sprite slotBg,
            Sprite slotBorder,
            Sprite accentPill,
            Sprite equippedDot)
        {
            // Container fix pătrat (74x74) pentru layout stabil
            GameObject slotGo = new GameObject($"Slot_{index + 1}", typeof(RectTransform), typeof(LayoutElement));
            slotGo.layer = 5;
            slotGo.transform.SetParent(parent, false);

            RectTransform slotRect = slotGo.GetComponent<RectTransform>();
            slotRect.sizeDelta = new Vector2(size, size);

            LayoutElement le = slotGo.GetComponent<LayoutElement>();
            le.preferredWidth = size;
            le.preferredHeight = size;
            le.minWidth = size;
            le.minHeight = size;

            // VisualRoot animat (scale + ridicare discretă la selecție fără a perturba HorizontalLayoutGroup)
            GameObject visualGo = new GameObject("VisualRoot", typeof(RectTransform), typeof(Image), typeof(Button));
            visualGo.layer = 5;
            visualGo.transform.SetParent(slotGo.transform, false);

            RectTransform visualRect = visualGo.GetComponent<RectTransform>();
            StretchFull(visualRect);

            Image bgImg = visualGo.GetComponent<Image>();
            bgImg.sprite = slotBg;
            bgImg.type = Image.Type.Sliced;
            bgImg.color = new Color(0.042f, 0.058f, 0.070f, 0.52f);
            bgImg.raycastTarget = true;

            Button btn = visualGo.GetComponent<Button>();
            btn.transition = Selectable.Transition.None;

            // Reflexie fină superioară de sticlă (stil identic cu SurvivalHUD)
            Image sheenImg = CreateImage("TopGlassSheen", visualGo.transform, slotBg, new Color(0.85f, 0.94f, 0.98f, 0.03f), Image.Type.Sliced);
            sheenImg.rectTransform.anchorMin = new Vector2(0.03f, 0.56f);
            sheenImg.rectTransform.anchorMax = new Vector2(0.97f, 0.97f);
            sheenImg.rectTransform.offsetMin = Vector2.zero;
            sheenImg.rectTransform.offsetMax = Vector2.zero;
            sheenImg.raycastTarget = false;

            // Bordură pătrată rotunjită (se aprinde cyan luminos la selecție)
            Image borderImg = CreateImage("SlotBorder", visualGo.transform, slotBorder, new Color(1f, 1f, 1f, 0.10f), Image.Type.Sliced);
            StretchFull(borderImg.rectTransform);
            borderImg.raycastTarget = false;

            // Bară fină de accent jos pe slotul selectat
            Image accentBar = CreateImage("BottomAccent", visualGo.transform, accentPill, new Color(0.220f, 0.741f, 0.973f, 0f), Image.Type.Sliced);
            accentBar.rectTransform.anchorMin = new Vector2(0.24f, 0f);
            accentBar.rectTransform.anchorMax = new Vector2(0.76f, 0f);
            accentBar.rectTransform.pivot = new Vector2(0.5f, 0f);
            accentBar.rectTransform.sizeDelta = new Vector2(0f, 3.2f);
            accentBar.rectTransform.anchoredPosition = new Vector2(0f, 2.5f);
            accentBar.raycastTarget = false;

            // Număr slot în colțul stânga-sus (stil clasic Roblox: 1, 2, 3...)
            TextMeshProUGUI numTmp = CreateTmpText(
                "SlotNumber",
                visualGo.transform,
                (index + 1).ToString(),
                font,
                11f,
                FontStyles.Bold,
                new Color(0.58f, 0.66f, 0.72f, 0.45f),
                TextAlignmentOptions.TopLeft);
            numTmp.rectTransform.anchorMin = new Vector2(0f, 1f);
            numTmp.rectTransform.anchorMax = new Vector2(0f, 1f);
            numTmp.rectTransform.pivot = new Vector2(0f, 1f);
            numTmp.rectTransform.sizeDelta = new Vector2(20f, 16f);
            numTmp.rectTransform.anchoredPosition = new Vector2(6.5f, -4.5f);
            numTmp.raycastTarget = false;

            // Punct luminos amber dreapta-sus când obiectul este scos în mână
            Image dotImg = CreateImage("EquippedDot", visualGo.transform, equippedDot, new Color(0.961f, 0.620f, 0.043f, 1f), Image.Type.Simple);
            dotImg.rectTransform.anchorMin = new Vector2(1f, 1f);
            dotImg.rectTransform.anchorMax = new Vector2(1f, 1f);
            dotImg.rectTransform.pivot = new Vector2(1f, 1f);
            dotImg.rectTransform.sizeDelta = new Vector2(8.5f, 8.5f);
            dotImg.rectTransform.anchoredPosition = new Vector2(-6.5f, -6.5f);
            dotImg.raycastTarget = false;
            dotImg.enabled = false;

            // Iconiță minimalistă centrată în zona superioară-centrală a pătratului
            Image iconImg = CreateImage("ItemIcon", visualGo.transform, null, Color.white, Image.Type.Simple);
            iconImg.preserveAspect = true;
            iconImg.rectTransform.anchorMin = new Vector2(0.5f, 0.5f);
            iconImg.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            iconImg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            iconImg.rectTransform.sizeDelta = new Vector2(32f, 32f);
            iconImg.rectTransform.anchoredPosition = new Vector2(0f, 7.5f);
            iconImg.raycastTarget = false;
            iconImg.enabled = false;

            // Nume scurt centrat jos (auto-sizing + ellipsis, nu depășește niciodată caseta!)
            TextMeshProUGUI nameTmp = CreateTmpText(
                "ShortName",
                visualGo.transform,
                string.Empty,
                font,
                11.5f,
                FontStyles.Normal,
                new Color(0.92f, 0.95f, 0.98f, 0.95f),
                TextAlignmentOptions.Center);
            nameTmp.rectTransform.anchorMin = new Vector2(0f, 0f);
            nameTmp.rectTransform.anchorMax = new Vector2(1f, 0f);
            nameTmp.rectTransform.pivot = new Vector2(0.5f, 0f);
            nameTmp.rectTransform.sizeDelta = new Vector2(-8f, 18f);
            nameTmp.rectTransform.anchoredPosition = new Vector2(0f, 6.5f);
            nameTmp.enableAutoSizing = true;
            nameTmp.fontSizeMin = 8.5f;
            nameTmp.fontSizeMax = 11.5f;
            nameTmp.overflowMode = TextOverflowModes.Ellipsis;
            nameTmp.raycastTarget = false;
            nameTmp.enabled = false;

            InventorySlotView view = slotGo.AddComponent<InventorySlotView>();
            view.ConfigureReferences(visualRect, bgImg, sheenImg, borderImg, accentBar, iconImg, dotImg, numTmp, nameTmp, btn);
            return view;
        }

        private static Image CreateImage(string name, Transform parent, Sprite sprite, Color color, Image.Type type)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            Image img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.type = type;
            return img;
        }

        private static TextMeshProUGUI CreateTmpText(
            string name,
            Transform parent,
            string text,
            TMP_FontAsset font,
            float fontSize,
            FontStyles style,
            Color color,
            TextAlignmentOptions alignment)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.layer = 5;
            go.transform.SetParent(parent, false);
            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            if (font != null)
                tmp.font = font;
            tmp.fontSize = fontSize;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = alignment;
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            return tmp;
        }

        private static void StretchFull(RectTransform rt, float left = 0f, float right = 0f, float top = 0f, float bottom = 0f)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }
    }
}
