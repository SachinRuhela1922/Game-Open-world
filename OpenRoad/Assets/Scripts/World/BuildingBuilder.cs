using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Places the Tuscan Villa estate (laid flat at -90 deg X so floor sits cleanly on terrain)
    /// and separates/grounds all 9 buildings from super_low-poly_background_buildings.glb onto
    /// four straight Downtown Skyline blocks connected by Downtown Blvd and Skyline Avenue.
    /// </summary>
    public static class BuildingBuilder
    {
        struct TowerPlacement
        {
            public int index;
            public Vector2 pos;
            public float yaw;
            public float scale;
        }

        // Exact coordinates verified against child bounds (scaled 0.55 for towers, 0.42 for city block)
        // placed inside Blocks A/B/C/D bounded by x=(7.5..164, 176..334) and z=(7.5..164, 176..334)
        static readonly TowerPlacement[] DowntownLayout =
        {
            // Block A (SW of Downtown: x 20..158, z 22..158)
            new TowerPlacement { index = 5, pos = new Vector2(72f, 92f), yaw = 180f, scale = 0.55f },   // Tall Cylinder Skyscraper (99m tall)
            new TowerPlacement { index = 6, pos = new Vector2(126f, 76f), yaw = 270f, scale = 0.55f },  // Tall Tower 7 (51m)
            new TowerPlacement { index = 7, pos = new Vector2(126f, 126f), yaw = 180f, scale = 0.55f }, // Small Office 8 (16m)

            // Block B (NW of Downtown: x 20..158, z 182..322)
            new TowerPlacement { index = 4, pos = new Vector2(62f, 240f), yaw = 0f, scale = 0.55f },    // Cylinder Tower 5 (52m)
            new TowerPlacement { index = 2, pos = new Vector2(116f, 240f), yaw = 90f, scale = 0.55f },  // Tall Tower 3 (42m)

            // Block C (NE of Downtown: x 182..322, z 182..322)
            new TowerPlacement { index = 3, pos = new Vector2(252f, 272f), yaw = 180f, scale = 0.55f }, // Extra Wide Tower 4 (29m)
            new TowerPlacement { index = 0, pos = new Vector2(214f, 214f), yaw = 0f, scale = 0.55f },   // Tower 1 (28m)
            new TowerPlacement { index = 1, pos = new Vector2(278f, 214f), yaw = 0f, scale = 0.55f },   // Wide Tower 2 (20m)

            // Block D (SE of Downtown: x 182..322, z 22..158)
            new TowerPlacement { index = 8, pos = new Vector2(254f, 96f), yaw = 0f, scale = 0.42f },    // Low-poly City Block (98m x 53m x 16m)
        };

        public static void Build(WorldGenerator w, Transform parent)
        {
            var root = new GameObject("BuildingsAndEstates").transform;
            root.SetParent(parent, false);

            BuildVillaEstate(root);
            BuildDowntownSkyscrapers(root, w != null ? w.CityHeight : WorldGenerator.VillaHeight);
        }

        static void BuildVillaEstate(Transform root)
        {
            var villaRoot = new GameObject("VillaEstate").transform;
            villaRoot.SetParent(root, false);

            Material paveMat = MaterialLibrary.Lit("VillaDriveway", new Color(0.56f, 0.51f, 0.44f), null, 0.14f);
            Material curbMat = MaterialLibrary.Lit("VillaCurb", new Color(0.76f, 0.72f, 0.65f), null, 0.18f);

            float y = WorldGenerator.VillaHeight;
            var mb = new MeshBuilder(2);
            mb.AddBox(0, new Vector3(19.0f, y - 0.02f, WorldGenerator.VillaPos.y), new Vector3(23.5f, 0.14f, 11.5f));
            mb.AddBox(0, new Vector3(31.5f, y - 0.01f, WorldGenerator.VillaPos.y), new Vector3(10.0f, 0.14f, 22.0f));
            mb.AddBox(1, new Vector3(18.0f, y + 0.08f, WorldGenerator.VillaPos.y + 6.0f), new Vector3(21.0f, 0.16f, 0.45f));
            mb.AddBox(1, new Vector3(18.0f, y + 0.08f, WorldGenerator.VillaPos.y - 6.0f), new Vector3(21.0f, 0.16f, 0.45f));
            GameObject driveGo = mb.ToGameObject("VillaDriveway", villaRoot, new[] { paveMat, curbMat }, true);
            driveGo.layer = Layers.Default;

            // Game-ready villa baked by the editor (merged, simplified, LODs + light collision mesh)
            GameObject optimized = ModelLoader.Load("VillaOptimized");
            if (optimized != null)
            {
                GameObject v = Object.Instantiate(optimized, villaRoot, false);
                v.name = "TuscanVilla";
                v.transform.SetPositionAndRotation(
                    new Vector3(WorldGenerator.VillaPos.x, WorldGenerator.VillaHeight + 0.03f, WorldGenerator.VillaPos.y),
                    Quaternion.Euler(0f, -90f, 0f));
                Layers.SetLayerRecursive(v, Layers.Default);
                return;
            }

            GameObject prefab = Resources.Load<GameObject>("tuscan_villa_-_italian_villa");
            if (prefab == null) prefab = Resources.Load<GameObject>("Buildings/tuscan_villa_-_italian_villa");
            if (prefab == null)
            {
                Debug.LogWarning("[Open World Driver] Tuscan Villa model not found in Resources.");
                return;
            }

            // Build upright at origin with -90 X rotation (Collada Z-up -> Unity Y-up)
            var villaPivot = new GameObject("TuscanVilla").transform;
            villaPivot.SetParent(villaRoot, false);
            villaPivot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var holder = new GameObject("VillaModelHolder").transform;
            holder.SetParent(villaPivot, false);

            GameObject inst = Object.Instantiate(prefab, holder, false);
            inst.name = prefab.name;
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            StripExtras(inst);

            Physics.SyncTransforms();
            Bounds b = MeasureBounds(villaPivot.gameObject);
            if (b.size.sqrMagnitude > 0.01f)
            {
                float maxFootprint = Mathf.Max(b.size.x, b.size.z);
                float scale = maxFootprint > 0.5f ? 38f / maxFootprint : 1f;
                // Ground floor in GLB is at Z=0 -> Y=0 after -90 X rot; keep foundation (-68.5 * scale) embedded neatly below ground
                float yOff = (b.min.y < -0.08f * b.size.y) ? 0f : -b.min.y * scale;
                holder.localScale = Vector3.one * scale;
                holder.localPosition = new Vector3(-b.center.x * scale, yOff, -b.center.z * scale);
            }

            // Rotate -90 Y so front (+Z) faces West (-X) directly toward VillaDriveway & North-South Expressway
            villaPivot.SetPositionAndRotation(
                new Vector3(WorldGenerator.VillaPos.x, WorldGenerator.VillaHeight + 0.03f, WorldGenerator.VillaPos.y),
                Quaternion.Euler(0f, -90f, 0f));

            Layers.SetLayerRecursive(villaPivot.gameObject, Layers.Default);
            Physics.SyncTransforms();
            AddArchitecturalColliders(inst, 0.35f);
        }

        static void BuildDowntownSkyscrapers(Transform root, float y)
        {
            var cityRoot = new GameObject("DowntownSkyline").transform;
            cityRoot.SetParent(root, false);

            // Concrete urban plaza sidewalks for Blocks A, B, C, D (bounded cleanly between Downtown roads)
            Material plazaMat = MaterialLibrary.Lit("DowntownPlaza", new Color(0.36f, 0.36f, 0.37f), null, 0.12f);
            Material trimMat = MaterialLibrary.Lit("DowntownCurb", new Color(0.75f, 0.76f, 0.78f), null, 0.15f);
            var pmb = new MeshBuilder(2);
            AddPlazaBlock(pmb, 88f, 90f, 134f, 130f, y);   // Block A (SW: x 21..155, z 25..155)
            AddPlazaBlock(pmb, 88f, 250f, 134f, 132f, y);  // Block B (NW: x 21..155, z 184..316)
            AddPlazaBlock(pmb, 252f, 250f, 134f, 132f, y); // Block C (NE: x 185..319, z 184..316)
            AddPlazaBlock(pmb, 252f, 90f, 134f, 130f, y);  // Block D (SE: x 185..319, z 25..155)
            GameObject plazaGo = pmb.ToGameObject("DowntownPlazas", cityRoot, new[] { plazaMat, trimMat }, true);
            plazaGo.layer = Layers.Default;

            // The realistic towers (CityDresser) replace the low-poly skyline pack when they are imported
            if (CityDresser.HasRealSkyline) return;

            GameObject skyPrefab = ModelLoader.Load("super_low-poly_background_buildings");
            if (skyPrefab == null) skyPrefab = Resources.Load<GameObject>("Buildings/super_low-poly_background_buildings");
            if (skyPrefab == null)
            {
                Debug.LogWarning("[Open World Driver] Skyscraper pack not found in Resources.");
                return;
            }

            // Instantiate once rotated -90 X so GLTF_SceneRootNode (+90 X) cancels to upright +Y
            GameObject tempRoot = Object.Instantiate(skyPrefab, Vector3.zero, Quaternion.Euler(-90f, 0f, 0f));
            StripExtras(tempRoot);
            Physics.SyncTransforms();

            Transform group = tempRoot.transform;
            while (group.childCount == 1 && group.GetComponent<Renderer>() == null)
                group = group.GetChild(0);

            int n = group.childCount;
            Transform[] pieces = new Transform[n];
            for (int i = 0; i < n; i++) pieces[i] = group.GetChild(i);

            for (int k = 0; k < DowntownLayout.Length; k++)
            {
                TowerPlacement tp = DowntownLayout[k];
                if (tp.index < 0 || tp.index >= pieces.Length || pieces[tp.index] == null) continue;
                Transform piece = pieces[tp.index];

                var towerPivot = new GameObject("Skyscraper_" + tp.index + "_" + piece.name).transform;
                towerPivot.SetParent(cityRoot, false);
                towerPivot.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                var holder = new GameObject("TowerHolder").transform;
                holder.SetParent(towerPivot, false);
                holder.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

                // Reparent keeping upright world rotation while unrotated towerPivot is at origin
                piece.SetParent(holder, true);
                Physics.SyncTransforms();

                Bounds cb = MeasureBounds(piece.gameObject);
                float s = tp.scale;
                holder.localScale = Vector3.one * s;
                holder.localPosition = new Vector3(-cb.center.x * s, -cb.min.y * s, -cb.center.z * s);

                towerPivot.SetPositionAndRotation(
                    new Vector3(tp.pos.x, y + 0.04f, tp.pos.y),
                    Quaternion.Euler(0f, tp.yaw, 0f));

                Layers.SetLayerRecursive(towerPivot.gameObject, Layers.Default);
                Physics.SyncTransforms();
                AddArchitecturalColliders(piece.gameObject, 0.5f);
            }

            Object.Destroy(tempRoot);
        }

        static void AddPlazaBlock(MeshBuilder mb, float cx, float cz, float w, float d, float y)
        {
            mb.AddBox(0, new Vector3(cx, y - 0.02f, cz), new Vector3(w, 0.14f, d));
            mb.AddBox(1, new Vector3(cx, y + 0.07f, cz + d * 0.5f), new Vector3(w + 0.4f, 0.14f, 0.45f));
            mb.AddBox(1, new Vector3(cx, y + 0.07f, cz - d * 0.5f), new Vector3(w + 0.4f, 0.14f, 0.45f));
            mb.AddBox(1, new Vector3(cx - w * 0.5f, y + 0.07f, cz), new Vector3(0.45f, 0.14f, d + 0.4f));
            mb.AddBox(1, new Vector3(cx + w * 0.5f, y + 0.07f, cz), new Vector3(0.45f, 0.14f, d + 0.4f));
        }

        static void StripExtras(GameObject go)
        {
            foreach (Camera c in go.GetComponentsInChildren<Camera>(true)) Object.Destroy(c);
            foreach (AudioListener al in go.GetComponentsInChildren<AudioListener>(true)) Object.Destroy(al);
            foreach (Light l in go.GetComponentsInChildren<Light>(true)) Object.Destroy(l);
        }

        static Bounds MeasureBounds(GameObject go)
        {
            Bounds b = new Bounds();
            bool hasB = false;
            foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!hasB) { b = r.bounds; hasB = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        static void AddArchitecturalColliders(GameObject go, float minSize)
        {
            foreach (MeshFilter mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh m = mf.sharedMesh;
                if (m == null || m.vertexCount < 12) continue;
                var r = mf.GetComponent<Renderer>();
                if (r != null && r.bounds.size.magnitude < minSize) continue;
                if (mf.GetComponent<Collider>() == null && m.isReadable)
                    mf.gameObject.AddComponent<MeshCollider>().sharedMesh = m;
            }
        }
    }
}
