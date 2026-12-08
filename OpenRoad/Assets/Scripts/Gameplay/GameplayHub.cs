using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// Sets up the career side of the game (health, missions, shops, menus) and runs the small things
    /// that belong to no one system: the cash display, the phone (J), car radio (B), talking to people (T),
    /// daily property income and the career part of saving.
    /// </summary>
    public class GameplayHub : MonoBehaviour
    {
        public static GameplayHub Instance { get; private set; }

        Text moneyText, deltaText, radioText;
        float deltaTimer, radioTimer, shownMoney, lastHour = -1f;
        CarController car;
        PlayerCharacterController character;
        AudioSource radio;
        float talkCooldown;

        public static void Create(WorldGenerator world, VehicleInteraction vi, CarController car, PlayerCharacterController ch, SaveData save)
        {
            var go = new GameObject("Gameplay");
            Instance = go.AddComponent<GameplayHub>();
            Instance.Setup(world, vi, car, ch, save);
        }

        void Setup(WorldGenerator world, VehicleInteraction vi, CarController playerCar, PlayerCharacterController ch, SaveData save)
        {
            car = playerCar;
            character = ch;
            Career.Load(save);
            Homes.DaysAccrued = save != null ? save.propertyDays : 0f;
            GameMenu.Create();
            gameObject.AddComponent<PlayerHealth>().Init(world, vi, playerCar, ch, save);
            gameObject.AddComponent<MissionSystem>().Init(world);
            gameObject.AddComponent<ServiceInteraction>().Init(playerCar, ch);
            Radar.Create();
            CarMods.ApplyAll(playerCar);
            Outfits.Apply(ch);

            Canvas canvas = UIFactory.CreateCanvas("CareerCanvas", 11);
            canvas.transform.SetParent(transform, false);
            moneyText = UIFactory.CreateText(canvas.transform, "Money", "", 40, TextAnchor.UpperLeft, new Color(0.45f, 0.95f, 0.45f), new Vector2(0f, 1f), new Vector2(30f, -104f), new Vector2(420f, 52f));
            moneyText.rectTransform.pivot = new Vector2(0f, 1f);
            Outline(moneyText);
            deltaText = UIFactory.CreateText(canvas.transform, "MoneyDelta", "", 28, TextAnchor.UpperLeft, Color.white, new Vector2(0f, 1f), new Vector2(30f, -152f), new Vector2(620f, 44f));
            deltaText.rectTransform.pivot = new Vector2(0f, 1f);
            Outline(deltaText);
            radioText = UIFactory.CreateText(canvas.transform, "Radio", "", 30, TextAnchor.MiddleCenter, new Color(1f, 0.85f, 0.4f), new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(900f, 44f));
            Outline(radioText);
            shownMoney = Career.Money;
            Career.MoneyChanged += OnMoney;

            radio = gameObject.AddComponent<AudioSource>();
            radio.loop = true;
            radio.spatialBlend = 0f;
            radio.volume = 0.32f;
            radio.playOnAwake = false;

            if (Career.Story == 0 && Career.JobsDone == 0 && HUD.Instance != null)
                HUD.Instance.ShowMessage("Cash $" + Career.Money + ".  Yellow marker = story contact.  J = phone (jobs, GPS),  B = radio,  T = talk,  E = shops", 8f);
        }

        static void Outline(Text t)
        {
            Outline o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.85f);
            o.effectDistance = new Vector2(2f, -2f);
        }

        void OnDestroy()
        {
            Career.MoneyChanged -= OnMoney;
            if (Instance == this) Instance = null;
        }

        void OnMoney(int amount, string why)
        {
            if (amount == 0 && string.IsNullOrEmpty(why)) return;
            deltaText.text = amount == 0 ? "<color=#7CFF7C>" + why + "</color>" : (amount > 0 ? "<color=#7CFF7C>+$" + amount : "<color=#FF7C6C>-$" + (-amount)) + "</color>  " + why;
            deltaTimer = 3f;
        }

        /// <summary>The career part of a save.</summary>
        public void Store(SaveData d)
        {
            Career.Store(d);
            d.propertyDays = Homes.DaysAccrued;
        }

        // ------------------------------------------------------------------ dancing (nightclub)

        bool dancing;
        float danceStyleTimer;
        public bool Dancing { get { return dancing; } }

        /// <summary>The player steps onto the dance floor and dances until they walk off (WASD).</summary>
        public void StartDancing()
        {
            if (character == null || !Interiors.IsInside) return;
            if (VehicleInteraction.Instance != null)
                VehicleInteraction.Instance.PlaceOnFootAt(Interiors.DanceFloor + Vector3.up * 0.1f, character.transform.rotation);
            dancing = true;
            danceStyleTimer = 0f;
            if (HUD.Instance != null) HUD.Instance.ShowMessage("Dance! (W/A/S/D to stop)", 2.5f);
        }

        void DanceTick(float dt)
        {
            if (character == null) return;
            if (dancing)
            {
                bool move = GameInput.Held(KeyCode.W) || GameInput.Held(KeyCode.A) || GameInput.Held(KeyCode.S) || GameInput.Held(KeyCode.D);
                if (!Interiors.IsInside || move || GameMenu.IsOpen || !GameInput.IsOnFoot) dancing = false;
                danceStyleTimer -= dt;
                if (danceStyleTimer <= 0f) { danceStyleTimer = 8f; character.DanceStyle = Random.Range(0, 4); }
                character.DanceBpm = Interiors.Music != null && Interiors.Music.clip != null && Interiors.Music.clip.name == "Radio5" ? 100f : 124f;
            }
            character.DanceWeight = Mathf.MoveTowards(character.DanceWeight, dancing ? 1f : 0f, dt * 3f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            DanceTick(dt);
            shownMoney = Mathf.MoveTowards(shownMoney, Career.Money, Mathf.Max(30f, Mathf.Abs(Career.Money - shownMoney) * 4f) * Time.unscaledDeltaTime);
            moneyText.text = "$" + Mathf.RoundToInt(shownMoney).ToString("N0");
            if (deltaTimer > 0f)
            {
                deltaTimer -= Time.unscaledDeltaTime;
                if (deltaTimer <= 0f) deltaText.text = "";
            }
            if (radioTimer > 0f)
            {
                radioTimer -= Time.unscaledDeltaTime;
                if (radioTimer <= 0f) radioText.text = "";
            }

            // In-game days pay the property income
            if (DayNightCycle.Instance != null)
            {
                float h = DayNightCycle.Instance.timeOfDay;
                if (lastHour >= 0f)
                {
                    float step = h - lastHour;
                    if (step < 0f) step += 24f;
                    if (step < 6f) Homes.Tick(step);
                }
                lastHour = h;
            }

            if (PauseMenu.IsPaused || GameMenu.IsOpen || Time.frameCount == GameMenu.ClosedFrame) { UpdateRadio(); return; }
            if (GameInput.Down(KeyCode.J)) Phone();
            if (GameInput.Down(KeyCode.B)) NextStation();
            UpdateRadio();

            talkCooldown -= dt;
            if (GameInput.IsOnFoot && RideSystem.Current == null && GameInput.Down(KeyCode.T) && talkCooldown <= 0f) Talk();
        }

        // ------------------------------------------------------------------ phone

        void Phone()
        {
            MissionSystem ms = MissionSystem.Instance;
            if (ms == null) return;
            var items = new List<GameMenu.Item>();
            if (ms.Active != null)
            {
                items.Add(new GameMenu.Item { Label = "Cancel mission: " + ms.Active.Title, KeepOpen = false, Act = ms.Cancel });
            }
            else
            {
                if (Career.Story < MissionSystem.StoryCount)
                {
                    string t = MissionSystem.StoryTitle(Career.Story);
                    if (ms.AtContact)
                        items.Add(new GameMenu.Item { Label = "Start story mission: " + t, KeepOpen = false, Act = () => ms.Begin(ms.StoryMission(Career.Story)) });
                    else
                        items.Add(new GameMenu.Item { Label = "Story: GPS to the contact (" + t + ")", KeepOpen = false, Act = () => GpsTo(ms.Contact) });
                }
                items.Add(new GameMenu.Item { Label = "Taxi job", KeepOpen = false, Act = () => ms.Begin(ms.TaxiJob()) });
                items.Add(new GameMenu.Item { Label = "Courier job", KeepOpen = false, Act = () => ms.Begin(ms.CourierJob()) });
                items.Add(new GameMenu.Item { Label = "Street race", KeepOpen = false, Act = () => ms.Begin(ms.RaceJob()) });
                items.Add(new GameMenu.Item { Label = "Gang hit", KeepOpen = false, Act = () => ms.Begin(ms.GangJob()) });
            }
            items.Add(new GameMenu.Item { Label = "GPS to nearest...", Act = GpsMenu });
            items.Add(new GameMenu.Item { Label = "Save game", KeepOpen = false, Act = () => { if (GameBootstrap.Instance != null) GameBootstrap.Instance.SaveGame(true); } });
            GameMenu.Open("PHONE", items, () => "Story " + Career.Story + "/" + MissionSystem.StoryCount + "   Jobs " + Career.JobsDone);
        }

        void GpsMenu()
        {
            ServiceKind[] kinds = { ServiceKind.GunShop, ServiceKind.Garage, ServiceKind.Hospital, ServiceKind.Restaurant, ServiceKind.Clothing, ServiceKind.CarDealer, ServiceKind.RealEstate, ServiceKind.Hotel, ServiceKind.Bank };
            var items = new List<GameMenu.Item>();
            foreach (ServiceKind k in kinds)
            {
                ServiceKind kind = k;
                items.Add(new GameMenu.Item { Label = Services.KindTitle(kind), KeepOpen = false, Act = () => GpsTo(Services.Nearest(MissionSystem.PlayerPos, kind)) });
            }
            GameMenu.Open("GPS", items);
        }

        static void GpsTo(ServicePoint sp)
        {
            if (sp == null || GpsRoute.Instance == null) return;
            GpsRoute.Instance.SetWaypoint(new Vector2(sp.Entrance.x, sp.Entrance.z));
            if (HUD.Instance != null) HUD.Instance.ShowMessage("GPS set: " + sp.Name + "  (" + Mathf.RoundToInt(Vector3.Distance(MissionSystem.PlayerPos, sp.Entrance)) + " m)", 3f);
        }

        // ------------------------------------------------------------------ radio

        static readonly string[] Stations = { "Radio off", "Island Beats 101.3", "Chill Wave FM", "Desi Bass 94.7" };

        void NextStation()
        {
            Career.RadioStation = (Career.RadioStation + 1) % Stations.Length;
            radioText.text = Stations[Career.RadioStation];
            radioTimer = 2.5f;
            radio.Stop();
            radio.clip = null;
        }

        void UpdateRadio()
        {
            bool inCar = !GameInput.IsOnFoot && RideSystem.Current == null;
            bool want = inCar && Career.RadioStation > 0 && !PauseMenu.IsPaused;
            if (want && radio.clip == null) radio.clip = RadioMusic.Station(Career.RadioStation);
            if (want && !radio.isPlaying) radio.Play();
            else if (!want && radio.isPlaying) radio.Pause();
        }

        // ------------------------------------------------------------------ people

        static readonly string[] Lines =
        {
            "\"Nice day, huh?\"", "\"Heard the gun shop in the bazaar has new stock.\"", "\"Don't go to Ironvale port at night.\"",
            "\"The auto shop can make your ride a beast.\"", "\"Buy a place - property pays, man.\"", "\"Cops here don't mess around.\"",
            "\"Kya haal hai, bhai?\"", "\"The metro is the fastest way round the island.\"", "\"Watch where you're driving!\"",
            "\"I saw a yacht at the Viceholow marina - jealous.\"", "\"Get lost.\"", "\"Got any spare change?\"",
        };

        void Talk()
        {
            talkCooldown = 0.8f;
            if (NpcManager.Instance == null || character == null) return;
            NpcWalker w = NpcManager.Instance.Nearest(character.transform.position, 3f);
            if (w == null || w.Scripted) { if (HUD.Instance != null) HUD.Instance.ShowMessage("Nobody to talk to", 1f); return; }
            if (w.Brain == null) w.Brain = new Chatting(w.transform.rotation);
            if (HUD.Instance != null) HUD.Instance.ShowMessage(Lines[Random.Range(0, Lines.Length)], 3f);
        }

        /// <summary>Stops and faces the player for a few seconds, then walks on.</summary>
        class Chatting : NpcBrain
        {
            float t = 4f;
            public Chatting(Quaternion r) { }
            public override bool Drive(NpcWalker w, float dt, ref Vector3 move, ref float wantSpeed)
            {
                t -= dt;
                if (t <= 0f || w.Panicking) { w.Brain = null; return false; }
                Vector3 to = MissionSystem.PlayerPos - w.transform.position;
                to.y = 0f;
                if (to.sqrMagnitude > 0.01f) w.transform.rotation = Quaternion.RotateTowards(w.transform.rotation, Quaternion.LookRotation(to), 200f * dt);
                wantSpeed = 0f;
                return true;
            }
        }
    }

    /// <summary>Taking a car out of traffic: its driver jumps out and runs, shouting; a small crime.</summary>
    public static class Carjack
    {
        static readonly string[] Shouts = { "\"Hey! That's my car!\"", "\"Help! Police!\"", "\"Are you crazy?!\"", "\"Arre, meri gaadi!\"" };

        public static void DriverFlees(Vector3 carPos, Quaternion carRot)
        {
            WantedSystem.Report(1.2f);
            if (HUD.Instance != null) HUD.Instance.ShowMessage(Shouts[Random.Range(0, Shouts.Length)], 2.5f);
            if (NpcManager.Instance == null) return;
            Vector3 at = carPos + carRot * new Vector3(-2.2f, 0f, 0f);
            if (WorldGenerator.Instance != null) at = WorldGenerator.Instance.GroundedPosition(at, 0f);
            NpcManager.Instance.SpawnScripted(at, carRot, new Fleeing());
        }

        class Fleeing : NpcBrain
        {
            float t = 9f;
            public override bool Drive(NpcWalker w, float dt, ref Vector3 move, ref float wantSpeed)
            {
                t -= dt;
                if (t <= 0f) { if (NpcManager.Instance != null) NpcManager.Instance.Despawn(w); return true; }
                Vector3 away = w.transform.position - MissionSystem.PlayerPos;
                away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = w.transform.forward;
                move = away.normalized * 4.6f;
                wantSpeed = 4.6f;
                return true;
            }
        }
    }

    /// <summary>Punching with bare hands. Some people take it, some run, some fight back.</summary>
    public static class Fists
    {
        public static void Punch(PlayerCharacterController body)
        {
            if (body == null || NpcManager.Instance == null) return;
            Vector3 p = body.transform.position, f = body.transform.forward;
            Camera cam = Camera.main;
            if (cam != null) { Vector3 cf = cam.transform.forward; cf.y = 0f; if (cf.sqrMagnitude > 0.01f) f = cf.normalized; }
            WeaponAudio.PlayAt(WeaponAudio.Throw(), p + Vector3.up, 0.45f, 0.5f, Random.Range(1.2f, 1.4f));
            NpcWalker w = NpcManager.Instance.Nearest(p + f * 1.1f, 1.4f);
            if (w == null) return;
            Vector3 to = w.transform.position - p;
            to.y = 0f;
            if (Vector3.Dot(to.normalized, f) < 0.2f) return;
            WeaponAudio.PlayAt(WeaponAudio.ImpactFlesh(), w.transform.position + Vector3.up * 1.5f, 0.8f, 1f, Random.Range(0.8f, 0.95f), 3f);
            bool wasHostile = w.Brain is Hostile || w.Brain is Brawler;
            w.TakeHit(26f, w.transform.position + Vector3.up * 1.5f, f, 40f, false);
            if (w.Dead) return;
            WantedSystem.Report(0.4f);
            if (!wasHostile && !w.Scripted && Random.value < 0.4f) w.Brain = new Brawler();
        }
    }

    /// <summary>Someone the player punched, fighting back with their fists until one of them gives up.</summary>
    public class Brawler : NpcBrain
    {
        float hitTimer = 0.8f, life = 25f;
        public override bool Drive(NpcWalker w, float dt, ref Vector3 move, ref float wantSpeed)
        {
            life -= dt;
            Vector3 to = MissionSystem.PlayerPos - w.transform.position;
            to.y = 0f;
            float d = to.magnitude;
            if (life <= 0f || d > 25f || !GameInput.IsOnFoot || (PlayerHealth.Instance != null && PlayerHealth.Instance.Down)) { w.Brain = null; return false; }
            if (d > 0.01f) w.transform.rotation = Quaternion.RotateTowards(w.transform.rotation, Quaternion.LookRotation(to / d), 360f * dt);
            if (d > 1.3f) { move = to / d * 3.6f; wantSpeed = 3.6f; return true; }
            wantSpeed = 0f;
            hitTimer -= dt;
            if (hitTimer <= 0f)
            {
                hitTimer = Random.Range(0.8f, 1.3f);
                WeaponAudio.PlayAt(WeaponAudio.ImpactFlesh(), MissionSystem.PlayerPos + Vector3.up * 1.5f, 0.7f, 1f, Random.Range(0.85f, 1f), 3f);
                if (PlayerHealth.Instance != null) PlayerHealth.Instance.Damage(Random.Range(5f, 9f), "punched");
                if (CarCameraController.Instance != null) CarCameraController.Instance.Shake(0.25f);
            }
            return true;
        }
    }

    /// <summary>Procedural music loops for the car radio (made once per station, the first time it is tuned).</summary>
    public static class RadioMusic
    {
        const int Rate = 22050;
        static readonly Dictionary<int, AudioClip> made = new Dictionary<int, AudioClip>();

        public static AudioClip Station(int s)
        {
            AudioClip c;
            if (made.TryGetValue(s, out c) && c != null) return c;
            c = Make(s);
            made[s] = c;
            return c;
        }

        static float Note(int semis) { return 220f * Mathf.Pow(2f, semis / 12f); }

        /// <summary>4 = club house mix, 5 = desi club mix (the nightclub's sound system).</summary>
        static AudioClip Make(int station)
        {
            int s = station == 4 ? 1 : (station == 5 ? 3 : station);
            bool club = station >= 4;
            float bpm = station == 4 ? 124f : (station == 5 ? 100f : (s == 1 ? 112f : (s == 2 ? 78f : 96f)));
            int bars = 8;
            float beat = 60f / bpm;
            int n = Mathf.RoundToInt(bars * 4 * beat * Rate);
            var d = new float[n];
            var rnd = new System.Random(station * 97);
            // chord roots per bar (semitones from A)
            int[][] prog = s == 1 ? new[] { new[] { 0, 3, 7 }, new[] { -4, 0, 3 }, new[] { -9, -5, -2 }, new[] { -2, 2, 5 } }
                        : s == 2 ? new[] { new[] { 0, 4, 7, 11 }, new[] { 5, 9, 12, 16 }, new[] { 2, 5, 9, 12 }, new[] { 7, 11, 14, 17 } }
                        : new[] { new[] { 0, 7 }, new[] { 0, 7 }, new[] { -2, 5 }, new[] { 0, 7 } };
            int[] scale = s == 3 ? new[] { 0, 1, 4, 5, 7, 8, 11, 12 } : (s == 2 ? new[] { 0, 2, 4, 7, 9, 12 } : new[] { 0, 3, 5, 7, 10, 12 });
            float noise = 0f;
            int melodyNote = 0;
            float melPhase = 0f, bassPhase = 0f;
            int stepSamples = Mathf.RoundToInt(beat / 2f * Rate);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                int beatIdx = Mathf.FloorToInt(t / beat);
                float inBeat = t - beatIdx * beat;
                int bar = beatIdx / 4;
                int[] chord = prog[bar % prog.Length];
                float v = 0f;

                // pad
                foreach (int semi in chord)
                {
                    float f = Note(semi - 12);
                    v += (Mathf.Sin(2f * Mathf.PI * f * t) + 0.3f * Mathf.Sin(2f * Mathf.PI * f * 2.003f * t)) * (s == 2 ? 0.09f : 0.05f);
                }
                // bass on each beat
                float bf = Note(chord[0] - 24);
                bassPhase += 2f * Mathf.PI * bf / Rate;
                float benv = Mathf.Exp(-inBeat * (s == 2 ? 2f : 5f));
                v += Mathf.Sin(bassPhase) * 0.32f * benv;

                // drums
                noise = (float)(rnd.NextDouble() * 2.0 - 1.0);
                if (s != 2 || beatIdx % 2 == 0)
                    v += Mathf.Sin(2f * Mathf.PI * (50f + 90f * Mathf.Exp(-inBeat * 30f)) * inBeat) * Mathf.Exp(-inBeat * 12f) * 0.55f;   // kick
                if (beatIdx % 2 == 1) v += noise * Mathf.Exp(-inBeat * 22f) * (s == 2 ? 0.12f : 0.25f);                                    // snare
                float half = Mathf.Repeat(t, beat * 0.5f);
                v += noise * Mathf.Exp(-half * 90f) * 0.07f;                                                                               // hats
                if (club)
                {
                    // open hat and a pumping bass on the off-beats, a clap on 2 and 4, a rising synth stab
                    float off = Mathf.Repeat(t - beat * 0.5f, beat);
                    v += noise * Mathf.Exp(-off * 18f) * 0.12f;
                    v += Mathf.Sin(2f * Mathf.PI * Note(chord[0] - 24) * 2f * t) * Mathf.Exp(-off * 6f) * 0.22f * (off < beat * 0.45f ? 1f : 0f);
                    if (beatIdx % 2 == 1) v += noise * Mathf.Exp(-inBeat * 30f) * 0.18f;
                    if (beatIdx % 4 == 3 && inBeat > beat * 0.5f)
                        foreach (int semi in chord) v += Mathf.Sign(Mathf.Sin(2f * Mathf.PI * Note(semi) * t)) * 0.03f * Mathf.Exp(-(inBeat - beat * 0.5f) * 8f);
                }
                if (s == 3)
                {
                    // tabla-ish: pitched taps on the off-beats
                    float q = Mathf.Repeat(t, beat * 0.25f);
                    int qi = Mathf.FloorToInt(t / (beat * 0.25f));
                    if (qi % 3 != 0) v += Mathf.Sin(2f * Mathf.PI * (qi % 2 == 0 ? 180f : 320f) * q) * Mathf.Exp(-q * 35f) * 0.25f;
                    v += Mathf.Sin(2f * Mathf.PI * Note(-12) * t) * 0.06f + Mathf.Sin(2f * Mathf.PI * Note(-5) * t) * 0.04f;          // drone
                }

                // melody: a new note every half beat, sometimes resting
                if (i % stepSamples == 0)
                {
                    melodyNote = rnd.NextDouble() < 0.3 ? -100 : scale[rnd.Next(scale.Length)] + (s == 2 ? 12 : 0);
                }
                if (melodyNote > -100)
                {
                    float mt = (i % stepSamples) / (float)Rate;
                    float mf = Note(melodyNote + chord[0] % 12 * 0 + 12);
                    melPhase += 2f * Mathf.PI * mf / Rate;
                    float menv = Mathf.Exp(-mt * (s == 2 ? 3f : 6f));
                    v += (Mathf.Sin(melPhase) + (s == 3 ? 0.5f * Mathf.Sin(melPhase * 3f) : 0.25f * Mathf.Sin(melPhase * 2f))) * 0.14f * menv;
                }
                d[i] = (float)System.Math.Tanh(v * 1.1f) * 0.8f;
            }
            AudioClip clip = AudioClip.Create("Radio" + station, n, 1, Rate, false);
            clip.SetData(d, 0);
            return clip;
        }
    }
}
