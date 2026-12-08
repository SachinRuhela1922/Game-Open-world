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

        int lastPhase = -1;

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
