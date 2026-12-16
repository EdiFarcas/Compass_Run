using System.Collections.Generic;
using System.IO;
using System.Linq;
using CompassRun.Survival;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace CompassRun.Editor
{
    /// <summary>
    /// Builds all assets for the Survival HUD & System (crisp anti-aliased 9-slice UI sprites,
    /// human silhouette & water sprites, URP Critical VolumeProfile, Assets/Prefabs/UI/SurvivalHUD.prefab
    /// with both Left Survival HUD + Right Thirst HUD + Game Over, and Assets/Prefabs/Items/WaterBottle.prefab)
    /// and cleanly integrates everything into Assets/Scenes/SimulareVR.unity without disturbing existing systems.
    /// </summary>
    [InitializeOnLoad]
    public static class SetupSurvivalSystem
    {
        private const string ScenePath = "Assets/Scenes/SimulareVR.unity";
        private const string UiPrefabFolder = "Assets/Prefabs/UI";
        private const string SpritesFolder = "Assets/Prefabs/UI/Sprites";
        private const string ItemsPrefabFolder = "Assets/Prefabs/Items";
        private const string ItemsMaterialsFolder = "Assets/Prefabs/Items/Materials";

        private const string HudPrefabPath = "Assets/Prefabs/UI/SurvivalHUD.prefab";
        private const string WaterBottlePrefabPath = "Assets/Prefabs/Items/WaterBottle.prefab";
        private const string VolumeProfilePath = "Assets/Prefabs/UI/SurvivalCriticalVolumeProfile.asset";
        private const string SilhouetteFillSpritePath = "Assets/Prefabs/UI/Sprites/Icon_Human_Silhouette_Fill.png";
        private const string TmpFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        static SetupSurvivalSystem()
        {
            // Rulează automat o singură dată la prima compilare dacă prefab-urile nu există încă
            EditorApplication.delayCall += AutoBuildIfMissing;
        }

        private static void AutoBuildIfMissing()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Application.isPlaying)
                return;

            if (File.Exists(HudPrefabPath) && File.Exists(WaterBottlePrefabPath) && File.Exists(SilhouetteFillSpritePath))
                return;

            RunSetup(interactive: false);
        }

        [MenuItem("Tools/Compass Run/Setup Survival System")]
        public static void RunSetupFromMenu()
        {
            RunSetup(interactive: true);
        }

        public static void RunSetup(bool interactive)
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[SetupSurvivalSystem] Oprește Play Mode înainte de a rula setup-ul.");
                return;
            }

            EnsureFolders();

            // 1. Generăm sprite-uri moderne anti-aliased (carduri, pilule, iconițe, siluetă umană & apă)
            Sprite cardBgSprite = CreateAndImportSprite(
                SpritesFolder + "/HUD_Card_Rounded.png",
                SurvivalUISpriteGenerator.CreateRoundedRectTexture(128, 24f),
                new Vector4(30f, 30f, 30f, 30f));

            Sprite cardBorderSprite = CreateAndImportSprite(
                SpritesFolder + "/HUD_Card_Border.png",
                SurvivalUISpriteGenerator.CreateRoundedRectTexture(128, 24f, 2.4f, outlineOnly: true),
                new Vector4(30f, 30f, 30f, 30f));

            Sprite pillSprite = CreateAndImportSprite(
                SpritesFolder + "/HUD_Segment_Pill.png",
                SurvivalUISpriteGenerator.CreateRoundedRectTexture(64, 14f),
                new Vector4(16f, 12f, 16f, 12f));

            Sprite staminaPillSprite = CreateAndImportSprite(
                SpritesFolder + "/HUD_Stamina_Pill.png",
                SurvivalUISpriteGenerator.CreateRoundedRectTexture(128, 28, 12f),
                Vector4.zero);

            Sprite buttonSprite = CreateAndImportSprite(
                SpritesFolder + "/HUD_Button_Rounded.png",
                SurvivalUISpriteGenerator.CreateRoundedRectTexture(128, 20f),
                new Vector4(26f, 22f, 26f, 22f));

            Sprite heartSprite = CreateAndImportSprite(
                SpritesFolder + "/Icon_Health_Heart.png",
                SurvivalUISpriteGenerator.CreateHeartIconTexture(64),
                Vector4.zero);

            Sprite boltSprite = CreateAndImportSprite(
                SpritesFolder + "/Icon_Stamina_Bolt.png",
                SurvivalUISpriteGenerator.CreateBoltIconTexture(64),
                Vector4.zero);

            Sprite hungerSprite = CreateAndImportSprite(
                SpritesFolder + "/Icon_Hunger_Fruit.png",
                SurvivalUISpriteGenerator.CreateHungerIconTexture(64),
                Vector4.zero);

            Sprite dropSprite = CreateAndImportSprite(
                SpritesFolder + "/Icon_Water_Drop.png",
                SurvivalUISpriteGenerator.CreateWaterDropIconTexture(64),
                Vector4.zero);

            Sprite silhouetteFillSprite = CreateAndImportSprite(
                SilhouetteFillSpritePath,
                SurvivalUISpriteGenerator.CreateHumanSilhouetteTexture(256, 512, outlineOnly: false),
                Vector4.zero);

            Sprite silhouetteOutlineSprite = CreateAndImportSprite(
                SpritesFolder + "/Icon_Human_Silhouette_Outline.png",
                SurvivalUISpriteGenerator.CreateHumanSilhouetteTexture(256, 512, outlineOnly: true, outlineThicknessPx: 4.5f),
                Vector4.zero);

            Sprite waterGradientSprite = CreateAndImportSprite(
                SpritesFolder + "/HUD_Water_Gradient.png",
                SurvivalUISpriteGenerator.CreateWaterGradientTexture(128, 256),
                Vector4.zero);

            Sprite waterWaveSprite = CreateAndImportSprite(
                SpritesFolder + "/HUD_Water_Surface.png",
                SurvivalUISpriteGenerator.CreateWaterSurfaceWaveTexture(128, 24),
                Vector4.zero,
                TextureWrapMode.Repeat);

            // 2. Creăm/actualizăm profilul URP Post-Processing pentru starea critică (1 HP)
            VolumeProfile criticalProfile = CreateOrUpdateVolumeProfile();

            // 3. Încărcăm fontul TextMeshPro (suportă diacritice românești prin fallback dinamic)
            TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpFontPath);
            if (fontAsset == null)
                fontAsset = TMP_Settings.defaultFontAsset;

            // 4. Construim și salvăm prefab-ul modern Assets/Prefabs/UI/SurvivalHUD.prefab (Stânga + Dreapta Sete + Game Over)
            GameObject hudPrefab = BuildAndSaveHudPrefab(
                fontAsset, cardBgSprite, cardBorderSprite, pillSprite, staminaPillSprite, buttonSprite,
                heartSprite, boltSprite, hungerSprite,
                dropSprite, silhouetteFillSprite, silhouetteOutlineSprite, waterGradientSprite, waterWaveSprite);

            // 5. Construim și salvăm prefab-ul 3D interactiv Assets/Prefabs/Items/WaterBottle.prefab
            GameObject waterBottlePrefab = BuildAndSaveWaterBottlePrefab(
                fontAsset, cardBgSprite, cardBorderSprite, dropSprite);

            // 6. Adăugăm SimulareVR.unity în Build Settings pentru reload sigur la "Reia jocul"
            EnsureSceneInBuildSettings(ScenePath);

            // 7. Integrăm curat în scena SimulareVR.unity
            IntegrateIntoSimulareVR(hudPrefab, waterBottlePrefab, criticalProfile, interactive);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[SetupSurvivalSystem] Sistemul Survival (Viață, Stamină, Foame, Sete), HUD-urile moderne (stânga & dreapta) și Sticla de apă 3D (WaterBottle.prefab) au fost configurate cu succes în SimulareVR!");
        }

        private static void EnsureFolders()
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(UiPrefabFolder);
            EnsureFolder(SpritesFolder);
            EnsureFolder(ItemsPrefabFolder);
            EnsureFolder(ItemsMaterialsFolder);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
                return;

            string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
            string name = Path.GetFileName(path);
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(name))
            {
                if (!AssetDatabase.IsValidFolder(parent))
                    EnsureFolder(parent);
                AssetDatabase.CreateFolder(parent, name);
            }
        }

        private static Sprite CreateAndImportSprite(
            string assetPath,
            Texture2D generatedTex,
            Vector4 border,
            TextureWrapMode wrapMode = TextureWrapMode.Clamp)
        {
            byte[] pngBytes = generatedTex.EncodeToPNG();
            Object.DestroyImmediate(generatedTex);

            File.WriteAllBytes(assetPath, pngBytes);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100f;
                importer.spriteBorder = border;
                importer.alphaIsTransparency = true;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = wrapMode;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }

        private static VolumeProfile CreateOrUpdateVolumeProfile()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            if (!profile.TryGet(out Vignette vignette))
            {
                vignette = profile.Add<Vignette>(true);
                AssetDatabase.AddObjectToAsset(vignette, profile);
            }
            vignette.active = true;
            vignette.color.overrideState = true;
            vignette.color.value = new Color(0.42f, 0.03f, 0.06f, 1f);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.40f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.48f;
            vignette.rounded.overrideState = true;
            vignette.rounded.value = false;

            if (!profile.TryGet(out DepthOfField dof))
            {
                dof = profile.Add<DepthOfField>(true);
                AssetDatabase.AddObjectToAsset(dof, profile);
            }
            dof.active = true;
            dof.mode.overrideState = true;
            dof.mode.value = DepthOfFieldMode.Gaussian;
            dof.gaussianStart.overrideState = true;
            dof.gaussianStart.value = 1.6f;
            dof.gaussianEnd.overrideState = true;
            dof.gaussianEnd.value = 11.0f;
            dof.gaussianMaxRadius.overrideState = true;
            dof.gaussianMaxRadius.value = 0.68f;

            EditorUtility.SetDirty(profile);
            return profile;
        }

        private static GameObject BuildAndSaveHudPrefab(
            TMP_FontAsset font,
            Sprite cardBg,
            Sprite cardBorder,
            Sprite pill,
            Sprite staminaPill,
            Sprite buttonSprite,
            Sprite heartIcon,
            Sprite boltIcon,
            Sprite hungerIcon,
            Sprite dropIcon,
            Sprite silhouetteFill,
            Sprite silhouetteOutline,
            Sprite waterGradient,
            Sprite waterWave)
        {
            GameObject root = new GameObject("SurvivalHUD");

            // ==================== 1. HUD STÂNGA-JOS (VIAȚĂ, STAMINĂ, FOAME) ====================
            GameObject hudCanvasGo = new GameObject("BottomLeftHUDCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            hudCanvasGo.layer = 5;
            hudCanvasGo.transform.SetParent(root.transform, false);

            Canvas hudCanvas = hudCanvasGo.GetComponent<Canvas>();
            hudCanvas.renderMode = RenderMode.WorldSpace;
            hudCanvas.sortingOrder = 10;

            RectTransform hudRect = hudCanvasGo.GetComponent<RectTransform>();
            hudRect.sizeDelta = new Vector2(328f, 136f);
            hudRect.localScale = Vector3.one * 0.00072f;

            CanvasGroup hudGroup = hudCanvasGo.GetComponent<CanvasGroup>();
            hudGroup.alpha = 1f;
            hudGroup.interactable = false;
            hudGroup.blocksRaycasts = false;

            SurvivalHUDAnchor leftAnchor = hudCanvasGo.AddComponent<SurvivalHUDAnchor>();
            SerializedObject leftAnchorSo = new SerializedObject(leftAnchor);
            leftAnchorSo.FindProperty("anchorCorner").enumValueIndex = (int)HudAnchorCorner.BottomLeft;
            leftAnchorSo.ApplyModifiedPropertiesWithoutUndo();

            Image glassBg = CreateImage("GlassCardBackground", hudCanvasGo.transform, cardBg, new Color(0.055f, 0.075f, 0.088f, 0.80f), Image.Type.Sliced);
            StretchFull(glassBg.rectTransform);

            Image topSheen = CreateImage("TopGlassSheen", glassBg.transform, cardBg, new Color(0.85f, 0.94f, 0.98f, 0.045f), Image.Type.Sliced);
            topSheen.rectTransform.anchorMin = new Vector2(0.01f, 0.56f);
            topSheen.rectTransform.anchorMax = new Vector2(0.99f, 0.985f);
            topSheen.rectTransform.offsetMin = Vector2.zero;
            topSheen.rectTransform.offsetMax = Vector2.zero;

            Image borderImg = CreateImage("GlassCardBorder", hudCanvasGo.transform, cardBorder, new Color(1f, 1f, 1f, 0.16f), Image.Type.Sliced);
            StretchFull(borderImg.rectTransform);

            GameObject rowsGo = new GameObject("StatsContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
            rowsGo.layer = 5;
            rowsGo.transform.SetParent(hudCanvasGo.transform, false);
            StretchFull(rowsGo.GetComponent<RectTransform>(), 15f, 15f, 13f, 13f);

            VerticalLayoutGroup vlg = rowsGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.childAlignment = TextAnchor.MiddleCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            Color crimson = new Color(0.898f, 0.282f, 0.302f, 1f);
            Color cyan = new Color(0.220f, 0.741f, 0.973f, 1f);
            Color amber = new Color(0.961f, 0.620f, 0.043f, 1f);

            List<Image> healthFills = BuildStatRow(
                rowsGo.transform, "HealthRow", "VIAȚĂ", 5, heartIcon, pill, pill, font, crimson,
                useFilledBar: false, out Image healthIconImg, out TextMeshProUGUI healthValLabel);

            List<Image> staminaFills = BuildStatRow(
                rowsGo.transform, "StaminaRow", "STAMINĂ", 3, boltIcon, pill, staminaPill, font, cyan,
                useFilledBar: true, out Image staminaIconImg, out TextMeshProUGUI staminaValLabel);

            List<Image> hungerFills = BuildStatRow(
                rowsGo.transform, "HungerRow", "FOAME", 3, hungerIcon, pill, pill, font, amber,
                useFilledBar: false, out Image hungerIconImg, out TextMeshProUGUI hungerValLabel);

            SurvivalHUDController hudController = root.AddComponent<SurvivalHUDController>();
            SerializedObject hudSo = new SerializedObject(hudController);
            hudSo.FindProperty("hudCanvasGroup").objectReferenceValue = hudGroup;
            hudSo.FindProperty("cardBorderImage").objectReferenceValue = borderImg;
            hudSo.FindProperty("healthIconImage").objectReferenceValue = healthIconImg;
            hudSo.FindProperty("staminaIconImage").objectReferenceValue = staminaIconImg;
            hudSo.FindProperty("hungerIconImage").objectReferenceValue = hungerIconImg;
            hudSo.FindProperty("healthValueLabel").objectReferenceValue = healthValLabel;
            hudSo.FindProperty("staminaValueLabel").objectReferenceValue = staminaValLabel;
            hudSo.FindProperty("hungerValueLabel").objectReferenceValue = hungerValLabel;
            AssignImageList(hudSo.FindProperty("healthSegmentFills"), healthFills);
            AssignImageList(hudSo.FindProperty("staminaSegmentFills"), staminaFills);
            AssignImageList(hudSo.FindProperty("hungerSegmentFills"), hungerFills);
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            // ==================== 2. HUD DREAPTA-JOS (SETE / SILUETĂ UMANĂ) ====================
            BuildThirstHudPanel(
                root, font, cardBg, cardBorder, pill, dropIcon,
                silhouetteFill, silhouetteOutline, waterGradient, waterWave, cyan);

            // ==================== 3. ECRAN GAME OVER (WORLD SPACE VR + MOUSE) ====================
            GameObject goCanvasObj = new GameObject("GameOverCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup), typeof(TrackedDeviceGraphicRaycaster));
            goCanvasObj.layer = 5;
            goCanvasObj.transform.SetParent(root.transform, false);

            Canvas goCanvas = goCanvasObj.GetComponent<Canvas>();
            goCanvas.renderMode = RenderMode.WorldSpace;
            goCanvas.sortingOrder = 50;
            goCanvas.enabled = false;

            RectTransform goRect = goCanvasObj.GetComponent<RectTransform>();
            goRect.sizeDelta = new Vector2(460f, 276f);
            goRect.localScale = Vector3.one * 0.00145f;

            CanvasGroup goGroup = goCanvasObj.GetComponent<CanvasGroup>();
            goGroup.alpha = 0f;
            goGroup.interactable = false;
            goGroup.blocksRaycasts = false;

            GameObject panelGo = new GameObject("GameOverPanel", typeof(RectTransform));
            panelGo.layer = 5;
            panelGo.transform.SetParent(goCanvasObj.transform, false);
            RectTransform panelRect = panelGo.GetComponent<RectTransform>();
            StretchFull(panelRect);

            Image goBg = CreateImage("BackdropCard", panelGo.transform, cardBg, new Color(0.048f, 0.062f, 0.075f, 0.92f), Image.Type.Sliced);
            StretchFull(goBg.rectTransform);

            Image goBorder = CreateImage("CardBorder", panelGo.transform, cardBorder, new Color(0.898f, 0.282f, 0.302f, 0.48f), Image.Type.Sliced);
            StretchFull(goBorder.rectTransform);

            Image accentBar = CreateImage("TopAccentPill", panelGo.transform, pill, crimson, Image.Type.Sliced);
            accentBar.rectTransform.anchorMin = new Vector2(0.5f, 1f);
            accentBar.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            accentBar.rectTransform.pivot = new Vector2(0.5f, 1f);
            accentBar.rectTransform.sizeDelta = new Vector2(88f, 5f);
            accentBar.rectTransform.anchoredPosition = new Vector2(0f, -22f);

            TextMeshProUGUI titleTmp = CreateTmpText("TitleText", panelGo.transform, "Ai pierdut", font, 44f, FontStyles.Bold, new Color(0.973f, 0.980f, 0.988f, 1f), TextAlignmentOptions.Center);
            titleTmp.rectTransform.anchorMin = new Vector2(0.08f, 0.56f);
            titleTmp.rectTransform.anchorMax = new Vector2(0.92f, 0.84f);
            titleTmp.rectTransform.offsetMin = Vector2.zero;
            titleTmp.rectTransform.offsetMax = Vector2.zero;

            TextMeshProUGUI subTmp = CreateTmpText("SubtitleText", panelGo.transform, "Ai rămas fără viață în pădure", font, 17f, FontStyles.Normal, new Color(0.76f, 0.82f, 0.87f, 0.90f), TextAlignmentOptions.Center);
            subTmp.rectTransform.anchorMin = new Vector2(0.10f, 0.42f);
            subTmp.rectTransform.anchorMax = new Vector2(0.90f, 0.56f);
            subTmp.rectTransform.offsetMin = Vector2.zero;
            subTmp.rectTransform.offsetMax = Vector2.zero;

            GameObject btnGo = new GameObject("RestartButton", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.layer = 5;
            btnGo.transform.SetParent(panelGo.transform, false);
            RectTransform btnRect = btnGo.GetComponent<RectTransform>();
            btnRect.anchorMin = new Vector2(0.5f, 0f);
            btnRect.anchorMax = new Vector2(0.5f, 0f);
            btnRect.pivot = new Vector2(0.5f, 0f);
            btnRect.sizeDelta = new Vector2(236f, 56f);
            btnRect.anchoredPosition = new Vector2(0f, 34f);

            Image btnImg = btnGo.GetComponent<Image>();
            btnImg.sprite = buttonSprite;
            btnImg.type = Image.Type.Sliced;
            btnImg.color = Color.white;
            btnImg.raycastTarget = true;

            Button restartBtn = btnGo.GetComponent<Button>();
            restartBtn.targetGraphic = btnImg;
            ColorBlock colors = restartBtn.colors;
            colors.normalColor = new Color(0.84f, 0.22f, 0.25f, 1f);
            colors.highlightedColor = new Color(0.96f, 0.30f, 0.33f, 1f);
            colors.pressedColor = new Color(0.68f, 0.15f, 0.18f, 1f);
            colors.selectedColor = new Color(0.94f, 0.28f, 0.31f, 1f);
            colors.fadeDuration = 0.12f;
            restartBtn.colors = colors;

            TextMeshProUGUI btnTmp = CreateTmpText("ButtonLabel", btnGo.transform, "Reia jocul", font, 21f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);
            StretchFull(btnTmp.rectTransform);
            btnTmp.raycastTarget = false;

            SurvivalGameOverUI gameOverUi = goCanvasObj.AddComponent<SurvivalGameOverUI>();
            SerializedObject goSo = new SerializedObject(gameOverUi);
            goSo.FindProperty("gameOverCanvas").objectReferenceValue = goCanvas;
            goSo.FindProperty("canvasGroup").objectReferenceValue = goGroup;
            goSo.FindProperty("panelTransform").objectReferenceValue = panelRect;
            goSo.FindProperty("titleText").objectReferenceValue = titleTmp;
            goSo.FindProperty("subtitleText").objectReferenceValue = subTmp;
            goSo.FindProperty("restartButton").objectReferenceValue = restartBtn;
            goSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, HudPrefabPath);
            Object.DestroyImmediate(root);
            return savedPrefab;
        }

        private static void BuildThirstHudPanel(
            GameObject root,
            TMP_FontAsset font,
            Sprite cardBg,
            Sprite cardBorder,
            Sprite pill,
            Sprite dropIcon,
            Sprite silhouetteFill,
            Sprite silhouetteOutline,
            Sprite waterGradient,
            Sprite waterWave,
            Color cyan)
        {
            GameObject thirstCanvasGo = new GameObject("BottomRightThirstCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            thirstCanvasGo.layer = 5;
            thirstCanvasGo.transform.SetParent(root.transform, false);

            Canvas thirstCanvas = thirstCanvasGo.GetComponent<Canvas>();
            thirstCanvas.renderMode = RenderMode.WorldSpace;
            thirstCanvas.sortingOrder = 10;

            RectTransform thirstRect = thirstCanvasGo.GetComponent<RectTransform>();
            thirstRect.sizeDelta = new Vector2(132f, 188f);
            thirstRect.localScale = Vector3.one * 0.00072f;

            CanvasGroup thirstGroup = thirstCanvasGo.GetComponent<CanvasGroup>();
            thirstGroup.alpha = 1f;
            thirstGroup.interactable = false;
            thirstGroup.blocksRaycasts = false;

            SurvivalHUDAnchor rightAnchor = thirstCanvasGo.AddComponent<SurvivalHUDAnchor>();
            SerializedObject rightAnchorSo = new SerializedObject(rightAnchor);
            rightAnchorSo.FindProperty("anchorCorner").enumValueIndex = (int)HudAnchorCorner.BottomRight;
            rightAnchorSo.FindProperty("cardHeightViewportFraction").floatValue = 0.21f;
            rightAnchorSo.FindProperty("vrLocalOffset").vector3Value = new Vector3(0.22f, -0.16f, 0.72f);
            rightAnchorSo.FindProperty("vrLocalEulerAngles").vector3Value = new Vector3(5f, -12f, 0f);
            rightAnchorSo.ApplyModifiedPropertiesWithoutUndo();

            // Fundal glassmorphism simetric cu cardul din stânga-jos
            Image glassBg = CreateImage("GlassCardBackground", thirstCanvasGo.transform, cardBg, new Color(0.055f, 0.075f, 0.088f, 0.80f), Image.Type.Sliced);
            glassBg.raycastTarget = false;
            StretchFull(glassBg.rectTransform);

            Image topSheen = CreateImage("TopGlassSheen", glassBg.transform, cardBg, new Color(0.85f, 0.94f, 0.98f, 0.045f), Image.Type.Sliced);
            topSheen.raycastTarget = false;
            topSheen.rectTransform.anchorMin = new Vector2(0.02f, 0.58f);
            topSheen.rectTransform.anchorMax = new Vector2(0.98f, 0.985f);
            topSheen.rectTransform.offsetMin = Vector2.zero;
            topSheen.rectTransform.offsetMax = Vector2.zero;

            Image borderImg = CreateImage("GlassCardBorder", thirstCanvasGo.transform, cardBorder, new Color(1f, 1f, 1f, 0.16f), Image.Type.Sliced);
            borderImg.raycastTarget = false;
            StretchFull(borderImg.rectTransform);

            // Header discret: iconiță picătură + "SETE"
            GameObject headerGo = new GameObject("Header", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            headerGo.layer = 5;
            headerGo.transform.SetParent(thirstCanvasGo.transform, false);
            RectTransform headerRt = headerGo.GetComponent<RectTransform>();
            headerRt.anchorMin = new Vector2(0f, 1f);
            headerRt.anchorMax = new Vector2(1f, 1f);
            headerRt.pivot = new Vector2(0.5f, 1f);
            headerRt.sizeDelta = new Vector2(0f, 24f);
            headerRt.anchoredPosition = new Vector2(0f, -9f);

            HorizontalLayoutGroup headerHlg = headerGo.GetComponent<HorizontalLayoutGroup>();
            headerHlg.spacing = 4f;
            headerHlg.childAlignment = TextAnchor.MiddleCenter;
            headerHlg.childControlWidth = false;
            headerHlg.childControlHeight = false;

            Image dropImg = CreateImage("DropIcon", headerGo.transform, dropIcon, cyan, Image.Type.Simple);
            dropImg.preserveAspect = true;
            dropImg.raycastTarget = false;
            dropImg.rectTransform.sizeDelta = new Vector2(14f, 14f);

            TextMeshProUGUI headerLabel = CreateTmpText("Title", headerGo.transform, "SETE", font, 11f, FontStyles.Bold, new Color(0.90f, 0.94f, 0.97f, 0.95f), TextAlignmentOptions.MidlineLeft);
            headerLabel.characterSpacing = 3.5f;
            headerLabel.raycastTarget = false;
            headerLabel.rectTransform.sizeDelta = new Vector2(46f, 18f);

            // Zona centrală: silueta corpului uman (mască cu apă) + 5 marcaje fine de nivel în dreapta
            GameObject bodyStage = new GameObject("SilhouetteStage", typeof(RectTransform));
            bodyStage.layer = 5;
            bodyStage.transform.SetParent(thirstCanvasGo.transform, false);
            RectTransform stageRt = bodyStage.GetComponent<RectTransform>();
            stageRt.anchorMin = new Vector2(0.5f, 0.5f);
            stageRt.anchorMax = new Vector2(0.5f, 0.5f);
            stageRt.pivot = new Vector2(0.5f, 0.5f);
            stageRt.sizeDelta = new Vector2(104f, 126f);
            stageRt.anchoredPosition = new Vector2(0f, -3f);

            // Siluetă Mask (bază corp semitransparentă)
            GameObject maskGo = new GameObject("BodyMask", typeof(RectTransform), typeof(Image), typeof(Mask));
            maskGo.layer = 5;
            maskGo.transform.SetParent(bodyStage.transform, false);
            RectTransform maskRt = maskGo.GetComponent<RectTransform>();
            maskRt.anchorMin = new Vector2(0.5f, 0.5f);
            maskRt.anchorMax = new Vector2(0.5f, 0.5f);
            maskRt.pivot = new Vector2(0.5f, 0.5f);
            maskRt.sizeDelta = new Vector2(64f, 126f);
            maskRt.anchoredPosition = new Vector2(-10f, 0f);

            Image bodyBaseImg = maskGo.GetComponent<Image>();
            bodyBaseImg.sprite = silhouetteFill;
            bodyBaseImg.color = new Color(0.75f, 0.90f, 0.96f, 0.14f);
            bodyBaseImg.raycastTarget = false;

            Mask mask = maskGo.GetComponent<Mask>();
            mask.showMaskGraphic = true;

            // Stratul de apă cu gradient cyan-albastru în interiorul siluetei (scade lin de sus în jos)
            Image waterFillImg = CreateImage("WaterFill", maskGo.transform, waterGradient, Color.white, Image.Type.Filled);
            waterFillImg.fillMethod = Image.FillMethod.Vertical;
            waterFillImg.fillOrigin = (int)Image.OriginVertical.Bottom;
            waterFillImg.fillAmount = 1f;
            waterFillImg.raycastTarget = false;
            StretchFull(waterFillImg.rectTransform);

            // Undă luminoasă fină la suprafața apei
            Image waveImg = CreateImage("WaterSurfaceWave", maskGo.transform, waterWave, new Color(0.85f, 0.98f, 1f, 0f), Image.Type.Simple);
            waveImg.raycastTarget = false;
            RectTransform waveRt = waveImg.rectTransform;
            waveRt.anchorMin = new Vector2(-0.15f, 0.5f);
            waveRt.anchorMax = new Vector2(1.15f, 0.5f);
            waveRt.pivot = new Vector2(0.5f, 0.5f);
            waveRt.sizeDelta = new Vector2(0f, 10f);
            waveRt.anchoredPosition = Vector2.zero;

            // Contur exterior fin peste siluetă
            Image outlineImg = CreateImage("BodyOutline", bodyStage.transform, silhouetteOutline, new Color(0.76f, 0.93f, 1f, 0.52f), Image.Type.Simple);
            outlineImg.raycastTarget = false;
            RectTransform outlineRt = outlineImg.rectTransform;
            outlineRt.anchorMin = new Vector2(0.5f, 0.5f);
            outlineRt.anchorMax = new Vector2(0.5f, 0.5f);
            outlineRt.pivot = new Vector2(0.5f, 0.5f);
            outlineRt.sizeDelta = new Vector2(64f, 126f);
            outlineRt.anchoredPosition = new Vector2(-10f, 0f);

            // 5 marcaje fine orizontale de nivel (unitățile 1..5, de jos în sus)
            GameObject ticksGo = new GameObject("LevelTicks", typeof(RectTransform));
            ticksGo.layer = 5;
            ticksGo.transform.SetParent(bodyStage.transform, false);
            RectTransform ticksRt = ticksGo.GetComponent<RectTransform>();
            ticksRt.anchorMin = new Vector2(1f, 0.5f);
            ticksRt.anchorMax = new Vector2(1f, 0.5f);
            ticksRt.pivot = new Vector2(1f, 0.5f);
            ticksRt.sizeDelta = new Vector2(22f, 114f);
            ticksRt.anchoredPosition = new Vector2(-2f, 0f);

            var tickImages = new List<Image>(5);
            for (int i = 0; i < 5; i++)
            {
                // Distribuție uniformă pe verticală de la jos (unitatea 1) la sus (unitatea 5)
                float normalizedY = (i + 0.5f) / 5f;
                Image tickImg = CreateImage($"LevelTick_{i + 1}", ticksGo.transform, pill, new Color(0.32f, 0.84f, 0.99f, 0.92f), Image.Type.Sliced);
                tickImg.raycastTarget = false;
                RectTransform tRt = tickImg.rectTransform;
                tRt.anchorMin = new Vector2(0f, normalizedY);
                tRt.anchorMax = new Vector2(1f, normalizedY);
                tRt.pivot = new Vector2(0.5f, 0.5f);
                tRt.sizeDelta = new Vector2(-4f, 4.5f);
                tRt.anchoredPosition = Vector2.zero;
                tickImages.Add(tickImg);
            }

            // Etichetă discretă jos: "5/5"
            TextMeshProUGUI valueTmp = CreateTmpText("ValueLabel", thirstCanvasGo.transform, "5/5", font, 12f, FontStyles.Bold, new Color(0.78f, 0.90f, 0.96f, 0.95f), TextAlignmentOptions.Center);
            valueTmp.raycastTarget = false;
            RectTransform valRt = valueTmp.rectTransform;
            valRt.anchorMin = new Vector2(0f, 0f);
            valRt.anchorMax = new Vector2(1f, 0f);
            valRt.pivot = new Vector2(0.5f, 0f);
            valRt.sizeDelta = new Vector2(0f, 20f);
            valRt.anchoredPosition = new Vector2(0f, 7f);

            // Atașăm și conectăm ThirstHUDController pe root
            ThirstHUDController thirstCtrl = root.AddComponent<ThirstHUDController>();
            SerializedObject tSo = new SerializedObject(thirstCtrl);
            tSo.FindProperty("thirstCanvasGroup").objectReferenceValue = thirstGroup;
            tSo.FindProperty("cardBorderImage").objectReferenceValue = borderImg;
            tSo.FindProperty("dropIconImage").objectReferenceValue = dropImg;
            tSo.FindProperty("valueLabel").objectReferenceValue = valueTmp;
            tSo.FindProperty("silhouetteBodyBaseImage").objectReferenceValue = bodyBaseImg;
            tSo.FindProperty("silhouetteOutlineImage").objectReferenceValue = outlineImg;
            tSo.FindProperty("waterFillImage").objectReferenceValue = waterFillImg;
            tSo.FindProperty("waterSurfaceWaveRect").objectReferenceValue = waveRt;
            tSo.FindProperty("waterSurfaceWaveImage").objectReferenceValue = waveImg;
            AssignImageList(tSo.FindProperty("levelTickImages"), tickImages);
            tSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static GameObject BuildAndSaveWaterBottlePrefab(
            TMP_FontAsset font,
            Sprite cardBg,
            Sprite cardBorder,
            Sprite dropIcon)
        {
            Material glassMat = CreateOrUpdateUrpMaterial(
                ItemsMaterialsFolder + "/Mat_BottleGlass.mat",
                new Color(0.84f, 0.95f, 1.00f, 0.26f),
                smoothness: 0.94f,
                metallic: 0.05f,
                transparent: true,
                renderQueueOffset: 1);

            Material waterMat = CreateOrUpdateUrpMaterial(
                ItemsMaterialsFolder + "/Mat_BottleWater.mat",
                new Color(0.06f, 0.66f, 0.96f, 0.80f),
                smoothness: 0.88f,
                metallic: 0.0f,
                transparent: true,
                renderQueueOffset: 0);

            Material capMat = CreateOrUpdateUrpMaterial(
                ItemsMaterialsFolder + "/Mat_BottleCap.mat",
                new Color(0.055f, 0.455f, 0.565f, 1f),
                smoothness: 0.65f,
                metallic: 0.08f,
                transparent: false);

            Material bandMat = CreateOrUpdateUrpMaterial(
                ItemsMaterialsFolder + "/Mat_BottleBand.mat",
                new Color(0.08f, 0.12f, 0.15f, 0.95f),
                smoothness: 0.45f,
                metallic: 0.05f,
                transparent: false);

            // Root cu originea exact la baza sticlei (y = 0) pentru plasare precisă pe masă
            GameObject root = new GameObject("WaterBottle");

            // Fizică stabilă: BoxCollider cu bază plată ca sticla să nu se rostogolească sau să cadă prin masă
            BoxCollider boxCol = root.AddComponent<BoxCollider>();
            boxCol.size = new Vector3(0.090f, 0.268f, 0.090f);
            boxCol.center = new Vector3(0f, 0.134f, 0f);

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 0.65f;
            rb.linearDamping = 0.5f;
            rb.angularDamping = 2.0f;
            // Stă fixă (kinematic, fără gravitație și fără Interpolate) pe masa Start până la prima apucare,
            // ca să se mute sigur împreună cu Start când TrailGenerator repoziționează zona de Start
            rb.useGravity = false;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
            rb.collisionDetectionMode = CollisionDetectionMode.Discrete;

            XRGrabInteractable grab = root.AddComponent<XRGrabInteractable>();
            grab.useDynamicAttach = true;
            grab.throwOnDetach = true;
            grab.forceGravityOnDetach = true;

            // Corp 3D modern de sticlă (1,5 L — ~9 cm diametru × ~26.8 cm înălțime)
            CreatePrimitiveChild("BodyGlass", PrimitiveType.Cylinder, root.transform,
                new Vector3(0f, 0.105f, 0f), new Vector3(0.090f, 0.105f, 0.090f), glassMat);

            CreatePrimitiveChild("ShoulderGlass", PrimitiveType.Sphere, root.transform,
                new Vector3(0f, 0.205f, 0f), new Vector3(0.089f, 0.050f, 0.089f), glassMat);

            CreatePrimitiveChild("NeckGlass", PrimitiveType.Cylinder, root.transform,
                new Vector3(0f, 0.236f, 0f), new Vector3(0.036f, 0.017f, 0.036f), glassMat);

            CreatePrimitiveChild("CapRing", PrimitiveType.Cylinder, root.transform,
                new Vector3(0f, 0.244f, 0f), new Vector3(0.040f, 0.004f, 0.040f), capMat);

            CreatePrimitiveChild("BottleCap", PrimitiveType.Cylinder, root.transform,
                new Vector3(0f, 0.256f, 0f), new Vector3(0.041f, 0.012f, 0.041f), capMat);

            CreatePrimitiveChild("GripBand", PrimitiveType.Cylinder, root.transform,
                new Vector3(0f, 0.102f, 0f), new Vector3(0.0915f, 0.022f, 0.0915f), bandMat);

            // Pivot lichid interior la baza sticlei (scale.y 1 -> 0 pe măsură ce bei)
            GameObject liquidPivotGo = new GameObject("LiquidPivot");
            liquidPivotGo.transform.SetParent(root.transform, false);
            liquidPivotGo.transform.localPosition = new Vector3(0f, 0.006f, 0f);
            liquidPivotGo.transform.localScale = Vector3.one;

            GameObject liquidGo = CreatePrimitiveChild("WaterLiquid", PrimitiveType.Cylinder, liquidPivotGo.transform,
                new Vector3(0f, 0.098f, 0f), new Vector3(0.081f, 0.098f, 0.081f), waterMat);
            Renderer liquidRenderer = liquidGo.GetComponent<Renderer>();

            // Mini-HUD World-Space curat și lizibil atașat de sticlă ("100% / 1,5 L")
            GameObject labelCanvasGo = new GameObject("BottleMiniHUD", typeof(RectTransform), typeof(Canvas));
            labelCanvasGo.layer = 5;
            labelCanvasGo.transform.SetParent(root.transform, false);

            Canvas labelCanvas = labelCanvasGo.GetComponent<Canvas>();
            labelCanvas.renderMode = RenderMode.WorldSpace;
            labelCanvas.sortingOrder = 15;

            RectTransform labelCanvasRt = labelCanvasGo.GetComponent<RectTransform>();
            labelCanvasRt.sizeDelta = new Vector2(180f, 44f);
            labelCanvasRt.localScale = Vector3.one * 0.00115f;
            labelCanvasRt.anchoredPosition3D = new Vector3(0f, 0.35f, 0f);

            Image labelBg = CreateImage("Background", labelCanvasGo.transform, cardBg, new Color(0.045f, 0.070f, 0.088f, 0.88f), Image.Type.Sliced);
            labelBg.raycastTarget = false;
            StretchFull(labelBg.rectTransform);

            Image labelBorder = CreateImage("Border", labelCanvasGo.transform, cardBorder, new Color(0.32f, 0.82f, 0.99f, 0.48f), Image.Type.Sliced);
            labelBorder.raycastTarget = false;
            StretchFull(labelBorder.rectTransform);

            GameObject contentRow = new GameObject("ContentRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            contentRow.layer = 5;
            contentRow.transform.SetParent(labelCanvasGo.transform, false);
            StretchFull(contentRow.GetComponent<RectTransform>(), 10f, 10f, 4f, 4f);

            HorizontalLayoutGroup rowHlg = contentRow.GetComponent<HorizontalLayoutGroup>();
            rowHlg.spacing = 6f;
            rowHlg.childAlignment = TextAnchor.MiddleCenter;
            rowHlg.childControlWidth = false;
            rowHlg.childControlHeight = false;

            Image labelDrop = CreateImage("DropIcon", contentRow.transform, dropIcon, new Color(0.220f, 0.741f, 0.973f, 1f), Image.Type.Simple);
            labelDrop.preserveAspect = true;
            labelDrop.raycastTarget = false;
            labelDrop.rectTransform.sizeDelta = new Vector2(18f, 18f);

            TextMeshProUGUI volumeTmp = CreateTmpText("VolumeText", contentRow.transform, "100% / 1,5 L", font, 16.5f, FontStyles.Bold, new Color(0.95f, 0.98f, 1f, 1f), TextAlignmentOptions.MidlineLeft);
            volumeTmp.raycastTarget = false;
            volumeTmp.rectTransform.sizeDelta = new Vector2(130f, 30f);

            // Atașăm și legăm componenta WaterBottle
            WaterBottle bottle = root.AddComponent<WaterBottle>();
            SerializedObject bottleSo = new SerializedObject(bottle);
            bottleSo.FindProperty("grabInteractable").objectReferenceValue = grab;
            bottleSo.FindProperty("bottleRigidbody").objectReferenceValue = rb;
            bottleSo.FindProperty("freezeOnTableUntilGrabbed").boolValue = true;
            bottleSo.FindProperty("enablePhysicsAfterRelease").boolValue = true;
            bottleSo.FindProperty("maxVolumeMl").floatValue = 1500f;
            bottleSo.FindProperty("sipVolumeMl").floatValue = 200f;
            bottleSo.FindProperty("liquidPivot").objectReferenceValue = liquidPivotGo.transform;
            bottleSo.FindProperty("liquidRenderer").objectReferenceValue = liquidRenderer;
            bottleSo.FindProperty("labelCanvasTransform").objectReferenceValue = labelCanvasGo.transform;
            bottleSo.FindProperty("labelWorldOffset").vector3Value = new Vector3(0f, 0.38f, 0f);
            bottleSo.FindProperty("volumeLabelText").objectReferenceValue = volumeTmp;
            bottleSo.FindProperty("labelBorderImage").objectReferenceValue = labelBorder;
            bottleSo.FindProperty("labelDropIcon").objectReferenceValue = labelDrop;
            bottleSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, WaterBottlePrefabPath);
            Object.DestroyImmediate(root);
            return savedPrefab;
        }

        private static GameObject CreatePrimitiveChild(
            string name,
            PrimitiveType primitiveType,
            Transform parent,
            Vector3 localPosition,
            Vector3 localScale,
            Material material)
        {
            GameObject go = GameObject.CreatePrimitive(primitiveType);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;

            // Eliminăm collider-ul primitiv de pe copiii vizuali (root-ul are BoxCollider unic stabil)
            Collider col = go.GetComponent<Collider>();
            if (col != null)
                Object.DestroyImmediate(col);

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && material != null)
                rend.sharedMaterial = material;

            return go;
        }

        private static Material CreateOrUpdateUrpMaterial(
            string assetPath,
            Color baseColor,
            float smoothness,
            float metallic,
            bool transparent,
            int renderQueueOffset = 0)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
                urpLit = Shader.Find("Standard");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(urpLit);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            if (mat.HasProperty("_BaseColor"))
                mat.SetColor("_BaseColor", baseColor);
            if (mat.HasProperty("_Color"))
                mat.SetColor("_Color", baseColor);
            if (mat.HasProperty("_Smoothness"))
                mat.SetFloat("_Smoothness", smoothness);
            if (mat.HasProperty("_Metallic"))
                mat.SetFloat("_Metallic", metallic);

            if (transparent)
            {
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                mat.SetFloat("_ZWrite", 0f);
                mat.SetFloat("_AlphaClip", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)RenderQueue.Transparent + renderQueueOffset;
            }
            else
            {
                mat.SetFloat("_Surface", 0f);
                mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                mat.SetFloat("_ZWrite", 1f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = (int)RenderQueue.Geometry;
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static List<Image> BuildStatRow(
            Transform parent,
            string rowName,
            string labelText,
            int segmentCount,
            Sprite iconSprite,
            Sprite trackPillSprite,
            Sprite fillPillSprite,
            TMP_FontAsset font,
            Color accentColor,
            bool useFilledBar,
            out Image iconImage,
            out TextMeshProUGUI valueLabel)
        {
            GameObject rowGo = new GameObject(rowName, typeof(RectTransform), typeof(HorizontalLayoutGroup));
            rowGo.layer = 5;
            rowGo.transform.SetParent(parent, false);

            HorizontalLayoutGroup hlg = rowGo.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 8f;
            hlg.childAlignment = TextAnchor.MiddleLeft;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = false;
            hlg.childForceExpandHeight = false;

            GameObject iconContainer = new GameObject("Icon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            iconContainer.layer = 5;
            iconContainer.transform.SetParent(rowGo.transform, false);
            iconImage = iconContainer.GetComponent<Image>();
            iconImage.sprite = iconSprite;
            iconImage.preserveAspect = true;
            iconImage.color = accentColor;
            iconImage.raycastTarget = false;

            LayoutElement iconLe = iconContainer.GetComponent<LayoutElement>();
            iconLe.preferredWidth = 20f;
            iconLe.preferredHeight = 20f;
            iconLe.flexibleWidth = 0f;

            TextMeshProUGUI labelTmp = CreateTmpText("Label", rowGo.transform, labelText, font, 11.5f, FontStyles.Bold, new Color(0.90f, 0.93f, 0.95f, 0.94f), TextAlignmentOptions.MidlineLeft);
            labelTmp.characterSpacing = 3.5f;
            labelTmp.raycastTarget = false;
            LayoutElement labelLe = labelTmp.gameObject.AddComponent<LayoutElement>();
            labelLe.preferredWidth = 66f;
            labelLe.preferredHeight = 22f;
            labelLe.flexibleWidth = 0f;

            GameObject segGroupGo = new GameObject("Segments", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            segGroupGo.layer = 5;
            segGroupGo.transform.SetParent(rowGo.transform, false);

            LayoutElement segGroupLe = segGroupGo.GetComponent<LayoutElement>();
            segGroupLe.flexibleWidth = 1f;
            segGroupLe.preferredHeight = 14f;

            HorizontalLayoutGroup segHlg = segGroupGo.GetComponent<HorizontalLayoutGroup>();
            segHlg.spacing = segmentCount >= 5 ? 5f : 7f;
            segHlg.childAlignment = TextAnchor.MiddleCenter;
            segHlg.childControlWidth = true;
            segHlg.childControlHeight = true;
            segHlg.childForceExpandWidth = true;
            segHlg.childForceExpandHeight = true;

            var fills = new List<Image>(segmentCount);
            for (int i = 0; i < segmentCount; i++)
            {
                Image trackImg = CreateImage($"Segment_{i + 1}", segGroupGo.transform, trackPillSprite, new Color(0.03f, 0.045f, 0.055f, 0.72f), Image.Type.Sliced);
                trackImg.raycastTarget = false;

                Image fillImg = CreateImage(
                    "Fill",
                    trackImg.transform,
                    fillPillSprite,
                    accentColor,
                    useFilledBar ? Image.Type.Filled : Image.Type.Sliced);

                fillImg.raycastTarget = false;
                if (useFilledBar)
                {
                    fillImg.fillMethod = Image.FillMethod.Horizontal;
                    fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
                    fillImg.fillAmount = 1f;
                }

                StretchFull(fillImg.rectTransform, 1.5f, 1.5f, 1.5f, 1.5f);
                fills.Add(fillImg);
            }

            valueLabel = CreateTmpText("Value", rowGo.transform, $"{segmentCount}/{segmentCount}", font, 10.5f, FontStyles.Bold, new Color(0.62f, 0.70f, 0.76f, 0.88f), TextAlignmentOptions.MidlineRight);
            valueLabel.raycastTarget = false;
            LayoutElement valLe = valueLabel.gameObject.AddComponent<LayoutElement>();
            valLe.preferredWidth = 26f;
            valLe.preferredHeight = 20f;
            valLe.flexibleWidth = 0f;

            return fills;
        }

        private static void IntegrateIntoSimulareVR(
            GameObject hudPrefab,
            GameObject waterBottlePrefab,
            VolumeProfile criticalProfile,
            bool interactive)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            bool needToOpenSimulareVR = activeScene.path != ScenePath;

            if (needToOpenSimulareVR)
            {
                if (activeScene.isDirty && !interactive)
                {
                    Debug.LogWarning("[SetupSurvivalSystem] Scena curentă are modificări nesalvate. Deschide SimulareVR.unity și rulează Tools > Compass Run > Setup Survival System.");
                    return;
                }

                if (activeScene.isDirty && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;

                activeScene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            XROrigin xrOrigin = Object.FindAnyObjectByType<XROrigin>();
            ContinuousMoveProvider moveProvider = xrOrigin != null
                ? xrOrigin.GetComponentInChildren<ContinuousMoveProvider>(true)
                : Object.FindAnyObjectByType<ContinuousMoveProvider>();
            Camera mainCam = xrOrigin != null && xrOrigin.Camera != null ? xrOrigin.Camera : Camera.main;

            // 1. Activăm Post-Processing pe Main Camera (URP)
            if (mainCam != null)
            {
                UniversalAdditionalCameraData camData = mainCam.GetComponent<UniversalAdditionalCameraData>();
                if (camData == null)
                    camData = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();

                if (!camData.renderPostProcessing)
                {
                    camData.renderPostProcessing = true;
                    EditorUtility.SetDirty(camData);
                }
            }

            // 2. Asigurăm un EventSystem compatibil VR Raycast + Mouse Click (XRUIInputModule)
            EventSystem eventSystem = Object.FindAnyObjectByType<EventSystem>();
            if (eventSystem == null)
            {
                GameObject esGo = new GameObject("EventSystem");
                eventSystem = esGo.AddComponent<EventSystem>();
                XRUIInputModule xrUiModule = esGo.AddComponent<XRUIInputModule>();
                xrUiModule.enableXRInput = true;
                xrUiModule.enableMouseInput = true;
                xrUiModule.enableTouchInput = true;
                xrUiModule.enableBuiltinActionsAsFallback = true;
            }
            else if (eventSystem.GetComponent<XRUIInputModule>() == null)
            {
                foreach (BaseInputModule mod in eventSystem.GetComponents<BaseInputModule>())
                    mod.enabled = false;

                XRUIInputModule xrUiModule = eventSystem.gameObject.AddComponent<XRUIInputModule>();
                xrUiModule.enableXRInput = true;
                xrUiModule.enableMouseInput = true;
                xrUiModule.enableTouchInput = true;
                xrUiModule.enableBuiltinActionsAsFallback = true;
            }

            // 3. Creăm sau actualizăm obiectul dedicat SurvivalSystem (Manager + CriticalEffects + Volume)
            GameObject survivalRoot = GameObject.Find("SurvivalSystem");
            if (survivalRoot == null)
                survivalRoot = new GameObject("SurvivalSystem");

            SurvivalManager manager = survivalRoot.GetComponent<SurvivalManager>();
            if (manager == null)
                manager = survivalRoot.AddComponent<SurvivalManager>();

            SerializedObject managerSo = new SerializedObject(manager);
            managerSo.FindProperty("xrOrigin").objectReferenceValue = xrOrigin;
            managerSo.FindProperty("moveProvider").objectReferenceValue = moveProvider;
            managerSo.FindProperty("playerCamera").objectReferenceValue = mainCam;
            managerSo.FindProperty("staminaDrainPerSecond").floatValue = 0.1f;
            managerSo.FindProperty("staminaRegenPerSecond").floatValue = 0.3f;
            managerSo.FindProperty("staminaRegenDelay").floatValue = 0f;
            managerSo.FindProperty("minStaminaToStartSprint").floatValue = 0.05f;
            managerSo.FindProperty("movementDetectionThreshold").floatValue = 0.05f;
            managerSo.FindProperty("sprintSpeedMultiplier").floatValue = 1.8f;
            managerSo.FindProperty("maxThirst").floatValue = 5f;
            managerSo.FindProperty("thirstTickSeconds").floatValue = 90f;
            managerSo.FindProperty("dehydrationDamageSeconds").floatValue = 120f;
            managerSo.FindProperty("thirstCriticalThreshold").floatValue = 1f;
            managerSo.ApplyModifiedPropertiesWithoutUndo();

            Transform volTransform = survivalRoot.transform.Find("SurvivalCriticalVolume");
            GameObject volGo = volTransform != null ? volTransform.gameObject : new GameObject("SurvivalCriticalVolume");
            volGo.transform.SetParent(survivalRoot.transform, false);

            Volume criticalVolume = volGo.GetComponent<Volume>();
            if (criticalVolume == null)
                criticalVolume = volGo.AddComponent<Volume>();
            criticalVolume.isGlobal = true;
            criticalVolume.priority = 100f;
            criticalVolume.weight = 0f;
            criticalVolume.sharedProfile = criticalProfile;
            criticalVolume.enabled = false;

            SurvivalCriticalEffects criticalEffects = survivalRoot.GetComponent<SurvivalCriticalEffects>();
            if (criticalEffects == null)
                criticalEffects = survivalRoot.AddComponent<SurvivalCriticalEffects>();

            SerializedObject effectsSo = new SerializedObject(criticalEffects);
            effectsSo.FindProperty("survivalManager").objectReferenceValue = manager;
            effectsSo.FindProperty("targetCamera").objectReferenceValue = mainCam;
            effectsSo.FindProperty("criticalVolume").objectReferenceValue = criticalVolume;
            effectsSo.ApplyModifiedPropertiesWithoutUndo();

            // 4. Instanțiem (sau înlocuim curat) prefab-ul Assets/Prefabs/UI/SurvivalHUD.prefab (Stânga + Dreapta Sete + Game Over)
            GameObject existingHud = GameObject.Find("SurvivalHUD");
            if (existingHud != null)
                Object.DestroyImmediate(existingHud);

            GameObject hudInstance = (GameObject)PrefabUtility.InstantiatePrefab(hudPrefab, activeScene);
            hudInstance.name = "SurvivalHUD";

            SurvivalHUDController hudCtrl = hudInstance.GetComponent<SurvivalHUDController>();
            if (hudCtrl != null)
            {
                SerializedObject hudCtrlSo = new SerializedObject(hudCtrl);
                hudCtrlSo.FindProperty("survivalManager").objectReferenceValue = manager;
                hudCtrlSo.ApplyModifiedPropertiesWithoutUndo();
            }

            ThirstHUDController thirstCtrl = hudInstance.GetComponent<ThirstHUDController>();
            if (thirstCtrl != null)
            {
                SerializedObject thirstCtrlSo = new SerializedObject(thirstCtrl);
                thirstCtrlSo.FindProperty("survivalManager").objectReferenceValue = manager;
                thirstCtrlSo.ApplyModifiedPropertiesWithoutUndo();
            }

            // Conectăm camera pe AMBELE ancore (stânga-jos + dreapta-jos)
            SurvivalHUDAnchor[] anchors = hudInstance.GetComponentsInChildren<SurvivalHUDAnchor>(true);
            foreach (SurvivalHUDAnchor anchor in anchors)
            {
                SerializedObject anchorSo = new SerializedObject(anchor);
                anchorSo.FindProperty("targetCamera").objectReferenceValue = mainCam;
                anchorSo.ApplyModifiedPropertiesWithoutUndo();
            }

            SurvivalGameOverUI gameOverUi = hudInstance.GetComponentInChildren<SurvivalGameOverUI>(true);
            if (gameOverUi != null)
            {
                CompassRun.Course.CourseSession courseSession = Object.FindAnyObjectByType<CompassRun.Course.CourseSession>();
                SerializedObject goUiSo = new SerializedObject(gameOverUi);
                goUiSo.FindProperty("survivalManager").objectReferenceValue = manager;
                goUiSo.FindProperty("criticalEffects").objectReferenceValue = criticalEffects;
                SerializedProperty csProp = goUiSo.FindProperty("courseSession");
                if (csProp != null) csProp.objectReferenceValue = courseSession;
                goUiSo.FindProperty("targetCamera").objectReferenceValue = mainCam;
                goUiSo.ApplyModifiedPropertiesWithoutUndo();

                Canvas goCanvas = gameOverUi.GetComponent<Canvas>();
                if (goCanvas != null && mainCam != null)
                    goCanvas.worldCamera = mainCam;
            }

            // 5. Plasăm sticla de apă 3D interactivă pe masa din Start (copil al lui Start pentru a se muta automat cu TrailGenerator)
            PlaceWaterBottleOnStartTable(activeScene, waterBottlePrefab, manager, mainCam);

            EditorSceneManager.MarkSceneDirty(activeScene);
            EditorSceneManager.SaveScene(activeScene);
        }

        private static void PlaceWaterBottleOnStartTable(
            Scene activeScene,
            GameObject waterBottlePrefab,
            SurvivalManager manager,
            Camera mainCam)
        {
            if (waterBottlePrefab == null)
                return;

            // Eliminăm eventuala sticlă anterioară pentru idempotență curată
            WaterBottle[] existingBottles = Object.FindObjectsByType<WaterBottle>(FindObjectsInactive.Include);
            foreach (WaterBottle old in existingBottles)
            {
                if (old != null)
                    Object.DestroyImmediate(old.gameObject);
            }

            GameObject startGo = GameObject.Find("Start");
            Transform startTransform = startGo != null ? startGo.transform : null;
            Transform tableTransform = startTransform != null ? startTransform.Find("masa") : null;
            if (tableTransform == null)
            {
                GameObject masaGo = GameObject.Find("masa");
                if (masaGo != null)
                    tableTransform = masaGo.transform;
            }

            GameObject bottleInstance = (GameObject)PrefabUtility.InstantiatePrefab(waterBottlePrefab, activeScene);
            bottleInstance.name = "WaterBottle";

            if (startTransform != null)
                bottleInstance.transform.SetParent(startTransform, worldPositionStays: true);

            if (tableTransform != null)
            {
                // Ne asigurăm că masa are collider ca sticla să stea stabilă
                if (tableTransform.GetComponentInChildren<Collider>(true) == null)
                    tableTransform.gameObject.AddComponent<BoxCollider>();

                Bounds tableBounds = ComputeHierarchyBounds(tableTransform);
                Vector3 chosenWorldPos = FindFreeSpotOnTable(tableTransform, startTransform, tableBounds);
                bottleInstance.transform.position = chosenWorldPos;
                bottleInstance.transform.rotation = Quaternion.identity;
                bottleInstance.transform.localScale = Vector3.one * 1.2f;
            }
            else if (startTransform != null)
            {
                bottleInstance.transform.localPosition = new Vector3(22.86f, -8.375f, -6.08f);
                bottleInstance.transform.localRotation = Quaternion.identity;
                bottleInstance.transform.localScale = Vector3.one * 1.2f;
            }

            WaterBottle bottleComp = bottleInstance.GetComponent<WaterBottle>();
            if (bottleComp != null)
            {
                SerializedObject bSo = new SerializedObject(bottleComp);
                bSo.FindProperty("survivalManager").objectReferenceValue = manager;
                bSo.FindProperty("playerCamera").objectReferenceValue = mainCam;
                bSo.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static Bounds ComputeHierarchyBounds(Transform target)
        {
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++)
                    b.Encapsulate(renderers[i].bounds);
                return b;
            }

            Collider[] colliders = target.GetComponentsInChildren<Collider>(true);
            if (colliders.Length > 0)
            {
                Bounds b = colliders[0].bounds;
                for (int i = 1; i < colliders.Length; i++)
                    b.Encapsulate(colliders[i].bounds);
                return b;
            }

            return new Bounds(target.position, new Vector3(0.8f, 0.8f, 1.4f));
        }

        private static Vector3 FindFreeSpotOnTable(Transform tableTransform, Transform startTransform, Bounds tableBounds)
        {
            // Colectăm pozițiile obiectelor de inventar deja aflate pe masă și limitele lor pe blat
            var obstacleXZ = new List<Vector2>();
            float itemMinX = float.MaxValue, itemMaxX = float.MinValue;
            float itemMinZ = float.MaxValue, itemMaxZ = float.MinValue;

            if (startTransform != null)
            {
                for (int i = 0; i < startTransform.childCount; i++)
                {
                    Transform child = startTransform.GetChild(i);
                    if (child == null || child == tableTransform || child.name == "WaterBottle" || child.name == "casuta" || child.name == "checkpoint")
                        continue;

                    Bounds childBounds = ComputeHierarchyBounds(child);
                    if (childBounds.center.x >= tableBounds.min.x - 0.35f && childBounds.center.x <= tableBounds.max.x + 0.35f &&
                        childBounds.center.z >= tableBounds.min.z - 0.35f && childBounds.center.z <= tableBounds.max.z + 0.35f)
                    {
                        Vector2 p = new Vector2(childBounds.center.x, childBounds.center.z);
                        obstacleXZ.Add(p);
                        itemMinX = Mathf.Min(itemMinX, p.x);
                        itemMaxX = Mathf.Max(itemMaxX, p.x);
                        itemMinZ = Mathf.Min(itemMinZ, p.y);
                        itemMaxZ = Mathf.Max(itemMaxZ, p.y);
                    }
                }
            }

            // Folosim zona interioară a amprentei confirmate a obiectelor de pe blat (departe de margini)
            float searchMinX = obstacleXZ.Count >= 2
                ? Mathf.Lerp(itemMinX, itemMaxX, 0.15f)
                : tableBounds.center.x - tableBounds.extents.x * 0.40f;
            float searchMaxX = obstacleXZ.Count >= 2
                ? Mathf.Lerp(itemMinX, itemMaxX, 0.80f)
                : tableBounds.center.x + tableBounds.extents.x * 0.40f;
            float searchMinZ = obstacleXZ.Count >= 2
                ? Mathf.Lerp(itemMinZ, itemMaxZ, 0.15f)
                : tableBounds.center.z - tableBounds.extents.z * 0.45f;
            float searchMaxZ = obstacleXZ.Count >= 2
                ? Mathf.Lerp(itemMinZ, itemMaxZ, 0.85f)
                : tableBounds.center.z + tableBounds.extents.z * 0.45f;

            Collider[] tableColliders = tableTransform.GetComponentsInChildren<Collider>(true);
            float surfaceFallbackY = tableBounds.max.y + 0.004f;

            // Grilă densă în interiorul zonei utile a blatului, verificată prin Raycast direct pe Collider-ul mesei
            Vector3 bestWorldPos = new Vector3(
                Mathf.Lerp(searchMinX, searchMaxX, 0.28f),
                surfaceFallbackY,
                Mathf.Lerp(searchMinZ, searchMaxZ, 0.20f));
            float bestScore = float.MinValue;

            const int gridSteps = 7;
            for (int gx = 0; gx <= gridSteps; gx++)
            {
                float tx = gx / (float)gridSteps;
                float cx = Mathf.Lerp(searchMinX, searchMaxX, tx);

                for (int gz = 0; gz <= gridSteps; gz++)
                {
                    float tz = gz / (float)gridSteps;
                    float cz = Mathf.Lerp(searchMinZ, searchMaxZ, tz);

                    // Verificăm prin Raycast vertical dacă punctul (cx, cz) lovește efectiv blatul superior plat al mesei
                    float hitY = surfaceFallbackY;
                    bool hitTopSurface = false;
                    Ray downRay = new Ray(new Vector3(cx, tableBounds.max.y + 0.6f, cz), Vector3.down);
                    foreach (Collider col in tableColliders)
                    {
                        if (col != null && col.enabled && col.Raycast(downRay, out RaycastHit hit, 1.2f))
                        {
                            if (hit.normal.y > 0.85f && hit.point.y >= tableBounds.max.y - 0.08f)
                            {
                                hitY = hit.point.y + 0.004f;
                                hitTopSurface = true;
                                break;
                            }
                        }
                    }

                    if (tableColliders.Length > 0 && !hitTopSurface)
                        continue;

                    float nearestObs = float.MaxValue;
                    foreach (Vector2 obs in obstacleXZ)
                        nearestObs = Mathf.Min(nearestObs, Vector2.Distance(new Vector2(cx, cz), obs));

                    // Preferăm un loc aerisit din interiorul central-față al mesei, vizibil imediat pentru jucător
                    float centerBonus = (1f - Mathf.Abs(tx - 0.35f)) * 0.06f;
                    float frontBonus = (1f - tz) * 0.05f;
                    float score = nearestObs + centerBonus + frontBonus;
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestWorldPos = new Vector3(cx, hitY, cz);
                    }
                }
            }

            return bestWorldPos;
        }

        private static void EnsureSceneInBuildSettings(string path)
        {
            List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == path))
                return;

            scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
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

        private static void AssignImageList(SerializedProperty listProp, List<Image> images)
        {
            listProp.arraySize = images.Count;
            for (int i = 0; i < images.Count; i++)
                listProp.GetArrayElementAtIndex(i).objectReferenceValue = images[i];
        }
    }
}
