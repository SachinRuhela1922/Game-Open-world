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

    /// <summary>
    /// Generates an undulating 2 km x 2 km natural open world (zero buildings) with mountains,
    /// 6 small lakes, 2 flowing streams, dense road network with center dividers, traffic signals,
    /// speed breakers, aligned water bridges, and 4 bridge+underpass interchanges.
    /// </summary>
    public class WorldGenerator : MonoBehaviour
    {
        public static WorldGenerator Instance { get; private set; }

        public const float MapSize = 2048f;
        public const float Half = 1024f;
        public const float MaxHeight = 320f;
        public const int HeightRes = 513;
        public const int SplatRes = 256;
        public const float WaterLevel = 16f;
        public const float RoadSpacing = 4f;

        public const float CityGridStart = -260f;
        public const float CityGridSpacing = 65f;
        public const int CityGridCount = 8;
        public float CityHeight { get { return 23f; } }

        public static readonly Vector2 VillaPos = new Vector2(48f, -140f);
        public const float VillaHeight = 23f;

        public readonly List<Zone> Villages = new List<Zone>();
        public readonly List<Zone> Lakes = new List<Zone>();
        public readonly List<RoadPath> Streams = new List<RoadPath>();
        public readonly List<RoadPath> Roads = new List<RoadPath>();
        public readonly List<Rect> CityBlocks = new List<Rect>();
        public readonly List<Interchange> Interchanges = new List<Interchange>();
        public readonly List<Vector2> SignalIntersections = new List<Vector2>();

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

            progress(0.10f, "Shaping valleys, hills & mountains");
            yield return null;
            SetupLakesAndStreams();
            SetupInterchangesAndSignals();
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

            progress(0.69f, "Growing dense pine forest");
            yield return null;
            ForestBuilder.Build(this, transform, new System.Random(20241201));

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

            Streams.Clear();
            AddStream("North Stream", 12f,
                new Vector3(-170f, WaterLevel, 340f),
                new Vector3(0f, WaterLevel, 425f),
                new Vector3(170f, WaterLevel, 490f));
            AddStream("South Stream", 12f,
                new Vector3(-470f, WaterLevel, -170f),
                new Vector3(-420f, WaterLevel, -340f),
                new Vector3(-170f, WaterLevel, -490f));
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
            float n1 = Mathf.PerlinNoise(x * 0.0028f + 31.7f, z * 0.0028f + 12.3f);
            float n2 = Mathf.PerlinNoise(x * 0.0075f + 5.1f, z * 0.0075f + 77.7f);
            float n3 = Mathf.PerlinNoise(x * 0.022f + 91f, z * 0.022f + 3f);
            float h = 25f + (n1 - 0.5f) * 20f + (n2 - 0.5f) * 8f + (n3 - 0.5f) * 2f;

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
            for (int i = 0; i < SignalIntersections.Count; i++)
            {
                float d = Vector2.Distance(new Vector2(x, z), SignalIntersections[i]);
                if (d < 55f)
                {
                    float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(26f, 55f, d));
                    h = Mathf.Lerp(h, 23f, w);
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

            // Realistic interior mountains (placed between road quadrants)
            h += Mountain(x, z, -500f, 500f, 165f, 125f);
            h += Mountain(x, z, 500f, -500f, 165f, 135f);
            h += Mountain(x, z, -500f, -500f, 155f, 110f);
            h += Mountain(x, z, 500f, 500f, 160f, 120f);

            // Edge mountain range around perimeter
            float e = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            float m = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(780f, 1005f, e));
            if (m > 0f)
            {
                float ridge = 1f - Mathf.Abs(Mathf.PerlinNoise(x * 0.0048f + 200f, z * 0.0048f + 200f) * 2f - 1f);
                float r2 = Mathf.PerlinNoise(x * 0.014f + 50f, z * 0.014f + 60f);
                h += m * (95f + 135f * ridge + 22f * r2);
            }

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
                float minD = float.MaxValue;
                for (int i = 0; i < st.Points.Count; i += 2)
                {
                    float dx = x - st.Points[i].x, dz = z - st.Points[i].z;
                    float d2 = dx * dx + dz * dz;
                    if (d2 < minD) minD = d2;
                }
                float dist = Mathf.Sqrt(minD);
                if (dist < st.HalfWidth + 14f)
                {
                    float w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(st.HalfWidth * 0.5f, st.HalfWidth + 14f, dist));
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

        public bool IsInDowntownPlaza(float x, float z, float margin)
        {
            return x >= 18f - margin && x <= 322f + margin && z >= 20f - margin && z <= 320f + margin;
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
            return outerT || cityT || forestT;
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
            AddLineRoad("Outer Ring North", 16f, 2, P(-640f, 640f), P(640f, 640f));
            AddLineRoad("Outer Ring South", 16f, 2, P(-640f, -640f), P(640f, -640f));
            AddLineRoad("Outer Ring West", 16f, 2, P(-640f, -640f), P(-640f, 640f));
            AddLineRoad("Outer Ring East", 16f, 2, P(640f, -640f), P(640f, 640f));

            AddLineRoad("North-South Expressway", 15f, 2, P(0f, -640f), P(0f, 640f));
            AddLineRoad("East-West Expressway", 15f, 2, P(-640f, 0f), P(640f, 0f));

            AddLineRoad("West Avenue", 11f, 1, P(-340f, -640f), P(-340f, 640f));
            AddLineRoad("East Avenue", 11f, 1, P(340f, -640f), P(340f, 640f));
            AddLineRoad("North Avenue", 11f, 1, P(-640f, 340f), P(640f, 340f));
            AddLineRoad("South Avenue", 11f, 1, P(-640f, -340f), P(640f, -340f));

            AddLineRoad("Downtown Boulevard", 12f, 1, P(0f, 170f), P(340f, 170f));
            AddLineRoad("Skyline Avenue", 12f, 1, P(170f, 0f), P(170f, 340f));

            // Connected scenic winding roads inside the dedicated Western Pine Forest
            AddCurvedRoad("Pine Ridge Road", 11f, 1,
                P(-340f, 95f), P(-425f, 130f), P(-510f, 195f), P(-555f, 290f), P(-485f, 385f), P(-400f, 465f), P(-340f, 525f));
            AddCurvedRoad("Timber Spur Road", 10f, 1,
                P(-510f, 195f), P(-580f, 200f), P(-640f, 210f));
            AddCurvedRoad("Deep Woods Trail", 10f, 1,
                P(-340f, 185f), P(-250f, 195f), P(-185f, 135f), P(-150f, 55f), P(-150f, 0f));

            RoadIndex = new RoadIndex();
            foreach (RoadPath r in Roads) RoadIndex.Add(r);
        }

        static Vector3 P(float x, float z) { return new Vector3(x, 0f, z); }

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

                // Keep Signal intersections and Villa road frontage flat at 23f
                for (int k = 0; k < SignalIntersections.Count; k++)
                {
                    float d = Vector2.Distance(new Vector2(p.x, p.z), SignalIntersections[k]);
                    if (d < 28f) { y = 23f; lockPt = true; }
                }
                if (Mathf.Abs(p.x) < 12f && Mathf.Abs(p.z - VillaPos.y) < 28f)
                {
                    y = VillaHeight;
                    lockPt = true;
                }

                h[i] = y;
                locked[i] = lockPt;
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

            var layers = new TerrainLayer[4];
            layers[0] = MakeLayer(TextureFactory.Grass(), 12f);
            layers[1] = MakeLayer(TextureFactory.Meadow(), 16f);
            layers[2] = MakeLayer(TextureFactory.Soil(), 10f);
            layers[3] = MakeLayer(TextureFactory.Rock(), 18f);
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
                    float rock = Mathf.Clamp01(Mathf.Max(
                        Mathf.InverseLerp(24f, 42f, slope),
                        Mathf.InverseLerp(62f, 115f, h)));
                    float soil = (1f - rock) * SoilWeight(wx, wz);
                    if (h < WaterLevel + 1.2f) soil = Mathf.Max(soil, (1f - rock) * 0.75f);
                    float green = Mathf.Max(0f, 1f - rock - soil);
                    float m = Mathf.Clamp01((Mathf.PerlinNoise(wx * 0.008f + 300f, wz * 0.008f + 700f) - 0.45f) * 2.5f);
                    splat[y, x, 0] = green * (1f - m);
                    splat[y, x, 1] = green * m;
                    splat[y, x, 2] = soil;
                    splat[y, x, 3] = rock;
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
            for (int s = 0; s < Streams.Count; s++)
            {
                RoadPath st = Streams[s];
                float hw = st.HalfWidth + 6f;
                for (int i = 0; i < st.Points.Count - 1; i++)
                {
                    Vector3 a = st.Points[i], b = st.Points[i + 1];
                    Vector3 fwd = (b - a);
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 1e-4f) continue;
                    fwd.Normalize();
                    Vector3 right = new Vector3(fwd.z, 0f, -fwd.x) * hw;
                    mb.AddQuad(0,
                        new Vector3(a.x - right.x, WaterLevel, a.z - right.z),
                        new Vector3(b.x - right.x, WaterLevel, b.z - right.z),
                        new Vector3(b.x + right.x, WaterLevel, b.z + right.z),
                        new Vector3(a.x + right.x, WaterLevel, a.z + right.z));
                }
            }
            mb.ToGameObject("FlowingLakesAndStreams", transform, new[] { waterMat }, false);
        }

        public void ApplyTerrainQuality()
        {
            if (Terrain == null) return;
            int q = GameSettings.Quality;
            Terrain.heightmapPixelError = q == 0 ? 12f : (q == 1 ? 8f : 5f);
            Terrain.basemapDistance = q == 0 ? 150f : (q == 1 ? 300f : 500f);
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
