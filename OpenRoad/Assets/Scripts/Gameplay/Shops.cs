using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Using the island's services. On foot at a door: E goes in (or opens the menu straight away at the
    /// auto shop, gas station and car dealer). Inside: E at the counter opens the menu, E at the door
    /// leaves. Driving: stop at an auto shop / gas station / dealer and press Enter.
    /// </summary>
    public class ServiceInteraction : MonoBehaviour
    {
        public static ServiceInteraction Instance { get; private set; }
        /// <summary>True when E belongs to a service this frame (houses and rides then leave E alone).</summary>
        public static bool ClaimsE { get; private set; }

        CarController car;
        PlayerCharacterController character;
        float promptCooldown;

        public void Init(CarController playerCar, PlayerCharacterController ch)
        {
            Instance = this;
            car = playerCar;
            character = ch;
            BuildDoorMarkers();
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        readonly List<Transform> markers = new List<Transform>();

        /// <summary>A glowing pink circle with a light beam at every club door, so you can see where to press E.</summary>
        void BuildDoorMarkers()
        {
            var root = new GameObject("ClubDoorMarkers").transform;
            Material ring = BuildingKit.Neon(new Color(1f, 0.2f, 0.9f));
            foreach (ServicePoint sp in Services.All)
            {
                if (sp.Kind != ServiceKind.Nightclub) continue;
                var m = new GameObject("ClubMarker_" + sp.Name).transform;
                m.SetParent(root, false);
                m.position = sp.Entrance;
                GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(disc.GetComponent<Collider>());
                disc.transform.SetParent(m, false);
                disc.transform.localPosition = new Vector3(0f, 0.08f, 0f);
                disc.transform.localScale = new Vector3(2.2f, 0.03f, 2.2f);
                disc.GetComponent<Renderer>().sharedMaterial = ring;
                GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                Destroy(beam.GetComponent<Collider>());
                beam.transform.SetParent(m, false);
                beam.transform.localPosition = new Vector3(0f, 1.6f, 0f);
                beam.transform.localScale = new Vector3(0.12f, 1.6f, 0.12f);
                beam.GetComponent<Renderer>().sharedMaterial = ring;
                var lg = new GameObject("Glow").AddComponent<Light>();
                lg.transform.SetParent(m, false);
                lg.transform.localPosition = new Vector3(0f, 1.2f, 0f);
                lg.type = LightType.Point;
                lg.color = new Color(1f, 0.25f, 0.9f);
                lg.range = 7f;
                lg.intensity = 2f;
                lg.shadows = LightShadows.None;
                markers.Add(m);
            }
            Debug.Log("[Services] club door markers: " + markers.Count);
        }

        void Prompt(string text)
        {
            promptCooldown -= Time.deltaTime;
            if (promptCooldown > 0f || HUD.Instance == null) return;
            HUD.Instance.ShowMessage(text, 0.35f);
            promptCooldown = 0.25f;
        }

        void Update()
        {
            ClaimsE = false;
            if (PauseMenu.IsPaused || GameMenu.IsOpen || Time.frameCount == GameMenu.ClosedFrame || character == null) return;
            if (PlayerHealth.Instance != null && PlayerHealth.Instance.Down) return;
            VehicleInteraction vi = VehicleInteraction.Instance;
            if (vi == null || vi.IsTransitioning || RideSystem.Current != null) return;

            if (Interiors.IsInside)
            {
                ClaimsE = true;
                if (!vi.IsOnFoot) { Interiors.Leave(false); return; }
                Vector3 p = character.transform.position;
                // Wandered off (reset, respawn)?
                if (Mathf.Abs(p.y - (Interiors.Inside.Entrance.y + Interiors.Lift)) > 6f) { Interiors.Leave(false); return; }
                if (Flat(p, Interiors.CounterPos) < 2.6f)
                {
                    Prompt(Interiors.Inside.Kind == ServiceKind.House ? "Press  E  to sleep / change clothes" :
                           Interiors.Inside.Kind == ServiceKind.Bank && MissionSystem.Instance != null && MissionSystem.Instance.Active != null ? "Press  E  at the counter" : "Press  E  to talk to the clerk");
                    if (GameInput.Down(KeyCode.E))
                    {
                        if (MissionSystem.Instance != null && MissionSystem.Instance.OnCounter(Interiors.Inside)) return;
                        OpenMenu(Interiors.Inside);
                    }
                }
                else if (Flat(p, Interiors.DoorPos) < 2.2f)
                {
                    Prompt("Press  E  to go outside");
                    if (GameInput.Down(KeyCode.E)) Interiors.Leave(true);
                }
                return;
            }

            if (vi.IsOnFoot)
            {
                ServicePoint sp = Services.NearestAny(character.transform.position, 3.2f);
                if (sp == null) return;
                ClaimsE = true;
                bool walkIn = Interiors.HasInterior(sp.Kind);
                Prompt("Press  E  " + (walkIn ? "to go into " : "for ") + sp.Name);
                if (GameInput.Down(KeyCode.E))
                {
                    if (walkIn && sp.Kind != ServiceKind.Nightclub) Interiors.Enter(sp);
                    else OpenMenu(sp);   // the club's bouncer wants the cover charge first
                }
            }
            else if (car != null && car.SpeedKmh < 6f)
            {
                ServicePoint sp = Services.NearestAny(car.transform.position, 14f);
                if (sp == null) return;
                if (sp.Kind == ServiceKind.Nightclub)
                {
                    // park at the door: Enter gets you out and to the bouncer
                    Prompt("Press  ENTER  to go into " + sp.Name);
                    if (GameInput.Down(KeyCode.Return)) OpenMenu(sp);
                    return;
                }
                if (sp.Kind != ServiceKind.Garage && sp.Kind != ServiceKind.GasStation && sp.Kind != ServiceKind.CarDealer) return;
                Prompt("Press  ENTER  for " + sp.Name);
                if (GameInput.Down(KeyCode.Return)) OpenMenu(sp);
            }
        }

        static float Flat(Vector3 a, Vector3 b) { return new Vector2(a.x - b.x, a.z - b.z).magnitude + Mathf.Max(0f, Mathf.Abs(a.y - b.y) - 2f); }

        bool CarNearby(ServicePoint sp)
        {
            if (car == null) return false;
            if (!GameInput.IsOnFoot) return true;
            return Vector3.Distance(car.transform.position, sp.Entrance) < 35f;
        }

        // ================================================================== menus

        public void OpenMenu(ServicePoint sp)
        {
            var items = new List<GameMenu.Item>();
            PlayerHealth hp = PlayerHealth.Instance;
            PlayerWeapons pw = PlayerWeapons.Instance;
            switch (sp.Kind)
            {
                case ServiceKind.GunShop:
                {
                    int[] prices = { 0, 0, 2500, 1800, 9000, 1200 };
                    for (int k = 2; k <= 5; k++)
                    {
                        int slot = k;
                        string nm = pw != null ? pw.WeaponName(slot) : "Weapon " + slot;
                        items.Add(new GameMenu.Item
                        {
                            Label = Career.OwnsWeapon(slot) ? nm + "  (owned)" : "Buy " + nm + "   [key " + slot + "]",
                            Price = Career.OwnsWeapon(slot) ? 0 : prices[slot],
                            Enabled = () => !Career.OwnsWeapon(slot),
                            Act = () => { Career.WeaponsOwned |= 1 << slot; if (pw != null) pw.RefillAmmo(); Msg("Bought the " + nm + " - press " + slot + " to use it"); OpenMenu(sp); },
                        });
                    }
                    items.Add(new GameMenu.Item { Label = "Ammo refill (all guns)", Price = 200, Act = () => { if (pw != null) pw.RefillAmmo(); Msg("Ammo full"); } });
                    items.Add(new GameMenu.Item { Label = "Body armour", Price = 400, Enabled = () => hp != null && hp.Armour < 99f, Act = () => { hp.AddArmour(100f); Msg("Armour on"); } });
                    break;
                }
                case ServiceKind.Restaurant:
                    items.Add(Food("Chai & samosa", 6, 15f, hp));
                    items.Add(Food("Burger meal", 14, 35f, hp));
                    items.Add(Food("Pizza", 20, 55f, hp));
                    items.Add(Food("Thali feast", 45, 100f, hp));
                    break;
                case ServiceKind.Nightclub:
                    if (!Interiors.IsInside)
                    {
                        items.Add(new GameMenu.Item { Label = "Pay the cover charge & go in", Price = 50, KeepOpen = false, Act = () => Interiors.Enter(sp) });
                        items.Add(new GameMenu.Item { Label = "VIP entry - straight past the line", Price = 300, KeepOpen = false, Act = () => { Interiors.Enter(sp); Msg("VIP guest - enjoy the night!"); } });
                    }
                    else
                    {
                        items.Add(Food("Beer", 10, 5f, hp));
                        items.Add(Food("Cocktail", 25, 12f, hp));
                        items.Add(Food("VIP bottle service", 400, 100f, hp));
                        items.Add(new GameMenu.Item { Label = "Buy a round for the whole club", Price = 250, Act = () => { Interiors.Cheer(); Msg("The whole club cheers for you!"); } });
                        items.Add(new GameMenu.Item { Label = "Request a song: Club House Mix", Price = 20, Act = () => SetSong(4, "Club House Mix") });
                        items.Add(new GameMenu.Item { Label = "Request a song: Desi Club Mix", Price = 20, Act = () => SetSong(5, "Desi Club Mix") });
                        items.Add(new GameMenu.Item { Label = "Request a song: Island Beats", Price = 20, Act = () => SetSong(1, "Island Beats") });
                        items.Add(new GameMenu.Item { Label = "Hit the dance floor!", KeepOpen = false, Act = () => { if (GameplayHub.Instance != null) GameplayHub.Instance.StartDancing(); } });
                    }
                    break;
                case ServiceKind.Store:
                    items.Add(Food("Snack bar", 5, 12f, hp));
                    items.Add(Food("Energy drink", 9, 25f, hp));
                    items.Add(Food("First aid kit", 80, 100f, hp));
                    items.Add(new GameMenu.Item { Label = "Lottery ticket", Price = 20, Act = () => { if (Random.value < 0.06f) { Career.Add(1000, "lottery"); Msg("JACKPOT! +$1000"); } else Msg("No luck this time"); } });
                    break;
                case ServiceKind.Hospital:
                    items.Add(new GameMenu.Item { Label = "Full treatment", Price = 120, Enabled = () => hp != null && hp.Health < 99f, Act = () => { hp.Heal(100f); Msg("Patched up"); } });
                    items.Add(new GameMenu.Item { Label = "Painkillers (+30)", Price = 30, Enabled = () => hp != null && hp.Health < 99f, Act = () => hp.Heal(30f) });
                    break;
                case ServiceKind.Clothing:
                case ServiceKind.Mall:
                    for (int i = 0; i < Outfits.Names.Length; i++)
                    {
                        int k = i;
                        items.Add(new GameMenu.Item
                        {
                            Label = Outfits.Names[k] + (Career.Outfit == k ? "  (wearing)" : ""),
                            Price = Career.Outfit == k ? 0 : Outfits.Prices[k],
                            Enabled = () => Career.Outfit != k,
                            Act = () => { Career.Outfit = k; Outfits.Apply(character); Msg("Looking sharp"); OpenMenu(sp); },
                        });
                    }
                    if (sp.Kind == ServiceKind.Mall) items.Add(Food("Food court meal", 18, 50f, hp));
                    break;
                case ServiceKind.Police:
                    items.Add(new GameMenu.Item
                    {
                        Label = "Pay off your wanted level",
                        Price = WantedSystem.Instance != null ? 600 * WantedSystem.Instance.Stars : 0,
                        Enabled = () => WantedSystem.Instance != null && WantedSystem.Instance.Stars > 0,
                        Act = () => { WantedSystem.Instance.Clear(); Msg("Record cleared"); },
                    });
                    items.Add(new GameMenu.Item { Label = "Vigilante job (gang hit)", KeepOpen = false, Act = () => StartJob(MissionSystem.Instance != null ? MissionSystem.Instance.GangJob() : null) });
                    break;
                case ServiceKind.Bank:
                    items.Add(new GameMenu.Item { Label = "Collect property income", Enabled = () => Career.Homes.Count > 0, Act = CollectIncome });
                    items.Add(new GameMenu.Item { Label = "Career statement", Act = () => Msg("Cash $" + Career.Money + "  |  Story " + Career.Story + "/" + MissionSystem.StoryCount + "  |  Jobs " + Career.JobsDone + "  |  Homes " + Career.Homes.Count) });
                    break;
                case ServiceKind.Hotel:
                    items.Add(new GameMenu.Item { Label = "Rent a room - sleep 8 h & save", Price = 80, KeepOpen = false, Act = Sleep });
                    break;
                case ServiceKind.House:
                    items.Add(new GameMenu.Item { Label = "Sleep 8 h & save the game", KeepOpen = false, Act = Sleep });
                    items.Add(new GameMenu.Item { Label = "Take a shower & rest (full health)", Enabled = () => hp != null && hp.Health < 99f, Act = () => { hp.Heal(100f); Msg("Fresh and rested"); } });
                    for (int i = 0; i < Outfits.Names.Length; i++)
                    {
                        int k = i;
                        items.Add(new GameMenu.Item
                        {
                            Label = "Wardrobe: " + Outfits.Names[k] + (Career.Outfit == k ? "  (wearing)" : ""),
                            Enabled = () => Career.Outfit != k,
                            Act = () => { Career.Outfit = k; Outfits.Apply(character); Msg("Changed clothes"); OpenMenu(sp); },
                        });
                    }
                    break;
                case ServiceKind.RealEstate:
                    for (int i = 0; i < Homes.Names.Length; i++)
                    {
                        int k = i;
                        bool own = Career.Homes.Contains(Homes.Names[k]);
                        items.Add(new GameMenu.Item
                        {
                            Label = Homes.Names[k] + (own ? "  (yours)" : "  - earns $" + Homes.Income[k] + "/day"),
                            Price = own ? 0 : Homes.Prices[k],
                            Enabled = () => !Career.Homes.Contains(Homes.Names[k]),
                            Act = () => { Career.Homes.Add(Homes.Names[k]); Msg("You own " + Homes.Names[k] + "! Collect its income at any bank."); OpenMenu(sp); },
                        });
                    }
                    items.Add(new GameMenu.Item { Label = "Sleep at one of your homes & save", Enabled = () => Career.Homes.Count > 0, KeepOpen = false, Act = Sleep });
                    break;
                case ServiceKind.Garage:
                {
                    bool near = CarNearby(sp);
                    CarDamage dmg = car != null ? car.GetComponent<CarDamage>() : null;
                    items.Add(new GameMenu.Item { Label = "Repair the car", Price = 150, Enabled = () => near && dmg != null && dmg.Health < dmg.MaxHealth - 1f, Act = () => { dmg.Restore(); Msg("Good as new"); } });
                    items.Add(new GameMenu.Item { Label = "Respray (choose colour)", Enabled = () => near, Act = () => PaintMenu(sp) });
                    items.Add(Upgrade("Engine", () => Career.EngineLvl, v => Career.EngineLvl = v, near, sp));
                    items.Add(Upgrade("Brakes", () => Career.BrakeLvl, v => Career.BrakeLvl = v, near, sp));
                    items.Add(Upgrade("Armour", () => Career.ArmourLvl, v => Career.ArmourLvl = v, near, sp));
                    if (!near) Msg("Bring your car here to work on it");
                    break;
                }
                case ServiceKind.GasStation:
                {
                    CarDamage dmg = car != null ? car.GetComponent<CarDamage>() : null;
                    bool near = CarNearby(sp);
                    items.Add(new GameMenu.Item { Label = "Fill up & quick fix", Price = 45, Enabled = () => near && dmg != null && dmg.Health < dmg.MaxHealth - 1f, Act = () => { dmg.Restore(); Msg("Tank full, dents knocked out"); } });
                    items.Add(Food("Coffee & donut", 6, 15f, hp));
                    items.Add(Food("Sandwich", 10, 30f, hp));
                    break;
                }
                case ServiceKind.CarDealer:
                {
                    bool near = CarNearby(sp);
                    ModelSpec[] cars = RealisticTraffic.CarCatalog;
                    for (int i = 0; i < cars.Length && i < CarMods.CarNames.Length; i++)
                    {
                        ModelSpec spec = cars[i];
                        string nm = CarMods.CarNames[i];
                        bool owned = Career.CarSpec == spec.Path;
                        items.Add(new GameMenu.Item
                        {
                            Label = nm + (owned ? "  (yours)" : ""),
                            Price = owned ? 0 : CarMods.CarPrices[i],
                            Enabled = () => near && Career.CarSpec != spec.Path,
                            Act = () => { Career.CarSpec = spec.Path; Career.CarPaint = -1; CarMods.ApplyAll(car); Msg("Your new " + nm + " is ready"); OpenMenu(sp); },
                        });
                    }
                    items.Add(new GameMenu.Item
                    {
                        Label = "Trade back to the stock sports car",
                        Enabled = () => near && CarSwap.CurrentSpec(car) != null,
                        Act = () => { Career.CarSpec = ""; Career.CarPaint = -1; CarSwap.WearSpec(car, null); CarMods.ApplyAll(car); Msg("Back in the sports car"); OpenMenu(sp); },
                    });
                    if (!near) Msg("Bring your car to trade it in");
                    break;
                }
            }
            GameMenu.Open(sp.Name.ToUpperInvariant(), items, () => sp.Kind == ServiceKind.Garage ? "Engine " + Career.EngineLvl + "  Brakes " + Career.BrakeLvl + "  Armour " + Career.ArmourLvl : (hp != null ? "Health " + Mathf.RoundToInt(hp.Health) : ""));
        }

        GameMenu.Item Food(string name, int price, float heal, PlayerHealth hp)
        {
            return new GameMenu.Item
            {
                Label = name + "  (+" + Mathf.RoundToInt(heal) + " health)",
                Price = price,
                Enabled = () => hp != null && hp.Health < 99.5f,
                Act = () => { hp.Heal(heal); Msg("Mmm. Health " + Mathf.RoundToInt(hp.Health)); },
            };
        }

        GameMenu.Item Upgrade(string what, System.Func<int> get, System.Action<int> set, bool near, ServicePoint sp)
        {
            int lvl = get();
            bool max = lvl >= 3;
            return new GameMenu.Item
            {
                Label = what + (max ? "  (max level)" : "  level " + (lvl + 1)),
                Price = max ? 0 : CarMods.UpgradePrices[lvl + 1],
                Enabled = () => near && get() < 3,
                Act = () => { set(get() + 1); CarMods.ApplyUpgrades(car); Msg(what + " upgraded to level " + get()); OpenMenu(sp); },
            };
        }

        void PaintMenu(ServicePoint sp)
        {
            var items = new List<GameMenu.Item>();
            for (int i = 0; i < CarMods.PaintNames.Length; i++)
            {
                int k = i;
                items.Add(new GameMenu.Item
                {
                    Label = CarMods.PaintNames[k] + (Career.CarPaint == k ? "  (current)" : ""),
                    Price = 400,
                    Enabled = () => Career.CarPaint != k,
                    Act = () => { Career.CarPaint = k; CarMods.ApplyPaint(car, k); Msg("Fresh paint: " + CarMods.PaintNames[k]); PaintMenu(sp); },
                });
            }
            GameMenu.Open("RESPRAY", items, () => "$400 a coat");
        }

        void StartJob(Mission m)
        {
            if (m != null && MissionSystem.Instance != null) MissionSystem.Instance.Begin(m);
        }

        void CollectIncome()
        {
            int due = Homes.CollectDue();
            if (due <= 0) { Msg("Nothing to collect yet - income comes in every in-game day"); return; }
            Career.Add(due, "property income");
            Msg("Collected $" + due + " from your properties");
        }

        void Sleep()
        {
            if (DayNightCycle.Instance != null) DayNightCycle.Instance.timeOfDay = Mathf.Repeat(DayNightCycle.Instance.timeOfDay + 8f, 24f);
            if (PlayerHealth.Instance != null) PlayerHealth.Instance.Heal(100f);
            if (GameBootstrap.Instance != null) GameBootstrap.Instance.SaveGame(false);
            Msg("You slept 8 hours.  Game saved.");
        }

        static void Msg(string s) { if (HUD.Instance != null) HUD.Instance.ShowMessage(s, 2.5f); }

        static void SetSong(int station, string name)
        {
            if (Interiors.Music == null) return;
            Interiors.Music.clip = RadioMusic.Station(station);
            Interiors.Music.Play();
            Msg("The DJ drops the " + name + "!");
        }
    }

    /// <summary>Properties for sale at the real-estate office; each pays out every in-game day.</summary>
    public static class Homes
    {
        public static readonly string[] Names = { "Northgate Bungalow", "Pinecrest Lake Cabin", "Redstone Ranch", "Ironvale Loft", "Viceholow Beach Condo", "Oldharbor Penthouse" };
        public static readonly int[] Prices = { 20000, 32000, 38000, 45000, 70000, 120000 };
        public static readonly int[] Income = { 300, 450, 500, 650, 1000, 1800 };
        public static float DaysAccrued;

        public static void Tick(float gameHours)
        {
            if (Career.Homes.Count > 0) DaysAccrued += gameHours / 24f;
        }

        public static int CollectDue()
        {
            int days = Mathf.FloorToInt(DaysAccrued);
            if (days <= 0) return 0;
            DaysAccrued -= days;
            int perDay = 0;
            for (int i = 0; i < Names.Length; i++) if (Career.Homes.Contains(Names[i])) perDay += Income[i];
            return perDay * days;
        }
    }

    /// <summary>Clothes: the player model's jacket/hood and trousers recoloured, hat / glasses / mask on or off.</summary>
    public static class Outfits
    {
        public static readonly string[] Names = { "Street Default", "Black Ops", "Beach Day", "Business Grey", "Desert Camo", "Neon Night", "Forest Ranger", "Gold Boss" };
        public static readonly int[] Prices = { 0, 350, 200, 600, 450, 500, 300, 2500 };
        static readonly Color[] Top = { Color.white, new Color(0.12f, 0.12f, 0.13f), new Color(1f, 0.75f, 0.5f), new Color(0.55f, 0.57f, 0.6f), new Color(0.78f, 0.68f, 0.48f), new Color(0.6f, 0.25f, 1f), new Color(0.35f, 0.5f, 0.3f), new Color(1f, 0.8f, 0.3f) };
        static readonly Color[] Bottom = { Color.white, new Color(0.15f, 0.15f, 0.16f), new Color(0.4f, 0.75f, 1f), new Color(0.35f, 0.36f, 0.4f), new Color(0.7f, 0.6f, 0.42f), new Color(0.2f, 0.9f, 0.9f), new Color(0.4f, 0.35f, 0.25f), new Color(0.2f, 0.18f, 0.15f) };
        static readonly bool[] Hat = { true, false, false, false, true, false, true, false };
        static readonly bool[] Glasses = { true, true, true, false, true, true, false, true };
        static readonly bool[] Mask = { true, true, false, false, false, true, false, false };

        static readonly Dictionary<Renderer, Material[]> original = new Dictionary<Renderer, Material[]>();
        static readonly string[] TexProps = { "baseColorTexture", "_BaseMap", "_MainTex" };
        static readonly string[] ColProps = { "baseColorFactor", "_BaseColor", "_Color" };

        public static void Apply(PlayerCharacterController ch)
        {
            if (ch == null) return;
            int k = Mathf.Clamp(Career.Outfit, 0, Names.Length - 1);
            foreach (Renderer r in ch.GetComponentsInChildren<Renderer>(true))
            {
                // the parts are named by their meshes (the nodes are just "Object_68" etc.)
                Mesh mesh = r is SkinnedMeshRenderer ? ((SkinnedMeshRenderer)r).sharedMesh : (r.GetComponent<MeshFilter>() != null ? r.GetComponent<MeshFilter>().sharedMesh : null);
                string n = r.name + "|" + (mesh != null ? mesh.name : "");
                if (n.Contains("Hat")) { r.enabled = Hat[k]; continue; }
                if (n.Contains("Glasses")) { r.enabled = Glasses[k]; continue; }
                if (n.Contains("Mask")) { r.enabled = Mask[k]; continue; }
                Color c;
                if (n.Contains("Hood")) c = Top[k];
                else if (n.Contains("Body")) c = Color.Lerp(Top[k], Bottom[k], 0.35f);
                else continue;
                Material[] orig;
                if (!original.TryGetValue(r, out orig)) { orig = r.sharedMaterials; original[r] = orig; }
                if (k == 0) { r.sharedMaterials = orig; continue; }
                // Dyed cloth: the fabric's colour replaced by a solid dye, its folds (normal map) kept
                var mats = new Material[orig.Length];
                for (int i = 0; i < orig.Length; i++)
                {
                    if (orig[i] == null) continue;
                    var m = new Material(orig[i]) { name = orig[i].name + " (dyed)" };
                    foreach (string p in TexProps) if (m.HasProperty(p)) m.SetTexture(p, null);
                    foreach (string p in ColProps) if (m.HasProperty(p)) m.SetColor(p, c);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
        }
    }
}
