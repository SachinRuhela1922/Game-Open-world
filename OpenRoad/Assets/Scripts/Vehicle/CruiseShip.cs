using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// A cruise liner sailing round the island a few hundred metres offshore, calling at Viceholow's
    /// long pier and Ironvale's container quay. Wait at a terminal and press E to board (a tender
    /// takes you out); aboard, hold W for full steam ahead; E steps off at the next call.
    /// </summary>
    public class CruiseShip : Rideable
    {
        public static CruiseShip Instance { get; private set; }
        static readonly ModelSpec Spec = new ModelSpec("Vehicles/Rides/cruise_ship", Fit.Length, 200f) { Yaw = 180f, Cull = 0.002f };

        class Stop
        {
            public string Name;
            public Vector3 Shore;      // where passengers wait / are set down
            public float At;           // distance along the route
        }

        readonly List<Vector3> route = new List<Vector3>();
        float[] dist;
        float length, s, speed, dwell;
        readonly List<Stop> stops = new List<Stop>();
        int atStop = -1, nextStop;
        Transform deck;
        float height = 40f;

        const float Cruise = 13f, FullSteam = 70f, DwellTime = 45f, Offshore = 320f;

        public static CruiseShip Spawn(WorldGenerator w, Transform parent)
        {
            if (!OuterCities.HasCruisePier && !OuterCities.HasCruiseQuay) return null;
            var go = new GameObject("CruiseShip");
            go.transform.SetParent(parent, false);
            var c = go.AddComponent<CruiseShip>();
            if (!c.BuildRoute()) { Destroy(go); return null; }
            GameObject model = RealisticAssets.Spawn(Spec, go.transform, Vector3.zero, Quaternion.identity);
            Bounds b;
            if (model != null)
            {
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                LODGroup lod = model.GetComponent<LODGroup>();
                if (lod != null) Destroy(lod);
                if (RealisticAssets.TryGetBounds(Spec, out b)) c.height = b.size.y;
                model.transform.localPosition = new Vector3(0f, -c.height * 0.2f, 0f);
            }
            else
            {
                GameObject hull = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(hull.GetComponent<Collider>());
                hull.transform.SetParent(go.transform, false);
                hull.transform.localPosition = new Vector3(0f, 8f, 0f);
                hull.transform.localScale = new Vector3(28f, 22f, 200f);
                hull.GetComponent<Renderer>().sharedMaterial = BuildingKit.White;
                c.height = 30f;
            }
            c.deck = new GameObject("Deck").transform;
            c.deck.SetParent(go.transform, false);
            c.deck.localPosition = new Vector3(0f, c.height * 0.62f, -55f);
            if (OuterCities.HasCruisePier) c.AddStop("Viceholow Pier", OuterCities.CruisePier);
            if (OuterCities.HasCruiseQuay) c.AddStop("Ironvale Quay", OuterCities.CruiseQuay);
            c.stops.Sort((a, d) => a.At.CompareTo(d.At));
            foreach (Stop st in c.stops) w.Landmarks.Add(new MapLandmark { Name = "Cruise - " + st.Name, Pos = new Vector2(st.Shore.x, st.Shore.z), Kind = 4 });
            // Start at a call, boarding
            c.s = c.stops.Count > 0 ? c.stops[0].At : 0f;
            c.atStop = c.stops.Count > 0 ? 0 : -1;
            c.dwell = DwellTime;
            c.nextStop = c.stops.Count > 1 ? 1 : 0;
            c.Place();
            Instance = c;
            Debug.Log("[Open World Driver] Cruise ship: route " + Mathf.RoundToInt(c.length) + " m, " + c.stops.Count + " calls.");
            return c;
        }

        /// <summary>A loop round the island, Offshore metres out from the coast.</summary>
        bool BuildRoute()
        {
            const int N = 240;
            var radii = new float[N];
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                float r = WorldGenerator.Half - 150f;
                // walk in from the edge of the map until land is near
                for (float t = WorldGenerator.Half - 150f; t > 900f; t -= 20f)
                {
                    Vector2 p = dir * t;
                    if (WorldLayout.CoastDistance(p.x, p.y) > -Offshore) { r = t + 20f; break; }
                }
                radii[i] = Mathf.Min(r, WorldGenerator.Half - 150f);
            }
            // smooth (keep the larger radius so the ship stays off the headlands)
            for (int pass = 0; pass < 3; pass++)
            {
                var sm = new float[N];
                for (int i = 0; i < N; i++)
                    sm[i] = Mathf.Max(radii[i], (radii[(i + N - 1) % N] + radii[i] * 2f + radii[(i + 1) % N]) * 0.25f);
                radii = sm;
            }
            for (int i = 0; i < N; i++)
            {
                float a = i * Mathf.PI * 2f / N;
                route.Add(new Vector3(Mathf.Cos(a) * radii[i], WorldGenerator.WaterLevel, Mathf.Sin(a) * radii[i]));
            }
            dist = new float[N + 1];
            for (int i = 1; i <= N; i++) dist[i] = dist[i - 1] + Vector3.Distance(route[i - 1], route[i % N]);
            length = dist[N];
            return length > 1000f;
        }

        void AddStop(string name, Vector3 shore)
        {
            // the nearest route point
            float best = float.MaxValue, at = 0f;
            for (int i = 0; i < route.Count; i++)
            {
                float d = (route[i] - shore).sqrMagnitude;
                if (d < best) { best = d; at = dist[i]; }
            }
            stops.Add(new Stop { Name = name, Shore = shore, At = at });
        }

        void Sample(float d, out Vector3 p, out Vector3 f)
        {
            d = Mathf.Repeat(d, length);
            int n = route.Count;
            int i = 0;
            while (i < n - 1 && dist[i + 1] < d) i++;
            float seg = dist[i + 1] - dist[i];
            float t = seg > 0.01f ? (d - dist[i]) / seg : 0f;
            Vector3 a = route[i], b = route[(i + 1) % n];
            p = Vector3.Lerp(a, b, t);
            f = (b - a).normalized;
        }

        void Place()
        {
            Vector3 p, f;
            Sample(s, out p, out f);
            Vector3 f2;
            Vector3 ahead;
            Sample(s + 60f, out ahead, out f2);
            Vector3 heading = (ahead - p);
            heading.y = 0f;
            float bob = Mathf.Sin(Time.time * 0.4f) * 0.25f;
            transform.SetPositionAndRotation(new Vector3(p.x, WorldGenerator.WaterLevel + bob, p.z),
                Quaternion.LookRotation(heading.sqrMagnitude > 0.01f ? heading.normalized : f, Vector3.up) * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 0.3f) * 0.6f));
        }

        public override string Title { get { return "cruise ship"; } }
        public override Transform Seat { get { return deck; } }
        public override float SpeedMs { get { return speed; } }
        public override float CamScale { get { return 14f; } }
        public override float CamLift { get { return 16f; } }
        public override string BoardPrompt { get { return "Press  E  to board the cruise ship"; } }
        public override string RidePrompt
        {
            get
            {
                if (atStop >= 0) return "Docked at " + stops[atStop].Name + " - E to go ashore";
                return "Next call: " + (stops.Count > 0 ? stops[nextStop].Name : "-") + "   (hold W for full steam)";
            }
        }

        public override bool CanBoardFrom(Vector3 p)
        {
            foreach (Stop st in stops)
                if (Vector3.Distance(p, st.Shore) < 22f) return true;
            return false;
        }

        public override bool ReadyToBoard(Vector3 p)
        {
            return atStop >= 0 && Vector3.Distance(p, stops[atStop].Shore) < 22f;
        }

        public override bool TryLeave(out Vector3 at, out Quaternion rot, out string reason)
        {
            reason = "";
            at = Vector3.zero;
            rot = Quaternion.identity;
            if (atStop < 0) { reason = "Wait until the ship docks"; return false; }
            Stop st = stops[atStop];
            at = st.Shore + Vector3.up * 0.3f;
            Vector3 toSea = transform.position - st.Shore;
            toSea.y = 0f;
            rot = Quaternion.LookRotation(toSea.sqrMagnitude > 0.1f ? -toSea.normalized : Vector3.forward);
            return true;
        }

        public override void OnBoard() { if (HUD.Instance != null) HUD.Instance.ShowMessage("Welcome aboard!  A tender took you out to the ship.", 3f); }

        void Update()
        {
            if (length <= 0f || PauseMenu.IsPaused) return;
            float dt = Time.deltaTime;
            if (atStop >= 0)
            {
                speed = 0f;
                dwell -= dt;
                if (dwell <= 0f)
                {
                    atStop = -1;
                    if (Aboard && HUD.Instance != null) HUD.Instance.ShowMessage("All aboard - leaving port", 2f);
                }
            }
            else
            {
                bool rush = Aboard && GameInput.Held(KeyCode.W);
                Stop next = stops.Count > 0 ? stops[nextStop] : null;
                float toNext = next != null ? Mathf.Repeat(next.At - s, length) : float.MaxValue;
                float want = rush ? FullSteam : Cruise;
                want = Mathf.Min(want, Mathf.Max(2f, toNext * 0.12f));   // slow into port
                speed = Mathf.MoveTowards(speed, want, (rush ? 6f : 1.5f) * dt);
                float step = speed * dt;
                if (next != null && step >= toNext)
                {
                    s = next.At;
                    atStop = nextStop;
                    nextStop = (nextStop + 1) % stops.Count;
                    dwell = DwellTime;
                    if (Aboard && HUD.Instance != null) HUD.Instance.ShowMessage("Arrived at " + stops[atStop].Name, 2.5f);
                }
                else s = Mathf.Repeat(s + step, length);
            }
            Place();
        }

        public bool Docked { get { return atStop >= 0; } }
        public static float TestJump;
        public void DebugJumpTo(int stop) { if (stop >= 0 && stop < stops.Count) { s = stops[stop].At; atStop = stop; dwell = DwellTime; nextStop = (stop + 1) % stops.Count; Place(); } }
    }
}
