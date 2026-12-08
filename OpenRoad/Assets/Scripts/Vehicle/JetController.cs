using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// A fighter jet (Fort Redstone's airstrip). Arcade flight like the airliner but far quicker and more
    /// agile: W/S throttle, A/D roll, UP/DOWN arrows pitch, SPACE wheel brakes on the ground.
    /// LEFT CLICK fires the cannon, RIGHT CLICK an air-to-ground missile (four, reloaded on landing).
    /// Lifts off at ~170 km/h; crashing sends it back to its parking spot.
    /// </summary>
    public class JetController : Rideable, IArmedRide
    {
        public static readonly List<JetController> AllJets = new List<JetController>();

        WorldGenerator world;
        MilitaryModels.JetParts parts;
        Transform seat;
        AudioSource sound;
        Vector3 pos, homePos;
        float homeYaw, yaw, pitch, roll, speed, throttle, vy, crashCooldown, gunTimer, missileTimer;
        bool airborne;
        int missiles = 4, nextPylon;

        const float Vr = 48f, Vstall = 36f, Vmax = 270f;

        public static float TestThrottle, TestPitch, TestRoll;
        public static bool TestGun, TestMissile;
        public int MissilesFired { get; private set; }

        public static JetController Spawn(WorldGenerator w, Transform parent, Vector3 at, float heading, Color paint)
        {
            MilitaryModels.JetParts p = MilitaryModels.Jet(parent, "FighterJet", paint);
            var j = p.Root.AddComponent<JetController>();
            Rigidbody rb = p.Root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            j.world = w;
            j.parts = p;
            j.homePos = j.pos = at;
            j.homeYaw = j.yaw = heading;
            j.seat = new GameObject("Cockpit").transform;
            j.seat.SetParent(p.Root.transform, false);
            j.seat.localPosition = new Vector3(0f, 2.2f, 3.6f);
            j.sound = p.Root.AddComponent<AudioSource>();
            j.sound.clip = EngineClip();
            j.sound.loop = true;
            j.sound.spatialBlend = 1f;
            j.sound.minDistance = 25f;
            j.sound.maxDistance = 1200f;
            j.sound.rolloffMode = AudioRolloffMode.Linear;
            j.sound.dopplerLevel = 0.5f;
            j.sound.volume = 0f;
            j.sound.Play();
            j.Apply();
            AllJets.Add(j);
            return j;
        }

        void OnDestroy() { AllJets.Remove(this); }

        public override string Title { get { return "fighter jet"; } }
        public override Transform Seat { get { return seat; } }
        public override float SpeedMs { get { return speed; } }
        public override bool HidePlayer { get { return true; } }
        public override float CamScale { get { return 3.2f; } }
        public override float CamLift { get { return 3.2f; } }
        public override float Protection { get { return 0.6f; } }
        public override string BoardPrompt { get { return "Press  E  to fly the fighter jet"; } }
        public override string RidePrompt
        {
            get
            {
                if (!airborne && speed < 2f) return "W throttle, A/D steer, UP arrow to lift off at " + Mathf.RoundToInt(Vr * 3.6f) + " km/h, LMB cannon, RMB missile - E to get out";
                if (airborne && speed < Vstall + 8f) return "STALL WARNING - throttle up, nose down!";
                return "";
            }
        }

        public bool Airborne { get { return airborne; } }
        public float Altitude { get { return pos.y - GroundAt(pos.x, pos.z); } }

        public Vector3 AimPoint
        {
            get
            {
                Vector3 from = parts.Nose.position;
                Vector3 dir = transform.forward;
                RaycastHit h;
                if (VehicleGuns.Cast(from + dir * 2f, dir, 900f, transform, out h)) return h.point;
                return from + dir * 900f;
            }
        }

        public string WeaponText { get { return "CANNON [LMB]     MISSILES " + missiles + " [RMB]     " + Mathf.RoundToInt(speed * 3.6f) + " km/h   ALT " + Mathf.RoundToInt(Altitude) + " m"; } }

        public override bool CanBoardFrom(Vector3 p)
        {
            if (airborne) return false;
            Vector3 d = p - transform.position;
            return Mathf.Abs(d.y) < 5f && new Vector2(d.x, d.z).magnitude < 9f;
        }

        public override bool TryLeave(out Vector3 at, out Quaternion rot, out string reason)
        {
            reason = "";
            rot = Quaternion.Euler(0f, yaw, 0f);
            at = Vector3.zero;
            if (airborne || speed > 2f) { reason = "Land and stop the jet first"; return false; }
            at = world.GroundedPosition(transform.position - transform.right * 6f + transform.forward * 2f, 0.2f);
            return true;
        }

        public override void OnBoard() { throttle = 0f; }
        public override void OnLeave() { throttle = 0f; }

        float GroundAt(float x, float z)
        {
            float g = world.SampleHeight(x, z);
            if (WorldLayout.InArmyBase(x, z, 0f)) g = Mathf.Max(g, WorldLayout.ArmyBaseY + 0.06f);
            if (WorldLayout.InAirport(x, z, 0f)) g = Mathf.Max(g, WorldLayout.AirportY + 0.08f);
            return Mathf.Max(g, WorldGenerator.WaterLevel);
        }

        void Update()
        {
            if (world == null || PauseMenu.IsPaused) return;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (crashCooldown > 0f) crashCooldown -= dt;
            gunTimer -= dt;
            missileTimer -= dt;

            float thrIn = 0f, rollIn = 0f, pitchIn = 0f;
            bool brake = false, gun = false, missile = false;
            if (Aboard && !GameMenu.IsOpen)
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
                gun = GameInput.MouseHeld(0) || GameInput.TouchFire || TestGun;
                missile = GameInput.MouseDown(1) || TestMissile;
            }
            throttle = Mathf.Clamp01(throttle + thrIn * 0.7f * dt);
            if (!Aboard) throttle = 0f;

            const float g = 9.81f;
            if (!airborne)
            {
                float accel = throttle * 16f - 0.3f - speed * 0.006f - (brake || !Aboard ? 6f : 0f);
                speed = Mathf.Max(0f, speed + accel * dt);
                yaw += rollIn * Mathf.Lerp(30f, 4f, Mathf.Clamp01(speed / 40f)) * Mathf.Clamp01(speed / 2f) * dt;
                roll = Mathf.MoveTowards(roll, 0f, 40f * dt);
                float wantPitch = speed > Vr && pitchIn > 0.1f ? 11f : 0f;
                pitch = Mathf.MoveTowards(pitch, wantPitch, 10f * dt);
                Vector3 f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                // Hangars, walls and parked aircraft stop a taxiing jet
                RaycastHit hit;
                if (speed > 0.5f && Physics.SphereCast(transform.position + Vector3.up * 2f, 1.6f, f, out hit, 8f + speed * dt, ~(1 << Layers.Pedestrian), QueryTriggerInteraction.Ignore)
                    && !hit.collider.transform.IsChildOf(transform) && hit.collider.GetComponent<Terrain>() == null)
                {
                    if (speed > 25f) { Crash("You crashed the jet"); return; }
                    speed = 0f;
                }
                pos += f * speed * dt;
                float gr = GroundAt(pos.x, pos.z);
                pos.y = gr;
                vy = 0f;
                if (speed > Vr && pitch > 7f) { airborne = true; vy = 3f; }
                if (Mathf.Abs(gr - GroundAt(pos.x + f.x * 12f, pos.z + f.z * 12f)) > 2.5f && speed > 10f) Crash("You ran off the airstrip");
            }
            else
            {
                roll += rollIn * 150f * dt;
                if (Mathf.Abs(rollIn) < 0.1f) roll = Mathf.MoveTowards(roll, 0f, 60f * dt);
                roll = Mathf.Clamp(roll, -85f, 85f);
                pitch += pitchIn * 48f * dt;
                pitch = Mathf.Clamp(pitch, -60f, 60f);
                float stall = Mathf.Clamp01((Vstall - speed) / 10f);
                if (stall > 0f) pitch = Mathf.MoveTowards(pitch, -25f, 25f * stall * dt);

                float accel = throttle * 26f - 0.00036f * speed * speed - g * Mathf.Sin(pitch * Mathf.Deg2Rad) - (brake ? 6f : 0f);
                speed = Mathf.Clamp(speed + accel * dt, 0f, Vmax);
                yaw += g * 1.6f * Mathf.Tan(roll * Mathf.Deg2Rad) / Mathf.Max(speed, 35f) * Mathf.Rad2Deg * dt;

                Vector3 dir = Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
                Vector3 vel = dir * speed;
                vy = Mathf.MoveTowards(vy, vel.y - stall * 20f, 45f * dt);
                pos += new Vector3(vel.x, vy, vel.z) * dt;

                float lim = WorldGenerator.Half + 2500f;
                if (Mathf.Abs(pos.x) > lim || Mathf.Abs(pos.z) > lim)
                {
                    float want = Mathf.Atan2(-pos.x, -pos.z) * Mathf.Rad2Deg;
                    yaw = Mathf.MoveTowardsAngle(yaw, want, 40f * dt);
                    if (HUD.Instance != null) HUD.Instance.ShowMessage("Turning back towards the island", 0.5f);
                }
                pos.y = Mathf.Min(pos.y, 2500f);

                RaycastHit hit;
                Vector3 c = transform.position + Vector3.up * 1.9f;
                Vector3 mv = new Vector3(vel.x, vy, vel.z);
                if (mv.sqrMagnitude > 1f && Physics.SphereCast(c, 1.2f, mv.normalized, out hit, speed * dt * 1.5f + 8f, ~((1 << Layers.Pedestrian) | (1 << Layers.Ragdoll)), QueryTriggerInteraction.Ignore)
                    && !hit.collider.transform.IsChildOf(transform) && hit.normal.y < 0.75f)
                {
                    Crash("You flew into " + (hit.collider.GetComponentInParent<Terrain>() != null ? "the hillside" : "something solid"));
                    return;
                }

                float gr = GroundAt(pos.x, pos.z);
                if (pos.y <= gr)
                {
                    bool flat = Mathf.Abs(GroundAt(pos.x + 12f, pos.z) - GroundAt(pos.x - 12f, pos.z)) < 1.5f && Mathf.Abs(GroundAt(pos.x, pos.z + 12f) - GroundAt(pos.x, pos.z - 12f)) < 1.5f;
                    bool gentle = vy > -7f && Mathf.Abs(roll) < 18f && pitch > -6f && pitch < 16f && speed < 110f;
                    bool water = gr <= WorldGenerator.WaterLevel + 0.01f && world.SampleHeight(pos.x, pos.z) < WorldGenerator.WaterLevel;
                    if (flat && gentle && !water)
                    {
                        airborne = false;
                        pos.y = gr;
                        pitch = Mathf.Max(0f, pitch);
                        roll = 0f;
                        missiles = 4;
                        foreach (Transform p in parts.Pylons) p.gameObject.SetActive(true);
                        if (HUD.Instance != null) HUD.Instance.ShowMessage("Touchdown! Missiles reloaded", 1.5f);
                    }
                    else { Crash(water ? "You ditched in the sea" : "You crashed the jet"); return; }
                }
            }

            // Weapons
            if (gun && gunTimer <= 0f)
            {
                gunTimer = 0.055f;
                Vector3 from = parts.Nose.position + transform.forward * 2.5f + transform.right * 0.6f;
                VehicleGuns.MachineGun(from, (AimPoint - from).normalized, 900f, 30f, 0.008f, transform);
            }
            if (missile && missileTimer <= 0f && missiles > 0)
            {
                missileTimer = 0.6f;
                missiles--;
                MissilesFired++;
                Transform py = parts.Pylons[nextPylon % parts.Pylons.Length];
                nextPylon++;
                py.gameObject.SetActive(false);
                Vector3 from = py.position + transform.forward * 3f - transform.up * 0.4f;
                Vector3 dir = (AimPoint - from).normalized;
                Rocket.Launch(from, dir, transform, Mathf.Max(90f, speed + 70f), 1.6f);
                WeaponAudio.PlayAt(WeaponAudio.RocketLaunch(), from, 1f, 0.6f, 1.1f, 15f);
            }

            // Gear, afterburner, engine sound
            parts.Gear.gameObject.SetActive(!airborne || Altitude < 25f);
            float burn = Aboard ? throttle : 0f;
            if (parts.Afterburner != null) parts.Afterburner.intensity = burn > 0.75f ? Random.Range(3f, 5f) * (burn - 0.6f) : 0f;
            if (burn > 0.8f && Random.value < 0.6f) CombatFX.EmitFire(parts.Exhaust.position - transform.forward * 0.6f, Random.Range(0.5f, 0.9f), -transform.forward * (speed * 0.3f + 6f), 0.07f);
            if (sound != null)
            {
                sound.volume = Aboard ? 0.35f + throttle * 0.6f : 0f;
                sound.pitch = 0.7f + throttle * 0.6f + speed / Vmax * 0.3f;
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
                Vector3 off = new Vector3(at.x + 30f, 0f, at.z);
                off.y = Mathf.Max(world.SampleHeight(off.x, off.z), WorldGenerator.WaterLevel) + 0.5f;
                RideSystem.Instance.ForceLeave(off, Quaternion.Euler(0f, yaw, 0f));
            }
            ResetHome();
            Explosion.Detonate(at + Vector3.up * 2f, 12f, 380f, 2000f, this);
            if (HUD.Instance != null) HUD.Instance.ShowMessage(why + " - a new jet waits at Fort Redstone", 3f);
        }

        public void ResetHome()
        {
            pos = homePos;
            yaw = homeYaw;
            pitch = roll = speed = throttle = vy = 0f;
            airborne = false;
            missiles = 4;
            foreach (Transform p in parts.Pylons) p.gameObject.SetActive(true);
            Apply();
        }

        void Apply()
        {
            transform.SetPositionAndRotation(pos, Quaternion.Euler(-pitch, yaw, -roll));
        }

        static AudioClip engineClip;

        /// <summary>Jet roar: rumbling noise with a turbine whine on top.</summary>
        static AudioClip EngineClip()
        {
            if (engineClip != null) return engineClip;
            const int rate = 22050;
            int n = rate * 2;
            var d = new float[n];
            var rnd = new System.Random(91);
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float noise = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp += (noise - lp) * 0.25f;
                lp2 += (lp - lp2) * 0.05f;
                // whole number of cycles in 2 s so the loop is seamless
                float whine = Mathf.Sin(2f * Mathf.PI * 1850f * t) * 0.05f + Mathf.Sin(2f * Mathf.PI * 920f * t) * 0.04f;
                d[i] = Mathf.Clamp(lp * 0.45f + lp2 * 1.2f + whine, -1f, 1f) * 0.8f;
            }
            engineClip = AudioClip.Create("JetEngine", n, 1, rate, false);
            engineClip.SetData(d, 0);
            return engineClip;
        }
    }
}
