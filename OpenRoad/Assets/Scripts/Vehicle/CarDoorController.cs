using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Animates the car's hinged driver door (pivot + seat/exit anchor points) for character boarding.
    /// The door eases open like a real hinged door (fast start, soft stop at the check strap) and
    /// swings shut with a little acceleration, with a latch click on opening and a thud on closing.
    /// </summary>
    public class CarDoorController : MonoBehaviour
    {
        public Transform doorPivot;
        public Transform seatPoint;
        public Transform standPoint;
        public float openAngle = 64f;
        public float openTime = 0.85f;
        public float closeTime = 0.55f;

        float progress;      // 0 closed .. 1 fully open
        bool wantOpen;
        AudioSource audioSrc;

        public bool IsOpen { get { return wantOpen; } }
        public float OpenAmount { get { return progress; } }
        public bool IsDoorMostlyOpen { get { return progress >= 0.9f; } }
        public bool IsDoorClosed { get { return progress <= 0.001f; } }

        public void SetDoorOpen(bool open)
        {
            if (open && !wantOpen && progress < 0.05f) PlaySound(ProceduralAudio.DoorOpen(), 0.75f);
            wantOpen = open;
        }

        /// <summary>Instantly sets the door angle (used by setup / pose checks).</summary>
        public void SetOpenImmediate(float amount)
        {
            progress = Mathf.Clamp01(amount);
            wantOpen = progress > 0.5f;
            Apply();
        }

        void PlaySound(AudioClip clip, float volume)
        {
            if (clip == null) return;
            if (audioSrc == null)
            {
                audioSrc = gameObject.AddComponent<AudioSource>();
                audioSrc.playOnAwake = false;
                audioSrc.spatialBlend = 1f;
                audioSrc.minDistance = 2f;
                audioSrc.maxDistance = 40f;
            }
            audioSrc.PlayOneShot(clip, volume * GameSettings.MasterVolume / 100f);
        }

        void Update()
        {
            float target = wantOpen ? 1f : 0f;
            if (Mathf.Approximately(progress, target)) return;
            float before = progress;
            progress = Mathf.MoveTowards(progress, target, Time.deltaTime / (wantOpen ? openTime : closeTime));
            if (!wantOpen && before > 0f && progress <= 0f) PlaySound(ProceduralAudio.DoorClose(), 1f);
            Apply();
        }

        void Apply()
        {
            if (doorPivot == null) return;
            // angle = 1-(1-p)^2: opening starts with a quick pull and stops softly at the check strap;
            // closing starts slowly and accelerates into the latch (same curve, so reversing is seamless).
            float eased = progress * (2f - progress);
            doorPivot.localRotation = Quaternion.Euler(0f, openAngle * eased, 0f);
        }
    }
}
