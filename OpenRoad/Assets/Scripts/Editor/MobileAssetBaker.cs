using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver.EditorTools
{
    /// <summary>
    /// Makes the Android build small and fast to load:
    ///  - bakes light copies of the big GLB models (forest, skyscrapers, villa, characters) with
    ///    512-1024 px ASTC-compressed textures into Assets/MobileBaked
    ///  - pre-bakes the forest tree prototypes (LOD meshes + impostors), so the phone does not have to
    ///  - during the Android build only: moves the original heavy models out of Resources and turns
    ///    Assets/MobileBaked/Res into a Resources folder; everything is put back right after the build
    /// The PC build is not affected.
    /// </summary>
    [InitializeOnLoad]
    public static class MobileAssetBaker
    {
        const int BakeVersion = 2;
        const string Root = "Assets/MobileBaked";
        const string VersionFile = Root + "/bake_version.txt";
        const string ResParked = Root + "/Res";
        const string ResLive = Root + "/Resources";
        const string MobileOut = ResParked + "/Mobile";
        const string CarDir = Root + "/Car";
        const string Excluded = "Assets/_AndroidExcluded";
        const string CarPrefabPath = "Assets/Prefabs/PlayerCar.prefab";
        const string CarBackup = "Library/OWD_PlayerCar_backup.prefab";

        static readonly string[] HeavyResources =
        {
            "pine_forest.glb", "pine_forest_at_sunset.glb", "super_low-poly_background_buildings.glb",
            "VillaOptimized.prefab", "Characters", "weapons",
        };

        static string texDir, matDir;
        static readonly Dictionary<KeyValuePair<Texture2D, string>, Texture2D> texCache = new Dictionary<KeyValuePair<Texture2D, string>, Texture2D>();
        static readonly Dictionary<Material, Material> matCache = new Dictionary<Material, Material>();

        static MobileAssetBaker()
        {
            EditorApplication.delayCall += () => { if (!BuildPipeline.isBuildingPlayer) RestoreIfInterrupted(); };
        }

        [MenuItem("Open World Driver/6. Rebake Mobile Assets", false, 6)]
        public static void RebakeMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EnsureBaked(true);
        }

        // ------------------------------------------------------------------ build hooks

        /// <summary>Puts everything back if a previous Android build was interrupted (crash, power cut).</summary>
        public static void RestoreIfInterrupted()
        {
            bool moved = AssetDatabase.IsValidFolder(Excluded) || AssetDatabase.IsValidFolder(ResLive);
            if (moved) Debug.Log("[Open World Driver] Restoring assets moved by an interrupted Android build.");
            EndAndroidBuild();
        }

        public static void BeginAndroidBuild()
        {
            RestoreIfInterrupted();
            EnsureFolder(Excluded);
            foreach (string name in HeavyResources)
            {
                string src = "Assets/Resources/" + name;
                if (!Exists(src)) continue;
                string err = AssetDatabase.MoveAsset(src, Excluded + "/" + name);
                if (!string.IsNullOrEmpty(err)) Debug.LogWarning("[Open World Driver] Could not exclude " + src + ": " + err);
            }
            if (AssetDatabase.IsValidFolder(ResParked))
            {
                string err = AssetDatabase.RenameAsset(ResParked, "Resources");
                if (!string.IsNullOrEmpty(err)) Debug.LogWarning("[Open World Driver] Could not activate mobile resources: " + err);
            }
            AssetDatabase.SaveAssets();
        }

        public static void EndAndroidBuild()
        {
            if (AssetDatabase.IsValidFolder(ResLive)) AssetDatabase.RenameAsset(ResLive, "Res");
            if (AssetDatabase.IsValidFolder(Excluded))
            {
                foreach (string name in HeavyResources)
                {
                    string src = Excluded + "/" + name;
                    if (!Exists(src)) continue;
                    string dst = "Assets/Resources/" + name;
                    if (Exists(dst)) { Debug.LogWarning("[Open World Driver] " + dst + " already exists; leaving " + src); continue; }
                    string err = AssetDatabase.MoveAsset(src, dst);
                    if (!string.IsNullOrEmpty(err)) Debug.LogWarning("[Open World Driver] Could not restore " + src + ": " + err);
                }
                if (Directory.GetFileSystemEntries(Excluded).Length == 0) AssetDatabase.DeleteAsset(Excluded);
            }
            if (File.Exists(CarBackup))
            {
                File.Copy(CarBackup, CarPrefabPath, true);
                File.Delete(CarBackup);
                AssetDatabase.ImportAsset(CarPrefabPath, ImportAssetOptions.ForceUpdate);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>Swaps the player car's materials for compressed-texture copies (restored by EndAndroidBuild).</summary>
        public static void ApplyToCarPrefab()
        {
            if (!File.Exists(CarPrefabPath)) return;
            File.Copy(CarPrefabPath, CarBackup, true);
            if (AssetDatabase.IsValidFolder(CarDir)) AssetDatabase.DeleteAsset(CarDir);
            BeginSession(CarDir + "/Textures", CarDir + "/Materials");
            GameObject root = PrefabUtility.LoadPrefabContents(CarPrefabPath);
            int n = SwapMaterials(root, 1024);
            PrefabUtility.SaveAsPrefabAsset(root, CarPrefabPath);
            PrefabUtility.UnloadPrefabContents(root);
            Debug.Log("[Open World Driver] Mobile car: " + n + " materials swapped.");
        }

        // ------------------------------------------------------------------ baking

        public static void EnsureBaked(bool force)
        {
            if (!force && File.Exists(VersionFile) && File.ReadAllText(VersionFile).Trim() == BakeVersion.ToString()
                && File.Exists(MobileOut + "/ForestBake.asset"))
            {
                Debug.Log("[Open World Driver] Mobile assets are up to date.");
                return;
            }
            var t0 = System.DateTime.Now;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            if (AssetDatabase.IsValidFolder(Root)) AssetDatabase.DeleteAsset(Root);
            BeginSession(Root + "/Textures", Root + "/Materials");
            EnsureFolder(Root + "/Meshes");
            EnsureFolder(MobileOut);

            BakeForest();
            BakePrefab("super_low-poly_background_buildings", 1024);
            BakeVilla();
            if (File.Exists("Assets/Resources/weapons/9_mm.glb")) BakePrefab("weapons/9_mm", 1024);
            foreach (string f in Directory.GetFiles("Assets/Resources/Characters", "*.glb"))
                BakePrefab("Characters/" + Path.GetFileNameWithoutExtension(f), 512);

            File.WriteAllText(VersionFile, BakeVersion.ToString());
            AssetDatabase.ImportAsset(VersionFile);
            AssetDatabase.SaveAssets();
            Debug.Log("[Open World Driver] Mobile assets baked in " + (System.DateTime.Now - t0).TotalSeconds.ToString("0") + " s (" +
                      texCache.Count + " textures, " + matCache.Count + " materials).");
        }

        static void BeginSession(string textures, string materials)
        {
            texDir = textures;
            matDir = materials;
            EnsureFolder(texDir);
            EnsureFolder(matDir);
            texCache.Clear();
            matCache.Clear();
        }

        static void BakeForest()
        {
            GlbForestBuilder.ClearMaterialCache();
            List<GlbForestRenderer.Proto> protos = GlbForestBuilder.CreatePrototypesFromGlb();
            if (protos.Count == 0) { Debug.LogWarning("[Open World Driver] Forest GLB not found - mobile forest not baked."); return; }

            var saved = new Dictionary<Material, Material>();
            var entries = new List<ForestBakeData.Entry>();
            for (int i = 0; i < protos.Count; i++)
            {
                GlbForestRenderer.Proto p = protos[i];
                var e = new ForestBakeData.Entry
                {
                    name = p.name,
                    kind = p.isLog ? 2 : (p.isBush ? 1 : 0),
                    height = p.height,
                    radius = p.radius,
                    trunkRadius = p.trunkRadius,
                    lod0 = SaveMesh(p.lod0, "Forest_" + i + "_LOD0"),
                    lod1 = SaveMesh(p.lod1, "Forest_" + i + "_LOD1"),
                    lod2 = SaveMesh(p.lod2, "Forest_" + i + "_LOD2"),
                    bark = SaveRuntimeMaterial(p.mats[0], saved, 1024),
                    leaves = SaveRuntimeMaterial(p.mats.Length > 1 ? p.mats[1] : null, saved, 1024),
                    impostor = SaveRuntimeMaterial(p.impostorMat, saved, 512),
                };
                entries.Add(e);
            }
            var data = ScriptableObject.CreateInstance<ForestBakeData>();
            data.entries = entries.ToArray();
            AssetDatabase.CreateAsset(data, MobileOut + "/ForestBake.asset");
            GlbForestBuilder.ClearMaterialCache();
            Debug.Log("[Open World Driver] Mobile forest: " + entries.Count + " prototypes baked.");
        }

        static Mesh SaveMesh(Mesh m, string name)
        {
            if (m == null) return null;
            m.name = name;
            MeshUtility.SetMeshCompression(m, ModelImporterMeshCompression.Low);
            AssetDatabase.CreateAsset(m, Root + "/Meshes/" + name + ".asset");
            var so = new SerializedObject(m);
            SerializedProperty readable = so.FindProperty("m_IsReadable");
            if (readable != null) { readable.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }
            return m;
        }

        /// <summary>Saves a material that only exists in memory, with its textures replaced by compressed copies.</summary>
        static Material SaveRuntimeMaterial(Material m, Dictionary<Material, Material> saved, int maxTex)
        {
            if (m == null) return null;
            Material r;
            if (saved.TryGetValue(m, out r)) return r;
            ReplaceTextures(m, maxTex);
            AssetDatabase.CreateAsset(m, UniquePath(matDir, m.name, ".mat"));
            saved[m] = m;
            return m;
        }

        static void BakePrefab(string resourcePath, int maxTex)
        {
            GameObject src = Resources.Load<GameObject>(resourcePath);
            if (src == null) { Debug.LogWarning("[Open World Driver] " + resourcePath + " not found - mobile copy skipped."); return; }
            GameObject inst = Object.Instantiate(src);
            inst.name = src.name;
            int n = SwapMaterials(inst, maxTex);
            string outPath = MobileOut + "/" + resourcePath + ".prefab";
            EnsureFolder(Path.GetDirectoryName(outPath).Replace('\\', '/'));
            PrefabUtility.SaveAsPrefabAsset(inst, outPath);
            Object.DestroyImmediate(inst);
            Debug.Log("[Open World Driver] Mobile " + resourcePath + ": " + n + " materials swapped.");
        }

        /// <summary>Villa for phones: compressed textures, and the mid LOD used up close (the 91 MB near LOD is dropped).</summary>
        static void BakeVilla()
        {
            GameObject src = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/VillaOptimized.prefab");
            if (src == null) return;
            GameObject inst = Object.Instantiate(src);
            inst.name = src.name;
            Transform near = inst.transform.Find("LOD0_Near");
            Transform mid = inst.transform.Find("LOD1_Mid");
            Transform far = inst.transform.Find("LOD2_Far");
            if (near != null && mid != null && far != null)
            {
                Object.DestroyImmediate(near.gameObject);
                foreach (Renderer r in mid.GetComponentsInChildren<Renderer>(true)) r.shadowCastingMode = ShadowCastingMode.On;
                LODGroup lg = inst.GetComponent<LODGroup>();
                if (lg != null)
                {
                    lg.SetLODs(new[]
                    {
                        new LOD(0.05f, mid.GetComponentsInChildren<Renderer>(true)),
                        new LOD(0.004f, far.GetComponentsInChildren<Renderer>(true)),
                    });
                    lg.RecalculateBounds();
                }
            }
            int n = SwapMaterials(inst, 512);
            PrefabUtility.SaveAsPrefabAsset(inst, MobileOut + "/VillaOptimized.prefab");
            Object.DestroyImmediate(inst);
            Debug.Log("[Open World Driver] Mobile villa: " + n + " materials swapped.");
        }

        // ------------------------------------------------------------------ materials & textures

        static int SwapMaterials(GameObject root, int maxTex)
        {
            int swapped = 0;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    Material m = MobileMaterial(mats[i], maxTex);
                    if (m != mats[i]) { mats[i] = m; changed = true; swapped++; }
                }
                if (changed) r.sharedMaterials = mats;
            }
            return swapped;
        }

        static Material MobileMaterial(Material src, int maxTex)
        {
            if (src == null || !NeedsSwap(src, maxTex)) return src;
            Material m;
            if (matCache.TryGetValue(src, out m)) return m;
            m = new Material(src);
            m.name = src.name;
            ReplaceTextures(m, maxTex);
            AssetDatabase.CreateAsset(m, UniquePath(matDir, src.name, ".mat"));
            matCache[src] = m;
            return m;
        }

        static bool NeedsSwap(Material m, int maxTex)
        {
            if (AssetDatabase.GetAssetPath(m).StartsWith(Root)) return false;
            foreach (string prop in m.GetTexturePropertyNames())
            {
                Texture2D t = m.GetTexture(prop) as Texture2D;
                if (t != null && ShouldConvert(t, maxTex)) return true;
            }
            return false;
        }

        static bool ShouldConvert(Texture2D t, int maxTex)
        {
            string path = AssetDatabase.GetAssetPath(t);
            if (path.StartsWith(Root)) return false;
            // Plain image files: just cap their Android size on the original importer
            var ti = string.IsNullOrEmpty(path) ? null : AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null)
            {
                LimitAndroid(ti, maxTex);
                return false;
            }
            return true; // embedded in a GLB, or created in memory
        }

        static void LimitAndroid(TextureImporter ti, int maxTex)
        {
            TextureImporterPlatformSettings ps = ti.GetPlatformTextureSettings("Android");
            if (ps.overridden && ps.maxTextureSize <= maxTex) return;
            ps.overridden = true;
            ps.maxTextureSize = maxTex;
            ps.format = TextureImporterFormat.Automatic;
            ti.SetPlatformTextureSettings(ps);
            ti.SaveAndReimport();
        }

        static void ReplaceTextures(Material m, int maxTex)
        {
            foreach (string prop in m.GetTexturePropertyNames())
            {
                Texture2D t = m.GetTexture(prop) as Texture2D;
                if (t == null || !ShouldConvert(t, maxTex)) continue;
                Texture2D c = MobileTexture(t, prop, maxTex);
                if (c != null) m.SetTexture(prop, c);
            }
        }

        static Texture2D MobileTexture(Texture2D src, string prop, int maxTex)
        {
            string low = prop.ToLowerInvariant();
            bool normal = low.Contains("normal") || low.Contains("bump");
            bool linear = normal || low.Contains("metal") || low.Contains("rough") || low.Contains("occlusion") || low.Contains("mask");
            int max = linear ? Mathf.Min(maxTex, 512) : maxTex;
            var key = new KeyValuePair<Texture2D, string>(src, max + "_" + (normal ? "n" : (linear ? "l" : "c")));
            Texture2D cached;
            if (texCache.TryGetValue(key, out cached)) return cached;

            int w = src.width, h = src.height;
            while (w > max || h > max) { w = Mathf.Max(4, w / 2); h = Mathf.Max(4, h / 2); }

            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32,
                linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            Graphics.Blit(src, rt);
            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            t.Apply(false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            bool hasAlpha = false;
            if (!linear)
                foreach (Color32 c in t.GetPixels32()) if (c.a < 250) { hasAlpha = true; break; }
            byte[] png = t.EncodeToPNG();
            Object.DestroyImmediate(t);

            string path = UniquePath(texDir, string.IsNullOrEmpty(src.name) ? "tex" : src.name, ".png");
            File.WriteAllBytes(path, png);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !linear;
            ti.alphaSource = hasAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = hasAlpha;
            ti.mipmapEnabled = true;
            ti.wrapMode = src.wrapMode;
            ti.filterMode = src.filterMode;
            int size = Mathf.Max(32, Mathf.NextPowerOfTwo(Mathf.Max(w, h)));
            ti.maxTextureSize = size;
            ti.textureCompression = TextureImporterCompression.Compressed;
            TextureImporterPlatformSettings ps = ti.GetPlatformTextureSettings("Android");
            ps.overridden = true;
            ps.maxTextureSize = size;
            ps.format = TextureImporterFormat.ASTC_6x6;
            ps.compressionQuality = 50;
            ti.SetPlatformTextureSettings(ps);
            ti.SaveAndReimport();

            Texture2D result = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            texCache[key] = result;
            return result;
        }

        // ------------------------------------------------------------------ helpers

        static string UniquePath(string dir, string name, string ext)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char ch in name) sb.Append(char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_');
            string safe = sb.Length == 0 ? "asset" : sb.ToString();
            if (safe.Length > 60) safe = safe.Substring(0, 60);
            return AssetDatabase.GenerateUniqueAssetPath(dir + "/" + safe + ext);
        }

        static bool Exists(string assetPath)
        {
            return File.Exists(assetPath) || AssetDatabase.IsValidFolder(assetPath);
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
