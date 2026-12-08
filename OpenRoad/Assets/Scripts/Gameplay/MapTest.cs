using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Automated check of the zoomable world map and the walk-in homes (-owdMapShots &lt;dir&gt;).
    /// Logs [MAP] / [HOUSE] lines, takes screenshots, then quits.
    /// </summary>
    public partial class GameBootstrap
    {
        IEnumerator MapShotsTest(string dir)
        {
            System.IO.Directory.CreateDirectory(dir);
            yield return new WaitForSeconds(3f);

            var byKind = new Dictionary<ServiceKind, int>();
            foreach (ServicePoint s in Services.All) { int n; byKind.TryGetValue(s.Kind, out n); byKind[s.Kind] = n + 1; }
            string line = "";
            foreach (var kv in byKind) line += kv.Key + "=" + kv.Value + " ";
            Debug.Log("[MAP] services " + Services.All.Count + ": " + line);
            WorldMapView mv = WorldMapView.Instance;
            Debug.Log("[MAP] view=" + (mv != null) + " icons=" + (mv != null ? mv.IconCount : 0) + " roadLabels=" + WorldMapView.RoadLabels);
            var regions = new Dictionary<string, int>();
            foreach (ServicePoint s in Services.All)
            {
                if (s.Kind != ServiceKind.House) continue;
                string r = s.Name.Substring(s.Name.IndexOf(',') + 2);
                int n; regions.TryGetValue(r, out n); regions[r] = n + 1;
            }
            line = "";
            foreach (var kv in regions) line += kv.Key + "=" + kv.Value + " ";
            Debug.Log("[HOUSE] by region: " + line);

            // ---- the map at different zooms
            Vector3 me = interaction.PlayerTransform.position;
            hud.SetFullMapOpen(true);
            yield return null;
            yield return null;
            mv.DebugSet(1f, Vector2.zero);
            yield return new WaitForSeconds(0.5f);
            yield return Snap(dir, "m01_map_all");
            mv.DebugSet(2.5f, new Vector2(me.x, me.z));
            yield return new WaitForSeconds(0.3f);
            yield return Snap(dir, "m02_map_x2_5_player");
            mv.RouteToNearest(ServiceKind.Nightclub);
            yield return new WaitForSeconds(1.5f);
            ServicePoint club = Services.Nearest(me, ServiceKind.Nightclub);
            Debug.Log("[MAP] gps to club=" + (club != null ? club.Name : "none") + " has=" + GpsRoute.Instance.HasWaypoint + " route=" + GpsRoute.Instance.RouteMeters.ToString("0") + " m zoom=" + mv.Zoom.ToString("0.0"));
            yield return Snap(dir, "m03_map_route_club");
            mv.DebugSet(6f, new Vector2(me.x, me.z));
            yield return new WaitForSeconds(0.3f);
            yield return Snap(dir, "m04_map_x6");
            mv.DebugSet(12f, new Vector2(me.x, me.z));
            yield return new WaitForSeconds(0.3f);
            yield return Snap(dir, "m05_map_x12");
            // other cities, zoomed in
            foreach (var c in new[] { new Vector2(2900f, 300f), new Vector2(0f, 2900f), new Vector2(-2600f, 0f), new Vector2(200f, -2700f) })
            {
                mv.DebugSet(4f, c);
                yield return new WaitForSeconds(0.3f);
                yield return Snap(dir, "m06_map_city_" + c.x.ToString("0") + "_" + c.y.ToString("0"));
            }
            GpsRoute.Instance.ClearWaypoint();
            hud.SetFullMapOpen(false);
            yield return new WaitForSeconds(0.5f);

            // ---- houses: one in each region, walk to the door, go in, use the bed, come out
            var tested = new HashSet<string>();
            int idx = 0, ok = 0, tried = 0;
            foreach (ServicePoint sp in new List<ServicePoint>(Services.All))
            {
                if (sp.Kind != ServiceKind.House) continue;
                string r = sp.Name.Substring(sp.Name.IndexOf(',') + 2);
                if (!tested.Add(r)) continue;
                tried++;
                idx++;
                PlayerHealth.Instance.Heal(100f);
                Vector3 front = Interiors.OutsideSpot(sp);
                bool blocked = Physics.CheckCapsule(front + Vector3.up * 0.4f, front + Vector3.up * 1.5f, 0.25f, ~0, QueryTriggerInteraction.Ignore);
                interaction.PlaceOnFootAt(front, sp.Facing * Quaternion.Euler(0f, 180f, 0f));
                camController.SnapBehind();
                yield return new WaitForSeconds(1.2f);
                Vector3 settled = interaction.PlayerTransform.position;
                ServicePoint near = Services.NearestAny(settled, 3.2f);
                Debug.Log("[HOUSE] " + sp.Name + " door at " + sp.Entrance.ToString("F1") + " stand=" + front.ToString("F1") + " settled=" + settled.ToString("F1") + " blocked=" + blocked + " promptFor=" + (near != null ? near.Name : "none"));
                Look(sp.Entrance + sp.Facing * new Vector3(3f, 3.5f, 9f), sp.Entrance + Vector3.up * 1.5f - sp.Facing * Vector3.forward * 2f);
                yield return new WaitForSeconds(0.6f);
                yield return Snap(dir, "h" + idx.ToString("00") + "a_door_" + Safe(r));
                camController.enabled = true;

                Interiors.Enter(sp);
                yield return new WaitForSeconds(1.5f);
                Vector3 inside = interaction.PlayerTransform.position;
                bool inOk = Interiors.IsInside && inside.y > sp.Entrance.y + Interiors.Lift - 3f;
                yield return Snap(dir, "h" + idx.ToString("00") + "b_inside_" + Safe(r));
                // walk over to the bed
                interaction.PlaceOnFootAt(Interiors.CounterPos + Vector3.up * 0.1f, sp.Facing);
                camController.SnapBehind();
                yield return new WaitForSeconds(1f);
                Vector3 atBed = interaction.PlayerTransform.position;
                ServiceInteraction.Instance.OpenMenu(sp);
                yield return new WaitForSeconds(0.4f);
                yield return Snap(dir, "h" + idx.ToString("00") + "c_bed_menu_" + Safe(r));
                bool menu = GameMenu.IsOpen;
                GameMenu.Close();
                yield return new WaitForSeconds(0.3f);
                Interiors.Leave(true);
                yield return new WaitForSeconds(1.2f);
                Vector3 outP = interaction.PlayerTransform.position;
                bool outOk = !Interiors.IsInside && Mathf.Abs(outP.y - sp.Entrance.y) < 3f && Vector3.Distance(outP, sp.Entrance) < 6f;
                Debug.Log("[HOUSE] " + sp.Name + " inside=" + inOk + " y=" + inside.y.ToString("0.0") + " bed=" + atBed.ToString("F1") + " fellThrough=" + (atBed.y < Interiors.CounterPos.y - 1f) + " menu=" + menu + " out=" + outOk + " at " + outP.ToString("F1"));
                if (inOk && outOk && menu) ok++;
                if (tried >= 9) break;
            }
            Debug.Log("[HOUSE] passed " + ok + "/" + tried);

            // ---- a Northgate street with gates, from the air
            ServicePoint ng = Services.All.Find(s => s.Kind == ServiceKind.House && s.Name.Contains("Northgate"));
            if (ng != null)
            {
                Look(ng.Entrance + ng.Facing * new Vector3(-6f, 14f, 22f), ng.Entrance);
                yield return new WaitForSeconds(1f);
                yield return Snap(dir, "h20_northgate_gates");
                camController.enabled = true;
            }

            // ---- every club: walk up from the street, go in, dancers?, come out
            int ci = 0, clubsOk = 0, clubsAll = 0;
            foreach (ServicePoint c in new List<ServicePoint>(Services.All))
            {
                if (c.Kind != ServiceKind.Nightclub) continue;
                clubsAll++;
                ci++;
                PlayerHealth.Instance.Heal(100f);
                Vector3 start = c.Entrance + c.Facing * Vector3.forward * 11f;
                RaycastHit gh;
                start = Physics.Raycast(start + Vector3.up * 3f, Vector3.down, out gh, 10f, ~0, QueryTriggerInteraction.Ignore) ? gh.point + Vector3.up * 0.1f : world.GroundedPosition(start, 0.1f);
                interaction.PlaceOnFootAt(start, c.Facing * Quaternion.Euler(0f, 180f, 0f));
                camController.SnapBehind();
                yield return new WaitForSeconds(0.5f);
                ServicePoint near = null;
                float t = 0f;
                while (t < 7f)
                {
                    Vector3 to = c.Entrance - interaction.PlayerTransform.position; to.y = 0f;
                    if (to.sqrMagnitude > 0.01f) interaction.PlayerTransform.rotation = Quaternion.LookRotation(to);
                    GameInput.ForcedVertical = 1f;
                    near = Services.NearestAny(interaction.PlayerTransform.position, 3.2f);
                    if (near == c) break;
                    t += Time.deltaTime;
                    yield return null;
                }
                GameInput.ForcedVertical = 0f;
                bool reached = near == c;
                if (ci <= 4) yield return Snap(dir, "c" + ci.ToString("00") + "a_club_door");
                Interiors.Enter(c);
                yield return new WaitForSeconds(2f);
                bool inside = Interiors.IsInside;
                int dancers = Interiors.Dancers;
                if (ci <= 2) yield return Snap(dir, "c" + ci.ToString("00") + "b_club_inside");
                Interiors.Leave(true);
                yield return new WaitForSeconds(0.6f);
                Debug.Log("[CLUB] " + c.Name + " at " + c.Entrance.ToString("F0") + " walkedTo=" + reached + " in " + t.ToString("0.0") + "s inside=" + inside + " dancers=" + dancers + " out=" + !Interiors.IsInside);
                if (reached && inside && dancers > 0 && !Interiors.IsInside) clubsOk++;
            }
            Debug.Log("[CLUB] passed " + clubsOk + "/" + clubsAll);

            Debug.Log("[MAP] done");
            yield return new WaitForSeconds(0.5f);
            Application.Quit();
        }

        static string Safe(string s)
        {
            var sb = new System.Text.StringBuilder();
            foreach (char c in s) sb.Append(char.IsLetterOrDigit(c) ? c : '_');
            return sb.ToString();
        }
    }
}
