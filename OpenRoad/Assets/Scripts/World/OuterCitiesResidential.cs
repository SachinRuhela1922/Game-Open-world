using UnityEngine;

namespace OpenWorldDriver
{
    public static partial class OuterCities
    {
        /// <summary>
        /// Northgate colony plots: mostly colony houses, packed plot after plot, and now and then one of the
        /// walk-in houses reused from the Westside Colony; cars on the drives, a tree in some front gardens.
        /// </summary>
        static void ResidentialLot(Ctx ctx, Vector3 o, Quaternion face, float w, float d)
        {
            System.Random rng = ctx.Rng;
            KitBatch b = ctx.At(o.x, o.z);
            if (rng.NextDouble() < 0.12 && ctx.RealBudget > 0)
            {
                ModelSpec[] homes = { ColonyBuilder.HouseA, ColonyBuilder.HouseB, ColonyBuilder.HouseC };
                ModelSpec spec = homes[rng.Next(homes.Length)];
                Bounds bb;
                if (RealisticAssets.TryGetBounds(spec, out bb) && bb.size.x < w - 1f && bb.size.z < d - 4f)
                {
                    Vector3 c = Local(o, face, 0f, d * 0.5f - 4f - bb.size.z * 0.5f);
                    GameObject go = RealisticAssets.Spawn(spec, ctx.Models, c + Vector3.up * 0.01f, face);
                    if (go != null)
                    {
                        Layers.SetLayerRecursive(go, Layers.Default);
                        if (!ColonyBuilder.AddMeshColliders(go)) RealisticAssets.AddPieceColliders(go, 1.5f);
                        ColonyBuilder.WalkInHouses.Add(go);
                        Vector3 door = Local(o, face, 0f, d * 0.5f - 4f);
                        ColonyBuilder.EnterableDoors.Add(new Ray(new Vector3(door.x, ctx.Y + 0.2f, door.z), face * Vector3.back));
                        ctx.RealBudget--;
                        PlacedCount++;
                        return;
                    }
                }
            }
            BuildingKit.ColonyHouse(b, o, face, w, d, rng);
            MaybeParkedCar(ctx, Local(o, face, -w * 0.5f + 3.2f, d * 0.5f - 3.2f), face * Quaternion.Euler(0f, 180f, 0f));
            if (rng.NextDouble() < 0.35) BuildingKit.StreetTree(b, Local(o, face, w * 0.3f, d * 0.5f - 2.5f), 5f + (float)rng.NextDouble() * 3f, rng);
        }
    }
}
