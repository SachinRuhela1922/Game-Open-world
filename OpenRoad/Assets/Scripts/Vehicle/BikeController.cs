using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// A motorbike the player can ride (parked outside the auto shops and car dealers). E gets on and
    /// off. W throttle, S brake / reverse, A/D steer (it leans into turns), Space rear brake.
    /// Hitting something hard throws the rider off.
    /// </summary>
    public class BikeController : Rideable
    {
        public static readonly List<BikeController> AllBikes = new List<BikeController>();

        WorldGenerator world;
        Transform seat, model;
        AudioSource engine;
        Vector3 pos;
        float yaw, speed, lean, pitch, crashCooldown, maxSpeed;
        string bikeName;

        public static BikeController Spawn(WorldGenerator w, Transform parent, ModelSpec spec, string name, Vector3 at, float heading, float topKmh)
        {
            var go = new GameObject("Bike_" + name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, heading, 0f));
            var holder = new GameObject("Lean").transform;
            holder.SetParent(go.transform, false);
            GameObject m = spec != null ? RealisticAssets.Spawn(spec, holder, at, Quaternion.Euler(0f, heading, 0f)) : null;
            if (m != null)
            {
                m.transform.localPosition = Vector3.zero;
                m.transform.localRotation = Quaternion.identity;
                LODGroup lod = m.GetComponent<LODGroup>();
                if (lod != null) Destroy(lod);
                foreach (Collider c in m.GetComponentsInChildren<Collider>()) Destroy(c);
            }
            else
            {
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(body.GetComponent<Collider>());
                body.transform.SetParent(holder, false);
                body.transform.localPosition = new Vector3(0f, 0.6f, 0f);
                body.transform.localScale = new Vector3(0.4f, 0.6f, 1.9f);
                body.GetComponent<Renderer>().sharedMaterial = BuildingKit.Painted(new Color(0.7f, 0.1f, 0.1f));
            }
            var b = go.AddComponent<BikeController>();
            b.world = w;
            b.model = holder;
            b.pos = at;
            b.yaw = heading;
            b.bikeName = name;
            b.maxSpeed = topKmh / 3.6f;
            b.seat = new GameObject("Seat").transform;
            b.seat.SetParent(holder, false);
            b.seat.localPosition = new Vector3(0f, 0.78f, -0.3f);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, 0.55f, 0f);
            box.size = new Vector3(0.5f, 1f, 2f);
            box.isTrigger = true;
            b.engine = go.AddComponent<AudioSource>();
            b.engine.clip = ProceduralAudio.Engine();
            b.engine.loop = true;
            b.engine.spatialBlend = 1f;
            b.engine.minDistance = 6f;
            b.engine.maxDistance = 120f;
            b.engine.volume = 0f;
            b.engine.Play();
            b.Apply();
            AllBikes.Add(b);
            return b;
        }

        void OnDestroy() { AllBikes.Remove(this); }

        /// <summary>Moves the (parked) bike, e.g. onto the road for a test ride.</summary>
        public void Teleport(Vector3 p, float heading)
        {
            pos = p;
            yaw = heading;
            speed = 0f;
            Apply();
        }

        public override string Title { get { return bikeName; } }
        public override Transform Seat { get { return seat; } }
        public override float SpeedMs { get { return Mathf.Abs(speed); } }
        public override float CamScale { get { return 1.15f; } }
        public override float CamLift { get { return 0.2f; } }
        public override string BoardPrompt { get { return "Press  E  to ride the " + bikeName; } }

        public override bool CanBoardFrom(Vector3 p)
        {
            if (Aboard || Mathf.Abs(speed) > 1f) return false;
            Vector3 d = p - transform.position;
            return Mathf.Abs(d.y) < 2f && new Vector2(d.x, d.z).magnitude < 2.6f;
        }

        public override bool TryLeave(out Vector3 at, out Quaternion rot, out string reason)
        {
            reason = "";
            rot = Quaternion.Euler(0f, yaw, 0f);
            at = Vector3.zero;
            if (Mathf.Abs(speed) > 3f) { reason = "Slow down first"; return false; }
            speed = 0f;
            Vector3 side = transform.position - transform.right * 1.1f;
            at = new Vector3(side.x, Ground(side, side.y) + 0.1f, side.z);
            return true;
        }

        public override void OnBoard()
        {
            VehicleInteraction vi = VehicleInteraction.Instance;
            if (vi != null && vi.Player != null) vi.Player.SetSeated(true, true);
        }

        public override void OnLeave()
        {
            speed = 0f;
            lean = 0f;
            Apply();
        }

        float Ground(Vector3 at, float fromY)
        {
            RaycastHit hit;
            float g = world != null ? world.SampleHeight(at.x, at.z) : at.y;
            if (Physics.Raycast(new Vector3(at.x, fromY + 1.5f, at.z), Vector3.down, out hit, 6f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
                g = hit.point.y;
            return g;
        }

        void Update()
        {
            if (world == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (crashCooldown > 0f) crashCooldown -= dt;
            float thr = 0f, steer = 0f;
            bool brake = false;
            if (Aboard && !PauseMenu.IsPaused && !GameInput.MenuBlocked)
            {
                if (GameInput.Held(KeyCode.W) || GameInput.Held(KeyCode.UpArrow)) thr += 1f;
                if (GameInput.Held(KeyCode.S) || GameInput.Held(KeyCode.DownArrow)) thr -= 1f;
                if (GameInput.Held(KeyCode.D) || GameInput.Held(KeyCode.RightArrow)) steer += 1f;
                if (GameInput.Held(KeyCode.A) || GameInput.Held(KeyCode.LeftArrow)) steer -= 1f;
                brake = GameInput.Held(KeyCode.Space);
                thr = Mathf.Clamp(thr + GameInput.TouchVertical, -1f, 1f);
                steer = Mathf.Clamp(steer + GameInput.TouchHorizontal, -1f, 1f);
            }
            if (thr > 0f) speed += thr * Mathf.Lerp(9f, 2.5f, speed / maxSpeed) * dt;
            else if (thr < 0f) speed += (speed > 0.5f ? -14f : -3f) * dt;
            else speed = Mathf.MoveTowards(speed, 0f, 1.5f * dt);
            if (brake) speed = Mathf.MoveTowards(speed, 0f, 11f * dt);
            speed = Mathf.Clamp(speed, -4f, maxSpeed);

            float turnRate = steer * Mathf.Lerp(95f, 28f, Mathf.Clamp01(Mathf.Abs(speed) / 35f)) * Mathf.Clamp01(Mathf.Abs(speed) / 2f) * Mathf.Sign(speed == 0f ? 1f : speed);
            yaw += turnRate * dt;
            lean = Mathf.MoveTowards(lean, -steer * Mathf.Clamp01(Mathf.Abs(speed) / 12f) * 32f, 70f * dt);

            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 step = fwd * speed * dt;

            // Obstacles
            if (Mathf.Abs(speed) > 0.5f)
            {
                RaycastHit hit;
                Vector3 dir = fwd * Mathf.Sign(speed);
                int mask = Layers.GroundMask | (1 << Layers.Traffic) | (1 << Layers.PlayerCar);
                if (Physics.SphereCast(pos + Vector3.up * 0.8f, 0.35f, dir, out hit, Mathf.Abs(speed) * dt + 1.2f, mask, QueryTriggerInteraction.Ignore)
                    && !hit.collider.transform.IsChildOf(transform) && hit.normal.y < 0.6f)
                {
                    // small things (posts, stalls, parked bikes) just stop you; only a real wall at speed throws you off
                    bool big = hit.collider.bounds.size.y > 2.5f && Mathf.Max(hit.collider.bounds.size.x, hit.collider.bounds.size.z) > 2.5f;
                    if (Mathf.Abs(speed) > (big ? 15f : 24f) && Aboard) { Crash(hit.point); return; }
                    speed = 0f;
                    step = Vector3.zero;
                }
                // People in the way
                if (Aboard && Mathf.Abs(speed) > 5f && NpcManager.Instance != null)
                {
                    NpcWalker w = NpcManager.Instance.Nearest(pos + dir * 1.2f, 1.1f);
                    if (w != null)
                    {
                        w.TakeHit(Mathf.Abs(speed) * 6f, w.transform.position + Vector3.up, dir, Mathf.Abs(speed) * 40f, false);
                        speed *= 0.6f;
                        WantedSystem.Report(0.5f);
                    }
                }
            }

            pos += step;
            float g = Ground(pos, pos.y);
            if (g < pos.y - 2.5f) g = pos.y - Mathf.Min(pos.y - g, 9.81f * dt * 3f);   // over an edge: drop
            pos.y = Mathf.Lerp(pos.y, g, Mathf.Clamp01(dt * 18f));
            float gf = Ground(pos + fwd * 0.8f, pos.y), gb = Ground(pos - fwd * 0.8f, pos.y);
            pitch = Mathf.Lerp(pitch, -Mathf.Atan2(gf - gb, 1.6f) * Mathf.Rad2Deg, dt * 10f);

            if (world.IsUnderwater(pos + Vector3.up * 0.4f) && Aboard) { Crash(pos); return; }

            if (engine != null)
            {
                engine.volume = Aboard ? 0.35f + Mathf.Abs(thr) * 0.25f : 0f;
                engine.pitch = 0.9f + Mathf.Abs(speed) / maxSpeed * 1.6f;
            }
            Apply();
        }

        void Crash(Vector3 at)
        {
            if (crashCooldown > 0f) return;
            crashCooldown = 2f;
            float hitSpeed = Mathf.Abs(speed);
            speed = 0f;
            lean = 0f;
            if (RideSystem.Current == this && RideSystem.Instance != null)
            {
                Vector3 off = pos - Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 1.5f + Vector3.up * 0.3f;
                RideSystem.Instance.ForceLeave(world.GroundedPosition(off, 0.1f), Quaternion.Euler(0f, yaw, 0f));
            }
            WeaponAudio.PlayAt(WeaponAudio.ImpactMetal(), at, 1f, 1f, 0.8f, 6f);
            if (PlayerHealth.Instance != null) PlayerHealth.Instance.Damage(hitSpeed * 1.3f, "bike crash");
            if (HUD.Instance != null) HUD.Instance.ShowMessage("You came off the bike!", 2f);
            Apply();
        }

        void Apply()
        {
            transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, yaw, 0f));
            if (model != null) model.localRotation = Quaternion.Euler(0f, 0f, lean);
        }

        /// <summary>Parks a few bikes on the pavement outside auto shops and car dealers.</summary>
        public static void SpawnAll(WorldGenerator w, Transform parent)
        {
            AllBikes.Clear();
            string[] names = { "Honda CB750", "Yamaha R1", "Ducati GP", "Enduro", "Scooter" };
            float[] tops = { 175f, 260f, 280f, 140f, 80f };
            int n = 0;
            var used = new List<Vector3>();
            foreach (ServicePoint sp in Services.All)
            {
                if (sp.Kind != ServiceKind.Garage && sp.Kind != ServiceKind.CarDealer) continue;
                bool near = false;
                foreach (Vector3 u in used) if ((u - sp.Entrance).sqrMagnitude < 150f * 150f) near = true;
                if (near) continue;
                used.Add(sp.Entrance);
                int k = n % CityDresser.Bikes.Length;
                Vector3 at = sp.Entrance + sp.Facing * new Vector3(4.5f, 0f, 1.2f);
                at = w.GroundedPosition(at, 0.05f);
                Spawn(w, parent, CityDresser.Bikes[k], names[k % names.Length], at, sp.Facing.eulerAngles.y + 35f, tops[k % tops.Length]);   // nose angled out to the street
                n++;
                if (n >= 10) break;
            }
            Debug.Log("[Open World Driver] Rideable bikes: " + n);
        }
    }
}
