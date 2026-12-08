using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// Marks something that is after the player (a soldier, gang member, cop, tank, attack helicopter)
    /// so it shows on the minimap radar. Removed automatically when it dies, is wrecked or destroyed.
    /// </summary>
    public class RadarContact : MonoBehaviour
    {
        public static readonly List<RadarContact> All = new List<RadarContact>();
        public static readonly Color Enemy = new Color(1f, 0.16f, 0.12f);
        public static readonly Color Police = new Color(0.25f, 0.55f, 1f);

        public Color Tint = Enemy;
        public string Label = "Enemy";
        /// <summary>Big things (tanks, helicopters) get a larger blip.</summary>
        public bool Large;
        NpcWalker walker;
        CarDamage damage;

        public static RadarContact Mark(GameObject go, Color tint, string label, bool large = false)
        {
            if (go == null) return null;
            RadarContact c = go.GetComponent<RadarContact>();
            if (c == null) c = go.AddComponent<RadarContact>();
            c.Tint = tint;
            c.Label = label;
            c.Large = large;
            return c;
        }

        void Awake()
        {
            walker = GetComponent<NpcWalker>();
            damage = GetComponentInParent<CarDamage>();
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public bool Alive
        {
            get
            {
                if (!isActiveAndEnabled) return false;
                if (walker != null && walker.Dead) return false;
                if (damage != null && damage.Destroyed) return false;
                return true;
            }
        }
    }

    /// <summary>A vehicle with guns: where its weapons point (for the crosshair) and what is loaded.</summary>
    public interface IArmedRide
    {
        Vector3 AimPoint { get; }
        string WeaponText { get; }
    }

    /// <summary>
    /// Radar over the minimap: a red dot for every enemy hunting the player (blue for police), pinned to
    /// the rim when out of range, plus an "ENEMIES" readout with an arrow to the nearest one. Also draws
    /// the crosshair and weapon readout while riding an armed vehicle (tank, jet, attack helicopter).
    /// </summary>
    public class Radar : MonoBehaviour
    {
        public static Radar Instance { get; private set; }

        readonly List<Image> blips = new List<Image>();
        RectTransform mask;
        Text threatText, weaponText;
        RectTransform threatArrow;
        Image crosshair;
        Canvas canvas;

        public int Visible { get; private set; }

        public static void Create()
        {
            var go = new GameObject("Radar");
            Instance = go.AddComponent<Radar>();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        void Start()
        {
            canvas = UIFactory.CreateCanvas("RadarCanvas", 12);
            canvas.transform.SetParent(transform, false);
            threatText = UIFactory.CreateText(canvas.transform, "Threats", "", 30, TextAnchor.MiddleCenter, new Color(1f, 0.35f, 0.3f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(700f, 44f));
            Outline o = threatText.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.9f);
            o.effectDistance = new Vector2(2f, -2f);
            Image arrow = UIFactory.CreateImage(canvas.transform, "ThreatArrow", new Color(1f, 0.25f, 0.2f), new Vector2(0.5f, 1f), new Vector2(0f, -200f), new Vector2(40f, 40f), UIFactory.ArrowSprite);
            arrow.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            arrow.raycastTarget = false;
            threatArrow = arrow.rectTransform;
            threatArrow.gameObject.SetActive(false);

            crosshair = UIFactory.CreateImage(canvas.transform, "VehicleCrosshair", new Color(1f, 1f, 1f, 0.9f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44f, 44f), UIFactory.RingSprite);
            crosshair.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            crosshair.raycastTarget = false;
            Image dot = UIFactory.CreateImage(crosshair.transform, "Dot", new Color(1f, 0.3f, 0.2f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(8f, 8f), UIFactory.CircleSprite);
            dot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            dot.raycastTarget = false;
            crosshair.gameObject.SetActive(false);
            weaponText = UIFactory.CreateText(canvas.transform, "VehicleWeapon", "", 26, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0f), new Vector2(0f, 210f), new Vector2(900f, 40f));
            Outline o2 = weaponText.gameObject.AddComponent<Outline>();
            o2.effectColor = new Color(0f, 0f, 0f, 0.9f);
            o2.effectDistance = new Vector2(2f, -2f);
        }

        Image Blip(int i)
        {
            while (blips.Count <= i)
            {
                Image b = UIFactory.CreateImage(mask, "Blip", Color.red, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(12f, 12f), UIFactory.CircleSprite);
                b.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                b.raycastTarget = false;
                Outline o = b.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(0f, 0f, 0f, 0.8f);
                o.effectDistance = new Vector2(1f, -1f);
                blips.Add(b);
            }
            return blips[i];
        }

        void LateUpdate()
        {
            HUD hud = HUD.Instance;
            if (hud == null || hud.MiniMapRect == null || threatText == null) return;
            if (mask == null) mask = hud.MiniMapRect.parent as RectTransform;
            bool show = !PauseMenu.IsPaused;
            canvas.enabled = show;

            Vector3 p = MissionSystem.PlayerPos;
            float yaw = hud.MiniMapRect.localEulerAngles.z * Mathf.Deg2Rad;
            float cs = Mathf.Cos(yaw), sn = Mathf.Sin(yaw);
            float ppm = hud.MiniMapPixelsPerMeter, rim = hud.MiniMapRadius - 9f;

            int n = 0, enemies = 0, cops = 0;
            RadarContact nearest = null;
            float nd = float.MaxValue;
            for (int i = RadarContact.All.Count - 1; i >= 0; i--)
            {
                RadarContact c = RadarContact.All[i];
                if (c == null) { RadarContact.All.RemoveAt(i); continue; }
                if (!c.Alive) continue;
                Vector3 d3 = c.transform.position - p;
                float dist = new Vector2(d3.x, d3.z).magnitude;
                if (dist > 1500f) continue;
                bool police = c.Tint == RadarContact.Police;
                if (police) cops++; else enemies++;
                if (!police && dist < nd) { nd = dist; nearest = c; }
                if (!show) continue;

                Vector2 v = new Vector2(d3.x, d3.z) * ppm;
                v = new Vector2(v.x * cs - v.y * sn, v.x * sn + v.y * cs);
                bool edge = v.magnitude > rim;
                if (edge) v = v.normalized * rim;
                Image b = Blip(n++);
                b.gameObject.SetActive(true);
                b.rectTransform.anchoredPosition = v;
                float size = (c.Large ? 18f : 12f) * (edge ? 0.85f : 1f);
                if (!police) size *= 1f + 0.15f * Mathf.Sin(Time.unscaledTime * 8f);
                b.rectTransform.sizeDelta = new Vector2(size, size);
                Color col = c.Tint;
                if (edge) col.a = 0.75f;
                b.color = col;
                b.transform.SetAsLastSibling();
            }
            for (int i = n; i < blips.Count; i++) blips[i].gameObject.SetActive(false);
            Visible = n;

            if (enemies > 0 && nearest != null)
            {
                threatText.text = "ENEMIES  " + enemies + "   nearest " + Mathf.RoundToInt(nd) + " m" + (cops > 0 ? "    POLICE  " + cops : "");
                threatArrow.gameObject.SetActive(true);
                Camera cam = Camera.main;
                Vector3 to = nearest.transform.position - p;
                float camYaw = cam != null ? cam.transform.eulerAngles.y : 0f;
                float ang = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg - camYaw;
                threatArrow.localEulerAngles = new Vector3(0f, 0f, -ang);
            }
            else
            {
                threatText.text = cops > 0 ? "<color=#6FA8FF>POLICE  " + cops + "</color>" : "";
                threatArrow.gameObject.SetActive(false);
            }

            // Crosshair and weapon readout for armed rides
            IArmedRide armed = RideSystem.Current as IArmedRide;
            Camera c2 = Camera.main;
            if (armed != null && armed.WeaponText != null && c2 != null && show)
            {
                // viewport -> window pixels: the camera may render at a lower internal resolution
                Vector3 vp = c2.WorldToViewportPoint(armed.AimPoint);
                Vector3 sp = new Vector3(vp.x * Screen.width, vp.y * Screen.height, vp.z);
                bool front = sp.z > 0f;
                crosshair.gameObject.SetActive(front);
                Vector2 local;
                if (front && RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, new Vector2(sp.x, sp.y), null, out local))
                    crosshair.rectTransform.anchoredPosition = local;
                weaponText.text = armed.WeaponText;
            }
            else
            {
                crosshair.gameObject.SetActive(false);
                weaponText.text = "";
            }
        }
    }
}
