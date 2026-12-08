using UnityEngine;

namespace OpenWorldDriver
{
    public static partial class BuildingKit
    {
        /// <summary>Wall colours of colony houses.</summary>
        public static readonly Color[] HomeWalls =
        {
            new Color(0.94f, 0.90f, 0.80f), new Color(0.98f, 0.86f, 0.72f), new Color(0.86f, 0.90f, 0.93f), new Color(0.95f, 0.78f, 0.70f),
            new Color(0.90f, 0.93f, 0.82f), new Color(0.99f, 0.97f, 0.92f), new Color(0.88f, 0.80f, 0.92f), new Color(0.80f, 0.72f, 0.62f),
        };

        /// <summary>
        /// A colony house on its plot (+Z faces the street): one or two floors, flat roof with parapet and
        /// a black water tank or a tiled gable roof, windows with sills, a balcony, front boundary wall with
        /// a gate opening, paved drive and a patch of lawn.
        /// </summary>
        public static void ColonyHouse(KitBatch b, Vector3 o, Quaternion rot, float w, float d, System.Random rng)
        {
            float bw = Mathf.Clamp(w - 4f, 9f, 16f), bd = Mathf.Clamp(d - 13f, 8f, 13f);
            int floors = rng.NextDouble() < 0.6 ? 2 : 1;
            const float fh = 3.2f;
            float h = floors * fh;
            bool brick = rng.NextDouble() < 0.18;
            Material wall = brick ? Brick : Stucco(HomeWalls[rng.Next(HomeWalls.Length)]);
            Material trim = Painted(new Color(0.96f, 0.96f, 0.94f));
            float front = d * 0.5f - 6f;               // house front line (setback for the drive)
            Vector3 hc = L(o, rot, 0f, 0f, front - bd * 0.5f);

            b.Solid(wall, hc + rot * new Vector3(0f, h * 0.5f + 0.3f, 0f), new Vector3(bw, h, bd), rot, 3f);
            b.Box(Concrete, hc + rot * new Vector3(0f, 0.15f, 0f), new Vector3(bw + 0.4f, 0.3f, bd + 0.4f), rot, 3f);
            for (int f = 1; f < floors; f++)
                b.Box(trim, hc + rot * new Vector3(0f, f * fh + 0.3f, bd * 0.5f + 0.08f), new Vector3(bw + 0.1f, 0.22f, 0.18f), rot, 2f);

            // windows and the door on the street side, windows on the back
            int cols = Mathf.Max(2, Mathf.FloorToInt(bw / 3.4f));
            for (int f = 0; f < floors; f++)
                for (int c = 0; c < cols; c++)
                {
                    float x = -bw * 0.5f + (c + 0.5f) * bw / cols;
                    bool door = f == 0 && c == cols / 2;
                    float wy = f * fh + 0.3f + (door ? 1.1f : 1.7f);
                    Vector3 wsize = door ? new Vector3(1.1f, 2.2f, 0.08f) : new Vector3(1.4f, 1.3f, 0.08f);
                    b.Box(door ? Wood : DarkGlass, hc + rot * new Vector3(x, wy, bd * 0.5f + 0.05f), wsize, rot, 1f);
                    b.Box(trim, hc + rot * new Vector3(x, wy - wsize.y * 0.5f - 0.06f, bd * 0.5f + 0.12f), new Vector3(wsize.x + 0.3f, 0.12f, 0.24f), rot, 1f);
                    if (!door) b.Box(DarkGlass, hc + rot * new Vector3(x, wy, -bd * 0.5f - 0.05f), wsize, rot, 1f);
                }
            // balcony on the upper floor
            if (floors == 2 && rng.NextDouble() < 0.7)
            {
                float bx = (rng.NextDouble() < 0.5 ? -1f : 1f) * bw * 0.22f;
                b.Solid(Concrete, hc + rot * new Vector3(bx, fh + 0.3f, bd * 0.5f + 0.75f), new Vector3(bw * 0.4f, 0.2f, 1.5f), rot, 2f);
                b.Box(trim, hc + rot * new Vector3(bx, fh + 0.85f, bd * 0.5f + 1.45f), new Vector3(bw * 0.4f, 0.9f, 0.1f), rot, 1f);
            }
            if (rng.NextDouble() < 0.62)
            {
                // flat roof, parapet, water tank on a stand, stair head room
                float top = h + 0.3f;
                b.Box(RoofFlat, hc + rot * new Vector3(0f, top + 0.04f, 0f), new Vector3(bw, 0.08f, bd), rot, 4f);
                for (int s = -1; s <= 1; s += 2)
                {
                    b.Box(wall, hc + rot * new Vector3(0f, top + 0.5f, s * (bd * 0.5f - 0.1f)), new Vector3(bw, 1f, 0.2f), rot, 2f);
                    b.Box(wall, hc + rot * new Vector3(s * (bw * 0.5f - 0.1f), top + 0.5f, 0f), new Vector3(0.2f, 1f, bd), rot, 2f);
                }
                Vector3 tank = hc + rot * new Vector3(bw * 0.25f, top, -bd * 0.2f);
                b.Box(Steel, tank + Vector3.up * 0.6f, new Vector3(1.6f, 1.2f, 1.6f), rot, 1f);
                b.For(Painted(new Color(0.08f, 0.08f, 0.09f))).AddCylinder(0, tank + Vector3.up * 1.2f, 0.75f, 1.5f, 12, Quaternion.identity, true);
                b.Box(wall, hc + rot * new Vector3(-bw * 0.25f, top + 1.2f, -bd * 0.2f), new Vector3(2.6f, 2.4f, 2.8f), rot, 2f);
            }
            else
            {
                b.For(rng.NextDouble() < 0.5 ? Tiles : DarkRoof).AddGableRoof(0, hc + rot * new Vector3(0f, h + 0.3f, 0f), bw + 0.8f, bd + 0.9f, 2.4f, rot, -1);
            }

            // plot: paved drive, lawn, front wall with a gate opening and two pillars
            float gate = -w * 0.5f + 3.2f;
            b.Box(Sidewalk, L(o, rot, gate, 0.05f, d * 0.5f - 3f), new Vector3(3.6f, 0.08f, 6f), rot, 2f);
            b.Box(Lawn, L(o, rot, w * 0.18f, 0.03f, d * 0.5f - 3f), new Vector3(w * 0.55f, 0.05f, 5.6f), rot, 4f);
            Material bwall = Stucco(new Color(0.85f, 0.83f, 0.78f));
            float gx0 = gate - 1.8f, gx1 = gate + 1.8f;
            float leftLen = gx0 + w * 0.5f, rightLen = w * 0.5f - gx1;
            if (leftLen > 0.3f) b.Solid(bwall, L(o, rot, -w * 0.5f + leftLen * 0.5f, 0.6f, d * 0.5f - 0.3f), new Vector3(leftLen, 1.2f, 0.25f), rot, 2f);
            b.Solid(bwall, L(o, rot, gx1 + rightLen * 0.5f, 0.6f, d * 0.5f - 0.3f), new Vector3(rightLen, 1.2f, 0.25f), rot, 2f);
            for (int s = -1; s <= 1; s += 2)
                b.Solid(trim, L(o, rot, gate + s * 1.9f, 0.8f, d * 0.5f - 0.3f), new Vector3(0.45f, 1.6f, 0.45f), rot, 1f);
            // side walls between plots
            b.Box(bwall, L(o, rot, w * 0.5f - 0.12f, 0.6f, 0f), new Vector3(0.2f, 1.2f, d - 1f), rot, 2f);
            // an iron gate swung open against the boundary wall, a door step and a porch lamp
            Material iron = Painted(new Color(0.12f, 0.12f, 0.13f));
            for (int s2 = -1; s2 <= 1; s2 += 2)
            {
                Quaternion leaf = rot * Quaternion.Euler(0f, -s2 * 80f, 0f);
                Vector3 hinge = L(o, rot, gate + s2 * 1.65f, 0f, d * 0.5f - 0.3f);
                Vector3 c = hinge + leaf * new Vector3(-s2 * 0.82f, 0.75f, 0f);
                b.Box(iron, c + Vector3.up * 0.6f, new Vector3(1.6f, 0.06f, 0.05f), leaf, 1f);
                b.Box(iron, c - Vector3.up * 0.6f, new Vector3(1.6f, 0.06f, 0.05f), leaf, 1f);
                for (int k = 0; k < 7; k++)
                    b.Box(iron, c + leaf * new Vector3(-0.75f + k * 0.25f, 0f, 0f), new Vector3(0.04f, 1.3f, 0.04f), leaf, 1f);
            }
            float doorX = -bw * 0.5f + (cols / 2 + 0.5f) * bw / cols;
            b.Box(Concrete, hc + rot * new Vector3(doorX, 0.12f, bd * 0.5f + 0.7f), new Vector3(2f, 0.24f, 1.2f), rot, 1f);
            b.Box(Neon(new Color(1f, 0.85f, 0.55f)), hc + rot * new Vector3(doorX + 0.9f, 2.7f, bd * 0.5f + 0.1f), new Vector3(0.22f, 0.3f, 0.12f), rot, 1f);
            Services.RegisterHouse(hc + rot * new Vector3(doorX, 0.35f, bd * 0.5f + 1.3f), rot);
        }
    }
}
