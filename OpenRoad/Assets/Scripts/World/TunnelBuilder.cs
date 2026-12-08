using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// The Ironvale Tunnel: a concrete tube (walls, vaulted ceiling, lamp strips, kerbs) along the
    /// tunnel road under the northern range, with portal headwalls where it leaves the mountain.
    /// The terrain is opened above it by WorldGenerator.ApplyHoles; the road surface is the road mesh.
    /// </summary>
    public static class TunnelBuilder
    {
        public const float InnerHalf = 9.5f;   // road half-width 7.5 + 2 m walkway each side
        public const float Wall = 2.5f;
        public const float Clear = 7.2f;       // ceiling height above the road
        public const float RoofTop = Clear + 1.4f;

        public static void Build(WorldGenerator w, Transform parent)
        {
            RoadPath tp = w.TunnelPath;
            if (tp == null || w.TunnelZ1 <= w.TunnelZ0) return;

            var root = new GameObject("IronvaleTunnel").transform;
            root.SetParent(parent, false);
            var b = new KitBatch("Tunnel", root);
            b.CastShadows = false;

            Material wall = MaterialLibrary.Lit("Tunnel_Wall", new Color(0.62f, 0.62f, 0.6f), TextureFactory.Concrete(), 0.25f, 0f);
            Material tiles = MaterialLibrary.Lit("Tunnel_Tiles", new Color(0.86f, 0.86f, 0.82f), null, 0.6f, 0f);
            Material dark = MaterialLibrary.Lit("Tunnel_Dark", new Color(0.18f, 0.18f, 0.19f), null, 0.1f, 0f);
            Material lamp = MaterialLibrary.Emissive("Tunnel_Lamp", new Color(1f, 0.86f, 0.6f), new Color(2.6f, 2.1f, 1.3f), null, null, false);
            Material exitSign = MaterialLibrary.Emissive("Tunnel_Exit", new Color(0.1f, 0.6f, 0.2f), new Color(0.2f, 1.6f, 0.4f), null, null, false);

            float z0 = w.TunnelZ0 - 6f, z1 = w.TunnelZ1 + 6f;
            const float seg = 8f;
            int n = 0;
            for (float z = z0; z < z1; z += seg)
            {
                float zm = z + seg * 0.5f;
                float y = WorldGenerator.TunnelRoadY(tp, zm);
                float yA = WorldGenerator.TunnelRoadY(tp, z), yB = WorldGenerator.TunnelRoadY(tp, z + seg);
                float pitch = -Mathf.Atan2(yB - yA, seg) * Mathf.Rad2Deg;
                Quaternion q = Quaternion.Euler(pitch, 0f, 0f);
                float len = seg + 0.15f;

                for (int s = -1; s <= 1; s += 2)
                {
                    // structural wall (outer) and tiled lower lining (inner), raised walkway
                    b.Solid(wall, new Vector3(s * (InnerHalf + Wall * 0.5f), y + RoofTop * 0.5f - 0.5f, zm), new Vector3(Wall, RoofTop + 1f, len), q, 4f);
                    b.Box(tiles, new Vector3(s * (InnerHalf - 0.06f), y + 2.0f, zm), new Vector3(0.12f, 3.2f, len), q, 2f);
                    b.Box(dark, new Vector3(s * (InnerHalf - 0.06f), y + 0.35f, zm), new Vector3(0.14f, 0.5f, len), q, 2f);
                    b.Solid(wall, new Vector3(s * (InnerHalf - 1f), y + 0.15f, zm), new Vector3(2f, 0.5f, len), q, 2f);
                    // lamp strip along the top of each wall
                    b.Box(lamp, new Vector3(s * (InnerHalf - 0.9f), y + Clear - 0.35f, zm), new Vector3(0.35f, 0.12f, seg * 0.7f), q, 1f);
                }
                // ceiling slab, ventilation fans every 120 m
                b.Solid(wall, new Vector3(0f, y + Clear + (RoofTop - Clear) * 0.5f, zm), new Vector3(InnerHalf * 2f + Wall * 2f, RoofTop - Clear, len), q, 4f, true);
                if (n % 15 == 7)
                    for (int s = -1; s <= 1; s += 2)
                        b.For(dark).AddCylinder(0, new Vector3(s * 3.5f, y + Clear - 0.4f, zm - 2.5f), 0.7f, 5f, 12, Quaternion.Euler(90f, 0f, 0f), true);
                if (n % 25 == 12)
                    b.Box(exitSign, new Vector3(InnerHalf - 0.15f, y + 2.6f, zm), new Vector3(0.1f, 0.5f, 1.4f), q, 1f);
                n++;
            }

            // Portal headwalls at both mouths
            foreach (float pz in new[] { z0, z1 })
            {
                float y = WorldGenerator.TunnelRoadY(tp, pz);
                float face = pz == z0 ? -1f : 1f;
                float zc = pz + face * 0.8f;
                const float W = 34f, H = 16f;
                // two piers and the lintel above the opening
                for (int s = -1; s <= 1; s += 2)
                    b.Solid(wall, new Vector3(s * (InnerHalf + (W * 0.5f - InnerHalf) * 0.5f), y + H * 0.5f - 1f, zc), new Vector3(W * 0.5f - InnerHalf, H, 1.6f), Quaternion.identity, 4f);
                b.Solid(wall, new Vector3(0f, y + Clear + (H - 1f - Clear) * 0.5f, zc), new Vector3(InnerHalf * 2f, H - 1f - Clear, 1.6f), Quaternion.identity, 4f, true);
                b.Box(dark, new Vector3(0f, y + H - 0.6f, zc), new Vector3(W + 0.4f, 0.6f, 2f), Quaternion.identity, 2f);
                BuildingKit.Sign(root, "IRONVALE TUNNEL", new Vector3(0f, y + Clear + 2.3f, zc + face * 0.85f),
                    Quaternion.LookRotation(new Vector3(0f, 0f, face), Vector3.up), 1.5f, new Color(1f, 0.85f, 0.35f));
            }
            b.Flush();
            Debug.Log("[Open World Driver] Ironvale Tunnel: " + (w.TunnelZ1 - w.TunnelZ0).ToString("0") + " m under the range.");
        }
    }
}
