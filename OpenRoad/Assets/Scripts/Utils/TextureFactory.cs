using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Generates all textures procedurally at startup (no image files needed).
    /// Small sizes (128-256 px) keep memory and load time low on integrated GPUs.
    /// </summary>
    public static partial class TextureFactory
    {
        static readonly Dictionary<string, Texture2D> cache = new Dictionary<string, Texture2D>();

        static Texture2D Cached(string key, System.Func<Texture2D> make)
        {
            Texture2D t;
            if (cache.TryGetValue(key, out t) && t != null) return t;
            t = make();
            t.name = key;
            cache[key] = t;
            return t;
        }

        static Texture2D Create(int w, int h, Color32[] px, bool mip, TextureWrapMode wrap, int aniso)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, mip);
            t.wrapMode = wrap;
            t.filterMode = FilterMode.Bilinear;
            t.anisoLevel = aniso;
            t.SetPixels32(px);
            t.Apply(mip, true);
            return t;
        }

        /// <summary>Seamlessly tileable Perlin noise; x,y in [0, period).</summary>
        static float TileNoise(float x, float y, float period, float seed)
        {
            float a = Mathf.PerlinNoise(x + seed, y + seed);
            float b = Mathf.PerlinNoise(x - period + seed, y + seed);
            float c = Mathf.PerlinNoise(x + seed, y - period + seed);
            float d = Mathf.PerlinNoise(x - period + seed, y - period + seed);
            float u = x / period, v = y / period;
            return Mathf.Lerp(Mathf.Lerp(a, b, u), Mathf.Lerp(c, d, u), v);
        }

        /// <summary>Tileable fractal noise; u,v in [0,1).</summary>
        static float Fbm(float u, float v, float basePeriod, int octaves, float seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f, period = basePeriod;
            for (int o = 0; o < octaves; o++)
            {
                sum += TileNoise(u * period, v * period, period, seed + o * 17.3f) * amp;
                norm += amp;
                amp *= 0.5f;
                period *= 2f;
            }
            float n = sum / norm;
            return Mathf.Clamp01((n - 0.5f) * 1.8f + 0.5f);
        }

        static Color32 Opaque(Color c)
        {
            c.a = 1f;
            return c;
        }

        static Texture2D NoiseTexture(int size, Color a, Color b, float period, int octaves, float seed, float speckle)
        {
            var px = new Color32[size * size];
            var rnd = new System.Random((int)(seed * 1000f));
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float n = Fbm(x / (float)size, y / (float)size, period, octaves, seed);
                    Color c = Color.Lerp(a, b, n);
                    float s = 1f + ((float)rnd.NextDouble() - 0.5f) * speckle * 2f;
                    px[y * size + x] = Opaque(c * s);
                }
            }
            return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
        }

        // ------------------------------------------------------------------ Terrain
        public static Texture2D Grass()
        {
            return Cached("tex_grass", () => NoiseTexture(256, new Color(0.20f, 0.36f, 0.13f), new Color(0.37f, 0.54f, 0.19f), 4f, 4, 11f, 0.10f));
        }

        public static Texture2D Meadow()
        {
            return Cached("tex_meadow", () => NoiseTexture(256, new Color(0.40f, 0.45f, 0.20f), new Color(0.62f, 0.60f, 0.30f), 4f, 4, 23f, 0.10f));
        }

        public static Texture2D Soil()
        {
            return Cached("tex_soil", () => NoiseTexture(256, new Color(0.30f, 0.21f, 0.12f), new Color(0.45f, 0.33f, 0.20f), 5f, 4, 41f, 0.12f));
        }

        public static Texture2D Rock()
        {
            return Cached("tex_rock", () =>
            {
                const int size = 256;
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        float n = Fbm(u, v, 4f, 5, 37f);
                        float streak = Fbm(u, v * 0.25f + 0.1f, 8f, 2, 51f);
                        float g = Mathf.Lerp(0.33f, 0.58f, n) * Mathf.Lerp(0.85f, 1.1f, streak);
                        px[y * size + x] = Opaque(new Color(g * 1.02f, g, g * 0.95f));
                    }
                }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }

        public static Texture2D Crops()
        {
            return Cached("tex_crops", () =>
            {
                const int size = 256;
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        float n = Fbm(u, v, 4f, 3, 71f);
                        float row = Mathf.Repeat(u * 16f, 1f);
                        bool furrow = row < 0.32f;
                        Color crop = Color.Lerp(new Color(0.55f, 0.58f, 0.18f), new Color(0.78f, 0.70f, 0.28f), n);
                        Color soil = Color.Lerp(new Color(0.30f, 0.22f, 0.13f), new Color(0.40f, 0.30f, 0.18f), n);
                        px[y * size + x] = Opaque(furrow ? soil : crop);
                    }
                }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }

        // ------------------------------------------------------------------ Roads & city ground
        public static Texture2D Asphalt()
        {
            return Cached("tex_asphalt", () => NoiseTexture(256, new Color(0.17f, 0.17f, 0.18f), new Color(0.27f, 0.27f, 0.28f), 8f, 3, 91f, 0.12f));
        }

        public static Texture2D Gravel()
        {
            return Cached("tex_gravel", () => NoiseTexture(128, new Color(0.33f, 0.30f, 0.25f), new Color(0.48f, 0.44f, 0.37f), 8f, 3, 61f, 0.25f));
        }

        /// <summary>Road surface. U runs across the road (0..1), V along it (one tile = 12 m).</summary>
        public static Texture2D Road(int lanesPerDirection)
        {
            return Cached("tex_road_" + lanesPerDirection, () =>
            {
                const int w = 128, h = 256;
                var px = new Color32[w * h];
                var rnd = new System.Random(7 + lanesPerDirection);
                Color white = new Color(0.88f, 0.88f, 0.85f);
                Color yellow = new Color(0.92f, 0.75f, 0.2f);
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        float u = (x + 0.5f) / w, v = (y + 0.5f) / h;
                        float n = Fbm(u, v, 4f, 3, 13f);
                        float g = Mathf.Lerp(0.18f, 0.27f, n) * (1f + ((float)rnd.NextDouble() - 0.5f) * 0.18f);
                        Color c = new Color(g, g, g * 1.04f);

                        // subtle darker tyre tracks
                        float track = Mathf.Repeat(u * (lanesPerDirection * 2f), 1f);
                        if (Mathf.Abs(track - 0.3f) < 0.06f || Mathf.Abs(track - 0.7f) < 0.06f) c *= 0.9f;

                        // edge lines
                        if ((u > 0.03f && u < 0.055f) || (u > 0.945f && u < 0.97f)) c = white;

                        if (lanesPerDirection <= 1)
                        {
                            if (Mathf.Abs(u - 0.5f) < 0.012f && v < 0.5f) c = white;
                        }
                        else
                        {
                            if (Mathf.Abs(u - 0.488f) < 0.007f || Mathf.Abs(u - 0.512f) < 0.007f) c = yellow;
                            if ((Mathf.Abs(u - 0.265f) < 0.008f || Mathf.Abs(u - 0.735f) < 0.008f) && v < 0.42f) c = white;
                        }
                        px[y * w + x] = Opaque(c);
                    }
                }
                return Create(w, h, px, true, TextureWrapMode.Repeat, 8);
            });
        }

        public static Texture2D Sidewalk()
        {
            return Cached("tex_sidewalk", () =>
            {
                const int size = 128;
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float n = Fbm(x / (float)size, y / (float)size, 4f, 3, 101f);
                        float g = Mathf.Lerp(0.52f, 0.66f, n);
                        bool joint = (x % 64) < 2 || (y % 64) < 2;
                        if (joint) g *= 0.7f;
                        px[y * size + x] = Opaque(new Color(g, g * 0.98f, g * 0.95f));
                    }
                }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }

        // ------------------------------------------------------------------ Buildings
        static readonly Color[] WallColors =
        {
            new Color(0.78f, 0.71f, 0.58f), // beige
            new Color(0.60f, 0.60f, 0.62f), // concrete
            new Color(0.55f, 0.28f, 0.21f), // brick
            new Color(0.24f, 0.33f, 0.42f), // glass tower
            new Color(0.90f, 0.88f, 0.82f), // white plaster house
            new Color(0.88f, 0.74f, 0.46f), // yellow house
        };

        public static Texture2D FacadeAlbedo(int variant)
        {
            BuildFacade(variant);
            return cache["tex_facade_a_" + variant];
        }

        public static Texture2D FacadeEmission(int variant)
        {
            BuildFacade(variant);
            return cache["tex_facade_e_" + variant];
        }

        static void BuildFacade(int variant)
        {
            Texture2D existing;
            if (cache.TryGetValue("tex_facade_a_" + variant, out existing) && existing != null &&
                cache.TryGetValue("tex_facade_e_" + variant, out existing) && existing != null) return;

            const int size = 256;
            bool house = variant >= 4;
            int cells = house ? 2 : 4;
            int cellPx = size / cells;
            var albedo = new Color32[size * size];
            var emission = new Color32[size * size];
            var rnd = new System.Random(1000 + variant * 31);
            Color wall = WallColors[Mathf.Clamp(variant, 0, WallColors.Length - 1)];

            float wx0, wx1, wy0, wy1;
            if (variant == 3) { wx0 = 0.05f; wx1 = 0.95f; wy0 = 0.08f; wy1 = 0.92f; }
            else if (house) { wx0 = 0.28f; wx1 = 0.72f; wy0 = 0.35f; wy1 = 0.8f; }
            else { wx0 = 0.2f; wx1 = 0.8f; wy0 = 0.22f; wy1 = 0.86f; }

            bool[,] lit = new bool[cells, cells];
            float[,] litStrength = new float[cells, cells];
            for (int cy = 0; cy < cells; cy++)
                for (int cx = 0; cx < cells; cx++)
                {
                    lit[cx, cy] = rnd.NextDouble() < 0.5;
                    litStrength[cx, cy] = 0.6f + (float)rnd.NextDouble() * 0.4f;
                }

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int cx = x / cellPx, cy = y / cellPx;
                    float lu = (x % cellPx) / (float)cellPx;
                    float lv = (y % cellPx) / (float)cellPx;
                    float n = Fbm(x / (float)size, y / (float)size, 8f, 2, 300f + variant);
                    Color c = wall * Mathf.Lerp(0.9f, 1.07f, n);
                    Color e = Color.black;

                    bool door = house && cx == 0 && cy == 0 && lu > 0.36f && lu < 0.64f && lv < 0.78f;
                    bool window = !door && lu > wx0 && lu < wx1 && lv > wy0 && lv < wy1;
                    if (door)
                    {
                        c = new Color(0.33f, 0.2f, 0.12f);
                    }
                    else if (window)
                    {
                        bool frame = lu < wx0 + 0.03f || lu > wx1 - 0.03f || lv < wy0 + 0.03f || lv > wy1 - 0.03f;
                        bool mullion = !house && variant != 3 && Mathf.Abs(lu - 0.5f) < 0.015f;
                        if (frame || mullion)
                        {
                            c = variant == 3 ? new Color(0.15f, 0.17f, 0.2f) : new Color(0.25f, 0.25f, 0.27f);
                        }
                        else
                        {
                            float grad = Mathf.InverseLerp(wy0, wy1, lv);
                            c = Color.Lerp(new Color(0.10f, 0.14f, 0.20f), new Color(0.35f, 0.45f, 0.55f), grad * 0.8f + n * 0.2f);
                            if (lit[cx, cy])
                            {
                                float s = litStrength[cx, cy];
                                e = new Color(1f, 0.82f, 0.52f) * s;
                            }
                        }
                    }
                    else if (!house && lv < 0.05f)
                    {
                        c *= 0.8f; // floor ledge
                    }
                    albedo[y * size + x] = Opaque(c);
                    emission[y * size + x] = Opaque(e);
                }
            }
            var a = Create(size, size, albedo, true, TextureWrapMode.Repeat, 4);
            a.name = "tex_facade_a_" + variant;
            var em = Create(size, size, emission, true, TextureWrapMode.Repeat, 1);
            em.name = "tex_facade_e_" + variant;
            cache["tex_facade_a_" + variant] = a;
            cache["tex_facade_e_" + variant] = em;
        }

        public static Texture2D RoofTiles()
        {
            return Cached("tex_roof", () =>
            {
                const int size = 128;
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float n = Fbm(x / (float)size, y / (float)size, 4f, 2, 401f);
                        int row = y / 16;
                        int ox = (row % 2) * 8;
                        bool gap = (y % 16) < 2 || ((x + ox) % 16) < 1;
                        float g = Mathf.Lerp(0.75f, 1f, n) * (gap ? 0.6f : 1f);
                        px[y * size + x] = Opaque(new Color(g, g, g));
                    }
                }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }

        public static Texture2D FlatRoof()
        {
            return Cached("tex_flatroof", () => NoiseTexture(128, new Color(0.30f, 0.30f, 0.31f), new Color(0.42f, 0.41f, 0.40f), 4f, 3, 501f, 0.2f));
        }

        // ------------------------------------------------------------------ UI & FX
        public static Texture2D Circle(int size)
        {
            return Cached("tex_circle_" + size, () =>
            {
                var px = new Color32[size * size];
                float r = size * 0.5f - 1f;
                float c = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                        float a = Mathf.Clamp01(r - d + 0.5f);
                        px[y * size + x] = new Color(1f, 1f, 1f, a);
                    }
                return Create(size, size, px, false, TextureWrapMode.Clamp, 0);
            });
        }

        public static Texture2D Ring(int size, float thickness)
        {
            return Cached("tex_ring_" + size + "_" + thickness, () =>
            {
                var px = new Color32[size * size];
                float r = size * 0.5f - 1f;
                float c = (size - 1) * 0.5f;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                        float outer = Mathf.Clamp01(r - d + 0.5f);
                        float inner = Mathf.Clamp01(d - (r - thickness) + 0.5f);
                        px[y * size + x] = new Color(1f, 1f, 1f, outer * inner);
                    }
                return Create(size, size, px, false, TextureWrapMode.Clamp, 0);
            });
        }

        /// <summary>White arrow pointing up (+Y), used for map markers.</summary>
        public static Texture2D Arrow(int size)
        {
            return Cached("tex_arrow_" + size, () =>
            {
                var px = new Color32[size * size];
                Vector2 a = new Vector2(size * 0.5f, size * 0.95f);
                Vector2 b = new Vector2(size * 0.88f, size * 0.08f);
                Vector2 m = new Vector2(size * 0.5f, size * 0.3f);
                Vector2 c = new Vector2(size * 0.12f, size * 0.08f);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                        bool inside = InTriangle(p, a, b, m) || InTriangle(p, a, m, c);
                        px[y * size + x] = new Color(1f, 1f, 1f, inside ? 1f : 0f);
                    }
                return Create(size, size, px, false, TextureWrapMode.Clamp, 0);
            });
        }

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Sign(p, a, b), d2 = Sign(p, b, c), d3 = Sign(p, c, a);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0;
            bool pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        static float Sign(Vector2 p1, Vector2 p2, Vector2 p3)
        {
            return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
        }

        public static Texture2D RainStreak()
        {
            return Cached("tex_rain", () =>
            {
                const int w = 8, h = 64;
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float fx = 1f - Mathf.Abs((x + 0.5f) / w - 0.5f) * 2f;
                        float fy = Mathf.Sin((y + 0.5f) / h * Mathf.PI);
                        px[y * w + x] = new Color(1f, 1f, 1f, fx * fy);
                    }
                return Create(w, h, px, false, TextureWrapMode.Clamp, 0);
            });
        }
    }
}
