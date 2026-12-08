using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Walk-in buildings: the Sketchfab house models have their real doorways in odd places (side
    /// porches, raised stairs) or none on the street side, so on foot the player presses E next to
    /// any walk-in house to step inside onto free floor, and E inside to step back out to the street.
    /// The inside spot is found once per house by probing for a floor with a ceiling above it.
    /// </summary>
    public class HouseEntry : MonoBehaviour
    {
        const float EnterRange = 2.2f;   // metres from the house outline
        const float Radius = 0.26f, Height = CharacterBuilder.TargetHeight;

        PlayerCharacterController player;
        VehicleInteraction interaction;
        CarCameraController cam;

        class House
        {
            public GameObject Go;
            public Bounds B;
            public Vector3 Outside;      // street-side spot in front of the house
            public Quaternion OutsideRot;
            public bool Probed;
            public bool HasInside;
            public Vector3 Inside;
            public Quaternion InsideRot;
            public ServicePoint Fallback;   // no free floor inside the model: use a furnished home room instead
        }

        readonly List<House> houses = new List<House>();
        int builtFrom = -1;
        House insideOf;
        float promptCooldown;

        public void Init(PlayerCharacterController p, VehicleInteraction vi, CarCameraController c)
        {
            player = p;
            interaction = vi;
            cam = c;
        }

        void Collect()
        {
            builtFrom = ColonyBuilder.WalkInHouses.Count;
            houses.Clear();
            foreach (GameObject go in ColonyBuilder.WalkInHouses)
            {
                if (go == null) continue;
                Collider[] cols = go.GetComponentsInChildren<Collider>();
                if (cols.Length == 0) continue;
                Bounds b = cols[0].bounds;
                foreach (Collider c in cols) b.Encapsulate(c.bounds);
                // models face the street along their forward axis
                Vector3 fwd = go.transform.forward; fwd.y = 0f; fwd.Normalize();
                float reach = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(fwd.x), 0f, Mathf.Abs(fwd.z))));
                Vector3 outside = new Vector3(b.center.x, b.min.y, b.center.z) + fwd * (reach + 1.8f);
                outside.y = GroundAt(outside, b.min.y);
                houses.Add(new House { Go = go, B = b, Outside = outside, OutsideRot = Quaternion.LookRotation(fwd) });
            }
        }

        static float GroundAt(Vector3 p, float fallback)
        {
            RaycastHit hit;
            if (Physics.Raycast(new Vector3(p.x, fallback + 30f, p.z), Vector3.down, out hit, 60f, ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y + 0.05f;
            return fallback + 0.1f;
        }

        void Update()
        {
            if (player == null || interaction == null || PauseMenu.IsPaused) return;
            if (builtFrom != ColonyBuilder.WalkInHouses.Count) Collect();
            if (houses.Count == 0) return;
            if (!interaction.IsOnFoot || interaction.IsTransitioning || RideSystem.Current != null) { insideOf = null; return; }
            if (ServiceInteraction.ClaimsE || GameMenu.IsOpen || Interiors.IsInside) return;

            Vector3 p = player.transform.position;
            promptCooldown -= Time.deltaTime;

            // Left the house on foot some other way (reset etc.)?
            if (insideOf != null && !insideOf.B.Contains(p + Vector3.up * 0.5f)) insideOf = null;

            if (insideOf != null)
            {
                Prompt("Press  E  to go outside");
                if (GameInput.HouseDoorPressed) GoOutside(insideOf);
                return;
            }

            House near = null;
            float best = EnterRange;
            foreach (House h in houses)
            {
                float d = Mathf.Sqrt(h.B.SqrDistance(new Vector3(p.x, h.B.center.y, p.z)));
                if (d <= best && Mathf.Abs(p.y - h.B.min.y) < 4f) { best = d; near = h; }
            }
            if (near == null) return;
            if (!near.Probed) Probe(near, p);
            if (!near.HasInside)
            {
                if (near.Fallback == null)
                {
                    string region = WorldLayout.RegionName(near.Outside.x, near.Outside.z) ?? "Oldharbor";
                    near.Fallback = new ServicePoint { Name = "House, " + region, Kind = ServiceKind.House, Entrance = near.Outside, Facing = near.OutsideRot };
                }
                Prompt("Press  E  to go inside");
                if (GameInput.HouseDoorPressed) Interiors.Enter(near.Fallback);
                return;
            }

            Prompt("Press  E  to go inside");
            if (GameInput.HouseDoorPressed) GoInside(near);
        }

        void Prompt(string text)
        {
            if (promptCooldown > 0f || HUD.Instance == null) return;
            HUD.Instance.ShowMessage(text, 0.35f);
            promptCooldown = 0.25f;
        }

        void GoInside(House h)
        {
            interaction.PlaceOnFootAt(h.Inside, h.InsideRot);
            if (cam != null) cam.SnapBehind();
            insideOf = h;
            promptCooldown = 0f;
            if (HUD.Instance != null) HUD.Instance.ShowMessage("Press  E  to go outside", 2f);
            promptCooldown = 2f;
        }

        void GoOutside(House h)
        {
            interaction.PlaceOnFootAt(h.Outside, h.OutsideRot);
            if (cam != null) cam.SnapBehind();
            insideOf = null;
            promptCooldown = 1.2f;
        }

        // ---------------- automated test hooks (-owdColonyShots) ----------------
        public bool DebugEnter(int index, out Vector3 inside)
        {
            inside = Vector3.zero;
            if (builtFrom != ColonyBuilder.WalkInHouses.Count) Collect();
            if (index < 0 || index >= houses.Count) return false;
            House h = houses[index];
            interaction.PlaceOnFootAt(h.Outside, h.OutsideRot);
            if (!h.Probed) Probe(h, h.Outside);
            if (!h.HasInside) return false;
            GoInside(h);
            inside = h.Inside;
            return true;
        }

        public void DebugExit()
        {
            if (insideOf != null) GoOutside(insideOf);
        }

        /// <summary>Finds free ground-floor space inside the house: a floor, a ceiling 2-5 m above it, walls all round.</summary>
        void Probe(House h, Vector3 from)
        {
            h.Probed = true;
            Bounds b = h.B;
            float bestScore = float.MaxValue;
            Vector3 bestPos = Vector3.zero;
            float step = 0.6f;
            for (float x = b.min.x + 0.8f; x <= b.max.x - 0.8f; x += step)
            {
                for (float z = b.min.z + 0.8f; z <= b.max.z - 0.8f; z += step)
                {
                    Vector3 floor;
                    if (!FloorAt(x, z, b, out floor)) continue;
                    StatFloor++;
                    // must be enclosed: something solid within the house in all four directions
                    Vector3 chest = floor + Vector3.up * 1.2f;
                    if (!Enclosed(chest, b)) continue;
                    StatEnclosed++;
                    // a little wider than the player, starting just above the floor (stepOffset covers rugs / sills)
                    const float r = Radius + 0.08f;
                    Vector3 p1 = floor + Vector3.up * (r + 0.12f), p2 = floor + Vector3.up * (Height - r + 0.05f);
                    if (Physics.CheckCapsule(p1, p2, r, ~0, QueryTriggerInteraction.Ignore)) { StatBlocked++; continue; }
                    // prefer the lowest floor near the street side, away from the middle of a wall
                    float score = (floor.y - b.min.y) * 6f + Vector3.Distance(new Vector3(x, 0f, z), new Vector3(h.Outside.x, 0f, h.Outside.z));
                    if (score < bestScore) { bestScore = score; bestPos = floor; }
                }
            }
            if (bestScore < float.MaxValue)
            {
                h.HasInside = true;
                h.Inside = bestPos + Vector3.up * 0.05f;
                Vector3 look = new Vector3(b.center.x - bestPos.x, 0f, b.center.z - bestPos.z);
                h.InsideRot = look.sqrMagnitude > 0.01f ? Quaternion.LookRotation(look) : h.OutsideRot;
            }
            Debug.Log("[HouseEntry] " + h.Go.name + " inside=" + h.HasInside + (h.HasInside ? " at " + h.Inside.ToString("F1") : "") +
                      " b=" + b.ToString("F1") + " noUp=" + StatNoUp + " high=" + StatTooHigh + " room=" + StatRoom + " floor=" + StatFloor + " encl=" + StatEnclosed + " blocked=" + StatBlocked);
            StatNoUp = StatTooHigh = StatRoom = StatFloor = StatEnclosed = StatBlocked = 0;
        }

        static int StatNoUp, StatTooHigh, StatRoom, StatFloor, StatEnclosed, StatBlocked;

        static bool FloorAt(float x, float z, Bounds b, out Vector3 floor)
        {
            floor = Vector3.zero;
            // Mesh colliders are one-sided: a ray going up from just above the ground passes floors from
            // below and stops at the first ceiling; then a ray down from under that ceiling finds the floor.
            // Slabs have an underside too, so keep climbing from ceiling to ceiling until a real room shows up.
            Vector3 o = new Vector3(x, b.min.y - 0.3f, z);
            for (int i = 0; i < 8; i++)
            {
                RaycastHit up;
                if (!Physics.Raycast(o, Vector3.up, out up, 8f, ~0, QueryTriggerInteraction.Ignore)) { StatNoUp++; return false; }
                o = up.point + Vector3.up * 0.03f;
                if (up.point.y > b.min.y + 6.5f) { StatTooHigh++; return false; }
                RaycastHit down;
                if (!Physics.Raycast(up.point - Vector3.up * 0.05f, Vector3.down, out down, 8f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (down.normal.y < 0.85f) continue;
                float room = up.point.y - down.point.y;
                if (room < 2.0f || room > 5.5f) { StatRoom++; continue; }
                if (down.point.y > b.min.y + 2.5f) { StatTooHigh++; return false; } // ground floor only
                if (!b.Contains(down.point + Vector3.up * 0.1f)) continue;
                floor = down.point;
                return true;
            }
            return false;
        }

        static bool Enclosed(Vector3 p, Bounds b)
        {
            Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.left, Vector3.right };
            float maxD = Mathf.Max(b.size.x, b.size.z);
            foreach (Vector3 d in dirs)
            {
                RaycastHit hit;
                if (!Physics.Raycast(p, d, out hit, maxD, ~0, QueryTriggerInteraction.Ignore)) return false;
                if (!b.Contains(hit.point)) return false;
            }
            return true;
        }
    }
}
