using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Automated walk-through of the Grand Hotel (-owdHotelShots &lt;dir&gt;): gate, lobby door, reception,
    /// stairs to the booked floor on foot, locked / own suite door, bed menu, roof terrace. Logs [HOTEL].
    /// </summary>
    public partial class GameBootstrap
    {
        int hotelStuck;

        /// <summary>Walks the player (forward input only, turning towards the target) until close enough.</summary>
        IEnumerator WalkTo(GrandHotel h, float lx, float lz, float timeout, string what)
        {
            Vector3 target = h.Origin + h.Facing * new Vector3(lx, 0f, lz);
            float t = 0f;
            while (t < timeout)
            {
                Vector3 p = interaction.PlayerTransform.position;
                Vector3 to = target - p; to.y = 0f;
                if (to.magnitude < 0.6f) break;
                interaction.PlayerTransform.rotation = Quaternion.LookRotation(to);
                camController.SnapBehind();   // on foot, forward is the camera's forward
                GameInput.ForcedVertical = 1f;
                t += Time.deltaTime;
                yield return null;
            }
            GameInput.ForcedVertical = 0f;
            Vector3 e = interaction.PlayerTransform.position;
            Vector3 d2 = target - e; d2.y = 0f;
            if (d2.magnitude >= 0.6f)
            {
                hotelStuck++;
                Debug.Log("[HOTEL] STUCK walking to " + what + " at " + e.ToString("F1") + " (" + d2.magnitude.ToString("0.0") + " m short)");
            }
        }

        IEnumerator HotelShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(3f);
            GrandHotel h = GrandHotel.Instance;
            int clubs = Services.All.FindAll(s => s.Kind == ServiceKind.Nightclub).Count;
            string clubNames = "";
            foreach (ServicePoint s in Services.All) if (s.Kind == ServiceKind.Nightclub) clubNames += s.Name + "; ";
            Debug.Log("[HOTEL] hotel=" + (h != null) + " clubs=" + clubs + " (" + clubNames + ") doors=" + (h != null ? h.Doors.Count : 0));
            if (h == null) { Application.Quit(); yield break; }
            Quaternion f = h.Facing;
            System.Func<float, float, float, Vector3> W = (x, y, z) => h.Origin + f * new Vector3(x, y, z);

            // ---- outside: overview, closed gate
            Look(W(48f, 30f, 52f), W(0f, 10f, -10f));
            yield return new WaitForSeconds(2f);
            yield return Snap(dir, "h01_overview");
            interaction.PlaceOnFootAt(W(0f, 0.1f, 19f), f * Quaternion.Euler(0f, 180f, 0f));
            camController.enabled = true;
            camController.SnapBehind();
            yield return new WaitForSeconds(1.5f);
            yield return Snap(dir, "h02_gate_closed");

            // ---- the player opens the gate and walks in
            GrandHotel.Door gate = h.GateLeaf;
            h.TryToggle(gate);
            yield return new WaitForSeconds(2.5f);
            Debug.Log("[HOTEL] gate open=" + gate.Open + " angle=" + gate.Angle.ToString("0"));
            yield return Snap(dir, "h03_gate_open");
            yield return WalkTo(h, 0f, 10.5f, 8f, "through the gate");
            yield return WalkTo(h, 4.6f, 9.8f, 5f, "round the fountain");
            yield return WalkTo(h, 4.6f, 3f, 6f, "the canopy");
            yield return WalkTo(h, 0.5f, 1.3f, 5f, "the lobby door");
            GrandHotel.Door lobby = h.Doors.Find(d => d.Name == "the lobby door");
            h.TryToggle(lobby);
            yield return new WaitForSeconds(1.2f);
            yield return Snap(dir, "h04_lobby_door_open");
            yield return WalkTo(h, 0f, -3f, 5f, "into the lobby");
            yield return WalkTo(h, -3f, -16.4f, 10f, "the reception");
            Look(W(3f, 2.6f, -11f), W(-3f, 1.2f, -18.5f));
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "h05_reception");
            camController.enabled = true;

            // ---- book a room
            h.Book();
            Debug.Log("[HOTEL] booked room " + h.BookedNumber + " floor " + h.BookedFloor + " room " + h.BookedRoom);
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "h06_booked_message");

            // ---- up the stairs, floor by floor
            yield return WalkTo(h, 6f, -11f, 8f, "the corridor to the stairs");
            yield return WalkTo(h, 14.8f, -11f, 6f, "the stair landing");
            for (int fl = 0; fl < 7; fl++)
            {
                yield return WalkTo(h, 13.5f, -12.9f, 4f, "flight A start f" + fl);
                yield return WalkTo(h, 13.5f, -20.3f, 8f, "flight A top f" + fl);
                yield return WalkTo(h, 15f, -21.1f, 3f, "half landing f" + fl);
                yield return WalkTo(h, 16.5f, -20.3f, 3f, "flight B start f" + fl);
                yield return WalkTo(h, 16.5f, -12.9f, 8f, "flight B top f" + fl);
                yield return WalkTo(h, 15f, -11f, 3f, "landing f" + (fl + 1));
                Vector3 p = interaction.PlayerTransform.position;
                int got = h.FloorAt(p);
                Debug.Log("[HOTEL] climbed to floor " + got + " (want " + (fl + 1) + ") y=" + (p.y - h.Origin.y).ToString("0.0"));
                if (fl == 2) yield return Snap(dir, "h07_stairs_floor3");
                if (fl + 1 == h.BookedFloor) break;
            }
            yield return Snap(dir, "h08_floor_landing");

            // ---- along the corridor to the suite: a neighbour's door is locked, ours opens
            int num = h.BookedNumber;
            GrandHotel.Door mine = h.DoorOf(num);
            Vector3 dl = Quaternion.Inverse(f) * (mine.Center - h.Origin);
            bool front = h.BookedRoom <= 3;
            float corrZ = -11f;
            yield return WalkTo(h, 10f, corrZ, 6f, "corridor start");
            yield return WalkTo(h, dl.x, corrZ, 12f, "outside the suite door");
            int other = h.BookedFloor * 100 + (h.BookedRoom % 6) + 1;
            bool otherOpened = h.TryToggle(h.DoorOf(other));
            bool mineOpened = h.TryToggle(mine);
            yield return new WaitForSeconds(1.2f);
            Debug.Log("[HOTEL] neighbour " + other + " opened=" + otherOpened + "  own " + num + " opened=" + mineOpened + " angle=" + mine.Angle.ToString("0"));
            Look(W(dl.x - 2.5f, dl.y + 0.8f, corrZ + (front ? -1.2f : 1.2f)), mine.Center);
            yield return new WaitForSeconds(0.4f);
            yield return Snap(dir, "h09_suite_door_" + num);
            camController.enabled = true;
            yield return WalkTo(h, dl.x, front ? -8.3f : -13.7f, 4f, "through the suite door");
            Vector3 rc = Quaternion.Inverse(f) * (h.RoomCenter(num) - h.Origin);
            yield return WalkTo(h, rc.x, rc.z, 6f, "the middle of the suite");
            Vector3 c = h.RoomCenter(num);
            Vector3 inward = f * (front ? Vector3.forward : Vector3.back);
            Vector3 side = Vector3.Cross(Vector3.up, inward);
            Look(c + Vector3.up * 2.6f - inward * 4.2f - side * 3.6f, c + inward * 2.5f + side * 1.5f);
            yield return new WaitForSeconds(0.4f);
            yield return Snap(dir, "h10_suite_bedroom");
            Look(c + Vector3.up * 2.6f + inward * 4.3f + side * 3.8f, c - inward * 3.5f - side * 2.5f);
            yield return new WaitForSeconds(0.3f);
            yield return Snap(dir, "h11_suite_kitchen_bath");
            Look(c + Vector3.up * 2.2f - inward * 1.2f - side * 1.2f, c - inward * 3.5f - side * 4f + Vector3.up * 0.6f);
            yield return new WaitForSeconds(0.3f);
            yield return Snap(dir, "h12_suite_bathroom");
            camController.enabled = true;
            Vector3 bl = Quaternion.Inverse(f) * (h.BedSpot(num) - h.Origin);
            yield return WalkTo(h, bl.x, bl.z, 6f, "the bed");
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "h13_by_the_bed");
            Debug.Log("[HOTEL] at bed dist=" + Vector3.Distance(interaction.PlayerTransform.position, h.BedSpot(num)).ToString("0.0"));

            // ---- back out and on up to the terrace
            yield return WalkTo(h, rc.x, rc.z, 5f, "suite middle again");
            yield return WalkTo(h, dl.x, front ? -8.3f : -13.7f, 5f, "suite door (inside)");
            yield return WalkTo(h, dl.x, corrZ, 4f, "back in the corridor");
            yield return WalkTo(h, 14.8f, -11f, 15f, "the stair landing again");
            for (int fl = h.BookedFloor; fl < 7; fl++)
            {
                yield return WalkTo(h, 13.5f, -12.9f, 4f, "flight A start f" + fl);
                yield return WalkTo(h, 13.5f, -20.3f, 8f, "flight A top f" + fl);
                yield return WalkTo(h, 15f, -21.1f, 3f, "half landing f" + fl);
                yield return WalkTo(h, 16.5f, -20.3f, 3f, "flight B start f" + fl);
                yield return WalkTo(h, 16.5f, -12.9f, 8f, "flight B top f" + fl);
                yield return WalkTo(h, 15f, -11f, 3f, "landing f" + (fl + 1));
            }
            yield return WalkTo(h, 5f, -10f, 6f, "out onto the terrace");
            Vector3 tp = interaction.PlayerTransform.position;
            Debug.Log("[HOTEL] terrace floor=" + h.FloorAt(tp) + " y=" + (tp.y - h.Origin.y).ToString("0.0"));
            yield return Snap(dir, "h14_terrace_player");
            Look(W(10f, 34f, 4f), W(-6f, 28f, -12f));
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "h15_terrace_pool");
            Look(W(0f, 4f, 30f), W(0f, 12f, -10f));
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "h16_front");
            Look(W(-8f, 2.2f, -3f), W(8f, 1.2f, -16f));
            yield return new WaitForSeconds(0.3f);
            yield return Snap(dir, "h17_lobby");
            camController.enabled = true;

            Debug.Log("[HOTEL] stuck=" + hotelStuck + " done");
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }
    }
}
