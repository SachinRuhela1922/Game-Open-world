using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// On-screen multi-touch driving controls for mobile (Android / iOS).
    /// Feeds directly into GameInput so CarController, Camera, HUD and PauseMenu work identically.
    /// </summary>
    public class MobileControls : MonoBehaviour
    {
        Canvas canvas;
        GameObject carControlsRoot;
        GameObject footControlsRoot;
        Text enterExitLabel;
        bool leftHeld, rightHeld, gasHeld, brakeHeld;
        bool walkFwdHeld, walkBackHeld, walkLeftHeld, walkRightHeld;

        public static MobileControls Create()
        {
            var go = new GameObject("MobileControls");
            return go.AddComponent<MobileControls>();
        }

        void Start()
        {
            UIFactory.EnsureEventSystem();
            canvas = UIFactory.CreateCanvas("MobileControlsCanvas", 15);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;

            Color btnDark = new Color(0.08f, 0.10f, 0.14f, 0.65f);
            Color btnGas = new Color(0.12f, 0.55f, 0.22f, 0.72f);
            Color btnBrake = new Color(0.68f, 0.14f, 0.14f, 0.72f);
            Color btnDrift = new Color(0.85f, 0.52f, 0.10f, 0.75f);
            Color btnAction = new Color(0.16f, 0.42f, 0.78f, 0.80f);

            // ---------- Driving Controls ----------
            carControlsRoot = CreateSubRoot(root, "CarControls");
            MakeHoldButton(carControlsRoot.transform, "SteerLeft", "<", new Vector2(0f, 0f), new Vector2(40f, 40f), new Vector2(150f, 150f), btnDark, 56,
                down => leftHeld = down);
            MakeHoldButton(carControlsRoot.transform, "SteerRight", ">", new Vector2(0f, 0f), new Vector2(215f, 40f), new Vector2(150f, 150f), btnDark, 56,
                down => rightHeld = down);
            MakeHoldButton(carControlsRoot.transform, "Gas", "GAS", new Vector2(1f, 0f), new Vector2(-40f, 40f), new Vector2(150f, 180f), btnGas, 34,
                down => gasHeld = down);
            MakeHoldButton(carControlsRoot.transform, "Brake", "BRK", new Vector2(1f, 0f), new Vector2(-215f, 40f), new Vector2(140f, 140f), btnBrake, 32,
                down => brakeHeld = down);
            MakeHoldButton(carControlsRoot.transform, "Drift", "DRIFT", new Vector2(1f, 0f), new Vector2(-40f, 240f), new Vector2(150f, 80f), btnDrift, 26,
                down => GameInput.TouchHandbrake = down);
            MakeTapButton(carControlsRoot.transform, "GearUp", "G+", new Vector2(1f, 0f), new Vector2(-215f, 200f), new Vector2(66f, 66f), btnDark, 24,
                GameInput.TriggerGearUp);
            MakeTapButton(carControlsRoot.transform, "GearDown", "G-", new Vector2(1f, 0f), new Vector2(-289f, 200f), new Vector2(66f, 66f), btnDark, 24,
                GameInput.TriggerGearDown);
            MakeTapButton(carControlsRoot.transform, "TransMode", "A/M", new Vector2(1f, 0f), new Vector2(-215f, 280f), new Vector2(140f, 54f), btnDark, 22,
                GameInput.TriggerToggleTransmission);

            // ---------- On-Foot Controls (Walk / Run / Jump) ----------
            footControlsRoot = CreateSubRoot(root, "FootControls");
            MakeHoldButton(footControlsRoot.transform, "WalkFwd", "^", new Vector2(0f, 0f), new Vector2(145f, 195f), new Vector2(115f, 115f), btnDark, 42,
                down => walkFwdHeld = down);
            MakeHoldButton(footControlsRoot.transform, "WalkBack", "v", new Vector2(0f, 0f), new Vector2(145f, 35f), new Vector2(115f, 115f), btnDark, 38,
                down => walkBackHeld = down);
            MakeHoldButton(footControlsRoot.transform, "WalkLeft", "<", new Vector2(0f, 0f), new Vector2(28f, 115f), new Vector2(115f, 115f), btnDark, 42,
                down => walkLeftHeld = down);
            MakeHoldButton(footControlsRoot.transform, "WalkRight", ">", new Vector2(0f, 0f), new Vector2(262f, 115f), new Vector2(115f, 115f), btnDark, 42,
                down => walkRightHeld = down);
            MakeTapButton(footControlsRoot.transform, "Jump", "JUMP", new Vector2(1f, 0f), new Vector2(-40f, 40f), new Vector2(150f, 140f), btnGas, 30,
                GameInput.TriggerJump);
            MakeHoldButton(footControlsRoot.transform, "Sprint", "RUN", new Vector2(1f, 0f), new Vector2(-210f, 40f), new Vector2(140f, 120f), btnDrift, 30,
                down => GameInput.TouchSprint = down);
            footControlsRoot.SetActive(false);

            // Enter / Exit car toggle button (bottom-right above controls)
            Image eeImg = UIFactory.CreateImage(root, "EnterExitCar", btnAction, new Vector2(1f, 0f), new Vector2(-40f, 350f), new Vector2(150f, 68f));
            eeImg.raycastTarget = true;
            enterExitLabel = UIFactory.CreateText(eeImg.transform, "Label", "EXIT", 24, TextAnchor.MiddleCenter, Color.white,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150f, 68f));
            var eeBtn = eeImg.gameObject.AddComponent<Button>();
            eeBtn.targetGraphic = eeImg;
            eeBtn.onClick.AddListener(GameInput.TriggerEnterExit);

            // Top-Center / Top-Right action bar
            MakeTapButton(root, "Pause", "||", new Vector2(0.5f, 1f), new Vector2(-180f, -24f), new Vector2(76f, 64f), btnDark, 26,
                GameInput.TriggerPause);
            MakeTapButton(root, "Map", "MAP", new Vector2(0.5f, 1f), new Vector2(-90f, -24f), new Vector2(86f, 64f), btnDark, 22,
                GameInput.TriggerMap);
            MakeTapButton(root, "Cam", "CAM", new Vector2(0.5f, 1f), new Vector2(6f, -24f), new Vector2(86f, 64f), btnDark, 22,
                GameInput.TriggerCamera);
            MakeTapButton(root, "Lights", "LIT", new Vector2(0.5f, 1f), new Vector2(102f, -24f), new Vector2(86f, 64f), btnDark, 22,
                GameInput.TriggerHeadlights);
            MakeTapButton(root, "Reset", "RST", new Vector2(0.5f, 1f), new Vector2(198f, -24f), new Vector2(86f, 64f), btnDark, 22,
                GameInput.TriggerReset);
            MakeHoldButton(root, "Horn", "HRN", new Vector2(0.5f, 1f), new Vector2(294f, -24f), new Vector2(86f, 64f), btnDark, 22,
                down => GameInput.TouchHorn = down);
        }

        void Update()
        {
            bool onFoot = GameInput.IsOnFoot;
            if (carControlsRoot != null && carControlsRoot.activeSelf == onFoot)
                carControlsRoot.SetActive(!onFoot);
            if (footControlsRoot != null && footControlsRoot.activeSelf != onFoot)
                footControlsRoot.SetActive(onFoot);
            if (enterExitLabel != null)
                enterExitLabel.text = onFoot ? "ENTER" : "EXIT";

            if (canvas != null)
            {
                bool show = !PauseMenu.IsPaused && (HUD.Instance == null || !HUD.Instance.FullMapOpen);
                if (canvas.enabled != show) canvas.enabled = show;
                if (!show)
                {
                    leftHeld = rightHeld = gasHeld = brakeHeld = false;
                    walkFwdHeld = walkBackHeld = walkLeftHeld = walkRightHeld = false;
                    GameInput.TouchHandbrake = false;
                    GameInput.TouchHorn = false;
                    GameInput.TouchSprint = false;
                }
            }

            if (onFoot)
            {
                GameInput.TouchHorizontal = (walkRightHeld ? 1f : 0f) - (walkLeftHeld ? 1f : 0f);
                GameInput.TouchVertical = (walkFwdHeld ? 1f : 0f) - (walkBackHeld ? 1f : 0f);
            }
            else
            {
                GameInput.TouchHorizontal = (rightHeld ? 1f : 0f) - (leftHeld ? 1f : 0f);
                GameInput.TouchVertical = (gasHeld ? 1f : 0f) - (brakeHeld ? 1f : 0f);
            }
        }

        void OnDestroy()
        {
            GameInput.TouchHorizontal = 0f;
            GameInput.TouchVertical = 0f;
            GameInput.TouchHandbrake = false;
            GameInput.TouchHorn = false;
            GameInput.TouchSprint = false;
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

        class TouchHold : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            public System.Action<bool> OnState;
            public void OnPointerDown(PointerEventData eventData) { if (OnState != null) OnState(true); }
            public void OnPointerUp(PointerEventData eventData) { if (OnState != null) OnState(false); }
            public void OnPointerExit(PointerEventData eventData) { if (OnState != null) OnState(false); }
        }
    }
}
