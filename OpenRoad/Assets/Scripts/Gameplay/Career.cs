using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// The player's career: money, story progress, the car kept in the garage (model, paint, upgrades),
    /// outfit, weapons bought and homes owned. Saved with the game (SaveData) and shown on the HUD.
    /// </summary>
    public static class Career
    {
        public static int Money = 500;
        public static int Story;
        public static int JobsDone;
        public static string CarSpec = "";
        public static int CarPaint = -1;
        public static int EngineLvl, BrakeLvl, ArmourLvl;
        public static int Outfit;
        public static int WeaponsOwned = 1 << 1;
        public static readonly List<string> Homes = new List<string>();
        public static int RadioStation;

        public static event System.Action<int, string> MoneyChanged;

        /// <summary>Cheat (on by default, F9 toggles, remembered): endless cash, every gun owned, endless ammo.</summary>
        public static bool Unlimited
        {
            get { return PlayerPrefs.GetInt("owd_unlimited", 1) == 1; }
            set { PlayerPrefs.SetInt("owd_unlimited", value ? 1 : 0); PlayerPrefs.Save(); if (value) TopUp(); }
        }
        public const int UnlimitedCash = 99999999;

        /// <summary>Keeps the wallet full while the cheat is on.</summary>
        public static void TopUp()
        {
            if (!Unlimited || Money >= UnlimitedCash) return;
            Money = UnlimitedCash;
            if (MoneyChanged != null) MoneyChanged(0, "");
        }

        public static void Add(int amount, string why)
        {
            Money = Mathf.Max(0, Money + amount);
            if (MoneyChanged != null) MoneyChanged(amount, why);
        }

        /// <summary>Takes the money if there is enough; otherwise says so and returns false.</summary>
        public static bool Spend(int amount, string what)
        {
            if (Unlimited) { TopUp(); if (MoneyChanged != null) MoneyChanged(0, what + " (free)"); return true; }
            if (Money < amount)
            {
                if (HUD.Instance != null) HUD.Instance.ShowMessage("Not enough money for " + what + " ($" + amount + ")", 2f);
                return false;
            }
            Add(-amount, what);
            return true;
        }

        public static bool OwnsWeapon(int slot) { return slot <= 1 || Unlimited || (WeaponsOwned & (1 << slot)) != 0; }

        public static void Reset()
        {
            Money = 500; Story = 0; JobsDone = 0; CarSpec = ""; CarPaint = -1;
            EngineLvl = BrakeLvl = ArmourLvl = 0; Outfit = 0; WeaponsOwned = 1 << 1; Homes.Clear(); RadioStation = 0;
        }

        public static void Load(SaveData d)
        {
            Reset();
            if (d == null) return;
            Money = d.money; Story = d.story; JobsDone = d.jobsDone;
            CarSpec = d.carSpec ?? ""; CarPaint = d.carPaint;
            EngineLvl = d.engineLvl; BrakeLvl = d.brakeLvl; ArmourLvl = d.armourLvl;
            Outfit = d.outfit; WeaponsOwned = d.weaponsOwned | (1 << 1);
            if (d.homes != null) Homes.AddRange(d.homes);
            RadioStation = d.radioStation;
        }

        public static void Store(SaveData d)
        {
            d.money = Money; d.story = Story; d.jobsDone = JobsDone;
            d.carSpec = CarSpec; d.carPaint = CarPaint;
            d.engineLvl = EngineLvl; d.brakeLvl = BrakeLvl; d.armourLvl = ArmourLvl;
            d.outfit = Outfit; d.weaponsOwned = WeaponsOwned;
            d.homes = new List<string>(Homes);
            d.radioStation = RadioStation;
            if (PlayerHealth.Instance != null) { d.health = PlayerHealth.Instance.Health; d.armour = PlayerHealth.Instance.Armour; }
        }
    }

    /// <summary>
    /// A small menu (shops, garage, police desk...): a title, numbered rows (keys 1-9 or click), and
    /// Backspace / Esc / E to close. While it is open the player cannot move and the mouse is free.
    /// </summary>
    public class GameMenu : MonoBehaviour
    {
        public class Item
        {
            public string Label;
            public int Price;               // 0 = free / not a purchase
            public System.Func<bool> Enabled;
            public System.Action Act;       // run after the price has been paid
            public bool KeepOpen = true;
        }

        public static GameMenu Instance { get; private set; }
        public static bool IsOpen { get { return Instance != null && Instance.root != null && Instance.root.activeSelf; } }
        public static int ClosedFrame = -1;

        GameObject root;
        Text title, footer;
        readonly List<Button> buttons = new List<Button>();
        readonly List<Text> labels = new List<Text>();
        List<Item> items;
        System.Func<string> footerFn;
        int openFrame;

        public static void Create()
        {
            var go = new GameObject("GameMenu");
            Instance = go.AddComponent<GameMenu>();
            GameInput.MenuBlocked = false;
            Instance.Build();
        }

        void Build()
        {
            Canvas canvas = UIFactory.CreateCanvas("GameMenuCanvas", 40);
            canvas.transform.SetParent(transform, false);
            Image box = UIFactory.CreateImage(canvas.transform, "Box", UIFactory.PanelColor, new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(640f, 720f));
            box.raycastTarget = true;
            root = box.gameObject;
            title = UIFactory.CreateText(box.transform, "Title", "", 40, TextAnchor.MiddleCenter, UIFactory.Accent, new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(600f, 60f));
            for (int i = 0; i < 9; i++)
            {
                int k = i;
                Button b = UIFactory.CreateButton(box.transform, "", new Vector2(0.5f, 1f), new Vector2(0f, -110f - i * 62f), new Vector2(580f, 54f), () => Choose(k), 24);
                buttons.Add(b);
                labels.Add(b.GetComponentInChildren<Text>());
            }
            footer = UIFactory.CreateText(box.transform, "Footer", "", 22, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.75f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(600f, 50f));
            root.SetActive(false);
        }

        public static void Open(string heading, List<Item> list, System.Func<string> footerText = null)
        {
            if (Instance == null) Create();
            Instance.Show(heading, list, footerText);
        }

        void Show(string heading, List<Item> list, System.Func<string> footerText)
        {
            items = list;
            footerFn = footerText;
            title.text = heading;
            root.SetActive(true);
            GameInput.MenuBlocked = true;
            openFrame = Time.frameCount;
            Refresh();
        }

        void Refresh()
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                bool has = items != null && i < items.Count;
                buttons[i].gameObject.SetActive(has);
                if (!has) continue;
                Item it = items[i];
                bool en = it.Enabled == null || it.Enabled();
                labels[i].text = (i + 1) + ".  " + it.Label + (it.Price > 0 ? "   -  $" + it.Price : "");
                labels[i].color = en ? (it.Price > Career.Money ? new Color(1f, 0.55f, 0.45f) : Color.white) : new Color(1f, 1f, 1f, 0.35f);
                buttons[i].interactable = en;
            }
            footer.text = (footerFn != null ? footerFn() + "     " : "") + "Cash $" + Career.Money + "      [Backspace / E] close";
        }

        public static void Close()
        {
            if (Instance == null || !IsOpen) return;
            Instance.root.SetActive(false);
            GameInput.MenuBlocked = false;
            ClosedFrame = Time.frameCount;
        }

        public void Choose(int i)
        {
            if (items == null || i < 0 || i >= items.Count) return;
            Item it = items[i];
            if (it.Enabled != null && !it.Enabled()) return;
            if (it.Price > 0 && !Career.Spend(it.Price, it.Label)) { Refresh(); return; }
            UIFactory.PlayClick();
            if (!it.KeepOpen) Close();
            if (it.Act != null) it.Act();
            if (IsOpen) Refresh();
        }

        void Update()
        {
            if (!IsOpen) return;
            if (Time.frameCount != openFrame && (GameInput.Down(KeyCode.Backspace) || GameInput.Down(KeyCode.Escape) || GameInput.Down(KeyCode.E))) { Close(); return; }
            KeyCode[] keys = { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9 };
            for (int i = 0; i < keys.Length; i++) if (GameInput.Down(keys[i])) { Choose(i); break; }
        }

        /// <summary>For automated checks: picks a row by its label text.</summary>
        public static bool ChooseLabel(string contains)
        {
            if (!IsOpen || Instance.items == null) return false;
            for (int i = 0; i < Instance.items.Count; i++)
                if (Instance.items[i].Label.Contains(contains)) { Instance.Choose(i); return true; }
            return false;
        }
    }
}
