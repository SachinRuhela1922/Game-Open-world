using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    public enum CityTheme { Coastal, Industrial, Desert, Forest, Residential }

    /// <summary>
    /// One of the four outer cities: its area, ground height and street plan. Street lines run
    /// along X (constant z, always edge to edge) and along Z (constant x, some only part-way, which
    /// makes T-junctions and bigger blocks instead of a plain grid).
    /// </summary>
    public class CityDef
    {
        public string Name;
        public CityTheme Theme;
        public Rect Area;
        public float PadY;
        public float[] Xs;          // x of each north-south street
        public float[] Zs;          // z of each east-west street
        public int[] XFrom, XTo;    // each north-south street runs from Zs[XFrom] to Zs[XTo]
        public int MainX = -1, MainZ = -1; // the line that carries the highway into town (4-lane)
        public string[] XNames, ZNames;
        public Vector2 LabelPos;
        public Transform Root;

        public const float StreetHalf = 5.5f;
        public const float AvenueHalf = 7.5f;

        public float HalfWidthX(int i) { return i == MainX ? AvenueHalf : StreetHalf; }
        public float HalfWidthZ(int j) { return j == MainZ ? AvenueHalf : StreetHalf; }

        public bool XSpans(int i, int j) { return j >= XFrom[i] && j <= XTo[i]; }
    }

    /// <summary>
    /// The island: an irregular coastline all round (ocean outside), the old central region
    /// (Oldharbor) ringed by broken mountain ranges, and four outer cities with their own landscape:
    /// Viceholow on the east coast, Ironvale's port in the north, Redstone in the southern desert
    /// and Pinecrest in the western forests and mountains.
    /// </summary>
    public static class WorldLayout
    {
        // ------------------------------------------------------------------ coastline
        static readonly Vector2[] Coast =
        {
            new Vector2(3390f, -760f), new Vector2(3400f, -250f), new Vector2(3370f, 250f), new Vector2(3390f, 760f),
            new Vector2(3300f, 1250f), new Vector2(3080f, 1750f), new Vector2(3240f, 2250f), new Vector2(3000f, 2620f),
            new Vector2(2500f, 2780f), new Vector2(1900f, 3000f), new Vector2(1400f, 3150f),
            new Vector2(900f, 3270f), new Vector2(300f, 3260f), new Vector2(-300f, 3270f), new Vector2(-800f, 3240f),
            new Vector2(-1400f, 3120f), new Vector2(-2000f, 2950f), new Vector2(-2550f, 2600f), new Vector2(-2950f, 2150f),
            new Vector2(-3250f, 1600f), new Vector2(-3420f, 1100f),
            new Vector2(-3480f, 600f), new Vector2(-3520f, 0f), new Vector2(-3470f, -600f),
            new Vector2(-3400f, -1150f), new Vector2(-3250f, -1700f), new Vector2(-2950f, -2250f), new Vector2(-2500f, -2750f),
            new Vector2(-1900f, -3100f), new Vector2(-1300f, -3330f),
            new Vector2(-700f, -3430f), new Vector2(0f, -3460f), new Vector2(700f, -3420f),
            new Vector2(1300f, -3300f), new Vector2(1850f, -3080f), new Vector2(2350f, -2750f), new Vector2(2750f, -2300f),
            new Vector2(3050f, -1800f), new Vector2(3250f, -1300f),
        };

        const float CoastCell = 16f;
        static float[] coastGrid;
        static int coastN;
        static float coastOrigin;

        /// <summary>All land is at least this far from the centre, so closer points skip the lookup.</summary>
        const float SafeInland = 2500f;

        public static readonly List<CityDef> Cities = new List<CityDef>();

        public static void Init()
        {
            BuildCoast();
            DefineCities();
        }

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-4f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }

        static bool InsidePolygon(Vector2 p)
        {
            bool c = false;
            for (int i = 0, j = Coast.Length - 1; i < Coast.Length; j = i++)
            {
                Vector2 a = Coast[i], b = Coast[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < a.x + (p.y - a.y) * (b.x - a.x) / (b.y - a.y)) c = !c;
            }
            return c;
        }

        /// <summary>Bakes the signed distance to the shore (positive inland), with a natural wobble.</summary>
        static void BuildCoast()
        {
            coastOrigin = -WorldGenerator.Half;
            coastN = Mathf.CeilToInt(WorldGenerator.MapSize / CoastCell) + 1;
            coastGrid = new float[coastN * coastN];
            for (int gz = 0; gz < coastN; gz++)
            {
                float z = coastOrigin + gz * CoastCell;
                for (int gx = 0; gx < coastN; gx++)
                {
                    float x = coastOrigin + gx * CoastCell;
                    var p = new Vector2(x, z);
                    float d = float.MaxValue;
                    for (int i = 0, j = Coast.Length - 1; i < Coast.Length; j = i++)
                        d = Mathf.Min(d, SegDist(p, Coast[j], Coast[i]));
                    if (!InsidePolygon(p)) d = -d;
                    // Bays, headlands and coves along the shore
                    float wob = (Mathf.PerlinNoise(x * 0.0032f + 71.3f, z * 0.0032f + 12.9f) - 0.5f) * 150f
                              + (Mathf.PerlinNoise(x * 0.013f + 3.1f, z * 0.013f + 44.4f) - 0.5f) * 46f;
                    // Keep the city shores straight enough for a beach road and the port quay
                    float calm = 1f;
                    foreach (Rect r in CalmShores)
                    {
                        float dx = Mathf.Max(0f, Mathf.Max(r.xMin - x, x - r.xMax));
                        float dz = Mathf.Max(0f, Mathf.Max(r.yMin - z, z - r.yMax));
                        calm = Mathf.Min(calm, Mathf.Clamp01(Mathf.Sqrt(dx * dx + dz * dz) / 300f));
                    }
                    coastGrid[gz * coastN + gx] = d + wob * calm;
                }
            }
        }

        static readonly Rect[] CalmShores =
        {
            Rect.MinMaxRect(3200f, -800f, 3500f, 800f),    // Viceholow beach
            Rect.MinMaxRect(-700f, 3150f, 900f, 3350f),    // Ironvale port
        };

        /// <summary>Signed distance to the shore in metres: positive on land, negative at sea.</summary>
        public static float CoastDistance(float x, float z)
        {
            if (coastGrid == null) return 1000f;
            if (x * x + z * z < SafeInland * SafeInland) return 1000f;
            float gx = Mathf.Clamp((x - coastOrigin) / CoastCell, 0f, coastN - 1.001f);
            float gz = Mathf.Clamp((z - coastOrigin) / CoastCell, 0f, coastN - 1.001f);
            int x0 = (int)gx, z0 = (int)gz;
            float fx = gx - x0, fz = gz - z0;
            int i = z0 * coastN + x0;
            float a = Mathf.Lerp(coastGrid[i], coastGrid[i + 1], fx);
            float b = Mathf.Lerp(coastGrid[i + coastN], coastGrid[i + coastN + 1], fx);
            return Mathf.Lerp(a, b, fz);
        }

        /// <summary>Ironvale's paved container port (north of Port Road); the deep basin lies north of it.</summary>
        public static readonly Rect PortArea = Rect.MinMaxRect(-560f, 3040f, 660f, 3210f);

        /// <summary>True at sea or within 'margin' metres of it.</summary>
        public static bool IsOcean(float x, float z, float margin)
        {
            if (x * x + z * z < (SafeInland - margin) * (SafeInland - margin)) return false;
            if (z > PortArea.yMax + 3f - margin && x > PortArea.xMin - 20f && x < PortArea.xMax + 20f) return true;
            return CoastDistance(x, z) < margin;
        }

        /// <summary>0..1: how much of the deep port basin is here (the quay drops straight into it).</summary>
        public static float PortBasin(float x, float z)
        {
            if (z <= PortArea.yMax + 2f) return 0f;
            float dx = Mathf.Max(0f, Mathf.Max(PortArea.xMin - x, x - PortArea.xMax));
            return 1f - Mathf.SmoothStep(0f, 1f, dx / 60f);
        }

        // ------------------------------------------------------------------ cities

        static void DefineCities()
        {
            Cities.Clear();
            var rng = new System.Random(31337);

            Cities.Add(MakeCity("VICEHOLOW", CityTheme.Coastal, Rect.MinMaxRect(2350f, -520f, 3150f, 520f), 21f,
                new[] { 2350f, 2445f, 2560f, 2660f, 2750f, 2860f, 2960f, 3050f, 3150f },
                new[] { -520f, -400f, -280f, -150f, 0f, 130f, 260f, 390f, 520f },
                new[] { true, false, true, false, true, false, true, false, true }, -1, 4,
                new[] { "Harbor Street", "Coral Avenue", "Palm Avenue", "Flamingo Street", "Marina Avenue", "Sunset Street", "Bayfront Avenue", "Seashell Lane", "Ocean Drive" },
                new[] { "South Beach Road", "Lagoon Street", "Dolphin Street", "Biscayne Street", "Viceholow Boulevard", "Collins Street", "Pelican Street", "Lighthouse Street", "North Beach Road" }, rng));

            Cities.Add(MakeCity("IRONVALE", CityTheme.Industrial, Rect.MinMaxRect(-520f, 2380f, 620f, 3040f), 21f,
                new[] { -520f, -390f, -250f, -120f, 0f, 140f, 260f, 380f, 500f, 620f },
                new[] { 2380f, 2520f, 2660f, 2800f, 2920f, 3040f },
                new[] { true, false, true, false, true, false, true, false, false, true }, 4, -1,
                new[] { "Foundry Road", "Rivet Street", "Smelter Avenue", "Boiler Street", "Ironvale Avenue", "Forge Street", "Piston Avenue", "Gasket Street", "Crane Street", "Dockyard Road" },
                new[] { "Rail Yard Road", "Coal Street", "Steelworks Road", "Cargo Street", "Wharf Street", "Port Road" }, rng));

            Cities.Add(MakeCity("REDSTONE", CityTheme.Desert, Rect.MinMaxRect(-460f, -3060f, 460f, -2420f), 30f,
                new[] { -460f, -300f, -150f, 0f, 150f, 300f, 460f },
                new[] { -3060f, -2900f, -2740f, -2580f, -2420f },
                new[] { true, false, true, true, false, true, true }, 3, -1,
                new[] { "Mesa Road", "Cactus Street", "Coyote Street", "Redstone Main", "Sagebrush Street", "Canyon Street", "Rattlesnake Road" },
                new[] { "Dune Road", "Dusty Street", "Adobe Street", "Saloon Street", "Sundown Road" }, rng));

            Cities.Add(MakeCity("PINECREST", CityTheme.Forest, Rect.MinMaxRect(-3120f, -420f, -2400f, 420f), 36f,
                new[] { -3120f, -2970f, -2820f, -2680f, -2540f, -2400f },
                new[] { -420f, -280f, -140f, 0f, 140f, 280f, 420f },
                new[] { true, false, true, false, true, true }, -1, 3,
                new[] { "Timberline Road", "Spruce Street", "Cedar Street", "Birch Street", "Maple Street", "Ridge Road" },
                new[] { "South Trail", "Elk Street", "Bear Street", "Pinecrest Road", "Fox Street", "Owl Street", "North Trail" }, rng));

            // Northgate: the big housing colony next to Ironvale's works (joined to it along Steelworks Road)
            Cities.Add(MakeCity("NORTHGATE", CityTheme.Residential, Rect.MinMaxRect(-1760f, 2320f, -660f, 2680f), 21f,
                new[] { -1760f, -1650f, -1540f, -1430f, -1320f, -1210f, -1100f, -990f, -880f, -770f, -660f },
                new[] { 2320f, 2420f, 2520f, 2600f, 2680f },
                new[] { true, false, true, false, true, true, false, true, false, true, true }, -1, 2,
                new[] { "Acacia Lane", "Jasmine Lane", "Lotus Street", "Neem Street", "Gulmohar Lane", "Colony Avenue", "Ashoka Lane", "Banyan Lane", "Peepal Street", "Mango Lane", "Gate Street" },
                new[] { "South Colony Road", "School Street", "Northgate Road", "Market Lane", "North Colony Road" }, rng));
        }

        // ------------------------------------------------------------------ airport, tunnel, railway

        /// <summary>Redstone International: runway, terminal and aprons on a flat desert pad east of Redstone.</summary>
        public static readonly Rect AirportArea = Rect.MinMaxRect(700f, -2810f, 1960f, -2300f);
        public const float AirportY = 30f;

        public static bool InAirport(float x, float z, float margin)
        {
            Rect r = AirportArea;
            return x >= r.xMin - margin && x <= r.xMax + margin && z >= r.yMin - margin && z <= r.yMax + margin;
        }

        /// <summary>Fort Redstone: the army base on a levelled desert pad north-west of Redstone (walls, runway, tanks, jets).</summary>
        public static readonly Rect ArmyBaseArea = Rect.MinMaxRect(-950f, -2680f, -620f, -2420f);
        public const float ArmyBaseY = 31f;

        public static bool InArmyBase(float x, float z, float margin)
        {
            Rect r = ArmyBaseArea;
            return x >= r.xMin - margin && x <= r.xMax + margin && z >= r.yMin - margin && z <= r.yMax + margin;
        }

        /// <summary>The Ironvale highway runs under the northern range in a tunnel instead of over a pass.</summary>
        public const string TunnelRoad = "Ironvale Tunnel";

        /// <summary>The elevated metro loop round Oldharbor: a rounded square of half-size RailHalf.</summary>
        public const float RailHalf = 1480f, RailCorner = 220f;

        /// <summary>Distance (m) from a point to the metro line's centre line.</summary>
        public static float RailDistance(float x, float z)
        {
            float qx = Mathf.Abs(x) - (RailHalf - RailCorner), qz = Mathf.Abs(z) - (RailHalf - RailCorner);
            float ox = Mathf.Max(qx, 0f), oz = Mathf.Max(qz, 0f);
            float d = Mathf.Sqrt(ox * ox + oz * oz) + Mathf.Min(Mathf.Max(qx, qz), 0f) - RailCorner;
            return Mathf.Abs(d);
        }

        static CityDef MakeCity(string name, CityTheme theme, Rect area, float padY, float[] xs, float[] zs, bool[] fullX, int mainX, int mainZ,
                                string[] xNames, string[] zNames, System.Random rng)
        {
            var c = new CityDef { Name = name, Theme = theme, Area = area, PadY = padY, Xs = xs, Zs = zs, MainX = mainX, MainZ = mainZ, XNames = xNames, ZNames = zNames };
            int nz = zs.Length;
            c.XFrom = new int[xs.Length];
            c.XTo = new int[xs.Length];
            for (int i = 0; i < xs.Length; i++)
            {
                if (fullX[i] || i == mainX || nz < 4) { c.XFrom[i] = 0; c.XTo[i] = nz - 1; continue; }
                // A side street that only crosses part of town (at least two blocks long)
                int len = 2 + rng.Next(Mathf.Max(1, nz - 3));
                int from = rng.Next(nz - len);
                c.XFrom[i] = from;
                c.XTo[i] = Mathf.Min(nz - 1, from + len);
            }
            c.LabelPos = area.center;
            return c;
        }

        /// <summary>The city whose area (grown by margin) holds this point, or null.</summary>
        public static CityDef CityAt(float x, float z, float margin)
        {
            for (int i = 0; i < Cities.Count; i++)
            {
                Rect r = Cities[i].Area;
                if (x >= r.xMin - margin && x <= r.xMax + margin && z >= r.yMin - margin && z <= r.yMax + margin) return Cities[i];
            }
            return null;
        }

        /// <summary>Distance from a point to a city's rectangle (0 inside).</summary>
        public static float DistanceToCity(CityDef c, float x, float z)
        {
            Rect r = c.Area;
            float dx = Mathf.Max(0f, Mathf.Max(r.xMin - x, x - r.xMax));
            float dz = Mathf.Max(0f, Mathf.Max(r.yMin - z, z - r.yMax));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        // ------------------------------------------------------------------ the land around them

        /// <summary>The highways through the central mountains: the ranges open up into passes here.</summary>
        static readonly Vector4[] Passes =
        {
            new Vector4(0f, -1450f, 0f, -2500f),
            new Vector4(1450f, 0f, 2450f, 0f), new Vector4(-1450f, 0f, -2500f, 0f),
        };

        /// <summary>0 well away from a pass, 1 in the middle of one.</summary>
        public static float PassWeight(float x, float z)
        {
            float best = 0f;
            for (int i = 0; i < Passes.Length; i++)
            {
                Vector4 s = Passes[i];
                float d = SegDist(new Vector2(x, z), new Vector2(s.x, s.y), new Vector2(s.z, s.w));
                best = Mathf.Max(best, 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(90f, 340f, d)));
            }
            return best;
        }

        /// <summary>The southern desert around Redstone.</summary>
        public static float Desertness(float x, float z)
        {
            float s = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2150f, -2450f, z));
            float sideFade = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2500f, 2900f, Mathf.Abs(x)));
            float wobble = Mathf.PerlinNoise(x * 0.002f + 9f, z * 0.002f + 4f) * 0.35f;
            return Mathf.Clamp01(s * Mathf.Clamp01(sideFade + wobble));
        }

        /// <summary>The western pine forests and mountains around Pinecrest.</summary>
        public static float OuterForestness(float x, float z)
        {
            float w = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2200f, -2450f, x));
            float n = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2500f, 2200f, z));
            float s = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-2150f, -1850f, z));
            return w * n * s * (1f - Desertness(x, z));
        }

        /// <summary>Extra height for the outer regions: western mountains, desert mesas, coastal hills.</summary>
        public static float OuterRelief(float x, float z)
        {
            float h = 0f;
            float forest = OuterForestness(x, z);
            if (forest > 0f)
            {
                float hills = Mathf.PerlinNoise(x * 0.0035f + 17f, z * 0.0035f + 23f);
                h += forest * hills * 55f;
            }
            h += Peak(x, z, -2330f, 1250f, 300f, 200f);  // Mount Pinecrest
            h += Peak(x, z, -2350f, -1250f, 300f, 180f); // Grizzly Peak
            h += Peak(x, z, -1950f, 1950f, 250f, 150f);  // Cedar Crest (on the ranges)
            h += Peak(x, z, 1950f, 1950f, 250f, 170f);   // Bighorn Peak (on the ranges)
            h += Peak(x, z, 2450f, 1300f, 300f, 110f);   // Vice Heights
            h += Peak(x, z, 2300f, -1700f, 320f, 140f);  // Copper Coast Hills
            h += Peak(x, z, 2900f, 2300f, 260f, 120f);   // Lighthouse Point

            float desert = Desertness(x, z);
            if (desert > 0f)
            {
                h += Mesa(x, z, -1300f, -2350f, 220f, 65f);  // Red Mesa
                h += Mesa(x, z, -850f, -3170f, 140f, 45f);
                h += Mesa(x, z, 700f, -3170f, 140f, 42f);
                float dunes = Mathf.PerlinNoise(x * 0.011f + 5f, z * 0.006f + 91f);
                h += desert * dunes * 6f;
            }
            return h;
        }

        static float Peak(float x, float z, float cx, float cz, float radius, float height)
        {
            float dx = x - cx, dz = z - cz;
            float d2 = dx * dx + dz * dz;
            if (d2 >= radius * radius) return 0f;
            float t = 1f - Mathf.Sqrt(d2) / radius;
            t = t * t * (3f - 2f * t);
            float ridge = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.011f + cx * 0.01f + 300f, z * 0.011f + cz * 0.01f + 300f) * 2f - 1f);
            return height * t * (0.6f + 0.4f * ridge);
        }

        /// <summary>Flat-topped desert mesa with a cliff all round.</summary>
        static float Mesa(float x, float z, float cx, float cz, float radius, float height)
        {
            float dx = x - cx, dz = z - cz;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            float edge = radius * (0.85f + 0.3f * Mathf.PerlinNoise(Mathf.Atan2(dz, dx) * 1.7f + cx * 0.01f, cz * 0.01f));
            if (d >= edge + 30f) return 0f;
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(edge + 30f, edge - 10f, d));
            return height * t;
        }

        /// <summary>The lowlands round Ironvale's port and Viceholow's beach: flattened, close to sea level.</summary>
        public static float LowlandWeight(float x, float z)
        {
            float north = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2250f, 2500f, z)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1200f, 1600f, Mathf.Abs(x))));
            float east = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(2250f, 2450f, x)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(900f, 1200f, Mathf.Abs(z))));
            return Mathf.Max(north, east);
        }

        // ------------------------------------------------------------------ names

        public static string RegionName(float x, float z)
        {
            if (InAirport(x, z, 40f)) return "Redstone International Airport";
            if (InArmyBase(x, z, 30f)) return "Fort Redstone Army Base";
            CityDef c = CityAt(x, z, 60f);
            if (c != null) return CityTitle(c);
            if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) < 1750f) return null; // Oldharbor: the old names apply
            if (Desertness(x, z) > 0.5f) return "Redstone Desert";
            if (OuterForestness(x, z) > 0.5f) return "Pinecrest Wilderness";
            if (CoastDistance(x, z) < 120f) return "Coast";
            if (z > 2000f) return "Ironvale Outskirts";
            if (x > 2000f) return "Viceholow Hills";
            return "Central Ranges";
        }

        public static string CityTitle(CityDef c)
        {
            switch (c.Theme)
            {
                case CityTheme.Coastal: return "Viceholow";
                case CityTheme.Industrial: return "Ironvale";
                case CityTheme.Desert: return "Redstone";
                case CityTheme.Residential: return "Northgate";
                default: return "Pinecrest";
            }
        }
    }
}
