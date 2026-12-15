using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CompassRun.Hands;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace CompassRun.Editor
{
    /// <summary>
    /// Builds the textured, 16-bone rigged Left & Right 3D hands from Assets/Models/hands/mana.fbx,
    /// generates real Unity AnimationClips & AnimatorControllers (Idle / Grip / Trigger / Grip+Trigger),
    /// replaces the XR controller visuals in SimulareVR.unity without modifying Starter Assets prefabs,
    /// and configures credible Left/Right/Socket grab attach poses for all 6 grabbable objects.
    /// </summary>
    [InitializeOnLoad]
    public static class SetupAnimatedHands
    {
        static SetupAnimatedHands()
        {
            EditorApplication.delayCall += AutoUpgradeIfOutdated;
        }

        private static void AutoUpgradeIfOutdated()
        {
            if (Application.isBatchMode || Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            Mesh rightMesh = AssetDatabase.LoadAssetAtPath<Mesh>(RightMeshPath);
            bool handsNeedUpgrade = rightMesh != null && rightMesh.bounds.size.z > 0.16f;
            bool fbxNewerThanRig = File.Exists(HandFbxPath) && File.Exists(RightMeshPath) &&
                File.GetLastWriteTimeUtc(HandFbxPath) > File.GetLastWriteTimeUtc(RightMeshPath);

            Scene active = SceneManager.GetActiveScene();
            GameObject harta = active.path == ScenePath ? GameObject.Find("Harta") : null;
            bool mapNeedsShrink = harta != null && harta.transform.localScale.x > 0.40f;
            GameObject rightHand = active.path == ScenePath ? GameObject.Find("RightHandVisual") : null;
            bool handsNeedSpread = rightHand != null && rightHand.transform.localPosition.x < 0.05f;

            if (!handsNeedUpgrade && !fbxNewerThanRig && !mapNeedsShrink && !handsNeedSpread)
                return;

            if (active.path == ScenePath && !active.isDirty)
            {
                RunFullSetup();
            }
            else
            {
                Debug.Log("[SetupAnimatedHands] Rulează Tools > Compass Run > Setup Animated Hands pentru a aplica actualizările mâinilor și dimensiunea redusă a hărții.");
            }
        }
        private const string ScenePath = "Assets/Scenes/SimulareVR.unity";
        private const string HandsFolder = "Assets/Models/hands";
        private const string AnimFolder = "Assets/Models/hands/Animations";
        private const string PrefabsFolder = "Assets/Prefabs/Hands";
        private const string HandFbxPath = HandsFolder + "/mana.fbx";
        private const string SkinTexturePath = HandsFolder + "/Hand_Skin_Albedo.png";
        private const string HandMaterialPath = HandsFolder + "/M_PlayerHand.mat";
        private const string RightMeshPath = HandsFolder + "/RightHand_Rigged.asset";
        private const string LeftMeshPath = HandsFolder + "/LeftHand_Rigged.asset";
        private const string RightControllerPath = AnimFolder + "/HandAnimator_Right.controller";
        private const string LeftControllerPath = AnimFolder + "/HandAnimator_Left.controller";
        private const string RightPrefabPath = PrefabsFolder + "/RightHandVisual.prefab";
        private const string LeftPrefabPath = PrefabsFolder + "/LeftHandVisual.prefab";
        private const string WaterBottlePrefabPath = "Assets/Prefabs/Items/WaterBottle.prefab";

        // Scale from mana.fbx raw mesh units (length ~4.46) to sleek first-person VR hand (~14.3 cm)
        private const float HandScale = 0.032f;
        // Downward + outward lateral offset so hands sit lower and comfortably wider apart in the player's view
        // (applied equally to each hand visual & its Near-Far Interactor/attach so grabbing stays 100% aligned)
        private const float HandVerticalOffset = -0.075f;
        private const float HandLateralSpread = 0.075f;
        // Center of the curled grip pocket in canonical right-hand flat space (palm=-Y, fingers=+Z, thumb=-X)
        private static readonly Vector3 CanonicalGripCenter = new Vector3(0.02f, -0.32f, 1.15f);

        private static readonly string[] BoneNames =
        {
            "Wrist",
            "Thumb_1", "Thumb_2", "Thumb_3",
            "Index_1", "Index_2", "Index_3",
            "Middle_1", "Middle_2", "Middle_3",
            "Ring_1", "Ring_2", "Ring_3",
            "Pinky_1", "Pinky_2", "Pinky_3"
        };

        private static readonly int[] BoneParents =
        {
            -1,
            0, 1, 2,
            0, 4, 5,
            0, 7, 8,
            0, 10, 11,
            0, 13, 14
        };

        // 16 anatomical bone positions in canonical Right-Hand flat space (thumb = -X, pinky = +X, palm = -Y, fingers = +Z)
        private static readonly Vector3[] CanonicalRightBones =
        {
            new Vector3( 0.00f, 0.14f, -0.80f), // 0 Wrist
            new Vector3(-0.82f, 0.10f,  0.22f), // 1 Thumb_1 (CMC)
            new Vector3(-1.12f, 0.15f,  0.74f), // 2 Thumb_2 (MCP)
            new Vector3(-1.38f, 0.16f,  1.18f), // 3 Thumb_3 (IP)
            new Vector3(-0.57f, 0.17f,  1.52f), // 4 Index_1 (MCP)
            new Vector3(-0.57f, 0.17f,  2.16f), // 5 Index_2 (PIP)
            new Vector3(-0.57f, 0.17f,  2.68f), // 6 Index_3 (DIP)
            new Vector3(-0.04f, 0.19f,  1.58f), // 7 Middle_1
            new Vector3(-0.04f, 0.19f,  2.26f), // 8 Middle_2
            new Vector3(-0.04f, 0.19f,  2.82f), // 9 Middle_3
            new Vector3( 0.51f, 0.22f,  1.52f), // 10 Ring_1
            new Vector3( 0.51f, 0.22f,  2.16f), // 11 Ring_2
            new Vector3( 0.51f, 0.22f,  2.68f), // 12 Ring_3
            new Vector3( 1.07f, 0.24f,  1.28f), // 13 Pinky_1
            new Vector3( 1.07f, 0.24f,  1.68f), // 14 Pinky_2
            new Vector3( 1.07f, 0.24f,  2.04f), // 15 Pinky_3
        };

        private static readonly Vector3[] CanonicalRightTips =
        {
            new Vector3(-1.62f, 0.16f, 1.56f), // Thumb tip
            new Vector3(-0.57f, 0.17f, 3.20f), // Index tip
            new Vector3(-0.04f, 0.19f, 3.42f), // Middle tip
            new Vector3( 0.51f, 0.22f, 3.22f), // Ring tip
            new Vector3( 1.07f, 0.24f, 2.40f), // Pinky tip
        };

        [MenuItem("Tools/Compass Run/Setup Animated Hands")]
        public static void RunFullSetup()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[SetupAnimatedHands] Stop Play Mode before running setup.");
                return;
            }

            EnsureFolder("Assets/Prefabs");
            EnsureFolder(PrefabsFolder);
            EnsureFolder(AnimFolder);

            // 1. Configure texture & URP Lit skin material + remap mana.fbx
            Texture2D skinTex = ConfigureSkinTexture();
            Material handMat = CreateOrUpdateHandMaterial(skinTex);
            ConfigureHandFbxImporter(handMat);

            // 2. Load source mesh from mana.fbx and generate rigged Right & Left Mesh assets
            Mesh sourceMesh = LoadSourceHandMesh();
            if (sourceMesh == null)
                throw new InvalidOperationException($"Could not load hand mesh from {HandFbxPath}.");

            Mesh rightMesh = BuildAndSaveRiggedMesh(sourceMesh, isLeftHand: false, RightMeshPath);
            Mesh leftMesh = BuildAndSaveRiggedMesh(sourceMesh, isLeftHand: true, LeftMeshPath);

            // 3. Generate real AnimationClips & AnimatorControllers (Grip & Trigger 2D Blend Tree)
            RuntimeAnimatorController rightCtrl = BuildAnimatorController(isLeftHand: false, RightControllerPath);
            RuntimeAnimatorController leftCtrl = BuildAnimatorController(isLeftHand: true, LeftControllerPath);
            AssetDatabase.SaveAssets();

            // 4. Build RightHandVisual.prefab & LeftHandVisual.prefab
            GameObject rightPrefab = BuildAndSaveHandPrefab(isLeftHand: false, rightMesh, handMat, rightCtrl, RightPrefabPath);
            GameObject leftPrefab = BuildAndSaveHandPrefab(isLeftHand: true, leftMesh, handMat, leftCtrl, LeftPrefabPath);
            AssetDatabase.SaveAssets();

            // 5. Configure WaterBottle.prefab grab poses cleanly
            ConfigureWaterBottlePrefab();

            // 6. Integrate into SimulareVR.unity (replace controller visuals + configure all 6 grabbables)
            IntegrateIntoSimulareVR(leftPrefab, rightPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[SetupAnimatedHands] Hands rigged, textured, animated, and integrated into SimulareVR.unity!");
        }

        /// <summary>
        /// Batchmode diagnostic helper: inspects all 6 grabbable objects' exact local bounds/orientations
        /// and renders preview PNGs of the hands in Idle/Grip/Trigger poses and holding each of the 6 items.
        /// </summary>
        public static void RunSetupAndRenderPreviews()
        {
            RunFullSetup();
            RenderVerificationScreenshots();
        }

        private static Texture2D ConfigureSkinTexture()
        {
            AssetDatabase.ImportAsset(SkinTexturePath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(SkinTexturePath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Default;
                importer.sRGBTexture = true;
                importer.alphaSource = TextureImporterAlphaSource.None;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Bilinear;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(SkinTexturePath);
        }

        private static Material CreateOrUpdateHandMaterial(Texture2D skinTex)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null)
                urpLit = Shader.Find("Standard");

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(HandMaterialPath);
            if (mat == null)
            {
                mat = new Material(urpLit) { name = "M_PlayerHand" };
                AssetDatabase.CreateAsset(mat, HandMaterialPath);
            }
            else if (mat.shader != urpLit)
            {
                mat.shader = urpLit;
            }

            mat.SetTexture("_BaseMap", skinTex);
            mat.SetTexture("_MainTex", skinTex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetColor("_Color", Color.white);
            mat.SetFloat("_Metallic", 0f);
            mat.SetFloat("_Smoothness", 0.24f);
            mat.SetFloat("_EnvironmentReflections", 1f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void ConfigureHandFbxImporter(Material handMat)
        {
            ModelImporter importer = AssetImporter.GetAtPath(HandFbxPath) as ModelImporter;
            if (importer == null)
                return;

            bool dirty = false;
            if (!importer.isReadable) { importer.isReadable = true; dirty = true; }
            if (importer.importCameras) { importer.importCameras = false; dirty = true; }
            if (importer.importLights) { importer.importLights = false; dirty = true; }

            var matId = new AssetImporter.SourceAssetIdentifier(typeof(Material), "Material.001");
            importer.AddRemap(matId, handMat);
            dirty = true;

            if (dirty)
                importer.SaveAndReimport();
        }

        private static Mesh LoadSourceHandMesh()
        {
            GameObject fbxRoot = AssetDatabase.LoadAssetAtPath<GameObject>(HandFbxPath);
            if (fbxRoot != null)
            {
                MeshFilter mf = fbxRoot.GetComponentInChildren<MeshFilter>(true);
                if (mf != null && mf.sharedMesh != null)
                    return mf.sharedMesh;
            }

            return AssetDatabase.LoadAssetAtPath<Mesh>(HandFbxPath);
        }

        private static Mesh BuildAndSaveRiggedMesh(Mesh sourceMesh, bool isLeftHand, string assetPath)
        {
            Vector3[] srcVerts = sourceMesh.vertices;
            Vector2[] srcUvs = sourceMesh.uv;
            int[] srcTris = sourceMesh.triangles;

            // Unity's FBX importer converts Blender cm -> m (0.01x), so normalize vertices back to canonical units (length ~4.459)
            // before applying anatomical bone matching and scaling to real-world HandScale (~19.6 cm total length).
            Bounds srcBounds = sourceMesh.bounds;
            float canonicalScale = srcBounds.size.z > 0.0001f ? (4.459f / srcBounds.size.z) : 100f;
            Debug.Log($"[SetupAnimatedHands] Source mana.fbx bounds={srcBounds}, canonicalScale={canonicalScale:F2}");

            // Auto-detect thumb side on X in normalized source space (thumb reaches |X| > 1.35 around Z in [0.5, 1.7])
            float maxPosX = 0f, maxNegX = 0f;
            for (int i = 0; i < srcVerts.Length; i++)
            {
                Vector3 v = srcVerts[i] * canonicalScale;
                if (v.z > 0.4f && v.z < 1.75f)
                {
                    if (v.x > maxPosX) maxPosX = v.x;
                    if (-v.x > maxNegX) maxNegX = -v.x;
                }
            }

            // Canonical Right-Hand space has thumb on -X; Left-Hand has thumb on +X.
            bool sourceIsRight = maxNegX >= maxPosX;
            bool flipToCanonicalRight = !sourceIsRight;
            bool flipForOutputHand = isLeftHand ? sourceIsRight : !sourceIsRight;

            // Canonical Right-Hand vertex positions (for uniform skinning math)
            Vector3[] canonicalRightVerts = new Vector3[srcVerts.Length];
            for (int i = 0; i < srcVerts.Length; i++)
            {
                Vector3 v = srcVerts[i] * canonicalScale;
                if (flipToCanonicalRight) v.x = -v.x;
                canonicalRightVerts[i] = v;
            }

            // Build vertex adjacency graph for Laplacian smoothing across knuckle transitions
            HashSet<int>[] adj = new HashSet<int>[srcVerts.Length];
            for (int i = 0; i < srcVerts.Length; i++) adj[i] = new HashSet<int>();
            for (int t = 0; t < srcTris.Length; t += 3)
            {
                int a = srcTris[t], b = srcTris[t + 1], c = srcTris[t + 2];
                adj[a].Add(b); adj[a].Add(c);
                adj[b].Add(a); adj[b].Add(c);
                adj[c].Add(a); adj[c].Add(b);
            }

            // Merge coincident UV-seam vertices so split vertices along UV seams share identical skin weights
            Dictionary<long, List<int>> posGroups = new Dictionary<long, List<int>>();
            for (int i = 0; i < canonicalRightVerts.Length; i++)
            {
                Vector3 v = canonicalRightVerts[i];
                long key = ((long)Mathf.RoundToInt(v.x * 1000f) << 40) ^
                           ((long)Mathf.RoundToInt(v.y * 1000f) << 20) ^
                           (long)Mathf.RoundToInt(v.z * 1000f);
                if (!posGroups.TryGetValue(key, out List<int> list))
                {
                    list = new List<int>(2);
                    posGroups[key] = list;
                }
                list.Add(i);
            }
            foreach (var group in posGroups.Values)
            {
                if (group.Count <= 1) continue;
                var union = new HashSet<int>();
                foreach (int idx in group) union.UnionWith(adj[idx]);
                foreach (int idx in group) adj[idx].UnionWith(union);
            }

            BoneWeight[] boneWeights = ComputeHandBoneWeights(canonicalRightVerts, adj, posGroups);

            // Transform vertices into real-world VR handshake space (grip center at (0,0,0), meters)
            Quaternion handRot = isLeftHand ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(0f, 0f, -90f);
            Vector3[] outVerts = new Vector3[srcVerts.Length];
            for (int i = 0; i < srcVerts.Length; i++)
            {
                Vector3 p = canonicalRightVerts[i] - CanonicalGripCenter;
                if (isLeftHand) p.x = -p.x;
                outVerts[i] = handRot * (p * HandScale);
            }

            int[] outTris = new int[srcTris.Length];
            Array.Copy(srcTris, outTris, srcTris.Length);
            if (flipForOutputHand)
            {
                for (int t = 0; t < outTris.Length; t += 3)
                {
                    int tmp = outTris[t + 1];
                    outTris[t + 1] = outTris[t + 2];
                    outTris[t + 2] = tmp;
                }
            }

            // Compute exact bindposes matching the bone hierarchy built in BuildAndSaveHandPrefab
            Matrix4x4[] bindposes = ComputeBindPoses(isLeftHand, handRot);

            Mesh rigged = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (rigged == null)
            {
                rigged = new Mesh { name = isLeftHand ? "LeftHand_Rigged" : "RightHand_Rigged" };
                AssetDatabase.CreateAsset(rigged, assetPath);
            }
            else
            {
                rigged.Clear();
            }

            rigged.vertices = outVerts;
            rigged.uv = srcUvs;
            rigged.triangles = outTris;
            rigged.boneWeights = boneWeights;
            rigged.bindposes = bindposes;
            rigged.RecalculateNormals();
            rigged.RecalculateTangents();
            rigged.RecalculateBounds();
            Debug.Log($"[SetupAnimatedHands] Built {rigged.name}: bounds={rigged.bounds} size={rigged.bounds.size} sourceIsRight={sourceIsRight}");
            EditorUtility.SetDirty(rigged);
            return rigged;
        }

        private static BoneWeight[] ComputeHandBoneWeights(
            Vector3[] verts,
            HashSet<int>[] adj,
            Dictionary<long, List<int>> posGroups)
        {
            int n = verts.Length;
            float[][] w = new float[n][];
            for (int i = 0; i < n; i++) w[i] = new float[16];

            int[] chainBases = { 1, 4, 7, 10, 13 };
            float[] chainRadii = { 0.34f, 0.26f, 0.26f, 0.26f, 0.24f };

            for (int vi = 0; vi < n; vi++)
            {
                Vector3 p = verts[vi];
                int bestChain = 0;
                float bestDist = float.MaxValue;
                float bestU = 0f;

                for (int c = 0; c < 5; c++)
                {
                    int b0 = chainBases[c];
                    bool isThumb = c == 0;
                    if (isThumb && p.x > -0.82f && p.z > 1.10f)
                        continue;

                    Vector3 p1 = CanonicalRightBones[b0];
                    Vector3 p2 = CanonicalRightBones[b0 + 1];
                    Vector3 p3 = CanonicalRightBones[b0 + 2];
                    Vector3 p4 = CanonicalRightTips[c];

                    float d1 = PointSegmentDist(p, p1, p2, out float t1);
                    float d2 = PointSegmentDist(p, p2, p3, out float t2);
                    float d3 = PointSegmentDist(p, p3, p4, out float t3);

                    float d, u;
                    if (d1 <= d2 && d1 <= d3) { d = d1; u = t1; }
                    else if (d2 <= d3) { d = d2; u = 1f + t2; }
                    else { d = d3; u = 2f + t3; }

                    if (d < bestDist)
                    {
                        bestDist = d;
                        bestChain = c;
                        bestU = u;
                    }
                }

                int baseBone = chainBases[bestChain];
                float rad = chainRadii[bestChain];
                Vector3 mcp = CanonicalRightBones[baseBone];
                float wf;

                if (bestChain == 0)
                {
                    float along = (p.x - mcp.x) * -0.515f + (p.z - mcp.z) * 0.857f;
                    wf = SmoothStep(-0.08f, 0.30f, along) * (1f - SmoothStep(rad * 0.9f, rad * 1.65f, bestDist));
                }
                else
                {
                    wf = SmoothStep(mcp.z - 0.22f, mcp.z + 0.16f, p.z) * (1f - SmoothStep(rad * 1.15f, rad * 1.85f, bestDist));
                }

                if (wf <= 0.001f)
                {
                    w[vi][0] = 1f;
                }
                else
                {
                    float b2 = SmoothStep(0.72f, 1.28f, bestU);
                    float b3 = SmoothStep(1.72f, 2.28f, bestU);
                    w[vi][0] = 1f - wf;
                    w[vi][baseBone] = wf * (1f - b2);
                    w[vi][baseBone + 1] = wf * b2 * (1f - b3);
                    w[vi][baseBone + 2] = wf * b3;
                }
            }

            // 4 passes of Laplacian smoothing in palm/knuckle transition zones
            for (int pass = 0; pass < 4; pass++)
            {
                float[][] next = new float[n][];
                for (int i = 0; i < n; i++)
                {
                    next[i] = (float[])w[i].Clone();
                    if (adj[i].Count == 0) continue;

                    bool inTrans = w[i][0] > 0.01f && w[i][0] < 0.99f;
                    if (!inTrans)
                    {
                        foreach (int nb in adj[i])
                        {
                            if (w[nb][0] > 0.05f && w[nb][0] < 0.95f) { inTrans = true; break; }
                        }
                    }
                    if (!inTrans) continue;

                    float sum = 0f;
                    for (int b = 0; b < 16; b++)
                    {
                        float avg = 0f;
                        foreach (int nb in adj[i]) avg += w[nb][b];
                        avg /= adj[i].Count;
                        next[i][b] = w[i][b] * 0.55f + avg * 0.45f;
                        sum += next[i][b];
                    }
                    if (sum > 0.0001f)
                    {
                        for (int b = 0; b < 16; b++) next[i][b] /= sum;
                    }
                }
                w = next;
            }

            // Synchronize coincident UV-seam vertices to prevent any seam cracks during bending
            foreach (var group in posGroups.Values)
            {
                if (group.Count <= 1) continue;
                float[] avg = new float[16];
                float sum = 0f;
                for (int b = 0; b < 16; b++)
                {
                    foreach (int idx in group) avg[b] += w[idx][b];
                    avg[b] /= group.Count;
                    sum += avg[b];
                }
                if (sum > 0.0001f)
                {
                    for (int b = 0; b < 16; b++) avg[b] /= sum;
                    foreach (int idx in group) Array.Copy(avg, w[idx], 16);
                }
            }

            BoneWeight[] result = new BoneWeight[n];
            var top = new List<(int bone, float weight)>(16);
            for (int vi = 0; vi < n; vi++)
            {
                top.Clear();
                for (int b = 0; b < 16; b++)
                {
                    if (w[vi][b] > 0.0001f)
                        top.Add((b, w[vi][b]));
                }
                top.Sort((a, b) => b.weight.CompareTo(a.weight));
                if (top.Count == 0) top.Add((0, 1f));

                int count = Mathf.Min(4, top.Count);
                float total = 0f;
                for (int k = 0; k < count; k++) total += top[k].weight;

                BoneWeight bw = new BoneWeight();
                if (count > 0) { bw.boneIndex0 = top[0].bone; bw.weight0 = top[0].weight / total; }
                if (count > 1) { bw.boneIndex1 = top[1].bone; bw.weight1 = top[1].weight / total; }
                if (count > 2) { bw.boneIndex2 = top[2].bone; bw.weight2 = top[2].weight / total; }
                if (count > 3) { bw.boneIndex3 = top[3].bone; bw.weight3 = top[3].weight / total; }
                result[vi] = bw;
            }

            return result;
        }

        private static Vector3 GetBoneLocalPosInFlatMeters(int boneIndex, bool isLeftHand)
        {
            Vector3 p = CanonicalRightBones[boneIndex] - CanonicalGripCenter;
            if (isLeftHand) p.x = -p.x;
            return p * HandScale;
        }

        private static Matrix4x4[] ComputeBindPoses(bool isLeftHand, Quaternion handRot)
        {
            Matrix4x4[] bindposes = new Matrix4x4[16];
            for (int i = 0; i < 16; i++)
            {
                Vector3 boneWorldInMesh = handRot * GetBoneLocalPosInFlatMeters(i, isLeftHand);
                Matrix4x4 boneTrs = Matrix4x4.TRS(boneWorldInMesh, handRot, Vector3.one);
                bindposes[i] = boneTrs.inverse;
            }
            return bindposes;
        }

        private static RuntimeAnimatorController BuildAnimatorController(bool isLeftHand, string controllerPath)
        {
            string side = isLeftHand ? "Left" : "Right";
            AnimationClip idleClip = CreatePoseClip(AnimFolder + $"/Hand_{side}_Idle.anim", isLeftHand, grip: 0f, trigger: 0f);
            AnimationClip gripClip = CreatePoseClip(AnimFolder + $"/Hand_{side}_Grip.anim", isLeftHand, grip: 1f, trigger: 0f);
            AnimationClip trigClip = CreatePoseClip(AnimFolder + $"/Hand_{side}_Trigger.anim", isLeftHand, grip: 0f, trigger: 1f);
            AnimationClip bothClip = CreatePoseClip(AnimFolder + $"/Hand_{side}_GripTrigger.anim", isLeftHand, grip: 1f, trigger: 1f);

            // Update existing AnimatorController in-place (NEVER delete it!) so its GUID stays stable
            // across prefab instances and Enter Play Mode Options (Reload Scene disabled).
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            }
            else
            {
                for (int i = controller.parameters.Length - 1; i >= 0; i--)
                    controller.RemoveParameter(i);

                AnimatorStateMachine existingSm = controller.layers.Length > 0 ? controller.layers[0].stateMachine : null;
                if (existingSm != null)
                {
                    foreach (var childState in existingSm.states)
                    {
                        if (childState.state.motion is BlendTree oldBt)
                            UnityEngine.Object.DestroyImmediate(oldBt, allowDestroyingAssets: true);
                        existingSm.RemoveState(childState.state);
                    }
                }
            }

            controller.AddParameter("Grip", AnimatorControllerParameterType.Float);
            controller.AddParameter("Trigger", AnimatorControllerParameterType.Float);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState blendState = controller.CreateBlendTreeInController("HandPoseBlend", out BlendTree blendTree, 0);
            blendTree.blendType = BlendTreeType.FreeformCartesian2D;
            blendTree.blendParameter = "Grip";
            blendTree.blendParameterY = "Trigger";
            blendTree.AddChild(idleClip, new Vector2(0f, 0f));
            blendTree.AddChild(gripClip, new Vector2(1f, 0f));
            blendTree.AddChild(trigClip, new Vector2(0f, 1f));
            blendTree.AddChild(bothClip, new Vector2(1f, 1f));
            sm.defaultState = blendState;

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static AnimationClip CreatePoseClip(string assetPath, bool isLeftHand, float grip, float trigger)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            if (clip == null)
            {
                clip = new AnimationClip { name = Path.GetFileNameWithoutExtension(assetPath) };
                AssetDatabase.CreateAsset(clip, assetPath);
            }
            else
            {
                clip.ClearCurves();
            }

            Vector3[] eulers = ComputePoseEulers(isLeftHand, grip, trigger);

            // Paths relative to the Animator root (RightHandVisual / LeftHandVisual -> Wrist -> Finger_1 -> Finger_2 -> Finger_3)
            for (int i = 1; i < 16; i++)
            {
                string path = GetBoneHierarchyPath(i);
                Quaternion q = Quaternion.Euler(eulers[i]);
                SetConstantQuaternionCurves(clip, path, q);
            }

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            EditorUtility.SetDirty(clip);
            return clip;
        }

        private static Vector3[] ComputePoseEulers(bool isLeftHand, float grip, float trigger)
        {
            Vector3[] e = new Vector3[16];
            float idxCurl = Mathf.Clamp01(Mathf.Max(grip * 0.85f, trigger));
            float thmCurl = Mathf.Clamp01(Mathf.Max(grip, trigger * 0.35f));
            float sideSign = isLeftHand ? -1f : 1f;

            // Thumb: opposes smoothly forward, across palm, and slightly inward
            e[1] = new Vector3(10f + 16f * thmCurl, sideSign * (6f + 42f * thmCurl), sideSign * (5f + 22f * thmCurl));
            e[2] = new Vector3(6f + 14f * thmCurl, sideSign * (2f + 16f * thmCurl), sideSign * (4f + 14f * thmCurl));
            e[3] = new Vector3(4f + 18f * thmCurl, 0f, sideSign * (2f + 10f * thmCurl));

            // Index: curls on Trigger AND wraps smoothly on Grip
            e[4] = new Vector3(10f + 56f * idxCurl + 10f * trigger, 0f, 0f);
            e[5] = new Vector3(14f + 66f * idxCurl + 8f * trigger, 0f, 0f);
            e[6] = new Vector3(8f + 46f * idxCurl, 0f, 0f);

            // Middle, Ring, Pinky: natural relaxed curve at Idle, smooth grip wrap at Grip
            e[7] = new Vector3(12f + 64f * grip, 0f, 0f);
            e[8] = new Vector3(16f + 72f * grip, 0f, 0f);
            e[9] = new Vector3(10f + 48f * grip, 0f, 0f);

            e[10] = new Vector3(14f + 66f * grip, 0f, 0f);
            e[11] = new Vector3(18f + 72f * grip, 0f, 0f);
            e[12] = new Vector3(10f + 48f * grip, 0f, 0f);

            e[13] = new Vector3(16f + 66f * grip, 0f, 0f);
            e[14] = new Vector3(18f + 70f * grip, 0f, 0f);
            e[15] = new Vector3(12f + 46f * grip, 0f, 0f);

            return e;
        }

        private static string GetBoneHierarchyPath(int boneIndex)
        {
            var stack = new Stack<string>();
            int cur = boneIndex;
            while (cur >= 0)
            {
                stack.Push(BoneNames[cur]);
                cur = BoneParents[cur];
            }
            return string.Join("/", stack);
        }

        private static void SetConstantQuaternionCurves(AnimationClip clip, string path, Quaternion q)
        {
            clip.SetCurve(path, typeof(Transform), "localRotation.x", AnimationCurve.Constant(0f, 0.1f, q.x));
            clip.SetCurve(path, typeof(Transform), "localRotation.y", AnimationCurve.Constant(0f, 0.1f, q.y));
            clip.SetCurve(path, typeof(Transform), "localRotation.z", AnimationCurve.Constant(0f, 0.1f, q.z));
            clip.SetCurve(path, typeof(Transform), "localRotation.w", AnimationCurve.Constant(0f, 0.1f, q.w));
        }

        private static GameObject BuildAndSaveHandPrefab(
            bool isLeftHand,
            Mesh riggedMesh,
            Material handMat,
            RuntimeAnimatorController controller,
            string prefabPath)
        {
            string rootName = isLeftHand ? "LeftHandVisual" : "RightHandVisual";
            GameObject root = new GameObject(rootName);

            Animator anim = root.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.updateMode = AnimatorUpdateMode.Normal;

            XRHandAnimator handAnimator = root.AddComponent<XRHandAnimator>();
            handAnimator.SetReferences(anim, null);

            Quaternion handRot = isLeftHand ? Quaternion.Euler(0f, 0f, 90f) : Quaternion.Euler(0f, 0f, -90f);

            Transform[] boneTransforms = new Transform[16];
            for (int i = 0; i < 16; i++)
            {
                GameObject boneGo = new GameObject(BoneNames[i]);
                Transform bt = boneGo.transform;
                int parentIdx = BoneParents[i];
                if (parentIdx < 0)
                {
                    bt.SetParent(root.transform, false);
                    bt.localPosition = handRot * GetBoneLocalPosInFlatMeters(0, isLeftHand);
                    bt.localRotation = handRot;
                }
                else
                {
                    bt.SetParent(boneTransforms[parentIdx], false);
                    // Because Wrist carries handRot, all child bones live cleanly in canonical flat meters!
                    bt.localPosition = GetBoneLocalPosInFlatMeters(i, isLeftHand) - GetBoneLocalPosInFlatMeters(parentIdx, isLeftHand);
                    bt.localRotation = Quaternion.identity;
                }
                bt.localScale = Vector3.one;
                boneTransforms[i] = bt;
            }

            GameObject meshGo = new GameObject("HandMesh");
            meshGo.transform.SetParent(root.transform, false);
            SkinnedMeshRenderer smr = meshGo.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = riggedMesh;
            smr.sharedMaterial = handMat;
            smr.bones = boneTransforms;
            smr.rootBone = boneTransforms[0];
            smr.updateWhenOffscreen = true;
            smr.quality = SkinQuality.Bone4;

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return saved;
        }

        private static void ConfigureWaterBottlePrefab()
        {
            if (!File.Exists(WaterBottlePrefabPath))
                return;

            GameObject root = PrefabUtility.LoadPrefabContents(WaterBottlePrefabPath);
            try
            {
                XRGrabInteractable grab = root.GetComponent<XRGrabInteractable>();
                if (grab != null)
                {
                    // WaterBottle is upright along +Y with GripBand at localY = 0.102, radius ~0.045 (scaled 1.2 in scene).
                    // Right hand palm faces -X (back +X, thumb +Y, fingers +Z): shift bottle slightly toward -X (inside grip)
                    // => attachTransform sits at (+0.012, 0.102, 0.0) in bottle space so bottle center sits slightly -X of grip origin!
                    ApplyHoldPose(
                        root,
                        grab,
                        rightPos: new Vector3(0.030f, 0.102f, -0.014f),
                        rightEuler: new Vector3(6f, 0f, 0f),
                        leftPos: new Vector3(-0.030f, 0.102f, -0.014f),
                        leftEuler: new Vector3(6f, 0f, 0f),
                        heldGrip: 0.48f,
                        heldTrigger: 0f,
                        useSocketOnRelease: false);
                }

                PrefabUtility.SaveAsPrefabAsset(root, WaterBottlePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void IntegrateIntoSimulareVR(GameObject leftPrefab, GameObject rightPrefab)
        {
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            // 1. Replace controller visuals on XR Origin (XR Rig) instance without modifying Starter Assets prefabs
            GameObject xrOrigin = GameObject.Find("XR Origin (XR Rig)");
            if (xrOrigin == null)
                throw new InvalidOperationException("XR Origin (XR Rig) not found in SimulareVR.unity.");

            Transform leftController = FindDescendant(xrOrigin.transform, "Left Controller");
            Transform rightController = FindDescendant(xrOrigin.transform, "Right Controller");
            if (leftController == null || rightController == null)
                throw new InvalidOperationException("Left/Right Controller not found under XR Origin (XR Rig).");

            ReplaceControllerVisual(leftController, "Left Controller Visual", leftPrefab, "LeftHandVisual", isLeftHand: true);
            ReplaceControllerVisual(rightController, "Right Controller Visual", rightPrefab, "RightHandVisual", isLeftHand: false);

            // 2. Configure ergonomic grab attach poses for all 6 grabbable objects in the scene
            XRGrabInteractable[] grabs = UnityEngine.Object.FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include);
            Debug.Log($"[SetupAnimatedHands] Found {grabs.Length} XRGrabInteractable objects in SimulareVR.unity.");

            foreach (XRGrabInteractable grab in grabs)
            {
                string n = grab.name;
                Bounds lb = ComputeLocalRendererBounds(grab.transform);
                Debug.Log($"[SetupAnimatedHands] Item '{n}' scale={grab.transform.localScale} localBoundsCenter={lb.center} localBoundsSize={lb.size}");

                if (n == "Busola")
                {
                    // Busola: flat disc (0.08m x 0.015m x 0.08m) centered at lb.center (~0.04, 0.01, 0.04), needle on +Y.
                    // Rests cleanly on top of the smaller closed thumb/index cradle, tilted 24° toward eyes.
                    ApplyHoldPose(
                        grab.gameObject, grab,
                        rightPos: lb.center + new Vector3(0.010f, -0.028f, -0.014f),
                        rightEuler: new Vector3(24f, 0f, 0f),
                        leftPos: lb.center + new Vector3(-0.010f, -0.028f, -0.014f),
                        leftEuler: new Vector3(24f, 0f, 0f),
                        heldGrip: 0.78f,
                        heldTrigger: 0f,
                        useSocketOnRelease: false);
                }
                else if (n == "Harta")
                {
                    // Compact handheld map scale (~0.34 -> 17cm x 21.8cm instead of 25cm x 32cm) so it doesn't block the view.
                    grab.transform.localScale = Vector3.one * 0.34f;
                    EditorUtility.SetDirty(grab.transform);
                    if (PrefabUtility.IsPartOfPrefabInstance(grab.gameObject))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(grab.transform);

                    // Recompute local bounds at the new scale and keep fingers cleanly behind the brown back board.
                    Bounds mapBounds = ComputeLocalRendererBounds(grab.transform);
                    ApplyHoldPose(
                        grab.gameObject, grab,
                        rightPos: mapBounds.center + new Vector3(0.245f, -0.044f, -0.10f),
                        rightEuler: new Vector3(62f, 0f, 0f),
                        leftPos: mapBounds.center + new Vector3(-0.245f, -0.044f, -0.10f),
                        leftEuler: new Vector3(62f, 0f, 0f),
                        heldGrip: 0.60f,
                        heldTrigger: 0f,
                        useSocketOnRelease: false);
                }
                else if (n == "Fluier")
                {
                    // Fluier: small whistle (0.02 x 0.02 x 0.05m) centered at lb.center (~0, -1.744, -0.02).
                    // Held cleanly between thumb & curled index/middle fingers so it stays clearly visible.
                    ApplyHoldPose(
                        grab.gameObject, grab,
                        rightPos: lb.center + new Vector3(0.005f, -0.014f, -0.008f),
                        rightEuler: new Vector3(10f, 0f, 0f),
                        leftPos: lb.center + new Vector3(-0.005f, -0.014f, -0.008f),
                        leftEuler: new Vector3(10f, 0f, 0f),
                        heldGrip: 0.84f,
                        heldTrigger: 0f,
                        useSocketOnRelease: false);
                }
                else if (n == "Spray_Ursi")
                {
                    // Spray_Ursi: canister length (0.21m) lies along local Z, nozzle pointing forward (+Z) when upright.
                    // Fingers wrap snugly around the red canister with zero poke-through and nozzle aimed forward (+Z).
                    ApplyHoldPose(
                        grab.gameObject, grab,
                        rightPos: lb.center + new Vector3(0.013f, 0.002f, -0.007f),
                        rightEuler: new Vector3(84f, 0f, 0f),
                        leftPos: lb.center + new Vector3(-0.013f, 0.002f, -0.007f),
                        leftEuler: new Vector3(84f, 0f, 0f),
                        heldGrip: 0.68f,
                        heldTrigger: 0f,
                        useSocketOnRelease: false);
                }
                else if (n == "Inel")
                {
                    // Inel: checkpoint ring (0.08 x 0.014 x 0.08m) centered at (0,0,0).
                    // Grip back rim (-0.039 Z) so the open cyan ring extends cleanly forward (+Z) for CheckpointSocket!
                    ApplyHoldPose(
                        grab.gameObject, grab,
                        rightPos: lb.center + new Vector3(0.005f, -0.004f, -0.039f),
                        rightEuler: new Vector3(0f, 0f, 0f),
                        leftPos: lb.center + new Vector3(-0.005f, -0.004f, -0.039f),
                        leftEuler: new Vector3(0f, 0f, 0f),
                        heldGrip: 0.82f,
                        heldTrigger: 0f,
                        useSocketOnRelease: true);
                }
                else if (n == "WaterBottle")
                {
                    // Already configured on WaterBottle.prefab; revert any stale attach overrides on scene instance
                    PrefabUtility.RevertObjectOverride(grab, InteractionMode.AutomatedAction);
                    XRHandHoldPose pose = grab.GetComponent<XRHandHoldPose>();
                    if (pose != null)
                        EditorUtility.SetDirty(pose);
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        private static void ReplaceControllerVisual(
            Transform controllerRoot,
            string legacyVisualName,
            GameObject handPrefab,
            string handInstanceName,
            bool isLeftHand)
        {
            Transform legacy = controllerRoot.Find(legacyVisualName);
            if (legacy != null)
            {
                legacy.gameObject.SetActive(false);
                EditorUtility.SetDirty(legacy.gameObject);
            }

            Transform existing = controllerRoot.Find(handInstanceName);
            if (existing != null)
                UnityEngine.Object.DestroyImmediate(existing.gameObject);

            Vector3 handOffset = new Vector3(isLeftHand ? -HandLateralSpread : HandLateralSpread, HandVerticalOffset, 0f);

            GameObject handInst = (GameObject)PrefabUtility.InstantiatePrefab(handPrefab, controllerRoot);
            handInst.name = handInstanceName;
            handInst.transform.localPosition = handOffset;
            handInst.transform.localRotation = Quaternion.identity;
            handInst.transform.localScale = Vector3.one;

            NearFarInteractor nearFar = controllerRoot.GetComponentInChildren<NearFarInteractor>(true);
            if (nearFar != null)
            {
                // Keep Near-Far Interactor (sphere caster, ray origin, and attach) aligned with the lowered & widened hand
                nearFar.transform.localPosition = handOffset;
                EditorUtility.SetDirty(nearFar.transform);
                PrefabUtility.RecordPrefabInstancePropertyModifications(nearFar.transform);

                if (nearFar.attachTransform != null && !nearFar.attachTransform.IsChildOf(nearFar.transform))
                {
                    nearFar.attachTransform.localPosition = handOffset;
                    EditorUtility.SetDirty(nearFar.attachTransform);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(nearFar.attachTransform);
                }

                // Toggle grip: press G once to grab & keep holding, press G again to release!
                nearFar.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.Toggle;
                EditorUtility.SetDirty(nearFar);
                PrefabUtility.RecordPrefabInstancePropertyModifications(nearFar);
            }

            XRHandAnimator handAnim = handInst.GetComponent<XRHandAnimator>();
            if (handAnim != null)
            {
                SerializedObject so = new SerializedObject(handAnim);
                so.FindProperty("handAnimator").objectReferenceValue = handInst.GetComponent<Animator>();
                so.FindProperty("handInteractor").objectReferenceValue = nearFar;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(handAnim);
            }
        }

        private static void ApplyHoldPose(
            GameObject go,
            XRGrabInteractable grab,
            Vector3 rightPos,
            Vector3 rightEuler,
            Vector3 leftPos,
            Vector3 leftEuler,
            float heldGrip,
            float heldTrigger,
            bool useSocketOnRelease)
        {
            Transform rightAttach = EnsureChildTransform(go.transform, "RightHandAttach", rightPos, Quaternion.Euler(rightEuler));
            Transform leftAttach = EnsureChildTransform(go.transform, "LeftHandAttach", leftPos, Quaternion.Euler(leftEuler));

            XRHandHoldPose holdPose = go.GetComponent<XRHandHoldPose>();
            if (holdPose == null)
                holdPose = go.AddComponent<XRHandHoldPose>();

            holdPose.rightHandAttach = rightAttach;
            holdPose.leftHandAttach = leftAttach;
            holdPose.socketAttach = null;
            holdPose.useSocketAttachWhenReleased = useSocketOnRelease;
            holdPose.heldGripValue = heldGrip;
            holdPose.heldTriggerValue = heldTrigger;

            grab.useDynamicAttach = false;
            grab.matchAttachPosition = true;
            grab.matchAttachRotation = true;
            grab.attachTransform = useSocketOnRelease ? null : rightAttach;

            EditorUtility.SetDirty(holdPose);
            EditorUtility.SetDirty(grab);
            if (PrefabUtility.IsPartOfPrefabInstance(go))
            {
                PrefabUtility.RecordPrefabInstancePropertyModifications(grab);
                PrefabUtility.RecordPrefabInstancePropertyModifications(holdPose);
            }
        }

        private static Transform EnsureChildTransform(Transform parent, string childName, Vector3 localPos, Quaternion localRot)
        {
            Transform child = parent.Find(childName);
            if (child == null)
            {
                GameObject go = new GameObject(childName);
                child = go.transform;
                child.SetParent(parent, false);
            }
            child.localPosition = localPos;
            child.localRotation = localRot;
            child.localScale = Vector3.one;
            EditorUtility.SetDirty(child);
            return child;
        }

        private static Vector3 DetectSprayNozzleDirection(Transform sprayRoot)
        {
            ParticleSystem ps = sprayRoot.GetComponentInChildren<ParticleSystem>(true);
            if (ps != null)
            {
                Vector3 localDir = sprayRoot.InverseTransformDirection(ps.transform.forward);
                localDir.y = 0f;
                if (localDir.sqrMagnitude > 0.01f)
                    return localDir.normalized;
            }
            return Vector3.forward;
        }

        private static Bounds ComputeLocalRendererBounds(Transform root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool hasAny = false;
            Bounds localBounds = new Bounds();
            Matrix4x4 invRoot = root.worldToLocalMatrix;

            foreach (Renderer r in renderers)
            {
                if (r is ParticleSystemRenderer) continue;
                Bounds wb = r.bounds;
                Vector3 c = wb.center;
                Vector3 e = wb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 lp = invRoot.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                    if (!hasAny) { localBounds = new Bounds(lp, Vector3.zero); hasAny = true; }
                    else localBounds.Encapsulate(lp);
                }
            }
            return localBounds;
        }

        /// <summary>
        /// Renders crisp Unity screenshots of the rigged hand in Idle/Grip/Trigger poses and holding each of the 6 items
        /// into the system temp folder for visual verification.
        /// </summary>
        [MenuItem("Tools/Compass Run/Render Hand Preview Screenshots")]
        public static void RenderVerificationScreenshots()
        {
            string outDir = Path.Combine(Path.GetTempPath(), "CompassRun_HandPreviews");
            Directory.CreateDirectory(outDir);

            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject rightPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RightPrefabPath);
            if (rightPrefab == null) return;

            // Create an isolated temporary studio rig high above the terrain
            Vector3 studioPos = new Vector3(0f, 500f, 0f);
            GameObject studio = new GameObject("_TempHandStudio");
            studio.transform.position = studioPos;

            GameObject lightGo = new GameObject("StudioLight");
            lightGo.transform.SetParent(studio.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(35f, -35f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.6f;

            GameObject camGo = new GameObject("StudioCam");
            camGo.transform.SetParent(studio.transform, false);
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.14f, 0.17f, 0.21f, 1f);
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 10f;
            cam.fieldOfView = 38f;

            GameObject handInst = (GameObject)PrefabUtility.InstantiatePrefab(rightPrefab);
            handInst.transform.SetParent(studio.transform, false);
            handInst.transform.localPosition = Vector3.zero;
            handInst.transform.localRotation = Quaternion.identity;

            Animator handAnimComp = handInst.GetComponent<Animator>();
            SkinnedMeshRenderer smr = handInst.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (smr != null) smr.forceMatrixRecalculationPerRender = true;

            // Evaluate the REAL AnimatorController + AnimationClips in EditMode!
            void ApplyEditPose(float grip, float trig)
            {
                if (handAnimComp != null)
                {
                    handAnimComp.Rebind();
                    handAnimComp.SetFloat("Grip", grip);
                    handAnimComp.SetFloat("Trigger", trig);
                    handAnimComp.Update(0.05f);
                }
            }

            // 1. Render Idle, Grip, Trigger poses
            camGo.transform.localPosition = new Vector3(-0.28f, 0.14f, 0.24f);
            camGo.transform.LookAt(studioPos + new Vector3(0f, 0f, 0.01f));

            ApplyEditPose(0f, 0f);
            CaptureCamera(cam, Path.Combine(outDir, "pose_idle.png"), 512, 512);
            ApplyEditPose(1f, 0f);
            CaptureCamera(cam, Path.Combine(outDir, "pose_grip.png"), 512, 512);
            ApplyEditPose(0f, 1f);
            CaptureCamera(cam, Path.Combine(outDir, "pose_trigger.png"), 512, 512);

            // 2. Render Right Hand holding each of the 6 objects!
            string[] names = { "Busola", "Harta", "Fluier", "Spray_Ursi", "Inel", "WaterBottle" };
            foreach (string itemName in names)
            {
                XRGrabInteractable orig = UnityEngine.Object.FindObjectsByType<XRGrabInteractable>(FindObjectsInactive.Include)
                    .FirstOrDefault(g => g.name == itemName);
                if (orig == null) continue;

                GameObject clone = UnityEngine.Object.Instantiate(orig.gameObject, studio.transform);
                clone.SetActive(true);
                foreach (var rb in clone.GetComponentsInChildren<Rigidbody>(true)) rb.isKinematic = true;

                XRHandHoldPose pose = clone.GetComponent<XRHandHoldPose>();
                Transform attach = pose != null && pose.rightHandAttach != null ? pose.rightHandAttach : clone.transform;
                float holdGrip = pose != null ? pose.heldGripValue : 0.9f;
                ApplyEditPose(holdGrip, 0f);

                // Align item's rightHandAttach with hand origin (studioPos, identity)
                Quaternion targetRot = Quaternion.Inverse(attach.localRotation);
                Vector3 targetPos = studioPos - targetRot * Vector3.Scale(attach.localPosition, clone.transform.lossyScale);
                clone.transform.SetPositionAndRotation(targetPos, targetRot);

                float dist = itemName == "Harta" ? 0.52f : (itemName == "WaterBottle" || itemName == "Spray_Ursi" ? 0.42f : 0.34f);
                // First-person-like 3/4 view looking from player side (-Z / -X / +Y)
                camGo.transform.localPosition = new Vector3(-dist * 0.55f, dist * 0.42f, -dist * 0.85f);
                camGo.transform.LookAt(studioPos + new Vector3(0f, 0.02f, 0.02f));
                CaptureCamera(cam, Path.Combine(outDir, $"hold_{itemName}_fpv.png"), 512, 512);

                // Side/front view to see finger wrap clearly
                camGo.transform.localPosition = new Vector3(-dist * 0.82f, dist * 0.30f, dist * 0.65f);
                camGo.transform.LookAt(studioPos + new Vector3(0f, 0.02f, 0.02f));
                CaptureCamera(cam, Path.Combine(outDir, $"hold_{itemName}_side.png"), 512, 512);

                UnityEngine.Object.DestroyImmediate(clone);
            }

            UnityEngine.Object.DestroyImmediate(studio);
            Debug.Log("[SetupAnimatedHands] Rendered verification previews to: " + outDir);
        }

        private static void CaptureCamera(Camera cam, string filePath, int width, int height)
        {
            RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(filePath, tex.EncodeToPNG());
            cam.targetTexture = null;
            RenderTexture.active = prev;
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        private static Transform FindDescendant(Transform root, string targetName)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == targetName)
                    return t;
            }
            return null;
        }

        private static float PointSegmentDist(Vector3 p, Vector3 a, Vector3 b, out float t)
        {
            Vector3 ab = b - a;
            float denom = Vector3.Dot(ab, ab);
            t = denom > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / denom) : 0f;
            return Vector3.Distance(p, a + ab * t);
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float t = Mathf.Clamp01((x - e0) / (e1 - e0 + 1e-6f));
            return t * t * (3f - 2f * t);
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
    }
}
