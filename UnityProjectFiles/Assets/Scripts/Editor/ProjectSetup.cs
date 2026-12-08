using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver.EditorTools
{
    /// <summary>
    /// One-click project setup. Runs automatically the first time the scripts are imported, and is
    /// available from the menu bar:  Open World Driver > 1. Setup Project
    ///                                Open World Driver > 2. Build Windows EXE
    /// Creates: base materials (Resources/Materials), the PlayerCar prefab (+ meshes and materials),
    /// the MainMenu and Game scenes, Build Settings scene list and Player settings.
    /// </summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        const string MainMenuScene = "Assets/Scenes/MainMenu.unity";
        const string GameScene = "Assets/Scenes/Game.unity";
        const string CarPrefabPath = "Assets/Prefabs/PlayerCar.prefab";
        const string PorscheModelPath = "Assets/Models/free_porsche_911_carrera_4s.glb";
        const string ResMat = "Assets/Resources/Materials/";

        static ProjectSetup()
        {
            EditorApplication.delayCall += AutoSetup;
        }

        static void AutoSetup()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (File.Exists(GameScene) && File.Exists(MainMenuScene)) return;
            if (SessionState.GetBool("OWD_AutoSetupDone", false)) return;
            SessionState.SetBool("OWD_AutoSetupDone", true);
            Debug.Log("[Open World Driver] First import detected - running project setup...");
            RunSetupInternal(false);
        }

        [MenuItem("Open World Driver/1. Setup Project (Scenes, Materials, Prefab)", false, 1)]
        public static void RunSetup()
        {
            RunSetupInternal(true);
        }

        [MenuItem("Open World Driver/3. Rebuild Player Car Prefab", false, 3)]
        public static void RebuildCarPrefab()
        {
            if (File.Exists(CarPrefabPath)) AssetDatabase.DeleteAsset(CarPrefabPath);
            GameObject carPrefab = CreateCarPrefab();
            if (File.Exists(MainMenuScene))
            {
                var menuScene = EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Single);
                MainMenuBootstrap mb = Object.FindAnyObjectByType<MainMenuBootstrap>();
                if (mb != null)
                {
                    mb.carPrefab = carPrefab;
                    EditorUtility.SetDirty(mb);
                    EditorSceneManager.SaveScene(menuScene);
                }
            }
            if (File.Exists(GameScene))
            {
                var scene = EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
                GameBootstrap gb = Object.FindAnyObjectByType<GameBootstrap>();
                if (gb != null)
                {
                    gb.playerCarPrefab = carPrefab;
                    EditorUtility.SetDirty(gb);
                    EditorSceneManager.SaveScene(scene);
                }
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[Open World Driver] Rebuilt PlayerCar.prefab.");
        }

        static void RunSetupInternal(bool interactive)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            if (GraphicsSettings.currentRenderPipeline != null)
            {
                string msg = "This project uses a Scriptable Render Pipeline (URP/HDRP): " + GraphicsSettings.currentRenderPipeline.name +
                             ".\nOpen World Driver needs the Built-in Render Pipeline.\n\nCreate the project with the '3D (Built-In Render Pipeline)' template, " +
                             "or clear 'Project Settings > Graphics > Default Render Pipeline' and 'Project Settings > Quality > Render Pipeline Asset'.";
                Debug.LogError("[Open World Driver] " + msg);
                if (interactive) EditorUtility.DisplayDialog("Open World Driver", msg, "OK");
            }

            EnsureFolders();
            CreateBaseMaterials();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            GameObject carPrefab = CreateCarPrefab();
            CreateScenes(carPrefab);
            ConfigureBuildSettings();
            ConfigurePlayerSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Single);
            Debug.Log("[Open World Driver] Setup complete. Press Play in the MainMenu scene to start the game.");
            if (interactive)
            {
                EditorUtility.DisplayDialog("Open World Driver",
                    "Setup complete!\n\nScenes: Assets/Scenes/MainMenu & Game\nPrefab: Assets/Prefabs/PlayerCar\n\nPress Play to drive. Use 'Open World Driver > 2. Build Windows EXE' to make a standalone game.",
                    "OK");
            }
        }

        static void EnsureFolder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }

        static void EnsureFolders()
        {
            string[] top = { "Scenes", "Prefabs", "Materials", "Models", "UI", "Audio", "Resources", "Shaders", "Scripts" };
            foreach (string f in top) EnsureFolder("Assets", f);
            EnsureFolder("Assets/Resources", "Materials");
        }

        static Shader FindShader(params string[] names)
        {
            foreach (string n in names)
            {
                Shader s = Shader.Find(n);
                if (s != null) return s;
            }
            return null;
        }

        static void CreateMaterial(string name, System.Action<Material> setup, params string[] shaderNames)
        {
            string path = ResMat + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;
            Shader shader = FindShader(shaderNames);
            if (shader == null)
            {
                Debug.LogWarning("[Open World Driver] Shader not found for " + name + " (" + string.Join(", ", shaderNames) + "). Is the project using the Built-in Render Pipeline?");
                return;
            }
            var m = new Material(shader);
            m.name = name;
            if (setup != null) setup(m);
            AssetDatabase.CreateAsset(m, path);
        }

        static void CreateBaseMaterials()
        {
            CreateMaterial("OWD_Lit", m => m.SetFloat("_Glossiness", 0.1f), "Standard");
            CreateMaterial("OWD_Emissive", m =>
            {
                MaterialLibrary.ConfigureEmissive(m);
                m.SetColor("_EmissionColor", Color.white);
            }, "Standard");
            CreateMaterial("OWD_Transparent", m =>
            {
                MaterialLibrary.ConfigureTransparent(m);
                m.color = new Color(1f, 1f, 1f, 0.6f);
            }, "Standard");
            CreateMaterial("OWD_Particle", null, "Legacy Shaders/Particles/Alpha Blended", "Particles/Standard Unlit", "Mobile/Particles/Alpha Blended");
            CreateMaterial("OWD_Skybox", m =>
            {
                if (m.HasProperty("_SunSize")) m.SetFloat("_SunSize", 0.045f);
                if (m.HasProperty("_AtmosphereThickness")) m.SetFloat("_AtmosphereThickness", 1f);
                if (m.HasProperty("_Exposure")) m.SetFloat("_Exposure", 1.2f);
            }, "Skybox/Procedural");
            CreateMaterial("OWD_Terrain", null, "Nature/Terrain/Standard", "Nature/Terrain/Diffuse");
            CreateMaterial("OWD_Cloud", null, "OpenWorldDriver/CloudUnlit");
            CreateMaterial("OWD_Grass", null, "OpenWorldDriver/SwayingGrass");
            CreateMaterial("OWD_FlowingWater", null, "OpenWorldDriver/FlowingWater");
        }

        static string SafeName(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Replace(' ', '_');
        }

        static void SaveMaterialAsset(Material m)
        {
            if (m == null || AssetDatabase.Contains(m)) return;
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Materials/" + SafeName(m.name) + ".mat");
            AssetDatabase.CreateAsset(m, path);
        }

        static GameObject CreateCarPrefab()
        {
            var existing = AssetDatabase.LoadAssetAtPath<GameObject>(CarPrefabPath);
            if (existing != null) return existing;

            GameObject car = CarBuilder.BuildPlayerCar(new Color(0.78f, 0.08f, 0.06f), true);
            try
            {
                GameObject porscheAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PorscheModelPath);
                if (porscheAsset != null)
                {
                    ApplyPorscheModel(car, porscheAsset);
                }
                else
                {
                    foreach (MeshFilter mf in car.GetComponentsInChildren<MeshFilter>(true))
                    {
                        Mesh mesh = mf.sharedMesh;
                        if (mesh == null || AssetDatabase.Contains(mesh)) continue;
                        string path = AssetDatabase.GenerateUniqueAssetPath("Assets/Models/" + SafeName(mesh.name) + ".asset");
                        AssetDatabase.CreateAsset(mesh, path);
                    }
                    foreach (Renderer r in car.GetComponentsInChildren<Renderer>(true))
                        foreach (Material m in r.sharedMaterials) SaveMaterialAsset(m);
                }

                CarController cc = car.GetComponent<CarController>();
                if (cc != null)
                {
                    SaveMaterialAsset(cc.headlightOffMaterial);
                    SaveMaterialAsset(cc.headlightOnMaterial);
                    SaveMaterialAsset(cc.tailLightOffMaterial);
                    SaveMaterialAsset(cc.tailLightOnMaterial);
                    SaveMaterialAsset(cc.reverseLightOffMaterial);
                    SaveMaterialAsset(cc.reverseLightOnMaterial);
                }
                Layers.SetLayerRecursive(car, Layers.PlayerCar);
                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(car, CarPrefabPath);
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(car);
            }
        }

        static void ApplyPorscheModel(GameObject car, GameObject porscheAsset)
        {
            // Remove procedural visual meshes (keep physics, WheelColliders, HeadlightBeam, CarController, CarAudio)
            string[] removeNames = { "Body", "Headlights", "TailLights", "ReverseLights", "WheelVisuals" };
            foreach (string n in removeNames)
            {
                Transform t = car.transform.Find(n);
                if (t != null) Object.DestroyImmediate(t.gameObject);
            }

            // Adjust BoxColliders to match Porsche 911 dimensions
            Transform colsT = car.transform.Find("Colliders");
            if (colsT != null)
            {
                BoxCollider[] boxes = colsT.GetComponents<BoxCollider>();
                if (boxes.Length >= 1) { boxes[0].center = new Vector3(0f, 0.52f, 0.03f); boxes[0].size = new Vector3(1.92f, 0.50f, 4.35f); }
                if (boxes.Length >= 2) { boxes[1].center = new Vector3(0f, 0.98f, -0.25f); boxes[1].size = new Vector3(1.56f, 0.45f, 2.15f); }
            }

            // Instantiate Porsche 911 GLB as child, preserving its root rotation/scale, and align tyres to Y=0
            GameObject model = Object.Instantiate(porscheAsset, car.transform);
            model.name = "Porsche911";
            model.transform.localPosition = new Vector3(-0.02f, 0.63f, 0f);

            // Hide ground shadow-catcher plane
            Transform plane = model.transform.Find("Root/Plane");
            if (plane != null) plane.gameObject.SetActive(false);

            CarController cc = car.GetComponent<CarController>();
            cc.headlightRenderer = null;
            cc.tailLightRenderer = null;
            cc.reverseLightRenderer = null;

            // Split combined front (Cylinder.001) and rear (Cylinder.000) wheel nodes into 4 steerable/spinning wheels
            Transform wheelVisuals = new GameObject("WheelVisuals").transform;
            wheelVisuals.SetParent(car.transform, false);

            Transform frontAxle = model.transform.Find("Root/Cylinder.001");
            Transform rearAxle = model.transform.Find("Root/Cylinder.000");

            // Use the straight (unsteered) Porsche wheel geometry from rearAxle for all 4 wheels
            // so front wheels spin true around local X without wobbling.
            Transform fl = SplitWheelSide(rearAxle, "Wheel_FL", wheelVisuals, true);
            Transform fr = SplitWheelSide(rearAxle, "Wheel_FR", wheelVisuals, false);
            Transform rl = SplitWheelSide(rearAxle, "Wheel_RL", wheelVisuals, true);
            Transform rr = SplitWheelSide(rearAxle, "Wheel_RR", wheelVisuals, false);

            if (fl != null) fl.localPosition = new Vector3(-0.78f, 0.33f, 1.27f);
            if (fr != null) fr.localPosition = new Vector3(0.78f, 0.33f, 1.27f);
            if (rl != null) rl.localPosition = new Vector3(-0.78f, 0.33f, -1.17f);
            if (rr != null) rr.localPosition = new Vector3(0.78f, 0.33f, -1.17f);

            if (frontAxle != null) frontAxle.gameObject.SetActive(false);
            if (rearAxle != null) rearAxle.gameObject.SetActive(false);

            cc.visualFL = fl;
            cc.visualFR = fr;
            cc.visualRL = rl;
            cc.visualRR = rr;

            // Align WheelColliders to Porsche axles
            AlignWheelCollider(cc.wheelFL, new Vector3(-0.78f, 0.44f, 1.27f), 0.33f);
            AlignWheelCollider(cc.wheelFR, new Vector3(0.78f, 0.44f, 1.27f), 0.33f);
            AlignWheelCollider(cc.wheelRL, new Vector3(-0.78f, 0.44f, -1.17f), 0.33f);
            AlignWheelCollider(cc.wheelRR, new Vector3(0.78f, 0.44f, -1.17f), 0.33f);
        }

        static void AlignWheelCollider(WheelCollider wc, Vector3 localPos, float radius)
        {
            if (wc == null) return;
            wc.transform.localPosition = localPos;
            wc.radius = radius;
            wc.suspensionDistance = 0.18f;
        }

        static Transform SplitWheelSide(Transform axleNode, string wheelName, Transform parent, bool leftSide)
        {
            if (axleNode == null) return null;
            var rootGo = new GameObject(wheelName);
            rootGo.transform.SetParent(parent, false);

            Bounds combined = new Bounds();
            bool hasCombined = false;

            // Collect per-child split meshes first so we can center the wheel pivot accurately
            var parts = new System.Collections.Generic.List<(Mesh mesh, Material[] mats)>();
            foreach (MeshFilter mf in axleNode.GetComponentsInChildren<MeshFilter>(true))
            {
                MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                if (mr == null || mf.sharedMesh == null) continue;
                // Skip brake caliper sub-object (Cylinder.000_3 / Cylinder.001_3) from spinning with the wheel
                if (mf.name.EndsWith("_3")) continue;

                Mesh split = ExtractHalfMesh(mf.sharedMesh, mf.transform, axleNode.root, leftSide);
                if (split == null || split.vertexCount == 0) continue;

                if (!hasCombined) { combined = split.bounds; hasCombined = true; }
                else combined.Encapsulate(split.bounds);
                parts.Add((split, mr.sharedMaterials));
            }

            if (!hasCombined) return rootGo.transform;

            Vector3 pivot = combined.center;
            rootGo.transform.localPosition = pivot;

            int idx = 0;
            foreach (var part in parts)
            {
                Mesh m = part.mesh;
                Vector3[] verts = m.vertices;
                for (int i = 0; i < verts.Length; i++) verts[i] -= pivot;
                m.vertices = verts;
                m.RecalculateBounds();
                string assetPath = AssetDatabase.GenerateUniqueAssetPath("Assets/Models/Porsche_" + wheelName + "_" + idx + ".asset");
                AssetDatabase.CreateAsset(m, assetPath);

                var child = new GameObject("Part_" + idx);
                child.transform.SetParent(rootGo.transform, false);
                child.AddComponent<MeshFilter>().sharedMesh = m;
                child.AddComponent<MeshRenderer>().sharedMaterials = part.mats;
                idx++;
            }
            return rootGo.transform;
        }

        static Mesh ExtractHalfMesh(Mesh src, Transform meshTransform, Transform carRoot, bool leftSide)
        {
            Vector3[] srcVerts = src.vertices;
            Vector3[] srcNorms = src.normals;
            Vector2[] srcUvs = src.uv;

            // Transform vertices into carRoot local space
            Matrix4x4 toCar = carRoot.worldToLocalMatrix * meshTransform.localToWorldMatrix;
            var newVerts = new System.Collections.Generic.List<Vector3>();
            var newNorms = new System.Collections.Generic.List<Vector3>();
            var newUvs = new System.Collections.Generic.List<Vector2>();
            var subTris = new System.Collections.Generic.List<int[]>();
            var remap = new System.Collections.Generic.Dictionary<int, int>();

            for (int s = 0; s < src.subMeshCount; s++)
            {
                int[] tris = src.GetTriangles(s);
                var kept = new System.Collections.Generic.List<int>();
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int i0 = tris[i], i1 = tris[i + 1], i2 = tris[i + 2];
                    Vector3 p0 = toCar.MultiplyPoint3x4(srcVerts[i0]);
                    Vector3 p1 = toCar.MultiplyPoint3x4(srcVerts[i1]);
                    Vector3 p2 = toCar.MultiplyPoint3x4(srcVerts[i2]);
                    float cx = (p0.x + p1.x + p2.x) / 3f;
                    if (leftSide ? (cx >= 0f) : (cx < 0f)) continue;

                    kept.Add(RemapVert(i0, p0, toCar, srcNorms, srcUvs, newVerts, newNorms, newUvs, remap));
                    kept.Add(RemapVert(i1, p1, toCar, srcNorms, srcUvs, newVerts, newNorms, newUvs, remap));
                    kept.Add(RemapVert(i2, p2, toCar, srcNorms, srcUvs, newVerts, newNorms, newUvs, remap));
                }
                subTris.Add(kept.ToArray());
            }

            if (newVerts.Count == 0) return null;
            var dst = new Mesh();
            dst.SetVertices(newVerts);
            if (newNorms.Count == newVerts.Count) dst.SetNormals(newNorms);
            if (newUvs.Count == newVerts.Count) dst.SetUVs(0, newUvs);
            dst.subMeshCount = subTris.Count;
            for (int s = 0; s < subTris.Count; s++) dst.SetTriangles(subTris[s], s);
            dst.RecalculateBounds();
            return dst;
        }

        static int RemapVert(int srcIdx, Vector3 carPos, Matrix4x4 toCar, Vector3[] srcNorms, Vector2[] srcUvs,
            System.Collections.Generic.List<Vector3> newVerts, System.Collections.Generic.List<Vector3> newNorms,
            System.Collections.Generic.List<Vector2> newUvs, System.Collections.Generic.Dictionary<int, int> remap)
        {
            int dstIdx;
            if (remap.TryGetValue(srcIdx, out dstIdx)) return dstIdx;
            dstIdx = newVerts.Count;
            remap[srcIdx] = dstIdx;
            newVerts.Add(carPos);
            if (srcNorms != null && srcIdx < srcNorms.Length)
                newNorms.Add(toCar.MultiplyVector(srcNorms[srcIdx]).normalized);
            if (srcUvs != null && srcIdx < srcUvs.Length)
                newUvs.Add(srcUvs[srcIdx]);
            return dstIdx;
        }

        static void CreateScenes(GameObject carPrefab)
        {
            if (!File.Exists(MainMenuScene))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                new GameObject("MainMenuBootstrap").AddComponent<MainMenuBootstrap>();
                RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(ResMat + "OWD_Skybox.mat");
                RenderSettings.ambientMode = AmbientMode.Trilight;
                EditorSceneManager.SaveScene(scene, MainMenuScene);
            }
            if (!File.Exists(GameScene))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var go = new GameObject("GameBootstrap");
                var gb = go.AddComponent<GameBootstrap>();
                gb.playerCarPrefab = carPrefab;
                // Linear fog enabled in the scene so the fog shader variants are kept in the build.
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.Linear;
                RenderSettings.fogStartDistance = 200f;
                RenderSettings.fogEndDistance = 700f;
                RenderSettings.skybox = AssetDatabase.LoadAssetAtPath<Material>(ResMat + "OWD_Skybox.mat");
                RenderSettings.ambientMode = AmbientMode.Trilight;
                EditorSceneManager.SaveScene(scene, GameScene);
            }
        }

        static void ConfigureBuildSettings()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainMenuScene, true),
                new EditorBuildSettingsScene(GameScene, true),
            };
        }

        static void ConfigurePlayerSettings()
        {
            PlayerSettings.productName = "Open Road";
            if (string.IsNullOrEmpty(PlayerSettings.companyName) || PlayerSettings.companyName == "DefaultCompany")
                PlayerSettings.companyName = "OpenWorldDriver";
            PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
            PlayerSettings.defaultIsNativeResolution = true;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = false;
            PlayerSettings.visibleInBackground = false;
        }

        [MenuItem("Open World Driver/2. Build Windows EXE", false, 2)]
        public static void BuildWindows()
        {
            if (!File.Exists(GameScene) || !File.Exists(MainMenuScene)) RunSetupInternal(false);
            ConfigureBuildSettings();
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string defaultDir = Path.Combine(projectRoot, "Builds");
            Directory.CreateDirectory(defaultDir);
            string folder = EditorUtility.SaveFolderPanel("Choose a folder for the Windows build", defaultDir, "Windows");
            if (string.IsNullOrEmpty(folder)) return;

            string exe = Path.Combine(folder, "OpenRoad.exe");
            var options = new BuildPlayerOptions();
            options.scenes = new[] { MainMenuScene, GameScene };
            options.locationPathName = exe;
            options.target = BuildTarget.StandaloneWindows64;
            options.options = BuildOptions.None;

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded)
            {
                Debug.Log("[Open World Driver] Build succeeded: " + exe + " (" + (report.summary.totalSize / (1024 * 1024)) + " MB)");
                EditorUtility.RevealInFinder(exe);
            }
            else
            {
                Debug.LogError("[Open World Driver] Build failed: " + report.summary.result + ". See the Console for details.");
            }
        }

        /// <summary>Command line: Unity.exe -batchmode -projectPath P -executeMethod OpenWorldDriver.EditorTools.ProjectSetup.BatchSetup -quit</summary>
        public static void BatchSetup()
        {
            RunSetupInternal(false);
        }

        /// <summary>Command line build to &lt;project&gt;/Builds/Windows/OpenRoad.exe (exit code 1 on failure).</summary>
        public static void BatchBuild()
        {
            CreateBaseMaterials();
            if (!File.Exists(GameScene) || !File.Exists(MainMenuScene)) RunSetupInternal(false);
            RebuildCarPrefab();
            ConfigureBuildSettings();
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "Windows");
            Directory.CreateDirectory(dir);
            var options = new BuildPlayerOptions();
            options.scenes = new[] { MainMenuScene, GameScene };
            options.locationPathName = Path.Combine(dir, "OpenRoad.exe");
            options.target = BuildTarget.StandaloneWindows64;
            options.options = BuildOptions.None;
            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log("[Open World Driver] Batch build result: " + report.summary.result);
            if (report.summary.result != BuildResult.Succeeded) EditorApplication.Exit(1);
        }

        [MenuItem("Open World Driver/4. Build Android APK", false, 4)]
        public static void BuildAndroid()
        {
            if (!File.Exists(GameScene) || !File.Exists(MainMenuScene)) RunSetupInternal(false);
            ConfigureBuildSettings();
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string defaultDir = Path.Combine(projectRoot, "Builds", "Android");
            Directory.CreateDirectory(defaultDir);
            string apk = EditorUtility.SaveFilePanel("Save Android APK", defaultDir, "OpenRoad", "apk");
            if (string.IsNullOrEmpty(apk)) return;
            BuildAndroidInternal(apk, true);
        }

        public static void BatchBuildAndroid()
        {
            CreateBaseMaterials();
            if (!File.Exists(GameScene) || !File.Exists(MainMenuScene)) RunSetupInternal(false);
            RebuildCarPrefab();
            ConfigureBuildSettings();
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Builds", "Android");
            Directory.CreateDirectory(dir);
            string apk = Path.Combine(dir, "OpenRoad.apk");
            BuildAndroidInternal(apk, false);
        }

        static void BuildAndroidInternal(string apkPath, bool interactive)
        {
            PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, "com.openworlddriver.openroad");
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;

            var options = new BuildPlayerOptions();
            options.scenes = new[] { MainMenuScene, GameScene };
            options.locationPathName = apkPath;
            options.target = BuildTarget.Android;
            options.options = BuildOptions.None;

            BuildReport report = BuildPipeline.BuildPlayer(options);
            Debug.Log("[Open World Driver] Android build result: " + report.summary.result);
            if (report.summary.result == BuildResult.Succeeded)
            {
                if (interactive) EditorUtility.RevealInFinder(apkPath);
            }
            else if (!interactive)
            {
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("Open World Driver/Open Main Menu Scene", false, 20)]
        public static void OpenMainMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo() && File.Exists(MainMenuScene))
                EditorSceneManager.OpenScene(MainMenuScene, OpenSceneMode.Single);
        }

        [MenuItem("Open World Driver/Open Game Scene", false, 21)]
        public static void OpenGame()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo() && File.Exists(GameScene))
                EditorSceneManager.OpenScene(GameScene, OpenSceneMode.Single);
        }

        [MenuItem("Open World Driver/Delete Saved Game", false, 40)]
        public static void DeleteSave()
        {
            SaveSystem.Delete();
            Debug.Log("[Open World Driver] Saved game deleted.");
        }
    }
}
