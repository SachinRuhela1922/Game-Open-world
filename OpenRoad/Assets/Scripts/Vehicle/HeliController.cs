using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// A helicopter the player can fly (helipad beside the airport runway). Arcade hover flight:
    /// Space climb / Left Shift descend, W/S nose down-forward / back, A/D turn, E to step off once
    /// it has landed. Touching down gently lands it; hitting something fast crashes it and it is
    /// brought back to its pad.
    /// </summary>
    public class HeliController : Rideable, IArmedRide
    {
        public static HeliController Instance { get; private set; }
        static readonly ModelSpec Spec = new ModelSpec("Vehicles/Rides/helicopter", Fit.Length, 12f) { Cull = 0.004f };

        WorldGenerator world;
        Transform seat, rotor;
        AudioSource sound;
        Vector3 pos, vel, homePos;
        float yaw, homeYaw, pitch, roll, spin, crashCooldown, gunTimer, rocketTimer;
        bool airborne;
        /// <summary>The army's attack helicopter: minigun (LMB) and rocket pods (RMB).</summary>
        public bool Armed { get; private set; }
        int rocketSide;
        public static bool TestGun;
        public int RoundsFired { get; private set; }

        public static HeliController Spawn(WorldGenerator w, Transform parent, Vector3 at, float heading) { return Spawn(w, parent, at, heading, false); }

        public static HeliController Spawn(WorldGenerator w, Transform parent, Vector3 at, float heading, bool armed)
        {
            var go = new GameObject(armed ? "Army_AttackHelicopter" : "Player_Helicopter");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, heading, 0f));
            GameObject model = RealisticAssets.Spawn(Spec, go.transform, at, Quaternion.Euler(0f, heading, 0f));
            if (model != null)
            {
                LODGroup lod = model.GetComponent<LODGroup>();
                if (lod != null) Destroy(lod);
                if (armed) MilitaryModels.Tint(model, new Color(0.42f, 0.48f, 0.3f));
            }
            else
            {
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(body.GetComponent<Collider>());
                body.transform.SetParent(go.transform, false);
                body.transform.localPosition = new Vector3(0f, 1.6f, 0f);
                body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                body.transform.localScale = new Vector3(2.4f, 4.5f, 2.4f);
                body.GetComponent<Renderer>().sharedMaterial = BuildingKit.Painted(new Color(0.85f, 0.85f, 0.88f));
            }
            var h = go.AddComponent<HeliController>();
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            h.world = w;
            h.Armed = armed;
            if (armed)
            {
                // stub wings with rocket pods and a chin gun
                Material dark = BuildingKit.Painted(new Color(0.16f, 0.18f, 0.12f));
                for (int s = -1; s <= 1; s += 2)
                {
                    GameObject wing = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(wing.GetComponent<Collider>());
                    wing.transform.SetParent(go.transform, false);
                    wing.transform.localPosition = new Vector3(s * 1.5f, 1.3f, 0.3f);
                    wing.transform.localScale = new Vector3(1.6f, 0.12f, 0.8f);
                    wing.GetComponent<Renderer>().sharedMaterial = dark;
                    GameObject pod = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Destroy(pod.GetComponent<Collider>());
                    pod.transform.SetParent(go.transform, false);
                    pod.transform.localPosition = new Vector3(s * 2.1f, 1.05f, 0.4f);
                    pod.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    pod.transform.localScale = new Vector3(0.45f, 0.8f, 0.45f);
                    pod.GetComponent<Renderer>().sharedMaterial = dark;
                }
                GameObject chin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(chin.GetComponent<Collider>());
                chin.transform.SetParent(go.transform, false);
                chin.transform.localPosition = new Vector3(0f, 0.55f, 3.4f);
                chin.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                chin.transform.localScale = new Vector3(0.14f, 0.7f, 0.14f);
                chin.GetComponent<Renderer>().sharedMaterial = BuildingKit.Steel;
            }
            h.homePos = h.pos = at;
            h.homeYaw = h.yaw = heading;
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                if (t.name.Contains("Cylinder_Material.001")) { h.rotor = t; break; }
            h.seat = new GameObject("PilotSeat").transform;
            h.seat.SetParent(go.transform, false);
            h.seat.localPosition = new Vector3(0f, 1.2f, 1.5f);
            h.sound = go.AddComponent<AudioSource>();
            h.sound.clip = PoliceHeli.RotorClip();
            h.sound.loop = true;
            h.sound.spatialBlend = 1f;
            h.sound.minDistance = 20f;
            h.sound.maxDistance = 500f;
            h.sound.rolloffMode = AudioRolloffMode.Linear;
            h.sound.volume = 0f;
            h.sound.Play();
            if (!armed) Instance = h;
            h.Apply();
            w.Landmarks.Add(new MapLandmark { Name = armed ? "Attack helicopter" : "Helicopter", Pos = new Vector2(at.x, at.z), Kind = 4 });
            return h;
        }

        public override string Title { get { return Armed ? "attack helicopter" : "helicopter"; } }
        public override float Protection { get { return Armed ? 0.6f : 0f; } }

        Vector3 GunDir { get { return Quaternion.Euler(9f, 0f, 0f) * Vector3.forward; } }

        public Vector3 AimPoint
        {
            get
            {
                Vector3 from = transform.TransformPoint(new Vector3(0f, 0.5f, 4.2f));
                Vector3 dir = transform.TransformDirection(GunDir);
                RaycastHit h;
                if (VehicleGuns.Cast(from, dir, 600f, transform, out h)) return h.point;
                return from + dir * 600f;
            }
        }

        public string WeaponText { get { return Armed ? "MINIGUN [LMB]     ROCKETS [RMB]     ALT " + Mathf.RoundToInt(Altitude) + " m" : null; } }
        public override Transform Seat { get { return seat; } }
        public override float SpeedMs { get { return vel.magnitude; } }
        public override bool HidePlayer { get { return true; } }
        public override float CamScale { get { return 3.4f; } }
        public override float CamLift { get { return 3.5f; } }
        public override string BoardPrompt { get { return Armed ? "Press  E  to fly the attack helicopter" : "Press  E  to fly the helicopter"; } }
        public override string RidePrompt
        {
            get { return !airborne && vel.magnitude < 1f ? "SPACE climb, SHIFT descend, W/S forward/back, A/D turn - E to step off" : ""; }
        }

        public override bool CanBoardFrom(Vector3 p)
        {
            if (airborne) return false;
            Vector3 d = p - transform.position;
            return Mathf.Abs(d.y) < 4f && new Vector2(d.x, d.z).magnitude < 9f;
        }

        public override bool TryLeave(out Vector3 at, out Quaternion rot, out string reason)
        {
            reason = "";
            rot = Quaternion.Euler(0f, yaw, 0f);
            at = Vector3.zero;
            if (airborne || vel.magnitude > 1.5f) { reason = "Land first"; return false; }
            Vector3 side = transform.position - transform.right * 3.5f;
            at = new Vector3(side.x, Ground(side.x, side.z) + 0.3f, side.z);
            RaycastHit hit;
            if (Physics.Raycast(at + Vector3.up * 10f, Vector3.down, out hit, 20f, ~0, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform))
                at = hit.point + Vector3.up * 0.2f;
            return true;
        }

        float Ground(float x, float z)
        {
            float g = world.SampleHeight(x, z);
            RaycastHit hit;
            Vector3 from = new Vector3(x, pos.y + 2f, z);
            if (Physics.Raycast(from, Vector3.down, out hit, 400f, Layers.GroundMask, QueryTriggerInteraction.Ignore) && !hit.collider.transform.IsChildOf(transform))
                g = Mathf.Max(g, hit.point.y);
            return Mathf.Max(g, WorldGenerator.WaterLevel);
        }

        public static float TestLift, TestForward;

        void Update()
        {
            if (world == null) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (crashCooldown > 0f) crashCooldown -= dt;

            float lift = 0f, fwd = 0f, turn = 0f;
            if (Aboard && !PauseMenu.IsPaused)
            {
                if (GameInput.Held(KeyCode.Space) || GameInput.Held(KeyCode.UpArrow)) lift += 1f;
                if (GameInput.Held(KeyCode.LeftShift) || GameInput.Held(KeyCode.DownArrow)) lift -= 1f;
                if (GameInput.Held(KeyCode.W)) fwd += 1f;
                if (GameInput.Held(KeyCode.S)) fwd -= 1f;
                if (GameInput.Held(KeyCode.D)) turn += 1f;
                if (GameInput.Held(KeyCode.A)) turn -= 1f;
                lift += TestLift;
                fwd += TestForward;
            }
            spin = Mathf.MoveTowards(spin, Aboard ? 1f : 0f, dt * (Aboard ? 0.5f : 0.2f));
            if (Armed && Aboard && !PauseMenu.IsPaused && !GameMenu.IsOpen)
            {
                gunTimer -= dt;
                rocketTimer -= dt;
                Vector3 aim = AimPoint;
                if ((GameInput.MouseHeld(0) || TestGun) && gunTimer <= 0f)
                {
                    gunTimer = 0.05f;
                    RoundsFired++;
                    Vector3 from = transform.TransformPoint(new Vector3(0f, 0.5f, 4.2f));
                    VehicleGuns.MachineGun(from, (aim - from).normalized, 600f, 26f, 0.014f, transform);
                }
                if (GameInput.MouseDown(1) && rocketTimer <= 0f)
                {
                    rocketTimer = 0.35f;
                    rocketSide = -rocketSide == 0 ? 1 : -rocketSide;
                    Vector3 from = transform.TransformPoint(new Vector3(rocketSide * 2.1f, 1.05f, 1.4f));
                    Rocket.Launch(from, (aim - from).normalized, transform, 85f + vel.magnitude, 1.2f);
                    WeaponAudio.PlayAt(WeaponAudio.RocketLaunch(), from, 1f, 0.6f, 1.15f, 12f);
                }
            }
            if (rotor != null) rotor.Rotate(0f, 1600f * spin * dt, 0f, Space.Self);
            if (sound != null) { sound.volume = spin * 0.9f; sound.pitch = 0.8f + spin * 0.25f + Mathf.Abs(lift) * 0.05f; }

            if (spin < 0.6f) lift = Mathf.Min(lift, 0f);   // rotor still spinning up

            yaw += turn * 70f * dt;
            pitch = Mathf.MoveTowards(pitch, fwd * 14f, 30f * dt);
            roll = Mathf.MoveTowards(roll, -turn * 10f * Mathf.Clamp01(vel.magnitude / 15f), 30f * dt);

            Quaternion head = Quaternion.Euler(0f, yaw, 0f);
            Vector3 wantH = head * Vector3.forward * fwd * 42f;
            Vector3 h = new Vector3(vel.x, 0f, vel.z);
            h = Vector3.MoveTowards(h, airborne ? wantH : Vector3.zero, (airborne ? 9f : 20f) * dt);
            float vy = Mathf.MoveTowards(vel.y, lift * 9f, 10f * dt);
            if (!airborne && vy < 0f) vy = 0f;
            vel = new Vector3(h.x, vy, h.z);
            pos += vel * dt;

            float g = Ground(pos.x, pos.z);
            if (airborne)
            {
                // obstacles in the way
                RaycastHit hit;
                if (vel.magnitude > 2f && Physics.SphereCast(transform.position + Vector3.up * 1.5f, 2.5f, vel.normalized, out hit, vel.magnitude * dt + 3f, ~0, QueryTriggerInteraction.Ignore)
                    && !hit.collider.transform.IsChildOf(transform) && hit.collider.GetComponentInParent<PlayerCharacterController>() == null)
                {
                    if (vel.magnitude > 14f) { Crash("You crashed the helicopter"); return; }
                    pos -= vel * dt;
                    vel *= -0.3f;
                }
                if (pos.y <= g)
                {
                    bool water = g <= WorldGenerator.WaterLevel + 0.01f && world.SampleHeight(pos.x, pos.z) < WorldGenerator.WaterLevel;
                    if (water) { Crash("You ditched in the sea"); return; }
                    if (vel.y < -7f || h.magnitude > 16f) { Crash("Hard landing - the helicopter is wrecked"); return; }
                    airborne = false;
                    pos.y = g;
                    vel = Vector3.zero;
                    if (HUD.Instance != null && Aboard) HUD.Instance.ShowMessage("Landed", 1.2f);
                }
                pos.y = Mathf.Min(pos.y, 1200f);
                float lim = WorldGenerator.Half + 1500f;
                pos.x = Mathf.Clamp(pos.x, -lim, lim);
                pos.z = Mathf.Clamp(pos.z, -lim, lim);
            }
            else
            {
                pos.y = g;
                if (vy > 0.5f) { airborne = true; pos.y = g + 0.1f; }
            }
            Apply();
        }

        void Crash(string why)
        {
            if (crashCooldown > 0f) return;
            crashCooldown = 3f;
            Vector3 at = transform.position;
            if (RideSystem.Current == this && RideSystem.Instance != null)
            {
                Vector3 off = new Vector3(at.x + 12f, 0f, at.z);
                off.y = Mathf.Max(world.SampleHeight(off.x, off.z), WorldGenerator.WaterLevel) + 0.5f;
                RideSystem.Instance.ForceLeave(off, Quaternion.Euler(0f, yaw, 0f));
            }
            pos = homePos;
            yaw = homeYaw;
            vel = Vector3.zero;
            pitch = roll = 0f;
            airborne = false;
            Apply();
            Explosion.Detonate(at + Vector3.up * 1.5f, 10f, 260f, 1600f, this);
            if (HUD.Instance != null) HUD.Instance.ShowMessage(why + " - a new one waits at the helipad", 3f);
        }

        void Apply()
        {
            transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, yaw, roll));
        }

        public bool Airborne { get { return airborne; } }
        public float Altitude { get { return pos.y - world.SampleHeight(pos.x, pos.z); } }
    }
}
