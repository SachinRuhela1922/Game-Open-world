#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
#define OWD_NEW_INPUT
#endif
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>Helpers that build uGUI elements from code (canvas, panels, text, buttons, sprites).</summary>
    public static class UIFactory
    {
        public static readonly Color Accent = new Color(1f, 0.6f, 0.1f, 1f);
        public static readonly Color PanelColor = new Color(0.05f, 0.06f, 0.08f, 0.86f);
        public static readonly Color ButtonColor = new Color(0.15f, 0.16f, 0.19f, 0.95f);

        static Font font;
        static Sprite circle, arrow, ring;
        static AudioSource clickSource;

        public static Font DefaultFont
        {
            get
            {
                if (font != null) return font;
                try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
                catch { font = null; }
                if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial" }, 32);
                return font;
            }
        }

        public static Canvas CreateCanvas(string name, int sortingOrder)
        {
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
#if OWD_NEW_INPUT
            go.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }

        public static RectTransform CreateRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = go.GetComponent<RectTransform>();
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Element anchored at one point (anchor doubles as pivot).</summary>
        public static RectTransform CreateAnchored(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            return CreateRect(parent, name, anchor, anchor, anchor, pos, size);
        }

        public static Image CreatePanel(Transform parent, string name, Color color)
        {
            RectTransform rt = CreateRect(parent, name, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            return img;
        }

        public static Image CreateImage(Transform parent, string name, Color color, Vector2 anchor, Vector2 pos, Vector2 size, Sprite sprite = null)
        {
            RectTransform rt = CreateAnchored(parent, name, anchor, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            if (sprite != null) img.sprite = sprite;
            return img;
        }

        public static Text CreateText(Transform parent, string name, string content, int size, TextAnchor align, Color color, Vector2 anchor, Vector2 pos, Vector2 box)
        {
            RectTransform rt = CreateAnchored(parent, name, anchor, pos, box);
            var t = rt.gameObject.AddComponent<Text>();
            t.font = DefaultFont;
            t.text = content;
            t.fontSize = size;
            t.alignment = align;
            t.color = color;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            var shadow = rt.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            shadow.effectDistance = new Vector2(2f, -2f);
            return t;
        }

        public static Button CreateButton(Transform parent, string label, Vector2 anchor, Vector2 pos, Vector2 size, UnityAction onClick, int fontSize = 30)
        {
            RectTransform rt = CreateRect(parent, "Button_" + label, anchor, anchor, new Vector2(0.5f, 0.5f), pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = Color.white;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            ColorBlock cb = b.colors;
            cb.normalColor = ButtonColor;
            cb.highlightedColor = Accent;
            cb.pressedColor = new Color(0.8f, 0.45f, 0.05f, 1f);
            cb.selectedColor = ButtonColor;
            cb.disabledColor = new Color(0.1f, 0.1f, 0.1f, 0.5f);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = 0.08f;
            b.colors = cb;
            var nav = new Navigation();
            nav.mode = Navigation.Mode.None;
            b.navigation = nav;
            CreateText(rt, "Label", label, fontSize, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, size);
            if (onClick != null) b.onClick.AddListener(onClick);
            b.onClick.AddListener(PlayClick);
            return b;
        }

        public static void SetButtonLabel(Button b, string label)
        {
            Text t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = label;
        }

        static Sprite MakeSprite(Texture2D tex)
        {
            return Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        public static Sprite CircleSprite
        {
            get { if (circle == null) circle = MakeSprite(TextureFactory.Circle(256)); return circle; }
        }

        public static Sprite RingSprite
        {
            get { if (ring == null) ring = MakeSprite(TextureFactory.Ring(256, 10f)); return ring; }
        }

        public static Sprite ArrowSprite
        {
            get { if (arrow == null) arrow = MakeSprite(TextureFactory.Arrow(64)); return arrow; }
        }

        public static void PlayClick()
        {
            if (clickSource == null)
            {
                var go = new GameObject("UIClickAudio");
                Object.DontDestroyOnLoad(go);
                clickSource = go.AddComponent<AudioSource>();
                clickSource.ignoreListenerPause = true;
                clickSource.spatialBlend = 0f;
                clickSource.playOnAwake = false;
            }
            clickSource.PlayOneShot(ProceduralAudio.Click(), 0.5f);
        }
    }
}
