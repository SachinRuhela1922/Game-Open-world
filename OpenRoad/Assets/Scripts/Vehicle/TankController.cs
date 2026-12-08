using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// A main battle tank the player can drive (parked at Fort Redstone). W/S drive, A/D turn the hull,
    /// the mouse swings the turret, LEFT CLICK fires the main gun (a shell that explodes where it lands),
    /// RIGHT CLICK the roof machine gun. It climbs over anything low, crushes cars and people in its way
    /// and shrugs off most bullets (the crew takes a tenth of the damage).
    /// </summary>
    public class TankController : Rideable, IArmedRide
    {
        public static readonly List<TankController> AllTanks = new List<TankController>();

        WorldGenerator world;
        MilitaryModels.TankParts parts;
        Transform seat;
        AudioSource engine;
        Vector3 pos;
        float yaw, speed, pitch, roll, turretYaw, gunPitch, reload, mgTimer, recoil, crushCooldown;
        Vector3 aimPoint;
        readonly Collider[] near = new Collider[24];

        public static float TestThrottle, TestTurn;
        public static bool TestFire;
        public int ShellsFired { get; private set; }

        public static TankController Spawn(WorldGenerator w, Transform parent, Vector3 at, float heading, Color paint)
        {
            MilitaryModels.TankParts p = MilitaryModels.Tank(parent, "Tank", paint);
            var t = p.Root.AddComponent<TankController>();
            Rigidbody rb = p.Root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            t.world = w;
            t.parts = p;
            t.pos = at;
            t.yaw = heading;
            t.seat = new GameObject("Hatch").transform;
            t.seat.SetParent(p.Turret, false);
            t.seat.localPosition = new Vector3(0.6f, 0.4f, -0.6f);
            t.engine = p.Root.AddComponent<AudioSource>();
            t.engine.clip = EngineClip();
            t.engine.loop = true;
            t.engine.spatialBlend = 1f;
            t.engine.minDistance = 8f;
            t.engine.maxDistance = 220f;
            t.engine.volume = 0f;
            t.engine.Play();
            t.Settle();
            AllTanks.Add(t);
            return t;
        }

        void OnDestroy() { AllTanks.Remove(this); }

        public override string Title { get { return "tank"; } }
        public override Transform Seat { get { return seat; } }
        public override float SpeedMs { get { return Mathf.Abs(speed); } }
        public override bool HidePlayer { get { return true; } }
        public override float CamScale { get { return 2.2f; } }
        public override float CamLift { get { return 2.6f; } }
        public override float Protection { get { return 0.9f; } }
        public override string BoardPrompt { get { return "Press  E  to drive the tank"; } }
        public override string RidePrompt
        {
            get { return Mathf.Abs(speed) < 0.5f && reload <= 0f && ShellsFired == 0 ? "W/S drive, A/D turn, MOUSE aims the turret, LEFT CLICK fires, RIGHT CLICK machine gun - E to get out" : ""; }
        }

        public Vector3 AimPoint { get { return aimPoint; } }
        public string WeaponText
        {
            get { return reload > 0f ? "MAIN GUN  reloading " + reload.ToString("0.0") + " s      [RMB] machine gun" : "MAIN GUN  READY  [LMB]      [RMB] machine gun"; }
        }

        public override bool CanBoardFrom(Vector3 p)
        {
            Vector3 d = p - transform.position;
            return Mathf.Abs(d.y) < 4f && new Vector2(d.x, d.z).magnitude < 6.5f;
        }

        public override bool TryLeave(out Vector3 at, out Quaternion rot, out string reason)
        {
            reason = "";
            rot = Quaternion.Euler(0f, yaw, 0f);
            at = Vector3.zero;
            if (Mathf.Abs(speed) > 1.5f) { reason = "Stop the tank first"; return false; }
            Vector3 side = transform.position - transform.right * 3.4f;
            at = world.GroundedPosition(side, 0.2f);
            return true;
        }

        public override void OnBoard()
        {
            if (CarCameraController.Instance != null) CarCameraController.Instance.HoldAim = true;
        }

        public override void OnLeave()
        {
            speed = 0f;
            if (CarCameraController.Instance != null) CarCameraController.Instance.HoldAim = false;
        }

        float GroundAt(float x, float z)
        {
            float g = world.SampleHeight(x, z);
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(x, pos.y + 3f, z), Vector3.down, out hit, 12f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
                g = Mathf.Max(g, hit.point.y);
            return g;
        }

        void Settle()
        {
            Quaternion h = Quaternion.Euler(0f, yaw, 0f);
            Vector3 f = h * Vector3.forward, r = h * Vector3.right;
            float gf = GroundAt(pos.x + f.x * 3f, pos.z + f.z * 3f), gb = GroundAt(pos.x - f.x * 3f, pos.z - f.z * 3f);
            float gr = GroundAt(pos.x + r.x * 1.6f, pos.z + r.z * 1.6f), gl = GroundAt(pos.x - r.x * 1.6f, pos.z - r.z * 1.6f);
            float wantY = Mathf.Max((gf + gb + gr + gl) * 0.25f, Mathf.Max(gf, gb) - 0.6f);
            pos.y = Mathf.Abs(pos.y - wantY) > 3f ? wantY : Mathf.MoveTowards(pos.y, wantY, 8f * Mathf.Max(Time.deltaTime, 0.02f));
            pitch = Mathf.Atan2(gb - gf, 6f) * Mathf.Rad2Deg;
            roll = Mathf.Atan2(gl - gr, 3.2f) * Mathf.Rad2Deg;
            transform.SetPositionAndRotation(pos, Quaternion.Euler(pitch, yaw, roll));
        }

        void Update()
        {
            if (world == null || PauseMenu.IsPaused) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            reload = Mathf.Max(0f, reload - dt);
            mgTimer -= dt;
            crushCooldown -= dt;

            float thr = 0f, turn = 0f;
            bool fire = false, mg = false;
            if (Aboard && !GameMenu.IsOpen)
            {
                if (GameInput.Held(KeyCode.W) || GameInput.Held(KeyCode.UpArrow)) thr += 1f;
                if (GameInput.Held(KeyCode.S) || GameInput.Held(KeyCode.DownArrow)) thr -= 1f;
                if (GameInput.Held(KeyCode.D) || GameInput.Held(KeyCode.RightArrow)) turn += 1f;
                if (GameInput.Held(KeyCode.A) || GameInput.Held(KeyCode.LeftArrow)) turn -= 1f;
                thr = Mathf.Clamp(thr + GameInput.TouchVertical + TestThrottle, -1f, 1f);
                turn = Mathf.Clamp(turn + GameInput.TouchHorizontal + TestTurn, -1f, 1f);
                fire = GameInput.MouseDown(0) || GameInput.TouchFire || TestFire;
                mg = GameInput.MouseHeld(1);
            }

            // Drive: slow to get going, pivot-steers on the spot
            float top = thr >= 0f ? 14f : 5f;
            float want = thr * top;
            speed = Mathf.MoveTowards(speed, want, (Mathf.Abs(want) > Mathf.Abs(speed) && Mathf.Sign(want) == Mathf.Sign(speed + 0.001f) ? 3.2f : 7f) * dt);
            yaw += turn * Mathf.Lerp(42f, 26f, Mathf.Abs(speed) / 14f) * dt * (speed < -0.5f ? -1f : 1f);
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            if (Mathf.Abs(speed) > 0.05f)
            {
                Vector3 step = fwd * speed * dt;
                Vector3 next = pos + step;
                // Walls and buildings stop it; low things (kerbs, fences under 1.2 m) it rolls over
                RaycastHit hit;
                Vector3 probe = pos + Vector3.up * 1.6f;
                if (Physics.BoxCast(probe, new Vector3(1.6f, 0.4f, 0.2f), fwd * Mathf.Sign(speed), out hit, Quaternion.Euler(0f, yaw, 0f), 3.6f + Mathf.Abs(step.magnitude), Layers.GroundMask, QueryTriggerInteraction.Ignore)
                    && !hit.collider.transform.IsChildOf(transform) && hit.collider.GetComponent<Terrain>() == null)
                {
                    speed *= -0.15f;
                    next = pos;
                }
                if (world.IsUnderwater(new Vector3(next.x, world.SampleHeight(next.x, next.z) + 0.5f, next.z)) || world.SampleHeight(next.x, next.z) < WorldGenerator.WaterLevel - 0.6f) { speed = 0f; next = pos; }
                pos = new Vector3(next.x, pos.y, next.z);
                Crush(fwd);
            }
            Settle();

            // Turret follows the camera (or rests forward when nobody is in it)
            aimPoint = Aboard ? VehicleGuns.CameraAimPoint(transform, 700f) : parts.Muzzle.position + transform.forward * 50f;
            Vector3 toAim = aimPoint - parts.Turret.position;
            Vector3 local = transform.InverseTransformDirection(toAim);
            float wantYaw = Aboard ? Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg : 0f;
            turretYaw = Mathf.MoveTowardsAngle(turretYaw, wantYaw, 55f * dt);
            parts.Turret.localRotation = Quaternion.Euler(0f, turretYaw, 0f);
            Vector3 gl = parts.Turret.InverseTransformDirection(aimPoint - parts.Gun.position);
            float wantPitch = Aboard ? Mathf.Clamp(-Mathf.Atan2(gl.y, new Vector2(gl.x, gl.z).magnitude) * Mathf.Rad2Deg, -18f, 9f) : 0f;
            gunPitch = Mathf.MoveTowards(gunPitch, wantPitch, 25f * dt);
            parts.Gun.localRotation = Quaternion.Euler(gunPitch, 0f, 0f);
            recoil = Mathf.MoveTowards(recoil, 0f, dt * 1.6f);
            parts.Barrel.localPosition = new Vector3(0f, 0f, -recoil);

            if (fire && reload <= 0f) FireMain();
            if (mg && mgTimer <= 0f)
            {
                mgTimer = 0.085f;
                Vector3 from = parts.Mg.position + parts.Turret.forward * 0.9f;
                VehicleGuns.MachineGun(from, (aimPoint - from).normalized, 400f, 22f, 0.012f, transform);
            }

            if (engine != null)
            {
                engine.volume = Aboard ? 0.55f + Mathf.Abs(speed) / 14f * 0.4f : 0f;
                engine.pitch = 0.75f + Mathf.Abs(speed) / 14f * 0.45f + Mathf.Abs(turn) * 0.08f;
            }
        }

        void FireMain()
        {
            reload = 2.2f;
            recoil = 0.55f;
            ShellsFired++;
            Vector3 from = parts.Muzzle.position;
            Vector3 dir = parts.Muzzle.forward;
            Vector3 toAim = aimPoint - from;
            if (toAim.sqrMagnitude > 1f && Vector3.Angle(dir, toAim) < 6f) dir = toAim.normalized;
            VehicleGuns.Shell(from, dir, 700f, transform);
            if (CarCameraController.Instance != null && Aboard) CarCameraController.Instance.Shake(0.7f);
            WantedSystem.Report(0.3f);
        }

        /// <summary>Cars and people in front of a moving tank are flattened.</summary>
        void Crush(Vector3 fwd)
        {
            if (Mathf.Abs(speed) < 2f || crushCooldown > 0f) return;
            Vector3 c = pos + fwd * Mathf.Sign(speed) * 3.6f + Vector3.up * 1f;
            int n = Physics.OverlapSphereNonAlloc(c, 2.2f, near, (1 << Layers.Traffic) | (1 << Layers.Pedestrian), QueryTriggerInteraction.Collide);
            for (int i = 0; i < n; i++)
            {
                Collider col = near[i];
                if (col == null) continue;
                NpcHitbox hb = col.GetComponent<NpcHitbox>();
                if (hb != null && hb.Owner != null && !hb.Owner.Dead) { hb.Owner.TakeHit(400f, col.transform.position, fwd, 12f, false); continue; }
                CarDamage cd = col.GetComponentInParent<CarDamage>();
                if (cd != null && !cd.Destroyed)
                {
                    cd.ApplyDamage(80f, col.transform.position, false);
                    crushCooldown = 0.25f;
                    if (CarCameraController.Instance != null && Aboard) CarCameraController.Instance.Shake(0.3f);
                }
            }
        }

        static AudioClip engineClip;

        /// <summary>Low diesel rumble with track clatter.</summary>
        public static AudioClip EngineClip()
        {
            if (engineClip != null) return engineClip;
            const int rate = 22050;
            int n = rate * 2;
            var d = new float[n];
            var rnd = new System.Random(77);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float noise = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.08f;
                float firing = Mathf.Sin(2f * Mathf.PI * 32f * t) * 0.35f + Mathf.Sin(2f * Mathf.PI * 64f * t) * 0.18f + Mathf.Sin(2f * Mathf.PI * 16f * t) * 0.2f;
                float clank = Mathf.Repeat(t, 0.125f) < 0.012f ? noise * 0.35f : 0f;
                d[i] = Mathf.Clamp((firing * (0.7f + lp * 0.6f) + lp * 0.5f + clank) * 0.7f, -1f, 1f);
            }
            engineClip = AudioClip.Create("TankEngine", n, 1, rate, false);
            engineClip.SetData(d, 0);
            return engineClip;
        }
    }
}
