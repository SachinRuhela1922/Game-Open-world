using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// Entry point of the MainMenu scene: a turntable showroom with the car, plus Continue / Play /
    /// Settings / Controls / Exit buttons.
    /// </summary>
    public class MainMenuBootstrap : MonoBehaviour
    {
        public const string GameSceneName = "Game";

        [Tooltip("Optional. Assigned by Project Setup to show the player car prefab on the turntable.")]
        public GameObject carPrefab;

        Transform turntable;
        GameObject mainPanel, controlsPanel;
        SettingsMenu settings;

        void Start()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            GameSettings.Load();
            GameSettings.Apply();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            BuildShowroom();
            BuildUI();
            string[] cmd = System.Environment.GetCommandLineArgs();
            if (System.Array.IndexOf(cmd, "-owdSmokeTest") >= 0 || System.Array.IndexOf(cmd, "-owdShots") >= 0 || System.Array.IndexOf(cmd, "-owdPerf") >= 0 || System.Array.IndexOf(cmd, "-owdWeaponShots") >= 0 || System.Array.IndexOf(cmd, "-owdCityShots") >= 0 || System.Array.IndexOf(cmd, "-owdColonyShots") >= 0 || System.Array.IndexOf(cmd, "-owdIslandShots") >= 0 || System.Array.IndexOf(cmd, "-owdProneShots") >= 0 || System.Array.IndexOf(cmd, "-owdCarSwapShots") >= 0 || System.Array.IndexOf(cmd, "-owdCareerShots") >= 0 || System.Array.IndexOf(cmd, "-owdArmyShots") >= 0 || System.Array.IndexOf(cmd, "-owdMapShots") >= 0 || System.Array.IndexOf(cmd, "-owdHotelShots") >= 0 || System.Array.IndexOf(cmd, "-owdDateShots") >= 0) Play();
        }

        void BuildShowroom()
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                var go = new GameObject("Main Camera");
                go.tag = "MainCamera";
                cam = go.AddComponent<Camera>();
            }
            if (cam.GetComponent<AudioListener>() == null) cam.gameObject.AddComponent<AudioListener>();
            cam.transform.position = new Vector3(-1.2f, 1.7f, -7.2f);
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(2.2f, 0.7f, 0f) - cam.transform.position);
            cam.fieldOfView = 45f;
            cam.farClipPlane = 500f;

            Material sky = MaterialLibrary.NewSkybox();
            if (sky != null)
            {
                if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", 1.1f);
                if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", 1.2f);
                RenderSettings.skybox = sky;
                cam.clearFlags = CameraClearFlags.Skybox;
            }
            else
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.35f, 0.5f, 0.7f);
            }
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.6f, 0.65f, 0.75f);
            RenderSettings.ambientEquatorColor = new Color(0.45f, 0.45f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.2f, 0.22f);

            var lightGo = new GameObject("Sun");
            var sun = lightGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.2f;
            sun.color = new Color(1f, 0.95f, 0.88f);
            sun.shadows = GameSettings.Shadows ? LightShadows.Soft : LightShadows.None;
            lightGo.transform.rotation = Quaternion.Euler(40f, -40f, 0f);
            RenderSettings.sun = sun;

            var floor = new MeshBuilder(1);
            floor.AddDisc(0, Vector3.zero, 7f, 48, 2f);
            Material floorMat = MaterialLibrary.Lit("ShowroomFloor", new Color(0.12f, 0.12f, 0.14f), null, 0.85f, 0.1f);
            floor.ToGameObject("Turntable", null, new[] { floorMat }, false);

            var ground = new MeshBuilder(1);
            ground.AddDisc(0, new Vector3(0f, -0.02f, 0f), 200f, 32, 10f);
            Material groundMat = MaterialLibrary.Lit("ShowroomGround", Color.white, TextureFactory.Grass(), 0.05f);
            ground.ToGameObject("Ground", null, new[] { groundMat }, false);

            GameObject car;
            if (carPrefab != null)
            {
                car = Instantiate(carPrefab);
                var cc = car.GetComponent<CarController>(); if (cc != null) Destroy(cc);
                var ca = car.GetComponent<CarAudio>(); if (ca != null) Destroy(ca);
                foreach (var wc in car.GetComponentsInChildren<WheelCollider>(true)) Destroy(wc);
                foreach (var col in car.GetComponentsInChildren<Collider>(true)) Destroy(col);
                var rb = car.GetComponent<Rigidbody>(); if (rb != null) Destroy(rb);
            }
            else
            {
                car = CarBuilder.BuildPlayerCar(new Color(0.78f, 0.08f, 0.06f), false);
            }
            turntable = car.transform;
            turntable.position = new Vector3(2.2f, 0f, 0f);
        }

        void BuildUI()
        {
            UIFactory.EnsureEventSystem();
            Canvas canvas = UIFactory.CreateCanvas("MenuCanvas", 10);
            Transform root = canvas.transform;

            Image side = UIFactory.CreateImage(root, "SidePanel", new Color(0.03f, 0.04f, 0.06f, 0.78f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(640f, 1080f));
            side.rectTransform.anchorMin = new Vector2(0f, 0f);
            side.rectTransform.anchorMax = new Vector2(0f, 1f);
            side.rectTransform.pivot = new Vector2(0f, 0.5f);
            side.rectTransform.sizeDelta = new Vector2(640f, 0f);
            side.rectTransform.anchoredPosition = Vector2.zero;
            mainPanel = side.gameObject;
            Transform p = side.transform;

            UIFactory.CreateText(p, "Title", "OPEN ROAD", 92, TextAnchor.MiddleLeft, UIFactory.Accent, new Vector2(0f, 1f), new Vector2(70f, -110f), new Vector2(560f, 120f));
            UIFactory.CreateText(p, "Subtitle", "Free roam open-world driving", 30, TextAnchor.MiddleLeft, Color.white, new Vector2(0f, 1f), new Vector2(74f, -220f), new Vector2(560f, 44f));

            Vector2 size = new Vector2(420f, 70f);
            Vector2 anchor = new Vector2(0f, 1f);
            float x = 70f + size.x * 0.5f;
            float y = -360f;
            const float step = 90f;
            if (SaveSystem.HasSave)
            {
                UIFactory.CreateButton(p, "Continue", anchor, new Vector2(x, y), size, Continue, 34);
                y -= step;
            }
            UIFactory.CreateButton(p, SaveSystem.HasSave ? "New Drive" : "Play", anchor, new Vector2(x, y), size, Play, 34); y -= step;
            UIFactory.CreateButton(p, "Settings", anchor, new Vector2(x, y), size, OpenSettings, 34); y -= step;
            UIFactory.CreateButton(p, "Controls", anchor, new Vector2(x, y), size, () => controlsPanel.SetActive(true), 34); y -= step;
            UIFactory.CreateButton(p, "Exit", anchor, new Vector2(x, y), size, Exit, 34);

            UIFactory.CreateText(p, "Footer", "Offline single-player  -  progress & settings are saved on this PC", 20, TextAnchor.MiddleLeft,
                new Color(0.6f, 0.6f, 0.6f), new Vector2(0f, 0f), new Vector2(70f, 40f), new Vector2(560f, 30f));

            settings = SettingsMenu.Create(root, () => mainPanel.SetActive(true));
            BuildControlsPanel(root);
        }

        void BuildControlsPanel(Transform root)
        {
            Image dim = UIFactory.CreatePanel(root, "ControlsPanel", new Color(0f, 0f, 0f, 0.6f));
            controlsPanel = dim.gameObject;
            Image box = UIFactory.CreateImage(dim.transform, "Box", UIFactory.PanelColor, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 760f));
            box.raycastTarget = true;
            UIFactory.CreateText(box.transform, "Title", "CONTROLS", 46, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(700f, 70f));
            UIFactory.CreateText(box.transform, "Body",
                "W / Up Arrow  -  Accelerate\n" +
                "S / Down Arrow  -  Brake, then Reverse\n" +
                "A / D  or  Left / Right  -  Steer\n" +
                "Space  -  Handbrake (drift)\n" +
                "G  -  Auto / Manual transmission\n" +
                "E / Q  -  Shift gear Up / Down\n" +
                "C  -  Change camera view\n" +
                "Mouse  -  Look around the car\n" +
                "Mouse wheel  -  Zoom (orbit camera)\n" +
                "R  -  Reset car onto the road\n" +
                "L  -  Headlights on / off\n" +
                "H  -  Horn\n" +
                "M  -  World map\n" +
                "F1  -  Show / hide help\n" +
                "Esc  -  Pause menu & settings",
                30, TextAnchor.UpperLeft, Color.white, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(640f, 560f));
            UIFactory.CreateButton(box.transform, "Back", new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(300f, 64f), () => controlsPanel.SetActive(false), 30);
            controlsPanel.SetActive(false);
        }

        void Update()
        {
            if (turntable != null) turntable.Rotate(0f, 18f * Time.deltaTime, 0f, Space.World);
            if (GameInput.PausePressed)
            {
                if (settings != null && settings.IsOpen) settings.Close();
                else if (controlsPanel != null && controlsPanel.activeSelf) controlsPanel.SetActive(false);
            }
        }

        void Continue()
        {
            SaveSystem.StartNewGame = false;
            SceneManager.LoadScene(GameSceneName);
        }

        void Play()
        {
            SaveSystem.StartNewGame = true;
            SceneManager.LoadScene(GameSceneName);
        }

        void OpenSettings()
        {
            mainPanel.SetActive(false);
            settings.Open();
        }

        void Exit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
