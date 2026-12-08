using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>One thing to do inside a mission (go somewhere, take out enemies, lose the police...).</summary>
    public abstract class MissionStep
    {
        public string Text;
        /// <summary>Seconds allowed for this step (0 = no limit).</summary>
        public float TimeLimit;
        public virtual void Begin(MissionSystem ms) { }
        /// <summary>0 = still going, 1 = done, -1 = failed (set Fail first).</summary>
        public abstract int Tick(MissionSystem ms, float dt);
        public virtual void End(MissionSystem ms) { }
        public string Fail;
        /// <summary>Where the marker and the GPS point, if anywhere.</summary>
        public virtual bool Target(out Vector3 p) { p = Vector3.zero; return false; }
        public System.Action OnDone;
    }

    public class Mission
    {
        public string Title;
        public int Reward;
        public bool Story;
        public string Intro;
        public readonly List<MissionStep> Steps = new List<MissionStep>();
        public System.Action OnPassed;
    }

    /// <summary>
    /// Story missions (started at the contact's yellow marker), side jobs from the phone (J): taxi,
    /// courier, street race, gang hit. Shows the objective, timer and a marker + GPS route to the target.
    /// </summary>
    public class MissionSystem : MonoBehaviour
    {
        public static MissionSystem Instance { get; private set; }

        public Mission Active { get; private set; }
        public int StepIndex { get; private set; }
        public ServicePoint Contact { get; private set; }
        public const int StoryCount = 8;

        WorldGenerator world;
        Text objective, timerText, banner;
        float stepTime, bannerTimer, contactCheck;
        GameObject marker, contactMarker;
        System.Random rng = new System.Random();
        readonly List<GameObject> spawned = new List<GameObject>();

        public void Init(WorldGenerator w)
        {
            Instance = this;
            world = w;
            Canvas canvas = UIFactory.CreateCanvas("MissionCanvas", 13);
            canvas.transform.SetParent(transform, false);
            objective = UIFactory.CreateText(canvas.transform, "Objective", "", 30, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0f), new Vector2(0f, 230f), new Vector2(1400f, 50f));
            Shadow(objective);
            timerText = UIFactory.CreateText(canvas.transform, "Timer", "", 40, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.3f), new Vector2(0.5f, 1f), new Vector2(0f, -130f), new Vector2(400f, 60f));
            Shadow(timerText);
            banner = UIFactory.CreateText(canvas.transform, "Banner", "", 72, TextAnchor.MiddleCenter, new Color(1f, 0.75f, 0.15f), new Vector2(0.5f, 0.5f), new Vector2(0f, 200f), new Vector2(1600f, 220f));
            Shadow(banner);
            PickContact();
        }

        static void Shadow(Text t)
        {
            Outline o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.85f);
            o.effectDistance = new Vector2(2f, -2f);
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>The story contact: the restaurant nearest the starting point.</summary>
        void PickContact()
        {
            Vector3 home = world != null ? world.SpawnPosition : Vector3.zero;
            Contact = Services.Nearest(home, ServiceKind.Restaurant);
        }

        public static Vector3 PlayerPos
        {
            get
            {
                if (WantedSystem.Instance != null) return WantedSystem.Instance.PlayerPos;
                return VehicleInteraction.Instance != null && VehicleInteraction.Instance.PlayerTransform != null ? VehicleInteraction.Instance.PlayerTransform.position : Vector3.zero;
            }
        }

        public static bool InCar { get { return !GameInput.IsOnFoot && RideSystem.Current == null; } }

        public void ShowBanner(string text, float seconds)
        {
            banner.text = text;
            bannerTimer = seconds;
        }

        // ------------------------------------------------------------------ running missions

        public bool Begin(Mission m)
        {
            if (Active != null) { if (HUD.Instance != null) HUD.Instance.ShowMessage("Finish or cancel the current mission first (J)", 2.5f); return false; }
            Active = m;
            StepIndex = -1;
            ShowBanner("<size=40>" + (m.Story ? "STORY  " + (Career.Story + 1) + "/" + StoryCount : "JOB") + "</size>\n" + m.Title, 3f);
            if (!string.IsNullOrEmpty(m.Intro) && HUD.Instance != null) HUD.Instance.ShowMessage(m.Intro, 6f);
            NextStep();
            return true;
        }

        void NextStep()
        {
            if (StepIndex >= 0 && StepIndex < Active.Steps.Count)
            {
                MissionStep old = Active.Steps[StepIndex];
                old.End(this);
                if (old.OnDone != null) old.OnDone();
            }
            StepIndex++;
            if (Active == null) return;
            if (StepIndex >= Active.Steps.Count) { Pass(); return; }
            MissionStep s = Active.Steps[StepIndex];
            stepTime = 0f;
            s.Begin(this);
        }

        void Pass()
        {
            Mission m = Active;
            Cleanup();
            Career.Add(m.Reward, m.Title);
            if (m.Story) Career.Story++;
            else Career.JobsDone++;
            if (m.OnPassed != null) m.OnPassed();
            ShowBanner("MISSION PASSED\n<size=46><color=#7CFF7C>+$" + m.Reward + "</color></size>", 4f);
            UIFactory.PlayClick();
            if (m.Story && Career.Story >= StoryCount) ShowBanner("STORY COMPLETE\n<size=40>You run this island now.</size>", 6f);
            if (GameBootstrap.Instance != null) GameBootstrap.Instance.SaveGame(false);
        }

        public void Fail(string why)
        {
            if (Active == null) return;
            Cleanup();
            ShowBanner("MISSION FAILED\n<size=40><color=#FFFFFF>" + why + "</color></size>", 4f);
        }

        public void Cancel()
        {
            if (Active == null) return;
            Fail("Cancelled");
        }

        void Cleanup()
        {
            if (Active != null && StepIndex >= 0 && StepIndex < Active.Steps.Count) Active.Steps[StepIndex].End(this);
            Active = null;
            objective.text = "";
            timerText.text = "";
            if (marker != null) marker.SetActive(false);
            if (GpsRoute.Instance != null) GpsRoute.Instance.ClearWaypoint();
            foreach (GameObject g in spawned) if (g != null) Destroy(g);
            spawned.Clear();
        }

        public void Track(GameObject g) { if (g != null) spawned.Add(g); }

        void Update()
        {
            float dt = Time.deltaTime;
            if (bannerTimer > 0f)
            {
                bannerTimer -= Time.unscaledDeltaTime;
                Color c = banner.color;
                c.a = Mathf.Clamp01(bannerTimer * 1.5f);
                banner.color = c;
                if (bannerTimer <= 0f) banner.text = "";
            }
            if (PauseMenu.IsPaused) return;

            UpdateContact(dt);
            if (Active == null) return;
            if (PlayerHealth.Instance != null && PlayerHealth.Instance.Down) return;

            MissionStep s = Active.Steps[StepIndex];
            stepTime += dt;
            objective.text = s.Text;
            if (s.TimeLimit > 0f)
            {
                float left = Mathf.Max(0f, s.TimeLimit - stepTime);
                timerText.text = Mathf.FloorToInt(left / 60f) + ":" + Mathf.FloorToInt(left % 60f).ToString("00");
                timerText.color = left < 15f ? new Color(1f, 0.3f, 0.25f) : new Color(1f, 0.85f, 0.3f);
                if (left <= 0f) { Fail("Out of time"); return; }
            }
            else timerText.text = "";

            Vector3 tp;
            if (s.Target(out tp))
            {
                if (marker == null) marker = MakeBeam(new Color(1f, 0.8f, 0.1f), "MissionMarker");
                marker.SetActive(true);
                marker.transform.position = tp;
                if (GpsRoute.Instance != null && (!GpsRoute.Instance.HasWaypoint || (GpsRoute.Instance.Waypoint - new Vector2(tp.x, tp.z)).sqrMagnitude > 4f))
                    GpsRoute.Instance.SetWaypoint(new Vector2(tp.x, tp.z));
            }
            else if (marker != null) marker.SetActive(false);

            int r = s.Tick(this, dt);
            if (r < 0) Fail(string.IsNullOrEmpty(s.Fail) ? "Failed" : s.Fail);
            else if (r > 0) { UIFactory.PlayClick(); NextStep(); }
        }

        /// <summary>The yellow story marker at the contact (only while no mission runs).</summary>
        void UpdateContact(float dt)
        {
            bool show = Active == null && Contact != null && Career.Story < StoryCount;
            if (contactMarker == null && show) contactMarker = MakeBeam(new Color(1f, 0.9f, 0.2f), "StoryContact");
            if (contactMarker != null)
            {
                contactMarker.SetActive(show);
                if (show) contactMarker.transform.position = Contact.Entrance + Contact.Facing * Vector3.forward * 3f;
            }
            if (!show) return;
            contactCheck -= dt;
            if (contactCheck > 0f) return;
            contactCheck = 0.2f;
            Vector3 p = PlayerPos, c = Contact.Entrance + Contact.Facing * Vector3.forward * 3f;
            if (new Vector2(p.x - c.x, p.z - c.z).magnitude < 3.5f && Mathf.Abs(p.y - c.y) < 4f)
            {
                if (HUD.Instance != null) HUD.Instance.ShowMessage("Press  J  then 1 to start the story mission:  " + StoryTitle(Career.Story), 0.5f);
            }
        }

        public bool AtContact
        {
            get
            {
                if (Contact == null) return false;
                Vector3 p = PlayerPos, c = Contact.Entrance + Contact.Facing * Vector3.forward * 3f;
                return new Vector2(p.x - c.x, p.z - c.z).magnitude < 6f && Mathf.Abs(p.y - c.y) < 5f;
            }
        }

        public static GameObject MakeBeam(Color c, string name)
        {
            var root = new GameObject(name);
            GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(beam.GetComponent<Collider>());
            beam.transform.SetParent(root.transform, false);
            beam.transform.localPosition = new Vector3(0f, 0.08f, 0f);
            beam.transform.localScale = new Vector3(2.4f, 0.04f, 2.4f);
            Color soft = new Color(c.r, c.g, c.b, 1f);
            beam.GetComponent<Renderer>().sharedMaterial = BuildingKit.Neon(soft * 0.6f);
            beam.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObject top = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(top.GetComponent<Collider>());
            top.transform.SetParent(root.transform, false);
            top.transform.localPosition = new Vector3(0f, 42f, 0f);
            top.transform.localScale = new Vector3(0.3f, 38f, 0.3f);
            top.GetComponent<Renderer>().sharedMaterial = BuildingKit.Neon(soft);
            top.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            root.AddComponent<Spin>();
            return root;
        }

        class Spin : MonoBehaviour
        {
            void Update()
            {
                transform.Rotate(0f, 60f * Time.deltaTime, 0f);
                Transform b = transform.childCount > 0 ? transform.GetChild(0) : null;
                float s = 2.4f + Mathf.Sin(Time.time * 3f) * 0.25f;
                if (b != null) b.localScale = new Vector3(s, 0.04f, s);
            }
        }

        // ------------------------------------------------------------------ places

        public ServicePoint FindIn(ServiceKind kind, string city)
        {
            ServicePoint any = null;
            foreach (ServicePoint s in Services.All)
            {
                if (s.Kind != kind) continue;
                if (any == null) any = s;
                if (city == null || s.Name.StartsWith(city)) return s;
            }
            return any;
        }

        /// <summary>A random service point between minD and maxD from p.</summary>
        public ServicePoint RandomPlace(Vector3 p, float minD, float maxD, ServiceKind? kind = null)
        {
            var list = new List<ServicePoint>();
            foreach (ServicePoint s in Services.All)
            {
                if (kind.HasValue ? s.Kind != kind.Value : s.Kind == ServiceKind.House) continue;
                float d = Vector2.Distance(new Vector2(s.Entrance.x, s.Entrance.z), new Vector2(p.x, p.z));
                if (d >= minD && d <= maxD) list.Add(s);
            }
            if (list.Count == 0)
            {
                foreach (ServicePoint s in Services.All) if (kind.HasValue ? s.Kind == kind.Value : s.Kind != ServiceKind.House) list.Add(s);
            }
            return list.Count > 0 ? list[rng.Next(list.Count)] : null;
        }

        /// <summary>The street in front of a service point (where cars can stop).</summary>
        public static Vector3 Kerb(ServicePoint s, float out_ = 6f)
        {
            Vector3 p = s.Entrance + s.Facing * Vector3.forward * out_;
            return WorldGenerator.Instance != null ? WorldGenerator.Instance.GroundedPosition(p, 0.1f) : p;
        }

        // ------------------------------------------------------------------ the story

        static readonly string[] StoryTitles = { "Fresh Start", "Special Delivery", "Street Cleaning", "Heat Wave", "Island Sprint", "Turf War", "The Big Score", "Kingpin" };
        public static string StoryTitle(int i) { return i >= 0 && i < StoryTitles.Length ? StoryTitles[i] : "-"; }

        public Mission StoryMission(int i)
        {
            Vector3 p = PlayerPos;
            var m = new Mission { Title = StoryTitle(i), Story = true };
            switch (i)
            {
                case 0:
                {
                    m.Reward = 600;
                    m.Intro = "Contact: \"New on the island? Get yourself a ride sorted - the auto shop is waiting.\"";
                    ServicePoint g = Services.Nearest(p, ServiceKind.Garage);
                    if (g != null) m.Steps.Add(new GoTo(Kerb(g, 4f), 6f, "Drive to the " + g.Name, true));
                    ServicePoint f = Services.Nearest(p, ServiceKind.Restaurant);
                    m.Steps.Add(new GoTo(Kerb(Contact ?? f, 4f), 6f, "Drive back to the contact", true));
                    break;
                }
                case 1:
                {
                    m.Reward = 1200;
                    m.Intro = "Contact: \"Pick up a package from the store and get it to the bank. Don't be late.\"";
                    ServicePoint a = RandomPlace(p, 150f, 700f, ServiceKind.Store);
                    ServicePoint b = RandomPlace(a != null ? a.Entrance : p, 500f, 1600f, ServiceKind.Bank);
                    if (a != null) m.Steps.Add(new GoTo(Kerb(a, 4f), 6f, "Pick up the package at " + a.Name));
                    if (b != null) m.Steps.Add(new GoTo(Kerb(b, 4f), 6f, "Deliver the package to " + b.Name) { TimeLimit = TravelTime(a, b, 60f) });
                    break;
                }
                case 2:
                {
                    m.Reward = 2000;
                    m.Intro = "Contact: \"A crew is selling on our corner in Ironvale. Clear them out.\"";
                    ServicePoint s = FindIn(ServiceKind.Police, "Ironvale") ?? RandomPlace(p, 300f, 2500f);
                    Vector3 c = GangSpot(s);
                    m.Steps.Add(new GoTo(c, 45f, "Go to the dealers' corner in " + Region(c)));
                    m.Steps.Add(new Kill(c, 4, 0f, "Take out the dealers"));
                    break;
                }
                case 3:
                {
                    m.Reward = 1500;
                    m.Intro = "Contact: \"The cops are sniffing around. Give them a chase and lose them.\"";
                    m.Steps.Add(new LoseCops(2, "Lose the police"));
                    break;
                }
                case 4:
                {
                    m.Reward = 2500;
                    m.Intro = "Contact: \"Street race. Hit every checkpoint before the clock runs out.\"";
                    AddRace(m, p, 8, 1.15f);
                    break;
                }
                case 5:
                {
                    m.Reward = 3500;
                    m.Intro = "Contact: \"The Redstone gang hit our people. Hit them back.\"";
                    ServicePoint s = FindIn(ServiceKind.Bank, "Redstone") ?? RandomPlace(p, 600f, 3000f);
                    Vector3 c = GangSpot(s);
                    m.Steps.Add(new GoTo(c, 50f, "Drive to the gang's hangout in " + Region(c)));
                    m.Steps.Add(new Kill(c, 7, 0f, "Wipe out the gang"));
                    break;
                }
                case 6:
                {
                    m.Reward = 15000;
                    m.Intro = "Contact: \"The big one. Hit the Viceholow bank, grab the cash, get out and lose the heat.\"";
                    ServicePoint bank = FindIn(ServiceKind.Bank, "Viceholow") ?? Services.Nearest(p, ServiceKind.Bank);
                    if (bank != null)
                    {
                        m.Steps.Add(new GoTo(bank.Entrance, 3f, "Go into " + bank.Name + " (E at the door)") { OnFoot = true });
                        m.Steps.Add(new Rob(bank, "Rob the counter (E)"));
                        m.Steps.Add(new LoseCops(4, "Get away and lose the police"));
                    }
                    break;
                }
                default:
                {
                    m.Reward = 25000;
                    m.Intro = "Contact: \"Their boss hides in Pinecrest. End this.\"";
                    ServicePoint s = FindIn(ServiceKind.Police, "Pinecrest") ?? RandomPlace(p, 600f, 3000f);
                    Vector3 c = GangSpot(s);
                    m.Steps.Add(new GoTo(c, 55f, "Find the kingpin in " + Region(c)));
                    m.Steps.Add(new Kill(c, 9, 600f, "Kill the kingpin and his guards"));
                    break;
                }
            }
            return m;
        }

        static string Region(Vector3 c)
        {
            string r = WorldLayout.RegionName(c.x, c.z);
            return string.IsNullOrEmpty(r) ? "Oldharbor" : r;
        }

        Vector3 GangSpot(ServicePoint s)
        {
            if (s == null) return PlayerPos + Vector3.forward * 200f;
            return Kerb(s, 9f) + s.Facing * Vector3.right * 22f;
        }

        static float TravelTime(ServicePoint a, ServicePoint b, float extra)
        {
            if (a == null || b == null) return 0f;
            return Vector3.Distance(a.Entrance, b.Entrance) / 13f + extra;
        }

        void AddRace(Mission m, Vector3 p, int checkpoints, float slack)
        {
            RoadPath road;
            int idx;
            float dist;
            if (world == null || world.RoadIndex == null || !world.RoadIndex.FindNearest(p, 400f, out road, out idx, out dist))
            {
                m.Steps.Add(new GoTo(p + Vector3.forward * 300f, 8f, "Drive to the checkpoint", true));
                return;
            }
            float d0 = road.Distances[idx];
            int dir = d0 + checkpoints * 140f < road.Length ? 1 : -1;
            float total = 0f;
            Vector3 prev = p;
            var race = new List<GoTo>();
            for (int k = 1; k <= checkpoints; k++)
            {
                float d = d0 + dir * k * 140f;
                if (road.Closed) d = Mathf.Repeat(d, road.Length);
                d = Mathf.Clamp(d, 1f, road.Length - 1f);
                Vector3 q, f;
                road.Sample(d, out q, out f);
                total += Vector3.Distance(prev, q);
                prev = q;
                race.Add(new GoTo(q, 9f, "Checkpoint " + k + "/" + checkpoints, true));
            }
            // one clock for the whole race: each checkpoint gets its share
            float perMeter = slack / 22f;
            prev = p;
            foreach (GoTo g in race)
            {
                g.TimeLimit = Mathf.Max(12f, Vector3.Distance(prev, g.Pos) * perMeter + 6f);
                prev = g.Pos;
                m.Steps.Add(g);
            }
        }

        // ------------------------------------------------------------------ side jobs

        public Mission TaxiJob()
        {
            Vector3 p = PlayerPos;
            Vector3 pick = p;
            RoadPath road; int idx; float dist;
            if (world != null && world.RoadIndex != null && world.RoadIndex.FindNearest(p + Random.insideUnitSphere * 120f, 200f, out road, out idx, out dist))
                pick = road.Points[idx];
            pick = world != null ? world.GroundedPosition(pick, 0.1f) : pick;
            ServicePoint to = RandomPlace(pick, 500f, 1800f);
            var m = new Mission { Title = "Taxi Fare", Reward = 0 };
            m.Steps.Add(new Passenger(pick, "Pick up the passenger"));
            if (to != null)
            {
                float d = Vector3.Distance(pick, to.Entrance);
                m.Reward = 60 + Mathf.RoundToInt(d * 0.35f);
                m.Steps.Add(new GoTo(Kerb(to, 4f), 7f, "Take the passenger to " + to.Name, true) { TimeLimit = d / 12f + 45f });
            }
            return m;
        }

        public Mission CourierJob()
        {
            Vector3 p = PlayerPos;
            ServicePoint a = RandomPlace(p, 100f, 600f);
            ServicePoint b = RandomPlace(a != null ? a.Entrance : p, 600f, 2200f);
            var m = new Mission { Title = "Courier Run", Reward = 0 };
            if (a != null) m.Steps.Add(new GoTo(Kerb(a, 4f), 6f, "Collect the parcel at " + a.Name));
            if (b != null)
            {
                float d = a != null ? Vector3.Distance(a.Entrance, b.Entrance) : 1000f;
                m.Reward = 120 + Mathf.RoundToInt(d * 0.4f);
                m.Steps.Add(new GoTo(Kerb(b, 4f), 6f, "Deliver the parcel to " + b.Name) { TimeLimit = d / 13f + 50f });
            }
            return m;
        }

        public Mission RaceJob()
        {
            var m = new Mission { Title = "Street Race", Reward = 900 };
            AddRace(m, PlayerPos, 6, 1.0f);
            return m;
        }

        public Mission GangJob()
        {
            ServicePoint s = RandomPlace(PlayerPos, 400f, 1600f);
            Vector3 c = GangSpot(s);
            int n = 3 + rng.Next(4);
            var m = new Mission { Title = "Gang Hit", Reward = 400 * n };
            m.Steps.Add(new GoTo(c, 45f, "Drive to the gang in " + Region(c)));
            m.Steps.Add(new Kill(c, n, 0f, "Take out the gang"));
            return m;
        }

        public bool OnCounter(ServicePoint sp)
        {
            if (Active == null) return false;
            Rob r = Active.Steps[StepIndex] as Rob;
            if (r == null || r.Bank != sp) return false;
            r.Grabbed = true;
            return true;
        }

        // ================================================================== steps

        public class GoTo : MissionStep
        {
            public Vector3 Pos;
            public float Radius;
            public bool NeedCar;
            public bool OnFoot;

            public GoTo(Vector3 pos, float radius, string text, bool needCar = false)
            {
                Pos = pos; Radius = radius; Text = text; NeedCar = needCar;
            }

            public override bool Target(out Vector3 p) { p = Pos; return true; }

            public override int Tick(MissionSystem ms, float dt)
            {
                Vector3 p = PlayerPos;
                if (new Vector2(p.x - Pos.x, p.z - Pos.z).magnitude > Radius || Mathf.Abs(p.y - Pos.y) > 8f) return 0;
                if (NeedCar && !InCar) { if (HUD.Instance != null) HUD.Instance.ShowMessage("You need a car for this", 0.5f); return 0; }
                if (OnFoot && !GameInput.IsOnFoot) return 0;
                return 1;
            }
        }

        public class LoseCops : MissionStep
        {
            int stars;
            bool raised;
            public LoseCops(int s, string text) { stars = s; Text = text; }

            public override void Begin(MissionSystem ms)
            {
                if (WantedSystem.Instance != null && WantedSystem.Instance.Stars < stars) WantedSystem.Instance.AddCrime((stars - 1) * 3f + 0.5f);
                raised = true;
            }

            public override int Tick(MissionSystem ms, float dt)
            {
                if (WantedSystem.Instance == null) return 1;
                return raised && WantedSystem.Instance.Stars == 0 ? 1 : 0;
            }
        }

        public class Rob : MissionStep
        {
            public ServicePoint Bank;
            public bool Grabbed;
            public Rob(ServicePoint b, string text) { Bank = b; Text = text; }
            public override int Tick(MissionSystem ms, float dt)
            {
                if (!Grabbed) return 0;
                if (HUD.Instance != null) HUD.Instance.ShowMessage("You grabbed the cash! Alarm's ringing - get out!", 3f);
                return 1;
            }
        }

        /// <summary>Gang members (or the kingpin's crew) at a spot; done when all are down.</summary>
        public class Kill : MissionStep
        {
            Vector3 center;
            int count;
            float bossHp;
            readonly List<NpcWalker> enemies = new List<NpcWalker>();
            readonly List<GameObject> tags = new List<GameObject>();

            public Kill(Vector3 c, int n, float boss, string text) { center = c; count = n; bossHp = boss; Text = text; }

            public override void Begin(MissionSystem ms)
            {
                if (NpcManager.Instance == null) return;
                for (int i = 0; i < count; i++)
                {
                    float a = i * Mathf.PI * 2f / count;
                    Vector3 p = center + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (3f + (i % 3) * 2.5f);
                    if (WorldGenerator.Instance != null) p = WorldGenerator.Instance.GroundedPosition(p, 0f);
                    var brain = new Hostile(p, i == 0 && bossHp > 0f ? 1.6f : 1f);
                    NpcWalker w = NpcManager.Instance.SpawnScripted(p, Quaternion.Euler(0f, a * Mathf.Rad2Deg, 0f), brain);
                    if (w == null) continue;
                    if (i == 0 && bossHp > 0f) w.SetHealth(bossHp);
                    else w.SetHealth(120f);
                    enemies.Add(w);
                    GameObject tag = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.Destroy(tag.GetComponent<Collider>());
                    tag.transform.SetParent(w.transform, false);
                    tag.transform.localPosition = new Vector3(0f, w.Height + 0.55f, 0f);
                    tag.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
                    tag.transform.localScale = Vector3.one * (i == 0 && bossHp > 0f ? 0.4f : 0.25f);
                    tag.GetComponent<Renderer>().sharedMaterial = BuildingKit.Neon(new Color(1f, 0.1f, 0.05f));
                    tags.Add(tag);
                }
            }

            public override int Tick(MissionSystem ms, float dt)
            {
                int alive = 0;
                foreach (NpcWalker w in enemies) if (w != null && !w.Dead) alive++;
                for (int i = 0; i < enemies.Count && i < tags.Count; i++)
                    if (tags[i] != null && (enemies[i] == null || enemies[i].Dead)) { Object.Destroy(tags[i]); tags[i] = null; }
                Text = (bossHp > 0f ? "Kill the kingpin and his guards" : "Take out the gang") + "  (" + alive + " left)";
                if (enemies.Count == 0) return 1;
                return alive == 0 ? 1 : 0;
            }

            public override void End(MissionSystem ms)
            {
                foreach (GameObject t in tags) if (t != null) Object.Destroy(t);
                foreach (NpcWalker w in enemies)
                    if (w != null && !w.Dead && NpcManager.Instance != null) NpcManager.Instance.Despawn(w);
                enemies.Clear();
            }

            public override bool Target(out Vector3 p)
            {
                p = center;
                foreach (NpcWalker w in enemies) if (w != null && !w.Dead) { p = w.transform.position + Vector3.up * 2.5f; return false; }
                return false;
            }
        }

        /// <summary>A taxi passenger waiting by the road: drive up, stop, they get in.</summary>
        public class Passenger : MissionStep
        {
            Vector3 pos;
            NpcWalker npc;
            public Passenger(Vector3 p, string text) { pos = p; Text = text; }
            public override bool Target(out Vector3 p) { p = pos; return true; }
            public override void Begin(MissionSystem ms)
            {
                if (NpcManager.Instance != null) npc = NpcManager.Instance.SpawnScripted(pos, Quaternion.identity, new Waiting());
            }
            public override int Tick(MissionSystem ms, float dt)
            {
                Vector3 p = PlayerPos;
                if (new Vector2(p.x - pos.x, p.z - pos.z).magnitude > 9f) return 0;
                if (!InCar) { if (HUD.Instance != null) HUD.Instance.ShowMessage("Pick them up in a car", 0.5f); return 0; }
                CarController car = VehicleInteraction.Instance != null ? VehicleInteraction.Instance.PlayerCar : null;
                if (car != null && car.SpeedKmh > 8f) { if (HUD.Instance != null) HUD.Instance.ShowMessage("Stop to let the passenger in", 0.5f); return 0; }
                return 1;
            }
            public override void End(MissionSystem ms)
            {
                if (npc != null && !npc.Dead && NpcManager.Instance != null) NpcManager.Instance.Despawn(npc);
                npc = null;
            }

            class Waiting : NpcBrain
            {
                public override bool Drive(NpcWalker w, float dt, ref Vector3 move, ref float wantSpeed)
                {
                    Vector3 to = PlayerPos - w.transform.position;
                    to.y = 0f;
                    if (to.sqrMagnitude > 0.01f && to.sqrMagnitude < 2500f)
                        w.transform.rotation = Quaternion.RotateTowards(w.transform.rotation, Quaternion.LookRotation(to), 120f * dt);
                    wantSpeed = 0f;
                    return true;
                }
            }
        }
    }

    /// <summary>
    /// An armed enemy: keeps a fighting distance from the player and shoots when it can see them.
    /// Used for gangs and for police officers on foot.
    /// </summary>
    public class Hostile : NpcBrain
    {
        Vector3 home;
        float toughness;
        float shotTimer = 1.5f;
        public float Range = 45f;
        public float Accuracy = 0.32f;
        public float Damage = 7f;
        public bool Leash = true;
        /// <summary>Holds its post (tower guards): turns and shoots but never walks.</summary>
        public bool Static;
        Transform gun;

        public Hostile(Vector3 homePos, float tough) { home = homePos; toughness = tough; shotTimer = Random.Range(1f, 2.5f); }

        public override bool Drive(NpcWalker w, float dt, ref Vector3 move, ref float wantSpeed)
        {
            if (gun == null)
            {
                if (w.GetComponent<RadarContact>() == null) RadarContact.Mark(w.gameObject, RadarContact.Enemy, "Gunman");
                GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Object.Destroy(g.GetComponent<Collider>());
                g.transform.SetParent(w.transform, false);
                g.transform.localPosition = new Vector3(0.28f, w.Height * 0.72f, 0.45f);
                g.transform.localScale = new Vector3(0.07f, 0.12f, 0.42f);
                g.GetComponent<Renderer>().sharedMaterial = BuildingKit.Painted(new Color(0.06f, 0.06f, 0.07f));
                gun = g.transform;
            }
            Vector3 pp = MissionSystem.PlayerPos;
            Vector3 pos = w.transform.position;
            Vector3 to = pp - pos;
            to.y = 0f;
            float d = to.magnitude;
            if (d > Range * 2.5f || (PlayerHealth.Instance != null && PlayerHealth.Instance.Down) || Interiors.IsInside)
            {
                wantSpeed = 0f;
                return true;
            }
            if (d > 0.01f) w.transform.rotation = Quaternion.RotateTowards(w.transform.rotation, Quaternion.LookRotation(to / d), 300f * dt);

            // Close in to about 12 m, back off when too close, never stray far from home
            Vector3 fromHome = pos - home;
            fromHome.y = 0f;
            if (Static) wantSpeed = 0f;
            else if (d > 16f && d < Range * 1.6f && (!Leash || fromHome.magnitude < 30f)) { move = to / d * 3.2f; wantSpeed = 3.2f; }
            else if (d < 5f) { move = -to / Mathf.Max(d, 0.1f) * 2f; wantSpeed = 2f; }
            else wantSpeed = 0f;

            shotTimer -= dt;
            if (shotTimer <= 0f && d < Range)
            {
                shotTimer = Random.Range(0.9f, 1.7f) / toughness;
                Shoot(w, pp, d);
            }
            return true;
        }

        void Shoot(NpcWalker w, Vector3 target, float d)
        {
            Vector3 from = w.transform.position + Vector3.up * w.Height * 0.8f + w.transform.forward * 0.6f;
            FireAt(from, target, d, Range, Accuracy, Damage, false);
        }

        /// <summary>One enemy shot at the player from <paramref name="from"/> (gangs, cops, the police helicopter).</summary>
        public static void FireAt(Vector3 from, Vector3 target, float d, float range, float accuracy, float damage, bool rifle)
        {
            float Range = range, Accuracy = accuracy, Damage = damage;
            Vector3 aim = target + Vector3.up * (GameInput.IsOnFoot ? 1.2f : 0.9f);
            Vector3 dir = (aim - from).normalized;
            float dist = Vector3.Distance(from, aim);
            // Line of sight: walls and buildings block shots
            if (Physics.Raycast(from, dir, dist - 1.2f, Layers.GroundMask, QueryTriggerInteraction.Ignore)) return;
            WeaponAudio.PlayAt(rifle ? WeaponAudio.RifleShot() : WeaponAudio.PistolShot(), from, 0.9f, 1f, Random.Range(0.92f, 1.08f), 8f);
            CombatFX.MuzzleSmoke(from, dir, 0.5f);
            float speed = 0f;
            if (VehicleInteraction.Instance != null && !GameInput.IsOnFoot && VehicleInteraction.Instance.PlayerCar != null) speed = VehicleInteraction.Instance.PlayerCar.SpeedKmh / 3.6f;
            float chance = Accuracy * Mathf.Clamp01(1.3f - d / Range) * (1f / (1f + speed * 0.08f));
            bool hit = Random.value < chance;
            Vector3 end = hit ? aim : aim + Random.insideUnitSphere * 1.5f;
            CombatFX.Tracer(from, end, 0.02f);
            if (!hit) return;
            if (GameInput.IsOnFoot || RideSystem.Current != null)
            {
                if (PlayerHealth.Instance != null) PlayerHealth.Instance.Damage(Damage * Random.Range(0.8f, 1.3f), "shot");
            }
            else if (VehicleInteraction.Instance != null && VehicleInteraction.Instance.PlayerCar != null)
            {
                CarDamage cd = VehicleInteraction.Instance.PlayerCar.GetComponent<CarDamage>();
                if (cd != null) cd.ApplyDamage(Damage * 1.2f, end, false);
                if (PlayerHealth.Instance != null && Random.value < 0.3f) PlayerHealth.Instance.Damage(Damage * 0.5f, "shot");
            }
        }
    }
}
