using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Guns mounted on vehicles: machine guns / cannons (hitscan with tracers) and tank shells
    /// (a heavy round that explodes where it lands). Rockets use <see cref="Rocket"/>.
    /// </summary>
    public static class VehicleGuns
    {
        static readonly RaycastHit[] hits = new RaycastHit[32];

        /// <summary>The nearest thing along a ray that is not part of <paramref name="self"/>.</summary>
        public static bool Cast(Vector3 origin, Vector3 dir, float dist, Transform self, out RaycastHit best)
        {
            best = default(RaycastHit);
            int n = Physics.RaycastNonAlloc(origin, dir, hits, dist, Layers.ShotMask, QueryTriggerInteraction.Collide);
            float bd = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = hits[i].collider;
                if (c == null || (self != null && c.transform.IsChildOf(self))) continue;
                if (c.isTrigger && c.GetComponent<NpcHitbox>() == null) continue;
                if (hits[i].distance < bd) { bd = hits[i].distance; best = hits[i]; found = true; }
            }
            return found;
        }

        /// <summary>Where the camera's crosshair ray lands (ignoring the vehicle itself).</summary>
        public static Vector3 CameraAimPoint(Transform self, float range)
        {
            Camera cam = Camera.main;
            if (cam == null) return self.position + self.forward * range;
            RaycastHit h;
            Vector3 o = cam.transform.position, f = cam.transform.forward;
            if (Cast(o + f * 2f, f, range, self, out h)) return h.point;
            return o + f * range;
        }

        static float lastShotSound;

        /// <summary>One machine-gun round: tracer, impact, damage to people, cars and helicopters.</summary>
        public static bool MachineGun(Vector3 from, Vector3 dir, float range, float damage, float spread, Transform self)
        {
            dir = (dir + Random.insideUnitSphere * spread).normalized;
            Vector3 end = from + dir * range;
            RaycastHit h;
            bool hit = Cast(from, dir, range, self, out h);
            if (hit)
            {
                end = h.point;
                Impact(h, dir, damage);
            }
            if (Random.value < 0.7f) CombatFX.Tracer(from, end, 0.05f);
            if (Time.time - lastShotSound > 0.045f)
            {
                lastShotSound = Time.time;
                WeaponAudio.PlayAt(WeaponAudio.RifleShot(), from, 0.85f, 0.6f, Random.Range(0.78f, 0.9f), 10f);
            }
            CombatFX.MuzzleSmoke(from, dir, 0.25f);
            return hit;
        }

        static void Impact(RaycastHit h, Vector3 dir, float damage)
        {
            NpcHitbox hb = h.collider.GetComponent<NpcHitbox>();
            if (hb != null && hb.Owner != null && !hb.Owner.Dead)
            {
                hb.Owner.TakeHit(damage * (hb.IsHead ? 2f : 1f), h.point, dir, 6f, hb.IsHead);
                CombatFX.BloodHit(h.point, dir, h.normal, 1.2f, hb.Owner.transform);
                return;
            }
            if (h.collider.gameObject.layer == Layers.Ragdoll)
            {
                if (h.rigidbody != null) h.rigidbody.AddForceAtPosition(dir * 8f, h.point, ForceMode.Impulse);
                CombatFX.BloodHit(h.point, dir, h.normal, 0.8f, null);
                return;
            }
            CarDamage cd = h.collider.GetComponentInParent<CarDamage>();
            if (cd != null) cd.ApplyDamage(damage * 0.6f, h.point, false);
            bool metal = cd != null || h.rigidbody != null;
            CombatFX.SurfaceHit(h, dir, metal);
            if (h.rigidbody != null && !h.rigidbody.isKinematic) h.rigidbody.AddForceAtPosition(dir * 4f, h.point, ForceMode.Impulse);
        }

        /// <summary>A tank shell: flash and boom at the muzzle, a heavy tracer, and an explosion where it hits.</summary>
        public static void Shell(Vector3 from, Vector3 dir, float range, Transform self, float blast = 1f)
        {
            RaycastHit h;
            Vector3 end = from + dir * range;
            bool hit = Cast(from, dir, range, self, out h);
            if (hit) end = h.point - dir * 0.3f;
            CombatFX.Tracer(from, end, 0.22f);
            for (int i = 0; i < 14; i++)
                CombatFX.EmitSmoke(from + Random.insideUnitSphere * 0.3f, Random.Range(0.8f, 1.8f), dir * Random.Range(2f, 8f) + Random.insideUnitSphere * 1.5f, Random.Range(1.5f, 3f), 200, 160);
            for (int i = 0; i < 6; i++) CombatFX.EmitFire(from + dir * 0.5f, Random.Range(0.8f, 1.4f), dir * Random.Range(4f, 10f), 0.12f);
            WeaponAudio.PlayAt(WeaponAudio.Explosion(), from, 0.9f, 0.7f, 1.35f, 18f);
            if (hit) Explosion.Detonate(end, 8f * blast, 420f * blast, 2600f * blast);
        }
    }
}
