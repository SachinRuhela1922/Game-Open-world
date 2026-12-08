using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    public class Zone
    {
        public string Name;
        public Vector2 Center;
        public float Radius;
        public float SurfaceHeight;
    }

    public struct Interchange
    {
        public Vector2 Pos;
        public bool OverpassIsEW; // true: E-W road is Bridge, N-S road is Underpass
        public float BaseY;
    }

    /// <summary>A flat road junction (T or crossing) that both roads and the terrain are levelled to.</summary>
    public struct FlatJunction
    {
        public Vector2 Pos;
        public float Y;
    }

    /// <summary>Named landmark shown on the world map.</summary>
    public struct MapLandmark
    {
        public string Name;
        public Vector2 Pos;
        public int Kind; // 0 area, 1 lake, 2 mountain, 3 road, 4 place, 5 service building (not labelled on the map)
    }

    /// <summary>
    /// Generates an 8 km x 8 km island: the original central region (Oldharbor: downtown, villa,
    /// colony, interchanges, Blackwood forest) inside the Grand Ring, broken mountain ranges with
    /// highway passes, and four outer cities (Viceholow, Ironvale, Redstone, Pinecrest) on a coastal
    /// highway, with beaches, a desert, western mountains and rivers, all surrounded by sea.
    /// </summary>
    public partial class WorldGenerator : MonoBehaviour
    {
        public static WorldGenerator Instance { get; private set; }

        public const float MapSize = 8192f;
        public const float Half = 4096f;
        public const float MaxHeight = 400f;
        public const int HeightRes = 2049;   // 4 m cells
        public const int SplatRes = 1024;    // 8 m per splat texel

        /// <summary>Half-size of the Grand Ring highway square.</summary>
        public const float GrandRing = 1600f;
        /// <summary>Blackwood Forest covers everything west of this X (outside the old outer ring).</summary>
        public const float BigForestEastEdge = -665f;
        public const float WaterLevel = 16f;
        public const float RoadSpacing = 4f;

        public const float CityGridStart = -260f;
        public const float CityGridSpacing = 65f;
        public const int CityGridCount = 8;
        public float CityHeight { get { return 23f; } }

        public static readonly Vector2 VillaPos = new Vector2(48f, -140f);

        /// <summary>Westside Colony + Bazaar: the whole south-west quadrant between the expressways and the avenues.</summary>
        public static readonly Rect ColonyArea = Rect.MinMaxRect(-336f, -336f, -6f, -6f);
        public const float ColonyHeight = 23f;
        public const float VillaHeight = 23f;

        public readonly List<Zone> Villages = new List<Zone>();
        public readonly List<Zone> Lakes = new List<Zone>();
        public readonly List<RoadPath> Streams = new List<RoadPath>();
        public readonly List<RoadPath> Roads = new List<RoadPath>();
        public readonly List<Rect> CityBlocks = new List<Rect>();
        public readonly List<Interchange> Interchanges = new List<Interchange>();
        public readonly List<Vector2> SignalIntersections = new List<Vector2>();
        public readonly List<FlatJunction> FlatJunctions = new List<FlatJunction>();
        public readonly List<MapLandmark> Landmarks = new List<MapLandmark>();
        /// <summary>Blackwood Forest tree positions (x, z) - filled by BigForestBuilder, drawn on the map.</summary>
        public readonly List<Vector2> BigForestTrees = new List<Vector2>();

        public RoadIndex RoadIndex { get; private set; }
        public Terrain Terrain { get; private set; }
        public Texture2D MinimapTexture { get; private set; }
        public Vector3 SpawnPosition { get; private set; }
        public Quaternion SpawnRotation { get; private set; }
        public bool IsReady { get; private set; }

        float[,] heights;
        float cellSize;

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public IEnumerator Generate(System.Action<float, string> progress)
        {
            cellSize = MapSize / (HeightRes - 1);
            Services.ClearAll();

            progress(0.06f, "Drawing the island's coastline");
            yield return null;
            WorldLayout.Init();

            progress(0.10f, "Shaping valleys, hills & mountains");
            yield return null;
            SetupLakesAndStreams();
            SetupInterchangesAndSignals();
            BuildJunctionBuckets();
            BuildHeights();

            progress(0.24f, "Surveying highways, bridges & underpasses");
            yield return null;
            BuildRoadNetwork();
            CarveRoads();

            progress(0.40f, "Painting grass, soil & rocky cliffs");
            yield return null;
            CreateTerrain();
            BuildWaterMeshes();

            progress(0.55f, "Building bridges, dividers & traffic signals");
            yield return null;
            RoadBuilder.Build(this, transform);

            progress(0.64f, "Placing estate & skyscrapers");
            yield return null;
            BuildingBuilder.Build(this, transform);

            progress(0.66f, "Dressing the city: towers, monuments, lamps & signs");
            yield return null;
            CityDresser.Build(this, transform);

            progress(0.67f, "Building the Westside Colony & Bazaar");
            yield return null;
            ColonyBuilder.Build(this, transform);

            progress(0.68f, "Building Viceholow, Ironvale, Redstone & Pinecrest");
            yield return null;
            OuterCities.Build(this, transform);

            progress(0.685f, "Boring the Ironvale Tunnel, building the airport, metro & marina");
            yield return null;
            TunnelBuilder.Build(this, transform);
            AirportBuilder.Build(this, transform);
            RailwayBuilder.Build(this, transform);
            if (OuterCities.HasYachtMooring) YachtController.Spawn(this, transform, OuterCities.YachtMooring, 90f);
            CruiseShip.Spawn(this, transform);
            BikeController.SpawnAll(this, transform);
            ArmyBase.Build(this, transform);

            progress(0.69f, "Growing the Blackwood & Pine Ridge forests");
            yield return null;
            GlbForestBuilder.Build(this, transform, new System.Random(20261201));

            progress(0.75f, "Placing realistic stones & boulders");
            yield return null;
            RockBuilder.Build(this, transform, new System.Random(20241130));

            progress(0.84f, "Growing swaying grass");
            yield return null;
            GrassBuilder.Build(this, transform, new System.Random(20241129));
            BuildBoundaries();

            progress(0.93f, "Drawing the map");
            yield return null;
            MinimapTexture = MinimapBuilder.Build(this);
            gameObject.AddComponent<RegionStreamer>();

            // Spawn on North-South Expressway facing North toward the (0,0) Overpass Bridge
            float sy = SampleHeight(3.8f, -135f);
            SpawnPosition = new Vector3(3.8f, sy + 0.7f, -135f);
            SpawnRotation = Quaternion.identity;
            IsReady = true;
            progress(1f, "Ready");
        }

        void SetupLakesAndStreams()
        {
            Lakes.Clear();
            AddLake("Emerald Pond", -170f, 340f, 48f);
            AddLake("Crystal Basin", 170f, -170f, 52f);
            AddLake("West Lagoon", -470f, -170f, 56f);
            AddLake("East Tarn", 470f, 170f, 60f);
            AddLake("South Mirror", -170f, -490f, 50f);
            AddLake("North Cove", 170f, 490f, 55f);
            // Outer regions
            AddLake("Blackwood Lake", -1120f, 560f, 90f);
            AddLake("Wolf Lake", -1150f, -560f, 75f);
            AddLake("Grand Lake", 1120f, 50f, 115f);
            AddLake("Silver Lake", 950f, -560f, 70f);
            AddLake("Mirror Lake", -170f, 1100f, 70f);
            AddLake("Echo Lake", 170f, -1100f, 65f);
            AddLake("Pinecrest Lake", -2650f, 900f, 110f);

            Streams.Clear();
            AddStream("North Stream", 12f,
                new Vector3(-170f, WaterLevel, 340f),
                new Vector3(0f, WaterLevel, 425f),
                new Vector3(170f, WaterLevel, 490f));
            AddStream("South Stream", 12f,
                new Vector3(-470f, WaterLevel, -170f),
                new Vector3(-420f, WaterLevel, -340f),
                new Vector3(-170f, WaterLevel, -490f));
            // Blackwood River: flows from Blackwood Lake south through the forest into Wolf Lake
            AddStream("Blackwood River", 22f,
                new Vector3(-1120f, WaterLevel, 560f),
                new Vector3(-1185f, WaterLevel, 390f),
                new Vector3(-1070f, WaterLevel, 210f),
                new Vector3(-1150f, WaterLevel, 10f),
                new Vector3(-1245f, WaterLevel, -190f),
                new Vector3(-1125f, WaterLevel, -380f),
                new Vector3(-1150f, WaterLevel, -560f));
            // Copper River: from Grand Lake east through a canyon in the ranges to the sea
            AddStream("Copper River", 20f,
                new Vector3(1120f, WaterLevel, 50f),
                new Vector3(1330f, WaterLevel, -250f),
                new Vector3(1600f, WaterLevel, -560f),
                new Vector3(1900f, WaterLevel, -800f),
                new Vector3(2250f, WaterLevel, -960f),
                new Vector3(2650f, WaterLevel, -1080f),
                new Vector3(3000f, WaterLevel, -1120f),
                new Vector3(3460f, WaterLevel, -1150f));
        }

        void SetupInterchangesAndSignals()
        {
            Interchanges.Clear();
            Interchanges.Add(new Interchange { Pos = new Vector2(0f, 0f), OverpassIsEW = false, BaseY = 23f });
            Interchanges.Add(new Interchange { Pos = new Vector2(0f, -340f), OverpassIsEW = true, BaseY = 23f });
            Interchanges.Add(new Interchange { Pos = new Vector2(-340f, 0f), OverpassIsEW = true, BaseY = 23f });
            Interchanges.Add(new Interchange { Pos = new Vector2(340f, 0f), OverpassIsEW = true, BaseY = 23f });

            SignalIntersections.Clear();
            SignalIntersections.Add(new Vector2(0f, 340f));
            SignalIntersections.Add(new Vector2(-340f, 340f));
            SignalIntersections.Add(new Vector2(340f, 340f));
            SignalIntersections.Add(new Vector2(-340f, -340f));
            SignalIntersections.Add(new Vector2(340f, -340f));
            SignalIntersections.Add(new Vector2(0f, 640f));
            SignalIntersections.Add(new Vector2(0f, -640f));
            SignalIntersections.Add(new Vector2(-640f, 0f));
            SignalIntersections.Add(new Vector2(640f, 0f));
            SignalIntersections.Add(new Vector2(170f, 170f));

            FlatJunctions.Clear();
            foreach (Vector2 s in SignalIntersections) FlatJunctions.Add(new FlatJunction { Pos = s, Y = 23f });

            // Expressways meet the Grand Ring, and the extended avenues now cross the old Outer Ring
            AddSignal(0f, GrandRing); AddSignal(0f, -GrandRing); AddSignal(GrandRing, 0f); AddSignal(-GrandRing, 0f);
            AddSignal(-340f, 640f); AddSignal(340f, 640f); AddSignal(-340f, -640f); AddSignal(340f, -640f);
            AddSignal(-640f, 340f); AddSignal(640f, 340f); AddSignal(-640f, -340f); AddSignal(640f, -340f);

            // Westside Colony street grid: signals on the main crossings, T-junctions where lanes meet
            AddFlat(-150f, -170f, true); AddFlat(-245f, -170f, true); AddFlat(-150f, 0f, true);
            AddFlat(-340f, -170f, false); AddFlat(0f, -170f, false); AddFlat(-150f, -340f, false);
            AddFlat(-340f, -255f, false); AddFlat(-150f, -255f, false); AddFlat(-245f, -255f, false);
            AddFlat(-340f, -85f, false); AddFlat(-150f, -85f, false); AddFlat(-245f, -85f, false);

            // Plain T-junctions (avenues ending on the Grand Ring, forest / scenic road ends)
            AddJunction(-340f, GrandRing); AddJunction(340f, GrandRing); AddJunction(-340f, -GrandRing); AddJunction(340f, -GrandRing);
            AddJunction(-GrandRing, 340f); AddJunction(-GrandRing, -340f); AddJunction(GrandRing, 340f); AddJunction(GrandRing, -340f);
            foreach (Vector3[] ctrl in OuterCurvedRoads())
            {
                AddJunction(ctrl[0].x, ctrl[0].z);
                AddJunction(ctrl[ctrl.Length - 1].x, ctrl[ctrl.Length - 1].z);
            }
            RegisterOuterJunctions();
        }

        void AddSignal(float x, float z)
        {
            SignalIntersections.Add(new Vector2(x, z));
            FlatJunctions.Add(new FlatJunction { Pos = new Vector2(x, z), Y = BaseNoiseHeight(x, z) });
        }

        void AddFlat(float x, float z, bool signal)
        {
            if (signal) SignalIntersections.Add(new Vector2(x, z));
            FlatJunctions.Add(new FlatJunction { Pos = new Vector2(x, z), Y = ColonyHeight });
        }

        void AddJunction(float x, float z)
        {
            FlatJunctions.Add(new FlatJunction { Pos = new Vector2(x, z), Y = BaseNoiseHeight(x, z) });
        }

        /// <summary>Rolling-hill base height without any carving, flattening or mountains.</summary>
        static float BaseNoiseHeight(float x, float z)
        {
            float n1 = Mathf.PerlinNoise(x * 0.0028f + 31.7f, z * 0.0028f + 12.3f);
            float n2 = Mathf.PerlinNoise(x * 0.0075f + 5.1f, z * 0.0075f + 77.7f);
            float n3 = Mathf.PerlinNoise(x * 0.022f + 91f, z * 0.022f + 3f);
            return 25f + (n1 - 0.5f) * 20f + (n2 - 0.5f) * 8f + (n3 - 0.5f) * 2f;
        }

        /// <summary>Winding roads in the outer regions (first and last control points are junctions).</summary>
        static List<Vector3[]> OuterCurvedRoads()
        {
            return new List<Vector3[]>
            {
                // 0 Blackwood Forest Road: North Avenue -> west of Blackwood Lake & Bear Mountain -> Grand Ring North
                new[] { P(-900f, 340f), P(-960f, 470f), P(-1270f, 640f), P(-1430f, 820f), P(-1490f, 1080f), P(-1420f, 1350f), P(-1300f, GrandRing) },
                // 1 Wolf Ridge Trail: South Avenue -> past Wolf Lake & around Wolf Ridge -> Grand Ring South
                new[] { P(-900f, -340f), P(-985f, -470f), P(-1300f, -740f), P(-1480f, -1000f), P(-1450f, -1300f), P(-1300f, -GrandRing) },
                // 2 Hunters Trail: Outer Ring West -> deep forest -> Grand Ring West
                new[] { P(-640f, -170f), P(-850f, -230f), P(-1100f, -150f), P(-1350f, -225f), P(-GrandRing, -170f) },
                // 3 Highland Road: North Avenue -> around Eagle Peak -> Grand Ring North
                new[] { P(900f, 340f), P(1000f, 560f), P(1440f, 700f), P(1510f, 1050f), P(1400f, 1400f), P(1200f, GrandRing) },
                // 4 Silver Lake Drive: South Avenue -> Silver Lake shore -> Copper Hills -> Grand Ring East
                new[] { P(800f, -340f), P(825f, -480f), P(1000f, -720f), P(1300f, -770f), P(1500f, -1000f), P(GrandRing, -1150f) },
            };
        }

        void AddLake(string name, float x, float z, float radius)
        {
            Lakes.Add(new Zone { Name = name, Center = new Vector2(x, z), Radius = radius, SurfaceHeight = WaterLevel });
        }

        void AddStream(string name, float width, params Vector3[] ctrl)
        {
            var s = new RoadPath(name, width, 1, false);
            s.Points.AddRange(RoadPath.CatmullRom(ctrl, false, 4f));
            s.Finish();
            Streams.Add(s);
        }

        /// <summary>Width of the sloping river bank carved on each side (wide rivers get gentle banks).</summary>
        static float StreamBank(RoadPath st)
        {
            // Copper River cuts through the ranges: a wide canyon with walkable slopes, not a slot
            if (st.Name == "Copper River") return 220f;
            return Mathf.Max(14f, st.HalfWidth * 2.8f);
        }

        static float Mountain(float x, float z, float cx, float cz, float radius, float height)
        {
            float dx = x - cx, dz = z - cz;
            float d = Mathf.Sqrt(dx * dx + dz * dz);
            if (d >= radius) return 0f;
            float t = 1f - d / radius;
            t = t * t * (3f - 2f * t);
            float ridge = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.012f + cx * 0.01f + 500f, z * 0.012f + cz * 0.01f + 500f) * 2f - 1f);
            return height * t * (0.62f + 0.38f * ridge);
        }

        float ComputeHeight(float x, float z)
        {
            float h = BaseNoiseHeight(x, z);
            float low = WorldLayout.LowlandWeight(x, z);
            if (low > 0f) h = Mathf.Lerp(h, 20f + (Mathf.PerlinNoise(x * 0.004f + 7f, z * 0.004f + 3f) - 0.5f) * 4f, low);

            // Flatten smoothly around each Bridge+Underpass interchange and Signal intersection
            for (int i = 0; i < Interchanges.Count; i++)
            {
                float d = Vector2.Distance(new Vector2(x, z), Interchanges[i].Pos);
                if (d < 95f)
                {
                    float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(55f, 95f, d));
                    h = Mathf.Lerp(h, Interchanges[i].BaseY, w);
                }
            }
            List<int> near = JunctionsNear(x, z);
            if (near != null)
                for (int n = 0; n < near.Count; n++)
                {
                    FlatJunction fj = FlatJunctions[near[n]];
                    float d = Vector2.Distance(new Vector2(x, z), fj.Pos);
                    if (d < 55f)
                    {
                        float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(26f, 55f, d));
                        h = Mathf.Lerp(h, fj.Y, w);
                    }
                }

            // Flatten estate pad + adjacent expressway section cleanly to VillaHeight (23f)
            {
                float dx = Mathf.Max(0f, Mathf.Max(-10f - x, x - 72f));
                float dz = Mathf.Max(0f, Mathf.Max((VillaPos.y - 22f) - z, z - (VillaPos.y + 22f)));
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < 28f)
                {
                    float w = 1f - Mathf.SmoothStep(0f, 1f, d / 28f);
                    h = Mathf.Lerp(h, VillaHeight, w);
                }
            }

            // Flatten Downtown Skyscraper District plateau (x: 12..328, z: 12..328) cleanly to CityHeight (23f)
            {
                float dx = Mathf.Max(0f, Mathf.Max(12f - x, x - 328f));
                float dz = Mathf.Max(0f, Mathf.Max(12f - z, z - 328f));
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < 24f)
                {
                    float w = 1f - Mathf.SmoothStep(0f, 1f, d / 24f);
                    h = Mathf.Lerp(h, CityHeight, w);
                }
            }

            // Flatten the Westside Colony quadrant to ColonyHeight (house lots, bazaar, parking)
            {
                Rect ca = ColonyArea;
                float dx = Mathf.Max(0f, Mathf.Max(ca.xMin - x, x - ca.xMax));
                float dz = Mathf.Max(0f, Mathf.Max(ca.yMin - z, z - ca.yMax));
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < 30f)
                {
                    float w = 1f - Mathf.SmoothStep(0f, 1f, d / 30f);
                    h = Mathf.Lerp(h, ColonyHeight, w);
                }
            }

            // Realistic interior mountains (placed between road quadrants)
            h += Mountain(x, z, -500f, 500f, 165f, 125f);
            h += Mountain(x, z, 500f, -500f, 165f, 135f);
            h += Mountain(x, z, -500f, -500f, 155f, 110f);
            h += Mountain(x, z, 500f, 500f, 160f, 120f);

            // Big outer-region mountains (forest-covered in the west, open highlands in the east)
            h += Mountain(x, z, -1120f, 1080f, 300f, 165f); // Bear Mountain
            h += Mountain(x, z, -1120f, -1080f, 300f, 150f); // Wolf Ridge
            h += Mountain(x, z, 1120f, 1080f, 320f, 190f); // Eagle Peak
            h += Mountain(x, z, 1120f, -1100f, 300f, 125f); // Copper Hills

            // Broken mountain ranges round the old map (outside the Grand Ring), with passes for the highways
            h += Ranges(x, z);
            // The outer landscapes: western mountains, desert mesas, coastal hills
            h += WorldLayout.OuterRelief(x, z);
            // Beaches and sea, the outer cities' level ground, the port basin
            h = ShapeCoastAndCities(x, z, h);

            // Carve lakes below WaterLevel
            for (int i = 0; i < Lakes.Count; i++)
            {
                Zone lk = Lakes[i];
                float dx = x - lk.Center.x, dz = z - lk.Center.y;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d < lk.Radius + 24f)
                {
                    float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(lk.Radius * 0.45f, lk.Radius + 24f, d));
                    h = Mathf.Lerp(h, WaterLevel - 3.6f, w);
                }
            }

            // Carve flowing streams
            for (int s = 0; s < Streams.Count; s++)
            {
                RoadPath st = Streams[s];
                float reach = st.HalfWidth + StreamBank(st);
                if (x < st.BoundsMin.x - reach || x > st.BoundsMax.x + reach || z < st.BoundsMin.y - reach || z > st.BoundsMax.y + reach) continue;
                float minD = float.MaxValue;
                for (int i = 0; i < st.Points.Count; i += 2)
                {
                    float dx = x - st.Points[i].x, dz = z - st.Points[i].z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < minD) minD = d2;
                }
                float dist = Mathf.Sqrt(minD);
                float bank = StreamBank(st);
                if (dist < st.HalfWidth + bank)
                {
                    float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(st.HalfWidth * 0.5f, st.HalfWidth + bank, dist));
                    h = Mathf.Lerp(h, WaterLevel - 2.6f, w);
                }
            }

            return Mathf.Clamp(h, 2f, MaxHeight - 2f);
        }

        void BuildHeights()
        {
            heights = new float[HeightRes, HeightRes];
            for (int z = 0; z < HeightRes; z++)
            {
                float wz = -Half + z * cellSize;
                for (int x = 0; x < HeightRes; x++)
                    heights[z, x] = ComputeHeight(-Half + x * cellSize, wz);
            }
        }

        public static float SoilWeight(float x, float z)
        {
            float n1 = Mathf.PerlinNoise(x * 0.0085f + 137f, z * 0.0085f + 291f);
            float n2 = Mathf.PerlinNoise(x * 0.024f + 53f, z * 0.024f + 89f);
            float combined = n1 * 0.72f + n2 * 0.28f;
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.60f, 0.72f, combined));
        }

        public float SampleHeight(float x, float z)
        {
            if (heights == null) return 23f;
            float gx = Mathf.Clamp((x + Half) / cellSize, 0f, HeightRes - 1.001f);
            float gz = Mathf.Clamp((z + Half) / cellSize, 0f, HeightRes - 1.001f);
            int x0 = (int)gx, z0 = (int)gz;
            float fx = gx - x0, fz = gz - z0;
            float h00 = heights[z0, x0], h10 = heights[z0, x0 + 1];
            float h01 = heights[z0 + 1, x0], h11 = heights[z0 + 1, x0 + 1];
            return Mathf.Lerp(Mathf.Lerp(h00, h10, fx), Mathf.Lerp(h01, h11, fx), fz);
        }

        public float SlopeDegrees(float x, float z)
        {
            const float d = 2.5f;
            float hx = SampleHeight(x + d, z) - SampleHeight(x - d, z);
            float hz = SampleHeight(x, z + d) - SampleHeight(x, z - d);
            float grad = Mathf.Sqrt(hx * hx + hz * hz) / (2f * d);
            return Mathf.Atan(grad) * Mathf.Rad2Deg;
        }

        public bool IsInCity(float x, float z, float margin) { return false; }

        public bool IsInForestZone(float x, float z, float margin)
        {
            if (x < -625f - margin || x > -120f + margin || z < -60f - margin || z > 610f + margin)
                return false;
            if (IsInDowntownPlaza(x, z, 8f) || IsNearVilla(x, z, 12f)) return false;
            return true;
        }

        /// <summary>The huge Blackwood Forest covering the western side of the map.</summary>
        public bool IsInBigForest(float x, float z, float margin)
        {
            return x < BigForestEastEdge - margin && x > -2250f + margin && Mathf.Abs(z) < 2050f - margin;
        }

        public bool IsInDowntownPlaza(float x, float z, float margin)
        {
            return x >= 18f - margin && x <= 322f + margin && z >= 20f - margin && z <= 320f + margin;
        }

        public bool IsInColony(float x, float z, float margin)
        {
            Rect ca = ColonyArea;
            return x >= ca.xMin - margin && x <= ca.xMax + margin && z >= ca.yMin - margin && z <= ca.yMax + margin;
        }

        public bool IsNearVilla(float x, float z, float margin)
        {
            bool inEstate = x >= 24f - margin && x <= 71f + margin &&
                            z >= VillaPos.y - 18f - margin && z <= VillaPos.y + 18f + margin;
            bool inDriveway = x >= 7f && x <= 32f &&
                              z >= VillaPos.y - 7.5f - margin && z <= VillaPos.y + 7.5f + margin;
            return inEstate || inDriveway;
        }

        public bool IsNearSignal(float x, float z, float radius)
        {
            float r2 = radius * radius;
            for (int i = 0; i < SignalIntersections.Count; i++)
            {
                float dx = x - SignalIntersections[i].x, dz = z - SignalIntersections[i].y;
                if (dx * dx + dz * dz < r2) return true;
            }
            return false;
        }

        public bool IsNearInterchange(float x, float z, float radius)
        {
            float r2 = radius * radius;
            for (int i = 0; i < Interchanges.Count; i++)
            {
                float dx = x - Interchanges[i].Pos.x, dz = z - Interchanges[i].Pos.y;
                if (dx * dx + dz * dz < r2) return true;
            }
            return false;
        }

        public bool TryGetInterchange(float x, float z, float maxDist, out Interchange match)
        {
            float r2 = maxDist * maxDist;
            for (int i = 0; i < Interchanges.Count; i++)
            {
                float dx = x - Interchanges[i].Pos.x, dz = z - Interchanges[i].Pos.y;
                if (dx * dx + dz * dz < r2)
                {
                    match = Interchanges[i];
                    return true;
                }
            }
            match = default(Interchange);
            return false;
        }

        public bool IsNearTJunction(float x, float z, float radius)
        {
            float ax = Mathf.Abs(x), az = Mathf.Abs(z);
            bool outerT = (Mathf.Abs(ax - 640f) < radius && Mathf.Abs(az - 340f) < radius)
                       || (Mathf.Abs(az - 640f) < radius && Mathf.Abs(ax - 340f) < radius);
            bool cityT = (Mathf.Abs(x) < radius && Mathf.Abs(z - 170f) < radius)
                      || (Mathf.Abs(z) < radius && Mathf.Abs(x - 170f) < radius)
                      || (Mathf.Abs(x - 340f) < radius && Mathf.Abs(z - 170f) < radius)
                      || (Mathf.Abs(z - 340f) < radius && Mathf.Abs(x - 170f) < radius);
            bool forestT = (Mathf.Abs(x + 640f) < radius && Mathf.Abs(z - 210f) < radius)
                        || (Mathf.Abs(x + 150f) < radius && Mathf.Abs(z) < radius);
            if (outerT || cityT || forestT) return true;
            float r2 = radius * radius;
            if (radius <= JunctionReach && junctionBuckets != null)
            {
                List<int> near = JunctionsNear(x, z);
                if (near == null) return false;
                for (int n = 0; n < near.Count; n++)
                {
                    float dx = x - FlatJunctions[near[n]].Pos.x, dz = z - FlatJunctions[near[n]].Pos.y;
                    if (dx * dx + dz * dz < r2) return true;
                }
                return false;
            }
            for (int i = 0; i < FlatJunctions.Count; i++)
            {
                float dx = x - FlatJunctions[i].Pos.x, dz = z - FlatJunctions[i].Pos.y;
                if (dx * dx + dz * dz < r2) return true;
            }
            return false;
        }

        public bool IsOverpassSpan(float x, float z, Vector3 roadFwd)
        {
            bool isEW = Mathf.Abs(roadFwd.x) > Mathf.Abs(roadFwd.z);
            for (int i = 0; i < Interchanges.Count; i++)
            {
                Interchange ic = Interchanges[i];
                if (ic.OverpassIsEW != isEW) continue;
                if (Vector2.Distance(new Vector2(x, z), ic.Pos) < 25f) return true;
            }
            return false;
        }

        public bool IsUnderpassSpan(float x, float z, Vector3 roadFwd)
        {
            bool isEW = Mathf.Abs(roadFwd.x) > Mathf.Abs(roadFwd.z);
            for (int i = 0; i < Interchanges.Count; i++)
            {
                Interchange ic = Interchanges[i];
                if (ic.OverpassIsEW == isEW) continue;
                if (Vector2.Distance(new Vector2(x, z), ic.Pos) < 54f) return true;
            }
            return false;
        }

        public bool IsInLake(float x, float z, float margin)
        {
            if (WorldLayout.IsOcean(x, z, margin)) return true;
            for (int i = 0; i < Lakes.Count; i++)
            {
                Zone lk = Lakes[i];
                float dx = x - lk.Center.x, dz = z - lk.Center.y;
                float r = lk.Radius + margin;
                if (dx * dx + dz * dz < r * r) return true;
            }
            for (int s = 0; s < Streams.Count; s++)
            {
                RoadPath st = Streams[s];
                float r = st.HalfWidth + margin;
                if (x < st.BoundsMin.x - r || x > st.BoundsMax.x + r || z < st.BoundsMin.y - r || z > st.BoundsMax.y + r) continue;
                float r2 = r * r;
                for (int i = 0; i < st.Points.Count; i += 3)
                {
                    float dx = x - st.Points[i].x, dz = z - st.Points[i].z;
                    if (dx * dx + dz * dz < r2) return true;
                }
            }
            return false;
        }

        public bool IsUnderwater(Vector3 p)
        {
            return p.y < WaterLevel - 0.65f && IsInLake(p.x, p.z, 12f);
        }

        public Zone NearestVillage(float x, float z, out float distance)
        {
            distance = float.MaxValue;
            return null;
        }

        public Vector3 GroundedPosition(Vector3 pos, float clearance)
        {
            float cx = Mathf.Clamp(pos.x, -Half + 20f, Half - 20f);
            float cz = Mathf.Clamp(pos.z, -Half + 20f, Half - 20f);
            return new Vector3(cx, SampleHeight(cx, cz) + clearance, cz);
        }

        public void GetResetPose(Vector3 current, Vector3 forward, out Vector3 pos, out Quaternion rot)
        {
            Vector3 flat = forward;
            flat.y = 0f;
            if (flat.sqrMagnitude < 0.01f) flat = Vector3.forward;
            flat.Normalize();

            RoadPath road;
            int idx;
            float dist;
            if (RoadIndex != null && RoadIndex.FindNearest(current, 450f, out road, out idx, out dist))
            {
                Vector3 rp = road.Points[idx];
                Vector3 rf = idx < road.Count - 1 ? (road.Points[idx + 1] - rp) : (rp - road.Points[idx - 1]);
                rf.y = 0f;
                if (rf.sqrMagnitude < 1e-4f) rf = Vector3.forward;
                rf.Normalize();
                if (Vector3.Dot(rf, flat) < 0f) rf = -rf;
                Vector3 right = new Vector3(rf.z, 0f, -rf.x);
                pos = rp + right * road.OuterLaneOffset + Vector3.up * 0.75f;
                rot = Quaternion.LookRotation(rf, Vector3.up);
                return;
            }

            if (IsInLake(current.x, current.z, 6f))
            {
                pos = SpawnPosition;
                rot = SpawnRotation;
                return;
            }
            pos = GroundedPosition(current, 0.8f);
            rot = Quaternion.LookRotation(flat, Vector3.up);
        }

        void BuildRoadNetwork()
        {
            Roads.Clear();
            // Non-overlapping straight highway & avenue grid so bridges, signals & underpasses align cleanly
            const float G = GrandRing;
            AddLineRoad("Outer Ring North", 16f, 2, P(-640f, 640f), P(640f, 640f));
            AddLineRoad("Outer Ring South", 16f, 2, P(-640f, -640f), P(640f, -640f));
            AddLineRoad("Outer Ring West", 16f, 2, P(-640f, -640f), P(-640f, 640f));
            AddLineRoad("Outer Ring East", 16f, 2, P(640f, -640f), P(640f, 640f));

            // Grand Ring highway around the whole expanded map
            AddLineRoad("Grand Ring North", 16f, 2, P(-G, G), P(G, G));
            AddLineRoad("Grand Ring South", 16f, 2, P(-G, -G), P(G, -G));
            AddLineRoad("Grand Ring West", 16f, 2, P(-G, -G), P(-G, G));
            AddLineRoad("Grand Ring East", 16f, 2, P(G, -G), P(G, G));

            AddLineRoad("North-South Expressway", 15f, 2, P(0f, -G), P(0f, G));
            AddLineRoad("East-West Expressway", 15f, 2, P(-G, 0f), P(G, 0f));

            AddLineRoad("West Avenue", 11f, 1, P(-340f, -G), P(-340f, G));
            AddLineRoad("East Avenue", 11f, 1, P(340f, -G), P(340f, G));
            AddLineRoad("North Avenue", 11f, 1, P(-G, 340f), P(G, 340f));
            AddLineRoad("South Avenue", 11f, 1, P(-G, -340f), P(G, -340f));

            AddLineRoad("Downtown Boulevard", 12f, 1, P(0f, 170f), P(340f, 170f));
            AddLineRoad("Skyline Avenue", 12f, 1, P(170f, 0f), P(170f, 340f));

            // Westside Colony streets (south-west quadrant)
            AddLineRoad("Market Street", 12f, 1, P(-340f, -170f), P(0f, -170f));
            AddLineRoad("Colony Road", 11f, 1, P(-150f, -340f), P(-150f, 0f));
            AddLineRoad("Rosewood Lane", 9f, 1, P(-340f, -255f), P(-150f, -255f));
            AddLineRoad("Maple Lane", 9f, 1, P(-340f, -85f), P(-150f, -85f));
            AddLineRoad("Banyan Street", 9f, 1, P(-245f, -255f), P(-245f, -85f));

            // Connected scenic winding roads inside the dedicated Western Pine Forest
            AddCurvedRoad("Pine Ridge Road", 11f, 1,
                P(-340f, 95f), P(-425f, 130f), P(-510f, 195f), P(-555f, 290f), P(-485f, 385f), P(-400f, 465f), P(-340f, 525f));
            AddCurvedRoad("Timber Spur Road", 10f, 1,
                P(-510f, 195f), P(-580f, 200f), P(-640f, 210f));
            AddCurvedRoad("Deep Woods Trail", 10f, 1,
                P(-340f, 185f), P(-250f, 195f), P(-185f, 135f), P(-150f, 55f), P(-150f, 0f));

            string[] outerNames = { "Blackwood Forest Road", "Wolf Ridge Trail", "Hunters Trail", "Highland Road", "Silver Lake Drive" };
            List<Vector3[]> outer = OuterCurvedRoads();
            for (int i = 0; i < outer.Count; i++)
                AddCurvedRoad(outerNames[i], i < 3 ? 10f : 11f, 1, outer[i]);

            AddOuterRoads();
            BuildLandmarks();
            AddOuterLandmarks();

            RoadIndex = new RoadIndex();
            foreach (RoadPath r in Roads) RoadIndex.Add(r);
        }

        static Vector3 P(float x, float z) { return new Vector3(x, 0f, z); }

        void BuildLandmarks()
        {
            Landmarks.Clear();
            AddMark("DOWNTOWN", 170f, 175f, 4);
            AddMark("TUSCAN VILLA", 30f, -95f, 4);
            AddMark("WESTSIDE COLONY", -245f, -215f, 4);
            AddMark("BAZAAR", -80f, -125f, 4);
            AddMark("BLACKWOOD FOREST", -1220f, 150f, 0);
            AddMark("BLACKWOOD FOREST", -1150f, -1400f, 0);
            AddMark("Pine Ridge Forest", -430f, 420f, 1);
            AddMark("EASTERN HIGHLANDS", 1150f, 420f, 0);
            AddMark("GREEN PLAINS", 470f, -900f, 0);
            AddMark("Bear Mountain", -1120f, 1080f, 2);
            AddMark("Wolf Ridge", -1120f, -1080f, 2);
            AddMark("Eagle Peak", 1120f, 1080f, 2);
            AddMark("Copper Hills", 1120f, -1100f, 2);
            foreach (Zone lk in Lakes) AddMark(lk.Name, lk.Center.x, lk.Center.y, 1);
            AddMark("Blackwood River", -1015f, 120f, 1);
            AddMark("GRAND RING HWY", 0f, GrandRing + 70f, 3);
            AddMark("OUTER RING", 330f, 690f, 3);
        }

        void AddMark(string name, float x, float z, int kind)
        {
            Landmarks.Add(new MapLandmark { Name = name, Pos = new Vector2(x, z), Kind = kind });
        }

        void AddLineRoad(string name, float width, int lanes, Vector3 start, Vector3 end)
        {
            var r = new RoadPath(name, width, lanes, false);
            Vector3 diff = end - start;
            float totalLen = diff.magnitude;
            int steps = Mathf.Max(2, Mathf.CeilToInt(totalLen / RoadSpacing));
            var raw = new List<Vector3>(steps + 1);
            for (int i = 0; i <= steps; i++)
                raw.Add(Vector3.Lerp(start, end, i / (float)steps));
            BuildSmoothRoad(r, raw, true);
        }

        void AddCurvedRoad(string name, float width, int lanes, params Vector3[] ctrl)
        {
            var r = new RoadPath(name, width, lanes, false);
            List<Vector3> raw = RoadPath.CatmullRom(ctrl, false, RoadSpacing);
            BuildSmoothRoad(r, raw, false);
        }

        bool TrySampleExistingRoadY(float x, float z, out float roadY)
        {
            float bestD2 = 16f; // within 4m of an already-built road centerline
            roadY = 0f;
            bool found = false;
            for (int ri = 0; ri < Roads.Count; ri++)
            {
                RoadPath existing = Roads[ri];
                for (int pi = 0; pi < existing.Points.Count; pi++)
                {
                    Vector3 ep = existing.Points[pi];
                    float dx = ep.x - x, dz = ep.z - z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < bestD2)
                    {
                        bestD2 = d2;
                        roadY = ep.y;
                        found = true;
                    }
                }
            }
            return found;
        }

        void BuildSmoothRoad(RoadPath r, List<Vector3> pts, bool lockCorners)
        {
            int count = pts.Count;
            if (count < 2) return;
            var h = new float[count];
            var locked = new bool[count];
            float totalLen = 0f;
            for (int i = 1; i < count; i++) totalLen += Vector3.Distance(pts[i - 1], pts[i]);
            float stepLen = Mathf.Max(1f, totalLen / (count - 1));

            for (int i = 0; i < count; i++)
            {
                Vector3 p = pts[i];
                Vector3 fwd = i < count - 1 ? (pts[i + 1] - p) : (p - pts[i - 1]);
                bool isEW = Mathf.Abs(fwd.x) > Mathf.Abs(fwd.z);
                float y = SampleHeight(p.x, p.z);
                bool lockPt = false;

                if (lockCorners && (i <= 3 || i >= count - 4))
                {
                    Vector3 corner = i <= 3 ? pts[0] : pts[count - 1];
                    y = SampleHeight(corner.x, corner.z);
                    lockPt = true;
                }
                else if (!lockCorners && (i <= 1 || i >= count - 2))
                {
                    float matchY;
                    if (TrySampleExistingRoadY(p.x, p.z, out matchY))
                    {
                        y = matchY;
                        lockPt = true;
                    }
                }

                // Elevate smoothly over lakes & streams as bridges, keeping shoreline approaches from dipping into the carved lake basin
                if (IsInLake(p.x, p.z, 14f) || y < WaterLevel + 0.8f)
                {
                    y = WaterLevel + 3.4f;
                    lockPt = true;
                }
                else if (IsInLake(p.x, p.z, 34f))
                {
                    y = Mathf.Max(y, WaterLevel + 2.4f);
                }

                // Interchange Overpass (rise +3.2m) vs Underpass (dip -4.5m -> 7.0m clear below deck)
                for (int k = 0; k < Interchanges.Count; k++)
                {
                    Interchange ic = Interchanges[k];
                    float d = Vector2.Distance(new Vector2(p.x, p.z), ic.Pos);
                    if (d < 72f)
                    {
                        if (ic.OverpassIsEW == isEW)
                        {
                            float ramp = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(24f, 72f, d));
                            y = Mathf.Lerp(ic.BaseY, ic.BaseY + 3.2f, ramp);
                        }
                        else
                        {
                            float ramp = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(22f, 72f, d));
                            y = Mathf.Lerp(ic.BaseY, ic.BaseY - 4.5f, ramp);
                        }
                        lockPt = true;
                    }
                }

                // Keep signal intersections / junctions and Villa road frontage flat
                List<int> nearJ = JunctionsNear(p.x, p.z);
                if (nearJ != null)
                    for (int k = 0; k < nearJ.Count; k++)
                    {
                        FlatJunction fj = FlatJunctions[nearJ[k]];
                        float d = Vector2.Distance(new Vector2(p.x, p.z), fj.Pos);
                        if (d < 28f) { y = fj.Y; lockPt = true; }
                    }
                if (Mathf.Abs(p.x) < 12f && Mathf.Abs(p.z - VillaPos.y) < 28f)
                {
                    y = VillaHeight;
                    lockPt = true;
                }

                h[i] = y;
                locked[i] = lockPt;
            }

            // The tunnel road keeps an even grade straight through the mountain between its locked ends
            if (r.Name == WorldLayout.TunnelRoad)
            {
                int i0 = 0, i1 = count - 1;
                while (i0 < count - 1 && locked[i0]) i0++;
                while (i1 > 0 && locked[i1]) i1--;
                float y0 = h[Mathf.Max(0, i0 - 1)], y1 = h[Mathf.Min(count - 1, i1 + 1)];
                for (int i = i0; i <= i1; i++)
                {
                    h[i] = Mathf.Lerp(y0, y1, (i - i0 + 1) / (float)(i1 - i0 + 2));
                    locked[i] = true;
                }
            }

            // Smooth grade transitions and enforce a strict max slope (<= 11% grade) so cars never hit steep bumps or sudden vertical steps
            float maxStep = 0.11f * stepLen;
            for (int pass = 0; pass < 28; pass++)
            {
                var next = new float[h.Length];
                for (int i = 0; i < h.Length; i++)
                {
                    if (locked[i]) { next[i] = h[i]; continue; }
                    float prev = i > 0 ? h[i - 1] : h[i];
                    float nxt = i < h.Length - 1 ? h[i + 1] : h[i];
                    next[i] = prev * 0.25f + h[i] * 0.50f + nxt * 0.25f;
                }
                for (int i = 1; i < next.Length; i++)
                {
                    if (!locked[i])
                        next[i] = Mathf.Clamp(next[i], next[i - 1] - maxStep, next[i - 1] + maxStep);
                }
                for (int i = next.Length - 2; i >= 0; i--)
                {
                    if (!locked[i])
                        next[i] = Mathf.Clamp(next[i], next[i + 1] - maxStep, next[i + 1] + maxStep);
                }
                h = next;
            }

            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 p = pts[i];
                p.y = h[i];
                pts[i] = p;
            }
            r.Points.AddRange(pts);
            r.Finish();
            Roads.Add(r);
        }

        /// <summary>Rock needed above the road for it to run in a tunnel rather than a cutting.</summary>
        public const float TunnelCover = 10f;
        /// <summary>Extent (z) of the tunnel under the northern range; TunnelZ0 > TunnelZ1 when there is none.</summary>
        public float TunnelZ0 = float.MaxValue, TunnelZ1 = float.MinValue;
        public RoadPath TunnelPath;

        public bool InTunnel(float x, float z, float margin)
        {
            return Mathf.Abs(x) < 14f + margin && z > TunnelZ0 - margin && z < TunnelZ1 + margin;
        }

        void CarveRoads()
        {
            int res = HeightRes;
            var best = new float[res * res];
            var roadH = new float[res * res];
            var outerMax = new float[res * res];
            for (int i = 0; i < best.Length; i++) { best[i] = float.MaxValue; outerMax[i] = 12f; }

            foreach (RoadPath road in Roads)
            {
                float halfW = road.HalfWidth;
                float outer = halfW + 12f;
                int rad = Mathf.CeilToInt(outer / cellSize);
                for (int i = 0; i < road.Points.Count; i++)
                {
                    Vector3 p = road.Points[i];
                    Vector3 fwd = i < road.Count - 1 ? (road.Points[i + 1] - p) : (p - road.Points[i - 1]);
                    if (IsInLake(p.x, p.z, 8f)) continue;       // water flows underneath bridges
                    if (IsOverpassSpan(p.x, p.z, fwd)) continue; // underpass stays clear underneath overpass bridges
                    if (road.Name == WorldLayout.TunnelRoad && SampleHeight(p.x, p.z) > p.y + TunnelCover)
                    {
                        // under the mountain: leave the rock above the tunnel alone
                        TunnelZ0 = Mathf.Min(TunnelZ0, p.z);
                        TunnelZ1 = Mathf.Max(TunnelZ1, p.z);
                        continue;
                    }

                    bool isUnder = IsUnderpassSpan(p.x, p.z, fwd);
                    float maxCarveDist = isUnder ? 6.0f : 12.0f;

                    int cx = Mathf.RoundToInt((p.x + Half) / cellSize);
                    int cz = Mathf.RoundToInt((p.z + Half) / cellSize);
                    for (int gz = Mathf.Max(0, cz - rad); gz <= Mathf.Min(res - 1, cz + rad); gz++)
                    {
                        float wz = -Half + gz * cellSize;
                        for (int gx = Mathf.Max(0, cx - rad); gx <= Mathf.Min(res - 1, cx + rad); gx++)
                        {
                            float wx = -Half + gx * cellSize;
                            if (IsInLake(wx, wz, 2f)) continue;
                            float dx = wx - p.x, dz = wz - p.z;
                            float d = Mathf.Sqrt(dx * dx + dz * dz) - halfW;
                            if (d > maxCarveDist) continue;
                            int idx = gz * res + gx;
                            if (d < best[idx])
                            {
                                best[idx] = d;
                                roadH[idx] = p.y;
                                outerMax[idx] = maxCarveDist;
                            }
                        }
                    }
                }
            }

            for (int gz = 0; gz < res; gz++)
            {
                for (int gx = 0; gx < res; gx++)
                {
                    int idx = gz * res + gx;
                    float d = best[idx];
                    if (d == float.MaxValue) continue;
                    // Keep terrain cleanly below road surface (-0.22m) so 4m terrain grid cells never poke through asphalt
                    float target = roadH[idx] - 0.22f;
                    float innerFlat = outerMax[idx] < 8f ? 1.0f : 2.2f;
                    float t = Mathf.InverseLerp(innerFlat, outerMax[idx], d);
                    float w = 1f - Mathf.SmoothStep(0f, 1f, t);
                    heights[gz, gx] = Mathf.Lerp(heights[gz, gx], target, w);
                }
            }
        }

        void CreateTerrain()
        {
            var td = new TerrainData();
            td.heightmapResolution = HeightRes;
            td.size = new Vector3(MapSize, MaxHeight, MapSize);
            var norm = new float[HeightRes, HeightRes];
            for (int z = 0; z < HeightRes; z++)
                for (int x = 0; x < HeightRes; x++)
                    norm[z, x] = Mathf.Clamp01(heights[z, x] / MaxHeight);
            td.SetHeights(0, 0, norm);
            ApplyHoles(td);

            var layers = new TerrainLayer[4];
            // Photo-scanned Poly Haven ground (CC0) when present, the procedural textures otherwise
            layers[0] = MakeLayer("leafy_grass", TextureFactory.Grass, 12f, 7f);
            layers[1] = MakeLayer("coast_sand_01", TextureFactory.Sand, 14f, 9f);   // beaches and desert
            layers[2] = MakeLayer("forrest_ground_01", TextureFactory.Soil, 10f, 6f);
            layers[3] = MakeLayer("rocky_terrain_02", TextureFactory.Rock, 18f, 14f);
            td.terrainLayers = layers;
            td.alphamapResolution = SplatRes;

            var splat = new float[SplatRes, SplatRes, 4];
            for (int y = 0; y < SplatRes; y++)
            {
                float wz = -Half + (y + 0.5f) * (MapSize / SplatRes);
                for (int x = 0; x < SplatRes; x++)
                {
                    float wx = -Half + (x + 0.5f) * (MapSize / SplatRes);
                    float h = SampleHeight(wx, wz);
                    float slope = SlopeDegrees(wx, wz);
                    float forestW = Mathf.Clamp01((BigForestEastEdge - wx) / 60f);
                    float rock = Mathf.Clamp01(Mathf.Max(
                        Mathf.InverseLerp(Mathf.Lerp(24f, 33f, forestW), Mathf.Lerp(42f, 50f, forestW), slope),
                        Mathf.InverseLerp(62f, 115f, h)));
                    float soil = (1f - rock) * SoilWeight(wx, wz);
                    if (h < WaterLevel + 1.2f) soil = Mathf.Max(soil, (1f - rock) * 0.75f);
                    // Blackwood Forest floor: needle-covered soil mixed with dark grass
                    float forestFloor = Mathf.Clamp01((BigForestEastEdge - wx) / 60f);
                    if (forestFloor > 0f) soil = Mathf.Max(soil, (1f - rock) * 0.42f * forestFloor);
                    // Sand on the beaches (and the sea floor), and across the southern desert
                    float coast = WorldLayout.CoastDistance(wx, wz);
                    float sand = 0f;
                    if (coast < 190f) sand = Mathf.Clamp01((WaterLevel + 12f - h) / 3f) * Mathf.Clamp01((230f - coast) / 50f);
                    sand = Mathf.Max(sand, WorldLayout.Desertness(wx, wz) * 0.9f);
                    if (WorldLayout.PortBasin(wx, wz) > 0f) sand = 0f;
                    sand *= 1f - rock * 0.7f;
                    soil *= 1f - sand;
                    float green = Mathf.Max(0f, 1f - rock - soil - sand);
                    splat[y, x, 0] = green;
                    splat[y, x, 1] = sand;
                    splat[y, x, 2] = soil;
                    splat[y, x, 3] = Mathf.Max(0f, 1f - green - sand - soil);
                }
            }
            td.SetAlphamaps(0, 0, splat);
            td.baseMapResolution = 512;

            GameObject go = Terrain.CreateTerrainGameObject(td);
            go.name = "Terrain";
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(-Half, 0f, -Half);
            go.layer = Layers.Default;
            Terrain = go.GetComponent<Terrain>();
            Terrain.drawTreesAndFoliage = false;
            Terrain.shadowCastingMode = ShadowCastingMode.Off;
            Material tm = MaterialLibrary.TerrainMaterial();
            if (tm != null) Terrain.materialTemplate = tm;

            TerrainCollider tc = go.GetComponent<TerrainCollider>();
            if (tc == null) tc = go.AddComponent<TerrainCollider>();
            tc.terrainData = td;
            tc.enabled = false;
            tc.enabled = true;
            Physics.SyncTransforms();

            ApplyTerrainQuality();
        }

        void BuildWaterMeshes()
        {
            Material waterMat = Resources.Load<Material>("Materials/OWD_FlowingWater");
            if (waterMat == null)
            {
                Shader sh = Shader.Find("OpenWorldDriver/FlowingWater");
                if (sh != null) waterMat = new Material(sh);
            }
            if (waterMat == null)
                waterMat = MaterialLibrary.Transparent("Water", new Color(0.10f, 0.42f, 0.62f, 0.80f), 0.9f);

            var mb = new MeshBuilder(1);
            for (int i = 0; i < Lakes.Count; i++)
            {
                Zone lk = Lakes[i];
                mb.AddDisc(0, new Vector3(lk.Center.x, WaterLevel, lk.Center.y), lk.Radius + 16f, 32, 16f);
            }
            mb.ToGameObject("Lakes", transform, new[] { waterMat }, false);
            BuildOcean(waterMat);

            // Rivers & streams: one continuous strip per river; the UVs carry the local flow direction
            // so the water visibly runs downstream around every bend.
            Material riverMat = new Material(waterMat);
            riverMat.name = "RiverWater";
            if (riverMat.HasProperty("_UseUvFlow")) riverMat.SetFloat("_UseUvFlow", 1f);
            if (riverMat.HasProperty("_FlowSpeed")) riverMat.SetFloat("_FlowSpeed", 2.4f);
            var rb = new MeshBuilder(1);
            for (int s = 0; s < Streams.Count; s++)
            {
                RoadPath st = Streams[s];
                float hw = st.HalfWidth + 6f;
                int prevL = -1, prevR = -1;
                for (int i = 0; i < st.Points.Count; i++)
                {
                    Vector3 a = st.Points[Mathf.Max(0, i - 1)], b = st.Points[Mathf.Min(st.Points.Count - 1, i + 1)];
                    Vector3 fwd = b - a;
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 1e-4f) continue;
                    fwd.Normalize();
                    Vector3 right = new Vector3(fwd.z, 0f, -fwd.x) * hw;
                    Vector3 p = st.Points[i];
                    Vector2 flow = new Vector2(fwd.x, fwd.z);
                    int l = rb.AddVertex(new Vector3(p.x - right.x, WaterLevel, p.z - right.z), Vector3.up, flow);
                    int r = rb.AddVertex(new Vector3(p.x + right.x, WaterLevel, p.z + right.z), Vector3.up, flow);
                    if (prevL >= 0)
                    {
                        rb.AddTriangleIndices(0, prevL, l, r);
                        rb.AddTriangleIndices(0, prevL, r, prevR);
                    }
                    prevL = l;
                    prevR = r;
                }
            }
            if (!rb.IsEmpty) rb.ToGameObject("RiversAndStreams", transform, new[] { riverMat }, false);
        }

        public void ApplyTerrainQuality()
        {
            if (Terrain == null) return;
            int q = GameSettings.Quality;
            Terrain.heightmapPixelError = q == 0 ? 12f : (q == 1 ? 8f : 5f);
            Terrain.basemapDistance = q == 0 ? 150f : (q == 1 ? 300f : 500f);
        }

        static TerrainLayer MakeLayer(string photo, System.Func<Texture2D> fallback, float tile, float photoTile)
        {
            Texture2D diff = Resources.Load<Texture2D>("Realistic/Terrain/textures/" + photo + "_diff_2k");
            if (diff == null) return MakeLayer(fallback(), tile);
            TerrainLayer l = MakeLayer(diff, photoTile);
            Texture2D nor = Resources.Load<Texture2D>("Realistic/Terrain/textures/" + photo + "_nor_gl_1k");
            if (nor != null) { l.normalMapTexture = nor; l.normalScale = 1f; }
            l.smoothness = photo.Contains("sand") ? 0.12f : 0.04f;
            return l;
        }

        static TerrainLayer MakeLayer(Texture2D tex, float tile)
        {
            var l = new TerrainLayer();
            l.diffuseTexture = tex;
            l.tileSize = new Vector2(tile, tile);
            l.metallic = 0f;
            l.smoothness = 0.05f;
            return l;
        }

        void BuildBoundaries()
        {
            var root = new GameObject("Boundaries").transform;
            root.SetParent(transform, false);
            float e = Half - 8f;
            AddWall(root, "North", new Vector3(0f, 150f, e), new Vector3(MapSize, 320f, 10f));
            AddWall(root, "South", new Vector3(0f, 150f, -e), new Vector3(MapSize, 320f, 10f));
            AddWall(root, "East", new Vector3(e, 150f, 0f), new Vector3(10f, 320f, MapSize));
            AddWall(root, "West", new Vector3(-e, 150f, 0f), new Vector3(10f, 320f, MapSize));
        }

        static void AddWall(Transform parent, string name, Vector3 pos, Vector3 size)
        {
            var go = new GameObject("Boundary_" + name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.layer = Layers.Default;
            go.AddComponent<BoxCollider>().size = size;
        }
    }
}
