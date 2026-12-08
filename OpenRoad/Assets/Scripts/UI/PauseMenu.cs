using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>Esc pause menu: Resume, Save Game, Reset Car, Settings, Main Menu, Quit.</summary>
    public class PauseMenu : MonoBehaviour
    {
        public static bool IsPaused { get; private set; }

        GameBootstrap game;
        GameObject panel;
        SettingsMenu settings;

        public void Init(GameBootstrap bootstrap)
        {
            game = bootstrap;
            IsPaused = false;
            Canvas canvas = UIFactory.CreateCanvas("PauseCanvas", 50);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;

            Image dim = UIFactory.CreatePanel(root, "PausePanel", new Color(0f, 0f, 0f, 0.55f));
            panel = dim.gameObject;
            Image box = UIFactory.CreateImage(dim.transform, "Box", UIFactory.PanelColor, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 640f));
            box.raycastTarget = true;
            Transform b = box.transform;
            UIFactory.CreateText(b, "Title", "PAUSED", 52, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(480f, 70f));

            float y = 170f;
            const float step = 78f;
            Vector2 size = new Vector2(380f, 62f);
            Vector2 c = new Vector2(0.5f, 0.5f);
            UIFactory.CreateButton(b, "Resume", c, new Vector2(0f, y), size, Resume); y -= step;
            UIFactory.CreateButton(b, "Save Game", c, new Vector2(0f, y), size, () => game.SaveGame(true)); y -= step;
            UIFactory.CreateButton(b, "Reset Car", c, new Vector2(0f, y), size, () => { Resume(); game.ResetCar(); }); y -= step;
            UIFactory.CreateButton(b, "Settings", c, new Vector2(0f, y), size, OpenSettings); y -= step;
            UIFactory.CreateButton(b, "Main Menu", c, new Vector2(0f, y), size, GoToMainMenu); y -= step;
            UIFactory.CreateButton(b, "Quit to Desktop", c, new Vector2(0f, y), size, QuitGame);

            settings = SettingsMenu.Create(root, () => panel.SetActive(true));
            panel.SetActive(false);
        }

        void OnDestroy()
        {
            IsPaused = false;
        }

        void Update()
        {
            if (!GameInput.PausePressed) return;
            if (GameMenu.IsOpen || Time.frameCount == GameMenu.ClosedFrame) return;
            if (settings != null && settings.IsOpen) settings.Close();
            else if (IsPaused) Resume();
            else Pause();
        }

        public void Pause()
        {
            IsPaused = true;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            panel.SetActive(true);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public void Resume()
        {
            if (settings != null && settings.IsOpen) settings.Root.SetActive(false);
            IsPaused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            panel.SetActive(false);
        }

        void OpenSettings()
        {
            panel.SetActive(false);
            settings.Open();
        }

        void GoToMainMenu()
        {
            game.SaveGame(false);
            IsPaused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            SceneManager.LoadScene("MainMenu");
        }

        void QuitGame()
        {
            game.SaveGame(false);
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
