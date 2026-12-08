using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>
    /// Creates and caches runtime materials. Base materials live in Assets/Resources/Materials
    /// (created by "Open World Driver > Setup Project") so their shaders and shader variants are
    /// guaranteed to be included in the Windows build. Falls back to Shader.Find in the editor.
    /// </summary>
    public static class MaterialLibrary
    {
        static Material litBase, emissiveBase, transparentBase, particleBase, skyboxBase, terrainBase, cloudBase;
        static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        static readonly List<Material> nightMaterials = new List<Material>();
        static readonly List<Color> nightColors = new List<Color>();
        static float nightFactor;

        public static readonly Color NightWindowColor = new Color(1.25f, 1.05f, 0.75f);

        static Shader FindShader(params string[] names)
        {
            foreach (string n in names)
            {
                Shader s = Shader.Find(n);
                if (s != null) return s;
            }
            return null;
        }

        static Material LoadBase(ref Material field, string resourceName, System.Func<Material> fallback)
        {
            if (field != null) return field;
            field = Resources.Load<Material>("Materials/" + resourceName);
            if (field == null) field = fallback();
            return field;
        }

        public static void ConfigureTransparent(Material m)
        {
            m.SetFloat("_Mode", 2f);
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.DisableKeyword("_ALPHATEST_ON");
            m.EnableKeyword("_ALPHABLEND_ON");
            m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            m.renderQueue = 3000;
        }

        public static void ConfigureEmissive(Material m)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        }

        static Material LitBase
        {
            get { return LoadBase(ref litBase, "OWD_Lit", () => new Material(FindShader("Standard", "Legacy Shaders/Diffuse", "Unlit/Color"))); }
        }

        static Material EmissiveBase
        {
            get
            {
                return LoadBase(ref emissiveBase, "OWD_Emissive", () =>
                {
                    var m = new Material(FindShader("Standard", "Legacy Shaders/Diffuse", "Unlit/Color"));
                    ConfigureEmissive(m);
                    return m;
                });
            }
        }

        static Material TransparentBase
        {
            get
            {
                return LoadBase(ref transparentBase, "OWD_Transparent", () =>
                {
                    var m = new Material(FindShader("Standard", "Legacy Shaders/Transparent/Diffuse"));
                    ConfigureTransparent(m);
                    return m;
                });
            }
        }

        static Material ParticleBase
        {
            get
            {
                return LoadBase(ref particleBase, "OWD_Particle", () =>
                    new Material(FindShader("Legacy Shaders/Particles/Alpha Blended", "Particles/Standard Unlit", "Mobile/Particles/Alpha Blended", "Sprites/Default")));
            }
        }

        static void SetFloatSafe(Material m, string prop, float v)
        {
            if (m.HasProperty(prop)) m.SetFloat(prop, v);
        }

        static bool TryCache(string key, out Material m)
        {
            if (cache.TryGetValue(key, out m) && m != null) return true;
            m = null;
            return false;
        }

        public static Material Lit(string key, Color color, Texture tex = null, float smoothness = 0.1f, float metallic = 0f)
        {
            Material m;
            if (TryCache(key, out m)) return m;
            m = new Material(LitBase);
            m.name = key;
            m.color = color;
            if (tex != null) m.mainTexture = tex;
            SetFloatSafe(m, "_Glossiness", smoothness);
            SetFloatSafe(m, "_Metallic", metallic);
            cache[key] = m;
            return m;
        }

        /// <summary>Emissive material. If nightOnly, emission scales with the day/night cycle.</summary>
        public static Material Emissive(string key, Color color, Color emission, Texture tex = null, Texture emissionTex = null, bool nightOnly = false, float smoothness = 0.3f)
        {
            Material m;
            if (TryCache(key, out m)) return m;
            m = new Material(EmissiveBase);
            m.name = key;
            m.color = color;
            if (tex != null) m.mainTexture = tex;
            if (emissionTex != null && m.HasProperty("_EmissionMap")) m.SetTexture("_EmissionMap", emissionTex);
            SetFloatSafe(m, "_Glossiness", smoothness);
            SetFloatSafe(m, "_Metallic", 0f);
            ConfigureEmissive(m);
            if (nightOnly)
            {
                nightMaterials.Add(m);
                nightColors.Add(emission);
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", emission * nightFactor);
            }
            else if (m.HasProperty("_EmissionColor"))
            {
                m.SetColor("_EmissionColor", emission);
            }
            cache[key] = m;
            return m;
        }

        public static Material Transparent(string key, Color color, float smoothness = 0.5f)
        {
            Material m;
            if (TryCache(key, out m)) return m;
            m = new Material(TransparentBase);
            m.name = key;
            ConfigureTransparent(m);
            m.color = color;
            SetFloatSafe(m, "_Glossiness", smoothness);
            cache[key] = m;
            return m;
        }

        public static Material Particle(string key, Texture tex, Color tint)
        {
            Material m;
            if (TryCache(key, out m)) return m;
            m = new Material(ParticleBase);
            m.name = key;
            if (tex != null) m.mainTexture = tex;
            if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", tint);
            if (m.HasProperty("_Color")) m.SetColor("_Color", tint);
            cache[key] = m;
            return m;
        }

        /// <summary>A fresh copy of the procedural skybox (safe to modify at runtime).</summary>
        public static Material NewSkybox()
        {
            Material b = LoadBase(ref skyboxBase, "OWD_Skybox", () =>
            {
                Shader s = FindShader("Skybox/Procedural");
                return s != null ? new Material(s) : null;
            });
            return b != null ? new Material(b) : null;
        }

        public static Material TerrainMaterial()
        {
            Material b = LoadBase(ref terrainBase, "OWD_Terrain", () =>
            {
                Shader s = FindShader("Nature/Terrain/Standard", "Nature/Terrain/Diffuse");
                return s != null ? new Material(s) : null;
            });
            return b != null ? new Material(b) : null;
        }

        /// <summary>Fog-free unlit cloud material (copy). Falls back to the transparent material.</summary>
        public static Material NewCloudMaterial()
        {
            Material b = LoadBase(ref cloudBase, "OWD_Cloud", () =>
            {
                Shader s = FindShader("OpenWorldDriver/CloudUnlit");
                return s != null ? new Material(s) : null;
            });
            if (b != null) return new Material(b);
            var t = new Material(TransparentBase);
            ConfigureTransparent(t);
            return t;
        }

        /// <summary>0 = day (night lights off), 1 = full night.</summary>
        public static void SetNightFactor(float f)
        {
            if (Mathf.Abs(f - nightFactor) < 0.002f) return;
            nightFactor = f;
            for (int i = nightMaterials.Count - 1; i >= 0; i--)
            {
                Material m = nightMaterials[i];
                if (m == null)
                {
                    nightMaterials.RemoveAt(i);
                    nightColors.RemoveAt(i);
                    continue;
                }
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", nightColors[i] * f);
            }
        }
    }
}
