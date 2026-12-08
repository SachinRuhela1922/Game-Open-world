using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Traffic vehicles built from the realistic car, bus and truck models (front turned to +Z,
    /// sized to real lengths), with a box collider and a kinematic body for the traffic AI.
    /// Falls back to null when the models are not imported, so the procedural cars are used.
    /// </summary>
    public static class RealisticTraffic
    {
        const string V = "Vehicles/";

        // Yaw turns each model so its front faces +Z (checked on the vehicle line-up screenshot).
        static readonly ModelSpec[] Cars =
        {
            new ModelSpec(V + "Cars/car1", Fit.Length, 4.7f, 270f),
            new ModelSpec(V + "Cars/car3", Fit.Length, 4.5f),
            new ModelSpec(V + "Cars/car4", Fit.Length, 4.8f),
            new ModelSpec(V + "Cars/car5", Fit.Length, 4.5f, 180f),
            new ModelSpec(V + "Cars/car8", Fit.Length, 4.4f),
            new ModelSpec(V + "Cars/car9", Fit.Length, 4.6f) { Hide = new[] { "ground" } },
        };
        static readonly ModelSpec[] Buses =
        {
            new ModelSpec(V + "Heavy/brisbane_city_scania_l94ub_bus_rhd_free", Fit.Length, 12f, 90f),
            new ModelSpec(V + "Heavy/city_bus_-_rigged__-5236", Fit.Length, 11.5f),
            new ModelSpec(V + "Heavy/generic_town_bus", Fit.Length, 11f, 90f),
        };
        static readonly ModelSpec[] Trucks =
        {
            new ModelSpec(V + "Heavy/man_tgx_2010_v8__high-detail_semi-truck", Fit.Length, 6.4f),
            new ModelSpec(V + "Heavy/semi_truck", Fit.Length, 7.0f),
            new ModelSpec(V + "Heavy/delivery_truck", Fit.Length, 7.2f, 180f),
        };

        public static ModelSpec[] AllForShowroom
        {
            get
            {
                var l = new System.Collections.Generic.List<ModelSpec>();
                l.AddRange(Cars); l.AddRange(Buses); l.AddRange(Trucks);
                return l.ToArray();
            }
        }

        static ModelSpec PickFrom(ModelSpec[] list, System.Random rng)
        {
            for (int tries = 0; tries < list.Length * 2; tries++)
            {
                ModelSpec s = list[rng.Next(list.Length)];
                if (RealisticAssets.Template(s) != null) return s;
            }
            return null;
        }

        /// <summary>The drivable car models (car dealer catalogue).</summary>
        public static ModelSpec[] CarCatalog { get { return Cars; } }
        public static ModelSpec CarByPath(string path)
        {
            foreach (ModelSpec m in Cars) if (m.Path == path) return m;
            return null;
        }

        public static ModelSpec PickCar(System.Random rng) { return PickFrom(Cars, rng); }

        /// <summary>A light model for parked cars (car3/4/5/8: 3k-37k triangles), so a full car park stays cheap.</summary>
        public static ModelSpec PickParkedCar(System.Random rng) { return PickFrom(new[] { Cars[1], Cars[2], Cars[3], Cars[4] }, rng); }

        /// <summary>A traffic vehicle (style 0 car, 1 bus, 2 truck), or null when no realistic model is available.</summary>
        public static GameObject Build(System.Random rng, out Vector3 halfExtents, out int style)
        {
            halfExtents = Vector3.zero;
            double r = rng.NextDouble();
            style = r < 0.1 ? 1 : (r < 0.24 ? 2 : 0);
            ModelSpec spec = style == 1 ? PickFrom(Buses, rng) : (style == 2 ? PickFrom(Trucks, rng) : PickFrom(Cars, rng));
            if (spec == null) { style = 0; spec = PickFrom(Cars, rng); }
            if (spec == null) return null;

            GameObject go = RealisticAssets.Spawn(spec, null, Vector3.zero, Quaternion.identity);
            if (go == null) return null;
            go.name = "TrafficVehicle_" + go.name;
            Bounds b;
            RealisticAssets.TryGetBounds(spec, out b);
            LODGroup lod = go.GetComponent<LODGroup>();
            if (lod != null) Object.Destroy(lod); // traffic is already culled by distance

            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, b.size.y * 0.5f + 0.05f, 0f);
            box.size = new Vector3(b.size.x * 0.96f, b.size.y * 0.95f, b.size.z * 0.98f);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            halfExtents = b.extents;
            var look = go.AddComponent<VehicleLook>();
            look.Spec = spec;
            look.Length = b.size.z;
            return go;
        }
    }
}
