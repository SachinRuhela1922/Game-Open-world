using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// The Grand Hotel's "extra service": a date who waits in your suite. You win her over with talk,
    /// compliments and champagne (a mood meter), then can slow dance, hug, kiss her on the lips or the neck,
    /// and both change into swimwear for the rooftop pool. The intimate moments are short cinematics:
    /// both bodies are posed (lean, head tilt) and the arms reach the partner with IK.
    /// </summary>
    public class HotelDate : MonoBehaviour
    {
        public static HotelDate Instance { get; private set; }
        public const int Price = 500;
        public const int MaxMood = 5;

        public enum Act { Dance, Hug, Kiss, NeckKiss }

        GrandHotel h;
        public bool Booked { get; private set; }
        public string GirlName { get; private set; }
        public int Mood { get; private set; }
        public bool Swimwear { get; private set; }
        public NpcWalker Girl { get; private set; }
        /// <summary>A cinematic / outfit change is playing (the hotel leaves the controls alone).</summary>
        public bool Busy { get; private set; }
        /// <summary>The player stands next to her (E talks to her).</summary>
        public bool Near { get; private set; }
        public string Playing { get; private set; }
        int room;
        float promptCd;
        Color swimColor;
        readonly List<Renderer> hiddenOnPlayer = new List<Renderer>();
        readonly Dictionary<Renderer, Material[]> girlClothes = new Dictionary<Renderer, Material[]>();
        readonly DateBrain brain = new DateBrain();

        static readonly string[] Names = { "Sofia", "Aaliyah", "Riya", "Elena", "Mia", "Zara", "Naina", "Isabella", "Kiara", "Leah" };
        static readonly string[] Talk =
        {
            "{0}: \"So you're the one who booked the best suite in Redstone?\"",
            "{0}: \"I grew up by the sea in Viceholow. The desert sunsets here are something else.\"",
            "{0}: \"You drive fast cars, don't you? I can tell.\"",
            "{0}: \"Tell me something nobody knows about you...\"",
            "{0}: \"The rooftop pool is open all night, you know.\"",
        };
        static readonly string[] Compliments =
        {
            "You: \"You look stunning tonight.\"   {0} smiles.",
            "You: \"I love your laugh.\"   {0} blushes.",
            "You: \"Best decision I made today was booking this date.\"   {0} laughs.",
        };

        public static HotelDate Get(GrandHotel hotel)
        {
            if (Instance == null)
            {
                Instance = hotel.gameObject.AddComponent<HotelDate>();
                Instance.h = hotel;
            }
            return Instance;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        class DateBrain : NpcBrain
        {
            public bool Face = true;
            public override bool Drive(NpcWalker w, float dt, ref Vector3 move, ref float wantSpeed)
            {
                Transform p = VehicleInteraction.Instance != null ? VehicleInteraction.Instance.PlayerTransform : null;
                if (Face && p != null)
                {
                    Vector3 to = p.position - w.transform.position;
                    to.y = 0f;
                    if (to.sqrMagnitude < 64f && to.sqrMagnitude > 0.01f)
                        w.transform.rotation = Quaternion.RotateTowards(w.transform.rotation, Quaternion.LookRotation(to), 120f * dt);
                }
                wantSpeed = 0f;
                return true;
            }
        }

        // ------------------------------------------------------------------ booking

        public void BookDate()
        {
            if (h.BookedNumber == 0) { Msg("Book a suite first."); return; }
            EndDate(false);
            Booked = true;
            room = h.BookedNumber;
            GirlName = Names[Random.Range(0, Names.Length)];
            Mood = 1;
            Swimwear = false;
            Color[] sw = { new Color(0.85f, 0.08f, 0.12f), new Color(0.05f, 0.62f, 0.68f), new Color(0.06f, 0.06f, 0.07f), new Color(0.95f, 0.45f, 0.35f), new Color(0.55f, 0.15f, 0.6f) };
            swimColor = sw[Random.Range(0, sw.Length)];
            Msg(GirlName + " will be waiting for you in suite " + room + " (floor " + h.BookedFloor + ").  Walk up to her and press E.");
        }

        /// <summary>Ends the date: she leaves, the player's outfit comes back.</summary>
        public void EndDate(bool say)
        {
            if (say && Booked) Msg(GirlName + " kisses you on the cheek: \"Goodnight... call me again.\"");
            if (Girl != null && NpcManager.Instance != null) NpcManager.Instance.Despawn(Girl);
            Girl = null;
            girlClothes.Clear();
            foreach (Renderer r in hiddenOnPlayer) if (r != null) r.enabled = true;
            hiddenOnPlayer.Clear();
            Booked = false;
            Near = false;
            Swimwear = false;
        }

        Vector3 WaitSpot { get { return h.RoomPoint(room, 0.6f, 0.05f, 6.6f); } }

        // ------------------------------------------------------------------ per frame

        void Update()
        {
            promptCd -= Time.deltaTime;
            Near = false;
            if (!Booked || h == null) return;
            if (h.BookedNumber != room) { EndDate(false); return; }
            VehicleInteraction vi = VehicleInteraction.Instance;
            if (vi == null || vi.PlayerTransform == null) return;
            Vector3 p = vi.PlayerTransform.position;
            Vector3 spot = WaitSpot;

            // she turns up when you come to your floor, and leaves if you go far away
            if (Girl == null && NpcManager.Instance != null && Mathf.Abs(p.y - spot.y) < 3f && Flat(p, spot) < 30f)
            {
                Physics.SyncTransforms();
                Girl = NpcManager.Instance.SpawnScriptedModel(spot, h.RoomRotation(room) * Quaternion.Euler(0f, 180f, 0f), brain, "girl");
                if (Girl != null)
                {
                    Girl.PinY = spot.y - 0.05f;
                    Girl.DebugHold(spot, Girl.transform.rotation);
                    Girl.name = "Date_" + GirlName;
                    if (Swimwear) DressSwim(true);
                }
            }
            else if (Girl != null && (p - spot).sqrMagnitude > 250f * 250f)
            {
                NpcManager.Instance.Despawn(Girl);
                Girl = null;
                girlClothes.Clear();
            }

            if (Busy || Girl == null || PauseMenu.IsPaused || GameMenu.IsOpen || Time.frameCount == GameMenu.ClosedFrame) return;
            if (!vi.IsOnFoot || vi.IsTransitioning) return;
            Vector3 g = Girl.transform.position;
            if (Flat(p, g) > 1.9f || Mathf.Abs(p.y - g.y) > 1.5f) return;
            Near = true;
            if (promptCd <= 0f && HUD.Instance != null)
            {
                HUD.Instance.ShowMessage("Press  E  to talk to " + GirlName + "      " + Hearts(), 0.35f);
                promptCd = 0.25f;
            }
            if (GameInput.HouseDoorPressed) OpenMenu();
        }

        static float Flat(Vector3 a, Vector3 b) { return new Vector2(a.x - b.x, a.z - b.z).magnitude; }

        string Hearts()
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < MaxMood; i++) sb.Append(i < Mood ? "♥" : "♡");
            return sb.ToString();
        }

        void Bump(int by, string line)
        {
            Mood = Mathf.Clamp(Mood + by, 0, MaxMood);
            Msg(line + "      " + Hearts());
        }

        // ------------------------------------------------------------------ the menu

        void OpenMenu()
        {
            var items = new List<GameMenu.Item>
            {
                new GameMenu.Item { Label = "Talk with her", KeepOpen = false, Act = () => Bump(1, string.Format(Talk[Random.Range(0, Talk.Length)], GirlName)) },
                new GameMenu.Item { Label = "Compliment her", KeepOpen = false, Act = () => Bump(1, string.Format(Compliments[Random.Range(0, Compliments.Length)], GirlName)) },
                new GameMenu.Item { Label = "Pour two glasses of champagne", Price = 50, KeepOpen = false, Act = () => Bump(1, "Cheers!  " + GirlName + " clinks her glass with yours.") },
                Gated("Slow dance with her", 2, () => StartCoroutine(Play(Act.Dance, 10f))),
                Gated("Hug her", 2, () => StartCoroutine(Play(Act.Hug, 6.5f))),
                Gated("Kiss her on the lips", 3, () => StartCoroutine(Play(Act.Kiss, 7f))),
                Gated("Kiss her neck", 4, () => StartCoroutine(Play(Act.NeckKiss, 7f))),
            };
            if (!Swimwear) items.Add(Gated("Change into swimwear (rooftop pool)", 3, () => StartCoroutine(ChangeClothes())));
            else items.Add(new GameMenu.Item { Label = "Back into your evening clothes", KeepOpen = false, Act = () => StartCoroutine(ChangeClothes()) });
            items.Add(new GameMenu.Item { Label = "Say goodnight", KeepOpen = false, Act = () => EndDate(true) });
            GameMenu.Open(GirlName.ToUpperInvariant() + "     " + Hearts(), items);
        }

        GameMenu.Item Gated(string label, int need, System.Action act)
        {
            bool ok = Mood >= need;
            return new GameMenu.Item
            {
                Label = ok ? label : label + "   (she needs " + (need - Mood) + " more ♥)",
                Enabled = () => Mood >= need,
                KeepOpen = false,
                Act = act,
            };
        }

        // ------------------------------------------------------------------ cinematics

        /// <summary>Starts a moment right away (automated checks).</summary>
        public void DebugPlay(Act a, float seconds) { StartCoroutine(Play(a, seconds)); }
        public void DebugSetMood(int m) { Mood = Mathf.Clamp(m, 0, MaxMood); }
        public void DebugChange() { StartCoroutine(ChangeClothes()); }
        /// <summary>Automated checks place the camera themselves.</summary>
        public static bool DebugCamFree;

        IEnumerator Play(Act a, float dur)
        {
            VehicleInteraction vi = VehicleInteraction.Instance;
            if (Girl == null || vi == null || vi.Player == null) yield break;
            Busy = true;
            Playing = a.ToString();
            PlayerCharacterController me = vi.Player, her = Girl.Body;
            brain.Face = false;

            Quaternion rr = h.RoomRotation(room);
            Vector3 c = h.RoomPoint(room, 0.4f, 0.05f, 6.0f);
            float d = a == Act.Kiss ? 0.30f : a == Act.Dance ? 0.34f : 0.28f;
            Vector3 axis0 = rr * Vector3.right;
            vi.PlaceOnFootAt(c - axis0 * d * 0.5f, Quaternion.LookRotation(axis0));
            yield return null;
            me.ControlEnabled = false;
            float floorY = me.transform.position.y;
            HidePlayerBits(me, true);

            CarCameraController cam = CarCameraController.Instance;
            if (cam != null) cam.enabled = false;
            Camera mc = Camera.main;
            string[] lines =
            {
                a == Act.Dance ? "You and " + GirlName + " sway slowly to the music..." :
                a == Act.Hug ? "You pull " + GirlName + " into a warm hug." :
                a == Act.Kiss ? "You lean in... and kiss " + GirlName + " softly on the lips." :
                "You kiss " + GirlName + "'s neck - she closes her eyes and laughs softly.",
            };
            Msg(lines[0]);

            float t = 0f, spin = 0f;
            while (t < dur)
            {
                float dt = Time.deltaTime;
                t += dt;
                if (Girl == null) break;
                float w = Mathf.Clamp01(Mathf.Min(t / 1.1f, (dur - t) / 1.1f));
                if (a == Act.Dance) spin += dt * 14f;
                Vector3 axis = Quaternion.Euler(0f, spin, 0f) * axis0;
                Vector3 pm = c - axis * d * 0.5f, pf = c + axis * d * 0.5f;
                if (a == Act.NeckKiss) pm -= Vector3.Cross(Vector3.up, axis) * 0.07f;
                pm.y = floorY; pf.y = floorY;
                me.transform.SetPositionAndRotation(pm, Quaternion.LookRotation(axis));
                Girl.PinY = floorY;
                Girl.DebugHold(pf, Quaternion.LookRotation(-axis));
                Pose(a, me, her, pm, pf, axis, w, t, Girl.Height);

                if (mc != null && !DebugCamFree)
                {
                    // slow orbit around the couple, from the side
                    float ang = 90f + Mathf.Sin(t * 0.35f) * 32f;
                    Vector3 side = Quaternion.Euler(0f, ang, 0f) * axis0;
                    float dist = a == Act.Dance ? 2.6f : 1.9f;
                    Vector3 look = c + Vector3.up * (a == Act.Dance ? 1.25f : 1.52f) + (c.y - c.y) * Vector3.up;
                    look.y = floorY + (a == Act.Dance ? 1.25f : 1.52f);
                    mc.transform.position = look + side * dist + Vector3.up * 0.12f;
                    mc.transform.rotation = Quaternion.LookRotation(look - mc.transform.position);
                }
                yield return null;
            }
            me.EmbraceWeight = 0f;
            if (her != null) her.EmbraceWeight = 0f;
            me.ControlEnabled = true;
            if (!Swimwear) HidePlayerBits(me, false);
            if (cam != null) { cam.enabled = true; cam.SnapBehind(); }
            brain.Face = true;
            Busy = false;
            Playing = null;
            string after = a == Act.Dance ? GirlName + ": \"You're a better dancer than you look!\"" :
                           a == Act.Hug ? GirlName + " holds on a little longer." :
                           a == Act.Kiss ? GirlName + " smiles: \"...again?\"" :
                           GirlName + " whispers: \"That tickles...\"";
            Bump(1, after);
        }

        /// <summary>Sets both bodies' embrace pose for this frame.</summary>
        static void Pose(Act a, PlayerCharacterController me, PlayerCharacterController her, Vector3 pm, Vector3 pf, Vector3 fwd, float w, float t, float herHeight)
        {
            Vector3 up = Vector3.up;
            Vector3 side = Vector3.Cross(up, fwd).normalized;     // the player's right = her left
            float hm = me.BodyHeight, hf = herHeight > 0.5f ? herHeight : 1.65f;
            float dist = Vector3.Distance(new Vector3(pm.x, 0f, pm.z), new Vector3(pf.x, 0f, pf.z));
            float tilt = Mathf.Atan2((hm - hf) * 0.93f, Mathf.Max(0.2f, dist)) * Mathf.Rad2Deg * 0.5f;

            me.EmbraceWeight = w;
            me.EmbLHandOn = me.EmbRHandOn = true;
            me.EmbAimOn = true;
            me.EmbHipRoll = 0f; me.EmbKnee = 4f; me.EmbSpineYaw = 0f;
            Vector3 mShoulder = pm + up * hm * 0.8f;
            me.EmbLPole = mShoulder - side * 0.6f - up * 0.45f - fwd * 0.1f;
            me.EmbRPole = mShoulder + side * 0.6f - up * 0.45f - fwd * 0.1f;
            if (her == null) return;
            her.EmbraceWeight = w;
            her.EmbLHandOn = her.EmbRHandOn = true;
            her.EmbAimOn = true;
            // by default the fingers curl round the partner: towards the middle of their back
            Vector3 herBack = pf + fwd * 0.16f, hisBack = pm - fwd * 0.16f;
            her.EmbHipRoll = 0f; her.EmbKnee = 6f; her.EmbSpineYaw = 0f;
            Vector3 fShoulder = pf + up * hf * 0.8f;
            // her left is +side, her right is -side
            her.EmbLPole = fShoulder + side * 0.6f - up * 0.45f + fwd * 0.1f;
            her.EmbRPole = fShoulder - side * 0.6f - up * 0.45f + fwd * 0.1f;
            float breathe = Mathf.Sin(t * 1.4f);

            switch (a)
            {
                case Act.Hug:
                    me.EmbSpinePitch = 9f; me.EmbHeadPitch = 14f + tilt; me.EmbHeadYaw = -32f; me.EmbHeadRoll = 4f;
                    me.EmbLHand = pf + up * hf * 0.68f + fwd * 0.02f - side * 0.17f;
                    me.EmbRHand = pf + up * hf * 0.60f + fwd * 0.03f + side * 0.16f;
                    me.EmbLAim = herBack + up * hf * 0.70f; me.EmbRAim = herBack + up * hf * 0.58f;
                    her.EmbSpinePitch = 8f; her.EmbHeadPitch = -4f - tilt * 0.5f; her.EmbHeadYaw = -34f; her.EmbHeadRoll = 6f;
                    her.EmbLHand = pm + up * hm * 0.78f - fwd * 0.02f + side * 0.18f;
                    her.EmbRHand = pm + up * hm * 0.74f - fwd * 0.03f - side * 0.18f;
                    her.EmbLAim = hisBack + up * hm * 0.79f; her.EmbRAim = hisBack + up * hm * 0.73f;
                    break;
                case Act.Kiss:
                    float k = Mathf.Sin(t * 2.3f) * 2.5f;
                    me.EmbSpinePitch = 8f; me.EmbHeadPitch = 9f + tilt + k; me.EmbHeadYaw = Mathf.Sin(t * 0.8f) * 3f; me.EmbHeadRoll = 15f;
                    me.EmbLHand = pf + up * hf * 0.58f - fwd * 0.03f - side * 0.17f;
                    me.EmbRHand = pf + up * hf * 0.60f - fwd * 0.02f + side * 0.17f;
                    me.EmbLAim = herBack + up * hf * 0.57f; me.EmbRAim = herBack + up * hf * 0.6f;
                    her.EmbSpinePitch = 6f; her.EmbHeadPitch = -11f - tilt - k * 0.6f; her.EmbHeadYaw = -Mathf.Sin(t * 0.8f) * 3f; her.EmbHeadRoll = 13f;
                    her.EmbLHand = pm + up * hm * 0.84f + side * 0.11f;
                    her.EmbRHand = pm + up * hm * 0.85f - side * 0.11f;
                    her.EmbLAim = pm + up * hm * 0.86f - fwd * 0.12f; her.EmbRAim = pm + up * hm * 0.87f - fwd * 0.12f;
                    her.EmbLPole = fShoulder + side * 0.45f - up * 0.6f;
                    her.EmbRPole = fShoulder - side * 0.45f - up * 0.6f;
                    me.EmbLPole = mShoulder - side * 0.5f - up * 0.5f - fwd * 0.25f;
                    me.EmbRPole = mShoulder + side * 0.5f - up * 0.5f - fwd * 0.25f;
                    break;
                case Act.NeckKiss:
                    float n = Mathf.Sin(t * 1.7f) * 3f;
                    me.EmbSpinePitch = 14f; me.EmbHeadPitch = 24f + tilt + n; me.EmbHeadYaw = 44f; me.EmbHeadRoll = -10f; me.EmbSpineYaw = 10f;
                    me.EmbLHand = pf + up * hf * 0.58f - fwd * 0.02f - side * 0.17f;
                    me.EmbRHand = pf + up * hf * 0.68f + fwd * 0.04f + side * 0.15f;
                    me.EmbLAim = herBack + up * hf * 0.57f; me.EmbRAim = herBack + up * hf * 0.70f;
                    her.EmbSpinePitch = -3f; her.EmbHeadPitch = -16f + breathe * 2f; her.EmbHeadYaw = 34f; her.EmbHeadRoll = -22f;
                    her.EmbLHand = pm + up * hm * 0.83f + side * 0.08f - fwd * 0.05f;   // round the back of his neck
                    her.EmbLAim = pm + up * hm * 0.84f - fwd * 0.16f - side * 0.04f;
                    her.EmbRHand = pm + up * hm * 0.76f - side * 0.17f - fwd * 0.02f;   // on his upper back
                    her.EmbRAim = hisBack + up * hm * 0.75f;
                    her.EmbLPole = fShoulder + side * 0.45f - up * 0.6f;
                    her.EmbRPole = fShoulder - side * 0.5f - up * 0.5f;
                    break;
                default: // slow dance: her arms round his neck, his hands on her waist, swaying
                    float sway = Mathf.Sin(t * 1.7f);
                    me.EmbSpinePitch = 4f; me.EmbHeadPitch = 10f + tilt; me.EmbHeadYaw = 0f; me.EmbHeadRoll = sway * 3f;
                    me.EmbHipRoll = sway * 4f; me.EmbKnee = 5f + Mathf.Max(0f, sway) * 8f;
                    me.EmbLHand = pf + up * hf * 0.57f - fwd * 0.02f - side * 0.17f;
                    me.EmbRHand = pf + up * hf * 0.57f - fwd * 0.02f + side * 0.17f;
                    me.EmbLAim = herBack + up * hf * 0.56f; me.EmbRAim = herBack + up * hf * 0.56f;
                    her.EmbSpinePitch = 3f; her.EmbHeadPitch = -9f - tilt; her.EmbHeadYaw = 0f; her.EmbHeadRoll = sway * 4f;
                    her.EmbHipRoll = -sway * 5f; her.EmbKnee = 5f + Mathf.Max(0f, -sway) * 8f;
                    her.EmbLHand = pm + up * hm * 0.83f + side * 0.12f;
                    her.EmbRHand = pm + up * hm * 0.83f - side * 0.12f;
                    her.EmbLAim = pm + up * hm * 0.84f - fwd * 0.13f + side * 0.02f; her.EmbRAim = pm + up * hm * 0.84f - fwd * 0.13f - side * 0.02f;
                    her.EmbLPole = fShoulder + side * 0.45f - up * 0.6f;
                    her.EmbRPole = fShoulder - side * 0.45f - up * 0.6f;
                    break;
            }
        }

        // ------------------------------------------------------------------ swimwear

        IEnumerator ChangeClothes()
        {
            if (Girl == null) yield break;
            Busy = true;
            Playing = "Change";
            bool toSwim = !Swimwear;
            Vector3 back = Girl.transform.position;
            Quaternion rot = Girl.transform.rotation;
            brain.Face = false;
            // she steps into the bathroom to change
            Girl.DebugHold(h.RoomPoint(room, -3.3f, 0.05f, 1.6f), h.RoomRotation(room));
            Msg(toSwim ? GirlName + ": \"Give me a minute... the pool is calling!\"  (she goes to change in the bathroom)"
                       : GirlName + " goes to change back into her evening clothes.");
            yield return new WaitForSeconds(3f);
            DressSwim(toSwim);
            Swimwear = toSwim;
            // you: off with the hat and glasses (the jacket stays on this model)
            VehicleInteraction vi = VehicleInteraction.Instance;
            if (vi != null && vi.Player != null) HidePlayerBits(vi.Player, toSwim);
            Girl.DebugHold(back, rot);
            brain.Face = true;
            Busy = false;
            Playing = null;
            Bump(toSwim ? 1 : 0, toSwim ? GirlName + " is back in her swimsuit: \"Race you to the rooftop pool!\"  (stairs to the top floor)"
                                        : GirlName + " is back in her evening clothes.");
        }

        /// <summary>Off with the player's hat, glasses and face mask (on = hide), or put them back.</summary>
        void HidePlayerBits(PlayerCharacterController me, bool hide)
        {
            if (!hide)
            {
                foreach (Renderer r in hiddenOnPlayer) if (r != null) r.enabled = true;
                hiddenOnPlayer.Clear();
                return;
            }
            foreach (Renderer r in me.GetComponentsInChildren<Renderer>(true))
            {
                if (!r.enabled || hiddenOnPlayer.Contains(r)) continue;
                Mesh m = r is SkinnedMeshRenderer sk ? sk.sharedMesh : (r.GetComponent<MeshFilter>() != null ? r.GetComponent<MeshFilter>().sharedMesh : null);
                string nm = (m != null ? m.name : r.name).ToLowerInvariant();
                if (nm.Contains("hat") || nm.Contains("glasses") || nm.Contains("mask")) { r.enabled = false; hiddenOnPlayer.Add(r); }
            }
        }

        /// <summary>Her top and shorts become swimwear (glossy, swimsuit colour) - or back to the original clothes.</summary>
        void DressSwim(bool on)
        {
            if (Girl == null) return;
            foreach (Renderer r in Girl.GetComponentsInChildren<Renderer>(true))
            {
                Material m0 = r.sharedMaterial;
                if (m0 == null) continue;
                string nm = m0.name.ToLowerInvariant();
                if (!girlClothes.ContainsKey(r))
                {
                    if (!(nm.Contains("t_shirt") || nm.Contains("shirt") || nm.Contains("shorts"))) continue;
                    girlClothes[r] = r.sharedMaterials;
                }
                if (on)
                {
                    bool top = girlClothes[r][0].name.ToLowerInvariant().Contains("shirt");
                    Color c = top ? swimColor : swimColor * 0.92f;
                    c.a = 1f;
                    r.sharedMaterial = MaterialLibrary.Lit("DateSwim_" + (top ? "Top_" : "Bottom_") + ColorUtility.ToHtmlStringRGB(c), c, null, 0.62f);
                }
                else r.sharedMaterials = girlClothes[r];
            }
        }

        static void Msg(string s) { if (HUD.Instance != null) HUD.Instance.ShowMessage(s, 4.5f); }
    }
}
