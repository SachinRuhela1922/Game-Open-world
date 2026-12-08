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
        /// <summary>Accumulated look-drag from the touch look pad (consumed by the camera each frame).</summary>
        public static Vector2 TouchLook;
        static int camFrame = -1, resetFrame = -1, pauseFrame = -1, lightsFrame = -1;
        static int mapFrame = -1, gearUpFrame = -1, gearDownFrame = -1, transFrame = -1;
        static int enterExitFrame = -1, jumpFrame = -1;

        // ---------------- Weapons ----------------
        /// <summary>Set by PlayerWeapons while a gun is out (R then reloads instead of resetting).</summary>
        public static bool WeaponDrawn;
        public static bool TouchFire;
        static int reloadFrame = -1, nextWeaponFrame = -1, aimToggleFrame = -1;
        public static void TriggerReload() { reloadFrame = Time.frameCount; }
        public static void TriggerNextWeapon() { nextWeaponFrame = Time.frameCount; }
        public static void TriggerAimToggle() { aimToggleFrame = Time.frameCount; }

        public static bool FireHeld { get { return IsOnFoot && (TouchFire || MouseHeld(0)); } }
        public static bool AimHeld { get { return IsOnFoot && MouseHeld(1); } }
        public static bool AimTogglePressed { get { return aimToggleFrame == Time.frameCount; } }
        public static bool ReloadPressed { get { return reloadFrame == Time.frameCount || (WeaponDrawn && Down(KeyCode.R)); } }
        public static bool NextWeaponPressed { get { return nextWeaponFrame == Time.frameCount; } }
        /// <summary>1-5 select a weapon (pistol, rifle, shotgun, RPG, grenade), X holsters (0); -1 when nothing was pressed.</summary>
        public static int WeaponKeyPressed
        {
            get
            {
                if (Down(KeyCode.Alpha1)) return 1;
                if (Down(KeyCode.Alpha2)) return 2;
                if (Down(KeyCode.Alpha3)) return 3;
                if (Down(KeyCode.Alpha4)) return 4;
                if (Down(KeyCode.Alpha5)) return 5;
                if (Down(KeyCode.X)) return 0;
                return -1;
            }
        }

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

        /// <summary>A shop / phone menu is open: no walking, driving input or mouse look.</summary>
        public static bool MenuBlocked;

        public static float Vertical
        {
            get
            {
                if (ForcedVertical != 0f) return ForcedVertical;
                if (MenuBlocked) return 0f;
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
                if (MenuBlocked) return 0f;
                float h = TouchHorizontal;
                if (Held(KeyCode.D) || Held(KeyCode.RightArrow)) h += 1f;
                if (Held(KeyCode.A) || Held(KeyCode.LeftArrow)) h -= 1f;
                return Mathf.Clamp(h, -1f, 1f);
            }
        }

        public static bool Handbrake { get { return !IsOnFoot && (TouchHandbrake || Held(KeyCode.Space)); } }
        public static bool Horn { get { return TouchHorn || Held(KeyCode.H); } }
        public static bool JumpPressed { get { return IsOnFoot && !MenuBlocked && (jumpFrame == Time.frameCount || Down(KeyCode.Space)); } }
        public static bool SprintHeld { get { return IsOnFoot && (TouchSprint || Held(KeyCode.LeftShift)); } }
        public static bool EnterExitPressed { get { return enterExitFrame == Time.frameCount || (!MenuBlocked && Down(KeyCode.F)); } }
        /// <summary>On foot: go into / out of a walk-in building.</summary>
        public static bool HouseDoorPressed { get { return IsOnFoot && Down(KeyCode.E); } }
        /// <summary>On foot: lie down flat / get back up.</summary>
        public static bool PronePressed { get { return IsOnFoot && Down(KeyCode.Z); } }

        // ---------------- One-shot actions ----------------
        public static bool CameraPressed { get { return camFrame == Time.frameCount || Down(KeyCode.C); } }
        public static bool ResetPressed { get { return resetFrame == Time.frameCount || (!WeaponDrawn && Down(KeyCode.R)); } }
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
                if (m == null || MenuBlocked) return Vector2.zero;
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

        public static bool MouseDown(int button)
        {
            var m = Mouse.current;
            if (m == null) return false;
            return button == 0 ? m.leftButton.wasPressedThisFrame : (button == 1 ? m.rightButton.wasPressedThisFrame : m.middleButton.wasPressedThisFrame);
        }

        public static Vector2 MousePosition { get { return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero; } }

        public static bool MouseHeld(int button)
        {
            var m = Mouse.current;
            if (m == null) return false;
            return button == 0 ? m.leftButton.isPressed : (button == 1 ? m.rightButton.isPressed : m.middleButton.isPressed);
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
                case KeyCode.Alpha1: return Key.Digit1;
                case KeyCode.Alpha2: return Key.Digit2;
                case KeyCode.Alpha3: return Key.Digit3;
                case KeyCode.X: return Key.X;
                case KeyCode.Alpha4: return Key.Digit4;
                case KeyCode.Alpha5: return Key.Digit5;
                case KeyCode.N: return Key.N;
                case KeyCode.T: return Key.T;
                case KeyCode.B: return Key.B;
                case KeyCode.Z: return Key.Z;
                case KeyCode.Alpha6: return Key.Digit6;
                case KeyCode.Alpha7: return Key.Digit7;
                case KeyCode.Alpha8: return Key.Digit8;
                case KeyCode.Alpha9: return Key.Digit9;
                case KeyCode.Alpha0: return Key.Digit0;
                case KeyCode.F5: return Key.F5;
                case KeyCode.F9: return Key.F9;
                case KeyCode.J: return Key.J;
                case KeyCode.Backspace: return Key.Backspace;
                case KeyCode.Return: return Key.Enter;
                case KeyCode.Equals: return Key.Equals;
                case KeyCode.Minus: return Key.Minus;
                case KeyCode.KeypadPlus: return Key.NumpadPlus;
                case KeyCode.KeypadMinus: return Key.NumpadMinus;
                case KeyCode.PageUp: return Key.PageUp;
                case KeyCode.PageDown: return Key.PageDown;
                default: return Key.None;
            }
        }
#else
        public static Vector2 MouseDelta
        {
            get { return MenuBlocked ? Vector2.zero : new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")); }
        }

        public static float MouseScroll { get { return Input.mouseScrollDelta.y; } }

        public static bool MouseHeld(int button) { return Input.GetMouseButton(button); }
        public static bool MouseDown(int button) { return Input.GetMouseButtonDown(button); }
        public static Vector2 MousePosition { get { return Input.mousePosition; } }

        public static bool Held(KeyCode k) { return Input.GetKey(k); }
        public static bool Down(KeyCode k) { return Input.GetKeyDown(k); }
#endif
    }
}
