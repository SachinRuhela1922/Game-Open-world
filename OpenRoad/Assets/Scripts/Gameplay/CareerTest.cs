using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Automated check of the career side (-owdCareerShots &lt;dir&gt;): services, interiors, shops, garage,
    /// dealer, clothes, missions, police response, weather, helicopter, bike, cruise ship, stadium,
    /// death / respawn and save. Logs [CAREER] lines, takes screenshots, then quits.
    /// </summary>
    public partial class GameBootstrap
    {
        IEnumerator CareerShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(3f);
            var counts = new Dictionary<ServiceKind, int>();
            foreach (ServicePoint s in Services.All) { int c; counts.TryGetValue(s.Kind, out c); counts[s.Kind] = c + 1; }
            string line = "";
            foreach (var kv in counts) line += kv.Key + "=" + kv.Value + " ";
            Debug.Log("[CAREER] services " + Services.All.Count + ": " + line);
            Debug.Log("[CAREER] bikes=" + BikeController.AllBikes.Count + " heli=" + (HeliController.Instance != null) + " cruise=" + (CruiseShip.Instance != null)
                + " contact=" + (MissionSystem.Instance != null && MissionSystem.Instance.Contact != null ? MissionSystem.Instance.Contact.Name : "none"));
            Career.Money = 200000;
            Vector3 home = car.transform.position;

            // ---- step out, walk up to the nearest gun shop
            interaction.PlaceOnFootAt(world.GroundedPosition(home + Vector3.right * 3f, 0.1f), Quaternion.identity);
            yield return new WaitForSeconds(0.5f);
            ServicePoint gun = Services.Nearest(home, ServiceKind.GunShop);
            if (gun != null)
            {
                Debug.Log("[CAREER] gun shop " + gun.Name + " at " + gun.Entrance.ToString("F0") + " dist " + Vector3.Distance(home, gun.Entrance).ToString("F0"));
                yield return StandAt(gun, 6f);
                yield return Snap(dir, "c01_gunshop_outside");
                Interiors.Enter(gun);
                yield return new WaitForSeconds(1.2f);
                yield return Snap(dir, "c02_gunshop_inside");
                character.transform.position = Interiors.CounterPos;
                yield return new WaitForSeconds(0.4f);
                ServiceInteraction.Instance.OpenMenu(gun);
                yield return new WaitForSeconds(0.3f);
                yield return Snap(dir, "c03_gunshop_menu");
                GameMenu.ChooseLabel("Buy");
                GameMenu.ChooseLabel("Body armour");
                GameMenu.Close();
                Debug.Log("[CAREER] owns rifle=" + Career.OwnsWeapon(2) + " armour=" + PlayerHealth.Instance.Armour.ToString("0") + " money=" + Career.Money);
                Interiors.Leave(true);
                yield return new WaitForSeconds(0.6f);
                Debug.Log("[CAREER] back outside at " + character.transform.position.ToString("F0") + " inside=" + Interiors.IsInside);
            }

            // ---- restaurant interior
            ServicePoint food = Services.Nearest(home, ServiceKind.Restaurant);
            if (food != null)
            {
                PlayerHealth.Instance.Damage(40f, "test");
                Interiors.Enter(food);
                yield return new WaitForSeconds(1.2f);
                yield return Snap(dir, "c04_restaurant_inside");
                ServiceInteraction.Instance.OpenMenu(food);
                GameMenu.ChooseLabel("Pizza");
                GameMenu.Close();
                Debug.Log("[CAREER] after pizza health=" + PlayerHealth.Instance.Health.ToString("0"));
                Interiors.Leave(true);
            }

            // ---- police station interior
            ServicePoint pol = Services.Nearest(home, ServiceKind.Police);
            if (pol != null)
            {
                Interiors.Enter(pol);
                yield return new WaitForSeconds(1.2f);
                yield return Snap(dir, "c05_police_inside");
                Interiors.Leave(true);
            }

            // ---- clothes
            ServicePoint clo = Services.Nearest(home, ServiceKind.Clothing);
            if (clo != null)
            {
                ServiceInteraction.Instance.OpenMenu(clo);
                GameMenu.ChooseLabel("Black Ops");
                GameMenu.Close();
                yield return new WaitForSeconds(0.3f);
                camController.SnapBehind();
                yield return new WaitForSeconds(0.5f);
                yield return Snap(dir, "c06_outfit_blackops");
                Career.Outfit = 7;
                Outfits.Apply(character);
                yield return new WaitForSeconds(0.3f);
                yield return Snap(dir, "c07_outfit_gold");
            }

            // ---- garage: car brought over, repainted and upgraded
            ServicePoint gar = Services.Nearest(home, ServiceKind.Garage);
            if (gar != null)
            {
                Vector3 cp, cf; cp = MissionSystem.Kerb(gar, 7f); cf = gar.Facing * Vector3.right;
                car.ResetCar(cp + Vector3.up * 0.5f, Quaternion.LookRotation(cf));
                yield return StandAt(gar, 3f);
                ServiceInteraction.Instance.OpenMenu(gar);
                GameMenu.ChooseLabel("Engine");
                GameMenu.ChooseLabel("Armour");
                GameMenu.Close();
                Career.CarPaint = 4;
                CarMods.ApplyPaint(car, 4);
                Debug.Log("[CAREER] garage engine=" + Career.EngineLvl + " armour=" + Career.ArmourLvl + " torque=" + car.maxEngineTorque.ToString("0") + " top=" + car.topSpeedKmh.ToString("0"));
                yield return new WaitForSeconds(0.8f);
                Look(car.transform.position + car.transform.right * 7f + Vector3.up * 2.5f, car.transform.position + Vector3.up * 0.8f);
                yield return Snap(dir, "c08_car_painted_lime");
                camController.enabled = true;
            }

            // ---- car dealer
            ServicePoint deal = Services.Nearest(home, ServiceKind.CarDealer);
            if (deal != null)
            {
                Debug.Log("[CAREER] dealer " + deal.Name);
                Career.CarSpec = RealisticTraffic.CarCatalog[3].Path;
                Career.CarPaint = 1;
                CarMods.ApplyAll(car);
                yield return new WaitForSeconds(0.8f);
                Look(car.transform.position + car.transform.right * 7f + Vector3.up * 2.5f, car.transform.position + Vector3.up * 0.8f);
                yield return Snap(dir, "c09_dealer_car_black");
                camController.enabled = true;
            }

            // ---- a gang job: enemies spawn, shoot back; take them down
            MissionSystem ms = MissionSystem.Instance;
            Mission gang = ms.GangJob();
            ms.Begin(gang);
            yield return new WaitForSeconds(0.5f);
            MissionSystem.GoTo go = gang.Steps[0] as MissionSystem.GoTo;
            if (go != null)
            {
                interaction.PlaceOnFootAt(world.GroundedPosition(go.Pos + Vector3.forward * 14f, 0.1f), Quaternion.LookRotation(Vector3.back));
                camController.SnapBehind();
            }
            yield return new WaitForSeconds(3f);
            yield return Snap(dir, "c10_gang_fight");
            Debug.Log("[CAREER] gang step=" + ms.StepIndex + " health=" + PlayerHealth.Instance.Health.ToString("0") + " armour=" + PlayerHealth.Instance.Armour.ToString("0"));
            foreach (NpcWalker w in FindObjectsByType<NpcWalker>(FindObjectsSortMode.None))
                if (w.Scripted && w.Brain is Hostile) w.TakeHit(9999f, w.transform.position + Vector3.up, Vector3.forward, 50f, false);
            yield return new WaitForSeconds(1f);
            Debug.Log("[CAREER] gang mission active=" + (ms.Active != null) + " jobs=" + Career.JobsDone + " money=" + Career.Money);
            PlayerHealth.Instance.Heal(100f);

            // ---- a story mission from the contact
            if (ms.Contact != null)
            {
                interaction.PlaceOnFootAt(world.GroundedPosition(ms.Contact.Entrance + ms.Contact.Facing * Vector3.forward * 3f, 0.1f), ms.Contact.Facing);
                camController.SnapBehind();
                yield return new WaitForSeconds(0.8f);
                yield return Snap(dir, "c11_story_contact");
                Debug.Log("[CAREER] at contact=" + ms.AtContact);
                ms.Begin(ms.StoryMission(0));
                yield return new WaitForSeconds(1f);
                yield return Snap(dir, "c12_story_started");
                Debug.Log("[CAREER] story step=" + ms.StepIndex + " text=" + (ms.Active != null ? ms.Active.Steps[ms.StepIndex].Text : "-"));
                ms.Cancel();
            }

            // ---- police: foot officers, roadblock, helicopter
            WantedSystem.Instance.AddCrime(13f);
            yield return new WaitForSeconds(9f);
            yield return Snap(dir, "c13_wanted5_on_foot");
            Debug.Log("[CAREER] stars=" + WantedSystem.Instance.Stars + " cops=" + WantedSystem.Instance.Cops.Count + " officers=" + PoliceForce.Instance.OfficerCount + " heli=" + PoliceForce.Instance.HeliActive + " health=" + PlayerHealth.Instance.Health.ToString("0"));
            WantedSystem.Instance.Clear();
            yield return new WaitForSeconds(7f);
            Debug.Log("[CAREER] after clear officers=" + PoliceForce.Instance.OfficerCount + " heli=" + PoliceForce.Instance.HeliActive);

            // ---- death and the hospital
            PlayerHealth.Instance.Damage(500f, "test");
            yield return new WaitForSeconds(3.5f);
            Debug.Log("[CAREER] after death at " + character.transform.position.ToString("F0") + " health=" + PlayerHealth.Instance.Health.ToString("0") + " money=" + Career.Money);
            yield return Snap(dir, "c14_after_hospital");

            // ---- weather
            weather.SetState(WeatherState.Storm, true);
            yield return new WaitForSeconds(6f);
            yield return Snap(dir, "c15_storm");
            weather.SetState(WeatherState.Fog, true);
            yield return new WaitForSeconds(2f);
            yield return Snap(dir, "c16_fog");
            weather.SetState(WeatherState.Clear, true);

            // ---- helicopter: board, climb, fly
            if (HeliController.Instance != null)
            {
                HeliController h = HeliController.Instance;
                interaction.PlaceOnFootAt(world.GroundedPosition(h.transform.position + h.transform.right * 5f, 0.1f), Quaternion.identity);
                yield return new WaitForSeconds(0.5f);
                yield return Snap(dir, "c17_heli_pad");
                RideSystem.Instance.Board(h);
                yield return new WaitForSeconds(2.5f);
                HeliController.TestLift = 1f;
                yield return new WaitForSeconds(4f);
                HeliController.TestLift = 0f;
                HeliController.TestForward = 1f;
                yield return new WaitForSeconds(4f);
                yield return Snap(dir, "c18_heli_flying");
                Debug.Log("[CAREER] heli airborne=" + h.Airborne + " alt=" + h.Altitude.ToString("0") + " speed=" + h.SpeedMs.ToString("0"));
                HeliController.TestForward = 0f;
                RideSystem.Instance.ForceLeave(world.GroundedPosition(h.transform.position, 0.1f), Quaternion.identity);
            }

            // ---- a bike
            if (BikeController.AllBikes.Count > 0)
            {
                BikeController b = BikeController.AllBikes[0];
                interaction.PlaceOnFootAt(world.GroundedPosition(b.transform.position - b.transform.right * 1.5f, 0.1f), b.transform.rotation);
                yield return new WaitForSeconds(0.5f);
                yield return Snap(dir, "c19_bike_parked");
                {
                    // ride it along the nearest road (it is parked nose-in on the pavement)
                    Vector3 rp; Quaternion rr;
                    world.GetResetPose(b.transform.position, b.transform.forward, out rp, out rr);
                    b.Teleport(rp, rr.eulerAngles.y);
                }
                RideSystem.Instance.Board(b);
                GameInput.TouchVertical = 1f;
                yield return new WaitForSeconds(0.3f);
                Vector3 b0 = b.transform.position;
                yield return new WaitForSeconds(2f);
                yield return Snap(dir, "c20_bike_riding");
                Debug.Log("[CAREER] bike moved " + Vector3.Distance(b0, b.transform.position).ToString("0") + " m, speed " + b.SpeedMs.ToString("0"));
                GameInput.TouchVertical = 0f;
                RideSystem.Instance.ForceLeave(world.GroundedPosition(b.transform.position - b.transform.right * 1.5f, 0.1f), Quaternion.identity);
            }

            // ---- cruise ship and the stadium from the air
            if (CruiseShip.Instance != null)
            {
                Transform s = CruiseShip.Instance.transform;
                Look(s.position + s.right * 160f + Vector3.up * 60f, s.position + Vector3.up * 15f);
                yield return new WaitForSeconds(1.5f);
                yield return Snap(dir, "c21_cruise_ship");
                camController.enabled = true;
            }
            foreach (MapLandmark m in world.Landmarks)
            {
                if (!m.Name.Contains("Stadium")) continue;
                Vector3 c = new Vector3(m.Pos.x, world.SampleHeight(m.Pos.x, m.Pos.y), m.Pos.y);
                Look(c + new Vector3(120f, 90f, -120f), c);
                yield return new WaitForSeconds(2f);
                yield return Snap(dir, "c22_stadium");
                camController.enabled = true;
                break;
            }

            // ---- save / load round trip
            SaveGame(false);
            SaveData d = SaveSystem.Load();
            Debug.Log("[CAREER] saved money=" + (d != null ? d.money : -1) + " story=" + (d != null ? d.story : -1) + " weapons=" + (d != null ? d.weaponsOwned : -1) + " car=" + (d != null ? d.carSpec : "-") + " outfit=" + (d != null ? d.outfit : -1));
            Debug.Log("[CAREER] done");
            Application.Quit();
        }

        void Look(Vector3 from, Vector3 at)
        {
            camController.enabled = false;
            LookFrom(from, at);
        }

        IEnumerator StandAt(ServicePoint sp, float out_)
        {
            Vector3 p = world.GroundedPosition(sp.Entrance + sp.Facing * Vector3.forward * out_, 0.1f);
            interaction.PlaceOnFootAt(p, sp.Facing * Quaternion.Euler(0f, 180f, 0f));
            camController.SnapBehind();
            yield return new WaitForSeconds(0.8f);
        }
    }
}
