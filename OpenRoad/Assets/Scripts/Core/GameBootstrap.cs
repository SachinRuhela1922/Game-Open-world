using System.Collections;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Entry point of the Game scene. Generates the world, spawns the player car (from the
    /// PlayerCar prefab if assigned, otherwise built procedurally), the camera, lighting,
    /// day/night, weather, clouds, traffic, pedestrians, audio, HUD and pause menu.
    /// </summary>
    public partial class GameBootstrap : MonoBehaviour
    {
        public static GameBootstrap Instance { get; private set; }

        [Tooltip("Optional. Created by Open World Driver > Setup Project. Leave empty to build the car from code.")]
        public GameObject playerCarPrefab;
        [Tooltip("Optional custom character model/prefab (FBX/GLB/Prefab) or place at Resources/Characters/PlayerCharacter.")]
        public GameObject playerCharacterPrefab;
        public Color playerCarColor = new Color(0.78f, 0.08f, 0.06f);
        [Tooltip("Hour of day for a new game.")]
        [Range(0f, 24f)] public float startTimeOfDay = 9f;

        CarController car;
        PlayerCharacterController character;
        HouseEntry houseEntry;
        /// <summary>Paint of the built-in player car (for the parked copy left behind when taking another car).</summary>
        public static Color PlayerPaint = new Color(0.75f, 0.1f, 0.1f);
        VehicleInteraction interaction;
        WorldGenerator world;
        Camera cam;
        CarCameraController camController;
        DayNightCycle dayNight;
        WeatherSystem weather;
        HUD hud;
        NpcManager crowd;
        PlayerWeapons weapons;
        bool ready;
        float autosaveTimer = 60f;
        float hazardTimer;

        void Awake()
        {
            Instance = this;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GameSettings.Load();
            GameSettings.Apply();
            Layers.ConfigurePhysics();
            Time.fixedDeltaTime = 0.02f;
            if (Application.isMobilePlatform) Application.targetFrameRate = 60;
        }

        void OnDestroy()
        {
            GameSettings.Changed -= OnSettingsChanged;
            if (Instance == this) Instance = null;
        }

        IEnumerator Start()
        {
            UIFactory.EnsureEventSystem();
            SetupCamera();
            LoadingScreen loading = LoadingScreen.Create();
            loading.Set(0f, "Starting");
            yield return null;

            Light sun = CreateDirectionalLight("Sun", new Color(1f, 0.96f, 0.88f), 1.1f, true);
            Light moon = CreateDirectionalLight("Moon", new Color(0.55f, 0.65f, 0.9f), 0.2f, false);

            var worldGo = new GameObject("World");
            world = worldGo.AddComponent<WorldGenerator>();
            yield return StartCoroutine(world.Generate((p, s) => loading.Set(p * 0.92f, s)));

            // ---------- save / spawn ----------
            SaveData save = (!SaveSystem.StartNewGame && SaveSystem.HasSave) ? SaveSystem.Load() : null;
            SaveSystem.StartNewGame = false;
            Vector3 spawnPos = world.SpawnPosition;
            Quaternion spawnRot = world.SpawnRotation;
            if (save != null)
            {
                Vector3 saved = new Vector3(save.px, save.py, save.pz);
                if (Mathf.Abs(saved.x) < WorldGenerator.Half - 30f && Mathf.Abs(saved.z) < WorldGenerator.Half - 30f)
                {
                    spawnPos = world.GroundedPosition(saved, 0.8f);
                    spawnRot = Quaternion.Euler(0f, save.yaw, 0f);
                }
            }

            loading.Set(0.95f, "Starting engine");
            yield return null;

            bool usePrefab = playerCarPrefab != null && playerCarPrefab.GetComponent<CarDoorController>() != null;
            PlayerPaint = playerCarColor;
            GameObject carGo = usePrefab ? Instantiate(playerCarPrefab, spawnPos, spawnRot) : CarBuilder.BuildPlayerCar(playerCarColor, true);
            carGo.name = "PlayerCar";
            PlaceCar(carGo, spawnPos, spawnRot);
            car = carGo.GetComponent<CarController>();
            if (car == null)
            {
                Debug.LogError("The player car prefab has no CarController. Building the default car instead.");
                Destroy(carGo);
                carGo = CarBuilder.BuildPlayerCar(playerCarColor, true);
                PlaceCar(carGo, spawnPos, spawnRot);
                car = carGo.GetComponent<CarController>();
            }
            if (carGo.GetComponent<CarAudio>() == null) carGo.AddComponent<CarAudio>();
            CarDamage playerDamage = carGo.GetComponent<CarDamage>();
            if (playerDamage == null) playerDamage = carGo.AddComponent<CarDamage>();
            playerDamage.IsPlayerCar = true;
            playerDamage.SetMaxHealth(220f);
            Layers.SetLayerRecursive(carGo, Layers.PlayerCar);

            camController = cam.GetComponent<CarCameraController>();
            if (camController == null) camController = cam.gameObject.AddComponent<CarCameraController>();
            camController.SetTarget(carGo.transform, carGo.GetComponent<Rigidbody>());

            character = CharacterBuilder.Build(playerCharacterPrefab);
            interaction = new GameObject("PlayerInteraction").AddComponent<VehicleInteraction>();
            interaction.Init(car, character, camController);
            weapons = character.gameObject.AddComponent<PlayerWeapons>();
            weapons.Init(character, interaction, camController, cam);

            // ---------- systems ----------
            weather = new GameObject("Weather").AddComponent<WeatherSystem>();
            weather.Init(cam.transform, save != null ? (WeatherState)Mathf.Clamp(save.weatherState, 0, 4) : WeatherState.Clear);
            dayNight = new GameObject("DayNight").AddComponent<DayNightCycle>();
            dayNight.Init(sun, moon, cam, save != null ? save.timeOfDay : startTimeOfDay);
            new GameObject("Clouds").AddComponent<CloudLayer>().Init(cam.transform);
            new GameObject("Traffic").AddComponent<TrafficManager>().Init(world, carGo.transform);
            new GameObject("AmbientAudio").AddComponent<AmbientAudio>().Init(carGo.transform);
            crowd = new GameObject("Pedestrians").AddComponent<NpcManager>();
            crowd.Init(world, car, character.transform);

            hud = new GameObject("HUD").AddComponent<HUD>();
            hud.Init(car, world, character);
            houseEntry = new GameObject("HouseEntry").AddComponent<HouseEntry>();
            houseEntry.Init(character, interaction, camController);
            new GameObject("Rides").AddComponent<RideSystem>().Init(character, interaction, camController);
            new GameObject("Wanted").AddComponent<WantedSystem>().Init(world, car, character);
            GameplayHub.Create(world, interaction, car, character, save);
            WeaponHUD.Create();
            new GameObject("PauseMenu").AddComponent<PauseMenu>().Init(this);
            if (Application.isMobilePlatform || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-owdMobileUI") >= 0) MobileControls.Create();

            ApplyCameraSettings();
            GameSettings.Changed += OnSettingsChanged;

            loading.Close();
            bool touch = Application.isMobilePlatform || MobileControls.Active;
            hud.ShowMessage(touch ? "Turn the wheel to steer - tap EXIT to walk" :
                (save != null ? "Welcome back! Press F anytime to exit/enter the car." : "Welcome! Press F to step out & walk, or drive anywhere."), 5.5f);
            ready = true;
            string[] args = System.Environment.GetCommandLineArgs();
            if (System.Array.IndexOf(args, "-owdSmokeTest") >= 0) StartCoroutine(SmokeTest());
            int shotsArg = System.Array.IndexOf(args, "-owdShots");
            if (shotsArg >= 0 && shotsArg + 1 < args.Length) StartCoroutine(ShotsTest(args[shotsArg + 1]));
            if (System.Array.IndexOf(args, "-owdPerf") >= 0) StartCoroutine(PerfProbe());
            int wsArg = System.Array.IndexOf(args, "-owdWeaponShots");
            if (wsArg >= 0 && wsArg + 1 < args.Length) StartCoroutine(WeaponShotsTest(args[wsArg + 1]));
            int csArg = System.Array.IndexOf(args, "-owdCityShots");
            if (csArg >= 0 && csArg + 1 < args.Length) StartCoroutine(CityShotsTest(args[csArg + 1]));
            int swArg = System.Array.IndexOf(args, "-owdCarSwapShots");
            if (swArg >= 0 && swArg + 1 < args.Length) StartCoroutine(CarSwapShotsTest(args[swArg + 1]));
            int prArg = System.Array.IndexOf(args, "-owdProneShots");
            if (prArg >= 0 && prArg + 1 < args.Length) StartCoroutine(ProneShotsTest(args[prArg + 1]));
            int isArg = System.Array.IndexOf(args, "-owdIslandShots");
            if (isArg >= 0 && isArg + 1 < args.Length) StartCoroutine(IslandShotsTest(args[isArg + 1]));
            int carArg = System.Array.IndexOf(args, "-owdCareerShots");
            if (carArg >= 0 && carArg + 1 < args.Length) StartCoroutine(CareerShotsTest(args[carArg + 1]));
            int armyArg = System.Array.IndexOf(args, "-owdArmyShots");
            if (armyArg >= 0 && armyArg + 1 < args.Length) StartCoroutine(ArmyShotsTest(args[armyArg + 1]));
            int dateArg = System.Array.IndexOf(args, "-owdDateShots");
            if (dateArg >= 0 && dateArg + 1 < args.Length) StartCoroutine(DateShotsTest(args[dateArg + 1]));
            int hotelArg = System.Array.IndexOf(args, "-owdHotelShots");
            if (hotelArg >= 0 && hotelArg + 1 < args.Length) StartCoroutine(HotelShotsTest(args[hotelArg + 1]));
            int mapArg = System.Array.IndexOf(args, "-owdMapShots");
            if (mapArg >= 0 && mapArg + 1 < args.Length) StartCoroutine(MapShotsTest(args[mapArg + 1]));
            int colArg = System.Array.IndexOf(args, "-owdColonyShots");
            if (colArg >= 0 && colArg + 1 < args.Length) StartCoroutine(ColonyShotsTest(args[colArg + 1]));
        }

        void LookFrom(Vector3 from, Vector3 at)
        {
            cam.transform.position = from;
            cam.transform.LookAt(at);
        }

        /// <summary>Automated visual check of the realistic city: vehicle line-up, skyline, landmarks, junctions, NPCs, and a lamp-post crash.</summary>
        IEnumerator CityShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            Debug.Log("[CITY] placed=" + CityDresser.PlacedCount + " realSkyline=" + CityDresser.HasRealSkyline + " realLamps=" + CityDresser.HasRealLamps);
            yield return new WaitForSeconds(2f);

            // Vehicle line-up on a platform high in the sky: every front should point to the red cube (+Z)
            car.ResetCar(new Vector3(0f, 900f, -40f), Quaternion.identity);
            car.Body.isKinematic = true;
            if (camController != null) camController.enabled = false;
            var show = new GameObject("Showroom").transform;
            var plat = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plat.transform.SetParent(show, false);
            plat.transform.position = new Vector3(60f, 599.5f, 0f);
            plat.transform.localScale = new Vector3(160f, 1f, 40f);
            ModelSpec[] vs = RealisticTraffic.AllForShowroom;
            float x = 0f;
            for (int i = 0; i < vs.Length; i++)
            {
                Bounds b;
                if (!RealisticAssets.TryGetBounds(vs[i], out b)) { Debug.Log("[CITY] missing vehicle " + vs[i].Path); continue; }
                x += b.size.x * 0.5f + 1.5f;
                GameObject v = RealisticAssets.Spawn(vs[i], show, new Vector3(x, 600f, 0f), Quaternion.identity);
                var mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
                mark.transform.SetParent(show, false);
                mark.transform.position = new Vector3(x, 600.3f, b.size.z * 0.5f + 0.8f);
                mark.transform.localScale = Vector3.one * 0.6f;
                mark.GetComponent<Renderer>().sharedMaterial = MaterialLibrary.Emissive("ShowMark", Color.red, Color.red * 2f);
                Debug.Log("[CITY] vehicle #" + i + " " + vs[i].Path + " at x=" + x.ToString("0.0") + " size=" + b.size.ToString("0.0"));
                x += b.size.x * 0.5f + 1.5f;
            }
            float mid = x * 0.5f;
            LookFrom(new Vector3(mid, 660f, 75f), new Vector3(mid, 600f, 0f));
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "c01_vehicles_top");
            LookFrom(new Vector3(mid * 0.3f, 603f, 18f), new Vector3(mid * 0.3f, 601f, 0f));
            yield return new WaitForSeconds(0.3f);
            yield return Snap(dir, "c02_vehicles_left_front");
            LookFrom(new Vector3(mid * 1.5f, 605f, 24f), new Vector3(mid * 1.5f, 601f, 0f));
            yield return new WaitForSeconds(0.3f);
            yield return Snap(dir, "c03_vehicles_right_front");
            Destroy(show.gameObject);
            car.Body.isKinematic = false;

            // Skyline and streets
            float cy = world.CityHeight;
            car.ResetCar(new Vector3(170f, cy + 0.8f, 30f), Quaternion.identity);
            yield return new WaitForSeconds(1.5f);
            LookFrom(new Vector3(-150f, cy + 140f, -170f), new Vector3(170f, cy + 40f, 170f));
            yield return new WaitForSeconds(1f);
            yield return Snap(dir, "c04_skyline_aerial");
            LookFrom(new Vector3(500f, cy + 60f, 420f), new Vector3(170f, cy + 50f, 170f));
            yield return new WaitForSeconds(1f);
            yield return Snap(dir, "c05_skyline_ne");
            LookFrom(new Vector3(172f, cy + 1.7f, 40f), new Vector3(172f, cy + 8f, 140f));
            yield return new WaitForSeconds(1f);
            yield return Snap(dir, "c06_street_level");
            LookFrom(new Vector3(160f, cy + 2.5f, 100f), new Vector3(150f, cy + 1f, 120f));
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "c07_sidewalk_props");
            LookFrom(new Vector3(205f, cy + 9f, 178f), new Vector3(225f, cy + 2f, 215f));
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "c08_fountain_plaza");
            LookFrom(new Vector3(178f, cy + 6f, 2f), new Vector3(200f, cy + 1f, 30f));
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "c09_parked_cars");

            // Landmarks out of town
            foreach (MapLandmark lm in world.Landmarks)
            {
                if (lm.Kind != 4 || lm.Name == "DOWNTOWN" || lm.Name == "TUSCAN VILLA") continue;
                float gy = world.SampleHeight(lm.Pos.x, lm.Pos.y);
                car.ResetCar(new Vector3(lm.Pos.x + 30f, world.SampleHeight(lm.Pos.x + 30f, lm.Pos.y - 30f) + 3f, lm.Pos.y - 30f), Quaternion.identity);
                yield return new WaitForSeconds(1.2f);
                LookFrom(new Vector3(lm.Pos.x + 22f, gy + 8f, lm.Pos.y - 22f), new Vector3(lm.Pos.x, gy + 5f, lm.Pos.y));
                yield return new WaitForSeconds(0.6f);
                yield return Snap(dir, "c10_landmark_" + lm.Name.Replace(" ", ""));
            }

            // A signal junction: pedestrian lights and signs
            Vector2 j = new Vector2(0f, 340f);
            float jy = world.SampleHeight(j.x, j.y);
            car.ResetCar(new Vector3(3.8f, jy + 0.8f, 270f), Quaternion.identity);
            yield return new WaitForSeconds(1.5f);
            LookFrom(new Vector3(-6f, jy + 3f, 290f), new Vector3(8f, jy + 2f, 330f));
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "c11_junction");

            // Highway lamps and traffic
            car.ResetCar(new Vector3(3.8f, world.SampleHeight(3.8f, -460f) + 0.8f, -460f), Quaternion.identity);
            if (camController != null) { camController.enabled = true; camController.SnapBehind(); }
            yield return new WaitForSeconds(4f);
            yield return Snap(dir, "c12_highway_drive");
            if (camController != null) camController.enabled = false;
            TrafficCar nearest = null;
            float best = float.MaxValue;
            foreach (TrafficCar tc in FindObjectsByType<TrafficCar>(FindObjectsSortMode.None))
            {
                if (!tc.gameObject.activeSelf) continue;
                float d = (tc.transform.position - car.transform.position).sqrMagnitude;
                if (d < best) { best = d; nearest = tc; }
            }
            for (int k = 0; k < 3 && nearest != null; k++)
            {
                for (int f = 0; f < 30; f++)
                {
                    Transform t = nearest.transform;
                    LookFrom(t.position + t.right * 6f + t.forward * 5f + Vector3.up * 2.2f, t.position + Vector3.up * 0.8f);
                    yield return null;
                }
                yield return Snap(dir, "c13_traffic_" + k + "_" + nearest.name);
                TrafficCar next = null;
                best = float.MaxValue;
                foreach (TrafficCar tc in FindObjectsByType<TrafficCar>(FindObjectsSortMode.None))
                {
                    if (!tc.gameObject.activeSelf || tc == nearest || tc.name == nearest.name) continue;
                    float d = (tc.transform.position - car.transform.position).sqrMagnitude;
                    if (d < best) { best = d; next = tc; }
                }
                nearest = next;
            }

            // Crash test: drive the car into a downtown lamp post at ~55 km/h
            BreakableProp target = null;
            foreach (BreakableProp bp in FindObjectsByType<BreakableProp>(FindObjectsSortMode.None))
                if (bp.name.Contains("street_lamp_01") && bp.transform.position.x > 100f && bp.transform.position.x < 160f && bp.transform.position.z < 30f) { target = bp; break; }
            if (target != null)
            {
                Vector3 tp = target.transform.position;
                Vector3 start = tp + new Vector3(0f, 0.8f, -14f);
                car.ResetCar(start, Quaternion.identity);
                yield return new WaitForSeconds(1f);
                Compat.SetVelocity(car.Body, Vector3.forward * 15f);
                LookFrom(tp + new Vector3(9f, 3f, -6f), tp + Vector3.up * 2f);
                float t0 = Time.time;
                while (Time.time - t0 < 1.6f && !target.Broken)
                {
                    Compat.SetVelocity(car.Body, new Vector3(0f, Compat.GetVelocity(car.Body).y, 15f));
                    yield return new WaitForFixedUpdate();
                }
                float speedAfter = Compat.GetVelocity(car.Body).magnitude;
                yield return new WaitForSeconds(0.25f);
                yield return Snap(dir, "c14_lamp_crash");
                Debug.Log("[CITY] lamp crash: broken=" + target.Broken + " carSpeedAfter=" + (speedAfter * 3.6f).ToString("0") + "km/h");
            }
            else Debug.Log("[CITY] no lamp found for the crash test");

            // NPC close-ups (one per model)
            car.ResetCar(new Vector3(170f, cy + 0.8f, 60f), Quaternion.identity);
            yield return new WaitForSeconds(4f);
            var seen = new System.Collections.Generic.HashSet<string>();
            foreach (NpcWalker nw in FindObjectsByType<NpcWalker>(FindObjectsSortMode.None))
            {
                if (!nw.gameObject.activeSelf || seen.Contains(nw.name)) continue;
                seen.Add(nw.name);
                for (int k = 0; k < 30; k++)
                {
                    Vector3 np = nw.transform.position;
                    LookFrom(np + nw.transform.right * 2.6f + nw.transform.forward * 1.6f + Vector3.up * 1.2f, np + Vector3.up * 0.9f);
                    yield return null;
                }
                yield return Snap(dir, "c15_npc_" + nw.name);
            }
            Debug.Log("[CITY] npc models seen=" + seen.Count + " crowd=" + (crowd != null ? crowd.Count : 0));
            Debug.Log("[CITY] done fps~" + (1f / Time.smoothDeltaTime).ToString("0"));
            Application.Quit();
        }

        /// <summary>Automated visual check of the Westside Colony: every building model alone (front = red cube), then the streets, bazaar, parking, plaza and a house interior.</summary>
        IEnumerator ColonyShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            Debug.Log("[COLONY] placed=" + ColonyBuilder.PlacedCount + " walkIn=" + ColonyBuilder.EnterableDoors.Count + " city=" + CityDresser.PlacedCount);
            yield return new WaitForSeconds(2f);
            // Walk-in test: stand outside each of the first houses, press "E", check we end up indoors
            for (int k = 0; k < Mathf.Min(3, ColonyBuilder.WalkInHouses.Count); k++)
            {
                Vector3 inside;
                if (!houseEntry.DebugEnter(k, out inside)) { Debug.Log("[WALKIN] house " + k + " no inside spot"); continue; }
                yield return new WaitForSeconds(2f);
                Vector3 now = character.transform.position;
                Debug.Log("[WALKIN] house " + k + " " + ColonyBuilder.WalkInHouses[k].name + " spawn=" + inside.ToString("F1") + " after2s=" + now.ToString("F1") + " drift=" + Vector3.Distance(now, inside).ToString("F2"));
                yield return Snap(dir, "w_inside_" + k);
                houseEntry.DebugExit();
                yield return new WaitForSeconds(1.2f);
                yield return Snap(dir, "w_outside_" + k);
            }
            if (camController != null) camController.enabled = false;
            car.ResetCar(new Vector3(0f, 900f, -40f), Quaternion.identity);
            car.Body.isKinematic = true;

            var plat = GameObject.CreatePrimitive(PrimitiveType.Cube);
            plat.transform.position = new Vector3(0f, 599.5f, 0f);
            plat.transform.localScale = new Vector3(260f, 1f, 260f);
            ModelSpec[] specs = ColonyBuilder.AllForShowroom;
            for (int i = 0; i < specs.Length; i++)
            {
                Bounds b;
                if (!RealisticAssets.TryGetBounds(specs[i], out b)) { Debug.Log("[COLONY] missing " + specs[i].Path); continue; }
                GameObject m = RealisticAssets.Spawn(specs[i], null, new Vector3(0f, 600f, 0f), Quaternion.identity);
                var mark = GameObject.CreatePrimitive(PrimitiveType.Cube);
                float ms = Mathf.Clamp(b.size.x * 0.06f, 0.3f, 3f);
                mark.transform.position = new Vector3(0f, 600f + ms * 0.5f, b.size.z * 0.5f + ms);
                mark.transform.localScale = Vector3.one * ms;
                mark.GetComponent<Renderer>().sharedMaterial = MaterialLibrary.Emissive("ShowMark", Color.red, Color.red * 2f);
                float r = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
                LookFrom(new Vector3(r * 0.55f, 600f + b.size.y * 0.55f + r * 0.25f, b.size.z * 0.5f + r * 1.05f + 2f), new Vector3(0f, 600f + b.size.y * 0.4f, 0f));
                yield return new WaitForSeconds(0.35f);
                string nm = System.IO.Path.GetFileName(specs[i].Path) + (specs[i].Parts != null ? "_" + specs[i].Parts[0] : "");
                yield return Snap(dir, "k" + i.ToString("00") + "_" + nm.Replace(" ", ""));
                Debug.Log("[COLONY] model #" + i + " " + nm + " size=" + b.size.ToString("0.0"));
                Destroy(m);
                Destroy(mark);
            }
            Destroy(plat);
            car.Body.isKinematic = false;

            float y = WorldGenerator.ColonyHeight;
            car.ResetCar(new Vector3(-150f, y + 0.8f, -200f), Quaternion.identity);
            yield return new WaitForSeconds(2f);
            string[] names = { "m01_colony_aerial", "m02_bazaar_aerial", "m03_market_street", "m04_rosewood_lane", "m05_colony_road", "m06_parking", "m07_plaza", "m08_banyan_street", "m09_houses_close" };
            Vector3[] from =
            {
                new Vector3(-400f, y + 140f, -400f), new Vector3(40f, y + 70f, -250f), new Vector3(-143f, y + 2.2f, -166f), new Vector3(-332f, y + 2f, -251.5f),
                new Vector3(-147f, y + 2f, -330f), new Vector3(-112f, y + 14f, -118f), new Vector3(-24f, y + 10f, -20f), new Vector3(-242f, y + 2f, -245f), new Vector3(-300f, y + 4f, -263f),
            };
            Vector3[] at =
            {
                new Vector3(-150f, y, -170f), new Vector3(-80f, y, -170f), new Vector3(0f, y + 3f, -170f), new Vector3(-150f, y + 3f, -255f),
                new Vector3(-150f, y + 3f, -170f), new Vector3(-80f, y, -90f), new Vector3(-50f, y + 3f, -47f), new Vector3(-245f, y + 3f, -90f), new Vector3(-280f, y + 3f, -272f),
            };
            for (int i = 0; i < names.Length; i++)
            {
                car.ResetCar(new Vector3(at[i].x, y + 30f, at[i].z), Quaternion.identity);
                car.Body.isKinematic = true;
                LookFrom(from[i], at[i]);
                yield return new WaitForSeconds(1.2f);
                yield return Snap(dir, names[i]);
            }
            car.Body.isKinematic = false;

            // Inside the first walk-in buildings
            for (int k = 0; k < Mathf.Min(3, ColonyBuilder.EnterableDoors.Count); k++)
            {
                Ray d = ColonyBuilder.EnterableDoors[k];
                LookFrom(d.origin + d.direction * 5f + Vector3.up * 1.6f, d.origin + d.direction * 12f + Vector3.up * 1.2f);
                yield return new WaitForSeconds(0.6f);
                yield return Snap(dir, "m10_inside_" + k);
                LookFrom(d.origin - d.direction * 6f + Vector3.up * 1.8f, d.origin + d.direction * 4f + Vector3.up * 2f);
                yield return new WaitForSeconds(0.4f);
                yield return Snap(dir, "m11_door_" + k);
            }

            foreach (MapLandmark lm in world.Landmarks)
            {
                if (lm.Name != "Thatch Village") continue;
                float gy = world.SampleHeight(lm.Pos.x, lm.Pos.y);
                car.ResetCar(new Vector3(lm.Pos.x + 40f, world.SampleHeight(lm.Pos.x + 40f, lm.Pos.y - 40f) + 3f, lm.Pos.y - 40f), Quaternion.identity);
                yield return new WaitForSeconds(1.2f);
                LookFrom(new Vector3(lm.Pos.x + 30f, gy + 12f, lm.Pos.y - 30f), new Vector3(lm.Pos.x, gy + 3f, lm.Pos.y));
                yield return new WaitForSeconds(0.6f);
                yield return Snap(dir, "m12_thatch_village");
            }

            // Drive down Market Street behind the car
            car.ResetCar(new Vector3(-320f, y + 0.8f, -172.8f), Quaternion.Euler(0f, 90f, 0f));
            if (camController != null) { camController.enabled = true; camController.SnapBehind(); }
            float t0 = Time.time;
            while (Time.time - t0 < 5f)
            {
                Compat.SetVelocity(car.Body, new Vector3(12f, Compat.GetVelocity(car.Body).y, 0f));
                yield return new WaitForFixedUpdate();
            }
            yield return Snap(dir, "m13_drive_market_street");
            Debug.Log("[COLONY] drive end x=" + car.transform.position.x.ToString("0") + " z=" + car.transform.position.z.ToString("0"));
            Debug.Log("[COLONY] done fps~" + (1f / Time.smoothDeltaTime).ToString("0"));
            Application.Quit();
        }

        /// <summary>Automated visual check of the weapons: poses, muzzle flash, blood, ragdoll and blood pool.</summary>
        /// <summary>Automated check of taking other cars: walk up to a parked car, take it, drive it, then take the old one back.</summary>
        IEnumerator CarSwapShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(2f);
            // nearest parked realistic car to the city centre
            VehicleLook target = null;
            float best = float.MaxValue;
            foreach (VehicleLook v in FindObjectsByType<VehicleLook>(FindObjectsSortMode.None))
            {
                if (v.Spec == null || v.GetComponent<TrafficCar>() != null) continue;
                float d = v.transform.position.sqrMagnitude;
                if (d < best) { best = d; target = v; }
            }
            if (target == null) { Debug.Log("[SWAP] no parked car found"); Application.Quit(); yield break; }
            Vector3 tp = target.transform.position;
            Debug.Log("[SWAP] target " + target.name + " at " + tp.ToString("F0") + " len=" + target.Length.ToString("F1"));

            // park our car 15 m away and stand next to the target
            Vector3 park = tp + target.transform.right * 15f;
            RaycastHit gh;
            if (Physics.Raycast(park + Vector3.up * 30f, Vector3.down, out gh, 80f)) park = gh.point;
            car.ResetCar(park + Vector3.up * 0.5f, target.transform.rotation);
            yield return new WaitForSeconds(1f);
            Vector3 stand = tp - target.transform.right * 2.6f;
            if (Physics.Raycast(stand + Vector3.up * 30f, Vector3.down, out gh, 80f)) stand = gh.point + Vector3.up * 0.05f;
            interaction.PlaceOnFootAt(stand, Quaternion.LookRotation(target.transform.right));
            if (camController != null) camController.SnapBehind();
            yield return new WaitForSeconds(1f);
            Debug.Log("[SWAP] takeable=" + (interaction.TakeableCar != null ? interaction.TakeableCar.name : "none") + " ownNear=" + interaction.CanEnterNearbyCar);
            yield return Snap(dir, "s1_before");

            interaction.RequestToggle();
            float t = 0f;
            while (interaction.CurrentState != VehicleInteraction.State.Driving && t < 12f) { t += Time.deltaTime; yield return null; }
            yield return new WaitForSeconds(0.5f);
            Transform worn = car.transform.Find("WornModel");
            Debug.Log("[SWAP] state=" + interaction.CurrentState + " carAt=" + car.transform.position.ToString("F0") + " worn=" + (worn != null) +
                      " targetGone=" + (target == null) + " parkedLeft=" + (GameObject.Find("ParkedPlayerCar") != null));
            yield return Snap(dir, "s2_driving_taken");

            // drive it forward a bit
            Vector3 p0 = car.transform.position;
            GameInput.TouchVertical = 1f;
            yield return new WaitForSeconds(3f);
            GameInput.TouchVertical = 0f;
            Debug.Log("[SWAP] moved=" + Vector3.Distance(p0, car.transform.position).ToString("F1") + " m");
            yield return Snap(dir, "s3_moving");

            // get out and take the original car back
            car.ResetCar(car.transform.position, car.transform.rotation);
            interaction.RequestToggle();
            t = 0f;
            while (!interaction.IsOnFoot && t < 12f) { t += Time.deltaTime; yield return null; }
            GameObject old = GameObject.Find("ParkedPlayerCar");
            if (old != null)
            {
                Vector3 s2 = old.transform.position - old.transform.right * 2.6f;
                if (Physics.Raycast(s2 + Vector3.up * 30f, Vector3.down, out gh, 80f)) s2 = gh.point + Vector3.up * 0.05f;
                interaction.PlaceOnFootAt(s2, Quaternion.LookRotation(old.transform.right));
                yield return new WaitForSeconds(0.6f);
                yield return Snap(dir, "s4_old_car");
                interaction.RequestToggle();
                t = 0f;
                while (interaction.CurrentState != VehicleInteraction.State.Driving && t < 12f) { t += Time.deltaTime; yield return null; }
                yield return new WaitForSeconds(0.5f);
                worn = car.transform.Find("WornModel");
                Debug.Log("[SWAP] back in original: state=" + interaction.CurrentState + " worn=" + (worn != null));
                yield return Snap(dir, "s5_original_again");
            }
            Debug.Log("[SWAP] done");
            Application.Quit();
        }

        /// <summary>Automated pose check of lying down / crawling (side, front and gameplay camera).</summary>
        IEnumerator ProneShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(2f);
            car.ResetCar(new Vector3(170f, world.CityHeight + 0.8f, 60f), Quaternion.identity);
            yield return new WaitForSeconds(1.5f);
            Vector3 fp = car.transform.position + car.transform.right * 5f + car.transform.forward * 4f;
            RaycastHit gh;
            if (Physics.Raycast(fp + Vector3.up * 20f, Vector3.down, out gh, 60f)) fp = gh.point + Vector3.up * 0.05f;
            interaction.PlaceOnFootAt(fp, car.transform.rotation);
            if (camController != null) camController.SnapBehind();
            yield return new WaitForSeconds(1.5f);
            Debug.Log("[PRONE] on foot=" + interaction.IsOnFoot + " bones=" + character.HasBoneRig);
            yield return SideSnap(dir, "p0_stand_side", 1f);
            float[] phases = { 0f, Mathf.PI * 0.5f, Mathf.PI * 1.5f };
            for (int i = 0; i < phases.Length; i++)
            {
                character.DebugProne(true, phases[i], i == 0 ? 0f : character.crawlSpeed);
                yield return new WaitForSeconds(0.3f);
                yield return SideSnap(dir, "p" + (i + 1) + "a_prone_side", 1f);
                yield return SideSnap(dir, "p" + (i + 1) + "b_prone_front", -1f);
                if (camController != null) camController.SnapBehind();
                yield return new WaitForSeconds(0.5f);
                yield return Snap(dir, "p" + (i + 1) + "c_prone_cam");
            }
            Vector3 lie = character.transform.position;
            character.DebugPoseSpeed = -1f;
            bool up = character.SetProne(false);
            yield return new WaitForSeconds(1f);
            Debug.Log("[PRONE] lie=" + lie.ToString("F2") + " stoodUp=" + up + " now=" + character.transform.position.ToString("F2") + " prone=" + character.IsProne);
            yield return SideSnap(dir, "p9_stood_side", 1f);
            Application.Quit();
        }

        IEnumerator WeaponShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(2f);
            Vector3 spot = new Vector3(170f, world.CityHeight + 0.8f, 60f);
            car.ResetCar(spot, Quaternion.identity);
            if (camController != null) camController.SnapBehind();
            yield return new WaitForSeconds(2.5f);
            interaction.RequestToggle();
            float t = 0f;
            while (!interaction.IsOnFoot && t < 10f) { t += Time.deltaTime; yield return null; }
            yield return new WaitForSeconds(1.5f);
            Debug.Log("[WSHOTS] on foot=" + interaction.IsOnFoot + " bones=" + character.HasBoneRig);

            string[] names = { "", "pistol", "rifle", "shotgun" };
            for (int k = 1; k <= 3; k++)
            {
                weapons.Select(k);
                weapons.DebugSetAim(false);
                yield return new WaitForSeconds(1.3f);
                yield return Snap(dir, "w" + k + "a_" + names[k] + "_ready");
                weapons.DebugSetAim(true);
                yield return new WaitForSeconds(0.9f);
                yield return Snap(dir, "w" + k + "b_" + names[k] + "_aim");
                yield return SideSnap(dir, "w" + k + "c_" + names[k] + "_side", 1f);
                yield return SideSnap(dir, "w" + k + "d_" + names[k] + "_front", -1f);
            }

            // Shoot an NPC standing 7 m ahead with the rifle
            for (int round = 0; round < 2; round++)
            {
                NpcWalker target = null;
                float best = float.MaxValue;
                foreach (NpcWalker nw in FindObjectsByType<NpcWalker>(FindObjectsSortMode.None))
                {
                    if (!nw.gameObject.activeSelf || nw.Dead) continue;
                    float d = (nw.transform.position - character.transform.position).sqrMagnitude;
                    if (d < best) { best = d; target = nw; }
                }
                if (target == null) { Debug.Log("[WSHOTS] no NPC found"); break; }
                Vector3 f = character.transform.forward;
                Vector3 tp = character.transform.position + f * (round == 0 ? 7f : 5f);
                target.DebugHold(tp, Quaternion.LookRotation(-f, Vector3.up));
                weapons.Select(round == 0 ? 2 : 3);
                weapons.DebugSetAim(true);
                yield return new WaitForSeconds(1.4f);
                string w = round == 0 ? "rifle" : "shotgun";
                weapons.DebugAimAt(target.transform.position + Vector3.up * 1.25f);
                yield return new WaitForSeconds(0.4f);
                yield return Snap(dir, "w" + (5 + round * 5) + "a_" + w + "_target");
                for (int k = 0; k < 4; k++) { weapons.DebugAimAt(target.transform.position + Vector3.up * 1.25f); yield return null; }
                weapons.DebugFire();
                yield return Snap(dir, "w" + (5 + round * 5) + "b_" + w + "_flash_hit");
                yield return new WaitForSeconds(0.06f);
                yield return Snap(dir, "w" + (5 + round * 5) + "c_" + w + "_blood");
                int shots = 0;
                while (!target.Dead && shots < 12)
                {
                    yield return new WaitForSeconds(round == 0 ? 0.12f : 0.95f);
                    for (int k = 0; k < 3; k++) { weapons.DebugAimAt(target.transform.position + Vector3.up * 1.25f); yield return null; }
                    weapons.DebugFire();
                    shots++;
                }
                Debug.Log("[WSHOTS] " + w + " target dead=" + target.Dead + " after " + (shots + 1) + " shots, health=" + target.Health);
                yield return new WaitForSeconds(0.35f);
                yield return Snap(dir, "w" + (5 + round * 5) + "d_" + w + "_falling");
                yield return new WaitForSeconds(2.2f);
                yield return Snap(dir, "w" + (5 + round * 5) + "e_" + w + "_body");
                yield return new WaitForSeconds(5f);
                // close-up of the body and the blood
                Corpse c = target.GetComponent<Corpse>();
                Vector3 cp = c != null && c.rag != null && c.rag.pelvis != null ? c.rag.pelvis.position : target.transform.position;
                if (camController != null) camController.enabled = false;
                cam.transform.position = cp + new Vector3(1.8f, 1.6f, -1.8f);
                cam.transform.LookAt(cp);
                yield return null;
                yield return Snap(dir, "w" + (5 + round * 5) + "f_" + w + "_corpse_closeup");
                if (camController != null) camController.enabled = true;
                yield return new WaitForSeconds(0.5f);
            }
            Debug.Log("[WSHOTS] kills=" + (crowd != null ? crowd.Kills : -1) + " fps~" + (1f / Time.smoothDeltaTime).ToString("0"));
            Debug.Log("[WSHOTS] done");
            Application.Quit();
        }

        IEnumerator SideSnap(string dir, string name, float side)
        {
            weapons.DebugFreezeAim(true);
            if (camController != null) camController.enabled = false;
            Transform ct = character.transform;
            Vector3 c = ct.position + Vector3.up * 1.25f;
            cam.transform.position = side > 0f ? c + ct.right * 2.3f + ct.forward * 0.6f + Vector3.up * 0.15f
                                               : c + ct.forward * 2.4f + ct.right * 0.5f + Vector3.up * 0.1f;
            cam.transform.LookAt(c);
            yield return null;
            yield return null;
            yield return Snap(dir, name);
            if (camController != null) camController.enabled = true;
            weapons.DebugFreezeAim(false);
            yield return null;
        }

        /// <summary>Automated profiling: average frame time at several spots with each system toggled off.</summary>
        IEnumerator PerfProbe()
        {
            yield return new WaitForSeconds(4f);
            var spots = new[]
            {
                new Vector4(3.8f, -460f, 0f, 1f),   // slow expressway view (on foot)
                new Vector4(3.8f, -135f, 0f, 0f),   // spawn
                new Vector4(-1060f, 337f, -90f, 0f),// forest / river
                new Vector4(170f, 60f, 0f, 0f),     // downtown
                new Vector4(-150f, -230f, 0f, 0f),  // Westside Colony (Colony Road, facing the bazaar)
                new Vector4(-320f, -172.8f, 90f, 0f), // Market Street, looking down the whole colony
            };
            string[] groups = { "Terrain", "RoadsAndBridges", "BuildingsAndEstates", "GlbForest", "StonesAndRocks", "SwayingGrass", "Lakes", "RiversAndStreams", "Traffic", "Pedestrians", "Clouds", "Weather", "RealisticCity", "WestsideColony", "DowntownSkyline" };
            foreach (Vector4 sp in spots)
            {
                car.ResetCar(new Vector3(sp.x, world.SampleHeight(sp.x, sp.y) + 0.8f, sp.y), Quaternion.Euler(0f, sp.z, 0f));
                if (camController != null) camController.SnapBehind();
                yield return new WaitForSeconds(3f);
                if (sp.w > 0.5f && !interaction.IsOnFoot)
                {
                    interaction.RequestToggle();
                    float tt = 0f;
                    while (!interaction.IsOnFoot && tt < 8f) { tt += Time.deltaTime; yield return null; }
                    yield return new WaitForSeconds(2f);
                }
                float baseMs = 0f;
                yield return MeasureMs(v => baseMs = v);
                string line = "[PERF] spot (" + sp.x + "," + sp.y + ") base=" + baseMs.ToString("0.0") + "ms";
                foreach (string g in groups)
                {
                    GameObject go = GameObject.Find(g);
                    if (go == null) { line += " | " + g + "=n/a"; continue; }
                    go.SetActive(false);
                    float ms = 0f;
                    yield return MeasureMs(v => ms = v);
                    go.SetActive(true);
                    line += " | -" + g + "=" + (baseMs - ms).ToString("0.0");
                }
                ShadowQuality sq = QualitySettings.shadows;
                QualitySettings.shadows = ShadowQuality.Disable;
                float noShadow = 0f;
                yield return MeasureMs(v => noShadow = v);
                QualitySettings.shadows = sq;
                line += " | -Shadows=" + (baseMs - noShadow).ToString("0.0");
                Camera c = Camera.main;
                c.enabled = false;
                float noCam = 0f;
                yield return MeasureMs(v => noCam = v);
                c.enabled = true;
                line += " | cpuOnly(noCamera)=" + noCam.ToString("0.0") + "ms";
                Debug.Log(line);
                if (interaction.IsOnFoot)
                {
                    interaction.RequestToggle();
                    float tt = 0f;
                    while (!interaction.IsTransitioning && tt < 1f) { tt += Time.deltaTime; yield return null; }
                    while (interaction.IsTransitioning && tt < 10f) { tt += Time.deltaTime; yield return null; }
                }
            }
            Debug.Log("[PERF] done");
            Application.Quit();
        }

        IEnumerator MeasureMs(System.Action<float> result)
        {
            yield return null;
            yield return null;
            int frames = 0;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < 1.5f) { frames++; yield return null; }
            result((Time.realtimeSinceStartup - t0) * 1000f / Mathf.Max(1, frames));
        }

        /// <summary>Automated visual check: saves the map and screenshots of exit / walk / enter / forest, then quits.</summary>
        IEnumerator ShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "map.png"), world.MinimapTexture.EncodeToPNG());
            Debug.Log("[SHOTS] roads=" + world.Roads.Count + " blackwoodTrees=" + world.BigForestTrees.Count + " signals=" + world.SignalIntersections.Count +
                      " loadTime=" + Time.realtimeSinceStartup.ToString("0.0") + "s");
            yield return new WaitForSeconds(2.5f);
            yield return Snap(dir, "01_spawn");

            interaction.RequestToggle();
            yield return new WaitForSeconds(0.7f);
            yield return Snap(dir, "02_exit_door_opening");
            yield return new WaitForSeconds(0.9f);
            yield return Snap(dir, "03_exit_stepping_out");
            float t = 0f;
            while (!interaction.IsOnFoot && t < 8f) { t += Time.deltaTime; yield return null; }
            yield return Snap(dir, "04_on_foot");
            GameInput.ForcedVertical = 1f;
            yield return new WaitForSeconds(1.6f);
            yield return Snap(dir, "05_walking");
            GameInput.ForcedVertical = 0f;
            yield return new WaitForSeconds(0.8f);

            interaction.RequestToggle();
            yield return new WaitForSeconds(1.6f);
            yield return Snap(dir, "06_enter_open_door");
            yield return new WaitForSeconds(1.2f);
            yield return Snap(dir, "07_enter_sitting");
            t = 0f;
            while (interaction.IsTransitioning && t < 8f) { t += Time.deltaTime; yield return null; }
            yield return Snap(dir, "08_seated_door_closed");
            Debug.Log("[SHOTS] state after enter=" + interaction.CurrentState);

            // Drive on the Blackwood Forest Road and look at the huge forest
            RoadPath forestRoad = world.Roads.Find(r => r.Name == "Blackwood Forest Road");
            if (forestRoad != null)
            {
                int idx = forestRoad.Count / 3;
                Vector3 p = forestRoad.Points[idx];
                Vector3 f = forestRoad.FlatTangent(idx);
                car.ResetCar(p + new Vector3(f.z, 0f, -f.x) * forestRoad.OuterLaneOffset + Vector3.up * 0.8f, Quaternion.LookRotation(f, Vector3.up));
                if (camController != null) camController.SnapBehind();
                yield return new WaitForSeconds(3f);
                yield return Snap(dir, "09_blackwood_forest_road");
                GlbForestRenderer fr = FindAnyObjectByType<GlbForestRenderer>();
                if (fr != null) Debug.Log("[SHOTS] forest lod0=" + fr.LastLodCounts[0] + " lod1=" + fr.LastLodCounts[1] + " impostors=" + fr.LastLodCounts[2] + " tris=" + fr.LastTriangles);
            }
            car.ResetCar(new Vector3(-700f, world.SampleHeight(-700f, 120f) + 60f, 120f), Quaternion.Euler(0f, -90f, 0f));
            yield return new WaitForSeconds(0.2f);
            yield return Snap(dir, "10_forest_overview");
            Vector3 rv = new Vector3(-1060f, 0f, 337f);
            car.ResetCar(new Vector3(rv.x, world.SampleHeight(rv.x, rv.z) + 0.9f, rv.z), Quaternion.Euler(0f, -90f, 0f));
            if (camController != null) camController.SnapBehind();
            yield return new WaitForSeconds(2.5f);
            yield return Snap(dir, "10b_river_bridge");
            car.ResetCar(new Vector3(-1150f, 48f, 120f), Quaternion.Euler(0f, 180f, 0f));
            yield return new WaitForSeconds(0.15f);
            yield return Snap(dir, "10c_river_above");
            Vector3 grand = new Vector3(1600f + 3.8f, 0f, 200f);
            car.ResetCar(new Vector3(grand.x, world.SampleHeight(grand.x, grand.z) + 0.8f, grand.z), Quaternion.identity);
            if (camController != null) camController.SnapBehind();
            yield return new WaitForSeconds(3f);
            yield return Snap(dir, "11_grand_ring_east");

            // Crowd checks: downtown streets and a road shoulder, with NPCs respawned around us
            Vector3 dt = new Vector3(170f, world.CityHeight + 0.8f, 60f);
            car.ResetCar(dt, Quaternion.Euler(0f, 0f, 0f));
            if (camController != null) camController.SnapBehind();
            yield return new WaitForSeconds(4f);
            yield return Snap(dir, "13_npcs_downtown");
            Debug.Log("[SHOTS] crowd=" + (crowd != null ? crowd.Count : 0));
            Vector3 rd = new Vector3(3.8f, world.SampleHeight(3.8f, -460f) + 0.8f, -460f);
            car.ResetCar(rd, Quaternion.identity);
            if (camController != null) camController.SnapBehind();
            yield return new WaitForSeconds(4f);
            interaction.RequestToggle();
            t = 0f;
            while (!interaction.IsOnFoot && t < 8f) { t += Time.deltaTime; yield return null; }
            yield return new WaitForSeconds(3f);
            yield return Snap(dir, "14_npcs_roadside_on_foot");
            yield return new WaitForSeconds(1f);
            Debug.Log("[SHOTS] same view with crowd fps~" + (1f / Time.smoothDeltaTime).ToString("0"));
            if (crowd != null) crowd.gameObject.SetActive(false);
            foreach (NpcWalker nw in FindObjectsByType<NpcWalker>(FindObjectsSortMode.None)) nw.gameObject.SetActive(false);
            yield return new WaitForSeconds(1.5f);
            Debug.Log("[SHOTS] same view WITHOUT crowd fps~" + (1f / Time.smoothDeltaTime).ToString("0"));
            GameObject grass = GameObject.Find("SwayingGrass");
            if (grass != null) grass.SetActive(false);
            yield return new WaitForSeconds(1.5f);
            Debug.Log("[SHOTS] same view without crowd & grass fps~" + (1f / Time.smoothDeltaTime).ToString("0"));
            if (grass != null) grass.SetActive(true);
            if (crowd != null) crowd.gameObject.SetActive(true);
            foreach (Transform tr in crowd.transform) tr.gameObject.SetActive(true);
            // One close-up per character model (nearest active NPC of each kind)
            var seen = new System.Collections.Generic.HashSet<string>();
            if (camController != null) camController.enabled = false;
            foreach (NpcWalker nw in FindObjectsByType<NpcWalker>(FindObjectsSortMode.None))
            {
                if (!nw.gameObject.activeSelf || seen.Contains(nw.name)) continue;
                seen.Add(nw.name);
                for (int k = 0; k < 40; k++)
                {
                    Vector3 np = nw.transform.position;
                    cam.transform.position = np + nw.transform.right * 3.0f + nw.transform.forward * 1.4f + Vector3.up * 1.15f;
                    cam.transform.LookAt(np + Vector3.up * 0.85f);
                    yield return null;
                }
                yield return Snap(dir, "15_npc_" + nw.name + "_" + nw.Place.Replace(" ", ""));
            }
            if (camController != null) camController.enabled = true;

            hud.SetFullMapOpen(true);
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "12_world_map");
            Debug.Log("[SHOTS] done, fps~" + (1f / Time.smoothDeltaTime).ToString("0"));
            Application.Quit();
        }

        /// <summary>Automated visual check of the island: the map, then each outer city and its district.</summary>
        IEnumerator IslandShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            Debug.Log("[ISLAND] roads=" + world.Roads.Count + " signals=" + world.SignalIntersections.Count + " junctions=" + world.FlatJunctions.Count +
                      " outerModels=" + OuterCities.PlacedCount + " blocks=" + OuterCities.MapBlocks.Count);
            if (world.MinimapTexture != null)
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, "i00_map.png"), world.MinimapTexture.EncodeToPNG());
            yield return new WaitForSeconds(2f);
            if (camController != null) camController.enabled = false;

            // name, car spot, camera, look-at
            var views = new[]
            {
                new { n = "i01_viceholow_aerial", car = new Vector3(2360f, 0f, 2f), cam = new Vector3(2200f, 190f, -480f), at = new Vector3(2800f, 30f, 60f) },
                new { n = "i02_viceholow_street", car = new Vector3(2705f, 0f, 3f), cam = new Vector3(2620f, 23f, 3.5f), at = new Vector3(2760f, 26f, 4f) },
                new { n = "i03_viceholow_beach", car = new Vector3(3150f, 0f, -200f), cam = new Vector3(3180f, 32f, -330f), at = new Vector3(3350f, 17f, -120f) },
                new { n = "i04_ironvale_aerial", car = new Vector3(2f, 0f, 2390f), cam = new Vector3(-420f, 170f, 2280f), at = new Vector3(60f, 25f, 2850f) },
                new { n = "i05_ironvale_port", car = new Vector3(100f, 0f, 3040f), cam = new Vector3(-250f, 45f, 2990f), at = new Vector3(100f, 25f, 3180f) },
                new { n = "i06_redstone_aerial", car = new Vector3(2f, 0f, -2425f), cam = new Vector3(380f, 150f, -2250f), at = new Vector3(-20f, 30f, -2760f) },
                new { n = "i07_redstone_street", car = new Vector3(3f, 0f, -2600f), cam = new Vector3(3.5f, 32f, -2480f), at = new Vector3(3.5f, 33f, -2700f) },
                new { n = "i08_pinecrest_aerial", car = new Vector3(-2405f, 0f, 2f), cam = new Vector3(-2300f, 150f, 330f), at = new Vector3(-2780f, 40f, -40f) },
                new { n = "i09_pinecrest_lake", car = new Vector3(-2680f, 0f, 420f), cam = new Vector3(-2520f, 70f, 700f), at = new Vector3(-2650f, 20f, 900f) },

                new { n = "i11_coastal_highway", car = new Vector3(2900f, 0f, 1200f), cam = new Vector3(2700f, 80f, 1000f), at = new Vector3(2950f, 20f, 1500f) },
                new { n = "i12_desert", car = new Vector3(-1000f, 0f, -2880f), cam = new Vector3(-900f, 60f, -2950f), at = new Vector3(-1300f, 50f, -2400f) },
                new { n = "i13_copper_canyon", car = new Vector3(1600f, 0f, 0f), cam = new Vector3(1750f, 90f, -650f), at = new Vector3(1950f, 30f, -830f) },
                new { n = "i14_west_coast", car = new Vector3(-2900f, 0f, 1000f), cam = new Vector3(-3050f, 90f, 1250f), at = new Vector3(-3450f, 15f, 800f) },
            };
            foreach (var v in views)
            {
                Vector3 cp = world.GroundedPosition(v.car, 0.8f);
                car.ResetCar(cp, Quaternion.identity);
                LookFrom(v.cam, v.at);
                yield return new WaitForSeconds(2.5f);
                LookFrom(v.cam, v.at);
                yield return new WaitForSeconds(0.5f);
                yield return Snap(dir, v.n);
            }
            yield return NewFeatureShots(dir);
            Debug.Log("[ISLAND] done");
            Application.Quit();
        }

        /// <summary>Tunnel, airport, garage, metro, Northgate, yacht ride, police chase and GPS route.</summary>
        IEnumerator NewFeatureShots(string dir)
        {
            float ty0 = world.TunnelPath != null ? WorldGenerator.TunnelRoadY(world.TunnelPath, world.TunnelZ0) : 30f;
            Debug.Log("[ISLAND] tunnel z " + world.TunnelZ0.ToString("0") + ".." + world.TunnelZ1.ToString("0") + " metro km=" + (RailwayBuilder.Length / 1000f).ToString("0.0") +
                      " stations=" + RailwayBuilder.Stations.Count + " yacht=" + (YachtController.Instance != null) + " gpsNodes=" + (GpsRoute.Instance != null ? GpsRoute.Instance.NodeCount : 0));
            float ay = WorldLayout.AirportY;
            Vector3 st = RailwayBuilder.Stations.Count > 0 ? RailwayBuilder.Stations[0].Entrance : Vector3.zero;
            Vector3 stOut = RailwayBuilder.Stations.Count > 0 ? RailwayBuilder.Stations[0].Facing * Vector3.forward : Vector3.forward;
            var views = new[]
            {
                new { n = "i10_tunnel_portal", car = new Vector3(4f, 0f, world.TunnelZ0 - 120f), cam = new Vector3(30f, ty0 + 14f, world.TunnelZ0 - 75f), at = new Vector3(0f, ty0 + 5f, world.TunnelZ0) },
                new { n = "i15_tunnel_inside", car = new Vector3(4f, 0f, world.TunnelZ0 - 120f), cam = new Vector3(-3f, ty0 + 3.2f, world.TunnelZ0 + 40f), at = new Vector3(0f, ty0 + 2.5f, world.TunnelZ0 + 240f) },
                new { n = "i16_airport_aerial", car = new Vector3(470f, 0f, -2740f), cam = new Vector3(980f, ay + 150f, -2980f), at = new Vector3(1380f, ay, -2520f) },
                new { n = "i17_airport_apron", car = new Vector3(470f, 0f, -2740f), cam = new Vector3(1190f, ay + 22f, -2520f), at = new Vector3(1290f, ay + 6f, -2640f) },
                new { n = "i18_airport_garage", car = new Vector3(470f, 0f, -2740f), cam = new Vector3(1126f, ay - 4.2f, -2768f), at = new Vector3(1300f, ay - 5.5f, -2790f) },
                new { n = "i19_metro_station", car = st + stOut * 30f, cam = st + stOut * 55f + Vector3.up * 22f, at = st - stOut * 14f + Vector3.up * 10f },
                new { n = "i20_northgate_aerial", car = new Vector3(-660f, 0f, 2515f), cam = new Vector3(-1950f, 150f, 2150f), at = new Vector3(-1150f, 21f, 2520f) },
                new { n = "i21_northgate_street", car = new Vector3(-1212f, 0f, 2330f), cam = new Vector3(-1205f, 23.5f, 2335f), at = new Vector3(-1205f, 23f, 2470f) },
            };
            foreach (var v in views)
            {
                Vector3 cp = world.GroundedPosition(v.car, 0.8f);
                car.ResetCar(cp, Quaternion.identity);
                LookFrom(v.cam, v.at);
                yield return new WaitForSeconds(2.5f);
                LookFrom(v.cam, v.at);
                yield return new WaitForSeconds(0.5f);
                yield return Snap(dir, v.n);
            }

            // the metro train, wherever it is now
            MetroTrain train = Object.FindAnyObjectByType<MetroTrain>();
            if (train != null)
            {
                Vector3 tp = train.transform.position, tf = train.transform.forward;
                LookFrom(tp + Vector3.Cross(Vector3.up, tf) * 45f + tf * 50f + Vector3.up * 14f, tp - tf * 20f);
                yield return new WaitForSeconds(1f);
                LookFrom(train.transform.position + Vector3.Cross(Vector3.up, train.transform.forward) * 45f + train.transform.forward * 50f + Vector3.up * 14f, train.transform.position - train.transform.forward * 20f);
                yield return Snap(dir, "i22_metro_train");
                Debug.Log("[ISLAND] metro speed " + train.SpeedMs.ToString("0.0") + " m/s");
            }

            // yacht: walk aboard from the pier, ride, step off
            YachtController yacht = YachtController.Instance;
            if (yacht != null && interaction != null && RideSystem.Instance != null)
            {
                Vector3 yp = yacht.transform.position;
                car.ResetCar(world.GroundedPosition(new Vector3(yp.x - 120f, 0f, yp.z), 0.8f), Quaternion.identity);
                interaction.PlaceOnFootAt(yp + new Vector3(0f, 3f, -5.6f), Quaternion.identity);
                yield return new WaitForSeconds(0.5f);
                bool can = yacht.CanBoardFrom(character.transform.position);
                LookFrom(yp + new Vector3(-28f, 12f, -32f), yp + Vector3.up * 3f);
                yield return new WaitForSeconds(1f);
                yield return Snap(dir, "i23b_yacht_model");
                RideSystem.Instance.Board(yacht);
                camController.enabled = true;
                yield return new WaitForSeconds(2.5f);
                yield return Snap(dir, "i23_yacht_ride");
                Vector3 lp; Quaternion lr; string why;
                bool canLeave = yacht.TryLeave(out lp, out lr, out why);
                Debug.Log("[ISLAND] yacht idle speed " + (yacht.SpeedMs * 3.6f).ToString("0.0") + " km/h touchV=" + GameInput.TouchVertical.ToString("0.00") + " W=" + GameInput.Held(KeyCode.W));
                Debug.Log("[ISLAND] yacht boardable=" + can + " riding=" + (RideSystem.Current == yacht) + " canLeave=" + canLeave + " " + why);
                RideSystem.Instance.TryLeave();
                yield return new WaitForSeconds(0.5f);
                Debug.Log("[ISLAND] after leave riding=" + (RideSystem.Current != null) + " onFoot=" + interaction.IsOnFoot);
                camController.enabled = false;
            }

            // plane: board at the runway end, take off, climb, fly over the island
            PlaneController plane = PlaneController.Instance;
            if (plane != null && interaction != null && RideSystem.Instance != null)
            {
                interaction.PlaceOnFootAt(plane.transform.position + plane.transform.right * 14f + Vector3.up * 1f, Quaternion.identity);
                yield return new WaitForSeconds(0.5f);
                bool can = plane.CanBoardFrom(character.transform.position);
                LookFrom(plane.transform.position + plane.transform.right * 45f + plane.transform.forward * 40f + Vector3.up * 14f, plane.transform.position + Vector3.up * 5f);
                yield return new WaitForSeconds(1f);
                yield return Snap(dir, "i27_plane_parked");
                RideSystem.Instance.Board(plane);
                camController.enabled = true;
                PlaneController.TestThrottle = 1f;
                float t0 = Time.time;
                while (!plane.Airborne && Time.time - t0 < 30f)
                {
                    PlaneController.TestPitch = plane.SpeedMs > 64f ? 1f : 0f;
                    yield return null;
                }
                float rollTime = Time.time - t0;
                PlaneController.TestPitch = 0.6f;
                yield return new WaitForSeconds(4f);
                PlaneController.TestPitch = 0f;
                yield return new WaitForSeconds(6f);
                yield return Snap(dir, "i28_plane_flying");
                Debug.Log("[ISLAND] plane boardable=" + can + " airborne=" + plane.Airborne + " after " + rollTime.ToString("0.0") + " s roll, alt=" + plane.Altitude.ToString("0") + " m speed=" + (plane.SpeedMs * 3.6f).ToString("0") + " km/h riding=" + (RideSystem.Current == plane));
                PlaneController.TestRoll = 0.5f;
                yield return new WaitForSeconds(3f);
                PlaneController.TestRoll = 0f;
                yield return new WaitForSeconds(1f);
                yield return Snap(dir, "i29_plane_turn");
                PlaneController.TestThrottle = 0f;
                if (RideSystem.Current == plane)
                    RideSystem.Instance.ForceLeave(world.GroundedPosition(new Vector3(1500f, 0f, -2740f), 1f), Quaternion.identity);
                plane.ResetHome();
                camController.enabled = false;
            }

            // metro: board at a station, drive it to the next one
            MetroTrain mt = Object.FindAnyObjectByType<MetroTrain>();
            if (mt != null && RideSystem.Instance != null && RideSystem.Current == null)
            {
                RideSystem.Instance.Board(mt);
                camController.enabled = true;
                MetroTrain.TestThrottle = 1f;
                yield return new WaitForSeconds(6f);
                float v1 = mt.SpeedMs;
                yield return Snap(dir, "i30_metro_driving");
                MetroTrain.TestThrottle = 0f;
                Debug.Log("[ISLAND] metro driven: speed " + (v1 * 3.6f).ToString("0") + " km/h prompt='" + mt.RidePrompt + "'");
                camController.enabled = false;
                MetroTrain.TestThrottle = -1f;
                yield return new WaitForSeconds(12f);
                MetroTrain.TestThrottle = 0f;
                Debug.Log("[ISLAND] metro braked: speed " + (mt.SpeedMs * 3.6f).ToString("0") + " km/h");
                RideSystem.Instance.ForceLeave(world.GroundedPosition(new Vector3(600f, 0f, -1620f), 1f), Quaternion.identity);
            }

            // police: three stars on the Grand Ring, then look at the chase
            if (WantedSystem.Instance != null)
            {
                if (interaction != null && interaction.IsOnFoot) interaction.SeatImmediate();
                Vector3 cp = world.GroundedPosition(new Vector3(600f, 0f, -1592f), 0.8f);
                car.ResetCar(cp, Quaternion.Euler(0f, 90f, 0f));
                WantedSystem.Report(7f);
                camController.enabled = true;
                yield return new WaitForSeconds(9f);
                int cops = Object.FindObjectsByType<PoliceCar>(FindObjectsSortMode.None).Length;
                camController.enabled = false;
                LookFrom(cp + new Vector3(-60f, 70f, -60f), cp);
                yield return new WaitForSeconds(0.3f);
                yield return Snap(dir, "i24_police");
                Debug.Log("[ISLAND] wanted stars=" + WantedSystem.Instance.Stars + " police cars=" + cops);
                WantedSystem.Instance.Clear();
            }

            // GPS: a waypoint in Viceholow and the route on the map
            if (GpsRoute.Instance != null && hud != null)
            {
                GpsRoute.Instance.SetWaypoint(new Vector2(2750f, 130f));
                camController.enabled = true;
                yield return new WaitForSeconds(1.5f);
                yield return Snap(dir, "i25_gps_minimap");
                hud.SetFullMapOpen(true);
                yield return new WaitForSeconds(1.2f);
                yield return Snap(dir, "i26_gps_map");
                hud.SetFullMapOpen(false);
                Debug.Log("[ISLAND] gps route m=" + GpsRoute.Instance.RouteMeters.ToString("0"));
            }
        }

        IEnumerator Snap(string dir, string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(dir, name + ".png"));
            yield return null;
            Debug.Log("[SHOTS] " + name + " fps~" + (1f / Time.smoothDeltaTime).ToString("0"));
        }

        /// <summary>Automated check: drives forward for a few seconds, logs the result and quits.</summary>
        IEnumerator SmokeTest()
        {
            Vector3 start = car.transform.position;
            Debug.Log("[SMOKE] World ready. Car spawned at " + start);
            yield return new WaitForSeconds(2f);
            GameInput.ForcedVertical = 1f;
            for (int k = 0; k < 8; k++)
            {
                yield return new WaitForSeconds(0.25f);
                Debug.Log("[SMOKE] early pos=" + car.transform.position + " vel=" + Compat.GetVelocity(car.Body) + " up=" + car.transform.up);
            }
            for (int i = 3; i <= 6; i++)
            {
                yield return new WaitForSeconds(1f);
                Debug.Log("[SMOKE] t=" + i + "s speed=" + car.SpeedKmh.ToString("0.0") + " km/h gear=" + car.GearLabel + " rpm=" + car.EngineRpm.ToString("0"));
            }
            GameInput.ForcedVertical = -1f;
            yield return new WaitForSeconds(2f);
            GameInput.ForcedVertical = 0f;
            float moved = Vector3.Distance(start, car.transform.position);
            Debug.Log("[SMOKE] Distance driven: " + moved.ToString("0.0") + " m, final speed " + car.SpeedKmh.ToString("0.0") + " km/h, FPS ~" + (1f / Time.smoothDeltaTime).ToString("0"));
            Debug.Log(moved > 20f ? "[SMOKE] RESULT: PASS" : "[SMOKE] RESULT: FAIL");
            Application.Quit();
        }

        /// <summary>Moves both Transform and Rigidbody (an interpolated body would otherwise snap back).</summary>
        static void PlaceCar(GameObject carGo, Vector3 pos, Quaternion rot)
        {
            carGo.transform.SetPositionAndRotation(pos, rot);
            Rigidbody body = carGo.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.position = pos;
                body.rotation = rot;
            }
            Physics.SyncTransforms();
        }

        void SetupCamera()
        {
            cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
            }
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            RenderScaler.Attach(cam);
            cam.transform.position = new Vector3(0f, 80f, -200f);
            cam.transform.rotation = Quaternion.Euler(20f, 0f, 0f);
            cam.nearClipPlane = 0.3f;
            cam.allowHDR = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.04f, 0.05f, 0.07f);
            cam.farClipPlane = GameSettings.DrawDistance + 150f;
        }

        static Light CreateDirectionalLight(string name, Color color, float intensity, bool shadows)
        {
            var go = new GameObject(name);
            var l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = color;
            l.intensity = intensity;
            l.shadows = shadows ? LightShadows.Hard : LightShadows.None;
            l.shadowBias = 0.08f;
            l.shadowNormalBias = 0.6f;
            return l;
        }

        void OnSettingsChanged()
        {
            ApplyCameraSettings();
        }

        void ApplyCameraSettings()
        {
            if (cam != null)
            {
                cam.farClipPlane = GameSettings.DrawDistance + 150f;
                cam.allowMSAA = GameSettings.Quality > 0;
            }
            if (world != null) world.ApplyTerrainQuality();
        }

        void Update()
        {
            if (!ready) return;

            bool wantLock = !Application.isMobilePlatform && !MobileControls.Active && !PauseMenu.IsPaused && !GameMenu.IsOpen && (hud == null || !hud.FullMapOpen);
            CursorLockMode mode = wantLock ? CursorLockMode.Locked : CursorLockMode.None;
            if (Cursor.lockState != mode) Cursor.lockState = mode;
            Cursor.visible = !wantLock;

            if (PauseMenu.IsPaused) return;

            if (GameInput.ResetPressed) ResetCar();

            autosaveTimer -= Time.deltaTime;
            if (autosaveTimer <= 0f)
            {
                autosaveTimer = 60f;
                SaveGame(false);
            }

            // fell into the lake or out of the world -> automatic reset
            Vector3 p = (interaction != null && interaction.IsOnFoot && character != null) ? character.transform.position : car.transform.position;
            bool hazard = world.IsUnderwater(p) || p.y < -20f;
            hazardTimer = hazard ? hazardTimer + Time.deltaTime : 0f;
            if (hazardTimer > 1.5f)
            {
                hazardTimer = 0f;
                ResetCar();
                if (hud != null) hud.ShowMessage("Oops! Recovered to the nearest road.", 3f);
            }
        }

        public void ResetCar()
        {
            if (car == null || world == null) return;
            if (interaction != null && interaction.IsOnFoot && character != null)
            {
                Vector3 cpos;
                Quaternion crot;
                world.GetResetPose(character.transform.position, character.transform.forward, out cpos, out crot);
                interaction.PlaceOnFootAt(cpos, crot);
                if (camController != null) camController.SnapBehind();
                if (hud != null) hud.ShowMessage("Player reset to nearest road", 1.5f);
                return;
            }
            Vector3 pos;
            Quaternion rot;
            world.GetResetPose(car.transform.position, car.transform.forward, out pos, out rot);
            car.ResetCar(pos, rot);
            if (camController != null) camController.SnapBehind();
            if (hud != null) hud.ShowMessage("Car reset", 1.5f);
        }

        /// <summary>The player's car blew up (only possible while on foot): a repaired one is delivered to the nearest road.</summary>
        public void OnPlayerCarDestroyed(CarDamage dmg)
        {
            StartCoroutine(DeliverNewCar(dmg));
        }

        IEnumerator DeliverNewCar(CarDamage dmg)
        {
            if (hud != null) hud.ShowMessage("Your car was destroyed! A new one is on the way...", 4f);
            yield return new WaitForSeconds(9f);
            if (dmg == null || car == null || world == null || !dmg.Destroyed) yield break; // took another car meanwhile
            Vector3 near = character != null ? character.transform.position : car.transform.position;
            Vector3 fwd = character != null ? character.transform.forward : car.transform.forward;
            Vector3 pos;
            Quaternion rot;
            world.GetResetPose(near + fwd * 10f, fwd, out pos, out rot);
            dmg.Restore();
            car.ResetCar(pos, rot);
            if (hud != null) hud.ShowMessage("New car delivered nearby", 3f);
        }

        public void SaveGame(bool showMessage)
        {
            if (car == null || !ready) return;
            var d = new SaveData();
            Vector3 p = car.transform.position;
            d.px = p.x;
            d.py = p.y;
            d.pz = p.z;
            d.yaw = car.transform.eulerAngles.y;
            d.timeOfDay = dayNight != null ? dayNight.timeOfDay : 9f;
            d.weatherState = weather != null ? (int)weather.State : 0;
            if (GameplayHub.Instance != null) GameplayHub.Instance.Store(d);
            SaveSystem.Save(d);
            GameSettings.Save();
            if (showMessage && hud != null) hud.ShowMessage("Game saved", 2f);
        }

        void OnApplicationQuit()
        {
            SaveGame(false);
        }
    }
}
