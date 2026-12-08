using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// All player-adjustable settings. Stored locally with PlayerPrefs (Windows registry), no network.
    /// </summary>
    public static class GameSettings
    {
        public static int Quality = 1;            // 0 Low, 1 Medium, 2 High
        public static int ResolutionIndex = 0;    // 0 Native, 1 1600x900, 2 1280x720
        public static bool Fullscreen = true;
        public static bool VSync = true;
        public static int DrawDistance = 650;     // metres
        public static bool Shadows = true;
        public static int MasterVolume = 80;      // 0..100
        public static int Traffic = 2;            // 0 Off, 1 Low, 2 Medium, 3 High
        public static bool Pedestrians = true;
        public static int DayLengthIndex = 1;     // see DayLengths
        public static int Weather = 0;            // 0 Auto, 1 Clear, 2 Cloudy, 3 Rain, 4 Storm, 5 Fog
        public static bool UseMph = false;
        public static float MouseSensitivity = 1f;
        public static bool ShowFps = false;

        public static readonly int[] DayLengths = { 6, 12, 24, 48 };
        public static readonly string[] QualityNames = { "Low", "Medium", "High" };
        public static readonly string[] ResolutionNames = { "Native", "1600 x 900", "1280 x 720" };
        public static readonly string[] TrafficNames = { "Off", "Low", "Medium", "High" };
        public static readonly string[] WeatherNames = { "Auto", "Clear", "Cloudy", "Rain", "Storm", "Fog" };

        public static event System.Action Changed;

        static bool loaded;

        public static bool IsIntegratedGpu
        {
            get
            {
                string gpu = (SystemInfo.graphicsDeviceName ?? "").ToLowerInvariant();
                return gpu.Contains("intel") || gpu.Contains("vega") || gpu.Contains("radeon(tm) graphics");
            }
        }

        public static float DayLengthMinutes
        {
            get { return DayLengths[Mathf.Clamp(DayLengthIndex, 0, DayLengths.Length - 1)]; }
        }

        public static void EnsureLoaded()
        {
            if (!loaded) Load();
        }

        public static void Load()
        {
            bool firstRun = !PlayerPrefs.HasKey("owd_quality");
            Quality = PlayerPrefs.GetInt("owd_quality", 1);
            ResolutionIndex = PlayerPrefs.GetInt("owd_res", 0);
            Fullscreen = PlayerPrefs.GetInt("owd_fullscreen", 1) == 1;
            VSync = PlayerPrefs.GetInt("owd_vsync", 1) == 1;
            DrawDistance = PlayerPrefs.GetInt("owd_draw", 650);
            Shadows = PlayerPrefs.GetInt("owd_shadows", 1) == 1;
            MasterVolume = PlayerPrefs.GetInt("owd_volume", 80);
            Traffic = PlayerPrefs.GetInt("owd_traffic", 2);
            Pedestrians = PlayerPrefs.GetInt("owd_peds", 1) == 1;
            DayLengthIndex = PlayerPrefs.GetInt("owd_daylen", 1);
            Weather = PlayerPrefs.GetInt("owd_weather", 0);
            UseMph = PlayerPrefs.GetInt("owd_mph", 0) == 1;
            MouseSensitivity = PlayerPrefs.GetFloat("owd_mouse", 1f);
            ShowFps = PlayerPrefs.GetInt("owd_fps", 0) == 1;

            if (firstRun)
            {
                // Sensible defaults: integrated-graphics laptops on PC, mid-range phones on mobile.
                Quality = Application.isMobilePlatform ? 0 : 1;
                DrawDistance = Application.isMobilePlatform ? 420 : 650;
                Shadows = !Application.isMobilePlatform;
                VSync = false;
            }
            // v2: VSync halves the frame rate to 30 whenever a frame takes longer than 16.7 ms, which
            // feels like stutter. Default it off once (frame rate is capped at 60 instead).
            if (PlayerPrefs.GetInt("owd_cfgver", 1) < 2)
            {
                VSync = false;
                PlayerPrefs.SetInt("owd_cfgver", 2);
                PlayerPrefs.SetInt("owd_vsync", 0);
            }

            // v3: integrated graphics (Intel UHD / Iris, AMD Radeon Vega iGPU) can't push full-HD with the
            // realistic city: start them once at 1280x720, Medium (still changeable in Settings).
            if (PlayerPrefs.GetInt("owd_cfgver", 1) < 3)
            {
                if (IsIntegratedGpu && !Application.isMobilePlatform)
                {
                    ResolutionIndex = 2;
                    if (Quality > 1) Quality = 1;
                    PlayerPrefs.SetInt("owd_res", ResolutionIndex);
                    PlayerPrefs.SetInt("owd_quality", Quality);
                }
                PlayerPrefs.SetInt("owd_cfgver", 3);
            }

            // v4: 720p on a 1080p screen got stretched by the monitor AND the world was rendered at 85%
            // on top of that -> very blurry. Go back to Native once; RenderScaler now keeps the cost
            // down with a fixed pixel budget + sharpening instead.
            if (PlayerPrefs.GetInt("owd_cfgver", 1) < 4)
            {
                if (IsIntegratedGpu && !Application.isMobilePlatform && ResolutionIndex == 2)
                {
                    ResolutionIndex = 0;
                    PlayerPrefs.SetInt("owd_res", ResolutionIndex);
                }
                PlayerPrefs.SetInt("owd_cfgver", 4);
            }

            Quality = Mathf.Clamp(Quality, 0, 2);
            ResolutionIndex = Mathf.Clamp(ResolutionIndex, 0, 2);
            DrawDistance = Mathf.Clamp(DrawDistance, 300, 1500);
            MasterVolume = Mathf.Clamp(MasterVolume, 0, 100);
            Traffic = Mathf.Clamp(Traffic, 0, 3);
            DayLengthIndex = Mathf.Clamp(DayLengthIndex, 0, DayLengths.Length - 1);
            Weather = Mathf.Clamp(Weather, 0, 5);
            MouseSensitivity = Mathf.Clamp(MouseSensitivity, 0.2f, 3f);
            loaded = true;
        }

        public static void Save()
        {
            PlayerPrefs.SetInt("owd_quality", Quality);
            PlayerPrefs.SetInt("owd_res", ResolutionIndex);
            PlayerPrefs.SetInt("owd_fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt("owd_vsync", VSync ? 1 : 0);
            PlayerPrefs.SetInt("owd_draw", DrawDistance);
            PlayerPrefs.SetInt("owd_shadows", Shadows ? 1 : 0);
            PlayerPrefs.SetInt("owd_volume", MasterVolume);
            PlayerPrefs.SetInt("owd_traffic", Traffic);
            PlayerPrefs.SetInt("owd_peds", Pedestrians ? 1 : 0);
            PlayerPrefs.SetInt("owd_daylen", DayLengthIndex);
            PlayerPrefs.SetInt("owd_weather", Weather);
            PlayerPrefs.SetInt("owd_mph", UseMph ? 1 : 0);
            PlayerPrefs.SetFloat("owd_mouse", MouseSensitivity);
            PlayerPrefs.SetInt("owd_fps", ShowFps ? 1 : 0);
            PlayerPrefs.Save();
        }

        /// <summary>Pushes the settings into Unity's quality / audio / screen systems.</summary>
        public static void Apply()
        {
            EnsureLoaded();
            int q = Quality;
            QualitySettings.pixelLightCount = q == 0 ? 1 : (q == 1 ? 2 : 4);
            QualitySettings.antiAliasing = q == 2 ? 4 : (q == 1 ? 2 : 0);
            QualitySettings.anisotropicFiltering = q == 0 ? AnisotropicFiltering.Enable : AnisotropicFiltering.ForceEnable; // roads/ground stay sharp at a distance
            QualitySettings.lodBias = q == 0 ? 0.6f : (q == 1 ? 1f : 1.5f);
            QualitySettings.softParticles = false;
            QualitySettings.realtimeReflectionProbes = false;
            QualitySettings.shadows = Shadows ? (q == 2 ? ShadowQuality.All : ShadowQuality.HardOnly) : ShadowQuality.Disable;
            QualitySettings.shadowResolution = q == 2 ? ShadowResolution.High : (q == 1 ? ShadowResolution.Medium : ShadowResolution.Low);
            QualitySettings.shadowDistance = q == 2 ? 70f : (q == 1 ? 38f : 25f);
            // Phones never use the villa's full-detail LOD; LOD switching happens a little sooner on Low
            QualitySettings.maximumLODLevel = Application.isMobilePlatform ? 1 : 0;
            QualitySettings.shadowCascades = q == 2 ? 2 : 0;
            QualitySettings.vSyncCount = VSync ? 1 : 0;
            Application.targetFrameRate = VSync ? -1 : 60;
            AudioListener.volume = MasterVolume / 100f;
            ApplyScreen();
            if (Changed != null) Changed();
        }

        static void ApplyScreen()
        {
#if !UNITY_EDITOR
            Resolution native = Screen.currentResolution;
            int w, h;
            switch (ResolutionIndex)
            {
                case 1: w = 1600; h = 900; break;
                case 2: w = 1280; h = 720; break;
                default:
                    if (Fullscreen) { w = native.width; h = native.height; }
                    else { w = 1280; h = 720; }
                    break;
            }
            FullScreenMode mode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (Screen.width != w || Screen.height != h || Screen.fullScreenMode != mode)
                Screen.SetResolution(w, h, mode);
#endif
        }

        public static string FormatSpeed(float kmh)
        {
            return UseMph ? Mathf.RoundToInt(kmh * 0.621371f).ToString() : Mathf.RoundToInt(kmh).ToString();
        }

        public static string SpeedUnit { get { return UseMph ? "mph" : "km/h"; } }
    }
}
