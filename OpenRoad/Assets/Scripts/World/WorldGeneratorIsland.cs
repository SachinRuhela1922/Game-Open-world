using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>
    /// The island around the old map: sea and beaches, the broken mountain ranges with their passes,
    /// the outer landscapes and the four cities' flat ground, the pass highways and the coastal
    /// highway, the cities' street grids, and a bucket grid that keeps junction lookups fast.
    /// </summary>
    public partial class WorldGenerator
    {
        // ------------------------------------------------------------------ junction lookup grid

        const float JunctionCell = 64f;
        const float JunctionReach = 56f;
        List<int>[] junctionBuckets;
        int junctionGridN;

        void BuildJunctionBuckets()
        {
            junctionGridN = Mathf.CeilToInt(MapSize / JunctionCell);
            junctionBuckets = new List<int>[junctionGridN * junctionGridN];
            for (int i = 0; i < FlatJunctions.Count; i++)
            {
                Vector2 p = FlatJunctions[i].Pos;
                int x0 = Mathf.Clamp(Mathf.FloorToInt((p.x - JunctionReach + Half) / JunctionCell), 0, junctionGridN - 1);
                int x1 = Mathf.Clamp(Mathf.FloorToInt((p.x + JunctionReach + Half) / JunctionCell), 0, junctionGridN - 1);
                int z0 = Mathf.Clamp(Mathf.FloorToInt((p.y - JunctionReach + Half) / JunctionCell), 0, junctionGridN - 1);
                int z1 = Mathf.Clamp(Mathf.FloorToInt((p.y + JunctionReach + Half) / JunctionCell), 0, junctionGridN - 1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int k = z * junctionGridN + x;
                        if (junctionBuckets[k] == null) junctionBuckets[k] = new List<int>(4);
                        junctionBuckets[k].Add(i);
                    }
            }
        }

        /// <summary>Indices of the junctions that may lie within 56 m of this point (null if none).</summary>
        List<int> JunctionsNear(float x, float z)
        {
            if (junctionBuckets == null) return null;
            int gx = Mathf.FloorToInt((x + Half) / JunctionCell), gz = Mathf.FloorToInt((z + Half) / JunctionCell);
            if (gx < 0 || gz < 0 || gx >= junctionGridN || gz >= junctionGridN) return null;
            return junctionBuckets[gz * junctionGridN + gx];
        }

        // ------------------------------------------------------------------ terrain shaping

        /// <summary>The broken ranges round the old map, opened up where the pass highways cross.</summary>
        static float Ranges(float x, float z)
        {
            float e = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            if (e < 1620f || e > 2250f) return 0f;
            float start = 1700f + (Mathf.PerlinNoise(x * 0.0021f + 5f, z * 0.0021f + 9f) - 0.5f) * 160f;
            float rise = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, start + 180f, e));
            float fall = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1980f, 2250f, e));
            float m = rise * fall;
            if (m <= 0f) return 0f;
            float pass = 1f - WorldLayout.PassWeight(x, z);
            if (pass <= 0f) return 0f;
            float ridge = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.0048f + 200f, z * 0.0048f + 200f) * 2f - 1f);
            float r2 = Mathf.PerlinNoise(x * 0.014f + 50f, z * 0.014f + 60f);
            // Separate massifs with saddles between them instead of one continuous wall
            float massif = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.25f, 0.62f, Mathf.PerlinNoise(x * 0.0016f + 400f, z * 0.0016f + 90f)));
            return m * pass * (0.3f + 0.7f * massif) * (95f + 135f * ridge + 22f * r2);
        }

        /// <summary>Beaches and sea floor near the shore, the cities' flat ground and the port basin.</summary>
        float ShapeCoastAndCities(float x, float z, float h)
        {
            float sd = WorldLayout.CoastDistance(x, z);
            // Wide sandy beaches; steeper rocky shores below the western mountains
            float bw = Mathf.Lerp(150f, 60f, Mathf.InverseLerp(-2300f, -2800f, x));
            if (sd < bw)
            {
                float beachH = sd >= 0f ? WaterLevel + 0.6f + sd * 0.035f : WaterLevel + 0.6f + sd * 0.07f;
                float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(sd / bw));
                h = Mathf.Lerp(h, beachH, w);
            }

            for (int i = 0; i < WorldLayout.Cities.Count; i++)
            {
                CityDef c = WorldLayout.Cities[i];
                Rect r = c.Area;
                if (c.Theme == CityTheme.Industrial) r = Rect.MinMaxRect(r.xMin, r.yMin, r.xMax, WorldLayout.PortArea.yMax);
                float dx = Mathf.Max(0f, Mathf.Max(r.xMin - x, x - r.xMax));
                float dz = Mathf.Max(0f, Mathf.Max(r.yMin - z, z - r.yMax));
                if (dx > 80f || dz > 80f) continue;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < 80f)
                {
                    float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(14f, 80f, d));
                    h = Mathf.Lerp(h, c.PadY - 0.05f, w);
                }
            }

            // The airport's level pad (runway, aprons, terminal), eased into the desert over 140 m
            {
                Rect r = WorldLayout.AirportArea;
                float dx = Mathf.Max(0f, Mathf.Max(r.xMin - x, x - r.xMax));
                float dz = Mathf.Max(0f, Mathf.Max(r.yMin - z, z - r.yMax));
                if (dx < 140f && dz < 140f)
                {
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10f, 140f, d));
                    h = Mathf.Lerp(h, WorldLayout.AirportY - 0.05f, w);
                }
            }

            // Fort Redstone's level pad (the army base), eased into the desert over 120 m
            {
                Rect r = WorldLayout.ArmyBaseArea;
                float dx = Mathf.Max(0f, Mathf.Max(r.xMin - x, x - r.xMax));
                float dz = Mathf.Max(0f, Mathf.Max(r.yMin - z, z - r.yMax));
                if (dx < 120f && dz < 120f)
                {
                    float d = Mathf.Sqrt(dx * dx + dz * dz);
                    float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(25f, 120f, d));
                    h = Mathf.Lerp(h, WorldLayout.ArmyBaseY - 0.05f, w);
                }
            }

            float basin = WorldLayout.PortBasin(x, z);
            if (basin > 0f) h = Mathf.Lerp(h, WaterLevel - 8f, basin);
            return h;
        }

        // ------------------------------------------------------------------ junctions and roads

        static readonly Vector3[][] CoastalArcs =
        {
            new[] { P(620f, 2700f), P(1100f, 2760f), P(1700f, 2650f), P(2300f, 2350f), P(2750f, 1800f), P(2900f, 1200f), P(2750f, 520f) },
            // (south of the airport, then round the Northgate colony's north side)
            new[] { P(2750f, -520f), P(2900f, -1150f), P(2700f, -1900f), P(2450f, -2400f), P(2050f, -2860f), P(1400f, -2950f), P(900f, -2900f), P(460f, -2760f) },
            new[] { P(-460f, -2760f), P(-1000f, -2880f), P(-1700f, -2800f), P(-2300f, -2350f), P(-2750f, -1700f), P(-2950f, -1000f), P(-2750f, -420f) },
            new[] { P(-2750f, 420f), P(-2950f, 1050f), P(-2750f, 1750f), P(-2300f, 2400f), P(-1700f, 2830f), P(-1000f, 2900f), P(-520f, 2800f) },
        };
        static readonly string[] CoastalNames = { "Coastal Highway North", "Coastal Highway East", "Coastal Highway South", "Coastal Highway West" };

        /// <summary>Every city street crossing is a flat junction; the main ones get traffic signals.</summary>
        void RegisterOuterJunctions()
        {
            foreach (CityDef c in WorldLayout.Cities)
            {
                int nx = c.Xs.Length, nz = c.Zs.Length;
                for (int i = 0; i < nx; i++)
                    for (int j = c.XFrom[i]; j <= c.XTo[i]; j++)
                    {
                        var p = new Vector2(c.Xs[i], c.Zs[j]);
                        FlatJunctions.Add(new FlatJunction { Pos = p, Y = c.PadY });
                        bool through = i > 0 && i < nx - 1 && j > c.XFrom[i] && j < c.XTo[i];
                        bool main = i == c.MainX || j == c.MainZ;
                        if (through && main) SignalIntersections.Add(p);
                    }
                // The pass highway enters the town here: a four-way crossing with lights
                if (c.Theme == CityTheme.Residential) continue; // reached from Ironvale, no highway of its own
                Vector2 entry = HighwayEntry(c);
                if (!SignalIntersections.Contains(entry)) SignalIntersections.Add(entry);
            }
            foreach (Vector3[] arc in CoastalArcs)
                foreach (Vector3 end in new[] { arc[0], arc[arc.Length - 1] })
                {
                    CityDef c = WorldLayout.CityAt(end.x, end.z, 5f);
                    FlatJunctions.Add(new FlatJunction { Pos = new Vector2(end.x, end.z), Y = c != null ? c.PadY : BaseNoiseHeight(end.x, end.z) });
                }
        }

        static Vector2 HighwayEntry(CityDef c)
        {
            switch (c.Theme)
            {
                case CityTheme.Coastal: return new Vector2(c.Area.xMin, 0f);
                case CityTheme.Industrial: return new Vector2(0f, c.Area.yMin);
                case CityTheme.Desert: return new Vector2(0f, c.Area.yMax);
                default: return new Vector2(c.Area.xMax, 0f);
            }
        }

        void AddOuterRoads()
        {
            // City streets first, so the highways that end on them pick up their height
            foreach (CityDef c in WorldLayout.Cities)
            {
                for (int j = 0; j < c.Zs.Length; j++)
                {
                    bool main = j == c.MainZ;
                    AddLineRoad(c.ZNames[j], main ? 15f : 11f, main ? 2 : 1, P(c.Xs[0], c.Zs[j]), P(c.Xs[c.Xs.Length - 1], c.Zs[j]));
                }
                for (int i = 0; i < c.Xs.Length; i++)
                {
                    bool main = i == c.MainX;
                    AddLineRoad(c.XNames[i], main ? 15f : 11f, main ? 2 : 1, P(c.Xs[i], c.Zs[c.XFrom[i]]), P(c.Xs[i], c.Zs[c.XTo[i]]));
                }
            }

            // Pass highways from the Grand Ring through the mountains into each city
            AddLineRoad(WorldLayout.TunnelRoad, 15f, 2, P(0f, GrandRing), P(0f, 2380f)); // under the northern range
            AddLineRoad("Redstone Pass Highway", 15f, 2, P(0f, -GrandRing), P(0f, -2420f));
            AddLineRoad("Viceholow Pass Highway", 15f, 2, P(GrandRing, 0f), P(2350f, 0f));
            AddLineRoad("Pinecrest Pass Highway", 15f, 2, P(-GrandRing, 0f), P(-2400f, 0f));

            // Northgate colony joins Ironvale; the airport road leaves Redstone eastwards along Adobe Street
            AddLineRoad("Northgate Link", 15f, 2, P(-660f, 2520f), P(-520f, 2520f));
            AddLineRoad("Airport Road", 15f, 2, P(460f, -2740f), P(1560f, -2740f));

            // The coastal highway linking the four cities round the island
            for (int i = 0; i < CoastalArcs.Length; i++)
                AddCurvedRoad(CoastalNames[i], 16f, 2, CoastalArcs[i]);
        }

        void AddOuterLandmarks()
        {
            foreach (CityDef c in WorldLayout.Cities)
                AddMark(c.Name, c.LabelPos.x, c.LabelPos.y, 0);
            AddMark("OLDHARBOR", -170f, 820f, 0);
            AddMark("REDSTONE DESERT", -1600f, -2650f, 0);
            AddMark("PINECREST WILDERNESS", -3000f, 1650f, 0);
            AddMark("COPPER COAST", 2650f, -1500f, 0);
            AddMark("Mount Pinecrest", -2330f, 1250f, 2);
            AddMark("Grizzly Peak", -2350f, -1250f, 2);
            AddMark("Cedar Crest", -1950f, 1950f, 2);
            AddMark("Bighorn Peak", 1950f, 1950f, 2);
            AddMark("Vice Heights", 2450f, 1300f, 2);
            AddMark("Copper Coast Hills", 2300f, -1700f, 2);
            AddMark("Lighthouse Point", 2900f, 2300f, 2);
            AddMark("Red Mesa", -1300f, -2350f, 2);
            AddMark("REDSTONE INTL AIRPORT", 1330f, -2560f, 0);
            AddMark("FORT REDSTONE (ARMY)", -785f, -2550f, 0);
            AddMark("Ironvale Tunnel", 70f, 1980f, 3);
            AddMark("Copper River Canyon", 1900f, -830f, 1);
            AddMark("COASTAL HWY", 2750f, 1650f, 3);
        }

        // ------------------------------------------------------------------ terrain holes

        /// <summary>Openings cut in the terrain: the tunnel tube under the northern range and the airport garage ramp.</summary>
        void ApplyHoles(TerrainData td)
        {
            int res = td.holesResolution;
            float cs = MapSize / res;
            var cells = new List<Vector2Int>();

            RoadPath tp = null;
            foreach (RoadPath r in Roads) if (r.Name == WorldLayout.TunnelRoad) tp = r;
            TunnelPath = tp;
            if (tp != null && TunnelZ1 > TunnelZ0)
            {
                int x0 = Mathf.FloorToInt((-12f + Half) / cs), x1 = Mathf.FloorToInt((12f + Half) / cs - 0.001f);
                int z0 = Mathf.FloorToInt((TunnelZ0 - 6f + Half) / cs), z1 = Mathf.FloorToInt((TunnelZ1 + 6f + Half) / cs);
                for (int gz = z0; gz <= z1; gz++)
                {
                    float wz = -Half + (gz + 0.5f) * cs;
                    float roadY = TunnelRoadY(tp, wz);
                    for (int gx = x0; gx <= x1; gx++)
                    {
                        float hmax = Mathf.Max(Mathf.Max(heights[gz, gx], heights[gz, gx + 1]), Mathf.Max(heights[gz + 1, gx], heights[gz + 1, gx + 1]));
                        if (hmax < roadY + TunnelBuilder.RoofTop + 0.8f) cells.Add(new Vector2Int(gx, gz));
                    }
                }
            }

            foreach (Rect r in AirportBuilder.HoleRects)
            {
                int x0 = Mathf.FloorToInt((r.xMin + Half) / cs), x1 = Mathf.CeilToInt((r.xMax + Half) / cs) - 1;
                int z0 = Mathf.FloorToInt((r.yMin + Half) / cs), z1 = Mathf.CeilToInt((r.yMax + Half) / cs) - 1;
                for (int gz = z0; gz <= z1; gz++)
                    for (int gx = x0; gx <= x1; gx++) cells.Add(new Vector2Int(gx, gz));
            }
            if (cells.Count == 0) return;

            int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
            foreach (Vector2Int c in cells) { minX = Mathf.Min(minX, c.x); maxX = Mathf.Max(maxX, c.x); minZ = Mathf.Min(minZ, c.y); maxZ = Mathf.Max(maxZ, c.y); }
            var solid = new bool[maxZ - minZ + 1, maxX - minX + 1];
            for (int z = 0; z <= maxZ - minZ; z++)
                for (int x = 0; x <= maxX - minX; x++) solid[z, x] = true;
            foreach (Vector2Int c in cells) solid[c.y - minZ, c.x - minX] = false;
            td.SetHoles(minX, minZ, solid);
            Debug.Log("[Open World Driver] Terrain holes: " + cells.Count + " cells (tunnel z " + TunnelZ0.ToString("0") + ".." + TunnelZ1.ToString("0") + ")");
        }

        /// <summary>Road height of the tunnel road at this z (it runs along x = 0).</summary>
        public static float TunnelRoadY(RoadPath tp, float z)
        {
            int best = 0;
            float bd = float.MaxValue;
            for (int i = 0; i < tp.Points.Count; i++)
            {
                float d = Mathf.Abs(tp.Points[i].z - z);
                if (d < bd) { bd = d; best = i; }
            }
            return tp.Points[best].y;
        }

        // ------------------------------------------------------------------ the sea

        void BuildOcean(Material waterMat)
        {
            Material sea = new Material(waterMat);
            sea.name = "OceanWater";
            if (sea.HasProperty("_FlowSpeed")) sea.SetFloat("_FlowSpeed", 0.6f);
            var mb = new MeshBuilder(1);
            const float cell = 128f;
            float ext = Half + 2048f;
            for (float z = -ext; z < ext; z += cell)
                for (float x = -ext; x < ext; x += cell)
                {
                    float cx = x + cell * 0.5f, cz = z + cell * 0.5f;
                    bool inMap = Mathf.Abs(cx) < Half && Mathf.Abs(cz) < Half;
                    if (inMap && WorldLayout.CoastDistance(cx, cz) > 170f && WorldLayout.PortBasin(cx, cz) <= 0f) continue;
                    int a = mb.AddVertex(new Vector3(x, WaterLevel, z), Vector3.up, new Vector2(x / 16f, z / 16f));
                    int b = mb.AddVertex(new Vector3(x, WaterLevel, z + cell), Vector3.up, new Vector2(x / 16f, (z + cell) / 16f));
                    int c = mb.AddVertex(new Vector3(x + cell, WaterLevel, z + cell), Vector3.up, new Vector2((x + cell) / 16f, (z + cell) / 16f));
                    int d = mb.AddVertex(new Vector3(x + cell, WaterLevel, z), Vector3.up, new Vector2((x + cell) / 16f, z / 16f));
                    mb.AddTriangleIndices(0, a, b, c);
                    mb.AddTriangleIndices(0, a, c, d);
                }
            GameObject go = mb.ToGameObject("Ocean", transform, new[] { sea }, false);
            go.GetComponent<MeshRenderer>().receiveShadows = false;
        }
    }
}
