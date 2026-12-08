using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>Environmental soundscape: birds by day, crickets at night, city hum near the city, breeze in the hills.</summary>
    public class AmbientAudio : MonoBehaviour
    {
        Transform player;
        AudioSource birds, crickets, city, breeze;

        public void Init(Transform playerTransform)
        {
            player = playerTransform;
            birds = Make(ProceduralAudio.Birds());
            crickets = Make(ProceduralAudio.Crickets());
            city = Make(ProceduralAudio.CityHum());
            breeze = Make(ProceduralAudio.Wind());
        }

        AudioSource Make(AudioClip clip)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = true;
            s.spatialBlend = 0f;
            s.volume = 0f;
            s.playOnAwake = false;
            s.Play();
            return s;
        }

        void Update()
        {
            if (player == null) return;
            float dt = Time.deltaTime;
            float night = DayNightCycle.Instance != null ? DayNightCycle.Instance.NightFactor : 0f;
            float rain = WeatherSystem.Instance != null ? WeatherSystem.Instance.RainAmount : 0f;
            Vector3 p = player.position;
            float cityDist = Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.z));
            float cityProx = 1f - Mathf.Clamp01((cityDist - 200f) / 300f);
            float altitude = Mathf.Clamp01((p.y - 60f) / 80f);

            Fade(birds, (1f - night) * (1f - rain) * (1f - cityProx * 0.8f) * 0.35f, dt);
            Fade(crickets, night * (1f - rain) * (1f - cityProx * 0.7f) * 0.25f, dt);
            Fade(city, cityProx * 0.22f, dt);
            Fade(breeze, 0.05f + altitude * 0.2f + rain * 0.05f, dt);
        }

        static void Fade(AudioSource s, float target, float dt)
        {
            if (s == null) return;
            s.volume = Mathf.MoveTowards(s.volume, target, dt * 0.3f);
        }
    }
}
