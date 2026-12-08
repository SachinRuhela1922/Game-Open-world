using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>One-time progress overlay shown while the world is generated (a few seconds at start).</summary>
    public class LoadingScreen
    {
        Canvas canvas;
        RectTransform fill;
        Text status;

        public static LoadingScreen Create()
        {
            var ls = new LoadingScreen();
            ls.canvas = UIFactory.CreateCanvas("LoadingCanvas", 100);
            Transform root = ls.canvas.transform;
            UIFactory.CreatePanel(root, "Background", new Color(0.04f, 0.05f, 0.07f, 1f));
            UIFactory.CreateText(root, "Title", "OPEN ROAD", 96, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(0.5f, 0.5f), new Vector2(0f, 140f), new Vector2(1200f, 130f));
            UIFactory.CreateText(root, "Subtitle", "Free roam driving", 34, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(1200f, 50f));
            Image bg = UIFactory.CreateImage(root, "BarBg", new Color(1f, 1f, 1f, 0.12f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(800f, 18f));
            ls.fill = UIFactory.CreateRect(bg.transform, "BarFill", Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            Image fillImg = ls.fill.gameObject.AddComponent<Image>();
            fillImg.color = UIFactory.Accent;
            ls.status = UIFactory.CreateText(root, "Status", "Loading", 28, TextAnchor.MiddleCenter, new Color(0.85f, 0.85f, 0.85f), new Vector2(0.5f, 0.5f), new Vector2(0f, -100f), new Vector2(1200f, 40f));
            UIFactory.CreateText(root, "Tip", "Tip: press C to change camera, M for the world map, Esc for settings.", 24, TextAnchor.MiddleCenter, new Color(0.6f, 0.6f, 0.6f), new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(1400f, 40f));
            return ls;
        }

        public void Set(float progress, string text)
        {
            float p = Mathf.Clamp01(progress);
            fill.anchorMax = new Vector2(p, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            status.text = text + "...  " + Mathf.RoundToInt(p * 100f) + "%";
        }

        public void Close()
        {
            if (canvas != null) Object.Destroy(canvas.gameObject);
        }
    }
}
