using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// GPS: click the world map (M) to drop a waypoint; the shortest way along the roads is found
    /// with A* over a graph sampled from every road (nodes ~12 m apart, joined where roads meet at the
    /// same height, so overpasses are not junctions) and drawn as a purple line on the minimap and map.
    /// Right-click (or clicking the waypoint again) clears it.
    /// </summary>
    public class GpsRoute : MonoBehaviour
    {
        public static GpsRoute Instance { get; private set; }

        static readonly Color RouteColor = new Color(0.78f, 0.36f, 1f, 0.95f);
        const float NodeStep = 12f;
        const float JoinRadius = 13f;

        WorldGenerator world;
        RectTransform mini, full;
        float miniPpm, miniRadiusPx, fullSize;

        Vector3[] nodes;
        int[] nodeRoad;
        List<int>[] adj;
        List<float>[] cost;

        bool hasWaypoint;
        Vector2 waypoint;
        readonly List<Vector3> route = new List<Vector3>();
        float recalcTimer;

        readonly List<RectTransform> miniSegs = new List<RectTransform>();
        readonly List<RectTransform> fullSegs = new List<RectTransform>();
        RectTransform miniTarget, fullTarget;

        public bool HasWaypoint { get { return hasWaypoint; } }
        public Vector2 Waypoint { get { return waypoint; } }
        public float RouteMeters { get; private set; }
        public int NodeCount { get { return nodes != null ? nodes.Length : 0; } }

        public void Setup(WorldGenerator w, RectTransform miniMapRect, float pixelsPerMeter, float miniSizePx, RectTransform fullMapRect, float fullMapSizePx)
        {
            Instance = this;
            world = w;
            mini = miniMapRect;
            miniPpm = pixelsPerMeter;
            miniRadiusPx = miniSizePx * 0.5f - 12f;
            full = fullMapRect;
            fullSize = fullMapSizePx;
            BuildGraph();

            miniTarget = MakeDot(mini, "GpsTarget", 18f, new Color(1f, 0.85f, 0.1f));
            fullTarget = MakeDot(full, "GpsTarget", 22f, new Color(1f, 0.85f, 0.1f));
            miniTarget.gameObject.SetActive(false);
            fullTarget.gameObject.SetActive(false);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        static RectTransform MakeDot(RectTransform parent, string name, float size, Color c)
        {
            Image img = UIFactory.CreateImage(parent, name, c, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size), UIFactory.CircleSprite);
            img.raycastTarget = false;
            img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            return img.rectTransform;
        }

        // ------------------------------------------------------------------ graph

        void BuildGraph()
        {
            var pts = new List<Vector3>();
            var rid = new List<int>();
            var edges = new List<KeyValuePair<int, int>>();
            for (int r = 0; r < world.Roads.Count; r++)
            {
                RoadPath road = world.Roads[r];
                if (road.Points.Count < 2) continue;
                int first = pts.Count;
                pts.Add(road.Points[0]); rid.Add(r);
                float acc = 0f;
                for (int i = 1; i < road.Points.Count; i++)
                {
                    acc += Vector3.Distance(road.Points[i - 1], road.Points[i]);
                    bool last = i == road.Points.Count - 1;
                    if (acc >= NodeStep || last)
                    {
                        acc = 0f;
                        edges.Add(new KeyValuePair<int, int>(pts.Count - 1, pts.Count));
                        pts.Add(road.Points[i]); rid.Add(r);
                    }
                }
                if (road.Closed && pts.Count - first > 2) edges.Add(new KeyValuePair<int, int>(pts.Count - 1, first));
            }

            nodes = pts.ToArray();
            nodeRoad = rid.ToArray();
            int n = nodes.Length;
            adj = new List<int>[n];
            cost = new List<float>[n];
            for (int i = 0; i < n; i++) { adj[i] = new List<int>(3); cost[i] = new List<float>(3); }
            foreach (var e in edges) Link(e.Key, e.Value);

            // join different roads where they meet at the same level
            var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < n; i++)
            {
                long k = Cell(nodes[i].x, nodes[i].z);
                List<int> l;
                if (!grid.TryGetValue(k, out l)) grid[k] = l = new List<int>(4);
                l.Add(i);
            }
            for (int i = 0; i < n; i++)
            {
                int cx = Mathf.FloorToInt(nodes[i].x / 16f), cz = Mathf.FloorToInt(nodes[i].z / 16f);
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        List<int> l;
                        if (!grid.TryGetValue(Key(cx + dx, cz + dz), out l)) continue;
                        foreach (int j in l)
                        {
                            if (j <= i || nodeRoad[j] == nodeRoad[i]) continue;
                            Vector3 a = nodes[i], b = nodes[j];
                            if (Mathf.Abs(a.y - b.y) > 2.5f) continue;
                            float ddx = a.x - b.x, ddz = a.z - b.z;
                            if (ddx * ddx + ddz * ddz > JoinRadius * JoinRadius) continue;
                            Link(i, j);
                        }
                    }
            }
        }

        void Link(int a, int b)
        {
            if (adj[a].Contains(b)) return;
            float d = Vector3.Distance(nodes[a], nodes[b]);
            adj[a].Add(b); cost[a].Add(d);
            adj[b].Add(a); cost[b].Add(d);
        }

        static long Key(int x, int z) { return ((long)x << 32) ^ (uint)z; }
        static long Cell(float x, float z) { return Key(Mathf.FloorToInt(x / 16f), Mathf.FloorToInt(z / 16f)); }

        int Nearest(Vector2 p)
        {
            int best = -1;
            float bd = float.MaxValue;
            for (int i = 0; i < nodes.Length; i++)
            {
                float dx = nodes[i].x - p.x, dz = nodes[i].z - p.y;
                float d = dx * dx + dz * dz;
                if (d < bd) { bd = d; best = i; }
            }
            return best;
        }

        // ------------------------------------------------------------------ routing

        float[] g;
        int[] from;
        int[] stamp;
        int stampId;
        readonly List<int> heap = new List<int>();
        float[] f;

        bool FindPath(int s, int t, List<Vector3> outPts)
        {
            int n = nodes.Length;
            if (g == null) { g = new float[n]; from = new int[n]; stamp = new int[n]; f = new float[n]; }
            stampId++;
            heap.Clear();
            g[s] = 0f; from[s] = -1; stamp[s] = stampId;
            f[s] = H(s, t);
            Push(s);
            var closed = new HashSet<int>();
            while (heap.Count > 0)
            {
                int u = Pop();
                if (u == t) break;
                if (!closed.Add(u)) continue;
                for (int k = 0; k < adj[u].Count; k++)
                {
                    int v = adj[u][k];
                    float ng = g[u] + cost[u][k];
                    if (stamp[v] == stampId && ng >= g[v]) continue;
                    stamp[v] = stampId;
                    g[v] = ng; from[v] = u;
                    f[v] = ng + H(v, t);
                    Push(v);
                }
            }
            if (stamp[t] != stampId) return false;
            outPts.Clear();
            for (int c = t; c >= 0; c = from[c]) outPts.Add(nodes[c]);
            outPts.Reverse();
            return true;
        }

        float H(int a, int b)
        {
            float dx = nodes[a].x - nodes[b].x, dz = nodes[a].z - nodes[b].z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        void Push(int v)
        {
            heap.Add(v);
            int i = heap.Count - 1;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (f[heap[p]] <= f[heap[i]]) break;
                int tmp = heap[p]; heap[p] = heap[i]; heap[i] = tmp;
                i = p;
            }
        }

        int Pop()
        {
            int top = heap[0];
            int last = heap[heap.Count - 1];
            heap.RemoveAt(heap.Count - 1);
            if (heap.Count > 0)
            {
                heap[0] = last;
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, m = i;
                    if (l < heap.Count && f[heap[l]] < f[heap[m]]) m = l;
                    if (r < heap.Count && f[heap[r]] < f[heap[m]]) m = r;
                    if (m == i) break;
                    int tmp = heap[m]; heap[m] = heap[i]; heap[i] = tmp;
                    i = m;
                }
            }
            return top;
        }

        // ------------------------------------------------------------------ public

        public void SetWaypoint(Vector2 p)
        {
            hasWaypoint = true;
            waypoint = p;
            recalcTimer = 0f;
        }

        float fullZoom = 1f;

        /// <summary>The big map's zoom: the route line and flag keep their size on screen.</summary>
        public void SetFullZoom(float z)
        {
            fullZoom = Mathf.Max(0.1f, z);
            if (fullTarget != null) fullTarget.localScale = new Vector3(1f / fullZoom, 1f / fullZoom, 1f);
            if (hasWaypoint && route.Count > 0) DrawFull();
        }

        public void ClearWaypoint()
        {
            hasWaypoint = false;
            route.Clear();
            RouteMeters = 0f;
            ShowSegments(miniSegs, 0, mini);
            ShowSegments(fullSegs, 0, full);
            miniTarget.gameObject.SetActive(false);
            fullTarget.gameObject.SetActive(false);
        }

        /// <summary>Called by the HUD every frame with the tracked (car or on-foot) position.</summary>
        public void Tick(Vector3 player, bool fullMapOpen)
        {
            if (nodes == null || nodes.Length == 0) return;

            // clicks on the big map are handled by WorldMapView (zoom / drag aware)

            if (!hasWaypoint) return;

            Vector2 pp = new Vector2(player.x, player.z);
            if ((pp - waypoint).magnitude < 28f)
            {
                ClearWaypoint();
                if (HUD.Instance != null) HUD.Instance.ShowMessage("You have arrived", 2f);
                return;
            }

            recalcTimer -= Time.unscaledDeltaTime;
            if (recalcTimer <= 0f)
            {
                recalcTimer = 1.0f;
                int s = Nearest(pp), t = Nearest(waypoint);
                if (s >= 0 && t >= 0 && FindPath(s, t, route))
                {
                    route.Add(new Vector3(waypoint.x, 0f, waypoint.y));
                    RouteMeters = 0f;
                    for (int i = 1; i < route.Count; i++) RouteMeters += Vector2.Distance(new Vector2(route[i - 1].x, route[i - 1].z), new Vector2(route[i].x, route[i].z));
                    RouteMeters += Vector2.Distance(pp, new Vector2(route[0].x, route[0].z));
                }
                DrawFull();
            }
            DrawMini(pp);
        }

        // ------------------------------------------------------------------ drawing

        void DrawMini(Vector2 pp)
        {
            int used = 0;
            float lim = miniRadiusPx * 1.45f;
            Vector2 prev = Vector2.zero;
            bool havePrev = false;
            for (int i = 0; i < route.Count; i++)
            {
                Vector2 q = (new Vector2(route[i].x, route[i].z) - pp) * miniPpm;
                if (!havePrev) { prev = new Vector2(0f, 0f); havePrev = true; }
                if ((q - prev).magnitude < 3f && i < route.Count - 1) continue;
                if (prev.magnitude < lim || q.magnitude < lim)
                    Seg(miniSegs, used++, mini, prev, q, 6f);
                prev = q;
                if (used >= 120) break;
            }
            ShowSegments(miniSegs, used, mini);

            Vector2 t = (waypoint - pp) * miniPpm;
            if (t.magnitude > miniRadiusPx) t = t.normalized * miniRadiusPx;
            miniTarget.gameObject.SetActive(true);
            miniTarget.anchoredPosition = t;
            miniTarget.SetAsLastSibling();
        }

        void DrawFull()
        {
            float s = fullSize / WorldGenerator.MapSize;
            int used = 0;
            Vector2 prev = route.Count > 0 ? new Vector2(route[0].x, route[0].z) * s : Vector2.zero;
            for (int i = 1; i < route.Count; i++)
            {
                Vector2 q = new Vector2(route[i].x, route[i].z) * s;
                if ((q - prev).magnitude < 5f / fullZoom && i < route.Count - 1) continue;
                Seg(fullSegs, used++, full, prev, q, 5f / fullZoom);
                prev = q;
                if (used >= 1500) break;
            }
            ShowSegments(fullSegs, used, full);
            fullTarget.gameObject.SetActive(true);
            fullTarget.anchoredPosition = waypoint * s;
            fullTarget.SetAsLastSibling();
        }

        static void Seg(List<RectTransform> pool, int idx, RectTransform parent, Vector2 a, Vector2 b, float thick)
        {
            while (pool.Count <= idx)
            {
                Image img = UIFactory.CreateImage(parent, "GpsSeg", RouteColor, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1f, thick));
                img.raycastTarget = false;
                img.rectTransform.pivot = new Vector2(0f, 0.5f);
                pool.Add(img.rectTransform);
            }
            RectTransform rt = pool[idx];
            if (!rt.gameObject.activeSelf) rt.gameObject.SetActive(true);
            Vector2 d = b - a;
            rt.anchoredPosition = a;
            rt.sizeDelta = new Vector2(d.magnitude + thick * 0.5f, thick);
            rt.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        static void ShowSegments(List<RectTransform> pool, int used, RectTransform parent)
        {
            for (int i = used; i < pool.Count; i++)
                if (pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
        }
    }
}
