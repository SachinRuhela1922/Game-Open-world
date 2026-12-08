using UnityEngine;

namespace OpenWorldDriver
{
    public enum WeatherState { Clear = 0, Cloudy = 1, Rain = 2 }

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

        Transform follow;
        ParticleSystem rain;
        AudioSource rainAudio;
        float nextChange;
        int maxRate;

        public string StateName
        {
            get
            {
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
            RainAmount = initial == WeatherState.Rain ? 1f : 0f;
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
                State = r < 0.5f ? WeatherState.Clear : (r < 0.8f ? WeatherState.Cloudy : WeatherState.Rain);
                nextChange = Time.time + Random.Range(180f, 420f);
            }

            float dt = Time.deltaTime;
            float targetCloud = TargetCloud(State);
            float targetRain = State == WeatherState.Rain ? 1f : 0f;
            Cloudiness = Mathf.MoveTowards(Cloudiness, targetCloud, dt / 20f);
            float rainTarget = Cloudiness > 0.8f ? targetRain : 0f;
            RainAmount = Mathf.MoveTowards(RainAmount, rainTarget, dt / 12f);

            if (rain != null && follow != null)
            {
                rain.transform.position = follow.position + Vector3.up * 14f + follow.forward * 8f;
                var em = rain.emission;
                em.rateOverTime = RainAmount * maxRate;
            }
            if (rainAudio != null) rainAudio.volume = RainAmount * 0.55f;
        }

        public void SetState(WeatherState s, bool instant)
        {
            State = s;
            if (instant)
            {
                Cloudiness = TargetCloud(s);
                RainAmount = s == WeatherState.Rain ? 1f : 0f;
            }
        }
    }
}
