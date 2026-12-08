using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>Crosshair that opens with spread, hit / kill markers, weapon name + ammo and the reload bar.</summary>
    public class WeaponHUD : MonoBehaviour
    {
        Canvas canvas;
        RectTransform[] lines = new RectTransform[4];
        Image dot;
        RectTransform[] marker = new RectTransform[4];
        Image[] markerImg = new Image[4];
        GameObject ammoPanel;
        Text weaponText, ammoText, killText, headshotText;
        Image reloadBg, reloadFill;
        float headshotUntil;
        float lastMarker = -10f;

        public static WeaponHUD Create()
        {
            return new GameObject("WeaponHUD").AddComponent<WeaponHUD>();
        }

        void Start()
        {
            canvas = UIFactory.CreateCanvas("WeaponHUDCanvas", 12);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;
            Vector2 c = new Vector2(0.5f, 0.5f);

            for (int i = 0; i < 4; i++)
            {
                Image img = UIFactory.CreateImage(root, "Cross" + i, new Color(1f, 1f, 1f, 0.9f), c, Vector2.zero, i % 2 == 0 ? new Vector2(3f, 14f) : new Vector2(14f, 3f));
                img.raycastTarget = false;
                Outline(img);
                lines[i] = img.rectTransform;
            }
            dot = UIFactory.CreateImage(root, "CrossDot", new Color(1f, 1f, 1f, 0.9f), c, Vector2.zero, new Vector2(3f, 3f));
            dot.raycastTarget = false;

            for (int i = 0; i < 4; i++)
            {
                Image img = UIFactory.CreateImage(root, "Hit" + i, Color.white, c, Vector2.zero, new Vector2(3f, 13f));
                img.raycastTarget = false;
                img.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 45f + 90f * i);
                marker[i] = img.rectTransform;
                markerImg[i] = img;
                img.enabled = false;
            }

            bool touch = Application.isMobilePlatform || MobileControls.Active;
            Vector2 anchor = touch ? new Vector2(1f, 1f) : new Vector2(1f, 0f);
            Vector2 pos = touch ? new Vector2(-30f, -120f) : new Vector2(-30f, 240f);
            Image panel = UIFactory.CreateImage(root, "Ammo", new Color(0f, 0f, 0f, 0.45f), anchor, pos, new Vector2(300f, 96f));
            panel.raycastTarget = false;
            ammoPanel = panel.gameObject;
            weaponText = UIFactory.CreateText(panel.transform, "Weapon", "", 20, TextAnchor.MiddleLeft, UIFactory.Accent, new Vector2(0f, 1f), new Vector2(16f, -6f), new Vector2(270f, 28f));
            ammoText = UIFactory.CreateText(panel.transform, "AmmoCount", "", 40, TextAnchor.MiddleLeft, Color.white, new Vector2(0f, 0f), new Vector2(16f, 8f), new Vector2(270f, 52f));
            ammoText.supportRichText = true;
            reloadBg = UIFactory.CreateImage(panel.transform, "ReloadBg", new Color(1f, 1f, 1f, 0.15f), new Vector2(0f, 0f), new Vector2(16f, 6f), new Vector2(268f, 5f));
            reloadFill = UIFactory.CreateImage(reloadBg.transform, "ReloadFill", UIFactory.Accent, new Vector2(0f, 0.5f), Vector2.zero, new Vector2(0f, 5f));
            reloadFill.rectTransform.pivot = new Vector2(0f, 0.5f);
            killText = UIFactory.CreateText(root, "Kills", "", 22, TextAnchor.MiddleRight, new Color(1f, 0.85f, 0.85f), anchor, pos + (touch ? new Vector2(0f, -100f) : new Vector2(0f, 104f)), new Vector2(300f, 30f));
            headshotText = UIFactory.CreateText(root, "Headshot", "HEADSHOT", 26, TextAnchor.MiddleCenter, new Color(1f, 0.25f, 0.2f), c, new Vector2(0f, -60f), new Vector2(400f, 36f));

            if (!touch)
            {
                Text hint = UIFactory.CreateText(panel.transform, "Keys", "1 Pistol  2 Rifle  3 Shotgun  X Holster", 14, TextAnchor.MiddleLeft, new Color(0.8f, 0.8f, 0.8f), new Vector2(0f, 0f), new Vector2(0f, -26f), new Vector2(320f, 22f));
                hint.raycastTarget = false;
            }
        }

        static void Outline(Image img)
        {
            var o = img.gameObject.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.6f);
            o.effectDistance = new Vector2(1f, -1f);
        }

        void Update()
        {
            PlayerWeapons pw = PlayerWeapons.Instance;
            bool hidden = pw == null || PauseMenu.IsPaused || (HUD.Instance != null && HUD.Instance.FullMapOpen);
            bool cross = !hidden && pw.ShowCrosshair;
            if (canvas != null && canvas.enabled == hidden) canvas.enabled = !hidden;
            if (hidden) return;

            for (int i = 0; i < 4; i++) lines[i].gameObject.SetActive(cross);
            dot.gameObject.SetActive(cross);
            if (cross)
            {
                // Spread in degrees -> pixels at the current field of view
                Camera cam = Camera.main;
                float fov = cam != null ? cam.fieldOfView : 60f;
                float px = Mathf.Tan(pw.SpreadDegrees * Mathf.Deg2Rad) / Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * (Screen.height * 0.5f);
                float scale = canvas.transform.localScale.y > 0f ? 1f / canvas.transform.localScale.y : 1f;
                float gap = 6f + px * scale;
                lines[0].anchoredPosition = new Vector2(0f, gap + 7f);
                lines[1].anchoredPosition = new Vector2(gap + 7f, 0f);
                lines[2].anchoredPosition = new Vector2(0f, -gap - 7f);
                lines[3].anchoredPosition = new Vector2(-gap - 7f, 0f);
            }

            // Hit marker (white = hit, red = kill)
            float age = Time.time - pw.HitMarkerTime;
            bool show = age < 0.22f;
            if (pw.HitMarkerTime != lastMarker && show && pw.HitMarkerHead && pw.HitMarkerKill) headshotUntil = Time.time + 1.1f;
            lastMarker = pw.HitMarkerTime;
            for (int i = 0; i < 4; i++)
            {
                markerImg[i].enabled = show && cross;
                if (!show) continue;
                float off = 9f + age * 40f;
                float a = (45f + 90f * i) * Mathf.Deg2Rad;
                marker[i].anchoredPosition = new Vector2(-Mathf.Sin(a), Mathf.Cos(a)) * off;
                markerImg[i].color = pw.HitMarkerKill ? new Color(1f, 0.15f, 0.1f, 1f - age / 0.22f) : new Color(1f, 1f, 1f, 1f - age / 0.22f);
            }
            headshotText.enabled = Time.time < headshotUntil;

            WeaponDef def = pw.CurrentDef;
            bool armed = def != null;
            if (ammoPanel.activeSelf != armed) ammoPanel.SetActive(armed);
            if (armed)
            {
                weaponText.text = def.name;
                string magCol = pw.Mag == 0 ? "#ff4030" : (pw.Mag <= def.magSize / 4 ? "#ffb040" : "#ffffff");
                ammoText.text = "<color=" + magCol + ">" + pw.Mag + "</color> <size=24><color=#bbbbbb>/ " + pw.Reserve + "</color></size>";
                reloadBg.enabled = pw.Reloading;
                reloadFill.enabled = pw.Reloading;
                reloadFill.rectTransform.sizeDelta = new Vector2(268f * pw.ReloadProgress, 5f);
            }
            int kills = NpcManager.Instance != null ? NpcManager.Instance.Kills : 0;
            killText.text = kills > 0 ? "KILLS  " + kills : "";
        }
    }
}
