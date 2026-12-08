using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Renders the natural open world (grass, soil patches, mountains, small lakes &amp; streams)
    /// into a 512x512 map texture for the minimap and full world map.
    /// </summary>
    public static class MinimapBuilder
    {
        public const int Size = 512;

        public static Texture2D Build(WorldGenerator w)
        {
            var px = new Color32[Size * Size];
            float scale = WorldGenerator.MapSize / Size;
            float half = WorldGenerator.Half;

            Color grass = new Color(0.28f, 0.48f, 0.22f);
            Color meadow = new Color(0.42f, 0.58f, 0.28f);
            Color soil = new Color(0.44f, 0.32f, 0.20f);
            Color mountain = new Color(0.50f, 0.46f, 0.38f);
            Color snow = new Color(0.86f, 0.87f, 0.90f);
            Color water = new Color(0.18f, 0.48f, 0.74f);

            for (int y = 0; y < Size; y++)
            {
                float wz = -half + (y + 0.5f) * scale;
                for (int x = 0; x < Size; x++)
                {
                    float wx = -half + (x + 0.5f) * scale;
                    float h = w.SampleHeight(wx, wz);
                    Color c;
                    if (w.IsInLake(wx, wz, 14f) && h < WorldGenerator.WaterLevel - 0.05f)
                    {
                        c = water;
                    }
                    else
                    {
                        float m = Mathf.Clamp01((Mathf.PerlinNoise(wx * 0.008f + 300f, wz * 0.008f + 700f) - 0.45f) * 2.5f);
                        c = Color.Lerp(grass, meadow, m);
                        c = Color.Lerp(c, soil, WorldGenerator.SoilWeight(wx, wz));
                        if (w.IsInForestZone(wx, wz, 0f))
                            c = Color.Lerp(c, new Color(0.11f, 0.30f, 0.13f), 0.72f);
                        if (h > 55f) c = Color.Lerp(c, mountain, Mathf.Clamp01((h - 55f) / 50f));
                        if (h > 145f) c = Color.Lerp(c, snow, Mathf.Clamp01((h - 145f) / 45f));

                        float dx = w.SampleHeight(wx + scale, wz) - w.SampleHeight(wx - scale, wz);
                        float dz = w.SampleHeight(wx, wz + scale) - w.SampleHeight(wx, wz - scale);
                        float shade = Mathf.Clamp(1f + (-dx + dz) * 0.045f, 0.68f, 1.25f);
                        c *= shade;
                    }
                    c.a = 1f;
                    px[y * Size + x] = c;
                }
            }

            foreach (RoadPath road in w.Roads)
            {
                Color rc = road.LanesPerDirection >= 2 ? new Color(0.98f, 0.82f, 0.35f) : new Color(0.95f, 0.95f, 0.93f);
                float radius = Mathf.Max(1.2f, (road.HalfWidth + 1.5f) / scale);
                for (int i = 0; i < road.Count; i += 2)
                {
                    Vector3 p = road.Points[i];
                    Stamp(px, (p.x + half) / scale, (p.z + half) / scale, radius, rc);
                }
            }
            for (int i = 0; i < w.Interchanges.Count; i++)
                Stamp(px, (w.Interchanges[i].Pos.x + half) / scale, (w.Interchanges[i].Pos.y + half) / scale, 5.5f, new Color(0.98f, 0.48f, 0.12f));
            for (int i = 0; i < w.SignalIntersections.Count; i++)
                Stamp(px, (w.SignalIntersections[i].x + half) / scale, (w.SignalIntersections[i].y + half) / scale, 3.8f, new Color(0.25f, 0.92f, 0.40f));
            Stamp(px, (WorldGenerator.VillaPos.x + half) / scale, (WorldGenerator.VillaPos.y + half) / scale, 6.2f, new Color(0.90f, 0.56f, 0.34f));
            // Downtown Skyscraper blocks marker
            Color blockCol = new Color(0.62f, 0.68f, 0.76f);
            Stamp(px, (88f + half) / scale, (90f + half) / scale, 11f, blockCol);
            Stamp(px, (88f + half) / scale, (250f + half) / scale, 11f, blockCol);
            Stamp(px, (252f + half) / scale, (250f + half) / scale, 11f, blockCol);
            Stamp(px, (252f + half) / scale, (90f + half) / scale, 11f, blockCol);

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.SetPixels32(px);
            tex.Apply(false, false);
            tex.name = "MinimapTexture";
            return tex;
        }

        static void Stamp(Color32[] px, float cx, float cy, float radius, Color c)
        {
            int r = Mathf.CeilToInt(radius);
            int x0 = Mathf.RoundToInt(cx), y0 = Mathf.RoundToInt(cy);
            Color32 c32 = c;
            for (int y = y0 - r; y <= y0 + r; y++)
            {
                if (y < 0 || y >= Size) continue;
                for (int x = x0 - r; x <= x0 + r; x++)
                {
                    if (x < 0 || x >= Size) continue;
                    float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                    if (d <= radius) px[y * Size + x] = c32;
                }
            }
        }
    }
}
