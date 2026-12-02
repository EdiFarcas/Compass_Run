using System.IO;
using CompassRun.Inventory;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CompassRun.Editor
{
    /// <summary>
    /// Optional Editor tool (Tools > Compass Run > Setup Inventory Hotbar UI) that bakes
    /// crisp anti-aliased sprites into Assets/Prefabs/UI/Sprites/, builds
    /// Assets/Prefabs/UI/InventoryHUD.prefab, and connects it to VRInventory in the active scene.
    /// Note: VRInventory also auto-builds the exact same UI at runtime if this tool hasn't been run.
    /// </summary>
    public static class SetupInventoryUI
    {
        private const string UiPrefabFolder = "Assets/Prefabs/UI";
        private const string SpritesFolder = "Assets/Prefabs/UI/Sprites";
        private const string PrefabPath = "Assets/Prefabs/UI/InventoryHUD.prefab";
        private const string TmpFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        [MenuItem("Tools/Compass Run/Setup Inventory Hotbar UI")]
        public static void RunSetupFromMenu()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[SetupInventoryUI] Oprește Play Mode înainte de a rula setup-ul.");
                return;
            }

            EnsureFolder("Assets/Prefabs");
            EnsureFolder(UiPrefabFolder);
            EnsureFolder(SpritesFolder);

            Sprite dockBg = CreateAndImportSprite(
                SpritesFolder + "/Inventory_Dock_Bg.png",
                InventoryUISpriteGenerator.CreateRoundedRectTexture(128, 128, 22f),
                new Vector4(28f, 28f, 28f, 28f));

            Sprite dockBorder = CreateAndImportSprite(
                SpritesFolder + "/Inventory_Dock_Border.png",
                InventoryUISpriteGenerator.CreateRoundedRectTexture(128, 128, 22f, 2.2f, outlineOnly: true),
                new Vector4(28f, 28f, 28f, 28f));

            Sprite slotBg = CreateAndImportSprite(
                SpritesFolder + "/Inventory_Slot_Bg.png",
                InventoryUISpriteGenerator.CreateRoundedRectTexture(128, 128, 18f),
                new Vector4(24f, 24f, 24f, 24f));

            Sprite slotBorder = CreateAndImportSprite(
                SpritesFolder + "/Inventory_Slot_Border.png",
                InventoryUISpriteGenerator.CreateRoundedRectTexture(128, 128, 18f, 3.2f, outlineOnly: true),
                new Vector4(24f, 24f, 24f, 24f));

            Sprite accentPill = CreateAndImportSprite(
                SpritesFolder + "/Inventory_Accent_Pill.png",
                InventoryUISpriteGenerator.CreateRoundedRectTexture(64, 64, 16f),
                new Vector4(18f, 12f, 18f, 12f));

            Sprite equippedDot = CreateAndImportSprite(
                SpritesFolder + "/Inventory_Equipped_Dot.png",
                InventoryUISpriteGenerator.CreateCircleTexture(48),
                Vector4.zero);

            Sprite compassIcon = CreateAndImportSprite(
                SpritesFolder + "/Icon_Item_Compass.png",
                InventoryUISpriteGenerator.CreateCompassIconTexture(96),
                Vector4.zero);

            Sprite mapIcon = CreateAndImportSprite(
                SpritesFolder + "/Icon_Item_Map.png",
                InventoryUISpriteGenerator.CreateMapIconTexture(96),
                Vector4.zero);

            Sprite whistleIcon = CreateAndImportSprite(
                SpritesFolder + "/Icon_Item_Whistle.png",
                InventoryUISpriteGenerator.CreateWhistleIconTexture(96),
                Vector4.zero);

            Sprite sprayIcon = CreateAndImportSprite(
                SpritesFolder + "/Icon_Item_Spray.png",
                InventoryUISpriteGenerator.CreateSprayIconTexture(96),
                Vector4.zero);

            Sprite ringIcon = CreateAndImportSprite(
                SpritesFolder + "/Icon_Item_Ring.png",
                InventoryUISpriteGenerator.CreateRingIconTexture(96),
                Vector4.zero);

            Sprite genericIcon = CreateAndImportSprite(
                SpritesFolder + "/Icon_Item_Generic.png",
                InventoryUISpriteGenerator.CreateGenericItemIconTexture(96),
                Vector4.zero);

            TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpFontPath);
            if (fontAsset == null)
                fontAsset = TMP_Settings.defaultFontAsset;

            VRInventory existingInventory = Object.FindAnyObjectByType<VRInventory>();
            int slotCount = existingInventory != null ? Mathf.Clamp(existingInventory.slotCount, 1, 9) : 5;

            InventoryHotbarUI built = InventoryHotbarUI.BuildHotbarHierarchy(
                initialSlotCount: slotCount,
                font: fontAsset,
                dockBg: dockBg,
                dockBorder: dockBorder,
                slotBg: slotBg,
                slotBorder: slotBorder,
                accentPill: accentPill,
                equippedDot: equippedDot,
                compassIcon: compassIcon,
                mapIcon: mapIcon,
                whistleIcon: whistleIcon,
                sprayIcon: sprayIcon,
                ringIcon: ringIcon,
                genericIcon: genericIcon,
                showHints: true);

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(built.gameObject, PrefabPath);
            Object.DestroyImmediate(built.gameObject);

            // Integrare curată în scena activă curentă (fără a pierde modificările nesalvate ale utilizatorului)
            Scene activeScene = SceneManager.GetActiveScene();
            GameObject existingHud = GameObject.Find("InventoryHUD");
            if (existingHud != null)
                Object.DestroyImmediate(existingHud);

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(savedPrefab, activeScene);
            instance.name = "InventoryHUD";

            XROrigin xrOrigin = Object.FindAnyObjectByType<XROrigin>();
            Camera mainCam = xrOrigin != null && xrOrigin.Camera != null ? xrOrigin.Camera : Camera.main;

            InventoryHotbarAnchor anchor = instance.GetComponentInChildren<InventoryHotbarAnchor>(true);
            if (anchor != null && mainCam != null)
            {
                SerializedObject anchorSo = new SerializedObject(anchor);
                anchorSo.FindProperty("targetCamera").objectReferenceValue = mainCam;
                anchorSo.ApplyModifiedPropertiesWithoutUndo();
            }

            Canvas canvas = instance.GetComponentInChildren<Canvas>(true);
            if (canvas != null && mainCam != null)
                canvas.worldCamera = mainCam;

            InventoryHotbarUI hotbarUi = instance.GetComponent<InventoryHotbarUI>();
            if (existingInventory != null && hotbarUi != null)
            {
                Undo.RecordObject(existingInventory, "Wire InventoryHUD to VRInventory");
                existingInventory.hotbarUI = hotbarUi;
                existingInventory.useRobloxHotbarUI = true;
                EditorUtility.SetDirty(existingInventory);
            }

            EditorSceneManager.MarkSceneDirty(activeScene);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[SetupInventoryUI] Prefab-ul InventoryHUD (Assets/Prefabs/UI/InventoryHUD.prefab) și sprite-urile Roblox-style au fost create și conectate în scena activă! Salvează scena (Ctrl+S).");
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

        private static Sprite CreateAndImportSprite(string assetPath, Texture2D generatedTex, Vector4 border)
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
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
        }
    }
}
