using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace OpenWorldDriver
{
    /// <summary>
    /// The player's health (100) and body armour (0-100, taken first). Bullets from police officers and
    /// the helicopter, punches, nearby explosions and the player's own car blowing up hurt. At 0:
    /// "WASTED", and the player wakes at the nearest hospital, $100 lighter. Busted by the police:
    /// let out at the nearest police station, $200 lighter. Health and armour bars sit above the minimap.
    /// </summary>
    public class PlayerHealth : MonoBehaviour
    {
        public static PlayerHealth Instance { get; private set; }

        public float Health { get; private set; } = 100f;
        public float Armour { get; private set; }
        public bool Down { get; private set; }

        WorldGenerator world;
        VehicleInteraction vi;
        CarController car;
        PlayerCharacterController character;
        RectTransform healthFill, armourFill;
        GameObject armourBar;
        Text bigText;
        Image flash;
        float hurtFlash, regenDelay;

        public void Init(WorldGenerator w, VehicleInteraction interaction, CarController playerCar, PlayerCharacterController ch, SaveData save)
        {
            Instance = this;
            world = w;
            vi = interaction;
            car = playerCar;
            character = ch;
            if (save != null) { Health = Mathf.Clamp(save.health, 25f, 100f); Armour = Mathf.Clamp(save.armour, 0f, 100f); }

            Canvas canvas = UIFactory.CreateCanvas("HealthCanvas", 12);
            canvas.transform.SetParent(transform, false);
            Transform t = canvas.transform;
            flash = UIFactory.CreatePanel(t, "HurtFlash", new Color(0.7f, 0f, 0f, 0f));
            flash.raycastTarget = false;
            healthFill = Bar(t, "Health", new Vector2(30f, 300f), new Color(0.25f, 0.8f, 0.3f));
            armourFill = Bar(t, "Armour", new Vector2(30f, 286f), new Color(0.35f, 0.6f, 1f));
            armourBar = armourFill.parent.gameObject;
            bigText = UIFactory.CreateText(t, "Wasted", "", 120, TextAnchor.MiddleCenter, new Color(0.85f, 0.1f, 0.1f), new Vector2(0.5f, 0.5f), new Vector2(0f, 60f), new Vector2(1400f, 200f));
            Outline o = bigText.gameObject.AddComponent<Outline>();
            o.effectColor = Color.black;
            o.effectDistance = new Vector2(4f, -4f);
        }

        RectTransform Bar(Transform parent, string name, Vector2 pos, Color c)
        {
            Image bg = UIFactory.CreateImage(parent, name + "Bg", new Color(0f, 0f, 0f, 0.55f), new Vector2(0f, 0f), pos, new Vector2(270f, 11f));
            bg.rectTransform.pivot = new Vector2(0f, 0f);
            bg.raycastTarget = false;
            Image fill = UIFactory.CreateImage(bg.transform, "Fill", c, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            RectTransform r = fill.rectTransform;
            r.anchorMin = new Vector2(0f, 0f);
            r.anchorMax = new Vector2(1f, 1f);
            r.pivot = new Vector2(0f, 0.5f);
            r.offsetMin = new Vector2(2f, 2f);
            r.offsetMax = new Vector2(-2f, -2f);
            fill.raycastTarget = false;
            return r;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        public void Damage(float amount, string cause)
        {
            if (Down || amount <= 0f) return;
            if (RideSystem.Current != null) amount *= 1f - Mathf.Clamp01(RideSystem.Current.Protection);
            if (amount <= 0.01f) return;
            float a = Mathf.Min(Armour, amount * 0.7f);
            Armour -= a;
            Health -= amount - a;
            hurtFlash = Mathf.Min(0.55f, hurtFlash + amount / 60f);
            regenDelay = 8f;
            if (Health <= 0f)
            {
                Health = 0f;
                StartCoroutine(Respawn(false, cause));
            }
        }

        public void Heal(float amount) { Health = Mathf.Min(100f, Health + amount); }
        public void AddArmour(float amount) { Armour = Mathf.Min(100f, Armour + amount); }

        /// <summary>Caught by the police (called by the wanted system).</summary>
        public void Busted()
        {
            if (!Down) StartCoroutine(Respawn(true, "busted"));
        }

        IEnumerator Respawn(bool busted, string cause)
        {
            Down = true;
            if (RideSystem.Current != null && RideSystem.Instance != null)
                RideSystem.Instance.ForceLeave(RideSystem.Current.transform.position + Vector3.up * 2f, Quaternion.identity);
            if (MissionSystem.Instance != null) MissionSystem.Instance.Fail(busted ? "You were busted" : "You died");
            bigText.color = busted ? new Color(0.3f, 0.55f, 1f) : new Color(0.85f, 0.1f, 0.1f);
            bigText.text = busted ? "BUSTED" : "WASTED";
            Time.timeScale = 0.35f;
            float t = 0f;
            while (t < 1.6f) { t += Time.unscaledDeltaTime; flash.color = new Color(busted ? 0.05f : 0.35f, 0.02f, busted ? 0.25f : 0.02f, Mathf.Min(0.6f, t * 0.6f)); yield return null; }
            Time.timeScale = 1f;

            Vector3 here = vi != null && vi.IsOnFoot && character != null ? character.transform.position : (car != null ? car.transform.position : Vector3.zero);
            ServicePoint sp = Services.Nearest(here, busted ? ServiceKind.Police : ServiceKind.Hospital);
            int fee = busted ? 200 : 100;
            Career.Add(-Mathf.Min(fee, Career.Money), busted ? "bail" : "hospital bill");
            if (WantedSystem.Instance != null) WantedSystem.Instance.Clear();
            Interiors.ForceOutside();

            Vector3 pos = sp != null ? sp.Entrance + sp.Facing * Vector3.forward * 4f : world.SpawnPosition;
            Quaternion rot = sp != null ? sp.Facing : Quaternion.identity;
            pos = world.GroundedPosition(pos, 0.2f);
            if (vi != null)
            {
                if (!vi.IsOnFoot) vi.PlaceOnFootAt(pos, rot);
                else vi.PlaceOnFootAt(pos, rot);
            }
            // the car is waiting on the street outside
            if (car != null)
            {
                Vector3 cp; Quaternion cr;
                world.GetResetPose(pos + rot * Vector3.forward * 10f, rot * Vector3.forward, out cp, out cr);
                CarDamage d = car.GetComponent<CarDamage>();
                if (d != null) d.Restore();
                car.ResetCar(cp, cr);
            }
            Health = 100f;
            if (busted) Armour = 0f;
            yield return new WaitForSecondsRealtime(0.6f);
            bigText.text = "";
            flash.color = new Color(0f, 0f, 0f, 0f);
            Down = false;
            if (HUD.Instance != null)
                HUD.Instance.ShowMessage(busted ? "Released from " + (sp != null ? sp.Name : "jail") + " - bail $" + fee : "Discharged from " + (sp != null ? sp.Name : "hospital") + " - bill $" + fee, 4f);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (!Down)
            {
                regenDelay -= dt;
                if (regenDelay <= 0f && Health < 35f) Health = Mathf.Min(35f, Health + 2f * dt);   // slowly back on your feet
                hurtFlash = Mathf.MoveTowards(hurtFlash, 0f, dt * 0.8f);
                flash.color = new Color(0.7f, 0f, 0f, hurtFlash + (Health < 25f ? 0.08f + Mathf.Sin(Time.time * 6f) * 0.04f : 0f));
            }
            healthFill.anchorMax = new Vector2(Mathf.Clamp01(Health / 100f), 1f);
            armourFill.anchorMax = new Vector2(Mathf.Clamp01(Armour / 100f), 1f);
            armourBar.SetActive(Armour > 0.5f);
        }
    }
}
