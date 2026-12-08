using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>Settings panel shared by the main menu and the pause menu. Every change is saved instantly.</summary>
    public class SettingsMenu
    {
        public GameObject Root { get; private set; }
        public bool IsOpen { get { return Root != null && Root.activeSelf; } }

        readonly List<System.Action> refreshers = new List<System.Action>();
        System.Action onClose;

        public static SettingsMenu Create(Transform canvas, System.Action onClose)
        {
            var m = new SettingsMenu();
            m.onClose = onClose;
            m.Build(canvas);
            m.Root.SetActive(false);
            return m;
        }

        static int Cycle(int value, int delta, int count)
        {
            return ((value + delta) % count + count) % count;
        }

        static string OnOff(bool b)
        {
            return b ? "On" : "Off";
        }

        void Build(Transform canvas)
        {
            Image dim = UIFactory.CreatePanel(canvas, "SettingsPanel", new Color(0f, 0f, 0f, 0.55f));
            Root = dim.gameObject;
            Image box = UIFactory.CreateImage(dim.transform, "Box", UIFactory.PanelColor, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980f, 1010f));
            box.raycastTarget = true;
            Transform t = box.transform;
            UIFactory.CreateText(t, "Title", "SETTINGS", 46, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(0.5f, 1f), new Vector2(0f, -20f), new Vector2(900f, 70f));

            float y = -110f;
            const float step = 54f;
            AddRow(t, ref y, step, "Graphics Quality", () => GameSettings.QualityNames[GameSettings.Quality],
                d => GameSettings.Quality = Cycle(GameSettings.Quality, d, 3));
            AddRow(t, ref y, step, "Resolution", () => GameSettings.ResolutionNames[GameSettings.ResolutionIndex],
                d => GameSettings.ResolutionIndex = Cycle(GameSettings.ResolutionIndex, d, 3));
            AddRow(t, ref y, step, "Fullscreen", () => OnOff(GameSettings.Fullscreen),
                d => GameSettings.Fullscreen = !GameSettings.Fullscreen);
            AddRow(t, ref y, step, "VSync", () => OnOff(GameSettings.VSync),
                d => GameSettings.VSync = !GameSettings.VSync);
            AddRow(t, ref y, step, "Draw Distance", () => GameSettings.DrawDistance + " m",
                d => GameSettings.DrawDistance = Mathf.Clamp(GameSettings.DrawDistance + d * 100, 300, 1500));
            AddRow(t, ref y, step, "Shadows", () => OnOff(GameSettings.Shadows),
                d => GameSettings.Shadows = !GameSettings.Shadows);
            AddRow(t, ref y, step, "Master Volume", () => GameSettings.MasterVolume + " %",
                d => GameSettings.MasterVolume = Mathf.Clamp(GameSettings.MasterVolume + d * 10, 0, 100));
            AddRow(t, ref y, step, "Traffic", () => GameSettings.TrafficNames[GameSettings.Traffic],
                d => GameSettings.Traffic = Cycle(GameSettings.Traffic, d, 4));
            AddRow(t, ref y, step, "Pedestrians", () => OnOff(GameSettings.Pedestrians),
                d => GameSettings.Pedestrians = !GameSettings.Pedestrians);
            AddRow(t, ref y, step, "Day Length", () => GameSettings.DayLengthMinutes + " min",
                d => GameSettings.DayLengthIndex = Cycle(GameSettings.DayLengthIndex, d, GameSettings.DayLengths.Length));
            AddRow(t, ref y, step, "Weather", () => GameSettings.WeatherNames[GameSettings.Weather],
                d => GameSettings.Weather = Cycle(GameSettings.Weather, d, 6));
            AddRow(t, ref y, step, "Speed Units", () => GameSettings.UseMph ? "mph" : "km/h",
                d => GameSettings.UseMph = !GameSettings.UseMph);
            AddRow(t, ref y, step, "Mouse Sensitivity", () => GameSettings.MouseSensitivity.ToString("0.0"),
                d => GameSettings.MouseSensitivity = Mathf.Clamp(Mathf.Round((GameSettings.MouseSensitivity + d * 0.2f) * 10f) / 10f, 0.2f, 3f));
            AddRow(t, ref y, step, "Show FPS", () => OnOff(GameSettings.ShowFps),
                d => GameSettings.ShowFps = !GameSettings.ShowFps);

            UIFactory.CreateText(t, "Note", "Tree density applies the next time the world loads.", 20, TextAnchor.MiddleCenter,
                new Color(0.75f, 0.75f, 0.75f), new Vector2(0.5f, 0f), new Vector2(0f, 105f), new Vector2(900f, 30f));
            UIFactory.CreateButton(t, "Back", new Vector2(0.5f, 0f), new Vector2(0f, 55f), new Vector2(320f, 64f), Close, 30);
        }

        void AddRow(Transform parent, ref float y, float step, string label, System.Func<string> value, System.Action<int> change)
        {
            UIFactory.CreateText(parent, "Label_" + label, label, 28, TextAnchor.MiddleLeft, Color.white,
                new Vector2(0f, 1f), new Vector2(60f, y), new Vector2(420f, 48f));
            Text valueText = UIFactory.CreateText(parent, "Value_" + label, value(), 28, TextAnchor.MiddleCenter, UIFactory.Accent,
                new Vector2(1f, 1f), new Vector2(-130f, y), new Vector2(260f, 48f));
            System.Action refresh = () => valueText.text = value();
            refreshers.Add(refresh);

            UIFactory.CreateButton(parent, "<", new Vector2(1f, 1f), new Vector2(-420f, y - 24f), new Vector2(56f, 46f), () => OnChange(change, -1), 30);
            UIFactory.CreateButton(parent, ">", new Vector2(1f, 1f), new Vector2(-70f, y - 24f), new Vector2(56f, 46f), () => OnChange(change, 1), 30);
            y -= step;
        }

        void OnChange(System.Action<int> change, int delta)
        {
            change(delta);
            GameSettings.Save();
            GameSettings.Apply();
            Refresh();
        }

        public void Refresh()
        {
            foreach (System.Action r in refreshers) r();
        }

        public void Open()
        {
            Refresh();
            Root.SetActive(true);
            Root.transform.SetAsLastSibling();
        }

        public void Close()
        {
            if (Root != null) Root.SetActive(false);
            if (onClose != null) onClose();
        }
    }
}
