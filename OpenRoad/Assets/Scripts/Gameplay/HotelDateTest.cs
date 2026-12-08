using System.Collections;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>Automated check of the hotel date (-owdDateShots &lt;dir&gt;): every moment posed and photographed. Logs [DATE].</summary>
    public partial class GameBootstrap
    {
        IEnumerator DateShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(3f);
            GrandHotel h = GrandHotel.Instance;
            if (h == null) { Debug.Log("[DATE] no hotel"); Application.Quit(); yield break; }
            h.Book();
            int num = h.BookedNumber;
            GrandHotel.Door door = h.DoorOf(num);
            h.TryToggle(door);
            interaction.PlaceOnFootAt(h.RoomPoint(num, 0.4f, 0.15f, 3.6f), h.RoomRotation(num));
            camController.SnapBehind();
            HotelDate hd = HotelDate.Get(h);
            hd.BookDate();
            yield return new WaitForSeconds(2.5f);
            Debug.Log("[DATE] room " + num + " girl=" + (hd.Girl != null ? hd.Girl.name + " model=" + hd.Girl.Body.name + " h=" + hd.Girl.Body.BodyHeight.ToString("0.00") : "none") + " near=" + hd.Near);
            if (hd.Girl == null) { Application.Quit(); yield break; }
            Quaternion rr = h.RoomRotation(num);
            Vector3 c = h.RoomPoint(num, 0.4f, 0.05f, 6f);
            Look(h.RoomPoint(num, -1.2f, 1.7f, 3.2f), hd.Girl.transform.position + Vector3.up * 1.2f);
            yield return new WaitForSeconds(0.6f);
            yield return Snap(dir, "d01_waiting");
            camController.enabled = true;
            interaction.PlaceOnFootAt(h.RoomPoint(num, 0.6f, 0.15f, 5.3f), rr);
            yield return new WaitForSeconds(0.8f);
            Debug.Log("[DATE] near after walking up=" + hd.Near + " girlAt=" + (Quaternion.Inverse(h.Facing) * (hd.Girl.transform.position - h.Origin)).ToString("F2") + " spot=" + (Quaternion.Inverse(h.Facing) * (h.RoomPoint(num, 0.6f, 0.05f, 6.6f) - h.Origin)).ToString("F2") + " me=" + (Quaternion.Inverse(h.Facing) * (interaction.PlayerTransform.position - h.Origin)).ToString("F2") + " onFoot=" + interaction.IsOnFoot + " trans=" + interaction.IsTransitioning + " active=" + hd.Girl.gameObject.activeSelf);
            yield return Snap(dir, "d02_prompt");
            hd.DebugSetMood(5);

            PlayerCharacterController me = interaction.Player;
            int idx = 3;
            foreach (HotelDate.Act a in new[] { HotelDate.Act.Kiss, HotelDate.Act.Hug, HotelDate.Act.NeckKiss, HotelDate.Act.Dance })
            {
                hd.DebugPlay(a, 7.5f);
                yield return new WaitForSeconds(2.6f);
                yield return Snap(dir, "d" + (idx++).ToString("00") + "_" + a + "_cinematic");
                PlayerCharacterController her = hd.Girl.Body;
                Log(a, me, her);
                HotelDate.DebugCamFree = true;
                Vector3 mid = (me.transform.position + her.transform.position) * 0.5f;
                Vector3 axis = (her.transform.position - me.transform.position); axis.y = 0f; axis.Normalize();
                Vector3 side = Vector3.Cross(Vector3.up, axis);
                float hy = a == HotelDate.Act.Dance ? 1.2f : 1.5f;
                Look(mid + side * 1.25f + Vector3.up * hy, mid + Vector3.up * (hy - 0.05f));
                yield return new WaitForSeconds(0.25f);
                yield return Snap(dir, "d" + (idx++).ToString("00") + "_" + a + "_side_close");
                Look(mid - side * 1.4f + axis * 0.9f + Vector3.up * (hy + 0.1f), mid + Vector3.up * (hy - 0.1f));
                yield return new WaitForSeconds(0.25f);
                yield return Snap(dir, "d" + (idx++).ToString("00") + "_" + a + "_over_her_shoulder");
                Look(mid - side * 0.6f - axis * 1.6f + Vector3.up * (hy + 0.25f), mid + Vector3.up * (hy - 0.15f));
                yield return new WaitForSeconds(0.25f);
                yield return Snap(dir, "d" + (idx++).ToString("00") + "_" + a + "_behind_him");
                HotelDate.DebugCamFree = false;
                while (hd.Busy) yield return null;
                yield return new WaitForSeconds(0.6f);
            }

            // swimwear
            interaction.PlaceOnFootAt(h.RoomPoint(num, 0.6f, 0.15f, 5.3f), rr);
            hd.DebugChange();
            yield return new WaitForSeconds(1.2f);
            Debug.Log("[DATE] changing busy=" + hd.Busy);
            while (hd.Busy) yield return null;
            yield return new WaitForSeconds(0.5f);
            Look(h.RoomPoint(num, -0.8f, 1.6f, 3.6f), hd.Girl.transform.position + Vector3.up * 1.0f);
            yield return new WaitForSeconds(0.4f);
            yield return Snap(dir, "d20_swimwear");
            Debug.Log("[DATE] swimwear=" + hd.Swimwear + " mood=" + hd.Mood);
            camController.enabled = true;
            hd.DebugPlay(HotelDate.Act.Kiss, 6f);
            yield return new WaitForSeconds(2.6f);
            yield return Snap(dir, "d21_swim_kiss");
            while (hd.Busy) yield return null;
            hd.EndDate(true);
            yield return new WaitForSeconds(0.5f);
            Debug.Log("[DATE] ended girl=" + (hd.Girl != null) + " booked=" + hd.Booked + " playerControl=" + me.ControlEnabled);
            Debug.Log("[DATE] done");
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        static void Log(HotelDate.Act a, PlayerCharacterController me, PlayerCharacterController her)
        {
            string s = "[DATE] " + a + " heads=" + Vector3.Distance(me.BoneHead.position, her.BoneHead.position).ToString("0.00");
            if (me.BoneLHand != null) s += " meL=" + Vector3.Distance(me.BoneLHand.position, me.EmbLHand).ToString("0.00") + " meR=" + Vector3.Distance(me.BoneRHand.position, me.EmbRHand).ToString("0.00");
            else s += " meHands=none";
            if (her.BoneLHand != null) s += " herL=" + Vector3.Distance(her.BoneLHand.position, her.EmbLHand).ToString("0.00") + " herR=" + Vector3.Distance(her.BoneRHand.position, her.EmbRHand).ToString("0.00") + " (" + her.BoneLHand.name + ")";
            else s += " herHands=none";
            s += " w=" + me.EmbraceWeight.ToString("0.0") + "/" + her.EmbraceWeight.ToString("0.0");
            Debug.Log(s);
        }
    }
}
