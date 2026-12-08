using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// What the auto shop and the car dealer do to the player's car: paint, engine / brake / armour
    /// levels and the model it wears. The car's stock figures are remembered the first time, so the
    /// upgrades always scale from them.
    /// </summary>
    public static class CarMods
    {
        public static readonly string[] PaintNames = { "Racing Red", "Midnight Black", "Pearl White", "Ocean Blue", "Lime Green", "Sunset Orange", "Gunmetal Grey", "Royal Purple" };
        public static readonly Color[] PaintColors =
        {
            new Color(0.72f, 0.05f, 0.04f), new Color(0.03f, 0.03f, 0.035f), new Color(0.92f, 0.92f, 0.9f), new Color(0.05f, 0.22f, 0.62f),
            new Color(0.35f, 0.75f, 0.1f), new Color(0.95f, 0.42f, 0.05f), new Color(0.27f, 0.29f, 0.31f), new Color(0.35f, 0.1f, 0.5f),
        };
        public static readonly int[] UpgradePrices = { 0, 1500, 3500, 7000 };

        public static readonly string[] CarNames = { "Vanta Coupe", "Ridgeline Sedan", "Metro Hatch", "Ostrava GT", "Sorrento Saloon", "Calder Sport" };
        public static readonly int[] CarPrices = { 9000, 6500, 4500, 14000, 8000, 12000 };

        class Stock : MonoBehaviour
        {
            public float torque, top, brake, health;
        }

        static Stock StockOf(CarController car)
        {
            Stock s = car.GetComponent<Stock>();
            if (s == null)
            {
                s = car.gameObject.AddComponent<Stock>();
                s.torque = car.maxEngineTorque;
                s.top = car.topSpeedKmh;
                s.brake = car.brakeTorque;
                CarDamage d = car.GetComponent<CarDamage>();
                s.health = d != null ? d.MaxHealth : 220f;
            }
            return s;
        }

        /// <summary>Applies everything the career says about the car (after loading a save, after buying).</summary>
        public static void ApplyAll(CarController car)
        {
            if (car == null) return;
            if (!string.IsNullOrEmpty(Career.CarSpec))
            {
                ModelSpec spec = RealisticTraffic.CarByPath(Career.CarSpec);
                if (spec != null && CarSwap.CurrentSpec(car) != spec) CarSwap.WearSpec(car, spec);
            }
            ApplyUpgrades(car);
            if (Career.CarPaint >= 0) ApplyPaint(car, Career.CarPaint);
        }

        public static void ApplyUpgrades(CarController car)
        {
            Stock s = StockOf(car);
            car.maxEngineTorque = s.torque * (1f + 0.18f * Career.EngineLvl);
            car.topSpeedKmh = s.top + 14f * Career.EngineLvl;
            car.brakeTorque = s.brake * (1f + 0.3f * Career.BrakeLvl);
            CarDamage d = car.GetComponent<CarDamage>();
            if (d != null) d.SetMaxHealth(s.health * (1f + 0.6f * Career.ArmourLvl));
        }

        static readonly string[] NotPaint = { "glass", "window", "windshield", "tire", "tyre", "wheel", "rim", "light", "lamp", "interior", "chrome", "rubber", "plate", "seat", "mirror", "grill", "black", "brake", "disc", "dash", "logo", "emblem", "exhaust" };

        /// <summary>Paints the car body: the biggest material on it that is not glass, tyres, lights or trim.</summary>
        public static void ApplyPaint(CarController car, int idx)
        {
            if (car == null || idx < 0 || idx >= PaintColors.Length) return;
            Color c = PaintColors[idx];
            var area = new Dictionary<Material, float>();
            Renderer[] rs = CarSwap.VisibleRenderers(car);
            foreach (Renderer r in rs)
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                string rn = r.name.ToLowerInvariant();
                if (Excluded(rn)) continue;
                Vector3 e = r.bounds.size;
                float a = e.x * e.z + e.x * e.y + e.y * e.z;
                foreach (Material m in r.sharedMaterials)
                {
                    if (m == null || Excluded(m.name.ToLowerInvariant())) continue;
                    float v;
                    area.TryGetValue(m, out v);
                    area[m] = v + a;
                }
            }
            Material best = null;
            float bv = 0f;
            foreach (var kv in area) if (kv.Value > bv) { bv = kv.Value; best = kv.Key; }
            if (best == null) return;

            // Give the player car its own copy, then tint it
            Material paint = null;
            foreach (Renderer r in rs)
            {
                if (r == null) continue;
                Material[] mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] != best) continue;
                    if (paint == null)
                    {
                        paint = new Material(best) { name = best.name + " (player paint)" };
                        if (paint.HasProperty("_BaseColor")) paint.SetColor("_BaseColor", c);
                        if (paint.HasProperty("_Color")) paint.SetColor("_Color", c);
                        if (paint.HasProperty("baseColorFactor")) paint.SetColor("baseColorFactor", c);
                        if (paint.HasProperty("_Smoothness")) paint.SetFloat("_Smoothness", Mathf.Max(paint.GetFloat("_Smoothness"), 0.75f));
                    }
                    mats[i] = paint;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        static bool Excluded(string n)
        {
            foreach (string x in NotPaint) if (n.Contains(x)) return true;
            return false;
        }
    }
}
