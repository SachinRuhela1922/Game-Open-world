using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>
    /// Real-time day/night cycle: rotates the sun and moon, drives the procedural skybox, ambient
    /// light, fog, building windows / street lamps at night. Day length is set in Settings.
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        public static DayNightCycle Instance { get; private set; }

        [Range(0f, 24f)] public float timeOfDay = 9f;
        public Light sun;
        public Light moon;

        public float NightFactor { get; private set; }
        public bool IsNight { get { return NightFactor > 0.5f; } }

        Material skybox;
        Camera cam;

        public string ClockText
        {
            get
            {
                int h = Mathf.FloorToInt(timeOfDay) % 24;
                int m = Mathf.FloorToInt((timeOfDay - Mathf.Floor(timeOfDay)) * 60f);
                return h.ToString("00") + ":" + m.ToString("00");
            }
        }

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Init(Light sunLight, Light moonLight, Camera camera, float startTime)
        {
            sun = sunLight;
            moon = moonLight;
            cam = camera;
            timeOfDay = Mathf.Repeat(startTime, 24f);
            skybox = MaterialLibrary.NewSkybox();
            if (skybox != null)
            {
                RenderSettings.skybox = skybox;
                if (cam != null) cam.clearFlags = CameraClearFlags.Skybox;
            }
            else if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
            }
            RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            Apply();
        }

        void Update()
        {
            float dayLengthSeconds = Mathf.Max(60f, GameSettings.DayLengthMinutes * 60f);
            timeOfDay = Mathf.Repeat(timeOfDay + Time.deltaTime * 24f / dayLengthSeconds, 24f);
            Apply();
        }

        public void Apply()
        {
            if (sun == null) return;
            WeatherSystem weather = WeatherSystem.Instance;
            float cloud = weather != null ? weather.Cloudiness : 0.1f;
            float rain = weather != null ? weather.RainAmount : 0f;
            float fogW = weather != null ? weather.FogAmount : 0f;
            float storm = weather != null ? weather.StormAmount : 0f;
            float flash = weather != null ? weather.Flash : 0f;

            float sunAngle = timeOfDay / 24f * 360f - 90f;  // 06:00 = horizon, 12:00 = overhead
            sun.transform.rotation = Quaternion.Euler(sunAngle, -30f, 0f);
            float sunHeight = Mathf.Sin(sunAngle * Mathf.Deg2Rad);
            float day = Mathf.Clamp01((sunHeight + 0.06f) / 0.36f);
            NightFactor = 1f - day;

            sun.enabled = sunHeight > -0.06f;
            sun.intensity = day * Mathf.Lerp(1.15f, 0.45f, cloud);
            sun.color = Color.Lerp(new Color(1f, 0.55f, 0.3f), new Color(1f, 0.96f, 0.88f), Mathf.Clamp01(sunHeight * 3f));
            sun.shadows = GameSettings.Shadows ? (GameSettings.Quality == 2 ? LightShadows.Soft : LightShadows.Hard) : LightShadows.None;
            sun.shadowStrength = Mathf.Lerp(0.85f, 0.35f, cloud);

            if (moon != null)
            {
                moon.enabled = !sun.enabled;
                moon.transform.rotation = Quaternion.Euler(sunAngle + 180f, -30f, 0f);
                moon.intensity = 0.2f * (1f - cloud * 0.6f);
                moon.shadows = LightShadows.None;
            }

            Color skyDay = new Color(0.55f, 0.62f, 0.72f), skyNight = new Color(0.05f, 0.06f, 0.11f);
            Color eqDay = new Color(0.46f, 0.48f, 0.5f), eqNight = new Color(0.04f, 0.045f, 0.07f);
            Color grDay = new Color(0.26f, 0.25f, 0.21f), grNight = new Color(0.02f, 0.02f, 0.03f);
            Color gray = new Color(0.42f, 0.44f, 0.46f);
            RenderSettings.ambientSkyColor = Color.Lerp(Color.Lerp(skyNight, skyDay, day), gray * day + skyNight * (1f - day), cloud * 0.5f);
            RenderSettings.ambientEquatorColor = Color.Lerp(eqNight, eqDay, day);
            RenderSettings.ambientGroundColor = Color.Lerp(grNight, grDay, day);

            Color horizonDay = new Color(0.68f, 0.76f, 0.86f);
            Color sunset = new Color(0.85f, 0.6f, 0.45f);
            Color horizonNight = new Color(0.03f, 0.04f, 0.07f);
            float sunsetAmount = Mathf.Clamp01(1f - Mathf.Abs(sunHeight) * 4f) * day;
            Color fog = Color.Lerp(horizonNight, horizonDay, day);
            fog = Color.Lerp(fog, sunset, sunsetAmount * 0.6f);
            fog = Color.Lerp(fog, new Color(0.55f, 0.58f, 0.6f) * Mathf.Max(0.08f, day), cloud * 0.7f);
            RenderSettings.fogColor = fog;
            float draw = GameSettings.DrawDistance;
            fog = Color.Lerp(fog, new Color(0.62f, 0.64f, 0.66f) * Mathf.Max(0.1f, day), fogW * 0.8f);
            fog = Color.Lerp(fog, new Color(0.25f, 0.27f, 0.3f) * Mathf.Max(0.15f, day), storm * 0.6f);
            fog = Color.Lerp(fog, new Color(0.6f, 0.65f, 0.78f), flash * 0.3f);
            RenderSettings.fogColor = fog;
            float fogStart = draw * Mathf.Lerp(0.35f, 0.08f, rain), fogEnd = draw * Mathf.Lerp(1f, 0.55f, rain);
            fogStart = Mathf.Lerp(fogStart, 4f, fogW);
            fogEnd = Mathf.Lerp(fogEnd, 140f, fogW);
            fogEnd = Mathf.Lerp(fogEnd, Mathf.Min(fogEnd, draw * 0.4f), storm);
            RenderSettings.fogStartDistance = fogStart;
            RenderSettings.fogEndDistance = fogEnd;
            sun.intensity *= Mathf.Lerp(1f, 0.55f, Mathf.Max(storm, fogW * 0.6f));
            if (cam != null) cam.backgroundColor = fog;

            if (skybox != null)
            {
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", Mathf.Lerp(0.12f, 1.25f, day) * Mathf.Lerp(1f, 0.7f, cloud));
                if (skybox.HasProperty("_AtmosphereThickness")) skybox.SetFloat("_AtmosphereThickness", Mathf.Lerp(1f, 1.9f, cloud));
                if (skybox.HasProperty("_SkyTint")) skybox.SetColor("_SkyTint", Color.Lerp(new Color(0.5f, 0.5f, 0.5f), new Color(0.38f, 0.4f, 0.42f), cloud));
                // Below the horizon (seen past the far clip over the sea): haze instead of brown ground
                if (skybox.HasProperty("_GroundColor")) skybox.SetColor("_GroundColor", fog * 0.8f);
                if (skybox.HasProperty("_SunSize")) skybox.SetFloat("_SunSize", Mathf.Lerp(0.045f, 0.0f, cloud));
            }

            float lights = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.85f, NightFactor));
            lights = Mathf.Max(lights, rain * 0.25f);
            MaterialLibrary.SetNightFactor(lights);
        }
    }
}
