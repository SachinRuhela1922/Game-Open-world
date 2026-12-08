using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// The big world map (M): mouse wheel / + - zooms (towards the cursor), left-drag or the arrow keys
    /// pan, a click sets the GPS waypoint (on a place icon: straight to it), right-click clears it.
    /// Every service (shops, food, police, hospital, nightclub ...) has its own coloured icon; names of
    /// places, streets and services fade in as you zoom. Clicking a legend row routes the GPS to the
    /// nearest place of that kind. Labels keep their screen size whatever the zoom.
    /// </summary>
    public class WorldMapView : MonoBehaviour
    {
        public static WorldMapView Instance { get; private set; }

        public const float MinZoom = 1f, MaxZoom = 16f;

        RectTransform viewport, content;
        float baseSize;
        float zoom = 2.2f;
        Vector2 pan;
        bool wasOpen;
        bool zoomDirty = true;

        // drag / click
        bool pressing, dragging;
        Vector2 pressPos, lastMouse;

        Text zoomText, tipText, statusText;
        float statusTimer;
        RectTransform tipRect;

        class Item
        {
            public RectTransform Rt;
            public float MinZoom;
            public bool Counter = true;   // keep screen size
        }
        readonly List<Item> items = new List<Item>();

        class Icon
        {
            public ServicePoint Sp;
            public Vector2 MapPos;
            public RectTransform Rt;
            public Text Label;
        }
        readonly List<Icon> icons = new List<Icon>();

        /// <summary>A name on the map, for decluttering: lower Prio wins a spot first.</summary>
        class Label
        {
            public Text T;
            public Vector2 Anchor;     // content units
            public Vector2 OffsetPx;   // screen pixels from the anchor to the text centre
            public int Prio;
            public float MinZoom;
            public float Angle;
        }
        readonly List<Label> labels = new List<Label>();

        public float Zoom { get { return zoom; } }

        void Awake() { Instance = this; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        // ------------------------------------------------------------------ colours / glyphs per kind

        public static Color KindColor(ServiceKind k)
        {
            switch (k)
            {
                case ServiceKind.Police: return new Color(0.2f, 0.45f, 1f);
                case ServiceKind.Hospital: return new Color(0.95f, 0.15f, 0.2f);
                case ServiceKind.Restaurant: return new Color(1f, 0.55f, 0.1f);
                case ServiceKind.Clothing: return new Color(0.95f, 0.4f, 0.75f);
                case ServiceKind.GunShop: return new Color(0.55f, 0.08f, 0.06f);
                case ServiceKind.Bank: return new Color(0.15f, 0.7f, 0.3f);
                case ServiceKind.Hotel: return new Color(0.75f, 0.6f, 0.25f);
                case ServiceKind.Store: return new Color(0.3f, 0.75f, 0.75f);
                case ServiceKind.Mall: return new Color(1f, 0.8f, 0.2f);
                case ServiceKind.Garage: return new Color(0.95f, 0.85f, 0.1f);
                case ServiceKind.GasStation: return new Color(0.45f, 0.45f, 0.5f);
                case ServiceKind.CarDealer: return new Color(0.25f, 0.55f, 0.95f);
                case ServiceKind.RealEstate: return new Color(0.35f, 0.85f, 0.6f);
                case ServiceKind.Nightclub: return new Color(1f, 0.15f, 0.9f);
                default: return Color.white;
            }
        }

        public static string KindGlyph(ServiceKind k)
        {
            switch (k)
            {
                case ServiceKind.Police: return "P";
                case ServiceKind.Hospital: return "+";
                case ServiceKind.Restaurant: return "F";
                case ServiceKind.Clothing: return "C";
                case ServiceKind.GunShop: return "G";
                case ServiceKind.Bank: return "$";
                case ServiceKind.Hotel: return "H";
                case ServiceKind.Store: return "S";
                case ServiceKind.Mall: return "M";
                case ServiceKind.Garage: return "A";
                case ServiceKind.GasStation: return "Fu";
                case ServiceKind.CarDealer: return "D";
                case ServiceKind.RealEstate: return "R";
                case ServiceKind.Nightclub: return "♪";
                default: return "?";
            }
        }

        public static string KindLegend(ServiceKind k)
        {
            switch (k)
            {
                case ServiceKind.Nightclub: return "Nightclub / Dance bar";
                case ServiceKind.Restaurant: return "Food (diner, cafe, pizza)";
                case ServiceKind.Store: return "Store / Supermarket";
                case ServiceKind.Clothing: return "Clothes shop";
                case ServiceKind.Hotel: return "Hotel / Motel (sleep)";
                case ServiceKind.Garage: return "Auto shop (repair, paint)";
                default: return Services.KindTitle(k);
            }
        }

        /// <summary>Visible from this zoom on (the important ones from the start).</summary>
        static float IconZoom(ServiceKind k)
        {
            switch (k)
            {
                case ServiceKind.Nightclub: case ServiceKind.Hospital: case ServiceKind.Police: case ServiceKind.GunShop: case ServiceKind.CarDealer: return 1f;
                case ServiceKind.Garage: case ServiceKind.Bank: case ServiceKind.Mall: case ServiceKind.Hotel: case ServiceKind.RealEstate: case ServiceKind.Clothing: return 1.6f;
                default: return 2.4f;
            }
        }

        // ------------------------------------------------------------------ build

        public void Build(RectTransform viewportRt, RectTransform contentRt, float contentSize, WorldGenerator world)
        {
            viewport = viewportRt;
            content = contentRt;
            baseSize = contentSize;

            // Street names (each road once, along the road, only when zoomed right in)
            var seen = new HashSet<string>();
            foreach (RoadPath r in world.Roads)
            {
                if (r == null || string.IsNullOrEmpty(r.Name) || r.Points.Count < 2 || r.Length < 160f) continue;
                if (!NiceRoadName(r.Name) || !seen.Add(r.Name)) continue;
                Vector3 a = r.Points[r.Points.Count / 2 - (r.Points.Count > 2 ? 1 : 0)], b = r.Points[r.Points.Count / 2];
                Vector3 mid = (a + b) * 0.5f;
                float ang = Mathf.Atan2(b.z - a.z, b.x - a.x) * Mathf.Rad2Deg;
                if (ang > 90f) ang -= 180f; else if (ang < -90f) ang += 180f;
                Text t = AddLabel(r.Name, new Vector2(mid.x, mid.z), 13, new Color(1f, 1f, 1f, 0.92f), 0f, 4.5f, 6);
                t.rectTransform.localEulerAngles = new Vector3(0f, 0f, ang);
                labels[labels.Count - 1].Angle = ang;
                RoadLabels++;
            }

            // Named places
            foreach (MapLandmark lm in world.Landmarks)
            {
                switch (lm.Kind)
                {
                    case 0: AddLabel("<b>" + lm.Name.ToUpperInvariant() + "</b>", lm.Pos, 24, new Color(0.95f, 1f, 0.88f), 0f, 0f, 0); break;
                    case 1: AddLabel("<i>" + lm.Name + "</i>", lm.Pos, 15, new Color(0.7f, 0.88f, 1f), 0f, 1.4f); break;
                    case 2: AddLabel("▲ " + lm.Name, lm.Pos, 15, new Color(1f, 0.9f, 0.72f), 0f, 1.4f); break;
                    case 3: AddLabel(lm.Name, lm.Pos, 14, new Color(1f, 0.86f, 0.4f), 0f, 2f, 5); break;
                    case 5:
                    {
                        // service buildings get an icon below; only the big places keep a label
                        bool big = lm.Name.Contains("Army") || lm.Name.Contains("Airport") || lm.Name.Contains("Stadium");
                        if (big) AddLabel("<b>" + lm.Name + "</b>", lm.Pos, 17, new Color(1f, 0.6f, 0.5f), 0f, 1f, 1);
                        else if (Services.ByName(lm.Name) == null) AddLabel(lm.Name, lm.Pos, 13, new Color(1f, 0.85f, 0.7f), 0f, 3.2f);
                        break;
                    }
                    default: AddLabel("<b>" + lm.Name + "</b>", lm.Pos, 16, new Color(1f, 0.78f, 0.55f), 14f, 2f, 4); break;
                }
            }

            // Every service: an icon, its name when zoomed in
            foreach (ServicePoint sp in Services.All)
            {
                if (sp.Kind == ServiceKind.House) continue;
                Vector2 mp = ToMap(new Vector2(sp.Entrance.x, sp.Entrance.z));
                bool club = sp.Kind == ServiceKind.Nightclub;
                bool grand = sp.MapOnly;
                float sz = club || grand ? 30f : 22f;
                Image ring = UIFactory.CreateImage(content, "Icon_" + sp.Name, new Color(0f, 0f, 0f, 0.9f), new Vector2(0.5f, 0.5f), mp, new Vector2(sz + 4f, sz + 4f), UIFactory.CircleSprite);
                ring.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                ring.rectTransform.anchoredPosition = mp;
                Image dot = UIFactory.CreateImage(ring.transform, "Dot", KindColor(sp.Kind), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(sz, sz), UIFactory.CircleSprite);
                dot.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                dot.rectTransform.anchoredPosition = Vector2.zero;
                string g = KindGlyph(sp.Kind);
                Text gt = UIFactory.CreateText(ring.transform, "Glyph", "<b>" + g + "</b>", g.Length > 1 ? 11 : (club ? 20 : 15), TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(sz, sz));
                gt.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                gt.rectTransform.anchoredPosition = Vector2.zero;
                gt.supportRichText = true;
                Text lbl = UIFactory.CreateText(ring.transform, "Name", club ? "<b>" + sp.Name + "  (DANCE)</b>" : grand ? "<b>" + sp.Name.ToUpperInvariant() + "</b>" : sp.Name, club || grand ? 15 : 13, TextAnchor.MiddleCenter,
                    club ? new Color(1f, 0.6f, 1f) : grand ? new Color(1f, 0.85f, 0.45f) : Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, -(sz * 0.5f + 11f)), new Vector2(260f, 22f));
                lbl.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                lbl.supportRichText = true;
                Outline(lbl);
                items.Add(new Item { Rt = ring.rectTransform, MinZoom = grand ? 1f : IconZoom(sp.Kind) });
                icons.Add(new Icon { Sp = sp, MapPos = mp, Rt = ring.rectTransform, Label = lbl });
                labels.Add(new Label { T = lbl, Anchor = mp, OffsetPx = new Vector2(0f, -(sz * 0.5f + 11f)), Prio = club || grand ? 1 : 2, MinZoom = club || grand ? 1.6f : 3.5f });
            }

            BuildControls();
            zoomDirty = true;
        }

        public static int RoadLabels;

        static bool NiceRoadName(string n)
        {
            string l = n.ToLowerInvariant();
            if (l.Contains("ramp") || l.Contains("link") || l.Contains("loop ") || l.Contains("connector") || l.Contains("slip") || l.Contains("_")) return false;
            if (l.StartsWith("road") || l.StartsWith("street") || l.StartsWith("lane")) return false;
            foreach (char c in n) if (char.IsLetter(c)) return true;
            return false;
        }

        Vector2 ToMap(Vector2 world)
        {
            return world / WorldGenerator.MapSize * baseSize;
        }

        public Text AddLabel(string text, Vector2 worldPos, int size, Color color, float yOffset, float minZoom, int prio = 3)
        {
            Vector2 pos = ToMap(worldPos);
            Text t = UIFactory.CreateText(content, "Label", text, size, TextAnchor.MiddleCenter, color, new Vector2(0.5f, 0.5f), pos, new Vector2(320f, 30f));
            t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            t.rectTransform.anchoredPosition = pos;
            // the offset is applied in screen pixels through the counter-scale
            if (yOffset != 0f) t.rectTransform.pivot = new Vector2(0.5f, 0.5f - yOffset / 30f);
            t.supportRichText = true;
            Outline(t);
            items.Add(new Item { Rt = t.rectTransform, MinZoom = minZoom });
            labels.Add(new Label { T = t, Anchor = pos, OffsetPx = new Vector2(0f, yOffset), Prio = prio, MinZoom = minZoom });
            return t;
        }

        /// <summary>A marker that keeps its size on screen whatever the zoom (player arrow, car, GPS flag).</summary>
        public void Track(RectTransform rt)
        {
            items.Add(new Item { Rt = rt, MinZoom = 0f });
            zoomDirty = true;
        }

        static void Outline(Text t)
        {
            Shadow sh = t.GetComponent<Shadow>();
            if (sh != null) { sh.effectColor = new Color(0f, 0f, 0f, 0.95f); sh.effectDistance = new Vector2(1.5f, -1.5f); }
            var o = t.gameObject.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = new Color(0f, 0f, 0f, 0.7f);
            o.effectDistance = new Vector2(1f, -1f);
        }

        void BuildControls()
        {
            Transform parent = viewport.parent;
            Vector2 vpPos = viewport.anchoredPosition, vpSize = viewport.sizeDelta;
            float x = vpPos.x - vpSize.x * 0.5f + 40f, y = vpPos.y + vpSize.y * 0.5f - 40f;
            UIFactory.CreateButton(parent, "+", new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(56f, 56f), () => ZoomBy(1.5f, ViewCenterScreen()), 40);
            UIFactory.CreateButton(parent, "-", new Vector2(0.5f, 0.5f), new Vector2(x, y - 64f), new Vector2(56f, 56f), () => ZoomBy(1f / 1.5f, ViewCenterScreen()), 40);
            UIFactory.CreateButton(parent, "ME", new Vector2(0.5f, 0.5f), new Vector2(x, y - 128f), new Vector2(56f, 56f), CenterOnPlayer, 20);
            UIFactory.CreateButton(parent, "ALL", new Vector2(0.5f, 0.5f), new Vector2(x, y - 192f), new Vector2(56f, 56f), () => { zoom = MinZoom; pan = Vector2.zero; zoomDirty = true; }, 18);
            zoomText = UIFactory.CreateText(parent, "Zoom", "", 18, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), new Vector2(x, y - 240f), new Vector2(90f, 26f));

            Image tip = UIFactory.CreateImage(parent, "MapTip", new Color(0f, 0f, 0f, 0.85f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(320f, 52f));
            tip.rectTransform.pivot = new Vector2(0f, 0f);
            tipRect = tip.rectTransform;
            tipText = UIFactory.CreateText(tip.transform, "Text", "", 17, TextAnchor.MiddleLeft, Color.white, new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(300f, 50f));
            tipText.rectTransform.pivot = new Vector2(0f, 0.5f);
            tipText.supportRichText = true;
            tip.gameObject.SetActive(false);

            statusText = UIFactory.CreateText(parent, "MapStatus", "", 26, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), new Vector2(vpPos.x, vpPos.y - vpSize.y * 0.5f + 34f), new Vector2(vpSize.x - 40f, 40f));
            statusText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            Outline(statusText);
        }

        /// <summary>Short notice at the bottom of the map (GPS set / cleared ...).</summary>
        public void Status(string text)
        {
            if (statusText == null) return;
            statusText.text = text;
            statusTimer = 2.5f;
        }

        Vector2 ViewCenterScreen()
        {
            return RectTransformUtility.WorldToScreenPoint(null, viewport.position);
        }

        // ------------------------------------------------------------------ public helpers

        public void CenterOn(Vector2 world)
        {
            pan = -ToMap(world) * zoom;
            ClampPan();
            Apply();
        }

        void CenterOnPlayer()
        {
            Transform p = VehicleInteraction.Instance != null ? VehicleInteraction.Instance.PlayerTransform : null;
            if (p == null) return;
            if (zoom < 3f) zoom = 3f;
            CenterOn(new Vector2(p.position.x, p.position.z));
            zoomDirty = true;
        }

        public void ZoomBy(float factor, Vector2 screenPivot)
        {
            Vector2 before;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(content, screenPivot, null, out before)) before = Vector2.zero;
            zoom = Mathf.Clamp(zoom * factor, MinZoom, MaxZoom);
            // keep the point under the cursor where it is
            Vector2 vpLocal;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(viewport, screenPivot, null, out vpLocal);
            pan = vpLocal - before * zoom;
            ClampPan();
            zoomDirty = true;
        }

        /// <summary>Routes the GPS to the nearest place of this kind (legend click) and shows it on the map.</summary>
        public void RouteToNearest(ServiceKind kind)
        {
            Transform p = VehicleInteraction.Instance != null ? VehicleInteraction.Instance.PlayerTransform : null;
            ServicePoint sp = Services.Nearest(p != null ? p.position : Vector3.zero, kind);
            if (sp == null) { if (HUD.Instance != null) HUD.Instance.ShowMessage("None on the island", 1.5f); return; }
            Vector2 w = new Vector2(sp.Entrance.x, sp.Entrance.z);
            if (GpsRoute.Instance != null) GpsRoute.Instance.SetWaypoint(w);
            if (zoom < 3f) zoom = 3f;
            CenterOn(w);
            zoomDirty = true;
            if (HUD.Instance != null) HUD.Instance.ShowMessage("GPS: " + sp.Name, 2.5f);
        }

        // ------------------------------------------------------------------ per frame

        void ClampPan()
        {
            float half = baseSize * zoom * 0.5f;
            float mx = Mathf.Max(0f, half - viewport.rect.width * 0.5f), my = Mathf.Max(0f, half - viewport.rect.height * 0.5f);
            pan.x = Mathf.Clamp(pan.x, -mx, mx);
            pan.y = Mathf.Clamp(pan.y, -my, my);
        }

        void Apply()
        {
            content.localScale = new Vector3(zoom, zoom, 1f);
            content.anchoredPosition = pan;
        }

        /// <summary>Called by the HUD every frame while the map is open.</summary>
        public void Tick(bool open, Vector3 player)
        {
            if (!open)
            {
                wasOpen = false;
                pressing = dragging = false;
                return;
            }
            if (!wasOpen)
            {
                wasOpen = true;
                CenterOn(new Vector2(player.x, player.z));
                zoomDirty = true;
            }

            Vector2 mouse = GameInput.MousePosition;
            bool inView = RectTransformUtility.RectangleContainsScreenPoint(viewport, mouse, null);
            float dt = Time.unscaledDeltaTime;

            // zoom
            float scroll = GameInput.MouseScroll;
            if (inView && Mathf.Abs(scroll) > 0.01f) ZoomBy(Mathf.Pow(1.25f, Mathf.Clamp(scroll, -3f, 3f)), mouse);
            if (GameInput.Held(KeyCode.Equals) || GameInput.Held(KeyCode.KeypadPlus) || GameInput.Held(KeyCode.PageUp)) ZoomBy(1f + 2f * dt, ViewCenterScreen());
            if (GameInput.Held(KeyCode.Minus) || GameInput.Held(KeyCode.KeypadMinus) || GameInput.Held(KeyCode.PageDown)) ZoomBy(1f / (1f + 2f * dt), ViewCenterScreen());

            // keyboard pan
            Vector2 k = Vector2.zero;
            if (GameInput.Held(KeyCode.LeftArrow)) k.x += 1f;
            if (GameInput.Held(KeyCode.RightArrow)) k.x -= 1f;
            if (GameInput.Held(KeyCode.UpArrow)) k.y -= 1f;
            if (GameInput.Held(KeyCode.DownArrow)) k.y += 1f;
            if (k != Vector2.zero) { pan += k * 700f * dt; ClampPan(); }

            // drag to pan, click to set / clear the waypoint
            float scale = canvasScale;
            if (GameInput.MouseDown(0) && inView) { pressing = true; dragging = false; pressPos = lastMouse = mouse; }
            if (pressing)
            {
                if (GameInput.MouseHeld(0))
                {
                    if (!dragging && (mouse - pressPos).magnitude > 6f) dragging = true;
                    if (dragging) { pan += (mouse - lastMouse) / scale; ClampPan(); }
                    lastMouse = mouse;
                }
                else
                {
                    if (!dragging) Click(mouse, false);
                    pressing = dragging = false;
                }
            }
            if (GameInput.MouseDown(1) && inView) Click(mouse, true);

            Apply();
            if (zoomDirty) { zoomDirty = false; ApplyZoom(); }
            if (statusTimer > 0f) { statusTimer -= dt; if (statusTimer <= 0f) statusText.text = ""; }
            UpdateTip(mouse, inView && !dragging);
        }

        float canvasScale
        {
            get
            {
                Canvas c = viewport.GetComponentInParent<Canvas>();
                return c != null ? c.scaleFactor : 1f;
            }
        }

        void ApplyZoom()
        {
            float inv = 1f / zoom;
            foreach (Item it in items)
            {
                if (it.Rt == null) continue;
                bool show = zoom >= it.MinZoom;
                if (it.Rt.gameObject.activeSelf != show) it.Rt.gameObject.SetActive(show);
                if (it.Counter) it.Rt.localScale = new Vector3(inv, inv, 1f);
            }
            Declutter();
            if (GpsRoute.Instance != null) GpsRoute.Instance.SetFullZoom(zoom);
            if (zoomText != null) zoomText.text = "x" + zoom.ToString("0.0");
        }

        readonly List<Rect> taken = new List<Rect>();
        List<Label> sorted;

        /// <summary>Hides names that would sit on top of a more important one at this zoom.</summary>
        void Declutter()
        {
            if (sorted == null)
            {
                sorted = new List<Label>(labels);
                sorted.Sort((a, b) => a.Prio.CompareTo(b.Prio));
            }
            taken.Clear();
            float inv = 1f / zoom;
            foreach (Label l in sorted)
            {
                if (l.T == null) continue;
                bool want = zoom >= l.MinZoom;
                if (want)
                {
                    float w = Mathf.Min(l.T.preferredWidth, 320f) + 6f, h = l.T.fontSize + 4f;
                    if (l.Angle != 0f)
                    {
                        float a = l.Angle * Mathf.Deg2Rad, c = Mathf.Abs(Mathf.Cos(a)), sn = Mathf.Abs(Mathf.Sin(a));
                        float rw = w * c + h * sn, rh = w * sn + h * c;
                        w = rw; h = rh;
                    }
                    Vector2 center = l.Anchor + l.OffsetPx * inv;
                    Rect r = new Rect(center.x - w * 0.5f * inv, center.y - h * 0.5f * inv, w * inv, h * inv);
                    foreach (Rect o in taken) if (o.Overlaps(r)) { want = false; break; }
                    if (want) taken.Add(r);
                }
                if (l.T.gameObject.activeSelf != want) l.T.gameObject.SetActive(want);
            }
        }

        Icon IconAt(Vector2 mouse)
        {
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(content, mouse, null, out local)) return null;
            Icon best = null;
            float bd = 16f / zoom;
            foreach (Icon ic in icons)
            {
                if (!ic.Rt.gameObject.activeSelf) continue;
                float d = (ic.MapPos - local).magnitude;
                if (d < bd) { bd = d; best = ic; }
            }
            return best;
        }

        void Click(Vector2 mouse, bool right)
        {
            GpsRoute gps = GpsRoute.Instance;
            if (gps == null) return;
            if (right) { gps.ClearWaypoint(); return; }
            Icon ic = IconAt(mouse);
            Vector2 local;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(content, mouse, null, out local)) return;
            if (Mathf.Abs(local.x) > baseSize * 0.5f || Mathf.Abs(local.y) > baseSize * 0.5f) return;
            Vector2 wp = ic != null ? new Vector2(ic.Sp.Entrance.x, ic.Sp.Entrance.z) : local / baseSize * WorldGenerator.MapSize;
            if (gps.HasWaypoint && (wp - gps.Waypoint).magnitude < 30f + 60f / zoom) { gps.ClearWaypoint(); if (HUD.Instance != null) HUD.Instance.ShowMessage("GPS cleared", 1.2f); return; }
            gps.SetWaypoint(wp);
            if (HUD.Instance != null) HUD.Instance.ShowMessage(ic != null ? "GPS: " + ic.Sp.Name : "GPS waypoint set", 1.6f);
        }

        void UpdateTip(Vector2 mouse, bool allowed)
        {
            if (tipRect == null) return;
            Icon ic = allowed ? IconAt(mouse) : null;
            if (ic == null) { if (tipRect.gameObject.activeSelf) tipRect.gameObject.SetActive(false); return; }
            if (!tipRect.gameObject.activeSelf) tipRect.gameObject.SetActive(true);
            tipText.text = "<b>" + ic.Sp.Name + "</b>\n<color=#BBBBBB>" + KindLegend(ic.Sp.Kind) + "  -  click: GPS here</color>";
            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)tipRect.parent, mouse, null, out local);
            tipRect.anchoredPosition = local + new Vector2(18f, 8f);
            tipRect.SetAsLastSibling();
        }

        // ------------------------------------------------------------------ test hooks

        public void DebugSet(float z, Vector2 worldCenter)
        {
            zoom = Mathf.Clamp(z, MinZoom, MaxZoom);
            wasOpen = true;
            CenterOn(worldCenter);
            ApplyZoom();
        }

        public int IconCount { get { return icons.Count; } }
    }
}
