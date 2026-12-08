using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// In-game HUD: speedometer, gear, RPM bar, rotating minimap, full map (M), clock & weather,
    /// FPS counter, messages and a controls hint (F1).
    /// </summary>
    public class HUD : MonoBehaviour
    {
        public static HUD Instance { get; private set; }

        CarController car;
        WorldGenerator world;
        PlayerCharacterController character;
        Canvas canvas;

        Text speedText, unitText, gearText, transModeText, rpmText, clockText, fpsText, messageText, hintText, flipText, locationText, interactText;
        RectTransform rpmFill;
        Image rpmFillImage;
        RawImage miniMap;
        RectTransform fullMapRect;
        GpsRoute gps;
        RectTransform miniMapRect, northMarker;
        GameObject fullMap;
        RectTransform fullMapMarker, fullMapCarMarker;
        GameObject controlsPanel;

        int lastSpeed = -1;
        string lastGear = "";
        float messageTimer;
        float fpsTimer, fpsAccum;
        int fpsFrames;
        float flipTimer;
        float locationTimer;

        const float MiniMapSize = 270f;
        const float MiniMapViewMeters = 420f;
        const float FullMapSize = 960f;

        public bool FullMapOpen { get { return fullMap != null && fullMap.activeSelf; } }

        /// <summary>Phone layout (minimap top-left, speedometer top-right) whenever touch controls are on screen.</summary>
        static bool TouchLayout
        {
            get { return UnityEngine.Application.isMobilePlatform || System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-owdMobileUI") >= 0; }
        }

        public void SetFullMapOpen(bool open)
        {
            if (fullMap != null) fullMap.SetActive(open);
            if (open && controlsPanel != null) controlsPanel.SetActive(false);
        }

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void Init(CarController playerCar, WorldGenerator w, PlayerCharacterController playerChar = null)
        {
            car = playerCar;
            world = w;
            character = playerChar;
            canvas = UIFactory.CreateCanvas("HUDCanvas", 10);
            canvas.transform.SetParent(transform, false);
            Transform root = canvas.transform;

            BuildSpeedometer(root);
            BuildMinimap(root);
            BuildFullMap(root);

            clockText = UIFactory.CreateText(root, "Clock", "", 30, TextAnchor.UpperLeft, Color.white, new Vector2(0f, 1f), new Vector2(30f, -24f), new Vector2(600f, 40f));
            locationText = UIFactory.CreateText(root, "Location", "", 24, TextAnchor.UpperLeft, new Color(0.85f, 0.85f, 0.85f), new Vector2(0f, 1f), new Vector2(30f, -62f), new Vector2(600f, 34f));
            fpsText = UIFactory.CreateText(root, "FPS", "", 22, TextAnchor.UpperLeft, new Color(0.6f, 1f, 0.6f), new Vector2(0f, 1f), new Vector2(30f, -96f), new Vector2(300f, 30f));
            messageText = UIFactory.CreateText(root, "Message", "", 34, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(1200f, 50f));
            flipText = UIFactory.CreateText(root, "FlipHint", "Car stuck or flipped?  Press  R  to reset", 34, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1200f, 50f));
            flipText.gameObject.SetActive(false);
            interactText = UIFactory.CreateText(root, "InteractPrompt", TouchLayout ? "Tap  ENTER  to get in the car" : "Press  F  to open door & enter car", 32, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(900f, 50f));
            interactText.gameObject.SetActive(false);

            gps = gameObject.AddComponent<GpsRoute>();
            gps.Setup(world, miniMapRect, MiniMapSize / MiniMapViewMeters, MiniMapSize, fullMapRect, FullMapSize);

            BuildControlsPanel(root);
            if (TouchLayout) HideControls();
            else Invoke("HideControls", 14f);
        }

        void BuildSpeedometer(Transform root)
        {
            Vector2 spAnchor = TouchLayout ? new Vector2(1f, 1f) : new Vector2(1f, 0f);
            Vector2 spPos = TouchLayout ? new Vector2(-24f, -24f) : new Vector2(-30f, 30f);
            Image panel = UIFactory.CreateImage(root, "Speedometer", new Color(0f, 0f, 0f, 0.5f), spAnchor, spPos, new Vector2(360f, 190f));
            Transform p = panel.transform;
            speedText = UIFactory.CreateText(p, "Speed", "0", 92, TextAnchor.MiddleRight, Color.white, new Vector2(0f, 1f), new Vector2(10f, -6f), new Vector2(210f, 110f));
            unitText = UIFactory.CreateText(p, "Unit", "km/h", 26, TextAnchor.MiddleLeft, new Color(0.85f, 0.85f, 0.85f), new Vector2(0f, 1f), new Vector2(228f, -62f), new Vector2(110f, 36f));

            Image gearBox = UIFactory.CreateImage(p, "GearBox", UIFactory.Accent, new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(70f, 70f));
            gearText = UIFactory.CreateText(gearBox.transform, "Gear", "N", 46, TextAnchor.MiddleCenter, Color.black, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70f, 70f));
            Shadow s = gearText.GetComponent<Shadow>();
            if (s != null) s.enabled = false;

            transModeText = UIFactory.CreateText(p, "TransMode", "AUTO", 18, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(1f, 1f), new Vector2(-18f, -94f), new Vector2(70f, 24f));
            UIFactory.CreateText(p, "RpmLabel", "RPM", 20, TextAnchor.MiddleLeft, new Color(0.8f, 0.8f, 0.8f), new Vector2(0f, 0f), new Vector2(20f, 50f), new Vector2(80f, 26f));
            rpmText = UIFactory.CreateText(p, "RpmValue", "900", 20, TextAnchor.MiddleRight, new Color(0.85f, 0.85f, 0.85f), new Vector2(1f, 0f), new Vector2(-20f, 50f), new Vector2(120f, 26f));
            Image rpmBg = UIFactory.CreateImage(p, "RpmBg", new Color(1f, 1f, 1f, 0.15f), new Vector2(0f, 0f), new Vector2(20f, 24f), new Vector2(320f, 16f));
            RectTransform fill = UIFactory.CreateRect(rpmBg.transform, "RpmFill", Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            rpmFillImage = fill.gameObject.AddComponent<Image>();
            rpmFillImage.color = Color.white;
            rpmFillImage.raycastTarget = false;
            rpmFill = fill;
        }

        /// <summary>The rotating minimap image (its parent is the round mask): radar blips are drawn over it.</summary>
        public RectTransform MiniMapRect { get { return miniMapRect; } }
        public float MiniMapPixelsPerMeter { get { return MiniMapSize / MiniMapViewMeters; } }
        public float MiniMapRadius { get { return MiniMapSize * 0.5f; } }

        void BuildMinimap(Transform root)
        {
            Vector2 mmAnchor = TouchLayout ? new Vector2(0f, 1f) : new Vector2(0f, 0f);
            Vector2 mmPos = TouchLayout ? new Vector2(24f, -135f) : new Vector2(30f, 30f);
            Image mask = UIFactory.CreateImage(root, "Minimap", new Color(0.1f, 0.12f, 0.1f, 1f), mmAnchor, mmPos, new Vector2(MiniMapSize, MiniMapSize), UIFactory.CircleSprite);
            var m = mask.gameObject.AddComponent<Mask>();
            m.showMaskGraphic = true;

            RectTransform mapRt = UIFactory.CreateRect(mask.transform, "Map", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * MiniMapSize * 1.42f);
            miniMap = mapRt.gameObject.AddComponent<RawImage>();
            miniMap.raycastTarget = false;
            miniMap.texture = world.MinimapTexture;
            miniMapRect = mapRt;

            UIFactory.CreateImage(root, "MinimapRing", new Color(0f, 0f, 0f, 0.8f), mmAnchor, mmPos, new Vector2(MiniMapSize, MiniMapSize), UIFactory.RingSprite);
            Image arrow = UIFactory.CreateImage(mask.transform, "PlayerArrow", UIFactory.Accent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26f, 26f), UIFactory.ArrowSprite);
            arrow.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            arrow.rectTransform.anchoredPosition = Vector2.zero;

            Text n = UIFactory.CreateText(mask.transform.parent, "North", "N", 24, TextAnchor.MiddleCenter, Color.white, mmAnchor, Vector2.zero, new Vector2(30f, 30f));
            northMarker = n.rectTransform;
            northMarker.pivot = new Vector2(0.5f, 0.5f);
        }

        WorldMapView mapView;

        void BuildFullMap(Transform root)
        {
            Image dim = UIFactory.CreatePanel(root, "FullMap", new Color(0f, 0f, 0f, 0.82f));
            fullMap = dim.gameObject;
            // its own layer above the rest of the HUD (cash, wanted stars, radar, help panel)
            Canvas mapCanvas = fullMap.AddComponent<Canvas>();
            mapCanvas.overrideSorting = true;
            mapCanvas.sortingOrder = 30;
            fullMap.AddComponent<GraphicRaycaster>();

            // Viewport (clips the zoomed map), sea-coloured so panning past the coast still looks right
            Image vpImg = UIFactory.CreateImage(dim.transform, "Viewport", new Color(0.07f, 0.24f, 0.45f), new Vector2(0.5f, 0.5f), new Vector2(-195f, -26f), new Vector2(1490f, 970f));
            vpImg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            vpImg.rectTransform.anchoredPosition = new Vector2(-195f, -26f);
            vpImg.gameObject.AddComponent<RectMask2D>();
            RectTransform vp = vpImg.rectTransform;

            RectTransform mapRt = UIFactory.CreateRect(vp, "Map", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * FullMapSize);
            var raw = mapRt.gameObject.AddComponent<RawImage>();
            raw.texture = world.MinimapTexture;
            raw.raycastTarget = false;
            fullMapRect = mapRt;

            mapView = gameObject.AddComponent<WorldMapView>();
            mapView.Build(vp, mapRt, FullMapSize, world);

            Image carMarker = UIFactory.CreateImage(mapRt, "CarMarker", new Color(0.95f, 0.15f, 0.12f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(18f, 18f));
            carMarker.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            Text carLabel = UIFactory.CreateText(carMarker.transform, "CarLabel", "<b>YOUR CAR</b>", 13, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, 16f), new Vector2(110f, 20f));
            carLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            fullMapCarMarker = carMarker.rectTransform;
            mapView.Track(fullMapCarMarker);

            Image marker = UIFactory.CreateImage(mapRt, "Marker", UIFactory.Accent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34f, 34f), UIFactory.ArrowSprite);
            marker.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            fullMapMarker = marker.rectTransform;
            mapView.Track(fullMapMarker);
            Text youLabel = UIFactory.CreateText(marker.transform, "You", "<b>YOU</b>", 14, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(0.5f, 0.5f), new Vector2(0f, -24f), new Vector2(60f, 20f));
            youLabel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            youMarkerLabel = youLabel.rectTransform;

            UIFactory.CreateText(dim.transform, "Title", "<b>WORLD MAP</b>   Scroll / + - : zoom    Drag / arrows: move    Click: GPS    Right-click: clear    M: close", 22, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 1f), new Vector2(-195f, -14f), new Vector2(1490f, 34f)).supportRichText = true;

            BuildMapLegend(dim.transform);
            fullMap.SetActive(false);
        }

        RectTransform youMarkerLabel;

        static readonly ServiceKind[] LegendKinds =
        {
            ServiceKind.Nightclub, ServiceKind.Restaurant, ServiceKind.Store, ServiceKind.Mall, ServiceKind.Clothing, ServiceKind.GunShop,
            ServiceKind.Hospital, ServiceKind.Police, ServiceKind.Bank, ServiceKind.Hotel, ServiceKind.RealEstate,
            ServiceKind.Garage, ServiceKind.GasStation, ServiceKind.CarDealer,
        };

        void BuildMapLegend(Transform parent)
        {
            Image panel = UIFactory.CreateImage(parent, "Legend", new Color(0.04f, 0.05f, 0.07f, 0.94f), new Vector2(0.5f, 0.5f), new Vector2(760f, -26f), new Vector2(370f, 970f));
            panel.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            panel.rectTransform.anchoredPosition = new Vector2(760f, -26f);
            Transform t = panel.transform;
            UIFactory.CreateText(t, "LegendTitle", "<b>PLACES</b>  <size=15><color=#AAAAAA>click = GPS to nearest</color></size>", 24, TextAnchor.MiddleLeft, UIFactory.Accent, new Vector2(0f, 1f), new Vector2(18f, -10f), new Vector2(345f, 34f)).supportRichText = true;

            float y = -52f;
            foreach (ServiceKind k in LegendKinds)
            {
                int count = 0;
                foreach (ServicePoint sp in Services.All) if (sp.Kind == k) count++;
                ServiceKind kind = k;
                Button row = UIFactory.CreateButton(t, "", new Vector2(0f, 1f), new Vector2(185f, y - 17f), new Vector2(350f, 36f), () => { if (mapView != null) mapView.RouteToNearest(kind); }, 16);
                ColorBlock cb = row.colors;
                cb.normalColor = new Color(1f, 1f, 1f, 0.04f);
                cb.highlightedColor = new Color(1f, 0.6f, 0.1f, 0.45f);
                row.colors = cb;
                Image dot = UIFactory.CreateImage(row.transform, "Dot", WorldMapView.KindColor(k), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(26f, 26f), UIFactory.CircleSprite);
                dot.rectTransform.pivot = new Vector2(0f, 0.5f);
                dot.rectTransform.anchoredPosition = new Vector2(8f, 0f);
                string g = WorldMapView.KindGlyph(k);
                Text gt = UIFactory.CreateText(dot.transform, "G", "<b>" + g + "</b>", g.Length > 1 ? 11 : 16, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26f, 26f));
                gt.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                gt.supportRichText = true;
                Text nt = UIFactory.CreateText(row.transform, "N", WorldMapView.KindLegend(k) + "  <color=#888888>(" + count + ")</color>", 17,
                    TextAnchor.MiddleLeft, k == ServiceKind.Nightclub ? new Color(1f, 0.6f, 1f) : Color.white, new Vector2(0f, 0.5f), new Vector2(44f, 0f), new Vector2(300f, 30f));
                nt.rectTransform.pivot = new Vector2(0f, 0.5f);
                nt.supportRichText = true;
                y -= 40f;
            }

            y -= 8f;
            UIFactory.CreateText(t, "MapKey", "<b>MAP</b>", 20, TextAnchor.MiddleLeft, UIFactory.Accent, new Vector2(0f, 1f), new Vector2(18f, y), new Vector2(330f, 28f)).supportRichText = true;
            y -= 32f;
            string[] names = { "You (arrow)", "Your parked car", "GPS route / flag", "Highway", "Road / street", "Forest", "Water", "Mountains", "Beach / desert" };
            Color[] cols =
            {
                UIFactory.Accent, new Color(0.95f, 0.15f, 0.12f), new Color(0.78f, 0.36f, 1f), new Color(0.98f, 0.82f, 0.35f), new Color(0.95f, 0.95f, 0.93f),
                new Color(0.11f, 0.30f, 0.13f), new Color(0.18f, 0.48f, 0.74f), new Color(0.50f, 0.46f, 0.38f), new Color(0.86f, 0.78f, 0.56f),
            };
            for (int i = 0; i < names.Length; i++)
            {
                UIFactory.CreateImage(t, "Swatch" + i, cols[i], new Vector2(0f, 1f), new Vector2(22f, y - 4f), new Vector2(26f, 16f));
                UIFactory.CreateText(t, "Item" + i, names[i], 16, TextAnchor.MiddleLeft, Color.white, new Vector2(0f, 1f), new Vector2(60f, y), new Vector2(290f, 26f));
                y -= 27f;
            }
            y -= 6f;
            UIFactory.CreateText(t, "Houses", "<color=#9EE09E>Every house can be entered: walk to its front door and press E.</color>", 15, TextAnchor.UpperLeft, Color.white, new Vector2(0f, 1f), new Vector2(18f, y), new Vector2(335f, 44f)).supportRichText = true;
        }

        void BuildControlsPanel(Transform root)
        {
            Image panel = UIFactory.CreateImage(root, "Controls", new Color(0f, 0f, 0f, 0.55f), new Vector2(1f, 1f), new Vector2(-30f, -30f), new Vector2(460f, 690f));
            controlsPanel = panel.gameObject;
            hintText = UIFactory.CreateText(panel.transform, "Text",
                "<b>CONTROLS</b>\n" +
                "W / S / A / D     Drive / Walk\n" +
                "Space             Handbrake / Jump (foot)\n" +
                "Left Shift        Sprint (on foot)\n" +
                "F                 Enter / Exit car (any car)\n" +
                "G                 Auto / Manual gear\n" +
                "E / Q             Gear Up / Down\n" +
                "C                 Change camera\n" +
                "Mouse             Look around\n" +
                "R                 Reset / Reload (gun out)\n" +
                "1 / 2 / 3         Pistol / Rifle / Shotgun\n" +
                "4 / 5             RPG launcher / Grenade\n" +
                "X                 Holster gun\n" +
                "E (on foot)       Enter any shop / house\n" +
                "Enter (in car)    Garage / Fuel / Dealer\n" +
                "J / B / T         Phone / Radio / Talk\n" +
                "Z (on foot)       Lie down & crawl / get up\n" +
                "Left / Right Mouse  Fire / Aim\n" +
                "L                 Headlights\n" +
                "H                 Horn\n" +
                "M                 World map (scroll = zoom)\n" +
                "Esc               Pause / Settings\n" +
                "Tank/Jet/Heli     LMB / RMB = weapons\n" +
                "F9                Cheat: money & guns\n" +
                "F1                Show / hide this help",
                20, TextAnchor.UpperLeft, Color.white, new Vector2(0f, 1f), new Vector2(20f, -16f), new Vector2(430f, 670f));
            hintText.supportRichText = true;
        }

        void HideControls()
        {
            if (controlsPanel != null) controlsPanel.SetActive(false);
        }

        public void ShowMessage(string text, float seconds)
        {
            if (mapView != null && FullMapOpen) mapView.Status(text);
            if (messageText == null) return;
            messageText.text = text;
            messageText.color = Color.white;
            messageTimer = seconds;
        }

        void Update()
        {
            if (car == null) return;
            float udt = Time.unscaledDeltaTime;

            if (!PauseMenu.IsPaused)
            {
                if (GameInput.MapPressed)
                {
                    fullMap.SetActive(!fullMap.activeSelf);
                    if (fullMap.activeSelf && controlsPanel != null) controlsPanel.SetActive(false);
                }
                if (GameInput.HelpPressed) controlsPanel.SetActive(!controlsPanel.activeSelf);
            }

            bool onFoot = GameInput.IsOnFoot && character != null;
            Rideable ride = RideSystem.Current;
            if (ride != null)
            {
                int rs = Mathf.RoundToInt(ride.SpeedMs * (GameSettings.UseMph ? 2.23694f : 3.6f));
                if (rs != lastSpeed) { lastSpeed = rs; speedText.text = rs.ToString(); }
                unitText.text = GameSettings.SpeedUnit;
                if (lastGear != "RIDE" + ride.Title) { lastGear = "RIDE" + ride.Title; gearText.text = ride.Title.Substring(0, 1).ToUpperInvariant(); }
                PlaneController plane = ride as PlaneController;
                if (transModeText != null) transModeText.text = plane != null ? (plane.Airborne ? "ALT " + Mathf.RoundToInt(plane.Altitude) + " m" : "GROUND") : ride.Title.ToUpperInvariant();
                if (rpmText != null) rpmText.text = "";
                rpmFill.anchorMax = new Vector2(Mathf.Clamp01(ride.SpeedMs / (plane != null ? 150f : 24f)), 1f);
                rpmFill.offsetMin = Vector2.zero;
                rpmFill.offsetMax = Vector2.zero;
            }
            else if (onFoot)
            {
                int footSpd = Mathf.RoundToInt(character.PlanarSpeed);
                if (footSpd != lastSpeed)
                {
                    lastSpeed = footSpd;
                    speedText.text = footSpd.ToString();
                }
                unitText.text = "m/s";
                if (lastGear != "FOOT")
                {
                    lastGear = "FOOT";
                    gearText.text = "F";
                }
                if (transModeText != null) transModeText.text = "FOOT";
                if (rpmText != null) rpmText.text = character.PlanarSpeed > 5.5f ? "RUN" : "WALK";
                rpmFill.anchorMax = new Vector2(Mathf.Clamp01(character.PlanarSpeed / 8.5f), 1f);
                rpmFill.offsetMin = Vector2.zero;
                rpmFill.offsetMax = Vector2.zero;
                rpmFillImage.color = UIFactory.Accent;
            }
            else
            {
                // speed & gear
                float kmh = car.SpeedKmh;
                int shown = GameSettings.UseMph ? Mathf.RoundToInt(kmh * 0.621371f) : Mathf.RoundToInt(kmh);
                if (shown != lastSpeed)
                {
                    lastSpeed = shown;
                    speedText.text = shown.ToString();
                }
                unitText.text = GameSettings.SpeedUnit;
                string gear = car.GearLabel;
                if (gear != lastGear)
                {
                    lastGear = gear;
                    gearText.text = gear;
                }
                if (transModeText != null) transModeText.text = car.ManualTransmission ? "MAN" : "AUTO";
                if (rpmText != null) rpmText.text = Mathf.RoundToInt(car.EngineRpm).ToString();
                float rpm01 = Mathf.Clamp01(car.EngineRpm / car.maxRpm);
                rpmFill.anchorMax = new Vector2(rpm01, 1f);
                rpmFill.offsetMin = Vector2.zero;
                rpmFill.offsetMax = Vector2.zero;
                rpmFillImage.color = rpm01 > 0.86f ? new Color(1f, 0.25f, 0.2f) : Color.Lerp(Color.white, UIFactory.Accent, rpm01);
            }

            // minimap tracks active avatar (car or character on foot)
            Transform tracked = ride != null ? ride.transform : (onFoot ? character.transform : car.transform);
            Vector3 p = tracked.position;
            float yaw = tracked.eulerAngles.y;
            float uvSize = MiniMapViewMeters * 1.42f / WorldGenerator.MapSize;
            float u = (p.x + WorldGenerator.Half) / WorldGenerator.MapSize;
            float v = (p.z + WorldGenerator.Half) / WorldGenerator.MapSize;
            miniMap.uvRect = new Rect(u - uvSize * 0.5f, v - uvSize * 0.5f, uvSize, uvSize);
            miniMapRect.localEulerAngles = new Vector3(0f, 0f, yaw);
            float na = (90f + yaw) * Mathf.Deg2Rad;
            float nr = MiniMapSize * 0.5f - 16f;
            float cx = TouchLayout ? 24f + MiniMapSize * 0.5f : 30f + MiniMapSize * 0.5f;
            float cy = TouchLayout ? -135f - MiniMapSize * 0.5f : 30f + MiniMapSize * 0.5f;
            northMarker.anchoredPosition = new Vector2(cx + Mathf.Cos(na) * nr, cy + Mathf.Sin(na) * nr);

            if (gps != null) gps.Tick(p, fullMap.activeSelf);

            if (mapView != null) mapView.Tick(fullMap.activeSelf, p);
            if (fullMap.activeSelf)
            {
                fullMapMarker.anchoredPosition = new Vector2((u - 0.5f) * FullMapSize, (v - 0.5f) * FullMapSize);
                fullMapMarker.localEulerAngles = new Vector3(0f, 0f, -yaw);
                if (youMarkerLabel != null) youMarkerLabel.localEulerAngles = new Vector3(0f, 0f, yaw);
                if (fullMapCarMarker != null)
                {
                    Vector3 cpos = car.transform.position;
                    fullMapCarMarker.gameObject.SetActive(onFoot);
                    fullMapCarMarker.anchoredPosition = new Vector2(cpos.x / WorldGenerator.MapSize * FullMapSize, cpos.z / WorldGenerator.MapSize * FullMapSize);
                }
            }

            // clock / weather / location
            string clock = DayNightCycle.Instance != null ? DayNightCycle.Instance.ClockText : "--:--";
            string weather = WeatherSystem.Instance != null ? WeatherSystem.Instance.StateName : "";
            clockText.text = clock + "   " + weather + (car.HeadlightsOn ? "   Lights ON" : "");
            locationTimer -= udt;
            if (locationTimer <= 0f)
            {
                locationTimer = 0.5f;
                locationText.text = DescribeLocation(p);
                if (gps != null && gps.HasWaypoint && gps.RouteMeters > 0f)
                    locationText.text += "   <color=#C77DFF>GPS " + (gps.RouteMeters >= 1000f ? (gps.RouteMeters / 1000f).ToString("0.0") + " km" : Mathf.RoundToInt(gps.RouteMeters) + " m") + "</color>";
            }

            // fps
            fpsAccum += udt;
            fpsFrames++;
            fpsTimer -= udt;
            if (fpsTimer <= 0f)
            {
                fpsText.text = GameSettings.ShowFps ? Mathf.RoundToInt(fpsFrames / Mathf.Max(0.001f, fpsAccum)) + " FPS" : "";
                fpsTimer = 0.5f;
                fpsAccum = 0f;
                fpsFrames = 0;
            }

            // messages
            if (messageTimer > 0f)
            {
                messageTimer -= udt;
                Color c = messageText.color;
                c.a = Mathf.Clamp01(messageTimer * 2f);
                messageText.color = c;
                if (messageTimer <= 0f) messageText.text = "";
            }

            // flipped / stuck hint & enter-car prompt
            bool stuck = !onFoot && (car.IsFlipped || (!car.IsGrounded && car.SpeedKmh < 1f));
            flipTimer = stuck ? flipTimer + Time.deltaTime : 0f;
            bool showFlip = flipTimer > 2f;
            if (flipText.gameObject.activeSelf != showFlip) flipText.gameObject.SetActive(showFlip);

            if (interactText != null)
            {
                VehicleInteraction vi = VehicleInteraction.Instance;
                bool own = onFoot && vi != null && vi.CanEnterNearbyCar;
                bool other = onFoot && vi != null && !own && vi.TakeableCar != null;
                bool showEnter = own || other;
                if (showEnter && !TouchLayout)
                {
                    string want = own ? "Press  F  to open door & enter car" : "Press  F  to take this car";
                    if (interactText.text != want) interactText.text = want;
                }
                if (interactText.gameObject.activeSelf != showEnter) interactText.gameObject.SetActive(showEnter);
            }
        }

        string DescribeLocation(Vector3 p)
        {
            if (world == null) return "Open Green Plains";
            RoadPath road = null;
            int idx;
            float rd;
            if (world.IsNearVilla(p.x, p.z, 8f)) return "Tuscan Villa";
            if (world.IsInDowntownPlaza(p.x, p.z, 4f)) return "Downtown Skyline";
            if (world.IsNearInterchange(p.x, p.z, 38f)) return "Bridge & Underpass Interchange";
            CityDef city = WorldLayout.CityAt(p.x, p.z, 60f);
            bool onRoad = world.RoadIndex != null && world.RoadIndex.FindNearest(p, 18f, out road, out idx, out rd);
            if (city != null) return WorldLayout.CityTitle(city) + (onRoad ? "  -  " + road.Name : "");
            if (onRoad) return road.Name;
            if (world.IsInColony(p.x, p.z, 0f)) return p.x > -150f ? "Westside Bazaar" : "Westside Colony";
            if (world.IsInForestZone(p.x, p.z, 0f)) return "Pine Ridge Forest";
            if (world.IsInBigForest(p.x, p.z, 0f)) return "Blackwood Forest";
            for (int i = 0; i < world.Lakes.Count; i++)
                if (Vector2.Distance(new Vector2(p.x, p.z), world.Lakes[i].Center) < world.Lakes[i].Radius + 30f) return world.Lakes[i].Name;
            string region = WorldLayout.RegionName(p.x, p.z);
            if (region != null) return region;
            if (world.IsInLake(p.x, p.z, 18f)) return "Lakeside";
            if (p.y > 65f)
            {
                for (int i = 0; i < world.Landmarks.Count; i++)
                    if (world.Landmarks[i].Kind == 2 && Vector2.Distance(new Vector2(p.x, p.z), world.Landmarks[i].Pos) < 340f) return world.Landmarks[i].Name;
                return "Mountains";
            }
            if (p.x > 660f) return "Eastern Highlands";
            if (p.y < 20f) return "Valley";
            return "Open Green Hills";
        }
    }
}
