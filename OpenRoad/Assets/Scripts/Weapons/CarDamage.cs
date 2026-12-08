using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Health of a car. Bullets wear it down: the engine starts smoking, then catches fire, then the
    /// car blows up - flung into the air, charred black, burning for a while (and setting off cars
    /// next to it). Traffic wrecks are removed later and replaced; the player's car is delivered
    /// again, fixed, a few seconds after it blew up.
    /// </summary>
    public class CarDamage : MonoBehaviour
    {
        public float MaxHealth = 100f;
        public float Health { get; private set; }
        public bool Destroyed { get; private set; }
        public bool IsPlayerCar;

        Renderer[] rends;
        Material[][] original;
        float burnTime, emitTimer, age;
        bool exploding;
        float fuse;
        AudioSource burnLoop;
        Light fireLight;
        Vector3 hood;
        static Material burnt;
        readonly List<Light> litBefore = new List<Light>();

        void Awake()
        {
            Health = MaxHealth;
            Bounds b = new Bounds(transform.position, Vector3.zero);
            bool has = false;
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue;
                if (!has) { b = r.bounds; has = true; } else b.Encapsulate(r.bounds);
            }
            Vector3 local = transform.InverseTransformPoint(b.center);
            float halfLen = b.extents.magnitude * 0.45f;
            hood = new Vector3(0f, local.y + b.extents.y * 0.35f, Mathf.Max(0.6f, halfLen * 0.7f));
        }

        public void SetMaxHealth(float h)
        {
            MaxHealth = h;
            Health = h;
        }

        public void Restore()
        {
            if (Destroyed) foreach (Light l in litBefore) if (l != null) l.enabled = true;
            litBefore.Clear();
            if (original != null && rends != null)
                for (int i = 0; i < rends.Length; i++) if (rends[i] != null && original[i] != null) rends[i].sharedMaterials = original[i];
            Health = MaxHealth;
            Destroyed = false;
            exploding = false;
            burnTime = 0f;
            StopBurning();
        }

        /// <summary>Bullet / blast damage. Blast damage on an already burning car sets it off sooner.</summary>
        public void ApplyDamage(float dmg, Vector3 point, bool blast)
        {
            if (Destroyed) return;
            Health -= dmg;
            // The player's car will not blow up with the player inside
            if (IsPlayerCar && VehicleInteraction.Instance != null && !VehicleInteraction.Instance.IsOnFoot) Health = Mathf.Max(Health, 8f);
            if (Health <= 0f && !exploding)
            {
                exploding = true;
                // Chain reactions go off a moment later; shot cars blow up straight away
                fuse = blast ? Random.Range(0.12f, 0.45f) : 0.05f;
            }
        }

        void Update()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (exploding && !Destroyed)
            {
                fuse -= dt;
                if (fuse <= 0f) Explode();
            }

            // Damage smoke / fire from the engine bay, burning wreck afterwards
            float hp = Health / MaxHealth;
            bool smoke = !Destroyed && hp < 0.5f;
            bool flames = Destroyed ? burnTime > 0f : hp < 0.22f;
            if (Destroyed && burnTime > 0f) burnTime -= dt;
            if (!smoke && !flames && !(Destroyed && burnTime > -8f)) return;
            emitTimer -= dt;
            if (emitTimer > 0f) return;
            emitTimer = Application.isMobilePlatform ? 0.09f : 0.05f;
            Vector3 p = transform.TransformPoint(hood);
            Vector3 wind = new Vector3(0.6f, 0f, 0.3f);
            if (Destroyed)
            {
                Vector3 c = transform.position + Vector3.up * 0.8f;
                if (burnTime > 0f)
                {
                    float f = Mathf.Clamp01(burnTime / 6f);
                    for (int i = 0; i < 2; i++)
                        CombatFX.EmitFire(c + Random.insideUnitSphere * 1.1f, Random.Range(0.8f, 1.8f) * (0.5f + f * 0.5f), Vector3.up * Random.Range(1.2f, 2.6f) + Random.insideUnitSphere * 0.4f, Random.Range(0.4f, 0.8f));
                }
                CombatFX.EmitSmoke(c + Vector3.up * 0.8f + Random.insideUnitSphere * 0.6f, Random.Range(1.4f, 2.6f), Vector3.up * Random.Range(1.5f, 3f) + wind, Random.Range(4f, 7f), 22, 180);
                if (fireLight != null) fireLight.intensity = burnTime > 0f ? Random.Range(2f, 3.4f) * Mathf.Clamp01(burnTime / 4f) : 0f;
                if (burnLoop != null) burnLoop.volume = Mathf.Clamp01(burnTime / 4f) * 0.7f;
            }
            else
            {
                byte shade = (byte)(hp < 0.3f ? 40 : 110);
                CombatFX.EmitSmoke(p + Random.insideUnitSphere * 0.2f, Random.Range(0.5f, 1f), Vector3.up * Random.Range(1f, 2f) + wind * 0.5f, Random.Range(1.8f, 3f), shade, 150);
                if (flames) CombatFX.EmitFire(p + Random.insideUnitSphere * 0.15f, Random.Range(0.35f, 0.7f), Vector3.up * Random.Range(0.8f, 1.6f), Random.Range(0.3f, 0.55f));
            }
        }

        public void Explode()
        {
            if (Destroyed) return;
            Destroyed = true;
            exploding = false;
            Health = 0f;
            Vector3 center = transform.position + Vector3.up * 0.8f;
            Explosion.Detonate(center, 8.5f, 260f, 900f, this);

            // Charred shell, lights out
            rends = GetComponentsInChildren<Renderer>(true);
            original = new Material[rends.Length][];
            if (burnt == null) burnt = MaterialLibrary.Lit("BurntWreck", new Color(0.045f, 0.04f, 0.036f), null, 0.08f, 0.2f);
            for (int i = 0; i < rends.Length; i++)
            {
                if (rends[i] is ParticleSystemRenderer || rends[i] is LineRenderer) continue;
                original[i] = rends[i].sharedMaterials;
                var mats = new Material[original[i].Length];
                for (int k = 0; k < mats.Length; k++) mats[k] = burnt;
                rends[i].sharedMaterials = mats;
            }
            litBefore.Clear();
            foreach (Light l in GetComponentsInChildren<Light>(true))
                if (l != fireLight && l.enabled) { litBefore.Add(l); l.enabled = false; }

            // Thrown by the blast
            Rigidbody rb = GetComponent<Rigidbody>();
            TrafficCar tc = GetComponent<TrafficCar>();
            if (tc != null)
            {
                tc.enabled = false;
                if (TrafficManager.Instance != null) TrafficManager.Instance.OnCarDestroyed(tc);
                transform.SetParent(null, true);
                Layers.SetLayerRecursive(gameObject, Layers.Ragdoll);
                if (rb != null)
                {
                    rb.isKinematic = false;
                    rb.useGravity = true;
                    rb.mass = 1300f;
                    Compat.SetDamping(rb, 0.05f, 0.6f);
                    rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                }
                Destroy(gameObject, Application.isMobilePlatform ? 35f : 70f);
            }
            if (rb != null && !rb.isKinematic)
            {
                Vector3 side = Random.insideUnitSphere;
                side.y = 0f;
                rb.AddForce(Vector3.up * Random.Range(6.5f, 9f) + side * 3f, ForceMode.VelocityChange);
                rb.AddTorque(new Vector3(Random.Range(-1f, 1f), Random.Range(-0.5f, 0.5f), Random.Range(-1f, 1f)) * 2.2f, ForceMode.VelocityChange);
            }

            // Burning wreck
            burnTime = Random.Range(18f, 28f);
            var lg = new GameObject("WreckFire");
            lg.transform.SetParent(transform, false);
            lg.transform.localPosition = Vector3.up * 1.3f;
            fireLight = lg.AddComponent<Light>();
            fireLight.type = LightType.Point;
            fireLight.color = new Color(1f, 0.55f, 0.2f);
            fireLight.range = 12f;
            fireLight.shadows = LightShadows.None;
            burnLoop = lg.AddComponent<AudioSource>();
            burnLoop.clip = WeaponAudio.FireLoop();
            burnLoop.loop = true;
            burnLoop.spatialBlend = 1f;
            burnLoop.minDistance = 5f;
            burnLoop.maxDistance = 120f;
            burnLoop.volume = 0.7f;
            burnLoop.Play();

            if (IsPlayerCar && GameBootstrap.Instance != null) GameBootstrap.Instance.OnPlayerCarDestroyed(this);
        }

        void StopBurning()
        {
            if (fireLight != null) Destroy(fireLight.gameObject);
            fireLight = null;
            burnLoop = null;
        }
    }
}
