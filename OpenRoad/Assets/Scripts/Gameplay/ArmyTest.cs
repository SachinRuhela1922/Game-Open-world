using System.Collections;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Automated check of the army base, military vehicles, radar, nightclub and the bug fixes
    /// (-owdArmyShots &lt;dir&gt;). Logs [ARMY] lines, takes screenshots, then quits.
    /// </summary>
    public partial class GameBootstrap
    {
        IEnumerator ArmyShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(3f);
            ArmyBase b = ArmyBase.Instance;
            Debug.Log("[ARMY] base=" + (b != null) + " tanks=" + (b != null ? b.Tanks.Count : 0) + " jets=" + (b != null ? b.Jets.Count : 0) + " heli=" + (b != null && b.Heli != null) + " guards=" + (b != null ? b.GuardTanks.Count : 0)
                + " clubs=" + Services.All.FindAll(s => s.Kind == ServiceKind.Nightclub).Count + " cheat=" + Career.Unlimited);
            Vector3 home = car.transform.position;

            // ---- paint check on the player's car (an earlier test could not see it)
            CarMods.ApplyPaint(car, 4);
            Look(car.transform.position + car.transform.right * 6f + car.transform.forward * 4f + Vector3.up * 2.5f, car.transform.position + Vector3.up * 0.8f);
            yield return new WaitForSeconds(1f);
            yield return Snap(dir, "a01_car_paint_lime");
            camController.enabled = true;

            // ---- police on foot with no patrol car around
            interaction.PlaceOnFootAt(world.GroundedPosition(home + Vector3.right * 4f, 0.1f), Quaternion.identity);
            yield return new WaitForSeconds(0.5f);
            WantedSystem.Report(9f);
            yield return new WaitForSeconds(12f);
            Debug.Log("[ARMY] stars=" + WantedSystem.Instance.Stars + " officers=" + (PoliceForce.Instance != null ? PoliceForce.Instance.OfficerCount : -1) + " radar=" + (Radar.Instance != null ? Radar.Instance.Visible : -1));
            yield return Snap(dir, "a02_police_radar");
            WantedSystem.Instance.Clear();
            yield return new WaitForSeconds(8f);

            if (b != null)
            {
                // ---- overview from the air
                Look(b.Center + new Vector3(260f, 140f, 160f), b.Center);
                yield return new WaitForSeconds(2.5f);
                yield return Snap(dir, "a03_base_overview");
                Look(b.GatePos + new Vector3(40f, 8f, 18f), b.GatePos + new Vector3(-10f, 4f, 0f));
                yield return new WaitForSeconds(1f);
                yield return Snap(dir, "a04_base_gate");
                camController.enabled = true;

                // ---- walk in: alarm, soldiers, radar
                PlayerHealth.Instance.Heal(100f);
                interaction.PlaceOnFootAt(world.GroundedPosition(b.GatePos + new Vector3(-24f, 0f, 4f), 0.1f), Quaternion.Euler(0f, -90f, 0f));
                camController.SnapBehind();
                yield return new WaitForSeconds(5f);
                Debug.Log("[ARMY] alert=" + b.Alert + " soldiers=" + b.SoldiersAlive + " radar=" + Radar.Instance.Visible + " health=" + PlayerHealth.Instance.Health.ToString("0") + " armour=" + PlayerHealth.Instance.Armour.ToString("0"));
                yield return Snap(dir, "a05_soldiers_attack");

                // ---- take a tank, drive, fire
                TankController t = b.Tanks[0];
                RideSystem.Instance.Board(t);
                yield return new WaitForSeconds(1f);
                Vector3 t0 = t.transform.position;
                TankController.TestThrottle = 1f;
                yield return new WaitForSeconds(3f);
                TankController.TestThrottle = 0f;
                TankController.TestFire = true;
                yield return new WaitForSeconds(0.2f);
                TankController.TestFire = false;
                yield return new WaitForSeconds(0.25f);
                yield return Snap(dir, "a06_tank_fire");
                Debug.Log("[ARMY] tank moved " + Vector3.Distance(t0, t.transform.position).ToString("0") + " m, shells " + t.ShellsFired + " health=" + PlayerHealth.Instance.Health.ToString("0"));
                yield return new WaitForSeconds(2.5f);
                Debug.Log("[ARMY] gunship=" + b.GunshipActive + " guard shots=" + (b.GuardTanks.Count > 0 && b.GuardTanks[0] != null ? b.GuardTanks[0].ShotsFired : -1));
                RideSystem.Instance.ForceLeave(world.GroundedPosition(t.transform.position - t.transform.right * 4f, 0.1f), Quaternion.identity);

                // ---- fighter jet: take off, fire a missile
                JetController j = b.Jets[0];
                PlayerHealth.Instance.Heal(100f);
                RideSystem.Instance.Board(j);
                yield return new WaitForSeconds(0.5f);
                yield return Snap(dir, "a07_jet_on_runway");
                JetController.TestThrottle = 1f;
                float tt = 0f;
                while (!j.Airborne && tt < 14f)
                {
                    JetController.TestPitch = j.SpeedMs > 50f ? 1f : 0f;
                    tt += Time.deltaTime;
                    yield return null;
                }
                JetController.TestPitch = 0.5f;
                yield return new WaitForSeconds(3f);
                JetController.TestPitch = 0f;
                JetController.TestMissile = true;
                yield return null;
                JetController.TestMissile = false;
                JetController.TestGun = true;
                yield return new WaitForSeconds(0.6f);
                yield return Snap(dir, "a08_jet_flying");
                JetController.TestGun = false;
                Debug.Log("[ARMY] jet airborne=" + j.Airborne + " alt=" + j.Altitude.ToString("0") + " speed=" + (j.SpeedMs * 3.6f).ToString("0") + " km/h missiles=" + j.MissilesFired);
                JetController.TestThrottle = 0f;
                RideSystem.Instance.ForceLeave(world.GroundedPosition(b.Center + new Vector3(0f, 0f, 30f), 0.1f), Quaternion.identity);
                j.ResetHome();

                // ---- attack helicopter
                HeliController h = b.Heli;
                if (h != null)
                {
                    RideSystem.Instance.Board(h);
                    yield return new WaitForSeconds(2.5f);
                    HeliController.TestLift = 1f;
                    yield return new WaitForSeconds(3f);
                    HeliController.TestLift = 0f;
                    HeliController.TestGun = true;
                    yield return new WaitForSeconds(0.8f);
                    yield return Snap(dir, "a09_attack_heli");
                    HeliController.TestGun = false;
                    Debug.Log("[ARMY] attack heli alt=" + h.Altitude.ToString("0") + " rounds=" + h.RoundsFired);
                    RideSystem.Instance.ForceLeave(world.GroundedPosition(b.Center, 0.1f), Quaternion.identity);
                }

                // ---- the gunship, seen from the ground
                yield return new WaitForSeconds(4f);
                Debug.Log("[ARMY] gunship=" + b.GunshipActive + " soldiers=" + b.SoldiersAlive + " spawned=" + b.TotalSpawned);
                yield return Snap(dir, "a10_gunship_radar");

                // ---- leave: alert ends
                ArmyBase.TestForceInside = 0f;
                interaction.PlaceOnFootAt(world.GroundedPosition(home + Vector3.right * 4f, 0.1f), Quaternion.identity);
                yield return new WaitForSeconds(2f);
                b.StandDown();
                ArmyBase.TestForceInside = -1f;
                yield return new WaitForSeconds(1f);
                Debug.Log("[ARMY] after leaving alert=" + b.Alert + " soldiers=" + b.SoldiersAlive);
            }

            // ---- nightclub
            PlayerHealth.Instance.Heal(100f);
            ServicePoint club = Services.Nearest(home, ServiceKind.Nightclub);
            if (club != null)
            {
                Debug.Log("[ARMY] club " + club.Name + " dist " + Vector3.Distance(home, club.Entrance).ToString("0"));
                yield return StandAt(club, 6f);
                yield return Snap(dir, "a11_club_outside");
                ServiceInteraction.Instance.OpenMenu(club);
                yield return new WaitForSeconds(0.3f);
                yield return Snap(dir, "a12_club_door_menu");
                GameMenu.ChooseLabel("cover charge");
                yield return new WaitForSeconds(2f);
                Debug.Log("[ARMY] inside club=" + Interiors.IsInside + " dancers=" + Interiors.Dancers + " music=" + (Interiors.Music != null && Interiors.Music.isPlaying));
                yield return Snap(dir, "a13_club_inside");
                Look(Interiors.DanceFloor + (Interiors.CounterPos - Interiors.DanceFloor).normalized * 9f + Vector3.up * 3.2f, Interiors.DanceFloor + Vector3.up * 1f);
                yield return new WaitForSeconds(1f);
                yield return Snap(dir, "a14_club_dancefloor");
                camController.enabled = true;
                character.transform.position = Interiors.CounterPos;
                yield return new WaitForSeconds(0.3f);
                ServiceInteraction.Instance.OpenMenu(Interiors.Inside);
                yield return new WaitForSeconds(0.3f);
                yield return Snap(dir, "a15_club_bar_menu");
                GameMenu.ChooseLabel("round");
                GameMenu.ChooseLabel("Hit the dance floor");
                GameMenu.Close();
                yield return new WaitForSeconds(2.5f);
                camController.SnapBehind();
                yield return new WaitForSeconds(0.5f);
                yield return Snap(dir, "a16_player_dancing");
                Debug.Log("[ARMY] player dancing=" + (GameplayHub.Instance != null && GameplayHub.Instance.Dancing) + " weight=" + character.DanceWeight.ToString("0.0"));
                Interiors.Leave(true);
                yield return new WaitForSeconds(0.5f);
            }

            // ---- a bike, now parked nose-out
            if (BikeController.AllBikes.Count > 0)
            {
                BikeController bk = BikeController.AllBikes[0];
                RideSystem.Instance.Board(bk);
                GameInput.TouchVertical = 1f;
                Vector3 p0 = bk.transform.position;
                yield return new WaitForSeconds(2.5f);
                Debug.Log("[ARMY] bike moved " + Vector3.Distance(p0, bk.transform.position).ToString("0") + " m, speed " + bk.SpeedMs.ToString("0"));
                yield return Snap(dir, "a17_bike");
                GameInput.TouchVertical = 0f;
                RideSystem.Instance.ForceLeave(world.GroundedPosition(bk.transform.position - bk.transform.right * 1.5f, 0.1f), Quaternion.identity);
            }
            Debug.Log("[ARMY] money=" + Career.Money + " done");
            Application.Quit();
        }
    }
}
