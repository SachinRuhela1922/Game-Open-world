using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// AI traffic vehicle (kinematic). Road mode follows a RoadPath lane; City mode drives the street
    /// grid and turns at junctions with smooth curves. Slows / stops for the player and other cars.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class TrafficCar : MonoBehaviour
    {
        public enum DriveMode { Road, City }

        public DriveMode Mode { get; private set; }
        public bool NeedsRespawn { get; set; }

        Rigidbody rb;
        Vector3 half;
        float speed, cruise;
        float stuckTimer, ghostTimer;

        // road mode
        RoadPath path;
        float dist;
        int dir;
        float laneOffset;

        // city mode
        const float CityLane = 3.0f;
        const float TurnInset = 8.5f;
        int ax, az, bx, bz, cx, cz;   // previous node A, current target B, next node C
        bool turning;
        float segT, segLen;
        Vector3 segStart, segEnd, curveCtrl;
        float cityY;

        public void Setup(Vector3 halfExtents)
        {
            rb = GetComponent<Rigidbody>();
            half = halfExtents;
        }

        // ------------------------------------------------------------------ Road mode
        public void InitRoad(RoadPath road, float distance, int direction, float lane, float cruiseSpeed)
        {
            Mode = DriveMode.Road;
            path = road;
            dist = distance;
            dir = direction >= 0 ? 1 : -1;
            laneOffset = lane;
            cruise = cruiseSpeed;
            speed = cruiseSpeed * 0.8f;
            NeedsRespawn = false;
            Vector3 p;
            Quaternion r;
            RoadPose(out p, out r);
            Teleport(p, r);
        }

        void RoadPose(out Vector3 pos, out Quaternion rot)
        {
            Vector3 p, fwd;
            path.Sample(dist, out p, out fwd);
            Vector3 heading = dir > 0 ? fwd : -fwd;
            Vector3 flat = new Vector3(heading.x, 0f, heading.z);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.forward;
            flat.Normalize();
            Vector3 right = new Vector3(flat.z, 0f, -flat.x);
            pos = p + right * laneOffset + Vector3.up * 0.02f;
            rot = Quaternion.LookRotation(heading, Vector3.up);
        }

        // ------------------------------------------------------------------ City mode
        static float Node(int i)
        {
            return WorldGenerator.CityGridStart + i * WorldGenerator.CityGridSpacing;
        }

        public void InitCity(int startX, int startZ, int nextX, int nextZ, float cityHeight, float cruiseSpeed, System.Random rng)
        {
            Mode = DriveMode.City;
            cityY = cityHeight + 0.02f;
            cruise = cruiseSpeed;
            speed = cruiseSpeed * 0.5f;
            ax = startX; az = startZ; bx = nextX; bz = nextZ;
            PickNext(rng);
            BeginStraight(true);
            NeedsRespawn = false;
            Teleport(segStart, Quaternion.LookRotation(segEnd - segStart, Vector3.up));
        }

        Vector3 NodePos(int x, int z)
        {
            return new Vector3(Node(x), cityY, Node(z));
        }

        void PickNext(System.Random rng)
        {
            int n = WorldGenerator.CityGridCount;
            int[] dx = { 1, -1, 0, 0 };
            int[] dz = { 0, 0, 1, -1 };
            int[] choices = new int[4];
            int count = 0;
            for (int i = 0; i < 4; i++)
            {
                int nx = bx + dx[i], nz = bz + dz[i];
                if (nx < 0 || nx > n || nz < 0 || nz > n) continue;
                if (nx == ax && nz == az) continue;
                choices[count++] = i;
            }
            if (count == 0) { cx = ax; cz = az; return; }
            int pick = choices[rng != null ? rng.Next(count) : Random.Range(0, count)];
            cx = bx + dx[pick];
            cz = bz + dz[pick];
        }

        void BeginStraight(bool fromNode)
        {
            Vector3 a = NodePos(ax, az), b = NodePos(bx, bz);
            Vector3 d = (b - a).normalized;
            Vector3 right = new Vector3(d.z, 0f, -d.x);
            segStart = (fromNode ? a : a + d * TurnInset) + right * CityLane;
            segEnd = b - d * TurnInset + right * CityLane;
            if (fromNode) segStart = a + d * TurnInset + right * CityLane;
            segLen = Mathf.Max(0.1f, Vector3.Distance(segStart, segEnd));
            segT = 0f;
            turning = false;
        }

        void BeginTurn()
        {
            Vector3 a = NodePos(ax, az), b = NodePos(bx, bz), c = NodePos(cx, cz);
            Vector3 d1 = (b - a).normalized, d2 = (c - b).normalized;
            Vector3 r1 = new Vector3(d1.z, 0f, -d1.x), r2 = new Vector3(d2.z, 0f, -d2.x);
            segStart = b - d1 * TurnInset + r1 * CityLane;
            segEnd = b + d2 * TurnInset + r2 * CityLane;
            if (Vector3.Dot(d1, d2) > 0.9f) curveCtrl = (segStart + segEnd) * 0.5f;
            else curveCtrl = b + r1 * CityLane + r2 * CityLane;
            segLen = Mathf.Max(0.1f, Vector3.Distance(segStart, curveCtrl) + Vector3.Distance(curveCtrl, segEnd)) * 0.9f;
            segT = 0f;
            turning = true;
        }

        void CityPose(out Vector3 pos, out Quaternion rot)
        {
            Vector3 tangent;
            if (turning)
            {
                float t = segT, u = 1f - t;
                pos = u * u * segStart + 2f * u * t * curveCtrl + t * t * segEnd;
                tangent = 2f * u * (curveCtrl - segStart) + 2f * t * (segEnd - curveCtrl);
            }
            else
            {
                pos = Vector3.Lerp(segStart, segEnd, segT);
                tangent = segEnd - segStart;
            }
            if (tangent.sqrMagnitude < 1e-4f) tangent = transform.forward;
            rot = Quaternion.LookRotation(tangent, Vector3.up);
        }

        void AdvanceCity(float delta)
        {
            segT += delta / segLen;
            while (segT >= 1f)
            {
                float overflow = (segT - 1f) * segLen;
                if (turning)
                {
                    ax = bx; az = bz; bx = cx; bz = cz;
                    PickNext(null);
                    BeginStraight(false);
                    segStart = NodePos(ax, az) + (NodePos(bx, bz) - NodePos(ax, az)).normalized * TurnInset
                               + RightOf(ax, az, bx, bz) * CityLane;
                    segLen = Mathf.Max(0.1f, Vector3.Distance(segStart, segEnd));
                }
                else
                {
                    BeginTurn();
                }
                segT = overflow / segLen;
            }
        }

        Vector3 RightOf(int x0, int z0, int x1, int z1)
        {
            Vector3 d = (NodePos(x1, z1) - NodePos(x0, z0)).normalized;
            return new Vector3(d.z, 0f, -d.x);
        }

        // ------------------------------------------------------------------ Simulation
        void Teleport(Vector3 p, Quaternion r)
        {
            transform.SetPositionAndRotation(p, r);
            if (rb != null)
            {
                rb.position = p;
                rb.rotation = r;
            }
        }

        void FixedUpdate()
        {
            if (rb == null) return;
            float dt = Time.fixedDeltaTime;

            // obstacle detection
            float target = cruise;
            if (Mode == DriveMode.City && turning) target = Mathf.Min(target, 6f);
            ghostTimer -= dt;
            float look = 5f + speed * 1.5f;
            Vector3 fwd = transform.forward;
            // stop at red lights (and on yellow when there is room to)
            float lightLimit = Mode == DriveMode.City && turning ? float.MaxValue : TrafficSignal.StopLimit(transform.position, fwd, cruise);
            target = Mathf.Min(target, lightLimit);
            Vector3 origin = transform.position + Vector3.up * 0.9f + fwd * (half.z + 0.2f);
            int mask = ghostTimer > 0f ? (1 << Layers.PlayerCar) : Layers.TrafficObstacleMask;
            RaycastHit hit;
            if (Physics.SphereCast(origin, 1.1f, fwd, out hit, look, mask, QueryTriggerInteraction.Ignore))
            {
                if (hit.rigidbody != rb)
                {
                    float d = hit.distance;
                    target = d < 2.5f ? 0f : Mathf.Min(target, cruise * (d - 2.5f) / look);
                }
            }

            float accel = target < speed ? 10f : 3f;
            speed = Mathf.MoveTowards(speed, target, accel * dt);

            // queues at a red light are not stuck; a real jam is let through after a while
            if (speed < 0.3f && lightLimit > 0.5f) stuckTimer += dt;
            else stuckTimer = 0f;
            if (stuckTimer > 12f)
            {
                ghostTimer = 2.5f;  // let blocked AI cars pass through each other
                stuckTimer = 0f;
            }

            Vector3 pos;
            Quaternion rot;
            if (Mode == DriveMode.Road)
            {
                dist += dir * speed * dt;
                if (!path.Closed && (dist < 0f || dist > path.Length))
                {
                    NeedsRespawn = true;
                    dist = Mathf.Clamp(dist, 0f, path.Length);
                }
                RoadPose(out pos, out rot);
            }
            else
            {
                AdvanceCity(speed * dt);
                CityPose(out pos, out rot);
            }
            rb.MovePosition(pos);
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, rot, Mathf.Clamp01(dt * 10f)));
        }
    }
}
