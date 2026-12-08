using UnityEditor;

namespace OpenWorldDriver.EditorTools
{
    /// <summary>
    /// Import settings for the images pulled out of the GLB models by tools/glb_to_gltf.py
    /// (files named  model_tex/NN_label__c.png  with role c = colour, l = linear data, n = normal map),
    /// and for the Poly Haven glTF textures (role read from the _diff / _nor_gl / _arm suffix).
    /// They are block-compressed (DXT/BC) and capped at 2048 px, instead of the uncompressed
    /// RGBA32 copies glTFast makes for images embedded in a .glb (about 8x less memory).
    /// </summary>
    public class GltfTextureImport : AssetPostprocessor
    {
        const int MaxSize = 2048;

        void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            string file = System.IO.Path.GetFileNameWithoutExtension(path);
            char role;
            if (path.Contains("_tex/"))
            {
                int tag = file.LastIndexOf("__", System.StringComparison.Ordinal);
                if (tag < 0 || tag + 3 != file.Length) return;
                role = file[tag + 2];
                if (role != 'c' && role != 'l' && role != 'n') return;
            }
            else if (path.Contains("/Resources/Realistic/") && path.Contains("/textures/"))
            {
                // Poly Haven naming: name_diff_2k.jpg, name_nor_gl_2k.jpg, name_arm_2k.jpg, name_rough_2k.jpg ...
                string f = file.ToLowerInvariant();
                if (f.Contains("_nor_gl") || f.Contains("_normal")) role = 'n';
                else if (f.Contains("_arm") || f.Contains("_rough") || f.Contains("_metal") || f.Contains("_ao_") || f.EndsWith("_ao")) role = 'l';
                else role = 'c';
            }
            else return;

            var ti = (TextureImporter)assetImporter;
            ti.textureType = role == 'n' ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = role == 'c';
            ti.mipmapEnabled = true;
            ti.isReadable = false;
            ti.maxTextureSize = MaxSize;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.crunchedCompression = false;

            TextureImporterPlatformSettings ps = ti.GetPlatformTextureSettings("Standalone");
            ps.overridden = true;
            ps.maxTextureSize = MaxSize;
            ps.format = TextureImporterFormat.Automatic; // DXT1 / DXT5 / BC5 (normal maps)
            ps.textureCompression = TextureImporterCompression.Compressed;
            ti.SetPlatformTextureSettings(ps);
        }

        /// <summary>Re-imports Poly Haven textures that were imported before this rule existed.</summary>
        public static void FixPolyHavenImports()
        {
            int n = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Resources/Realistic/Props" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.Contains("/textures/")) continue;
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                TextureImporterPlatformSettings ps = ti.GetPlatformTextureSettings("Standalone");
                if (ps.overridden && ps.maxTextureSize == MaxSize) continue;
                ti.SaveAndReimport();
                n++;
            }
            if (n > 0) UnityEngine.Debug.Log("[Open World Driver] Re-imported " + n + " Poly Haven textures.");
        }
    }
}
