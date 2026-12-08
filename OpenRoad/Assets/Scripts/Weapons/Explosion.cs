using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Explosions (rockets, grenades, cars blowing up): damage with distance falloff, ragdolls and
    /// wrecks thrown by the blast, chain reactions between cars, a very loud boom with distance
    /// delay and echo, camera shake, and a muffled "ears ringing" moment when it is close.
    /// </summary>
    public static class Explosion
    {
        static readonly Collider[] buf = new Collider[256];

        public static void Detonate(Vector3 pos, float radius, float damage, float force, Object source = null)
        {
            Vector3 normal = Vector3.up;
            RaycastHit g;
            if (Physics.Raycast(pos + Vector3.up * 0.5f, Vector3.down, out g, 3f, Layers.GroundMask, QueryTriggerInteraction.Ignore)) normal = g.normal;
            CombatFX.ExplosionFX(pos, radius, normal);

            // Sound: loud everywhere, delayed by distance (speed of sound) when far away
            Camera cam = Camera.main;
            float camDist = cam != null ? Vector3.Distance(cam.transform.position, pos) : 50f;
            ExplosionSound(pos, camDist);
            if (cam != null)
            {
                CarCameraController cc = cam.GetComponent<CarCameraController>();
                if (cc != null) cc.Shake(Mathf.Clamp01(1.4f - camDist / (radius * 6f)) * 1.6f);
                if (camDist < radius * 1.6f) EarRinging.Trigger(cam, Mathf.Clamp01(1.3f - camDist / (radius * 1.6f)));
            }

            // Everything in range
            int n = Physics.OverlapSphereNonAlloc(pos, radius, buf, ~0, QueryTriggerInteraction.Collide);
            // The player, on foot or in a ride, takes blast damage (falls off with distance)
            if (PlayerHealth.Instance != null && (GameInput.IsOnFoot || RideSystem.Current != null))
            {
                float pd = Vector3.Distance(MissionSystem.PlayerPos + Vector3.up, pos);
                if (pd < radius) PlayerHealth.Instance.Damage(damage * 0.9f * (1f - pd / radius), "explosion");
            }
            var npcs = new HashSet<NpcWalker>();
            var cars = new HashSet<CarDamage>();
            var bodies = new HashSet<Rigidbody>();
            for (int i = 0; i < n; i++)
            {
                Collider c = buf[i];
                if (c == null) continue;
                NpcHitbox hb = c.GetComponent<NpcHitbox>();
                if (hb != null) { if (hb.Owner != null && !hb.Owner.Dead) npcs.Add(hb.Owner); continue; }
                if (c.isTrigger) continue;
                CarDamage cd = c.GetComponentInParent<CarDamage>();
                if (cd != null && (Object)cd != source) cars.Add(cd);
                else if (c.attachedRigidbody != null && !c.attachedRigidbody.isKinematic) bodies.Add(c.attachedRigidbody);
            }

            foreach (NpcWalker w in npcs)
            {
                float d = Vector3.Distance(w.transform.position + Vector3.up * 1f, pos);
                float k = Mathf.Clamp01(1f - d / radius);
                if (Blocked(pos, w.transform.position + Vector3.up * 1.2f)) k *= 0.35f;
                float dmg = damage * (0.35f + 0.65f * k);
                if (dmg >= w.Health) w.KillByExplosion(pos, force, radius);
                else w.TakeHit(dmg, w.transform.position + Vector3.up * 1.2f, (w.transform.position - pos).normalized, force * 0.05f, false);
                if (PlayerWeapons.Instance != null && w.Dead) PlayerWeapons.Instance.CountExplosionKill();
            }
            foreach (CarDamage cd in cars)
            {
                if (cd == null) continue;
                float d = Vector3.Distance(cd.transform.position, pos);
                float k = Mathf.Clamp01(1f - d / (radius * 1.2f));
                cd.ApplyDamage(damage * (0.4f + 0.9f * k), pos, true);
                Rigidbody rb = cd.GetComponent<Rigidbody>();
                if (rb != null && !rb.isKinematic) rb.AddExplosionForce(force * rb.mass * 0.012f, pos, radius * 1.5f, 1.2f, ForceMode.Impulse);
            }
            foreach (Rigidbody rb in bodies)
            {
                if (rb == null) continue;
                Corpse corpse = rb.GetComponentInParent<Corpse>();
                if (corpse != null) corpse.Wake();
                rb.AddExplosionForce(force * Mathf.Clamp(rb.mass, 1f, 30f) * 0.06f, pos, radius * 1.4f, 1.5f, ForceMode.Impulse);
            }

            BreakableProp.BlastAll(pos, radius * 1.2f, force);
            if (NpcManager.Instance != null) NpcManager.Instance.OnGunshot(pos, 120f);
        }

        static bool Blocked(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from;
            return Physics.Raycast(from, d.normalized, d.magnitude * 0.9f, Layers.GroundMask, QueryTriggerInteraction.Ignore);
        }

        static void ExplosionSound(Vector3 pos, float camDist)
        {
            var go = new GameObject("ExplosionSound");
            go.transform.position = pos;
            var s = go.AddComponent<DelayedSound>();
            s.Play(WeaponAudio.Explosion(), Mathf.Clamp(camDist / 343f, 0f, 1.2f), 1f, Mathf.Lerp(0.85f, 0.35f, Mathf.Clamp01(camDist / 300f)), Random.Range(0.92f, 1.06f));
        }
    }

    /// <summary>A one-shot sound played after a delay (sound travelling from a far explosion).</summary>
    public class DelayedSound : MonoBehaviour
    {
        AudioSource src;
        float delay;

        public void Play(AudioClip clip, float delaySeconds, float volume, float spatial, float pitch)
        {
            src = gameObject.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume;
            src.spatialBlend = spatial;
            src.minDistance = 45f;
            src.maxDistance = 1500f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.dopplerLevel = 0f;
            src.pitch = pitch;
            src.playOnAwake = false;
            delay = delaySeconds;
            Destroy(gameObject, delaySeconds + clip.length / Mathf.Max(0.5f, pitch) + 0.2f);
        }

        void Update()
        {
            if (src == null || src.isPlaying) return;
            delay -= Time.deltaTime;
            if (delay <= 0f) { src.Play(); delay = float.MaxValue; }
        }
    }

    /// <summary>Close blast: the world goes muffled for a couple of seconds with a high ringing tone.</summary>
    public class EarRinging : MonoBehaviour
    {
        AudioLowPassFilter lp;
        AudioSource ring;
        float t, strength;

        public static void Trigger(Camera cam, float amount)
        {
            if (cam == null || cam.GetComponent<AudioListener>() == null || amount <= 0.05f) return;
            EarRinging er = cam.GetComponent<EarRinging>();
            if (er == null) er = cam.gameObject.AddComponent<EarRinging>();
            er.Begin(amount);
        }

        void Begin(float amount)
        {
            enabled = true;
            if (lp == null) lp = gameObject.GetComponent<AudioLowPassFilter>();
            if (lp == null) lp = gameObject.AddComponent<AudioLowPassFilter>();
            if (ring == null)
            {
                var go = new GameObject("EarRing");
                go.transform.SetParent(transform, false);
                ring = go.AddComponent<AudioSource>();
                ring.clip = WeaponAudio.EarRing();
                ring.loop = true;
                ring.spatialBlend = 0f;
                ring.bypassListenerEffects = true;
                ring.playOnAwake = false;
            }
            strength = Mathf.Max(strength * (1f - t / 3f), amount);
            t = 0f;
            lp.enabled = true;
            if (!ring.isPlaying) ring.Play();
        }

        void Update()
        {
            if (lp == null) return;
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / 3.2f);
            float muffle = strength * (1f - k * k);
            lp.cutoffFrequency = Mathf.Lerp(22000f, 500f, muffle);
            if (ring != null) ring.volume = 0.22f * muffle;
            if (k >= 1f)
            {
                lp.cutoffFrequency = 22000f;
                lp.enabled = false;
                if (ring != null) ring.Stop();
                strength = 0f;
                enabled = false;
            }
        }
    }
}
