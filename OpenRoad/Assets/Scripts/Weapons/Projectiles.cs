using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// RPG rocket: flies fast with a slight drop, leaves a smoke trail and a burning motor, and
    /// explodes on whatever it touches (or after a few seconds in the air).
    /// </summary>
    public class Rocket : MonoBehaviour
    {
        const float Speed = 52f;
        Vector3 vel;
        float blastScale = 1f;
        float life, trailTimer;
        Transform owner;
        readonly RaycastHit[] hits = new RaycastHit[16];

        public static void Launch(Vector3 pos, Vector3 dir, Transform owner) { Launch(pos, dir, owner, Speed, 1f); }

        /// <summary>A rocket at a given speed (jets and helicopters fire faster ones); blast scales the explosion.</summary>
        public static void Launch(Vector3 pos, Vector3 dir, Transform owner, float speed, float blast)
        {
            var go = new GameObject("Rocket");
            go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(dir));
            go.AddComponent<MeshFilter>().sharedMesh = WeaponModels.RocketMesh();
            go.AddComponent<MeshRenderer>().sharedMaterials = WeaponModels.RocketMaterials();
            var r = go.AddComponent<Rocket>();
            r.vel = dir * speed;
            r.owner = owner;
            r.blastScale = blast;

            var lg = new GameObject("Motor");
            lg.transform.SetParent(go.transform, false);
            lg.transform.localPosition = new Vector3(0f, 0f, -0.45f);
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.6f, 0.25f);
            l.range = 8f;
            l.intensity = 2.5f;
            l.shadows = LightShadows.None;
            var a = lg.AddComponent<AudioSource>();
            a.clip = WeaponAudio.RocketLoop();
            a.loop = true;
            a.spatialBlend = 1f;
            a.minDistance = 6f;
            a.maxDistance = 300f;
            a.dopplerLevel = 0.6f;
            a.volume = 0.8f;
            a.Play();
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            life += dt;
            vel += Vector3.down * 2.2f * dt;
            Vector3 pos = transform.position;
            Vector3 step = vel * dt;
            float len = step.magnitude;
            RaycastHit hit;
            if (Cast(pos, step / len, len + 0.3f, out hit))
            {
                Detonate(hit.point - step.normalized * 0.25f);
                return;
            }
            transform.position = pos + step;
            transform.rotation = Quaternion.LookRotation(vel);

            // Exhaust: flame at the nozzle, smoke trail behind
            trailTimer -= dt;
            Vector3 back = transform.position - transform.forward * 0.5f;
            CombatFX.EmitFire(back, Random.Range(0.25f, 0.45f), -transform.forward * 3f, 0.08f);
            if (trailTimer <= 0f)
            {
                trailTimer = Application.isMobilePlatform ? 0.025f : 0.012f;
                CombatFX.EmitSmoke(back + Random.insideUnitSphere * 0.05f, Random.Range(0.35f, 0.6f), Random.insideUnitSphere * 0.3f + Vector3.up * 0.25f, Random.Range(1.6f, 2.8f), 190, 120);
            }
            if (life > 8f) Detonate(transform.position);
        }

        bool Cast(Vector3 origin, Vector3 dir, float dist, out RaycastHit best)
        {
            best = default(RaycastHit);
            int n = Physics.RaycastNonAlloc(origin, dir, hits, dist, Layers.ShotMask, QueryTriggerInteraction.Collide);
            float bd = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || (owner != null && c.transform.IsChildOf(owner))) continue;
                if (c.isTrigger && c.GetComponent<NpcHitbox>() == null) continue;
                if (hits[i].distance < bd) { bd = hits[i].distance; best = hits[i]; found = true; }
            }
            return found;
        }

        void Detonate(Vector3 p)
        {
            Explosion.Detonate(p, 7.5f * Mathf.Sqrt(blastScale), 340f * blastScale, 1100f * blastScale);
            Destroy(gameObject);
        }
    }

    /// <summary>Frag grenade: bounces and rolls, clinks on hard ground, goes off after its fuse.</summary>
    public class Grenade : MonoBehaviour
    {
        float fuse = 2.8f;
        float lastClink;

        public static void Throw(Vector3 pos, Vector3 velocity, Collider ignore)
        {
            var go = new GameObject("Grenade");
            go.transform.position = pos;
            go.layer = Layers.Ragdoll;
            go.AddComponent<MeshFilter>().sharedMesh = WeaponModels.GrenadeMesh();
            go.AddComponent<MeshRenderer>().sharedMaterials = WeaponModels.GrenadeMaterials();
            var col = go.AddComponent<SphereCollider>();
            col.radius = 0.045f;
#if UNITY_6000_0_OR_NEWER
            var pm = new PhysicsMaterial("Grenade") { bounciness = 0.35f, dynamicFriction = 0.6f, staticFriction = 0.7f, bounceCombine = PhysicsMaterialCombine.Maximum };
#else
            var pm = new PhysicMaterial("Grenade") { bounciness = 0.35f, dynamicFriction = 0.6f, staticFriction = 0.7f, bounceCombine = PhysicMaterialCombine.Maximum };
#endif
            col.sharedMaterial = pm;
            if (ignore != null) Physics.IgnoreCollision(col, ignore);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.45f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Compat.SetDamping(rb, 0.05f, 0.8f);
            Compat.SetVelocity(rb, velocity);
            rb.angularVelocity = Random.insideUnitSphere * 12f;
            go.AddComponent<Grenade>();
        }

        void OnCollisionEnter(Collision c)
        {
            if (c.relativeVelocity.magnitude > 1.5f && Time.time - lastClink > 0.12f)
            {
                lastClink = Time.time;
                WeaponAudio.PlayAt(WeaponAudio.GrenadeBounce(), transform.position, Mathf.Clamp01(c.relativeVelocity.magnitude / 8f) * 0.7f, 1f, Random.Range(0.9f, 1.15f), 3f);
            }
        }

        void Update()
        {
            fuse -= Time.deltaTime;
            if (fuse <= 0f)
            {
                Explosion.Detonate(transform.position + Vector3.up * 0.15f, 7f, 320f, 950f);
                Destroy(gameObject);
            }
        }
    }
}
