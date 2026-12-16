using System.IO;
using CompassRun.Obstacles;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class SetupStumbleObstacle
{
    private const string ScenePath = "Assets/Scenes/SimulareVR.unity";
    private const string LogModelPath = "Assets/Models/DeadTreeTrunk02/dead_tree_trunk_02_2k.fbx";
    private const string FallbackModelPath = "Assets/Models/Bustean.fbx";
    private const string DiffuseTexPath = "Assets/Models/DeadTreeTrunk02/textures/dead_tree_trunk_02_diff_2k.jpg";
    private const string NormalTexPath = "Assets/Models/DeadTreeTrunk02/textures/dead_tree_trunk_02_nor_gl_2k.jpg";
    private const string MaterialPath = "Assets/Models/DeadTreeTrunk02/Mat_DeadTreeTrunk02.mat";
    private const string PrefabDir = "Assets/Prefabs";
    private const string PrefabPath = "Assets/Prefabs/StumbleLog.prefab";
    private const string LegacyPrefabPath = "Assets/Prefabs/Obstacles/StumbleLog.prefab";
    private const string AudioPath = "Assets/Audio/Obstacles/StumbleWood.wav";

    [InitializeOnLoadMethod]
    private static void EnsurePrefabCreatedOnImport()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) != null)
                return;

            if (AssetDatabase.LoadAssetAtPath<GameObject>(LogModelPath) == null)
                return;

            EnsureCleanLogPrefab();
            Debug.Log("[SetupStumbleObstacle] Prefab creat automat: " + PrefabPath + " (Dead Tree Trunk 02).");
        };
    }

    [MenuItem("Tools/Compass Run/Setup Stumble Obstacle")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogWarning("[SetupStumbleObstacle] Oprește Play Mode înainte de setup.");
            return;
        }

        GameObject prefab = EnsureCleanLogPrefab();
        AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(AudioPath);

        if (EditorSceneManager.GetActiveScene().path != ScenePath)
        {
            if (EditorSceneManager.GetActiveScene().isDirty)
            {
                Debug.LogWarning("[SetupStumbleObstacle] Salvează scena curentă înainte de a deschide SimulareVR.unity.");
                return;
            }
            EditorSceneManager.OpenScene(ScenePath);
        }

        var generator = Object.FindAnyObjectByType<TrailGenerator>();
        if (generator == null)
        {
            Debug.LogError("[SetupStumbleObstacle] Nu am găsit TrailGenerator în SimulareVR.unity.");
            return;
        }

        Undo.RecordObject(generator, "Configure Stumble Log Obstacle on TrailGenerator");
        generator.spawnStumbleLog = true;
        generator.stumbleLogLength = 2.4f;
        generator.stumbleLogDiameter = 0.45f;
        if (prefab != null) generator.stumbleLogPrefab = prefab;
        if (clip != null) generator.stumbleSoundClip = clip;
        EditorUtility.SetDirty(generator);

        var origin = Object.FindAnyObjectByType<XROrigin>();
        if (origin != null)
        {
            var stumbleController = origin.GetComponent<PlayerStumbleController>();
            if (stumbleController == null)
                stumbleController = Undo.AddComponent<PlayerStumbleController>(origin.gameObject);

            var so = new SerializedObject(stumbleController);
            if (clip != null)
                so.FindProperty("defaultStumbleClip").objectReferenceValue = clip;
            so.FindProperty("timePenaltySeconds").floatValue = 15f;
            so.FindProperty("slowdownMultiplier").floatValue = 0.30f;
            so.FindProperty("slowdownDuration").floatValue = 1.6f;
            so.FindProperty("recoveryDuration").floatValue = 0.5f;
            so.FindProperty("enableCameraDip").boolValue = true;
            so.FindProperty("cameraDipDepth").floatValue = 0.42f;
            so.FindProperty("enableVignette").boolValue = true;
            so.FindProperty("vignettePeakIntensity").floatValue = 0.68f;
            so.FindProperty("audioVolume").floatValue = 1f;
            so.FindProperty("handAnimationDuration").floatValue = 0.92f;
            so.FindProperty("handPeakPositionOffset").vector3Value = new Vector3(0.11f, -0.14f, 0.24f);
            so.FindProperty("handPeakEulerOffset").vector3Value = new Vector3(42f, 18f, 24f);
            so.FindProperty("defaultHazardMessage").stringValue = "Te-ai împiedicat de buștean! +15s penalizare. Încetinește și ocolește obstacolul!";
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(stumbleController);
        }

        // Eliminăm vechiul prefab din subfolderul Obstacles dacă a fost înlocuit cu Assets/Prefabs/StumbleLog.prefab
        if (AssetDatabase.LoadAssetAtPath<GameObject>(LegacyPrefabPath) != null)
            AssetDatabase.DeleteAsset(LegacyPrefabPath);

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();

        Debug.Log("[SetupStumbleObstacle] Setup complet: Assets/Prefabs/StumbleLog.prefab (Dead Tree Trunk 02), Mat_DeadTreeTrunk02, StumbleWood.wav, TrailGenerator și PlayerStumbleController au fost configurate și salvate în SimulareVR.unity.");
    }

    private static Material EnsureBarkMaterial()
    {
        // Configurăm normal map-ul ca TextureImporterType.NormalMap pentru iluminare URP corectă
        if (AssetImporter.GetAtPath(NormalTexPath) is TextureImporter normalImporter &&
            normalImporter.textureType != TextureImporterType.NormalMap)
        {
            normalImporter.textureType = TextureImporterType.NormalMap;
            normalImporter.SaveAndReimport();
        }

        Texture2D diffuse = AssetDatabase.LoadAssetAtPath<Texture2D>(DiffuseTexPath);
        Texture2D normal = AssetDatabase.LoadAssetAtPath<Texture2D>(NormalTexPath);
        if (diffuse == null)
            return null;

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat == null)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(urpLit);
            mat.name = "Mat_DeadTreeTrunk02";
            AssetDatabase.CreateAsset(mat, MaterialPath);
        }

        mat.SetTexture("_BaseMap", diffuse);
        mat.SetTexture("_MainTex", diffuse);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_Metallic", 0f);
        mat.SetFloat("_Smoothness", 0.16f);

        if (normal != null)
        {
            mat.SetTexture("_BumpMap", normal);
            mat.SetFloat("_BumpScale", 1.0f);
            mat.EnableKeyword("_NORMALMAP");
        }

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();
        return mat;
    }

    private static GameObject EnsureCleanLogPrefab()
    {
        GameObject modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(LogModelPath);
        bool usingDeadTreeTrunk = modelAsset != null;
        if (modelAsset == null)
            modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(FallbackModelPath);

        if (modelAsset == null)
        {
            Debug.LogWarning($"[SetupStumbleObstacle] Nu am găsit {LogModelPath}; se va folosi fallback-ul din scenă.");
            return AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        }

        Directory.CreateDirectory(PrefabDir);
        Material barkMat = usingDeadTreeTrunk ? EnsureBarkMaterial() : null;

        GameObject root = new GameObject("StumbleLog");
        GameObject visual = Object.Instantiate(modelAsset, root.transform);
        visual.name = "DeadTreeTrunk02_Mesh";

        // Eliminăm eventualele camere, lumini sau collider-e solide din FBX
        foreach (Camera cam in visual.GetComponentsInChildren<Camera>(true))
            Object.DestroyImmediate(cam.gameObject);
        foreach (Light lightComp in visual.GetComponentsInChildren<Light>(true))
            Object.DestroyImmediate(lightComp.gameObject);
        foreach (AudioListener listener in visual.GetComponentsInChildren<AudioListener>(true))
            Object.DestroyImmediate(listener);
        foreach (Collider col in visual.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(col);

        if (barkMat != null)
        {
            foreach (MeshRenderer mr in visual.GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] mats = new Material[mr.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++)
                    mats[i] = barkMat;
                mr.sharedMaterials = mats;
            }
        }

        // Pre-normalizăm orientarea și scala în prefab (2.4m lungime pe X, așezat curat pe sol)
        // ca să arate perfect și dacă este tras manual în scenă
        var tempObstacle = root.AddComponent<StumbleLogObstacle>();
        tempObstacle.Configure(2.4f, 0.45f, -1f, null, visual);
        Object.DestroyImmediate(tempObstacle);
        var tempBox = root.GetComponent<BoxCollider>();
        if (tempBox != null)
            Object.DestroyImmediate(tempBox);

        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.Refresh();
        return savedPrefab;
    }
}
