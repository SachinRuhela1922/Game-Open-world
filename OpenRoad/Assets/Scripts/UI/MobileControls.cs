using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// On-screen multi-touch controls for Android / iOS, feeding GameInput:
    ///  Driving - a steering wheel you turn with your thumb (springs back to centre), GAS / BRAKE pedals
    ///            with a smooth ramp, DRIFT (handbrake), gear buttons.
    ///  On foot - analogue joystick, RUN, JUMP.
    ///  Always  - drag the empty right side of the screen to look around; ENTER/EXIT; top bar.
    /// </summary>
    public class MobileControls : MonoBehaviour
    {
        public static bool Active { get; private set; }

        Canvas canvas;
        GameObject carControlsRoot;
        GameObject footControlsRoot;
        Text enterExitLabel;
        SteeringWheel wheel;
        Joystick stick;
        bool gasHeld, brakeHeld;
        float gas, brake;

        public static MobileControls Create()
        {
            var go = new GameObject("MobileControls");
            return go.AddComponent<MobileControls>();
        }

        void Start()
        {
            Active = true;
            UIFactory.EnsureEventSystem();
            canvas = UIFactory.CreateCanvas("MobileControlsCanvas", 15);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;

            Color btnDark = new Color(0.08f, 0.10f, 0.14f, 0.6f);
            Color btnGas = new Color(0.12f, 0.55f, 0.22f, 0.75f);
            Color btnBrake = new Color(0.68f, 0.14f, 0.14f, 0.75f);
            Color btnDrift = new Color(0.85f, 0.52f, 0.10f, 0.75f);
            Color btnAction = new Color(0.16f, 0.42f, 0.78f, 0.82f);

            // Look area: right 55% of the screen, behind every button
            RectTransform look = UIFactory.CreateRect(root, "LookArea", new Vector2(0.45f, 0f), new Vector2(1f, 0.85f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var lookImg = look.gameObject.AddComponent<Image>();
            lookImg.color = new Color(0f, 0f, 0f, 0f);
            look.gameObject.AddComponent<LookPad>();

            // ---------- Driving ----------
            carControlsRoot = CreateSubRoot(root, "CarControls");
            wheel = SteeringWheel.Create(carControlsRoot.transform, new Vector2(0f, 0f), new Vector2(40f, 30f), 330f);
            MakeHoldButton(carControlsRoot.transform, "Gas", "GAS", new Vector2(1f, 0f), new Vector2(-40f, 30f), new Vector2(150f, 230f), btnGas, 34,
                down => gasHeld = down);
            MakeHoldButton(carControlsRoot.transform, "Brake", "BRAKE", new Vector2(1f, 0f), new Vector2(-210f, 30f), new Vector2(150f, 170f), btnBrake, 28,
                down => brakeHeld = down);
            MakeHoldButton(carControlsRoot.transform, "Drift", "DRIFT", new Vector2(1f, 0f), new Vector2(-380f, 30f), new Vector2(130f, 110f), btnDrift, 24,
                down => GameInput.TouchHandbrake = down);
            MakeTapButton(carControlsRoot.transform, "GearUp", "G+", new Vector2(1f, 0f), new Vector2(-210f, 220f), new Vector2(70f, 70f), btnDark, 24,
                GameInput.TriggerGearUp);
            MakeTapButton(carControlsRoot.transform, "GearDown", "G-", new Vector2(1f, 0f), new Vector2(-290f, 220f), new Vector2(70f, 70f), btnDark, 24,
                GameInput.TriggerGearDown);
            MakeTapButton(carControlsRoot.transform, "TransMode", "A/M", new Vector2(1f, 0f), new Vector2(-370f, 220f), new Vector2(70f, 70f), btnDark, 20,
                GameInput.TriggerToggleTransmission);

            // ---------- On foot ----------
            footControlsRoot = CreateSubRoot(root, "FootControls");
            stick = Joystick.Create(footControlsRoot.transform, new Vector2(0f, 0f), new Vector2(50f, 40f), 280f);
            MakeTapButton(footControlsRoot.transform, "Jump", "JUMP", new Vector2(1f, 0f), new Vector2(-40f, 40f), new Vector2(160f, 150f), btnGas, 30,
                GameInput.TriggerJump);
            MakeHoldButton(footControlsRoot.transform, "Sprint", "RUN", new Vector2(1f, 0f), new Vector2(-220f, 40f), new Vector2(150f, 130f), btnDrift, 30,
                down => GameInput.TouchSprint = down);
            // Weapons: big FIRE for the right thumb, AIM toggle, RELOAD and GUN (cycles pistol / rifle / shotgun / RPG / grenade / none)
            Color btnFire = new Color(0.75f, 0.1f, 0.08f, 0.78f);
            MakeHoldButton(footControlsRoot.transform, "Fire", "FIRE", new Vector2(1f, 0f), new Vector2(-220f, 190f), new Vector2(170f, 170f), btnFire, 34,
                down => GameInput.TouchFire = down);
            MakeTapButton(footControlsRoot.transform, "Aim", "AIM", new Vector2(1f, 0f), new Vector2(-405f, 200f), new Vector2(120f, 110f), btnDark, 26,
                GameInput.TriggerAimToggle);
            MakeTapButton(footControlsRoot.transform, "Reload", "RELOAD", new Vector2(1f, 0f), new Vector2(-390f, 40f), new Vector2(130f, 100f), btnDark, 20,
                GameInput.TriggerReload);
            MakeTapButton(footControlsRoot.transform, "Gun", "GUN", new Vector2(1f, 0f), new Vector2(-40f, 390f), new Vector2(150f, 72f), btnAction, 24,
                GameInput.TriggerNextWeapon);
            footControlsRoot.SetActive(false);

            // Enter / Exit car
            Image eeImg = UIFactory.CreateImage(root, "EnterExitCar", btnAction, new Vector2(1f, 0f), new Vector2(-40f, 300f), new Vector2(150f, 72f));
            eeImg.raycastTarget = true;
            enterExitLabel = UIFactory.CreateText(eeImg.transform, "Label", "EXIT", 26, TextAnchor.MiddleCenter, Color.white,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150f, 72f));
            var eeBtn = eeImg.gameObject.AddComponent<Button>();
            eeBtn.targetGraphic = eeImg;
            eeBtn.onClick.AddListener(GameInput.TriggerEnterExit);

            // Top bar
            MakeTapButton(root, "Pause", "||", new Vector2(0.5f, 1f), new Vector2(-240f, -20f), new Vector2(80f, 66f), btnDark, 26, GameInput.TriggerPause);
            MakeTapButton(root, "Map", "MAP", new Vector2(0.5f, 1f), new Vector2(-145f, -20f), new Vector2(90f, 66f), btnDark, 22, GameInput.TriggerMap);
            MakeTapButton(root, "Cam", "CAM", new Vector2(0.5f, 1f), new Vector2(-45f, -20f), new Vector2(90f, 66f), btnDark, 22, GameInput.TriggerCamera);
            MakeTapButton(root, "Lights", "LIGHT", new Vector2(0.5f, 1f), new Vector2(55f, -20f), new Vector2(90f, 66f), btnDark, 20, GameInput.TriggerHeadlights);
            MakeTapButton(root, "Reset", "RESET", new Vector2(0.5f, 1f), new Vector2(155f, -20f), new Vector2(90f, 66f), btnDark, 20, GameInput.TriggerReset);
            MakeHoldButton(root, "Horn", "HORN", new Vector2(0.5f, 1f), new Vector2(255f, -20f), new Vector2(90f, 66f), btnDark, 20,
                down => GameInput.TouchHorn = down);
        }

        void Update()
        {
            bool onFoot = GameInput.IsOnFoot;
            if (carControlsRoot != null && carControlsRoot.activeSelf == onFoot) carControlsRoot.SetActive(!onFoot);
            if (footControlsRoot != null && footControlsRoot.activeSelf != onFoot) footControlsRoot.SetActive(onFoot);
            if (enterExitLabel != null) enterExitLabel.text = onFoot ? "ENTER" : "EXIT";

            if (canvas != null)
            {
                bool show = !PauseMenu.IsPaused && (HUD.Instance == null || !HUD.Instance.FullMapOpen);
                if (canvas.enabled != show) canvas.enabled = show;
                if (!show)
                {
                    gasHeld = brakeHeld = false;
                    if (wheel != null) wheel.Release();
                    if (stick != null) stick.Release();
                    GameInput.TouchHandbrake = false;
                    GameInput.TouchHorn = false;
                    GameInput.TouchSprint = false;
                    GameInput.TouchFire = false;
                }
            }

            float dt = Time.unscaledDeltaTime;
            // Pedals press in progressively (like a real foot) and release quickly
            gas = Mathf.MoveTowards(gas, gasHeld ? 1f : 0f, dt * (gasHeld ? 3.5f : 8f));
            brake = Mathf.MoveTowards(brake, brakeHeld ? 1f : 0f, dt * (brakeHeld ? 5f : 10f));

            if (onFoot)
            {
                Vector2 v = stick != null ? stick.Value : Vector2.zero;
                GameInput.TouchHorizontal = v.x;
                GameInput.TouchVertical = v.y;
            }
            else
            {
                GameInput.TouchHorizontal = wheel != null ? wheel.Value : 0f;
                GameInput.TouchVertical = gas - brake;
            }
        }

        void OnDestroy()
        {
            Active = false;
            GameInput.TouchHorizontal = 0f;
            GameInput.TouchVertical = 0f;
            GameInput.TouchHandbrake = false;
            GameInput.TouchHorn = false;
            GameInput.TouchSprint = false;
            GameInput.TouchFire = false;
            GameInput.TouchLook = Vector2.zero;
        }

        static GameObject CreateSubRoot(Transform parent, string name)
        {
            var go = new GameObject(name);
            var rt = go.AddComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return go;
        }

        static void MakeHoldButton(Transform parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size,
            Color bg, int fontSize, System.Action<bool> onState)
        {
            Image img = UIFactory.CreateImage(parent, name, bg, anchor, pos, size);
            img.raycastTarget = true;
            UIFactory.CreateText(img.transform, "Label", label, fontSize, TextAnchor.MiddleCenter, Color.white,
                new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var h = img.gameObject.AddComponent<TouchHold>();
            h.OnState = onState;
            h.Img = img;
            h.BaseColor = bg;
        }

        static void MakeTapButton(Transform parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size,
            Color bg, int fontSize, System.Action onTap)
        {
            Image img = UIFactory.CreateImage(parent, name, bg, anchor, pos, size);
            img.raycastTarget = true;
            UIFactory.CreateText(img.transform, "Label", label, fontSize, TextAnchor.MiddleCenter, Color.white,
                new Vector2(0.5f, 0.5f), Vector2.zero, size);
            var b = img.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            b.onClick.AddListener(() => { if (onTap != null) onTap(); });
        }

        class TouchHold : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler
        {
            public System.Action<bool> OnState;
            public Image Img;
            public Color BaseColor;
            /// <summary>Dragging a held button (FIRE) also turns the view, so you can shoot and aim with one thumb.</summary>
            public void OnDrag(PointerEventData e)
            {
                if (name == "Fire") GameInput.TouchLook += e.delta * 0.11f;
            }
            public void OnPointerDown(PointerEventData e) { Set(true); }
            public void OnPointerUp(PointerEventData e) { Set(false); }
            void OnDisable() { Set(false); }
            void Set(bool down)
            {
                if (OnState != null) OnState(down);
                if (Img != null) Img.color = down ? new Color(BaseColor.r * 1.4f, BaseColor.g * 1.4f, BaseColor.b * 1.4f, 0.95f) : BaseColor;
            }
        }

        /// <summary>Drag anywhere on the free right side of the screen to look around.</summary>
        class LookPad : MonoBehaviour, IDragHandler, IEndDragHandler
        {
            public void OnDrag(PointerEventData e)
            {
                GameInput.TouchLook += e.delta * 0.11f;
            }
            public void OnEndDrag(PointerEventData e) { }
        }
    }

    /// <summary>
    /// Touch steering wheel: put a thumb on it and rotate. Turning angle maps to steering
    /// (up to 120 degrees each way = full lock); on release it springs back to centre.
    /// </summary>
    public class SteeringWheel : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        const float MaxAngle = 120f;
        RectTransform wheelRect;
        float angle;           // current visual/steer angle (+ = right)
        float grabAngle, grabStart;
        bool held;
        int pointerId = int.MinValue;

        public float Value { get { return Mathf.Clamp(angle / MaxAngle, -1f, 1f); } }

        public static SteeringWheel Create(Transform parent, Vector2 anchor, Vector2 pos, float size)
        {
            Image hit = UIFactory.CreateImage(parent, "SteeringWheel", new Color(0f, 0f, 0f, 0.001f), anchor, pos, new Vector2(size, size));
            hit.raycastTarget = true;
            var sw = hit.gameObject.AddComponent<SteeringWheel>();
            Image img = UIFactory.CreateImage(hit.transform, "Wheel", Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size, size), WheelSprite());
            img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            img.rectTransform.anchoredPosition = Vector2.zero;
            img.raycastTarget = false;
            sw.wheelRect = img.rectTransform;
            return sw;
        }

        public void Release()
        {
            held = false;
            pointerId = int.MinValue;
        }

        float PointerAngle(PointerEventData e)
        {
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out local);
            local -= ((RectTransform)transform).rect.center;
            // 0 = straight up, positive clockwise (to the right)
            return Mathf.Atan2(local.x, local.y) * Mathf.Rad2Deg;
        }

        public void OnPointerDown(PointerEventData e)
        {
            if (held) return;
            held = true;
            pointerId = e.pointerId;
            grabAngle = PointerAngle(e);
            grabStart = angle;
        }

        public void OnDrag(PointerEventData e)
        {
            if (!held || e.pointerId != pointerId) return;
            float a = PointerAngle(e);
            float delta = Mathf.DeltaAngle(grabAngle, a);
            angle = Mathf.Clamp(grabStart + delta, -MaxAngle, MaxAngle);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.pointerId == pointerId) Release();
        }

        void OnDisable() { Release(); angle = 0f; }

        void Update()
        {
            // Self-centring like a real steering rack
            if (!held) angle = Mathf.MoveTowards(angle, 0f, Time.unscaledDeltaTime * 420f);
            if (wheelRect != null) wheelRect.localEulerAngles = new Vector3(0f, 0f, -angle);
        }

        static Sprite cached;
        /// <summary>Procedural sports steering wheel: rim with grips, three spokes, hub and a red top marker.</summary>
        static Sprite WheelSprite()
        {
            if (cached != null) return cached;
            const int S = 256;
            var tex = new Texture2D(S, S, TextureFormat.RGBA32, false);
            var px = new Color32[S * S];
            float c = (S - 1) * 0.5f;
            Color rim = new Color(0.10f, 0.10f, 0.12f, 0.92f);
            Color rimHi = new Color(0.28f, 0.28f, 0.32f, 0.95f);
            Color spoke = new Color(0.62f, 0.64f, 0.68f, 0.9f);
            Color hub = new Color(0.16f, 0.16f, 0.19f, 0.95f);
            Color mark = new Color(0.95f, 0.18f, 0.12f, 1f);
            for (int y = 0; y < S; y++)
            {
                for (int x = 0; x < S; x++)
                {
                    float dx = (x - c) / c, dy = (y - c) / c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Atan2(dx, dy) * Mathf.Rad2Deg; // 0 = up
                    Color col = new Color(0f, 0f, 0f, 0f);
                    if (r > 0.78f && r < 0.98f)
                    {
                        col = Color.Lerp(rimHi, rim, Mathf.Abs(r - 0.86f) * 6f);
                        if (Mathf.Abs(a) < 7f) col = mark;
                    }
                    else if (r < 0.26f) col = r < 0.2f ? hub : spoke;
                    else if (r <= 0.78f)
                    {
                        // spokes at left (-90), right (90) and bottom (180)
                        float w = 0.11f;
                        bool sp = (Mathf.Abs(dy) < w && Mathf.Abs(dx) > 0.2f) || (Mathf.Abs(dx) < w * 0.9f && dy < -0.2f);
                        if (sp) col = spoke;
                    }
                    // soft edge
                    if (r >= 0.98f && r < 1f) col = new Color(rim.r, rim.g, rim.b, (1f - r) * 40f * rim.a);
                    px[y * S + x] = col;
                }
            }
            tex.SetPixels32(px);
            tex.Apply();
            cached = Sprite.Create(tex, new Rect(0, 0, S, S), new Vector2(0.5f, 0.5f));
            return cached;
        }
    }

    /// <summary>Analogue thumb joystick (knob follows the thumb inside a ring, returns to centre).</summary>
    public class Joystick : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
    {
        RectTransform knob;
        float radius;
        int pointerId = int.MinValue;
        public Vector2 Value { get; private set; }

        public static Joystick Create(Transform parent, Vector2 anchor, Vector2 pos, float size)
        {
            Image ring = UIFactory.CreateImage(parent, "Joystick", new Color(0.05f, 0.07f, 0.1f, 0.45f), anchor, pos, new Vector2(size, size), UIFactory.CircleSprite);
            ring.raycastTarget = true;
            var j = ring.gameObject.AddComponent<Joystick>();
            Image k = UIFactory.CreateImage(ring.transform, "Knob", new Color(0.9f, 0.9f, 0.95f, 0.8f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size * 0.42f, size * 0.42f), UIFactory.CircleSprite);
            k.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            k.rectTransform.anchoredPosition = Vector2.zero;
            k.raycastTarget = false;
            j.knob = k.rectTransform;
            j.radius = size * 0.38f;
            return j;
        }

        public void Release()
        {
            pointerId = int.MinValue;
            Value = Vector2.zero;
            if (knob != null) knob.anchoredPosition = Vector2.zero;
        }

        public void OnPointerDown(PointerEventData e) { pointerId = e.pointerId; OnDrag(e); }

        public void OnDrag(PointerEventData e)
        {
            if (e.pointerId != pointerId) return;
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform, e.position, e.pressEventCamera, out local);
            local -= ((RectTransform)transform).rect.center;
            Vector2 clamped = Vector2.ClampMagnitude(local, radius);
            knob.anchoredPosition = clamped;
            Vector2 v = clamped / radius;
            // small dead zone, then full range
            float m = v.magnitude;
            Value = m < 0.12f ? Vector2.zero : v.normalized * Mathf.InverseLerp(0.12f, 1f, m);
        }

        public void OnPointerUp(PointerEventData e) { if (e.pointerId == pointerId) Release(); }
        void OnDisable() { Release(); }
    }
}
