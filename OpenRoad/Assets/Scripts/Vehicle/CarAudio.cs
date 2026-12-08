using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>Engine, tyre skid, brake squeal, wind, horn (H) and collision sounds for the player car.</summary>
    [RequireComponent(typeof(CarController))]
    public class CarAudio : MonoBehaviour
    {
        CarController car;
        AudioSource engine, skid, brake, wind, horn, impact;
        float impactCooldown;

        void Start()
        {
            car = GetComponent<CarController>();
            engine = MakeSource(ProceduralAudio.Engine(), true, 0.4f, 0.6f);
            skid = MakeSource(ProceduralAudio.Skid(), true, 0f, 0.6f);
            brake = MakeSource(ProceduralAudio.BrakeSqueal(), true, 0f, 0.6f);
            wind = MakeSource(ProceduralAudio.Wind(), true, 0f, 0f);
            horn = MakeSource(ProceduralAudio.Horn(), true, 0.7f, 0.4f);
            horn.Stop();
            impact = MakeSource(null, false, 1f, 0.5f);
        }

        AudioSource MakeSource(AudioClip clip, bool loop, float volume, float spatial)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = clip;
            s.loop = loop;
            s.volume = volume;
            s.spatialBlend = spatial;
            s.dopplerLevel = 0f;
            s.minDistance = 8f;
            s.maxDistance = 300f;
            s.playOnAwake = false;
            if (loop && clip != null) s.Play();
            return s;
        }

        void Update()
        {
            if (car == null || Time.timeScale <= 0f) return;
            float dt = Time.deltaTime;
            float speed = car.SpeedKmh / 3.6f;

            float rpmPitch = Mathf.Clamp(car.EngineRpm / 2400f, 0.35f, 2.9f);
            engine.pitch = Mathf.Lerp(engine.pitch, rpmPitch, dt * 10f);
            engine.volume = Mathf.Lerp(engine.volume, 0.32f + 0.45f * car.Throttle, dt * 6f);

            float slip = car.IsGrounded && speed > 2.5f ? Mathf.InverseLerp(0.3f, 0.9f, car.MaxSlip) : 0f;
            if (car.HandbrakeOn && speed > 4f && car.IsGrounded) slip = Mathf.Max(slip, 0.6f);
            skid.volume = Mathf.Lerp(skid.volume, slip * 0.55f, dt * 10f);
            skid.pitch = 0.9f + 0.2f * Mathf.Clamp01(car.MaxSlip);

            float brakeTarget = (car.BrakeInput > 0.5f && speed > 3f && speed < 22f) ? 0.18f : 0f;
            brake.volume = Mathf.Lerp(brake.volume, brakeTarget, dt * 8f);

            wind.volume = Mathf.Lerp(wind.volume, Mathf.Clamp01(speed / 55f) * 0.45f, dt * 4f);
            wind.pitch = 0.6f + Mathf.Clamp01(speed / 60f) * 0.8f;

            bool hornWanted = car.InputEnabled && GameInput.Horn;
            if (hornWanted && !horn.isPlaying) horn.Play();
            else if (!hornWanted && horn.isPlaying) horn.Stop();

            impactCooldown -= dt;
        }

        void OnCollisionEnter(Collision collision)
        {
            if (impact == null || impactCooldown > 0f) return;
            float strength = collision.relativeVelocity.magnitude;
            if (strength < 2.5f) return;
            if (GameInput.ForcedVertical != 0f) Debug.Log("[SMOKE] collision with " + collision.collider.name + " (layer " + collision.collider.gameObject.layer + ") strength " + strength.ToString("0.0"));
            impact.pitch = Random.Range(0.85f, 1.1f);
            impact.PlayOneShot(ProceduralAudio.Impact(), Mathf.Clamp01(strength / 18f));
            impactCooldown = 0.2f;
        }
    }
}
