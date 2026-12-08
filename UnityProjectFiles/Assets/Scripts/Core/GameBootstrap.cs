using System.Collections;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Entry point of the Game scene. Generates the world, spawns the player car (from the
    /// PlayerCar prefab if assigned, otherwise built procedurally), the camera, lighting,
    /// day/night, weather, clouds, traffic, pedestrians, audio, HUD and pause menu.
    /// </summary>
    public class GameBootstrap : MonoBehaviour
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
        VehicleInteraction interaction;
        WorldGenerator world;
        Camera cam;
        CarCameraController camController;
        DayNightCycle dayNight;
        WeatherSystem weather;
        HUD hud;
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
                if (Mathf.Abs(saved.x) < 1000f && Mathf.Abs(saved.z) < 1000f)
                {
                    spawnPos = world.GroundedPosition(saved, 0.8f);
                    spawnRot = Quaternion.Euler(0f, save.yaw, 0f);
                }
            }

            loading.Set(0.95f, "Starting engine");
            yield return null;

            bool usePrefab = playerCarPrefab != null && playerCarPrefab.GetComponent<CarDoorController>() != null;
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
            Layers.SetLayerRecursive(carGo, Layers.PlayerCar);

            camController = cam.GetComponent<CarCameraController>();
            if (camController == null) camController = cam.gameObject.AddComponent<CarCameraController>();
            camController.SetTarget(carGo.transform, carGo.GetComponent<Rigidbody>());

            character = CharacterBuilder.Build(playerCharacterPrefab);
            interaction = new GameObject("PlayerInteraction").AddComponent<VehicleInteraction>();
            interaction.Init(car, character, camController);

            // ---------- systems ----------
            weather = new GameObject("Weather").AddComponent<WeatherSystem>();
            weather.Init(cam.transform, save != null ? (WeatherState)Mathf.Clamp(save.weatherState, 0, 2) : WeatherState.Clear);
            dayNight = new GameObject("DayNight").AddComponent<DayNightCycle>();
            dayNight.Init(sun, moon, cam, save != null ? save.timeOfDay : startTimeOfDay);
            new GameObject("Clouds").AddComponent<CloudLayer>().Init(cam.transform);
            new GameObject("Traffic").AddComponent<TrafficManager>().Init(world, carGo.transform);
            new GameObject("AmbientAudio").AddComponent<AmbientAudio>().Init(carGo.transform);

            hud = new GameObject("HUD").AddComponent<HUD>();
            hud.Init(car, world, character);
            new GameObject("PauseMenu").AddComponent<PauseMenu>().Init(this);
            if (Application.isMobilePlatform) MobileControls.Create();

            ApplyCameraSettings();
            GameSettings.Changed += OnSettingsChanged;

            loading.Close();
            hud.ShowMessage(save != null ? "Welcome back! Press F anytime to exit/enter the car." : "Welcome! Press F to step out & walk, or drive anywhere.", 5.5f);
            ready = true;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-owdSmokeTest") >= 0) StartCoroutine(SmokeTest());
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

            bool wantLock = !Application.isMobilePlatform && !PauseMenu.IsPaused && (hud == null || !hud.FullMapOpen);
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
