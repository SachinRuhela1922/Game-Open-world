using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>How a model is sized: its height, its length (longest flat side), or a fixed scale on its raw units.</summary>
    public enum Fit { Height, Length, Scale }

    /// <summary>One realistic model from Resources/Realistic: where it is, how big it should be, and how to turn it upright / forward.</summary>
    public class ModelSpec
    {
        public string Path;
        public Fit Fit = Fit.Height;
        public float Target = 1f;
        /// <summary>Degrees around Y applied before measuring (to make the model's front face +Z).</summary>
        public float Yaw;
        /// <summary>Degrees around X applied before measuring (to stand Z-up models upright).</summary>
        public float Pitch;
        /// <summary>Keep only the sub-objects whose names start with one of these (pieces of a pack).</summary>
        public string[] Parts;
        /// <summary>Renderers whose names contain one of these are removed (ground planes, shadow cards).</summary>
        public string[] Hide;
        /// <summary>Cull the model when it covers less than this part of the screen height.</summary>
        public float Cull = 0.01f;

        public ModelSpec(string path, Fit fit, float target, float yaw = 0f, float pitch = 0f)
        {
            Path = path; Fit = fit; Target = target; Yaw = yaw; Pitch = pitch;
        }

        public string Key
        {
            get { return Path + "|" + (Parts != null ? string.Join(",", Parts) : "") + "|" + Fit + Target + "|" + Yaw + "|" + Pitch; }
        }
    }

    /// <summary>
    /// Loads the realistic GLB / glTF models from Resources/Realistic and turns each into a clean,
    /// ready-to-place template: stood upright, front facing +Z, scaled to real-world size, bottom-centre
    /// on its pivot, with simple box colliders and a distance cull. Placed copies share meshes and materials.
    /// </summary>
    public static class RealisticAssets
    {
        public const string Root = "Realistic/";
        static readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Bounds> templateBounds = new Dictionary<string, Bounds>();
        static Transform templateRoot;

        /// <summary>True when the model file is present (imported) in Resources.</summary>
        public static bool Exists(ModelSpec spec)
        {
            return spec != null && ModelLoader.Load(Root + spec.Path) != null;
        }

        /// <summary>Size of the normalised template (bottom centre at the origin).</summary>
        public static bool TryGetBounds(ModelSpec spec, out Bounds b)
        {
            b = default(Bounds);
            if (Template(spec) == null) return false;
            return templateBounds.TryGetValue(spec.Key, out b);
        }

        public static GameObject Template(ModelSpec spec)
        {
            if (spec == null) return null;
            GameObject t;
            if (templates.TryGetValue(spec.Key, out t) && t != null) return t;

            GameObject prefab = ModelLoader.Load(Root + spec.Path);
            if (prefab == null)
            {
                Debug.LogWarning("[Open World Driver] Realistic model missing: " + spec.Path);
                templates[spec.Key] = null;
                return null;
            }
            if (templateRoot == null)
            {
                var tr = new GameObject("RealisticTemplates");
                tr.SetActive(false);
                templateRoot = tr.transform;
            }

            // Build active at the origin so renderer bounds are valid, then park it under the inactive root
            var root = new GameObject(prefab.name);
            var holder = new GameObject("Model").transform;
            holder.SetParent(root.transform, false);
            holder.localRotation = Quaternion.Euler(spec.Pitch, spec.Yaw, 0f);
            GameObject model = Object.Instantiate(prefab, holder, false);
            model.name = prefab.name;
            Clean(model);
            if (spec.Parts != null) KeepParts(model.transform, spec.Parts);
            if (spec.Hide != null)
                foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                    foreach (string h in spec.Hide)
                        if (r.name.ToLowerInvariant().Contains(h)) { Object.DestroyImmediate(r.gameObject); break; }

            Physics.SyncTransforms();
            Bounds b;
            if (!Measure(root, out b))
            {
                Object.Destroy(root);
                templates[spec.Key] = null;
                return null;
            }

            float s;
            switch (spec.Fit)
            {
                case Fit.Length: s = spec.Target / Mathf.Max(0.001f, Mathf.Max(b.size.x, b.size.z)); break;
                case Fit.Scale: s = spec.Target; break;
                default: s = spec.Target / Mathf.Max(0.001f, b.size.y); break;
            }
            holder.localScale = Vector3.one * s;
            holder.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);
            Bounds nb = new Bounds(new Vector3(0f, b.size.y * s * 0.5f, 0f), b.size * s);

            // Small things stop being drawn a short distance away (benches ~45 m, cars ~90 m, lamps ~140 m),
            // and only buildings and vehicles cast shadows: the two biggest costs on integrated graphics.
            float maxDim = Mathf.Max(nb.size.x, Mathf.Max(nb.size.y, nb.size.z));
            bool vehicle = spec.Path.StartsWith("Vehicles/");
            float far = maxDim <= 3f ? 45f : (maxDim <= 6f ? (vehicle ? 90f : 70f) : (maxDim <= 12f ? 140f : 0f));
            float cull = spec.Cull;
            if (far > 0f) cull = Mathf.Max(cull, maxDim / (2f * far * 0.577f));
            bool castShadow = vehicle ? maxDim > 1.5f : maxDim > 12f;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                r.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = false;
                foreach (Material m in r.sharedMaterials)
                    if (m != null && !m.enableInstancing && m.shader != null && m.shader.isSupported) m.enableInstancing = true;
            }

            if (cull > 0f)
            {
                var lod = root.AddComponent<LODGroup>();
                lod.SetLODs(new[] { new LOD(Mathf.Min(cull, 0.5f), root.GetComponentsInChildren<Renderer>(true)) });
                lod.RecalculateBounds();
            }

            root.transform.SetParent(templateRoot, false);
            templates[spec.Key] = root;
            templateBounds[spec.Key] = nb;
            return root;
        }

        /// <summary>A copy of the template at a world pose (null if the model is missing).</summary>
        public static GameObject Spawn(ModelSpec spec, Transform parent, Vector3 pos, Quaternion rot, float extraScale = 1f)
        {
            GameObject t = Template(spec);
            if (t == null) return null;
            GameObject go = Object.Instantiate(t, pos, rot, parent);
            go.name = t.name;
            if (Mathf.Abs(extraScale - 1f) > 0.001f) go.transform.localScale = Vector3.one * extraScale;
            go.SetActive(true);
            return go;
        }

        static void Clean(GameObject model)
        {
            foreach (Camera c in model.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c);
            foreach (AudioListener al in model.GetComponentsInChildren<AudioListener>(true)) Object.DestroyImmediate(al);
            foreach (Light l in model.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l);
            foreach (Collider col in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
            foreach (Rigidbody rb in model.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            foreach (Animator a in model.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            foreach (Animation a in model.GetComponentsInChildren<Animation>(true)) a.enabled = false;
        }

        /// <summary>Removes every renderer that does not belong to one of the named pieces.</summary>
        static void KeepParts(Transform model, string[] parts)
        {
            var keep = new HashSet<Transform>();
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                foreach (string p in parts)
                    if (t.name.StartsWith(p, System.StringComparison.OrdinalIgnoreCase))
                        foreach (Transform d in t.GetComponentsInChildren<Transform>(true)) keep.Add(d);
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                if (!keep.Contains(r.transform)) Object.DestroyImmediate(r);
        }

        public static bool Measure(GameObject go, out Bounds b)
        {
            b = default(Bounds);
            bool has = false;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                Bounds rb = r.bounds;
                if (rb.size.sqrMagnitude < 1e-10f) continue;
                if (!has) { b = rb; has = true; } else b.Encapsulate(rb);
            }
            return has;
        }

        // ------------------------------------------------------------------ Colliders

        /// <summary>One box around the whole object (vehicles, props).</summary>
        public static BoxCollider AddBoxCollider(GameObject go, Bounds local, float shrink = 0.92f)
        {
            var bc = go.AddComponent<BoxCollider>();
            bc.center = local.center;
            bc.size = new Vector3(local.size.x * shrink, local.size.y, local.size.z * shrink);
            return bc;
        }

        /// <summary>Axis-aligned boxes around each big piece (buildings): close enough to drive and walk against, and cheap.</summary>
        public static void AddPieceColliders(GameObject go, float minSize)
        {
            var colRoot = new GameObject("Colliders");
            colRoot.transform.SetParent(go.transform, false);
            Matrix4x4 toLocal = go.transform.worldToLocalMatrix;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                Bounds wb = r.bounds;
                if (wb.size.magnitude < minSize) continue;
                Vector3 c = toLocal.MultiplyPoint3x4(wb.center);
                Vector3 s = toLocal.MultiplyVector(wb.size);
                s = new Vector3(Mathf.Abs(s.x), Mathf.Abs(s.y), Mathf.Abs(s.z));
                var bc = colRoot.AddComponent<BoxCollider>();
                bc.center = c;
                bc.size = s * 0.97f;
            }
        }
    }

    /// <summary>
    /// A street prop that stands firm until a vehicle slams into it fast enough (or a blast hits it):
    /// then it breaks loose as a physics body and gets knocked away, and the car keeps most of its
    /// speed - like lamp posts, signs, bins and parked bikes in GTA.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class BreakableProp : MonoBehaviour
    {
        public float breakSpeed = 4f;
        public bool Broken { get; private set; }
        Rigidbody rb;
        static readonly List<BreakableProp> all = new List<BreakableProp>();

        public static BreakableProp Make(GameObject go, Bounds local, float mass, float breakSpeed = 4f)
        {
            RealisticAssets.AddBoxCollider(go, local, 0.8f);
            var rb = go.AddComponent<Rigidbody>();
            rb.mass = mass;
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
            Compat.SetDamping(rb, 0.15f, 0.4f);
            var bp = go.AddComponent<BreakableProp>();
            bp.breakSpeed = breakSpeed;
            return bp;
        }

        void Awake() { rb = GetComponent<Rigidbody>(); }
        void OnEnable() { all.Add(this); }
        void OnDisable() { all.Remove(this); }

        void OnCollisionEnter(Collision c)
        {
            if (Broken) return;
            Rigidbody other = c.rigidbody;
            if (other == null || other.isKinematic || other.mass < rb.mass * 1.5f) return;
            float speed = c.relativeVelocity.magnitude;
            if (speed < breakSpeed) return;

            // Push direction: the way the vehicle was going
            Vector3 dir = transform.position - other.position;
            dir.y = 0f;
            Vector3 fwd = other.transform.forward;
            fwd.y = 0f;
            fwd.Normalize();
            if (Vector3.Dot(fwd, dir) < 0f) fwd = -fwd;

            // Give back most of the speed the collision took from the vehicle
            float lost = c.impulse.magnitude / Mathf.Max(1f, other.mass);
            Compat.SetVelocity(other, Compat.GetVelocity(other) + fwd * lost * 0.8f);

            Break(fwd * speed * 0.9f + Vector3.up * speed * 0.25f, c.GetContact(0).point);
        }

        /// <summary>Breaks the prop loose with a velocity change applied at a point.</summary>
        public void Break(Vector3 velocity, Vector3 point)
        {
            if (Broken) return;
            Broken = true;
            rb.isKinematic = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.AddForceAtPosition(velocity * rb.mass, point, ForceMode.Impulse);
            rb.AddTorque(Random.insideUnitSphere * 2f, ForceMode.VelocityChange);
            LODGroup lod = GetComponent<LODGroup>();
            if (lod != null) lod.enabled = false;
        }

        /// <summary>Explosion: every unbroken prop in range is blown away from the blast.</summary>
        public static void BlastAll(Vector3 pos, float radius, float force)
        {
            for (int i = all.Count - 1; i >= 0; i--)
            {
                BreakableProp p = all[i];
                if (p == null || p.Broken) continue;
                Vector3 d = p.transform.position + Vector3.up - pos;
                float dist = d.magnitude;
                if (dist > radius) continue;
                float k = 1f - dist / radius;
                Vector3 dir = (d.normalized + Vector3.up * 0.6f).normalized;
                p.Break(dir * (6f + 16f * k) * Mathf.Clamp01(force / 900f + 0.3f), p.transform.position + Vector3.up * 0.8f);
            }
        }
    }
}
