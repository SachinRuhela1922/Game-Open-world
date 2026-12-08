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
        RectTransform miniMapRect, northMarker;
        GameObject fullMap;
        RectTransform fullMapMarker;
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
        const float FullMapSize = 900f;

        public bool FullMapOpen { get { return fullMap != null && fullMap.activeSelf; } }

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
            interactText = UIFactory.CreateText(root, "InteractPrompt", "Press  F  to open door & enter car", 32, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(900f, 50f));
            interactText.gameObject.SetActive(false);

            BuildControlsPanel(root);
            Invoke("HideControls", 14f);
        }

        void BuildSpeedometer(Transform root)
        {
            Vector2 spAnchor = Application.isMobilePlatform ? new Vector2(1f, 1f) : new Vector2(1f, 0f);
            Vector2 spPos = Application.isMobilePlatform ? new Vector2(-24f, -24f) : new Vector2(-30f, 30f);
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

        void BuildMinimap(Transform root)
        {
            Vector2 mmAnchor = Application.isMobilePlatform ? new Vector2(0f, 1f) : new Vector2(0f, 0f);
            Vector2 mmPos = Application.isMobilePlatform ? new Vector2(24f, -135f) : new Vector2(30f, 30f);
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

        void BuildFullMap(Transform root)
        {
            Image dim = UIFactory.CreatePanel(root, "FullMap", new Color(0f, 0f, 0f, 0.75f));
            fullMap = dim.gameObject;
            RectTransform mapRt = UIFactory.CreateRect(dim.transform, "Map", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * FullMapSize);
            var raw = mapRt.gameObject.AddComponent<RawImage>();
            raw.texture = world.MinimapTexture;
            raw.raycastTarget = false;
            Image marker = UIFactory.CreateImage(mapRt, "Marker", UIFactory.Accent, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(30f, 30f), UIFactory.ArrowSprite);
            marker.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            fullMapMarker = marker.rectTransform;
            UIFactory.CreateText(dim.transform, "Title", "WORLD MAP   (M to close)", 36, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(900f, 50f));

            AddMapLabel(mapRt, "OPEN GREEN PLAINS", Vector2.zero);
            fullMap.SetActive(false);
        }

        void AddMapLabel(RectTransform map, string label, Vector2 world2)
        {
            Vector2 pos = new Vector2((world2.x / WorldGenerator.MapSize) * FullMapSize, (world2.y / WorldGenerator.MapSize) * FullMapSize + 22f);
            Text t = UIFactory.CreateText(map, "Label_" + label, label, 20, TextAnchor.MiddleCenter, Color.white, new Vector2(0.5f, 0.5f), pos, new Vector2(200f, 30f));
            t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            t.rectTransform.anchoredPosition = pos;
        }

        void BuildControlsPanel(Transform root)
        {
            Image panel = UIFactory.CreateImage(root, "Controls", new Color(0f, 0f, 0f, 0.55f), new Vector2(1f, 1f), new Vector2(-30f, -30f), new Vector2(460f, 460f));
            controlsPanel = panel.gameObject;
            hintText = UIFactory.CreateText(panel.transform, "Text",
                "<b>CONTROLS</b>\n" +
                "W / S / A / D     Drive / Walk\n" +
                "Space             Handbrake / Jump (foot)\n" +
                "Left Shift        Sprint (on foot)\n" +
                "F                 Enter / Exit car\n" +
                "G                 Auto / Manual gear\n" +
                "E / Q             Gear Up / Down\n" +
                "C                 Change camera\n" +
                "Mouse             Look around\n" +
                "R                 Reset position\n" +
                "L                 Headlights\n" +
                "H                 Horn\n" +
                "M                 World map\n" +
                "Esc               Pause / Settings\n" +
                "F1                Show / hide this help",
                21, TextAnchor.UpperLeft, Color.white, new Vector2(0f, 1f), new Vector2(20f, -16f), new Vector2(430f, 440f));
            hintText.supportRichText = true;
        }

        void HideControls()
        {
            if (controlsPanel != null) controlsPanel.SetActive(false);
        }

        public void ShowMessage(string text, float seconds)
        {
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
                if (GameInput.MapPressed) fullMap.SetActive(!fullMap.activeSelf);
                if (GameInput.HelpPressed) controlsPanel.SetActive(!controlsPanel.activeSelf);
            }

            bool onFoot = GameInput.IsOnFoot && character != null;
            if (onFoot)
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
            Transform tracked = onFoot ? character.transform : car.transform;
            Vector3 p = tracked.position;
            float yaw = tracked.eulerAngles.y;
            float uvSize = MiniMapViewMeters * 1.42f / WorldGenerator.MapSize;
            float u = (p.x + WorldGenerator.Half) / WorldGenerator.MapSize;
            float v = (p.z + WorldGenerator.Half) / WorldGenerator.MapSize;
            miniMap.uvRect = new Rect(u - uvSize * 0.5f, v - uvSize * 0.5f, uvSize, uvSize);
            miniMapRect.localEulerAngles = new Vector3(0f, 0f, yaw);
            float na = (90f + yaw) * Mathf.Deg2Rad;
            float nr = MiniMapSize * 0.5f - 16f;
            float cx = Application.isMobilePlatform ? 24f + MiniMapSize * 0.5f : 30f + MiniMapSize * 0.5f;
            float cy = Application.isMobilePlatform ? -135f - MiniMapSize * 0.5f : 30f + MiniMapSize * 0.5f;
            northMarker.anchoredPosition = new Vector2(cx + Mathf.Cos(na) * nr, cy + Mathf.Sin(na) * nr);

            if (fullMap.activeSelf)
            {
                fullMapMarker.anchoredPosition = new Vector2((u - 0.5f) * FullMapSize, (v - 0.5f) * FullMapSize);
                fullMapMarker.localEulerAngles = new Vector3(0f, 0f, -yaw);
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
                bool showEnter = onFoot && VehicleInteraction.Instance != null && VehicleInteraction.Instance.CanEnterNearbyCar;
                if (interactText.gameObject.activeSelf != showEnter) interactText.gameObject.SetActive(showEnter);
            }
        }

        string DescribeLocation(Vector3 p)
        {
            if (world == null) return "Open Green Plains";
            RoadPath road;
            int idx;
            float rd;
            if (world.IsNearVilla(p.x, p.z, 8f)) return "Tuscan Villa";
            if (world.IsInDowntownPlaza(p.x, p.z, 4f)) return "Downtown Skyline";
            if (world.IsNearInterchange(p.x, p.z, 38f)) return "Bridge & Underpass Interchange";
            if (world.RoadIndex != null && world.RoadIndex.FindNearest(p, 18f, out road, out idx, out rd)) return road.Name;
            if (world.IsInForestZone(p.x, p.z, 0f)) return "Pine Ridge Forest";
            if (world.IsInLake(p.x, p.z, 18f)) return "Lakeside";
            if (p.y > 65f) return "Mountains";
            if (p.y < 20f) return "Valley";
            return "Open Green Hills";
        }
    }
}
