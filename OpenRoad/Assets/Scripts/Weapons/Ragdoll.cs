using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Turns a posed humanoid skeleton into a physics ragdoll at the moment of death (same layout and
    /// joint limits as Unity's Ragdoll Builder: pelvis, spine, head, upper/lower arms and legs).
    /// Works for any of the character GLBs because it only needs the 13 humanoid bones the NPC rig
    /// already found, and sizes every collider from the real bone lengths.
    /// </summary>
    public static class Ragdoll
    {
        public class Result
        {
            public readonly List<Rigidbody> bodies = new List<Rigidbody>();
            public Rigidbody pelvis;
        }

        /// <param name="b">hips, spine, head, lArm, rArm, lFore, rFore, lUpLeg, rUpLeg, lLeg, rLeg, lFoot, rFoot</param>
        public static Result Build(Transform character, Transform[] b, float height)
        {
            if (b == null || b.Length < 13 || b[0] == null || b[7] == null || b[8] == null || b[9] == null || b[10] == null) return null;
            float hs = height / 1.75f;
            Vector3 up = character.up, right = character.right, fwd = character.forward;
            var res = new Result();

            Transform hips = b[0], spine = b[1], head = b[2];
            if (spine == hips) spine = null;

            // Pelvis: from the hips down a little and up toward the spine
            Vector3 hipW = hips.position;
            float pelvisTop = spine != null ? Vector3.Distance(spine.position, hipW) * 0.6f : 0.12f * hs;
            Rigidbody pelvis = Body(hips, 12f, res);
            Capsule(hips, hipW - up * 0.08f * hs, hipW + up * Mathf.Max(0.08f * hs, pelvisTop), 0.14f * hs);
            res.pelvis = pelvis;

            Rigidbody chest = pelvis;
            if (spine != null)
            {
                chest = Body(spine, 14f, res);
                Vector3 top = head != null ? head.position - up * 0.06f * hs : spine.position + up * 0.3f * hs;
                Capsule(spine, spine.position - up * 0.03f * hs, top, 0.135f * hs);
                Joint(spine, pelvis, right, fwd, -20f, 20f, 10f);
            }
            if (head != null && head != spine)
            {
                Body(head, 4.5f, res);
                var sc = head.gameObject.AddComponent<SphereCollider>();
                float s = Scale(head);
                sc.radius = 0.105f * hs / s;
                sc.center = head.InverseTransformPoint(head.position + up * 0.08f * hs);
                Joint(head, chest, right, fwd, -40f, 25f, 25f);
            }

            Limb(b[7], b[9], pelvis, 7.5f, 0.075f * hs, right, fwd, -20f, 70f, 30f, res);          // left thigh
            Limb(b[8], b[10], pelvis, 7.5f, 0.075f * hs, right, fwd, -20f, 70f, 30f, res);         // right thigh
            Limb(b[9], b[11], Rb(b[7]), 4f, 0.055f * hs, right, fwd, -80f, 0f, 0f, res);          // left shin
            Limb(b[10], b[12], Rb(b[8]), 4f, 0.055f * hs, right, fwd, -80f, 0f, 0f, res);         // right shin
            if (b[3] != null && b[5] != null)
            {
                Limb(b[3], b[5], chest, 2.5f, 0.05f * hs, up, fwd, -70f, 10f, 50f, res);           // left upper arm
                Limb(b[5], Hand(b[5]), Rb(b[3]), 1.6f, 0.042f * hs, fwd, up, -90f, 0f, 0f, res);   // left forearm
            }
            if (b[4] != null && b[6] != null)
            {
                Limb(b[4], b[6], chest, 2.5f, 0.05f * hs, -up, fwd, -70f, 10f, 50f, res);
                Limb(b[6], Hand(b[6]), Rb(b[4]), 1.6f, 0.042f * hs, -fwd, up, -90f, 0f, 0f, res);
            }

            foreach (Rigidbody rb in res.bodies)
            {
                rb.gameObject.layer = Layers.Ragdoll;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                Compat.SetDamping(rb, 0.05f, 0.4f);
                rb.maxDepenetrationVelocity = 3f;
                rb.solverIterations = 10;
            }
            return res;
        }

        static Rigidbody Rb(Transform t) { return t != null ? t.GetComponent<Rigidbody>() : null; }

        static float Scale(Transform t)
        {
            Vector3 s = t.lossyScale;
            return Mathf.Max(1e-5f, (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f);
        }

        static Rigidbody Body(Transform t, float mass, Result res)
        {
            var rb = t.gameObject.GetComponent<Rigidbody>();
            if (rb == null) rb = t.gameObject.AddComponent<Rigidbody>();
            rb.mass = mass;
            res.bodies.Add(rb);
            return rb;
        }

        /// <summary>Capsule on bone t between two world points.</summary>
        static void Capsule(Transform t, Vector3 a, Vector3 b, float radius)
        {
            var c = t.gameObject.AddComponent<CapsuleCollider>();
            Vector3 la = t.InverseTransformPoint(a), lb = t.InverseTransformPoint(b);
            Vector3 d = lb - la;
            int axis = 0;
            if (Mathf.Abs(d.y) > Mathf.Abs(d[axis])) axis = 1;
            if (Mathf.Abs(d.z) > Mathf.Abs(d[axis])) axis = 2;
            float s = Scale(t);
            c.direction = axis;
            c.center = (la + lb) * 0.5f;
            c.radius = radius / s;
            c.height = d.magnitude + c.radius * 2f;
        }

        static void Limb(Transform bone, Transform end, Rigidbody parent, float mass, float radius,
            Vector3 twistAxis, Vector3 swingAxis, float lowTwist, float highTwist, float swing, Result res)
        {
            if (bone == null || parent == null) return;
            Body(bone, mass, res);
            Vector3 endW = end != null ? end.position : bone.position + (bone.position - bone.parent.position).normalized * 0.25f;
            Capsule(bone, bone.position, endW, radius);
            Joint(bone, parent, twistAxis, swingAxis, lowTwist, highTwist, swing);
        }

        static void Joint(Transform bone, Rigidbody parent, Vector3 twistAxis, Vector3 swingAxis, float low, float high, float swing)
        {
            var j = bone.gameObject.AddComponent<CharacterJoint>();
            j.connectedBody = parent;
            j.axis = SnapAxis(bone.InverseTransformDirection(twistAxis));
            j.swingAxis = SnapAxis(bone.InverseTransformDirection(swingAxis));
            j.anchor = Vector3.zero;
            j.enablePreprocessing = false;
            j.enableProjection = true;
            var l = new SoftJointLimit();
            l.limit = low; j.lowTwistLimit = l;
            l.limit = high; j.highTwistLimit = l;
            l.limit = swing; j.swing1Limit = l;
            l.limit = 0f; j.swing2Limit = l;
        }

        static Vector3 SnapAxis(Vector3 v)
        {
            Vector3 a = new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));
            if (a.x >= a.y && a.x >= a.z) return new Vector3(Mathf.Sign(v.x), 0f, 0f);
            if (a.y >= a.z) return new Vector3(0f, Mathf.Sign(v.y), 0f);
            return new Vector3(0f, 0f, Mathf.Sign(v.z));
        }

        /// <summary>The hand bone under a forearm (by name, else the first child).</summary>
        public static Transform Hand(Transform forearm)
        {
            if (forearm == null) return null;
            foreach (Transform c in forearm)
            {
                string n = c.name.ToLowerInvariant();
                if (n.Contains("hand") || n.Contains("wrist")) return c;
            }
            return forearm.childCount > 0 ? forearm.GetChild(0) : null;
        }
    }

    /// <summary>
    /// A dead NPC: lets the ragdoll settle, then freezes it (saves CPU), bleeds a pool, and removes
    /// the body after a while (oldest first when there are too many).
    /// </summary>
    public class Corpse : MonoBehaviour
    {
        static readonly List<Corpse> all = new List<Corpse>();
        public Ragdoll.Result rag;
        float age;
        bool frozen, pooled, thudPlayed;

        static int MaxCorpses { get { return Application.isMobilePlatform ? 5 : 12; } }
        static float Lifetime { get { return Application.isMobilePlatform ? 40f : 90f; } }

        void Start()
        {
            all.Add(this);
            while (all.Count > MaxCorpses)
            {
                Corpse old = all[0];
                all.RemoveAt(0);
                if (old != null) Destroy(old.gameObject);
            }
        }

        void OnDestroy() { all.Remove(this); }

        void Update()
        {
            age += Time.deltaTime;
            Vector3 p = rag != null && rag.pelvis != null ? rag.pelvis.position : transform.position;
            if (!thudPlayed && age > 0.45f)
            {
                thudPlayed = true;
                WeaponAudio.PlayAt(WeaponAudio.BodyFall(), p, 0.8f, 1f, Random.Range(0.9f, 1.1f), 3f);
            }
            if (!pooled && age > 1.6f)
            {
                pooled = true;
                CombatFX.BloodPool(p, Random.Range(1.1f, 1.7f));
            }
            if (!frozen && rag != null && (age > 7f || (age > 2.5f && AllSleeping())))
            {
                frozen = true;
                foreach (Rigidbody rb in rag.bodies)
                    if (rb != null) { rb.isKinematic = true; rb.interpolation = RigidbodyInterpolation.None; }
            }
            if (age > Lifetime) Destroy(gameObject);
        }

        bool AllSleeping()
        {
            foreach (Rigidbody rb in rag.bodies)
                if (rb != null && Compat.GetVelocity(rb).sqrMagnitude > 0.04f) return false;
            return true;
        }

        /// <summary>Wakes a frozen body when it gets shot again.</summary>
        public void Wake()
        {
            if (!frozen || rag == null) return;
            frozen = false;
            age = Mathf.Min(age, 3f);
            foreach (Rigidbody rb in rag.bodies)
                if (rb != null) { rb.isKinematic = false; rb.interpolation = RigidbodyInterpolation.Interpolate; }
        }
    }
}
