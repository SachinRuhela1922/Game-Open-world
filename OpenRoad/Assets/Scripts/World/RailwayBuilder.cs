using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// The Oldharbor Metro: an elevated loop just inside the Grand Ring (a rounded square, ~11.6 km),
    /// on a concrete viaduct that keeps 8 m above the ground and bridges valleys and rivers at an
    /// even grade. Four stations, one where each pass highway leaves for its city. A four-car train
    /// runs round it and stops at every station; walk up to a station entrance and press E to ride.
    /// </summary>
    public static class RailwayBuilder
    {
        public class Station
        {
            public string Name;
            public float S;            // distance along the line of the platform centre
            public Vector3 Platform;   // platform centre (deck height)
            public Vector3 Entrance;   // ground-level entrance (where the player boards / alights)
            public Quaternion Facing;  // looking away from the line at the entrance
        }

        public static Vector3[] Path;     // centre line at rail-top height, closed, 5 m apart
        public static float[] Dist;
        public static float Length;
        public static readonly List<Station> Stations = new List<Station>();
        const float Step = 5f;

        public static void Build(WorldGenerator w, Transform parent)
        {
            BuildPath(w);
            var root = new GameObject("OldharborMetro").transform;
            root.SetParent(parent, false);
            var props = new GameObject("Props").transform;
            props.SetParent(root, false);
            var batches = new Dictionary<long, KitBatch>();
            System.Func<Vector3, KitBatch> at = p =>
            {
                long key = ((long)Mathf.FloorToInt(p.x / 256f) << 32) ^ (uint)Mathf.FloorToInt(p.z / 256f);
                KitBatch kb;
                if (!batches.TryGetValue(key, out kb)) batches[key] = kb = new KitBatch("Metro_" + batches.Count, root);
                return kb;
            };

            Material deck = MaterialLibrary.Lit("Rail_Deck", new Color(0.72f, 0.71f, 0.69f), TextureFactory.Concrete(), 0.15f, 0f);
            Material ballast = MaterialLibrary.Lit("Rail_Ballast", new Color(0.38f, 0.35f, 0.32f), TextureFactory.Gravel(), 0.05f, 0f);
            Material rail = MaterialLibrary.Lit("Rail_Steel", new Color(0.5f, 0.47f, 0.44f), null, 0.75f, 0.85f);
            Material sleeper = MaterialLibrary.Lit("Rail_Sleeper", new Color(0.55f, 0.53f, 0.5f), null, 0.1f, 0f);
            Material mast = BuildingKit.Steel;

            int n = Path.Length;
            for (int i = 0; i < n; i += 2)
            {
                Vector3 a = Path[i], c = Path[(i + 2) % n];
                Vector3 mid = (a + c) * 0.5f;
                Vector3 d = c - a;
                float len = new Vector2(d.x, d.z).magnitude;
                Quaternion q = Quaternion.LookRotation(d.normalized, Vector3.up);
                KitBatch b = at(mid);
                float top = mid.y - 0.25f;  // rail top sits 0.25 m above the deck surface
                b.Box(deck, new Vector3(mid.x, top - 0.75f, mid.z), new Vector3(7.4f, 1.5f, len + 0.3f), q, 4f, true);
                b.Box(ballast, new Vector3(mid.x, top - 0.05f, mid.z), new Vector3(3.4f, 0.2f, len + 0.3f), q, 3f);
                Vector3 right = q * Vector3.right;
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Box(rail, mid + right * (s * 0.72f) + Vector3.up * -0.1f, new Vector3(0.12f, 0.16f, len + 0.3f), q, 1f);
                    b.Box(deck, mid + right * (s * 3.5f) + Vector3.up * 0.25f, new Vector3(0.35f, 1.1f, len + 0.3f), q, 2f);
                }
                for (int k = 0; k < 3; k++)
                    b.Box(sleeper, Vector3.Lerp(a, c, (k + 0.5f) / 3f) + Vector3.up * -0.2f, new Vector3(2.4f, 0.12f, 0.3f), q, 1f);

                // piers every 30 m (not on roads), masts for the overhead line every 50 m
                if (i % 6 == 0)
                {
                    float g = w.SampleHeight(mid.x, mid.z);
                    bool onRoad = w.RoadIndex != null && w.RoadIndex.EdgeDistance(mid.x, mid.z, 12f) < 3f;
                    float hgt = top - 1.5f - g + 0.5f;
                    if (!onRoad && hgt > 0.8f)
                    {
                        Vector3 pc = new Vector3(mid.x, g - 0.5f + hgt * 0.5f, mid.z);
                        b.Solid(deck, pc, new Vector3(2.4f, hgt, 2.4f), q, 3f);
                        b.Box(deck, new Vector3(mid.x, top - 1.9f, mid.z), new Vector3(5.5f, 0.8f, 2.8f), q, 2f, true);
                    }
                }
                if (i % 10 == 0)
                {
                    Vector3 mp = mid + right * 3.0f;
                    b.Box(mast, new Vector3(mp.x, top + 2.6f, mp.z), new Vector3(0.22f, 5.6f, 0.22f), q, 1f);
                    b.Box(mast, new Vector3(mid.x, top + 5.3f, mid.z) + right * 1.6f, new Vector3(3.4f, 0.14f, 0.14f), q, 1f);
                }
                b.Box(rail, new Vector3(mid.x, top + 5.05f, mid.z), new Vector3(0.05f, 0.05f, len + 0.3f), q, 1f);
            }

            // stations: platform on the outer side, canopy, stair tower down to a street-level entrance
            Stations.Clear();
            string[] names = { "Ironvale Gate", "Viceholow Gate", "Redstone Gate", "Pinecrest Gate" };
            Vector2[] spots = { new Vector2(300f, WorldLayout.RailHalf), new Vector2(WorldLayout.RailHalf, -300f), new Vector2(-300f, -WorldLayout.RailHalf), new Vector2(-WorldLayout.RailHalf, 300f) };
            Material glass = MaterialLibrary.Emissive("Rail_StationGlass", new Color(0.2f, 0.3f, 0.36f), new Color(0.8f, 0.75f, 0.6f), null, null, true, 0.9f);
            Material canopy = BuildingKit.Painted(new Color(0.85f, 0.18f, 0.12f));
            for (int k = 0; k < 4; k++)
            {
                float sp = NearestS(new Vector3(spots[k].x, 0f, spots[k].y));
                Vector3 c, f;
                Sample(sp, out c, out f);
                Vector3 outward = new Vector3(c.x, 0f, c.z).normalized;
                if (Mathf.Abs(f.x) > Mathf.Abs(f.z)) outward = new Vector3(0f, 0f, Mathf.Sign(c.z));
                else outward = new Vector3(Mathf.Sign(c.x), 0f, 0f);
                Quaternion q = Quaternion.LookRotation(new Vector3(f.x, 0f, f.z).normalized, Vector3.up);
                KitBatch b = at(c);
                float top = c.y - 0.25f;
                Vector3 pc = c + outward * 6.2f;
                b.Solid(deck, new Vector3(pc.x, top - 0.25f, pc.z), new Vector3(5f, 1.3f, 74f), q, 3f, true);
                b.Box(BuildingKit.Yellow, new Vector3(pc.x, top + 0.42f, pc.z) - outward * 2.3f, new Vector3(0.4f, 0.02f, 74f), q, 1f);
                for (float z = -33f; z <= 33f; z += 11f)
                    b.Box(mast, pc + q * new Vector3(0f, 0f, z) + Vector3.up * (top + 2.2f - c.y) + outward * 1.6f, new Vector3(0.25f, 3.6f, 0.25f), q, 1f);
                b.Box(canopy, new Vector3(pc.x, top + 4.1f, pc.z) - outward * 0.5f, new Vector3(6.5f, 0.3f, 72f), q, 3f, true);
                b.Box(glass, new Vector3(pc.x, top + 1.6f, pc.z) + outward * 2.45f, new Vector3(0.1f, 2.6f, 72f), q, 3f);
                // stair / lift tower down to the street
                Vector3 tc = pc + outward * 7f;
                float g = w.SampleHeight(tc.x, tc.z);
                float th = top + 4.4f - g;
                b.Solid(BuildingKit.Concrete, new Vector3(tc.x, g + th * 0.5f, tc.z), new Vector3(8f, th, 10f), q, 4f);
                b.Box(glass, new Vector3(tc.x, g + th * 0.5f, tc.z) + outward * 4.02f, new Vector3(7f, th - 1f, 0.1f), Quaternion.LookRotation(outward), 3f);
                b.Box(canopy, new Vector3(tc.x, top + 4.6f, tc.z), new Vector3(8.6f, 0.4f, 10.6f), q, 2f, true);
                Vector3 ent = tc + outward * 7.5f;
                ent.y = w.SampleHeight(ent.x, ent.z);
                b.Box(BuildingKit.Sidewalk, ent + Vector3.up * 0.05f, new Vector3(14f, 0.12f, 9f), Quaternion.LookRotation(outward), 3f);
                BuildingKit.Sign(props, "M  " + names[k].ToUpperInvariant(), new Vector3(tc.x, g + 4.2f, tc.z) + outward * 4.15f, Quaternion.LookRotation(outward), 1.1f, new Color(1f, 0.85f, 0.3f));
                BuildingKit.Sign(props, names[k].ToUpperInvariant(), new Vector3(pc.x, top + 3.3f, pc.z) - outward * 2.1f, Quaternion.LookRotation(-outward), 0.8f, Color.white);
                Stations.Add(new Station { Name = names[k], S = sp, Platform = pc, Entrance = ent, Facing = Quaternion.LookRotation(outward) });
                w.Landmarks.Add(new MapLandmark { Name = names[k] + " Station", Pos = new Vector2(ent.x, ent.z), Kind = 4 });
            }
            Stations.Sort((x, y) => x.S.CompareTo(y.S));

            foreach (KitBatch b in batches.Values) b.Flush();

            var train = new GameObject("MetroTrain");
            train.transform.SetParent(root, false);
            train.AddComponent<MetroTrain>().Init(root);
            Debug.Log("[Open World Driver] Oldharbor Metro: " + (Length / 1000f).ToString("0.0") + " km loop, " + Stations.Count + " stations.");
        }

        static void BuildPath(WorldGenerator w)
        {
            float H = WorldLayout.RailHalf, R = WorldLayout.RailCorner, S = H - R;
            var pts = new List<Vector3>();
            System.Action<Vector2, Vector2> line = (a, b) =>
            {
                int steps = Mathf.CeilToInt((b - a).magnitude / Step);
                for (int i = 0; i < steps; i++) { Vector2 p = Vector2.Lerp(a, b, i / (float)steps); pts.Add(new Vector3(p.x, 0f, p.y)); }
            };
            System.Action<Vector2, float> arc = (c, a0) =>
            {
                int steps = Mathf.CeilToInt(R * Mathf.PI * 0.5f / Step);
                for (int i = 0; i < steps; i++)
                {
                    float a = (a0 + 90f * i / steps) * Mathf.Deg2Rad;
                    pts.Add(new Vector3(c.x + Mathf.Cos(a) * R, 0f, c.y + Mathf.Sin(a) * R));
                }
            };
            line(new Vector2(H, -S), new Vector2(H, S)); arc(new Vector2(S, S), 0f);
            line(new Vector2(S, H), new Vector2(-S, H)); arc(new Vector2(-S, S), 90f);
            line(new Vector2(-H, S), new Vector2(-H, -S)); arc(new Vector2(-S, -S), 180f);
            line(new Vector2(-S, -H), new Vector2(S, -H)); arc(new Vector2(S, -S), 270f);

            int n = pts.Count;
            // ground under the line (water counts as its level), the highest within +-45 m, plus clearance
            var ground = new float[n];
            for (int i = 0; i < n; i++)
            {
                Vector3 p = pts[i];
                float g = Mathf.Max(w.SampleHeight(p.x, p.z), WorldGenerator.WaterLevel + 2f);
                Vector3 f = pts[(i + 1) % n] - p;
                Vector3 side = new Vector3(f.z, 0f, -f.x).normalized * 5f;
                g = Mathf.Max(g, Mathf.Max(w.SampleHeight(p.x + side.x, p.z + side.z), w.SampleHeight(p.x - side.x, p.z - side.z)));
                ground[i] = g;
            }
            var h = new float[n];
            const int win = 9;
            for (int i = 0; i < n; i++)
            {
                float m = 0f;
                for (int k = -win; k <= win; k++) m = Mathf.Max(m, ground[(i + k + n) % n]);
                h[i] = m + 8.5f;
            }
            // even grade (max 2.5 %) by only lifting, then a gentle smoothing that never dips below the minimum
            var min = (float[])h.Clone();
            for (int pass = 0; pass < 40; pass++)
            {
                float g = 0.025f * Step;
                for (int i = 1; i < n * 2; i++) h[i % n] = Mathf.Max(h[i % n], h[(i - 1) % n] - g);
                for (int i = n * 2; i > 0; i--) h[i % n] = Mathf.Max(h[i % n], h[(i + 1) % n] - g);
                var sm = new float[n];
                for (int i = 0; i < n; i++) sm[i] = Mathf.Max(min[i], (h[(i - 1 + n) % n] + h[i] * 2f + h[(i + 1) % n]) * 0.25f);
                h = sm;
            }
            Path = new Vector3[n];
            for (int i = 0; i < n; i++) Path[i] = new Vector3(pts[i].x, h[i] + 0.25f, pts[i].z);
            Dist = new float[n + 1];
            for (int i = 1; i <= n; i++) Dist[i] = Dist[i - 1] + Vector3.Distance(Path[i - 1], Path[i % n]);
            Length = Dist[n];
        }

        public static void Sample(float s, out Vector3 pos, out Vector3 fwd)
        {
            s = Mathf.Repeat(s, Length);
            int lo = 0, hi = Path.Length - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) >> 1;
                if (Dist[mid] <= s) lo = mid; else hi = mid - 1;
            }
            Vector3 a = Path[lo], b = Path[(lo + 1) % Path.Length];
            float t = (s - Dist[lo]) / Mathf.Max(0.001f, Dist[lo + 1] - Dist[lo]);
            pos = Vector3.Lerp(a, b, t);
            fwd = (b - a).normalized;
        }

        static float NearestS(Vector3 p)
        {
            int best = 0;
            float bd = float.MaxValue;
            for (int i = 0; i < Path.Length; i++)
            {
                float dx = Path[i].x - p.x, dz = Path[i].z - p.z;
                float d = dx * dx + dz * dz;
                if (d < bd) { bd = d; best = i; }
            }
            return Dist[best];
        }
    }

    /// <summary>The metro train: four cars following the line, stopping 18 s at each station.</summary>
    public class MetroTrain : Rideable
    {
        const int Cars = 4;
        const float CarLen = 19.6f, Gap = 1.4f, Vmax = 24f, Acc = 1.1f, Dec = 1.3f, Dwell = 18f;
        readonly Transform[] cars = new Transform[Cars];
        Transform seat;
        float s, v, dwell;
        int next;   // index of the next station
        int atStation = -1;

        public void Init(Transform root)
        {
            for (int i = 0; i < Cars; i++)
            {
                GameObject car = VehicleModels.MetroCar(root, "MetroCar_" + i, i == 0, i == Cars - 1);
                cars[i] = car.transform;
            }
            seat = new GameObject("Seat").transform;
            seat.SetParent(cars[0], false);
            seat.localPosition = new Vector3(0f, 1.1f, 6f);
            // start waiting at the first station
            next = 0;
            s = StopS(0);
            dwell = 6f;
            atStation = 0;
            Place();
        }

        float StopS(int k)
        {
            // the train's middle lines up with the platform's middle
            return RailwayBuilder.Stations[k].S + (Cars * (CarLen + Gap)) * 0.5f - CarLen * 0.5f;
        }

        public static float TestThrottle;
        public override string Title { get { return "metro"; } }
        public override Transform Seat { get { return seat; } }
        public override float SpeedMs { get { return v; } }
        public override bool HidePlayer { get { return true; } }
        public override float CamScale { get { return 3.6f; } }
        public override float CamLift { get { return 4f; } }

        int StationNear(Vector3 p, float radius)
        {
            for (int k = 0; k < RailwayBuilder.Stations.Count; k++)
                if (Vector3.Distance(RailwayBuilder.Stations[k].Entrance, p) < radius) return k;
            return -1;
        }

        public override bool CanBoardFrom(Vector3 p) { return StationNear(p, 14f) >= 0; }
        public override bool ReadyToBoard(Vector3 p) { int k = StationNear(p, 14f); return k >= 0 && k == atStation && dwell > 1.5f; }
        public override string BoardPrompt { get { return "Press  E  to take the metro"; } }

        public override string RidePrompt
        {
            get
            {
                if (atStation >= 0 && dwell > 0f) return RailwayBuilder.Stations[atStation].Name + " - press  E  to get off,  W  to drive on";
                int k = NextAhead();
                float d = Mathf.Repeat(StopS(k) - s, RailwayBuilder.Length);
                return "You drive: W power, S brake - " + RailwayBuilder.Stations[k].Name + " in " + Mathf.RoundToInt(d) + " m";
            }
        }

        /// <summary>The station whose stopping point is next ahead of the train.</summary>
        int NextAhead()
        {
            int best = 0;
            float bd = float.MaxValue;
            for (int k = 0; k < RailwayBuilder.Stations.Count; k++)
            {
                float d = Mathf.Repeat(StopS(k) - s - 1f, RailwayBuilder.Length);
                if (d < bd) { bd = d; best = k; }
            }
            return best;
        }

        /// <summary>The player at the controls: W power, S brake (Space too); stopping by a platform opens the doors.</summary>
        void DriveManual(float dt)
        {
            float thr = 0f;
            if (!PauseMenu.IsPaused)
            {
                if (GameInput.Held(KeyCode.W) || GameInput.Held(KeyCode.UpArrow)) thr += 1f;
                if (GameInput.Held(KeyCode.S) || GameInput.Held(KeyCode.DownArrow) || GameInput.Held(KeyCode.Space)) thr -= 1f;
                thr += (Mathf.Abs(GameInput.TouchVertical) > 0.2f ? GameInput.TouchVertical : 0f) + TestThrottle;
            }
            if (thr > 0.05f) v += Acc * 1.3f * thr * dt;
            else if (thr < -0.05f) v -= Dec * 2.2f * -thr * dt;
            else v -= 0.12f * dt;
            v = Mathf.Clamp(v, 0f, Vmax * 1.25f);
            s = Mathf.Repeat(s + v * dt, RailwayBuilder.Length);

            // stopped beside a platform: doors open (E gets off)
            atStation = -1;
            if (v < 0.6f)
                for (int k = 0; k < RailwayBuilder.Stations.Count; k++)
                {
                    float d = Mathf.Repeat(StopS(k) - s + RailwayBuilder.Length * 0.5f, RailwayBuilder.Length) - RailwayBuilder.Length * 0.5f;
                    if (Mathf.Abs(d) < 30f) { atStation = k; break; }
                }
            dwell = atStation >= 0 ? 5f : 0f;
            next = NextAhead();
            Place();
        }

        public override void OnLeave()
        {
            // back on autopilot: wait a moment at this platform, then carry on round the loop
            if (atStation >= 0) { dwell = 5f; next = (atStation + 1) % RailwayBuilder.Stations.Count; }
            else next = NextAhead();
        }

        public override bool TryLeave(out Vector3 pos, out Quaternion rot, out string reason)
        {
            pos = Vector3.zero; rot = Quaternion.identity; reason = "";
            if (atStation < 0 || dwell <= 0f)
            {
                reason = "Wait for the next station (" + RailwayBuilder.Stations[next].Name + ")";
                return false;
            }
            RailwayBuilder.Station st = RailwayBuilder.Stations[atStation];
            pos = st.Entrance + Vector3.up * 0.3f;
            rot = st.Facing;
            return true;
        }

        void Update()
        {
            if (RailwayBuilder.Path == null || RailwayBuilder.Stations.Count == 0) return;
            float dt = Time.deltaTime;
            if (Aboard) { DriveManual(dt); return; }
            if (dwell > 0f)
            {
                dwell -= dt;
                if (dwell <= 0f) { next = (atStation + 1) % RailwayBuilder.Stations.Count; atStation = -1; }
                Place();
                return;
            }
            float target = StopS(next);
            float ahead = Mathf.Repeat(target - s, RailwayBuilder.Length);
            float brake = v * v / (2f * Dec) + 2f;
            float want = ahead <= brake ? Mathf.Sqrt(Mathf.Max(0f, 2f * Dec * Mathf.Max(0f, ahead - 0.5f))) : Vmax;
            v = Mathf.MoveTowards(v, Mathf.Min(want, Vmax), (want < v ? Dec * 1.6f : Acc) * dt);
            float step = v * dt;
            if (ahead < 0.6f || step >= ahead)
            {
                s = target; v = 0f; atStation = next; dwell = Dwell;
            }
            else s += step;
            Place();
        }

        void Place()
        {
            for (int i = 0; i < Cars; i++)
            {
                float c = s - i * (CarLen + Gap);
                Vector3 front, rear, f;
                RailwayBuilder.Sample(c + CarLen * 0.5f - 3f, out front, out f);
                RailwayBuilder.Sample(c - CarLen * 0.5f + 3f, out rear, out f);
                Vector3 dir = front - rear;
                if (dir.sqrMagnitude < 1e-4f) continue;
                cars[i].SetPositionAndRotation((front + rear) * 0.5f, Quaternion.LookRotation(dir.normalized, Vector3.up));
            }
            transform.SetPositionAndRotation(cars[0].position, cars[0].rotation);
        }
    }
}
