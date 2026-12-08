using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// Wanted level (1-5 stars). Killing people, blowing up cars and police cars raises it; police cars
    /// with flashing light bars come from the roads round the player and chase and ram. Keep away from
    /// every police car long enough and the stars drop one by one; stand still next to one and you are busted.
    /// </summary>
    public class WantedSystem : MonoBehaviour
    {
        public static WantedSystem Instance { get; private set; }

        public int Stars { get; private set; }
        float heat, calm, bust, spawnCooldown, blink;
        WorldGenerator world;
        CarController car;
        PlayerCharacterController character;
        readonly List<PoliceCar> cops = new List<PoliceCar>();
        public List<PoliceCar> Cops { get { return cops; } }
        Text starsText;
        System.Random rng = new System.Random(911);

        public static void Report(float points)
        {
            if (Instance != null) Instance.AddCrime(points);
        }

        public void Init(WorldGenerator w, CarController playerCar, PlayerCharacterController ch)
        {
            Instance = this;
            world = w;
            car = playerCar;
            character = ch;
            gameObject.AddComponent<PoliceForce>().Init(w);
            Canvas canvas = UIFactory.CreateCanvas("WantedCanvas", 11);
            canvas.transform.SetParent(transform, false);
            starsText = UIFactory.CreateText(canvas.transform, "Stars", "", 44, TextAnchor.UpperRight, new Color(1f, 0.85f, 0.25f), new Vector2(1f, 1f), new Vector2(-40f, -24f), new Vector2(420f, 60f));
            starsText.rectTransform.pivot = new Vector2(1f, 1f);
            Outline o = starsText.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.8f);
            o.effectDistance = new Vector2(2f, -2f);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public void AddCrime(float points)
        {
            heat += points;
            int s = Mathf.Clamp(1 + Mathf.FloorToInt((heat - 0.01f) / 3f), 1, 5);
            if (s > Stars)
            {
                Stars = s;
                if (HUD.Instance != null) HUD.Instance.ShowMessage(Stars == 1 ? "The police are after you!" : "Wanted level " + Stars, 2f);
            }
            calm = 0f;
        }

        public void Clear()
        {
            Stars = 0;
            heat = 0f;
            calm = 0f;
            foreach (PoliceCar c in cops) if (c != null) c.Leave();
        }

        /// <summary>Where the player is: the ride, the character on foot or the car.</summary>
        public Vector3 PlayerPos
        {
            get
            {
                if (RideSystem.Current != null) return RideSystem.Current.transform.position;
                if (GameInput.IsOnFoot && character != null) return character.transform.position;
                return car != null ? car.transform.position : Vector3.zero;
            }
        }

        float PlayerSpeed
        {
            get
            {
                if (RideSystem.Current != null) return RideSystem.Current.SpeedMs;
                if (GameInput.IsOnFoot && character != null) return character.PlanarSpeed;
                return car != null ? car.SpeedKmh / 3.6f : 0f;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            Vector3 p = PlayerPos;

            // tidy up: wrecked or departed police cars
            for (int i = cops.Count - 1; i >= 0; i--)
            {
                PoliceCar c = cops[i];
                if (c == null) { cops.RemoveAt(i); continue; }
                CarDamage dmg = c.GetComponent<CarDamage>();
                if (dmg != null && dmg.Destroyed)
                {
                    cops.RemoveAt(i);
                    c.enabled = false;
                    Destroy(c.gameObject, 45f);
                    AddCrime(4f);
                    continue;
                }
                if (c.Leaving && (Vector3.Distance(c.transform.position, p) > 260f || c.LeaveTime > 25f))
                {
                    cops.RemoveAt(i);
                    Destroy(c.gameObject);
                }
            }

            int wanted = Stars == 0 ? 0 : Mathf.Min(Stars + (Stars >= 3 ? 1 : 0), 5);
            int chasing = 0;
            foreach (PoliceCar c in cops) if (!c.Leaving) chasing++;
            spawnCooldown -= dt;
            if (chasing < wanted && spawnCooldown <= 0f)
            {
                spawnCooldown = 3.5f;
                SpawnCop(p);
            }

            if (Stars > 0)
            {
                bool seen = false;
                bool close = false;
                foreach (PoliceCar c in cops)
                {
                    if (c.Leaving) continue;
                    float d = Vector3.Distance(c.transform.position, p);
                    if (d < 150f) seen = true;
                    if (d < 7f) close = true;
                }
                calm = seen ? 0f : calm + dt;
                if (calm > 9f + Stars * 4f)
                {
                    calm = 0f;
                    Stars--;
                    heat = Mathf.Max(0f, (Stars - 1) * 3f + 1f);
                    if (Stars == 0)
                    {
                        heat = 0f;
                        foreach (PoliceCar c in cops) c.Leave();
                        if (HUD.Instance != null) HUD.Instance.ShowMessage("You lost the police", 2f);
                    }
                }
                bust = close && PlayerSpeed < 1.5f ? bust + dt : 0f;
                if (bust > 3f)
                {
                    bust = 0f;
                    if (PlayerHealth.Instance != null) PlayerHealth.Instance.Busted();
                    else Clear();
                }
            }

            // stars: filled ones blink while the police have lost sight of you
            blink += dt;
            string filled = new string('★', Stars), empty = new string('☆', 5 - Stars);
            bool dim = Stars > 0 && calm > 0.5f && Mathf.Repeat(blink, 0.8f) < 0.4f;
            starsText.text = Stars == 0 ? "" : (dim ? "<color=#FFFFFF55>" + filled + "</color>" : filled) + "<color=#FFFFFF66>" + empty + "</color>";
        }

        void SpawnCop(Vector3 p)
        {
            if (world == null) return;
            Camera cam = Camera.main;
            Vector3 camFwd = cam != null ? cam.transform.forward : Vector3.forward;
            var cand = new List<KeyValuePair<Vector3, Vector3>>();
            foreach (RoadPath r in world.Roads)
            {
                if (r.BoundsMax.x < p.x - 320f || r.BoundsMin.x > p.x + 320f || r.BoundsMax.y < p.z - 320f || r.BoundsMin.y > p.z + 320f) continue;
                for (int i = 0; i < r.Count - 1; i += 6)
                {
                    Vector3 q = r.Points[i];
                    float d = Vector3.Distance(q, p);
                    if (d < 150f || d > 300f) continue;
                    if (world.InTunnel(q.x, q.z, 0f)) continue;
                    Vector3 to = (q - p).normalized;
                    if (Vector3.Dot(to, camFwd) > 0.5f) continue;   // not right in front of the camera
                    cand.Add(new KeyValuePair<Vector3, Vector3>(q, r.Points[i + 1] - q));
                }
            }
            if (cand.Count == 0) return;
            var pick = cand[rng.Next(cand.Count)];
            Vector3 dir = (p - pick.Key);
            dir.y = 0f;
            GameObject go = PoliceCar.Build(rng, pick.Key + Vector3.up * 0.6f, Quaternion.LookRotation(dir.normalized, Vector3.up));
            if (go == null) return;
            go.transform.SetParent(transform, true);
            cops.Add(go.GetComponent<PoliceCar>());
        }
    }

    /// <summary>A police car: realistic car body, flashing light bar, drives at the player and rams.</summary>
    public class PoliceCar : MonoBehaviour
    {
        Rigidbody rb;
        Renderer[] red, blue;
        float flash, stuck, reverse, yaw;
        public bool Leaving { get; private set; }
        public float LeaveTime { get; private set; }
        /// <summary>Parked across the road in a roadblock: lights on, not driving.</summary>
        public bool Parked;
        AudioSource siren;

        public static GameObject Build(System.Random rng, Vector3 pos, Quaternion rot)
        {
            ModelSpec spec = RealisticTraffic.PickCar(rng);
            GameObject go = null;
            Bounds b = new Bounds(new Vector3(0f, 0.75f, 0f), new Vector3(1.9f, 1.5f, 4.6f));
            if (spec != null)
            {
                go = RealisticAssets.Spawn(spec, null, pos, rot);
                if (go != null)
                {
                    RealisticAssets.TryGetBounds(spec, out b);
                    LODGroup lod = go.GetComponent<LODGroup>();
                    if (lod != null) Object.Destroy(lod);
                }
            }
            if (go == null)
            {
                Vector3 half;
                go = CarBuilder.BuildTrafficCar(0, 3, out half);
                go.transform.SetPositionAndRotation(pos, rot);
                b = new Bounds(new Vector3(0f, half.y, 0f), half * 2f);
                foreach (Collider c in go.GetComponentsInChildren<Collider>()) Object.Destroy(c);
                Rigidbody old = go.GetComponent<Rigidbody>();
                if (old != null) Object.Destroy(old);
            }
            go.name = "PoliceCar";
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, b.size.y * 0.5f + 0.1f, 0f);
            box.size = new Vector3(b.size.x * 0.96f, b.size.y * 0.85f, b.size.z * 0.98f);

            var pc = go.AddComponent<PoliceCar>();
            RadarContact.Mark(go, RadarContact.Police, "Police car");
            // light bar on the roof
            Material redM = MaterialLibrary.Emissive("Police_Red", new Color(1f, 0.1f, 0.1f), new Color(4f, 0.2f, 0.2f));
            Material blueM = MaterialLibrary.Emissive("Police_Blue", new Color(0.1f, 0.3f, 1f), new Color(0.3f, 0.8f, 4.5f));
            float top = b.size.y + 0.05f;
            pc.red = new Renderer[1];
            pc.blue = new Renderer[1];
            for (int s = -1; s <= 1; s += 2)
            {
                GameObject lamp = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(lamp.GetComponent<Collider>());
                lamp.transform.SetParent(go.transform, false);
                lamp.transform.localPosition = new Vector3(s * 0.35f, top, -0.1f);
                lamp.transform.localScale = new Vector3(0.6f, 0.16f, 0.25f);
                Renderer r = lamp.GetComponent<Renderer>();
                r.sharedMaterial = s < 0 ? redM : blueM;
                if (s < 0) pc.red[0] = r; else pc.blue[0] = r;
            }
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.Destroy(bar.GetComponent<Collider>());
            bar.transform.SetParent(go.transform, false);
            bar.transform.localPosition = new Vector3(0f, top - 0.08f, -0.1f);
            bar.transform.localScale = new Vector3(1.4f, 0.06f, 0.3f);
            bar.GetComponent<Renderer>().sharedMaterial = BuildingKit.Steel;
            for (int s = -1; s <= 1; s += 2)
                BuildingKit.Sign(go.transform, "POLICE", go.transform.TransformPoint(new Vector3(s * (b.size.x * 0.5f + 0.03f), b.size.y * 0.45f, 0f)),
                    go.transform.rotation * Quaternion.Euler(0f, s * 90f, 0f), 0.32f, new Color(0.2f, 0.35f, 0.9f));

            Layers.SetLayerRecursive(go, Layers.Traffic);
            pc.rb = go.AddComponent<Rigidbody>();
            pc.rb.mass = 1500f;
            pc.rb.interpolation = RigidbodyInterpolation.Interpolate;
            pc.rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;
            pc.rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Compat.SetDamping(pc.rb, 0.1f, 2f);
            go.AddComponent<CarDamage>().SetMaxHealth(160f);
            pc.yaw = rot.eulerAngles.y;
            pc.siren = go.AddComponent<AudioSource>();
            pc.siren.clip = PoliceForce.SirenClip();
            pc.siren.loop = true;
            pc.siren.spatialBlend = 1f;
            pc.siren.minDistance = 12f;
            pc.siren.maxDistance = 260f;
            pc.siren.rolloffMode = AudioRolloffMode.Linear;
            pc.siren.volume = 0.55f;
            pc.siren.time = (float)rng.NextDouble() * 3f;
            pc.siren.Play();
            return go;
        }

        public void Leave()
        {
            Leaving = true;
        }

        void Update()
        {
            flash += Time.deltaTime;
            bool phase = Mathf.Repeat(flash, 0.5f) < 0.25f;
            if (red != null && red[0] != null) red[0].enabled = phase;
            if (blue != null && blue[0] != null) blue[0].enabled = !phase;
            if (Leaving) LeaveTime += Time.deltaTime;
            if (siren != null)
            {
                bool on = !Leaving && !PauseMenu.IsPaused;
                CarDamage cd = GetComponent<CarDamage>();
                if (cd != null && cd.Destroyed) on = false;
                if (on && !siren.isPlaying) siren.Play();
                else if (!on && siren.isPlaying) siren.Stop();
            }
        }

        void FixedUpdate()
        {
            if (rb == null || WantedSystem.Instance == null || Parked) return;
            float dt = Time.fixedDeltaTime;
            Vector3 pos = rb.position;
            Vector3 target = WantedSystem.Instance.PlayerPos;
            Vector3 to = target - pos;
            to.y = 0f;
            float dist = to.magnitude;
            if (Leaving) to = -to;

            bool grounded = Physics.Raycast(pos + Vector3.up * 1f, Vector3.down, 2.2f, ~(1 << gameObject.layer), QueryTriggerInteraction.Ignore);
            Vector3 fwd = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            float angle = Vector3.SignedAngle(fwd, to.sqrMagnitude > 0.01f ? to.normalized : fwd, Vector3.up);
            float speedNow = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z).magnitude;

            float want;
            if (Leaving) want = 22f;
            else if (dist > 40f) want = 33f;
            else want = Mathf.Lerp(5f, 26f, dist / 40f);
            if (Mathf.Abs(angle) > 70f) want = Mathf.Min(want, 11f);

            // stuck against something: back up and turn
            if (reverse > 0f)
            {
                reverse -= dt;
                want = -7f;
            }
            else if (grounded && speedNow < 1.2f && want > 4f)
            {
                stuck += dt;
                if (stuck > 1.8f) { reverse = 1.4f; stuck = 0f; }
            }
            else stuck = 0f;

            float turn = Mathf.Clamp(angle, -1f, 1f) * Mathf.Min(Mathf.Abs(angle), 75f) * Mathf.Clamp01(speedNow / 5f + 0.25f);
            yaw += Mathf.Clamp(turn, -75f, 75f) * dt;
            rb.MoveRotation(Quaternion.Euler(0f, yaw, 0f));

            if (grounded)
            {
                Vector3 f = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                float cur = Vector3.Dot(rb.linearVelocity, f);
                float next = Mathf.MoveTowards(cur, want, (want > cur ? 9f : 14f) * dt);
                Vector3 v = f * next;
                rb.linearVelocity = new Vector3(v.x, rb.linearVelocity.y, v.z);
            }
        }
    }
}
