using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>Procedural textures for the outer cities: sand, sheet metal, plaster, logs, brick, planks, palms and cacti.</summary>
    public static partial class TextureFactory
    {
        public static Texture2D Sand()
        {
            return Cached("tex_sand", () =>
            {
                const int size = 256;
                var px = new Color32[size * size];
                var rnd = new System.Random(808);
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        float n = Fbm(u, v, 3f, 4, 77f);
                        float ripple = Mathf.Sin((v * 9f + Fbm(u, v, 2f, 2, 13f) * 2.5f) * Mathf.PI * 2f) * 0.5f + 0.5f;
                        Color c = Color.Lerp(new Color(0.70f, 0.58f, 0.40f), new Color(0.86f, 0.75f, 0.55f), n);
                        c *= Mathf.Lerp(0.95f, 1.04f, ripple) * (1f + ((float)rnd.NextDouble() - 0.5f) * 0.12f);
                        px[y * size + x] = Opaque(c);
                    }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }

        /// <summary>Corrugated sheet metal (white-ish: tint it with the material colour). Ribs run along V.</summary>
        public static Texture2D Corrugated()
        {
            return Cached("tex_corrugated", () =>
            {
                const int size = 256;
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        float rib = Mathf.Sin(u * Mathf.PI * 2f * 16f) * 0.5f + 0.5f;
                        float dirt = Fbm(u, v, 3f, 4, 211f);
                        float streak = Fbm(u * 4f, v * 0.5f, 2f, 3, 97f);
                        float g = Mathf.Lerp(0.70f, 0.98f, rib) * Mathf.Lerp(0.78f, 1.02f, dirt) * Mathf.Lerp(0.9f, 1f, streak);
                        // rust stains toward the bottom
                        float rust = Mathf.Clamp01((0.25f - v) * 3f) * Fbm(u, v, 6f, 3, 31f);
                        Color c = Color.Lerp(new Color(g, g, g), new Color(0.45f, 0.26f, 0.14f), rust * 0.6f);
                        px[y * size + x] = Opaque(c);
                    }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 8);
            });
        }

        /// <summary>Plaster / stucco wall (white-ish, tint with the material colour).</summary>
        public static Texture2D Stucco()
        {
            return Cached("tex_stucco", () => NoiseTexture(256, new Color(0.80f, 0.79f, 0.77f), new Color(0.98f, 0.97f, 0.95f), 6f, 5, 333f, 0.06f));
        }

        public static Texture2D Concrete()
        {
            return Cached("tex_concrete", () =>
            {
                const int size = 256;
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        float n = Fbm(u, v, 4f, 5, 919f);
                        float g = Mathf.Lerp(0.50f, 0.68f, n);
                        if ((y % 128) < 2) g *= 0.8f; // formwork joints
                        px[y * size + x] = Opaque(new Color(g, g, g * 0.98f));
                    }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }

        /// <summary>Horizontal round logs (log cabin walls).</summary>
        public static Texture2D Logs()
        {
            return Cached("tex_logs", () =>
            {
                const int size = 256;
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        float lv = Mathf.Repeat(v * 8f, 1f);
                        float round = Mathf.Sin(lv * Mathf.PI);
                        float grain = Fbm(u * 0.5f, v * 8f, 4f, 3, 17f);
                        Color c = Color.Lerp(new Color(0.30f, 0.19f, 0.10f), new Color(0.58f, 0.40f, 0.22f), grain);
                        c *= Mathf.Lerp(0.45f, 1.05f, round);
                        px[y * size + x] = Opaque(c);
                    }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }

        public static Texture2D Brick()
        {
            return Cached("tex_brick", () =>
            {
                const int size = 256;
                var px = new Color32[size * size];
                var rnd = new System.Random(4242);
                var tint = new float[64];
                for (int i = 0; i < tint.Length; i++) tint[i] = 0.82f + (float)rnd.NextDouble() * 0.3f;
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        int row = y / 16;
                        int ox = (row % 2) * 16;
                        bool mortar = (y % 16) < 2 || ((x + ox) % 32) < 2;
                        float n = Fbm(x / (float)size, y / (float)size, 8f, 3, 71f);
                        int brick = (row * 8 + (x + ox) / 32) & 63;
                        Color c = mortar ? new Color(0.62f, 0.60f, 0.56f) : new Color(0.56f, 0.25f, 0.17f) * tint[brick];
                        c *= Mathf.Lerp(0.85f, 1.08f, n);
                        px[y * size + x] = Opaque(c);
                    }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }

        public static Texture2D WoodPlanks()
        {
            return Cached("tex_planks", () =>
            {
                const int size = 256;
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        bool gap = (x % 32) < 2;
                        float grain = Fbm(u * 8f, v * 0.5f, 3f, 3, 29f + (x / 32));
                        Color c = Color.Lerp(new Color(0.36f, 0.27f, 0.18f), new Color(0.56f, 0.44f, 0.31f), grain);
                        if (gap) c *= 0.4f;
                        px[y * size + x] = Opaque(c);
                    }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }

        /// <summary>Palm trunk: stacked rings of old leaf bases.</summary>
        public static Texture2D PalmBark()
        {
            return Cached("tex_palmbark", () =>
            {
                const int size = 128;
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        float ring = Mathf.Repeat(v * 10f + Mathf.Sin(u * Mathf.PI * 2f) * 0.15f, 1f);
                        float n = Fbm(u, v, 4f, 3, 55f);
                        Color c = Color.Lerp(new Color(0.36f, 0.30f, 0.22f), new Color(0.58f, 0.50f, 0.38f), n);
                        c *= ring < 0.18f ? 0.62f : 1f;
                        px[y * size + x] = Opaque(c);
                    }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }

        /// <summary>A palm frond: a central rib with leaflets, on a transparent background (cut-out).</summary>
        public static Texture2D PalmFrond()
        {
            return Cached("tex_palmfrond", () =>
            {
                const int w = 128, h = 256;
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float u = (x + 0.5f) / w - 0.5f, v = (y + 0.5f) / h;
                        // leaflets slant back from the rib; the frond tapers to the tip
                        float width = 0.48f * Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI * 0.92f + 0.12f);
                        float au = Mathf.Abs(u);
                        float slant = Mathf.Repeat(v * 34f - au * 3.2f, 1f);
                        bool leaflet = au < width && slant > 0.28f;
                        bool rib = au < 0.018f;
                        float a = (leaflet || rib) ? 1f : 0f;
                        float shade = Mathf.Lerp(0.75f, 1.1f, Mathf.PerlinNoise(x * 0.08f, y * 0.04f));
                        Color c = rib ? new Color(0.48f, 0.45f, 0.22f) : Color.Lerp(new Color(0.16f, 0.34f, 0.10f), new Color(0.34f, 0.52f, 0.16f), 1f - au * 1.6f) * shade;
                        c.a = a;
                        px[y * w + x] = c;
                    }
                return Create(w, h, px, true, TextureWrapMode.Clamp, 2);
            });
        }

        public static Texture2D Cactus()
        {
            return Cached("tex_cactus", () =>
            {
                const int size = 128;
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        float u = x / (float)size, v = y / (float)size;
                        float rib = Mathf.Sin(u * Mathf.PI * 2f * 12f) * 0.5f + 0.5f;
                        float n = Fbm(u, v, 4f, 3, 66f);
                        Color c = Color.Lerp(new Color(0.20f, 0.33f, 0.16f), new Color(0.36f, 0.50f, 0.26f), rib * 0.7f + n * 0.3f);
                        px[y * size + x] = Opaque(c);
                    }
                return Create(size, size, px, true, TextureWrapMode.Repeat, 4);
            });
        }
    }
}
