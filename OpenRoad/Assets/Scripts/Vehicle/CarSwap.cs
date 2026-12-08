using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{

    /// <summary>
    /// "Get into any car": the player keeps one drivable car (physics, HUD, camera, damage all hang off it),
    /// and taking another car swaps looks - the player car moves into that car's spot wearing its model,
    /// that car leaves the world, and the player's previous car is left parked where it stood.
    /// </summary>
    public static class CarSwap
    {
        public const float MaxCarLength = 6.2f;   // buses and lorries are not drivable
        const float FindRadius = 3.6f;


        /// <summary>Nearest car the player could take, or null.</summary>
        public static VehicleLook FindNear(Vector3 pos, CarController own)
        {
            VehicleLook best = null;
            float bestD = float.MaxValue;
            foreach (Collider c in Physics.OverlapSphere(pos + Vector3.up * 0.8f, FindRadius, ~0, QueryTriggerInteraction.Ignore))
            {
                VehicleLook v = c.GetComponentInParent<VehicleLook>();
                if (v == null || !v.gameObject.activeInHierarchy) continue;
                if (own != null && v.transform.IsChildOf(own.transform)) continue;
                CarDamage dmg = v.GetComponent<CarDamage>();
                if (dmg != null && dmg.Destroyed) continue;
                float d = (c.ClosestPoint(pos) - pos).sqrMagnitude;
                if (d < bestD) { bestD = d; best = v; }
            }
            return best;
        }

        /// <summary>True while the player car wears another car's model (whose seat may not match the built-in one).</summary>
        public static bool WearsModel(CarController car)
        {
            PlayerCarLook look = car != null ? car.GetComponent<PlayerCarLook>() : null;
            return look != null && look.Visual != null;
        }

        public static bool IsDrivable(VehicleLook v)
        {
            return v != null && v.Length <= MaxCarLength;
        }

        /// <summary>The player car takes over <paramref name="target"/>'s place and look.</summary>
        public static void TakeOver(CarController car, VehicleLook target)
        {
            PlayerCarLook look = car.GetComponent<PlayerCarLook>();
            if (look == null) look = Capture(car);

            CarDamage dmg = car.GetComponent<CarDamage>();
            bool wrecked = dmg != null && dmg.Destroyed;

            Vector3 oldPos = car.transform.position;
            Quaternion oldRot = Quaternion.Euler(0f, car.transform.eulerAngles.y, 0f);
            Vector3 newPos = target.transform.position;
            Quaternion newRot = Quaternion.Euler(0f, target.transform.eulerAngles.y, 0f);
            ModelSpec oldSpec = look.Spec;
            ModelSpec newSpec = target.Spec;

            // The car being taken leaves the world (traffic cars go back to the pool and drive on elsewhere)
            TrafficCar tc = target.GetComponent<TrafficCar>();
            if (tc != null) Carjack.DriverFlees(newPos, newRot);
            if (tc != null && TrafficManager.Instance != null) TrafficManager.Instance.Recycle(tc);
            else Object.Destroy(target.gameObject);

            // The built-in car body is copied as it stands now (before it changes look and moves away)
            GameObject snapshot = !wrecked && oldSpec == null ? SnapshotBody(car, look) : null;

            Wear(car, look, newSpec);
            if (dmg != null) dmg.Restore();
            car.ResetCar(newPos + Vector3.up * 0.08f, newRot);
            Physics.SyncTransforms();

            // ...and the player's previous car stays behind, parked where it stood (a burnt-out wreck just goes).
            // Placed only after the player car has left that spot, so the two never overlap.
            if (snapshot != null) snapshot.SetActive(true);
            else if (!wrecked && oldSpec != null) CityDresser.ParkedCarOf(oldSpec, null, oldPos, oldRot);
        }

        /// <summary>The model the player car wears now (null = its own built-in body).</summary>
        public static ModelSpec CurrentSpec(CarController car)
        {
            PlayerCarLook look = car != null ? car.GetComponent<PlayerCarLook>() : null;
            return look != null ? look.Spec : null;
        }

        /// <summary>Changes the player car's look in place (bought at the car dealer, restored from a save).</summary>
        public static void WearSpec(CarController car, ModelSpec spec)
        {
            if (car == null) return;
            PlayerCarLook look = car.GetComponent<PlayerCarLook>();
            if (look == null) look = Capture(car);
            Wear(car, look, spec);
        }

        /// <summary>The renderers that show the car right now (worn model or built-in body).</summary>
        public static Renderer[] VisibleRenderers(CarController car)
        {
            PlayerCarLook look = car.GetComponent<PlayerCarLook>();
            if (look != null && look.Visual != null) return look.Visual.GetComponentsInChildren<Renderer>(true);
            var l = new List<Renderer>();
            foreach (Renderer r in car.GetComponentsInChildren<Renderer>(true))
                if (r.enabled && !(r is ParticleSystemRenderer)) l.Add(r);
            return l.ToArray();
        }

        static PlayerCarLook Capture(CarController car)
        {
            PlayerCarLook look = car.gameObject.AddComponent<PlayerCarLook>();
            look.Procedural = new List<Renderer>();
            foreach (Renderer r in car.GetComponentsInChildren<Renderer>(true))
                if (!(r is ParticleSystemRenderer) && r.enabled) look.Procedural.Add(r);
            BoxCollider[] boxes = BodyBoxes(car);
            look.ColSize = new Vector3[boxes.Length];
            look.ColCenter = new Vector3[boxes.Length];
            for (int i = 0; i < boxes.Length; i++) { look.ColSize[i] = boxes[i].size; look.ColCenter[i] = boxes[i].center; }
            return look;
        }

        static BoxCollider[] BodyBoxes(CarController car)
        {
            Transform cols = car.transform.Find("Colliders");
            return cols != null ? cols.GetComponents<BoxCollider>() : new BoxCollider[0];
        }

        static void Wear(CarController car, PlayerCarLook look, ModelSpec spec)
        {
            if (look.Visual != null) Object.Destroy(look.Visual);
            look.Visual = null;
            look.Spec = spec;
            BoxCollider[] boxes = BodyBoxes(car);

            if (spec == null)
            {
                foreach (Renderer r in look.Procedural) if (r != null) r.enabled = true;
                for (int i = 0; i < boxes.Length && i < look.ColSize.Length; i++) { boxes[i].size = look.ColSize[i]; boxes[i].center = look.ColCenter[i]; }
                return;
            }

            GameObject vis = RealisticAssets.Spawn(spec, car.transform, Vector3.zero, Quaternion.identity);
            if (vis == null) { Wear(car, look, null); return; }
            vis.transform.localPosition = Vector3.zero;
            vis.transform.localRotation = Quaternion.identity;
            vis.name = "WornModel";
            LODGroup lod = vis.GetComponent<LODGroup>();
            if (lod != null) Object.Destroy(lod);
            Layers.SetLayerRecursive(vis, Layers.PlayerCar);
            foreach (Renderer r in look.Procedural) if (r != null) r.enabled = false;
            look.Visual = vis;

            // Body colliders follow the new shape (wheels/suspension stay the same)
            Bounds b;
            if (RealisticAssets.TryGetBounds(spec, out b) && boxes.Length >= 2)
            {
                float w = b.size.x * 0.94f, l = b.size.z * 0.95f;
                boxes[0].size = new Vector3(w, 0.5f, l);
                boxes[0].center = new Vector3(0f, 0.68f, 0f);
                float cabinH = Mathf.Clamp(b.size.y - 0.95f, 0.3f, 1.4f);
                boxes[1].size = new Vector3(w * 0.88f, cabinH, l * 0.5f);
                boxes[1].center = new Vector3(0f, 0.93f + cabinH * 0.5f, -0.2f);
            }
        }

        /// <summary>
        /// A parked copy of the player's own car exactly as it looks (its meshes and materials where they are now),
        /// with the car's body boxes as colliders. Returned inactive.
        /// </summary>
        static GameObject SnapshotBody(CarController car, PlayerCarLook look)
        {
            Transform src = car.transform;
            var go = new GameObject("ParkedPlayerCar");
            go.SetActive(false);
            go.transform.SetPositionAndRotation(src.position, Quaternion.Euler(0f, src.eulerAngles.y, 0f));
            Matrix4x4 toLocal = go.transform.worldToLocalMatrix;
            foreach (Renderer r in look.Procedural)
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                Mesh mesh = null;
                if (r is MeshRenderer)
                {
                    MeshFilter mf = r.GetComponent<MeshFilter>();
                    if (mf != null) mesh = mf.sharedMesh;
                }
                else if (r is SkinnedMeshRenderer smr)
                {
                    mesh = new Mesh();
                    smr.BakeMesh(mesh, true);
                }
                if (mesh == null) continue;
                var part = new GameObject(r.name);
                part.transform.SetParent(go.transform, false);
                Matrix4x4 m = toLocal * r.transform.localToWorldMatrix;
                part.transform.localPosition = m.GetColumn(3);
                part.transform.localRotation = m.rotation;
                part.transform.localScale = m.lossyScale;
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = part.AddComponent<MeshRenderer>();
                mr.sharedMaterials = r.sharedMaterials;
                mr.shadowCastingMode = r.shadowCastingMode;
            }
            Layers.SetLayerRecursive(go, Layers.Default);
            for (int i = 0; i < look.ColSize.Length; i++)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = look.ColCenter[i];
                box.size = look.ColSize[i];
            }
            // the wheels: the body boxes start above them, so the copy would otherwise sink to its sills
            var wheels = go.AddComponent<BoxCollider>();
            wheels.center = new Vector3(0f, 0.26f, 0.03f);
            wheels.size = new Vector3(1.7f, 0.48f, 3.2f);
            if (look.ColSize.Length == 0)
            {
                var box = go.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.75f, 0f);
                box.size = new Vector3(1.8f, 1.1f, 4.3f);
            }
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 1350f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.centerOfMass = new Vector3(0f, 0.45f, 0f);
            Compat.SetDamping(rb, 0.3f, 0.8f);
            go.AddComponent<CarDamage>().SetMaxHealth(120f);
            var vl = go.AddComponent<VehicleLook>();
            vl.Spec = null;
            vl.Length = 4.5f;
            return go;
        }
    }
}
