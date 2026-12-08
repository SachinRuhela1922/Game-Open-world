using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// The rest of the police response on top of the chasing cars: officers on foot who jump out near
    /// a player on foot (1 star: they try to cuff you, 2+: they shoot), roadblocks across the road
    /// ahead from 3 stars, and a helicopter with a spotlight and a marksman from 4 stars.
    /// </summary>
    public class PoliceForce : MonoBehaviour
    {
        public static PoliceForce Instance { get; private set; }

        WorldGenerator world;
        readonly List<NpcWalker> officers = new List<NpcWalker>();
        readonly HashSet<PoliceCar> deployed = new HashSet<PoliceCar>();
        readonly List<GameObject> blocks = new List<GameObject>();
        PoliceHeli heli;
        float blockCooldown = 10f, footCooldown, calmTimer, noCarTimer;

        public void Init(WorldGenerator w)
        {
            Instance = this;
            world = w;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public int OfficerCount { get { return officers.Count; } }
        public bool HeliActive { get { return heli != null; } }
        public int RoadblockCount { get { return blocks.Count / 2; } }

        void Update()
        {
            WantedSystem ws = WantedSystem.Instance;
            if (ws == null || PauseMenu.IsPaused) return;
            float dt = Time.deltaTime;
            int stars = ws.Stars;
            Vector3 p = ws.PlayerPos;
            officers.RemoveAll(o => o == null || o.Dead);

            if (stars == 0)
            {
                calmTimer += dt;
                if (calmTimer > 6f) StandDown();
                return;
            }
            calmTimer = 0f;

            // --- officers on foot
            footCooldown -= dt;
            if (GameInput.IsOnFoot && footCooldown <= 0f && officers.Count < 2 + stars && NpcManager.Instance != null)
            {
                bool sent = false;
                foreach (PoliceCar c in ws.Cops)
                {
                    if (c == null || c.Leaving || deployed.Contains(c)) continue;
                    if (Vector3.Distance(c.transform.position, p) > 45f) continue;
                    deployed.Add(c);
                    footCooldown = 4f;
                    for (int k = 0; k < 2; k++) SpawnOfficer(c.transform.position + c.transform.right * (k == 0 ? -2.2f : 2.2f));
                    sent = true;
                    break;
                }
                // No patrol car can reach (alleys, parks, rooftops): officers come running on foot
                noCarTimer = sent ? 0f : noCarTimer + dt;
                if (!sent && noCarTimer > 7f && officers.Count == 0 && !Interiors.IsInside)
                {
                    noCarTimer = 0f;
                    footCooldown = 6f;
                    Vector3 dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
                    for (int k = 0; k < 2; k++) SpawnOfficer(p + dir * (32f + k * 3f) + Vector3.Cross(dir, Vector3.up) * (k * 2.5f));
                    if (HUD.Instance != null) HUD.Instance.ShowMessage("Police on foot are closing in!", 2f);
                }
            }

            // --- roadblocks ahead of a driving player
            blockCooldown -= dt;
            if (stars >= 3 && blockCooldown <= 0f && !GameInput.IsOnFoot && RideSystem.Current == null)
            {
                blockCooldown = 40f;
                TryRoadblock(p);
            }
            for (int i = blocks.Count - 1; i >= 0; i--)
                if (blocks[i] == null || Vector3.Distance(blocks[i].transform.position, p) > 450f) { if (blocks[i] != null) Destroy(blocks[i]); blocks.RemoveAt(i); }

            // --- the helicopter
            if (stars >= 4 && heli == null)
            {
                Vector3 from = p + new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f)).normalized * 350f;
                from.y = (world != null ? world.SampleHeight(from.x, from.z) : p.y) + 80f;
                heli = PoliceHeli.Create(from);
            }
            if (heli != null && stars < 4) heli.Leave();
        }

        void StandDown()
        {
            foreach (NpcWalker o in officers) if (o != null && !o.Dead && NpcManager.Instance != null) NpcManager.Instance.Despawn(o);
            officers.Clear();
            deployed.Clear();
            foreach (GameObject b in blocks) if (b != null) Destroy(b);
            blocks.Clear();
            if (heli != null) heli.Leave();
        }

        void SpawnOfficer(Vector3 at)
        {
            if (world != null) at = world.GroundedPosition(at, 0f);
            NpcWalker w = NpcManager.Instance.SpawnScripted(at, Quaternion.identity, new Officer());
            if (w == null) return;
            w.SetHealth(110f);
            RadarContact.Mark(w.gameObject, RadarContact.Police, "Police officer");
            // Police cap
            GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(cap.GetComponent<Collider>());
            cap.transform.SetParent(w.transform, false);
            cap.transform.localPosition = new Vector3(0f, w.Height - 0.02f, 0.02f);
            cap.transform.localScale = new Vector3(0.24f, 0.05f, 0.26f);
            cap.GetComponent<Renderer>().sharedMaterial = BuildingKit.Painted(new Color(0.05f, 0.08f, 0.2f));
            GameObject peak = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(peak.GetComponent<Collider>());
            peak.transform.SetParent(cap.transform, false);
            peak.transform.localPosition = new Vector3(0f, -0.4f, 0.55f);
            peak.transform.localScale = new Vector3(0.9f, 0.3f, 0.4f);
            peak.GetComponent<Renderer>().sharedMaterial = BuildingKit.Painted(new Color(0.03f, 0.03f, 0.05f));
            officers.Add(w);
        }

        void TryRoadblock(Vector3 p)
        {
            CarController car = VehicleInteraction.Instance != null ? VehicleInteraction.Instance.PlayerCar : null;
            if (car == null || world == null || world.RoadIndex == null) return;
            Vector3 v = Compat.GetVelocity(car.Body);
            v.y = 0f;
            if (v.magnitude < 8f) return;
            Vector3 ahead = p + v.normalized * Mathf.Clamp(v.magnitude * 7f, 120f, 240f);
            RoadPath road;
            int idx;
            float dist;
            if (!world.RoadIndex.FindNearest(ahead, 50f, out road, out idx, out dist)) return;
            if (world.InTunnel(road.Points[idx].x, road.Points[idx].z, 0f)) return;
            Vector3 q, f;
            road.Sample(road.Distances[idx], out q, out f);
            f.y = 0f;
            f.Normalize();
            Vector3 right = new Vector3(f.z, 0f, -f.x);
            var rng = new System.Random();
            for (int s = -1; s <= 1; s += 2)
            {
                Vector3 at = q + right * s * road.HalfWidth * 0.45f + Vector3.up * 0.3f;
                Quaternion rot = Quaternion.LookRotation(right * s + f * 0.3f, Vector3.up);
                GameObject go = PoliceCar.Build(rng, at, rot);
                if (go == null) continue;
                PoliceCar pc = go.GetComponent<PoliceCar>();
                pc.Parked = true;
                Rigidbody rb = go.GetComponent<Rigidbody>();
                if (rb != null) rb.isKinematic = true;
                blocks.Add(go);
                if (NpcManager.Instance != null && officers.Count < 8) SpawnOfficer(at - f * 4f + right * s * 1.5f);
            }
            if (HUD.Instance != null) HUD.Instance.ShowMessage("Police roadblock ahead!", 2.5f);
        }

        // ------------------------------------------------------------------ officers

        /// <summary>1 star: run up and cuff the player (busted when they stand still next to them). 2+: shoot.</summary>
        class Officer : NpcBrain
        {
            readonly Hostile gun = new Hostile(Vector3.zero, 1f) { Range = 40f, Accuracy = 0.26f, Damage = 6f, Leash = false };
            float cuff;

            public override bool Drive(NpcWalker w, float dt, ref Vector3 move, ref float wantSpeed)
            {
                WantedSystem ws = WantedSystem.Instance;
                if (ws == null || ws.Stars == 0) { wantSpeed = 0f; return true; }
                if (ws.Stars >= 2 || !GameInput.IsOnFoot) return gun.Drive(w, dt, ref move, ref wantSpeed);
                Vector3 to = ws.PlayerPos - w.transform.position;
                to.y = 0f;
                float d = to.magnitude;
                if (d > 0.01f) w.transform.rotation = Quaternion.RotateTowards(w.transform.rotation, Quaternion.LookRotation(to / d), 300f * dt);
                if (d > 1.6f) { move = to / d * 4.2f; wantSpeed = 4.2f; cuff = 0f; return true; }
                wantSpeed = 0f;
                cuff += dt;
                if (HUD.Instance != null && cuff > 0.3f) HUD.Instance.ShowMessage("\"Hands where I can see them!\"  - run!", 0.4f);
                if (cuff > 2.2f && PlayerHealth.Instance != null) { cuff = 0f; PlayerHealth.Instance.Busted(); }
                return true;
            }
        }

        // ------------------------------------------------------------------ siren

        static AudioClip siren;

        /// <summary>A two-tone wail, 4 s loop.</summary>
        public static AudioClip SirenClip()
        {
            if (siren != null) return siren;
            const int rate = 22050;
            int n = rate * 4;
            var d = new float[n];
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float sweep = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * t / 4f);   // up and down once per loop
                float f = 650f + 650f * sweep;
                phase += 2f * Mathf.PI * f / rate;
                float s = Mathf.Sin(phase) + 0.35f * Mathf.Sin(phase * 2f) + 0.15f * Mathf.Sin(phase * 3f);
                d[i] = (float)System.Math.Tanh(s * 1.3f) * 0.6f;
            }
            siren = AudioClip.Create("Siren", n, 1, rate, false);
            siren.SetData(d, 0);
            return siren;
        }
    }

    /// <summary>The police helicopter: circles the player, searchlight on them, a marksman in the door.</summary>
    public class PoliceHeli : MonoBehaviour
    {
        static readonly ModelSpec HeliSpec = new ModelSpec("Vehicles/Rides/helicopter", Fit.Length, 12f) { Cull = 0.004f };

        Transform rotor;
        Light searchlight;
        AudioSource sound;
        CarDamage damage;
        bool leaving, falling;
        float angle, shotTimer = 3f, life;
        /// <summary>An army gunship (Fort Redstone) rather than the police: olive, rockets, no wanted stars.</summary>
        public bool Army { get; private set; }
        int shots;
        Vector3 vel;

        public static PoliceHeli Create(Vector3 pos) { return Create(pos, false); }

        public static PoliceHeli Create(Vector3 pos, bool army)
        {
            var root = new GameObject(army ? "ArmyGunship" : "PoliceHeli");
            root.transform.position = pos;
            GameObject model = RealisticAssets.Spawn(HeliSpec, root.transform, pos, Quaternion.identity);
            Bounds b = new Bounds(Vector3.zero, new Vector3(2.5f, 3f, 12f));
            if (model != null)
            {
                RealisticAssets.TryGetBounds(HeliSpec, out b);
                LODGroup lod = model.GetComponent<LODGroup>();
                if (lod != null) Destroy(lod);
                if (army) MilitaryModels.Tint(model, new Color(0.42f, 0.48f, 0.3f));
            }
            else
            {
                GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                body.transform.SetParent(root.transform, false);
                body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                body.transform.localScale = new Vector3(2.2f, 4f, 2.2f);
                body.GetComponent<Renderer>().sharedMaterial = BuildingKit.Painted(new Color(0.1f, 0.12f, 0.2f));
                Destroy(body.GetComponent<Collider>());
            }
            var h = root.AddComponent<PoliceHeli>();
            h.Army = army;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                if (t.name.Contains("Cylinder_Material.001")) { h.rotor = t; break; }
            BoxCollider box = root.AddComponent<BoxCollider>();
            box.center = b.center;
            box.size = new Vector3(Mathf.Max(2f, b.size.x * 0.5f), b.size.y * 0.6f, b.size.z * 0.7f);
            Layers.SetLayerRecursive(root, Layers.Traffic);
            h.damage = root.AddComponent<CarDamage>();
            h.damage.SetMaxHealth(army ? 650f : 450f);
            RadarContact.Mark(root, army ? RadarContact.Enemy : RadarContact.Police, army ? "Gunship" : "Police helicopter", true);

            var lg = new GameObject("Searchlight");
            lg.transform.SetParent(root.transform, false);
            lg.transform.localPosition = new Vector3(0f, -0.8f, 2.5f);
            h.searchlight = lg.AddComponent<Light>();
            h.searchlight.type = LightType.Spot;
            h.searchlight.spotAngle = 22f;
            h.searchlight.range = 140f;
            h.searchlight.intensity = 0f;
            h.searchlight.color = new Color(1f, 0.97f, 0.88f);
            h.searchlight.shadows = LightShadows.None;

            h.sound = root.AddComponent<AudioSource>();
            h.sound.clip = RotorClip();
            h.sound.loop = true;
            h.sound.spatialBlend = 1f;
            h.sound.minDistance = 25f;
            h.sound.maxDistance = 600f;
            h.sound.rolloffMode = AudioRolloffMode.Linear;
            h.sound.volume = 0.8f;
            h.sound.Play();
            if (HUD.Instance != null) HUD.Instance.ShowMessage(army ? "ARMY GUNSHIP INCOMING!" : "Police helicopter incoming!", 2.5f);
            return h;
        }

        public void Leave() { leaving = true; }

        void Update()
        {
            if (PauseMenu.IsPaused) return;
            float dt = Time.deltaTime;
            life += dt;
            if (rotor != null) rotor.Rotate(0f, 1500f * dt, 0f, Space.Self);
            WantedSystem ws = WantedSystem.Instance;
            Vector3 p = Army ? MissionSystem.PlayerPos : (ws != null ? ws.PlayerPos : transform.position);

            if (falling)
            {
                vel += Physics.gravity * dt;
                transform.position += vel * dt;
                transform.Rotate(0f, 220f * dt, 0f, Space.World);
                float g = WorldGenerator.Instance != null ? WorldGenerator.Instance.SampleHeight(transform.position.x, transform.position.z) : 0f;
                if (transform.position.y <= g + 1f || Physics.Raycast(transform.position, Vector3.down, 1.5f, Layers.GroundMask, QueryTriggerInteraction.Ignore))
                {
                    Explosion.Detonate(transform.position, 10f, 200f, 9000f, this);
                    Destroy(gameObject);
                }
                return;
            }
            if (damage != null && damage.Destroyed)
            {
                falling = true;
                vel = transform.forward * 8f;
                if (sound != null) sound.Stop();
                if (searchlight != null) searchlight.enabled = false;
                if (!Army) WantedSystem.Report(4f);
                return;
            }

            Vector3 want;
            if (leaving)
            {
                Vector3 away = transform.position - p;
                away.y = 0f;
                want = transform.position + away.normalized * 60f + Vector3.up * 30f;
                if (Vector3.Distance(transform.position, p) > 700f || life > 600f) { Destroy(gameObject); return; }
            }
            else
            {
                angle += dt * 0.35f;
                float ground = WorldGenerator.Instance != null ? WorldGenerator.Instance.SampleHeight(p.x, p.z) : p.y;
                want = p + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * 42f;
                want.y = Mathf.Max(p.y, ground) + 38f;
            }
            Vector3 to = want - transform.position;
            Vector3 desired = Vector3.ClampMagnitude(to * 0.6f, 38f);
            vel = Vector3.MoveTowards(vel, desired, 14f * dt);
            transform.position += vel * dt;
            Vector3 look = leaving ? vel : (p - transform.position);
            look.y = 0f;
            if (look.sqrMagnitude > 0.1f)
            {
                Quaternion yaw = Quaternion.LookRotation(look.normalized, Vector3.up);
                Vector3 localV = Quaternion.Inverse(yaw) * vel;
                Quaternion tilt = Quaternion.Euler(Mathf.Clamp(localV.z * 0.8f, -15f, 15f), 0f, Mathf.Clamp(-localV.x * 0.8f, -15f, 15f));
                transform.rotation = Quaternion.Slerp(transform.rotation, yaw * tilt, dt * 2f);
            }

            // Searchlight at night
            float night = DayNightCycle.Instance != null ? DayNightCycle.Instance.NightFactor : 0f;
            searchlight.intensity = night * 40f;
            if (!leaving) searchlight.transform.rotation = Quaternion.LookRotation(p - searchlight.transform.position);

            // The marksman
            shotTimer -= dt;
            if (!leaving && shotTimer <= 0f)
            {
                shotTimer = Army ? Random.Range(0.9f, 1.5f) : Random.Range(2.2f, 3.4f);
                float d = Vector3.Distance(transform.position, p);
                shots++;
                if (Army && shots % 5 == 0 && d < 220f)
                {
                    // a rocket, aimed a little off so it can be dodged
                    Vector3 from = transform.position + Vector3.down * 1.4f + transform.forward * 3f;
                    Vector3 target = p + new Vector3(Random.Range(-5f, 5f), 0.5f, Random.Range(-5f, 5f));
                    Rocket.Launch(from, (target - from).normalized, transform, 70f, 1f);
                    WeaponAudio.PlayAt(WeaponAudio.RocketLaunch(), from, 1f, 1f, 1.1f, 15f);
                }
                else if (d < (Army ? 160f : 110f)) Hostile.FireAt(transform.position + Vector3.down * 1.2f + transform.right * 1.4f, p, d * 0.45f, Army ? 80f : 60f, Army ? 0.32f : 0.3f, Army ? 9f : 10f, true);
            }
        }

        static AudioClip rotorClip;

        public static AudioClip RotorClip()
        {
            if (rotorClip != null) return rotorClip;
            const int rate = 22050;
            int n = rate * 2;
            var d = new float[n];
            var rnd = new System.Random(77);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float blade = Mathf.Repeat(t * 11f, 1f);          // 11 blade passes a second (integer -> loops)
                float thump = Mathf.Exp(-blade * 14f);
                lp += ((float)(rnd.NextDouble() * 2.0 - 1.0) - lp) * 0.08f;
                d[i] = (float)System.Math.Tanh((thump * 1.3f + Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.25f) * (0.6f + lp * 2.5f) + lp * 0.8f) * 0.7f;
            }
            rotorClip = AudioClip.Create("Rotor", n, 1, rate, false);
            rotorClip.SetData(d, 0);
            return rotorClip;
        }
    }
}
