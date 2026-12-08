using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Renders the natural open world (grass, soil patches, mountains, small lakes &amp; streams)
    /// into a 2048x2048 map texture for the minimap and full world map.
    /// </summary>
    public static class MinimapBuilder
    {
        public const int Size = 2048; // 4 m per pixel over the 8 km island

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
            Color deepSea = new Color(0.07f, 0.24f, 0.45f);
            Color beach = new Color(0.86f, 0.78f, 0.56f);
            Color desert = new Color(0.78f, 0.60f, 0.40f);

            for (int y = 0; y < Size; y++)
            {
                float wz = -half + (y + 0.5f) * scale;
                for (int x = 0; x < Size; x++)
                {
                    float wx = -half + (x + 0.5f) * scale;
                    float h = w.SampleHeight(wx, wz);
                    Color c;
                    float coast = WorldLayout.CoastDistance(wx, wz);
                    if (coast < 0f && h < WorldGenerator.WaterLevel - 0.05f)
                    {
                        c = Color.Lerp(water, deepSea, Mathf.Clamp01(-coast / 260f));
                    }
                    else if (w.IsInLake(wx, wz, 14f) && h < WorldGenerator.WaterLevel - 0.05f)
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
                        if (w.IsInBigForest(wx, wz, 0f))
                            c = Color.Lerp(c, new Color(0.13f, 0.27f, 0.12f), 0.55f);
                        if (WorldLayout.OuterForestness(wx, wz) > 0.35f && WorldLayout.CityAt(wx, wz, 22f) == null)
                            c = Color.Lerp(c, new Color(0.13f, 0.27f, 0.12f), 0.5f);
                        c = Color.Lerp(c, desert, WorldLayout.Desertness(wx, wz) * 0.85f);
                        if (coast < 150f && h < WorldGenerator.WaterLevel + 5f)
                            c = Color.Lerp(c, beach, Mathf.Clamp01((WorldGenerator.WaterLevel + 5f - h) / 3f));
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

            // Blackwood Forest: every tree is a dark canopy dot so the forest reads as dense woodland
            Color32 canopy = new Color32(18, 52, 22, 255);
            Color32 canopyHi = new Color32(34, 78, 32, 255);
            for (int i = 0; i < w.BigForestTrees.Count; i++)
            {
                Vector2 t = w.BigForestTrees[i];
                int tx = Mathf.RoundToInt((t.x + half) / scale), ty = Mathf.RoundToInt((t.y + half) / scale);
                if (tx < 1 || ty < 1 || tx >= Size - 1 || ty >= Size - 1) continue;
                px[ty * Size + tx] = canopy;
                px[ty * Size + tx + 1] = canopy;
                px[(ty + 1) * Size + tx] = canopyHi;
            }

            foreach (RoadPath road in w.Roads)
            {
                Color rc = road.LanesPerDirection >= 2 ? new Color(0.98f, 0.82f, 0.35f) : new Color(0.95f, 0.95f, 0.93f);
                float radius = Mathf.Max(1.6f, (road.HalfWidth + 2.5f) / scale);
                for (int i = 0; i < road.Count; i++)
                {
                    Vector3 p = road.Points[i];
                    Stamp(px, (p.x + half) / scale, (p.z + half) / scale, radius, rc);
                }
            }
            for (int i = 0; i < w.Interchanges.Count; i++)
                Stamp(px, (w.Interchanges[i].Pos.x + half) / scale, (w.Interchanges[i].Pos.y + half) / scale, 7f, new Color(0.98f, 0.48f, 0.12f));
            for (int i = 0; i < w.SignalIntersections.Count; i++)
                Stamp(px, (w.SignalIntersections[i].x + half) / scale, (w.SignalIntersections[i].y + half) / scale, 4.5f, new Color(0.25f, 0.92f, 0.40f));
            Stamp(px, (WorldGenerator.VillaPos.x + half) / scale, (WorldGenerator.VillaPos.y + half) / scale, 8f, new Color(0.90f, 0.56f, 0.34f));
            // Downtown Skyscraper blocks marker
            Color blockCol = new Color(0.62f, 0.68f, 0.76f);
            Stamp(px, (88f + half) / scale, (90f + half) / scale, 14f, blockCol);
            Stamp(px, (88f + half) / scale, (250f + half) / scale, 14f, blockCol);
            Stamp(px, (252f + half) / scale, (250f + half) / scale, 14f, blockCol);
            Stamp(px, (252f + half) / scale, (90f + half) / scale, 14f, blockCol);

            // Westside Colony blocks (houses) and Bazaar blocks (shops & parking)
            foreach (var kv in ColonyBuilder.MapBlocks)
            {
                Color bc = kv.Value == 1 ? new Color(0.70f, 0.66f, 0.60f) : new Color(0.86f, 0.78f, 0.62f);
                Rect r = kv.Key;
                int x0 = Mathf.Clamp(Mathf.RoundToInt((r.xMin + half) / scale), 0, Size - 1), x1 = Mathf.Clamp(Mathf.RoundToInt((r.xMax + half) / scale), 0, Size - 1);
                int y0 = Mathf.Clamp(Mathf.RoundToInt((r.yMin + half) / scale), 0, Size - 1), y1 = Mathf.Clamp(Mathf.RoundToInt((r.yMax + half) / scale), 0, Size - 1);
                for (int yy = y0; yy <= y1; yy++)
                    for (int xx = x0; xx <= x1; xx++) px[yy * Size + xx] = bc;
            }

            // The outer cities' blocks
            foreach (var kv in OuterCities.MapBlocks)
            {
                Rect r = kv.Key;
                int x0 = Mathf.Clamp(Mathf.RoundToInt((r.xMin + half) / scale), 0, Size - 1), x1 = Mathf.Clamp(Mathf.RoundToInt((r.xMax + half) / scale), 0, Size - 1);
                int y0 = Mathf.Clamp(Mathf.RoundToInt((r.yMin + half) / scale), 0, Size - 1), y1 = Mathf.Clamp(Mathf.RoundToInt((r.yMax + half) / scale), 0, Size - 1);
                Color32 bc = kv.Value;
                for (int yy = y0; yy <= y1; yy++)
                    for (int xx = x0; xx <= x1; xx++) px[yy * Size + xx] = bc;
            }
            // Re-draw the city streets over their blocks
            foreach (RoadPath road in w.Roads)
            {
                if (WorldLayout.CityAt(road.Points[road.Count / 2].x, road.Points[road.Count / 2].z, 4f) == null) continue;
                Color rc = road.LanesPerDirection >= 2 ? new Color(0.98f, 0.82f, 0.35f) : new Color(0.95f, 0.95f, 0.93f);
                float radius = Mathf.Max(1.6f, (road.HalfWidth + 2.5f) / scale);
                for (int i = 0; i < road.Count; i += 2)
                    Stamp(px, (road.Points[i].x + half) / scale, (road.Points[i].z + half) / scale, radius, rc);
            }

            // The elevated metro loop (dark line with light ties) and its stations
            if (RailwayBuilder.Path != null)
            {
                for (int i = 0; i < RailwayBuilder.Path.Length; i++)
                {
                    Vector3 rp = RailwayBuilder.Path[i];
                    Stamp(px, (rp.x + half) / scale, (rp.z + half) / scale, 1.3f, i % 8 < 5 ? new Color(0.22f, 0.22f, 0.26f) : new Color(0.85f, 0.85f, 0.88f));
                }
                foreach (RailwayBuilder.Station st in RailwayBuilder.Stations)
                    Stamp(px, (st.Platform.x + half) / scale, (st.Platform.z + half) / scale, 4.5f, new Color(0.9f, 0.2f, 0.15f));
            }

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
