using UnityEngine;

namespace OpenWorldDriver
{
    public enum WeatherState { Clear = 0, Cloudy = 1, Rain = 2, Storm = 3, Fog = 4 }

    /// <summary>
    /// Clear / cloudy / rain weather with smooth transitions. "Auto" mode changes the weather every
    /// few minutes. Rain is a camera-following particle system plus a rain sound loop.
    /// </summary>
    public class WeatherSystem : MonoBehaviour
    {
        public static WeatherSystem Instance { get; private set; }

        public WeatherState State { get; private set; }
        public float Cloudiness { get; private set; }
        public float RainAmount { get; private set; }
        /// <summary>0..1 thick ground fog (Fog weather).</summary>
        public float FogAmount { get; private set; }
        /// <summary>0..1 thunderstorm: harder rain, wind, lightning.</summary>
        public float StormAmount { get; private set; }
        /// <summary>A lightning flash right now (0..1), read by the lighting.</summary>
        public float Flash { get; private set; }
        float boltTimer = 6f, thunderAt = -1f, thunderVol;
        AudioSource thunder, wind;
        Light bolt;

        Transform follow;
        ParticleSystem rain;
        AudioSource rainAudio;
        float nextChange;
        int maxRate;

        public string StateName
        {
            get
            {
                if (StormAmount > 0.4f) return "Storm";
                if (FogAmount > 0.4f) return "Fog";
                if (RainAmount > 0.3f) return "Rain";
                if (Cloudiness > 0.45f) return "Cloudy";
                return "Clear";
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

        public void Init(Transform cameraTransform, WeatherState initial)
        {
            follow = cameraTransform;
            State = initial;
            Cloudiness = TargetCloud(initial);
            RainAmount = initial == WeatherState.Rain || initial == WeatherState.Storm ? 1f : 0f;
            StormAmount = initial == WeatherState.Storm ? 1f : 0f;
            FogAmount = initial == WeatherState.Fog ? 1f : 0f;
            thunder = gameObject.AddComponent<AudioSource>();
            thunder.spatialBlend = 0f;
            thunder.clip = ThunderClip();
            wind = gameObject.AddComponent<AudioSource>();
            wind.clip = ProceduralAudio.Wind();
            wind.loop = true;
            wind.spatialBlend = 0f;
            wind.volume = 0f;
            wind.Play();
            var lg = new GameObject("Lightning");
            lg.transform.SetParent(transform, false);
            lg.transform.rotation = Quaternion.Euler(70f, 40f, 0f);
            bolt = lg.AddComponent<Light>();
            bolt.type = LightType.Directional;
            bolt.color = new Color(0.8f, 0.85f, 1f);
            bolt.intensity = 0f;
            bolt.shadows = LightShadows.None;
            bolt.enabled = false;
            nextChange = Time.time + Random.Range(180f, 400f);
            BuildRain();
            rainAudio = gameObject.AddComponent<AudioSource>();
            rainAudio.clip = ProceduralAudio.Rain();
            rainAudio.loop = true;
            rainAudio.spatialBlend = 0f;
            rainAudio.volume = 0f;
            rainAudio.Play();
        }

        static float TargetCloud(WeatherState s)
        {
            switch (s)
            {
                case WeatherState.Cloudy: return 0.65f;
                case WeatherState.Rain: return 0.95f;
                case WeatherState.Storm: return 1f;
                case WeatherState.Fog: return 0.7f;
                default: return 0.12f;
            }
        }

        void BuildRain()
        {
            var go = new GameObject("Rain");
            go.transform.SetParent(transform, false);
            go.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // emit downwards
            rain = go.AddComponent<ParticleSystem>();
            rain.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = rain.main;
            main.loop = true;
            main.playOnAwake = true;
            main.startLifetime = 1.3f;
            main.startSpeed = 24f;
            main.startSize = 0.05f;
            main.maxParticles = 3000;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.75f, 0.8f, 0.9f, 0.5f);
            main.gravityModifier = 0f;

            var emission = rain.emission;
            emission.rateOverTime = 0f;

            var shape = rain.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(50f, 50f, 1f);

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Stretch;
            r.velocityScale = 0.035f;
            r.lengthScale = 1f;
            r.sharedMaterial = MaterialLibrary.Particle("RainParticle", TextureFactory.RainStreak(), new Color(0.5f, 0.5f, 0.5f, 0.5f));
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            maxRate = GameSettings.Quality == 0 ? 600 : (GameSettings.Quality == 1 ? 1200 : 1800);
            rain.Play();
        }

        void Update()
        {
            int forced = GameSettings.Weather;
            if (forced > 0)
            {
                State = (WeatherState)(forced - 1);
            }
            else if (Time.time > nextChange)
            {
                float r = Random.value;
                State = r < 0.45f ? WeatherState.Clear : (r < 0.68f ? WeatherState.Cloudy : (r < 0.82f ? WeatherState.Rain : (r < 0.91f ? WeatherState.Storm : WeatherState.Fog)));
                nextChange = Time.time + Random.Range(180f, 420f);
            }

            float dt = Time.deltaTime;
            float targetCloud = TargetCloud(State);
            float targetRain = State == WeatherState.Rain || State == WeatherState.Storm ? 1f : 0f;
            StormAmount = Mathf.MoveTowards(StormAmount, State == WeatherState.Storm && Cloudiness > 0.85f ? 1f : 0f, dt / 15f);
            FogAmount = Mathf.MoveTowards(FogAmount, State == WeatherState.Fog ? 1f : 0f, dt / 25f);
            UpdateStorm(dt);
            Cloudiness = Mathf.MoveTowards(Cloudiness, targetCloud, dt / 20f);
            float rainTarget = Cloudiness > 0.8f ? targetRain : 0f;
            RainAmount = Mathf.MoveTowards(RainAmount, rainTarget, dt / 12f);

            if (rain != null && follow != null)
            {
                rain.transform.position = follow.position + Vector3.up * 14f + follow.forward * 8f;
                var em = rain.emission;
                em.rateOverTime = RainAmount * maxRate * (1f + StormAmount * 0.8f);
            }
            if (rainAudio != null) rainAudio.volume = RainAmount * (0.55f + StormAmount * 0.3f);
            if (wind != null) wind.volume = StormAmount * 0.45f;
        }

        void UpdateStorm(float dt)
        {
            Flash = Mathf.MoveTowards(Flash, 0f, dt * 5f);
            if (StormAmount > 0.6f)
            {
                boltTimer -= dt;
                if (boltTimer <= 0f)
                {
                    boltTimer = Random.Range(5f, 16f);
                    Flash = 1f;
                    thunderAt = Time.time + Random.Range(0.3f, 3f);
                    thunderVol = Random.Range(0.5f, 1f);
                }
            }
            // a flicker or two in each flash
            float f = Flash * (Mathf.Repeat(Time.time * 17f, 1f) < 0.6f ? 1f : 0.35f);
            bolt.enabled = f > 0.02f;
            bolt.intensity = f * 1.1f;
            if (thunderAt > 0f && Time.time >= thunderAt)
            {
                thunderAt = -1f;
                thunder.pitch = Random.Range(0.8f, 1.1f);
                thunder.PlayOneShot(thunder.clip, thunderVol);
                if (CarCameraController.Instance != null) CarCameraController.Instance.Shake(0.15f * thunderVol);
            }
        }

        static AudioClip thunderClip;

        static AudioClip ThunderClip()
        {
            if (thunderClip != null) return thunderClip;
            const int rate = 22050;
            int n = rate * 5;
            var d = new float[n];
            var rnd = new System.Random(3);
            float lp = 0f, lp2 = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float env = (t < 0.05f ? t / 0.05f : Mathf.Exp(-(t - 0.05f) * 0.9f)) * (0.7f + 0.3f * Mathf.Sin(t * 9f) * Mathf.Sin(t * 3.3f));
                float crack = t < 0.35f ? Mathf.Exp(-t * 14f) : 0f;
                float w = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp += (w - lp) * 0.02f;
                lp2 += (lp - lp2) * 0.05f;
                d[i] = (float)System.Math.Tanh((lp2 * 9f * env + w * crack * 0.6f) * 1.6f) * 0.9f;
            }
            thunderClip = AudioClip.Create("Thunder", n, 1, rate, false);
            thunderClip.SetData(d, 0);
            return thunderClip;
        }

        public void SetState(WeatherState s, bool instant)
        {
            State = s;
            if (instant)
            {
                Cloudiness = TargetCloud(s);
                RainAmount = s == WeatherState.Rain || s == WeatherState.Storm ? 1f : 0f;
                StormAmount = s == WeatherState.Storm ? 1f : 0f;
                FogAmount = s == WeatherState.Fog ? 1f : 0f;
            }
        }
    }
}
