using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// The airliner the player can fly, parked at the east end of Redstone's runway. Arcade flight:
    /// W/S throttle, A/D bank (and steer on the ground), Up/Down arrows pitch, Space wheel brakes.
    /// Lift-off above ~62 m/s; below ~52 m/s in the air it stalls and the nose drops. Touching the
    /// ground gently lands it; hitting it hard (or a building) crashes it, and it is towed back.
    /// Step off (E) only when it has stopped on the ground.
    /// </summary>
    public class PlaneController : Rideable
    {
        public static PlaneController Instance { get; private set; }

        WorldGenerator world;
        Transform seat;
        Vector3 pos, homePos;
        float homeYaw;
        float yaw, pitch, roll, speed, throttle, vy;
        bool airborne;
        float crashCooldown;

        const float Vr = 62f, Vstall = 52f, Vmax = 150f, GroundClear = 0f;

        public static PlaneController Spawn(WorldGenerator w, Transform parent, Vector3 at, float heading)
        {
            GameObject go = VehicleModels.Airliner(parent, "Player_Airliner", new Color(0.12f, 0.3f, 0.7f), true);
            var p = go.AddComponent<PlaneController>();
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            p.world = w;
            p.homePos = p.pos = at;
            p.homeYaw = p.yaw = heading;
            p.seat = new GameObject("Cockpit").transform;
            p.seat.SetParent(go.transform, false);
            p.seat.localPosition = new Vector3(0f, 3.5f, 18f);
            Instance = p;
            p.Apply();
            w.Landmarks.Add(new MapLandmark { Name = "Your plane", Pos = new Vector2(at.x, at.z), Kind = 4 });
            return p;
        }

        public override string Title { get { return "plane"; } }
        public override Transform Seat { get { return seat; } }
        public override float SpeedMs { get { return speed; } }
        public override bool HidePlayer { get { return true; } }
        public override float CamScale { get { return 7.5f; } }
        public override float CamLift { get { return 9f; } }
        public override string BoardPrompt { get { return "Press  E  to fly the plane"; } }

        public override string RidePrompt
        {
            get
            {
                if (!airborne && speed < 2f) return "W throttle, A/D steer, UP arrow to lift off at " + Mathf.RoundToInt(Vr * 3.6f) + " km/h - E to step off";
                if (airborne && speed < Vstall + 8f) return "STALL WARNING - more throttle, nose down!";
                return "";
            }
        }

        public override bool CanBoardFrom(Vector3 p)
        {
            if (airborne) return false;
            Vector3 d = p - transform.position;
            return Mathf.Abs(d.y) < 8f && new Vector2(d.x, d.z).magnitude < 32f;
        }

        public override bool TryLeave(out Vector3 at, out Quaternion rot, out string reason)
        {
            reason = "";
            rot = Quaternion.Euler(0f, yaw, 0f);
            at = Vector3.zero;
            if (airborne || speed > 2f) { reason = "Land and stop the plane first"; return false; }
            Vector3 side = transform.position + transform.right * -6f + transform.forward * 10f;
            at = new Vector3(side.x, world.SampleHeight(side.x, side.z) + 0.3f, side.z);
            RaycastHit hit;
            if (Physics.Raycast(at + Vector3.up * 20f, Vector3.down, out hit, 40f, ~0, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform))
                at = hit.point + Vector3.up * 0.2f;
            return true;
        }

        public override void OnBoard() { throttle = 0f; }
        public override void OnLeave() { throttle = 0f; }

        float GroundAt(float x, float z)
        {
            float g = world.SampleHeight(x, z);
            if (WorldLayout.InAirport(x, z, 0f)) g = Mathf.Max(g, WorldLayout.AirportY + 0.08f);
            return Mathf.Max(g, WorldGenerator.WaterLevel);
        }

        void Update()
        {
            if (world == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (crashCooldown > 0f) crashCooldown -= dt;

            float thrIn = 0f, rollIn = 0f, pitchIn = 0f;
            bool brake = false;
            if (Aboard && !PauseMenu.IsPaused)
            {
                if (GameInput.Held(KeyCode.W)) thrIn += 1f;
                if (GameInput.Held(KeyCode.S)) thrIn -= 1f;
                if (GameInput.Held(KeyCode.D)) rollIn += 1f;
                if (GameInput.Held(KeyCode.A)) rollIn -= 1f;
                if (GameInput.Held(KeyCode.UpArrow)) pitchIn += 1f;
                if (GameInput.Held(KeyCode.DownArrow)) pitchIn -= 1f;
                brake = GameInput.Held(KeyCode.Space);
                thrIn += (Mathf.Abs(GameInput.TouchVertical) > 0.2f ? GameInput.TouchVertical : 0f) + TestThrottle;
                rollIn += (Mathf.Abs(GameInput.TouchHorizontal) > 0.2f ? GameInput.TouchHorizontal : 0f) + TestRoll;
                pitchIn += TestPitch;
            }
            throttle = Mathf.Clamp01(throttle + thrIn * 0.45f * dt);
            if (!Aboard) throttle = 0f;

            float g = 9.81f;
            if (!airborne)
            {
                // ---- on the wheels: taxi, take-off roll, landing roll
                float accel = throttle * 5.2f - 0.25f - speed * 0.004f - (brake || (!Aboard) ? 4f : 0f);
                speed = Mathf.Max(0f, speed + accel * dt);
                yaw += rollIn * Mathf.Lerp(18f, 3f, Mathf.Clamp01(speed / 40f)) * Mathf.Clamp01(speed / 3f) * dt;
                roll = Mathf.MoveTowards(roll, 0f, 30f * dt);
                float wantPitch = speed > Vr && pitchIn > 0.1f ? 9f : 0f;
                pitch = Mathf.MoveTowards(pitch, wantPitch, 6f * dt);
                Vector3 f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                pos += f * speed * dt;
                float gr = GroundAt(pos.x, pos.z);
                pos.y = gr + GroundClear;
                vy = 0f;
                if (speed > Vr && pitch > 5f) { airborne = true; vy = 2f; }
                if (Mathf.Abs(gr - GroundAt(pos.x + f.x * 20f, pos.z + f.z * 20f)) > 3f && speed > 8f) Crash("You ran off the runway");
            }
            else
            {
                // ---- flying: pitch and bank, coordinated turn from the bank, lift fades below stall speed
                roll += rollIn * 55f * dt;
                if (Mathf.Abs(rollIn) < 0.1f) roll = Mathf.MoveTowards(roll, 0f, 25f * dt);
                roll = Mathf.Clamp(roll, -65f, 65f);
                pitch += pitchIn * 22f * dt;
                pitch = Mathf.Clamp(pitch, -35f, 30f);
                float stall = Mathf.Clamp01((Vstall - speed) / 12f);
                if (stall > 0f) pitch = Mathf.MoveTowards(pitch, -20f, 18f * stall * dt);

                float accel = throttle * 8.5f - 0.00042f * speed * speed - g * Mathf.Sin(pitch * Mathf.Deg2Rad) - (brake ? 2f : 0f);
                speed = Mathf.Clamp(speed + accel * dt, 0f, Vmax);
                yaw += g * Mathf.Tan(roll * Mathf.Deg2Rad) / Mathf.Max(speed, 30f) * Mathf.Rad2Deg * dt;

                Vector3 dir = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
                Vector3 vel = dir * speed;
                vy = Mathf.MoveTowards(vy, vel.y - stall * 25f, 30f * dt);
                pos += new Vector3(vel.x, vy, vel.z) * dt;

                // keep inside the playable sky
                float lim = WorldGenerator.Half + 2500f;
                if (Mathf.Abs(pos.x) > lim || Mathf.Abs(pos.z) > lim)
                {
                    float want = Mathf.Atan2(-pos.x, -pos.z) * Mathf.Rad2Deg;
                    yaw = Mathf.MoveTowardsAngle(yaw, want, 25f * dt);
                    if (HUD.Instance != null) HUD.Instance.ShowMessage("Turning back towards the island", 0.5f);
                }
                pos.y = Mathf.Min(pos.y, 1800f);

                // obstacles ahead (towers, the viaduct, hillsides)
                RaycastHit hit;
                Vector3 c = transform.position + Vector3.up * 3f;
                if (Physics.Raycast(c, new Vector3(vel.x, vy, vel.z).normalized, out hit, Mathf.Max(8f, speed * dt * 1.5f) + 24f, ~0, QueryTriggerInteraction.Ignore)
                    && !hit.collider.transform.IsChildOf(transform) && !(RideSystem.Current == this && hit.collider.transform.IsChildOf(seat)))
                {
                    if (hit.distance < 26f && hit.normal.y < 0.7f) { Crash("You crashed into " + (hit.collider.GetComponentInParent<Terrain>() != null ? "the hillside" : "a building")); return; }
                }

                float gr = GroundAt(pos.x, pos.z);
                if (pos.y <= gr + GroundClear)
                {
                    bool flat = Mathf.Abs(GroundAt(pos.x + 15f, pos.z) - GroundAt(pos.x - 15f, pos.z)) < 2f && Mathf.Abs(GroundAt(pos.x, pos.z + 15f) - GroundAt(pos.x, pos.z - 15f)) < 2f;
                    bool gentle = vy > -6f && Mathf.Abs(roll) < 15f && pitch > -6f && pitch < 14f;
                    bool water = gr <= WorldGenerator.WaterLevel + 0.01f && world.SampleHeight(pos.x, pos.z) < WorldGenerator.WaterLevel;
                    if (flat && gentle && !water)
                    {
                        airborne = false;
                        pos.y = gr + GroundClear;
                        pitch = Mathf.Max(0f, pitch);
                        roll = 0f;
                        if (HUD.Instance != null) HUD.Instance.ShowMessage("Touchdown!", 1.5f);
                    }
                    else { Crash(water ? "You ditched in the sea" : "You crashed"); return; }
                }
            }
            Apply();
        }

        void Crash(string why)
        {
            if (crashCooldown > 0f) return;
            crashCooldown = 3f;
            Vector3 at = transform.position;
            // the player is thrown clear at the crash site, then the wreck burns; the plane goes home
            if (RideSystem.Current == this && RideSystem.Instance != null)
            {
                Vector3 off = new Vector3(at.x + 40f, 0f, at.z);
                off.y = Mathf.Max(world.SampleHeight(off.x, off.z), WorldGenerator.WaterLevel) + 0.5f;
                RideSystem.Instance.ForceLeave(off, Quaternion.Euler(0f, yaw, 0f));
            }
            ResetHome();
            Explosion.Detonate(at + Vector3.up * 3f, 14f, 400f, 1800f, this);
            if (HUD.Instance != null) HUD.Instance.ShowMessage(why + " - the plane was towed back to the runway", 3f);
        }

        public void ResetHome()
        {
            pos = homePos;
            yaw = homeYaw;
            pitch = roll = speed = throttle = vy = 0f;
            airborne = false;
            Apply();
        }

        void Apply()
        {
            transform.SetPositionAndRotation(pos, Quaternion.Euler(-pitch, yaw, -roll));
        }

        /// <summary>For the automated test: airborne state and altitude above the ground.</summary>
        public bool Airborne { get { return airborne; } }
        public static float TestThrottle, TestPitch, TestRoll;
        public float Altitude { get { return pos.y - GroundAt(pos.x, pos.z); } }
    }
}
