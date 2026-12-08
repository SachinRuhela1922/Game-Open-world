using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Animates intersection traffic signals (Red -> Green -> Yellow) by swapping emissive lens materials.
    /// </summary>
    public class TrafficSignal : MonoBehaviour
    {
        public Renderer[] nsRed, nsYellow, nsGreen;
        public Renderer[] ewRed, ewYellow, ewGreen;
        public Material redOn, yellowOn, greenOn, lensOff;
        public float cycleOffset;
        /// <summary>Intersection centre (x, z).</summary>
        public Vector2 Pos;

        public static readonly System.Collections.Generic.List<TrafficSignal> All = new System.Collections.Generic.List<TrafficSignal>();

        int lastPhase = -1;

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        /// <summary>0 = green, 1 = yellow, 2 = red for traffic moving along the north-south (or east-west) axis.</summary>
        public int LightFor(bool northSouth)
        {
            float t = (Time.time + cycleOffset) % 16f;
            int phase = t < 6.5f ? 0 : (t < 8f ? 1 : (t < 14.5f ? 2 : 3));
            if (northSouth) return phase == 0 ? 0 : (phase == 1 ? 1 : 2);
            return phase == 2 ? 0 : (phase == 3 ? 1 : 2);
        }

        /// <summary>Speed limit for a car at pos heading fwd because of the lights ahead (float.MaxValue if none).</summary>
        public static float StopLimit(Vector3 pos, Vector3 fwd, float cruise)
        {
            float limit = float.MaxValue;
            Vector2 f = new Vector2(fwd.x, fwd.z);
            if (f.sqrMagnitude < 1e-4f) return limit;
            f.Normalize();
            bool ns = Mathf.Abs(f.y) > Mathf.Abs(f.x);
            for (int i = 0; i < All.Count; i++)
            {
                Vector2 to = All[i].Pos - new Vector2(pos.x, pos.z);
                float along = Vector2.Dot(to, f);
                if (along < 14f || along > 60f) continue;
                float side = Mathf.Abs(to.x * f.y - to.y * f.x);
                if (side > 11f) continue;
                int light = All[i].LightFor(ns);
                if (light == 0) continue;
                float toLine = along - 17.5f;
                if (light == 1 && toLine < 6f) continue;   // too close to stop on yellow: go through
                float v = toLine <= 0.5f ? 0f : cruise * Mathf.Clamp01(toLine / 28f);
                if (v < limit) limit = v;
            }
            return limit;
        }

        void Update()
        {
            // 16 s full cycle: 0..6.5 NS Green, 6.5..8 NS Yellow, 8..14.5 EW Green, 14.5..16 EW Yellow
            float t = (Time.time + cycleOffset) % 16f;
            int phase = t < 6.5f ? 0 : (t < 8f ? 1 : (t < 14.5f ? 2 : 3));
            if (phase == lastPhase) return;
            lastPhase = phase;

            SetGroup(nsGreen, phase == 0 ? greenOn : lensOff);
            SetGroup(nsYellow, phase == 1 ? yellowOn : lensOff);
            SetGroup(nsRed, (phase == 2 || phase == 3) ? redOn : lensOff);

            SetGroup(ewGreen, phase == 2 ? greenOn : lensOff);
            SetGroup(ewYellow, phase == 3 ? yellowOn : lensOff);
            SetGroup(ewRed, (phase == 0 || phase == 1) ? redOn : lensOff);
        }

        static void SetGroup(Renderer[] list, Material mat)
        {
            if (list == null || mat == null) return;
            for (int i = 0; i < list.Length; i++)
                if (list[i] != null) list[i].sharedMaterial = mat;
        }
    }
}
