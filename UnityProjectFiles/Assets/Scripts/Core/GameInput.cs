#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
#define OWD_NEW_INPUT
#endif
using UnityEngine;
#if OWD_NEW_INPUT
using UnityEngine.InputSystem;
#endif

namespace OpenWorldDriver
{
    /// <summary>
    /// Central keyboard / mouse input. Works with the legacy Input Manager, the new Input System,
    /// or "Both" (Project Settings > Player > Active Input Handling) without code changes.
    /// </summary>
    public static class GameInput
    {
        // ---------------- Driving ----------------
        /// <summary>Used only by the automated smoke test (-owdSmokeTest). 0 = normal keyboard input.</summary>
        public static float ForcedVertical;

        // ---------------- Mobile Touch & Mode State ----------------
        public static bool IsOnFoot;
        public static float TouchVertical;
        public static float TouchHorizontal;
        public static bool TouchHandbrake;
        public static bool TouchHorn;
        public static bool TouchSprint;
        static int camFrame = -1, resetFrame = -1, pauseFrame = -1, lightsFrame = -1;
        static int mapFrame = -1, gearUpFrame = -1, gearDownFrame = -1, transFrame = -1;
        static int enterExitFrame = -1, jumpFrame = -1;

        public static void TriggerCamera() { camFrame = Time.frameCount; }
        public static void TriggerReset() { resetFrame = Time.frameCount; }
        public static void TriggerPause() { pauseFrame = Time.frameCount; }
        public static void TriggerHeadlights() { lightsFrame = Time.frameCount; }
        public static void TriggerMap() { mapFrame = Time.frameCount; }
        public static void TriggerGearUp() { gearUpFrame = Time.frameCount; }
        public static void TriggerGearDown() { gearDownFrame = Time.frameCount; }
        public static void TriggerToggleTransmission() { transFrame = Time.frameCount; }
        public static void TriggerEnterExit() { enterExitFrame = Time.frameCount; }
        public static void TriggerJump() { jumpFrame = Time.frameCount; }

        public static float Vertical
        {
            get
            {
                if (ForcedVertical != 0f) return ForcedVertical;
                float v = TouchVertical;
                if (Held(KeyCode.W) || Held(KeyCode.UpArrow)) v += 1f;
                if (Held(KeyCode.S) || Held(KeyCode.DownArrow)) v -= 1f;
                return Mathf.Clamp(v, -1f, 1f);
            }
        }

        public static float Horizontal
        {
            get
            {
                float h = TouchHorizontal;
                if (Held(KeyCode.D) || Held(KeyCode.RightArrow)) h += 1f;
                if (Held(KeyCode.A) || Held(KeyCode.LeftArrow)) h -= 1f;
                return Mathf.Clamp(h, -1f, 1f);
            }
        }

        public static bool Handbrake { get { return !IsOnFoot && (TouchHandbrake || Held(KeyCode.Space)); } }
        public static bool Horn { get { return TouchHorn || Held(KeyCode.H); } }
        public static bool JumpPressed { get { return IsOnFoot && (jumpFrame == Time.frameCount || Down(KeyCode.Space)); } }
        public static bool SprintHeld { get { return IsOnFoot && (TouchSprint || Held(KeyCode.LeftShift)); } }
        public static bool EnterExitPressed { get { return enterExitFrame == Time.frameCount || Down(KeyCode.F); } }

        // ---------------- One-shot actions ----------------
        public static bool CameraPressed { get { return camFrame == Time.frameCount || Down(KeyCode.C); } }
        public static bool ResetPressed { get { return resetFrame == Time.frameCount || Down(KeyCode.R); } }
        public static bool PausePressed { get { return pauseFrame == Time.frameCount || Down(KeyCode.Escape); } }
        public static bool HeadlightsPressed { get { return lightsFrame == Time.frameCount || Down(KeyCode.L); } }
        public static bool MapPressed { get { return mapFrame == Time.frameCount || Down(KeyCode.M); } }
        public static bool HelpPressed { get { return Down(KeyCode.F1); } }
        public static bool GearUpPressed { get { return gearUpFrame == Time.frameCount || Down(KeyCode.E) || Down(KeyCode.RightShift); } }
        public static bool GearDownPressed { get { return gearDownFrame == Time.frameCount || Down(KeyCode.Q) || Down(KeyCode.LeftControl); } }
        public static bool ToggleTransmissionPressed { get { return transFrame == Time.frameCount || Down(KeyCode.G); } }

        // ---------------- Mouse ----------------
#if OWD_NEW_INPUT
        public static Vector2 MouseDelta
        {
            get
            {
                var m = Mouse.current;
                if (m == null) return Vector2.zero;
                return m.delta.ReadValue() * 0.1f;
            }
        }

        public static float MouseScroll
        {
            get
            {
                var m = Mouse.current;
                if (m == null) return 0f;
                return m.scroll.ReadValue().y / 120f;
            }
        }

        public static bool Held(KeyCode k)
        {
            var kb = Keyboard.current;
            Key key = Map(k);
            if (kb == null || key == Key.None) return false;
            return kb[key].isPressed;
        }

        public static bool Down(KeyCode k)
        {
            var kb = Keyboard.current;
            Key key = Map(k);
            if (kb == null || key == Key.None) return false;
            return kb[key].wasPressedThisFrame;
        }

        static Key Map(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.W: return Key.W;
                case KeyCode.A: return Key.A;
                case KeyCode.S: return Key.S;
                case KeyCode.D: return Key.D;
                case KeyCode.UpArrow: return Key.UpArrow;
                case KeyCode.DownArrow: return Key.DownArrow;
                case KeyCode.LeftArrow: return Key.LeftArrow;
                case KeyCode.RightArrow: return Key.RightArrow;
                case KeyCode.Space: return Key.Space;
                case KeyCode.C: return Key.C;
                case KeyCode.F: return Key.F;
                case KeyCode.R: return Key.R;
                case KeyCode.H: return Key.H;
                case KeyCode.L: return Key.L;
                case KeyCode.M: return Key.M;
                case KeyCode.Escape: return Key.Escape;
                case KeyCode.F1: return Key.F1;
                case KeyCode.E: return Key.E;
                case KeyCode.Q: return Key.Q;
                case KeyCode.G: return Key.G;
                case KeyCode.LeftShift: return Key.LeftShift;
                case KeyCode.RightShift: return Key.RightShift;
                case KeyCode.LeftControl: return Key.LeftCtrl;
                default: return Key.None;
            }
        }
#else
        public static Vector2 MouseDelta
        {
            get { return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")); }
        }

        public static float MouseScroll { get { return Input.mouseScrollDelta.y; } }

        public static bool Held(KeyCode k) { return Input.GetKey(k); }
        public static bool Down(KeyCode k) { return Input.GetKeyDown(k); }
#endif
    }
}
