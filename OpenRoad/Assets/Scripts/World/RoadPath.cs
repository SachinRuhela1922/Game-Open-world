using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>A road centre-line sampled every ~2 m (with final heights), used for meshes, traffic and resets.</summary>
    public class RoadPath
    {
        public readonly string Name;
        public readonly float Width;
        public readonly int LanesPerDirection;
        public readonly bool Closed;
        public readonly List<Vector3> Points = new List<Vector3>();
        public float[] Distances;
        public float Length;

        public RoadPath(string name, float width, int lanesPerDirection, bool closed)
        {
            Name = name;
            Width = width;
            LanesPerDirection = lanesPerDirection;
            Closed = closed;
        }

        public float HalfWidth { get { return Width * 0.5f; } }
        public int Count { get { return Points.Count; } }

        /// <summary>Lateral offset of the centre of the outer (slow) lane.</summary>
        public float OuterLaneOffset { get { return LanesPerDirection >= 2 ? Width * 0.375f : Width * 0.25f; } }
        public float InnerLaneOffset { get { return LanesPerDirection >= 2 ? Width * 0.125f : Width * 0.25f; } }

        /// <summary>Horizontal (x, z) bounding box of the centre-line points.</summary>
        public Vector2 BoundsMin, BoundsMax;

        public void Finish()
        {
            int n = Points.Count;
            Distances = new float[n];
            float acc = 0f;
            BoundsMin = new Vector2(float.MaxValue, float.MaxValue);
            BoundsMax = new Vector2(float.MinValue, float.MinValue);
            for (int i = 0; i < n; i++)
            {
                Vector3 p = Points[i];
                BoundsMin = Vector2.Min(BoundsMin, new Vector2(p.x, p.z));
                BoundsMax = Vector2.Max(BoundsMax, new Vector2(p.x, p.z));
            }
            for (int i = 1; i < n; i++)
            {
                acc += Vector3.Distance(Points[i - 1], Points[i]);
                Distances[i] = acc;
            }
            Length = Closed && n > 1 ? acc + Vector3.Distance(Points[n - 1], Points[0]) : acc;
        }

        public Vector3 GetPoint(int i)
        {
            int n = Points.Count;
            if (Closed) i = ((i % n) + n) % n;
            else i = Mathf.Clamp(i, 0, n - 1);
            return Points[i];
        }

        public Vector3 Tangent(int i)
        {
            Vector3 a = GetPoint(i - 1);
            Vector3 b = GetPoint(i + 1);
            Vector3 t = b - a;
            return t.sqrMagnitude > 1e-6f ? t.normalized : Vector3.forward;
        }

        public Vector3 FlatTangent(int i)
        {
            Vector3 t = Tangent(i);
            t.y = 0f;
            return t.sqrMagnitude > 1e-6f ? t.normalized : Vector3.forward;
        }

        /// <summary>Position and (3D) forward direction at distance d along the road.</summary>
        public void Sample(float d, out Vector3 pos, out Vector3 forward)
        {
            int n = Points.Count;
            if (Closed) d = Mathf.Repeat(d, Length);
            else d = Mathf.Clamp(d, 0f, Length);

            int lo = 0, hi = n - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Distances[mid] <= d) lo = mid;
                else hi = mid - 1;
            }
            int i = lo;
            Vector3 a = Points[i];
            Vector3 b;
            float segLen;
            int next;
            if (i < n - 1)
            {
                next = i + 1;
                b = Points[next];
                segLen = Distances[next] - Distances[i];
            }
            else if (Closed)
            {
                next = 0;
                b = Points[0];
                segLen = Length - Distances[i];
            }
            else
            {
                pos = a;
                forward = Tangent(i);
                return;
            }
            float t = segLen > 1e-4f ? (d - Distances[i]) / segLen : 0f;
            pos = Vector3.Lerp(a, b, t);
            forward = Vector3.Lerp(Tangent(i), Tangent(next), t).normalized;
        }

        static Vector3 Ctrl(IList<Vector3> c, int i, bool closed)
        {
            int n = c.Count;
            if (closed) return c[((i % n) + n) % n];
            if (i < 0) return c[0] * 2f - c[1];
            if (i >= n) return c[n - 1] * 2f - c[n - 2];
            return c[i];
        }

        static Vector3 CatmullRomPoint(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        /// <summary>Catmull-Rom spline through control points, resampled at even spacing.</summary>
        public static List<Vector3> CatmullRom(IList<Vector3> ctrl, bool closed, float spacing)
        {
            var dense = new List<Vector3>();
            int n = ctrl.Count;
            int segs = closed ? n : n - 1;
            for (int s = 0; s < segs; s++)
            {
                Vector3 p0 = Ctrl(ctrl, s - 1, closed), p1 = Ctrl(ctrl, s, closed), p2 = Ctrl(ctrl, s + 1, closed), p3 = Ctrl(ctrl, s + 2, closed);
                int steps = Mathf.Max(8, Mathf.CeilToInt(Vector3.Distance(p1, p2)));
                for (int i = 0; i < steps; i++) dense.Add(CatmullRomPoint(p0, p1, p2, p3, i / (float)steps));
            }
            dense.Add(closed ? ctrl[0] : ctrl[n - 1]);

            var cum = new float[dense.Count];
            for (int i = 1; i < dense.Count; i++) cum[i] = cum[i - 1] + Vector3.Distance(dense[i - 1], dense[i]);
            float total = cum[dense.Count - 1];
            int count = Mathf.Max(2, Mathf.RoundToInt(total / spacing));
            float step = total / count;

            var result = new List<Vector3>(count + 1);
            int j = 0;
            int samples = closed ? count : count + 1;
            for (int k = 0; k < samples; k++)
            {
                float target = k * step;
                while (j < dense.Count - 2 && cum[j + 1] < target) j++;
                float seg = cum[j + 1] - cum[j];
                float t = seg > 1e-5f ? Mathf.Clamp01((target - cum[j]) / seg) : 0f;
                result.Add(Vector3.Lerp(dense[j], dense[j + 1], t));
            }
            return result;
        }
    }

    /// <summary>Spatial hash of road sample points for fast "distance to nearest road" queries.</summary>
    public class RoadIndex
    {
        const float Cell = 32f;
        const int GridN = (int)(WorldGenerator.MapSize / Cell);
        const float Origin = -WorldGenerator.Half;
        readonly List<int>[] cells = new List<int>[GridN * GridN];
        readonly List<RoadPath> roads = new List<RoadPath>();

        static int ToCell(float v)
        {
            return Mathf.Clamp((int)((v - Origin) / Cell), 0, GridN - 1);
        }

        public void Add(RoadPath r)
        {
            int ri = roads.Count;
            roads.Add(r);
            for (int i = 0; i < r.Points.Count; i++)
            {
                Vector3 p = r.Points[i];
                int c = ToCell(p.z) * GridN + ToCell(p.x);
                if (cells[c] == null) cells[c] = new List<int>();
                cells[c].Add(ri * 1000000 + i);
            }
        }

        /// <summary>Nearest road sample point within maxDist (horizontal distance to centre-line).</summary>
        public bool FindNearest(Vector3 pos, float maxDist, out RoadPath road, out int pointIndex, out float distance)
        {
            road = null;
            pointIndex = -1;
            distance = float.MaxValue;
            int r = Mathf.CeilToInt(maxDist / Cell);
            int cx = ToCell(pos.x), cz = ToCell(pos.z);
            float best = maxDist * maxDist;
            for (int z = Mathf.Max(0, cz - r); z <= Mathf.Min(GridN - 1, cz + r); z++)
            {
                for (int x = Mathf.Max(0, cx - r); x <= Mathf.Min(GridN - 1, cx + r); x++)
                {
                    List<int> list = cells[z * GridN + x];
                    if (list == null) continue;
                    for (int k = 0; k < list.Count; k++)
                    {
                        int code = list[k];
                        RoadPath rp = roads[code / 1000000];
                        Vector3 p = rp.Points[code % 1000000];
                        float dx = p.x - pos.x, dz = p.z - pos.z;
                        float d2 = dx * dx + dz * dz;
                        if (d2 < best)
                        {
                            best = d2;
                            road = rp;
                            pointIndex = code % 1000000;
                        }
                    }
                }
            }
            if (road == null) return false;
            distance = Mathf.Sqrt(best);
            return true;
        }

        /// <summary>Distance from (x,z) to the nearest road edge (negative = on the road). Returns maxDist if none nearby.</summary>
        public float EdgeDistance(float x, float z, float maxDist)
        {
            float search = maxDist + 8f;
            int r = Mathf.CeilToInt(search / Cell);
            int cx = ToCell(x), cz = ToCell(z);
            float best = maxDist;
            for (int gz = Mathf.Max(0, cz - r); gz <= Mathf.Min(GridN - 1, cz + r); gz++)
            {
                for (int gx = Mathf.Max(0, cx - r); gx <= Mathf.Min(GridN - 1, cx + r); gx++)
                {
                    List<int> list = cells[gz * GridN + gx];
                    if (list == null) continue;
                    for (int k = 0; k < list.Count; k++)
                    {
                        int code = list[k];
                        RoadPath rp = roads[code / 1000000];
                        Vector3 p = rp.Points[code % 1000000];
                        float dx = p.x - x, dz = p.z - z;
                        float d2 = dx * dx + dz * dz;
                        float lim = best + rp.HalfWidth;
                        if (d2 >= lim * lim) continue;
                        float d = Mathf.Sqrt(d2) - rp.HalfWidth;
                        if (d < best) best = d;
                    }
                }
            }
            return best;
        }
    }
}
