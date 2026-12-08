using UnityEngine;
using UnityEngine.Rendering;

namespace OpenWorldDriver
{
    /// <summary>
    /// Builds the player car (with Rigidbody + 4 WheelColliders + CarController + CarAudio)
    /// and lightweight traffic cars from procedural low-poly meshes.
    /// The Setup menu also saves the player car as Assets/Prefabs/PlayerCar.prefab.
    /// </summary>
    public static class CarBuilder
    {
        public const float WheelRadius = 0.36f;
        const float WheelSuspension = 0.22f;

        static readonly Vector3[] WheelPositions =
        {
            new Vector3(-0.82f, 0.5f, 1.36f),  // FL
            new Vector3(0.82f, 0.5f, 1.36f),   // FR
            new Vector3(-0.82f, 0.5f, -1.30f), // RL
            new Vector3(0.82f, 0.5f, -1.30f),  // RR
        };
        static readonly string[] WheelNames = { "FL", "FR", "RL", "RR" };

        static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material[] mats, bool shadows)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats;
            mr.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        static Mesh BuildWheelMesh()
        {
            var mb = new MeshBuilder(3); // 0 rubber, 1 alloy rim, 2 dark inner/hub
            Quaternion axisX = Quaternion.Euler(0f, 0f, -90f); // cylinder up-axis -> +X
            // Wide low-profile tyre + inner sidewall bevel
            mb.AddCylinder(0, new Vector3(-0.14f, 0f, 0f), WheelRadius, 0.28f, 24, axisX, true);
            mb.AddCylinder(2, new Vector3(-0.145f, 0f, 0f), 0.245f, 0.29f, 20, axisX, true);
            // Outer alloy rim barrel + center hub
            mb.AddCylinder(1, new Vector3(-0.148f, 0f, 0f), 0.235f, 0.03f, 20, axisX, false);
            mb.AddCylinder(1, new Vector3(0.118f, 0f, 0f), 0.235f, 0.03f, 20, axisX, false);
            mb.AddCylinder(1, new Vector3(-0.04f, 0f, 0f), 0.068f, 0.19f, 12, axisX, true);
            // 5-spoke star alloy pattern on both faces (mainly visible on outer face)
            for (int i = 0; i < 5; i++)
            {
                float ang = i * 72f;
                Quaternion spokeRot = Quaternion.Euler(ang, 0f, 0f);
                Vector3 dir = spokeRot * Vector3.up;
                mb.AddBox(1, dir * 0.135f + new Vector3(0.125f, 0f, 0f), new Vector3(0.032f, 0.18f, 0.042f), spokeRot);
                mb.AddBox(1, dir * 0.135f + new Vector3(-0.125f, 0f, 0f), new Vector3(0.032f, 0.18f, 0.042f), spokeRot);
            }
            return mb.ToMesh("CarWheel");
        }

        /// <summary>Adds a tapered/sloped hull cross-section from zFront to zBack (zFront &gt; zBack).</summary>
        static void AddHullSection(MeshBuilder mb, int sideSub, int topSub,
            float zFront, float yBotF, float yTopF, float hwBotF, float hwTopF,
            float zBack, float yBotB, float yTopB, float hwBotB, float hwTopB,
            bool capFront = false, bool capBack = false, int frontSub = -1, int backSub = -1)
        {
            // Top
            mb.AddQuad(topSub,
                new Vector3(-hwTopF, yTopF, zFront), new Vector3(-hwTopB, yTopB, zBack),
                new Vector3(hwTopB, yTopB, zBack), new Vector3(hwTopF, yTopF, zFront));
            // Bottom
            mb.AddQuad(sideSub,
                new Vector3(hwBotF, yBotF, zFront), new Vector3(hwBotB, yBotB, zBack),
                new Vector3(-hwBotB, yBotB, zBack), new Vector3(-hwBotF, yBotF, zFront));
            // Left (-X)
            mb.AddQuad(sideSub,
                new Vector3(-hwBotF, yBotF, zFront), new Vector3(-hwTopF, yTopF, zFront),
                new Vector3(-hwTopB, yTopB, zBack), new Vector3(-hwBotB, yBotB, zBack));
            // Right (+X)
            mb.AddQuad(sideSub,
                new Vector3(hwBotB, yBotB, zBack), new Vector3(hwTopB, yTopB, zBack),
                new Vector3(hwTopF, yTopF, zFront), new Vector3(hwBotF, yBotF, zFront));

            if (capFront)
            {
                int fs = frontSub >= 0 ? frontSub : sideSub;
                mb.AddQuad(fs,
                    new Vector3(hwBotF, yBotF, zFront), new Vector3(hwTopF, yTopF, zFront),
                    new Vector3(-hwTopF, yTopF, zFront), new Vector3(-hwBotF, yBotF, zFront));
            }
            if (capBack)
            {
                int bs = backSub >= 0 ? backSub : sideSub;
                mb.AddQuad(bs,
                    new Vector3(-hwBotB, yBotB, zBack), new Vector3(-hwTopB, yTopB, zBack),
                    new Vector3(hwTopB, yTopB, zBack), new Vector3(hwBotB, yBotB, zBack));
            }
        }

        /// <summary>Adds an asymmetric hull cross-section from zFront to zBack with custom X bounds.</summary>
        static void AddAsymHullSection(MeshBuilder mb, int sideSub, int topSub,
            float zFront, float yBotF, float yTopF, float xMinBotF, float xMaxBotF, float xMinTopF, float xMaxTopF,
            float zBack, float yBotB, float yTopB, float xMinBotB, float xMaxBotB, float xMinTopB, float xMaxTopB,
            bool capFront = false, int frontSub = -1)
        {
            mb.AddQuad(topSub,
                new Vector3(xMinTopF, yTopF, zFront), new Vector3(xMinTopB, yTopB, zBack),
                new Vector3(xMaxTopB, yTopB, zBack), new Vector3(xMaxTopF, yTopF, zFront));
            mb.AddQuad(sideSub,
                new Vector3(xMaxBotF, yBotF, zFront), new Vector3(xMaxBotB, yBotB, zBack),
                new Vector3(xMinBotB, yBotB, zBack), new Vector3(xMinBotF, yBotF, zFront));
            mb.AddQuad(sideSub,
                new Vector3(xMinBotF, yBotF, zFront), new Vector3(xMinTopF, yTopF, zFront),
                new Vector3(xMinTopB, yTopB, zBack), new Vector3(xMinBotB, yBotB, zBack));
            mb.AddQuad(sideSub,
                new Vector3(xMaxBotB, yBotB, zBack), new Vector3(xMaxTopB, yTopB, zBack),
                new Vector3(xMaxTopF, yTopF, zFront), new Vector3(xMaxBotF, yBotF, zFront));
            if (capFront)
            {
                int fs = frontSub >= 0 ? frontSub : sideSub;
                mb.AddQuad(fs,
                    new Vector3(xMaxBotF, yBotF, zFront), new Vector3(xMaxTopF, yTopF, zFront),
                    new Vector3(xMinTopF, yTopF, zFront), new Vector3(xMinBotF, yBotF, zFront));
            }
        }

        /// <summary>The player car. withPhysics=false gives a display-only model (main menu).</summary>
        public static GameObject BuildPlayerCar(Color paintColor, bool withPhysics)
        {
            var root = new GameObject("PlayerCar");

            Material paint = MaterialLibrary.Lit("CarPaint_Player", paintColor, null, 0.86f, 0.18f);
            Material glass = MaterialLibrary.Lit("CarGlass", new Color(0.05f, 0.07f, 0.10f), null, 0.95f, 0.25f);
            Material trim = MaterialLibrary.Lit("CarTrim", new Color(0.06f, 0.06f, 0.07f), null, 0.35f, 0.05f);
            Material chrome = MaterialLibrary.Lit("CarChrome", new Color(0.82f, 0.82f, 0.86f), null, 0.88f, 0.65f);
            Material rubber = MaterialLibrary.Lit("CarRubber", new Color(0.05f, 0.05f, 0.05f), null, 0.18f, 0f);
            Material headOff = MaterialLibrary.Lit("CarHeadlightOff", new Color(0.88f, 0.90f, 0.95f), null, 0.92f, 0.15f);
            Material headOn = MaterialLibrary.Emissive("CarHeadlightOn", Color.white, new Color(1f, 0.97f, 0.88f) * 2.5f);
            Material tailOff = MaterialLibrary.Emissive("CarTailOff", new Color(0.45f, 0.02f, 0.02f), new Color(0.4f, 0f, 0f));
            Material tailOn = MaterialLibrary.Emissive("CarTailOn", new Color(0.9f, 0.05f, 0.05f), new Color(2.8f, 0.12f, 0.06f));
            Material revOff = MaterialLibrary.Lit("CarRevOff", new Color(0.75f, 0.75f, 0.78f), null, 0.6f, 0.1f);
            Material revOn = MaterialLibrary.Emissive("CarRevOn", Color.white, new Color(1.8f, 1.8f, 1.9f));

            // ---------- Sculpted Sports-Sedan / Coupe Body (with openable left driver doorway) ----------
            var body = new MeshBuilder(4); // 0 paint, 1 glass, 2 trim, 3 chrome
            Quaternion q = Quaternion.identity;

            // Front nose + hood (sloped aerodynamic profile)
            AddHullSection(body, 0, 0,
                2.26f, 0.30f, 0.56f, 0.84f, 0.80f,
                2.08f, 0.28f, 0.74f, 0.91f, 0.87f,
                capFront: true, frontSub: 2);
            AddHullSection(body, 0, 0,
                2.08f, 0.28f, 0.74f, 0.91f, 0.87f,
                0.76f, 0.28f, 0.90f, 0.94f, 0.90f);

            // Cabin door-bay sill & right-side body (leaves left bay x < -0.15 open behind hinged driver door!)
            body.AddBox(2, new Vector3(0f, 0.33f, 0.24f), new Vector3(1.78f, 0.10f, 1.06f), q); // floor pan
            AddAsymHullSection(body, 0, 2,
                0.76f, 0.28f, 0.90f, 0.02f, 0.94f, 0.02f, 0.90f,
                -0.28f, 0.28f, 0.92f, 0.02f, 0.94f, 0.02f, 0.90f);

            // Rear quarter cabin body (behind B-pillar z = -0.28 to -1.62)
            AddHullSection(body, 0, 0,
                -0.28f, 0.28f, 0.92f, 0.94f, 0.90f,
                -1.62f, 0.28f, 0.94f, 0.94f, 0.90f,
                capFront: true, frontSub: 2);

            // Interior dashboard, center console, seats & steering wheel (visible when driver door opens!)
            body.AddBox(2, new Vector3(0f, 0.76f, 0.56f), new Vector3(1.64f, 0.26f, 0.34f), q);              // dashboard
            body.AddBox(2, new Vector3(0f, 0.48f, 0.12f), new Vector3(0.24f, 0.28f, 1.05f), q);              // center console
            body.AddBox(2, new Vector3(-0.40f, 0.42f, -0.02f), new Vector3(0.50f, 0.14f, 0.50f), q);         // driver seat cushion
            body.AddBox(2, new Vector3(-0.40f, 0.74f, -0.22f), new Vector3(0.48f, 0.58f, 0.12f), Quaternion.Euler(-12f, 0f, 0f)); // driver backrest
            body.AddBox(2, new Vector3(0.40f, 0.42f, -0.02f), new Vector3(0.50f, 0.14f, 0.50f), q);          // passenger cushion
            body.AddBox(2, new Vector3(0.40f, 0.74f, -0.22f), new Vector3(0.48f, 0.58f, 0.12f), Quaternion.Euler(-12f, 0f, 0f));  // passenger backrest
            body.AddBox(2, new Vector3(-0.40f, 0.80f, 0.42f), new Vector3(0.06f, 0.06f, 0.24f), Quaternion.Euler(-22f, 0f, 0f));  // steering column
            body.AddCylinder(3, new Vector3(-0.40f, 0.85f, 0.31f), 0.17f, 0.035f, 14, Quaternion.Euler(68f, 0f, 0f), true);       // steering wheel

            // Trunk / rear decklid
            AddHullSection(body, 0, 0,
                -1.62f, 0.28f, 0.94f, 0.94f, 0.90f,
                -2.18f, 0.34f, 0.88f, 0.89f, 0.85f,
                capBack: true, backSub: 0);

            // Windshield (right+center+left raked glass), Roof, and Rear Greenhouse
            body.AddBox(1, new Vector3(0f, 1.12f, 0.49f), new Vector3(1.56f, 0.03f, 0.66f), Quaternion.Euler(-38f, 0f, 0f)); // windshield
            body.AddBox(0, new Vector3(0f, 1.34f, -0.31f), new Vector3(1.42f, 0.04f, 1.08f), q);                              // roof top
            // Right-side upper window glass across front & rear doors
            body.AddBox(1, new Vector3(0.77f, 1.12f, -0.26f), new Vector3(0.03f, 0.42f, 1.06f), Quaternion.Euler(0f, 0f, 15f));
            // Left rear quarter glass behind B-pillar (-0.28 to -0.84)
            body.AddBox(1, new Vector3(-0.77f, 1.12f, -0.56f), new Vector3(0.03f, 0.42f, 0.56f), Quaternion.Euler(0f, 0f, -15f));
            AddHullSection(body, 1, 1,
                -0.84f, 0.92f, 1.35f, 0.84f, 0.70f,
                -1.60f, 0.93f, 0.94f, 0.85f, 0.83f);

            // A-pillars, B-pillars, C-pillars (painted frame around glass)
            body.AddBox(0, new Vector3(-0.77f, 1.13f, 0.49f), new Vector3(0.06f, 0.06f, 0.68f), Quaternion.Euler(-38f, 0f, -15f));
            body.AddBox(0, new Vector3(0.77f, 1.13f, 0.49f), new Vector3(0.06f, 0.06f, 0.68f), Quaternion.Euler(-38f, 0f, 15f));
            body.AddBox(2, new Vector3(-0.77f, 1.14f, -0.28f), new Vector3(0.05f, 0.44f, 0.09f), Quaternion.Euler(0f, 0f, -15f));
            body.AddBox(2, new Vector3(0.77f, 1.14f, -0.28f), new Vector3(0.05f, 0.44f, 0.09f), Quaternion.Euler(0f, 0f, 15f));
            body.AddBox(0, new Vector3(-0.78f, 1.14f, -1.20f), new Vector3(0.08f, 0.07f, 0.84f), Quaternion.Euler(27f, 0f, -15f));
            body.AddBox(0, new Vector3(0.78f, 1.14f, -1.20f), new Vector3(0.08f, 0.07f, 0.84f), Quaternion.Euler(27f, 0f, 15f));

            // Flared wheel arches / fenders & side rocker skirts (left skirt stays under doorway sill)
            body.AddBox(2, new Vector3(0f, 0.25f, 2.18f), new Vector3(1.78f, 0.06f, 0.34f), q);             // front splitter
            body.AddBox(2, new Vector3(-0.93f, 0.27f, 0.03f), new Vector3(0.09f, 0.10f, 1.92f), q);         // left skirt
            body.AddBox(2, new Vector3(0.93f, 0.27f, 0.03f), new Vector3(0.09f, 0.10f, 1.92f), q);          // right skirt
            body.AddBox(2, new Vector3(0f, 0.30f, -2.14f), new Vector3(1.70f, 0.16f, 0.20f), q);            // rear diffuser
            for (int f = 0; f < 4; f++)
            {
                float fx = (f % 2 == 0) ? -0.92f : 0.92f;
                float fz = (f < 2) ? 1.36f : -1.30f;
                body.AddBox(0, new Vector3(fx, 0.78f, fz), new Vector3(0.08f, 0.10f, 0.72f), q);           // fender flare top
            }

            // Front grille & chrome trim bar + badge
            body.AddBox(2, new Vector3(0f, 0.50f, 2.24f), new Vector3(0.98f, 0.20f, 0.05f), q);
            body.AddBox(3, new Vector3(0f, 0.59f, 2.26f), new Vector3(1.02f, 0.025f, 0.03f), q);
            body.AddBox(3, new Vector3(0f, 0.51f, 2.265f), new Vector3(0.14f, 0.06f, 0.02f), q);
            body.AddBox(2, new Vector3(-0.68f, 0.43f, 2.20f), new Vector3(0.32f, 0.13f, 0.06f), q);         // side intake L
            body.AddBox(2, new Vector3(0.68f, 0.43f, 2.20f), new Vector3(0.32f, 0.13f, 0.06f), q);          // side intake R

            // Sleek GT / Lip Spoiler
            body.AddBox(2, new Vector3(0f, 1.01f, -2.08f), new Vector3(1.66f, 0.04f, 0.26f), Quaternion.Euler(6f, 0f, 0f));
            body.AddBox(2, new Vector3(-0.56f, 0.94f, -2.05f), new Vector3(0.05f, 0.12f, 0.12f), q);
            body.AddBox(2, new Vector3(0.56f, 0.94f, -2.05f), new Vector3(0.05f, 0.12f, 0.12f), q);

            // Right-side mirror + rear/right handle (left door handle + left mirror live on DriverDoorPivot!)
            body.AddBox(2, new Vector3(0.92f, 0.93f, 0.45f), new Vector3(0.10f, 0.04f, 0.05f), q);
            body.AddBox(0, new Vector3(1.00f, 0.96f, 0.42f), new Vector3(0.16f, 0.09f, 0.18f), Quaternion.Euler(0f, 12f, 0f));
            body.AddBox(3, new Vector3(0.92f, 0.78f, -0.18f), new Vector3(0.03f, 0.03f, 0.16f), q);

            // Quad chrome exhaust tips
            Quaternion exRot = Quaternion.Euler(90f, 0f, 0f);
            body.AddCylinder(3, new Vector3(-0.62f, 0.31f, -2.23f), 0.045f, 0.10f, 10, exRot, true);
            body.AddCylinder(3, new Vector3(-0.50f, 0.31f, -2.23f), 0.045f, 0.10f, 10, exRot, true);
            body.AddCylinder(3, new Vector3(0.50f, 0.31f, -2.23f), 0.045f, 0.10f, 10, exRot, true);
            body.AddCylinder(3, new Vector3(0.62f, 0.31f, -2.23f), 0.045f, 0.10f, 10, exRot, true);

            MeshObject("Body", root.transform, body.ToMesh("PlayerCarBody"), new[] { paint, glass, trim, chrome }, true);

            // ---------- Hinged Left Driver Door (rotates around front hinge) ----------
            var doorPivot = new GameObject("DriverDoorPivot").transform;
            doorPivot.SetParent(root.transform, false);
            doorPivot.localPosition = new Vector3(-0.91f, 0.59f, 0.74f);
            var doorMb = new MeshBuilder(4); // 0 paint, 1 glass, 2 trim, 3 chrome
            doorMb.AddBox(0, new Vector3(0f, 0.01f, -0.51f), new Vector3(0.07f, 0.58f, 1.02f), q);                     // outer painted door skin
            doorMb.AddBox(2, new Vector3(0.04f, -0.02f, -0.51f), new Vector3(0.03f, 0.50f, 0.96f), q);                 // inner door trim card
            doorMb.AddBox(3, new Vector3(-0.04f, 0.19f, -0.90f), new Vector3(0.03f, 0.03f, 0.16f), q);                 // chrome door handle
            doorMb.AddBox(1, new Vector3(0.10f, 0.51f, -0.58f), new Vector3(0.03f, 0.42f, 0.80f), Quaternion.Euler(0f, 0f, -15f)); // door window glass
            doorMb.AddBox(2, new Vector3(-0.02f, 0.34f, -0.29f), new Vector3(0.10f, 0.04f, 0.05f), q);                 // mirror stalk
            doorMb.AddBox(0, new Vector3(-0.10f, 0.37f, -0.32f), new Vector3(0.16f, 0.09f, 0.18f), Quaternion.Euler(0f, -12f, 0f)); // left side mirror
            MeshObject("DriverDoor", doorPivot, doorMb.ToMesh("PlayerCarDriverDoor"), new[] { paint, glass, trim, chrome }, true);

            var seatPoint = new GameObject("DriverSeatPoint").transform;
            seatPoint.SetParent(root.transform, false);
            seatPoint.localPosition = new Vector3(-0.40f, 0.46f, -0.06f);

            var standPoint = new GameObject("DriverStandPoint").transform;
            standPoint.SetParent(root.transform, false);
            standPoint.localPosition = new Vector3(-1.78f, 0.0f, -0.22f);

            var doorCtrl = root.AddComponent<CarDoorController>();
            doorCtrl.doorPivot = doorPivot;
            doorCtrl.seatPoint = seatPoint;
            doorCtrl.standPoint = standPoint;

            // Twin-projector headlights + DRL strips
            var heads = new MeshBuilder(1);
            heads.AddBox(0, new Vector3(-0.65f, 0.63f, 2.18f), new Vector3(0.36f, 0.10f, 0.06f), Quaternion.Euler(0f, -10f, 4f));
            heads.AddBox(0, new Vector3(0.65f, 0.63f, 2.18f), new Vector3(0.36f, 0.10f, 0.06f), Quaternion.Euler(0f, 10f, -4f));
            GameObject headGo = MeshObject("Headlights", root.transform, heads.ToMesh("PlayerCarHeadlights"), new[] { headOff }, false);

            // LED taillights + center bar
            var tails = new MeshBuilder(1);
            tails.AddBox(0, new Vector3(-0.62f, 0.76f, -2.18f), new Vector3(0.46f, 0.09f, 0.04f), q);
            tails.AddBox(0, new Vector3(0.62f, 0.76f, -2.18f), new Vector3(0.46f, 0.09f, 0.04f), q);
            tails.AddBox(0, new Vector3(0f, 0.77f, -2.185f), new Vector3(0.84f, 0.03f, 0.03f), q);
            GameObject tailGo = MeshObject("TailLights", root.transform, tails.ToMesh("PlayerCarTailLights"), new[] { tailOff }, false);

            // White reverse lights
            var revs = new MeshBuilder(1);
            revs.AddBox(0, new Vector3(-0.56f, 0.69f, -2.185f), new Vector3(0.20f, 0.045f, 0.03f), q);
            revs.AddBox(0, new Vector3(0.56f, 0.69f, -2.185f), new Vector3(0.20f, 0.045f, 0.03f), q);
            GameObject revGo = MeshObject("ReverseLights", root.transform, revs.ToMesh("PlayerCarReverseLights"), new[] { revOff }, false);

            // ---------- Wheels ----------
            Mesh wheelMesh = BuildWheelMesh();
            Transform[] wheelVisuals = new Transform[4];
            var visualsRoot = new GameObject("WheelVisuals").transform;
            visualsRoot.SetParent(root.transform, false);
            for (int i = 0; i < 4; i++)
            {
                GameObject w = MeshObject("Wheel_" + WheelNames[i], visualsRoot, wheelMesh, new[] { rubber, chrome, trim }, true);
                w.transform.localPosition = WheelPositions[i] - new Vector3(0f, WheelSuspension * 0.6f, 0f);
                wheelVisuals[i] = w.transform;
            }

            if (!withPhysics) return root;

            // ---------- Physics ----------
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1350f;
            Compat.SetDamping(rb, 0.02f, 0.6f);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            var cols = new GameObject("Colliders").transform;
            cols.SetParent(root.transform, false);
            var lower = cols.gameObject.AddComponent<BoxCollider>();
            lower.center = new Vector3(0f, 0.68f, 0.05f);
            lower.size = new Vector3(1.8f, 0.5f, 4.3f);
            var cabin = cols.gameObject.AddComponent<BoxCollider>();
            cabin.center = new Vector3(0f, 1.17f, -0.3f);
            cabin.size = new Vector3(1.58f, 0.5f, 2.0f);

            var wheelRoot = new GameObject("WheelColliders").transform;
            wheelRoot.SetParent(root.transform, false);
            WheelCollider[] wcs = new WheelCollider[4];
            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject("WheelCollider_" + WheelNames[i]);
                go.transform.SetParent(wheelRoot, false);
                go.transform.localPosition = WheelPositions[i];
                var wc = go.AddComponent<WheelCollider>();
                wc.radius = WheelRadius;
                wc.mass = 20f;
                wc.wheelDampingRate = 0.5f;
                wc.suspensionDistance = WheelSuspension;
                wc.forceAppPointDistance = 0.15f;
                var spring = new JointSpring();
                spring.spring = 38000f;
                spring.damper = 4200f;
                spring.targetPosition = 0.45f;
                wc.suspensionSpring = spring;
                wcs[i] = wc;
            }

            var lightGo = new GameObject("HeadlightBeam");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.85f, 2.3f);
            lightGo.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
            var beam = lightGo.AddComponent<Light>();
            beam.type = LightType.Spot;
            beam.range = 55f;
            beam.spotAngle = 75f;
            beam.intensity = 2.4f;
            beam.color = new Color(1f, 0.95f, 0.85f);
            beam.shadows = LightShadows.None;
            beam.enabled = false;

            var cc = root.AddComponent<CarController>();
            cc.wheelFL = wcs[0]; cc.wheelFR = wcs[1]; cc.wheelRL = wcs[2]; cc.wheelRR = wcs[3];
            cc.visualFL = wheelVisuals[0]; cc.visualFR = wheelVisuals[1]; cc.visualRL = wheelVisuals[2]; cc.visualRR = wheelVisuals[3];
            cc.headlight = beam;
            cc.headlightRenderer = headGo.GetComponent<MeshRenderer>();
            cc.headlightOffMaterial = headOff;
            cc.headlightOnMaterial = headOn;
            cc.tailLightRenderer = tailGo.GetComponent<MeshRenderer>();
            cc.tailLightOffMaterial = tailOff;
            cc.tailLightOnMaterial = tailOn;
            cc.reverseLightRenderer = revGo.GetComponent<MeshRenderer>();
            cc.reverseLightOffMaterial = revOff;
            cc.reverseLightOnMaterial = revOn;

            root.AddComponent<CarAudio>();
            return root;
        }

        // ------------------------------------------------------------------ Traffic cars
        static readonly Color[] TrafficColors =
        {
            new Color(0.85f, 0.85f, 0.85f), new Color(0.1f, 0.1f, 0.12f), new Color(0.15f, 0.25f, 0.55f),
            new Color(0.6f, 0.08f, 0.08f), new Color(0.5f, 0.5f, 0.52f), new Color(0.12f, 0.35f, 0.18f),
            new Color(0.85f, 0.65f, 0.15f), new Color(0.35f, 0.2f, 0.12f), new Color(0.9f, 0.9f, 0.92f),
        };

        /// <summary>Simple kinematic traffic vehicle. style: 0 sedan, 1 SUV/van, 2 truck.</summary>
        public static GameObject BuildTrafficCar(int style, int colorIndex, out Vector3 halfExtents)
        {
            Color c = TrafficColors[Mathf.Abs(colorIndex) % TrafficColors.Length];
            Material paint = MaterialLibrary.Lit("TrafficPaint_" + (Mathf.Abs(colorIndex) % TrafficColors.Length), c, null, 0.65f, 0.1f);
            Material glass = MaterialLibrary.Lit("CarGlass", new Color(0.07f, 0.09f, 0.12f), null, 0.93f, 0.2f);
            Material dark = MaterialLibrary.Lit("CarRubber", new Color(0.05f, 0.05f, 0.05f), null, 0.15f, 0f);
            Material head = MaterialLibrary.Emissive("TrafficHeadlight", new Color(0.9f, 0.9f, 0.85f), new Color(1.6f, 1.5f, 1.3f), null, null, true);
            Material tail = MaterialLibrary.Emissive("TrafficTail", new Color(0.5f, 0.03f, 0.03f), new Color(1.6f, 0.05f, 0.05f), null, null, true);
            Material cargo = MaterialLibrary.Lit("TruckCargo", new Color(0.82f, 0.82f, 0.8f), null, 0.3f, 0f);

            var mb = new MeshBuilder(6); // 0 paint, 1 glass, 2 dark, 3 head, 4 tail, 5 cargo
            Quaternion q = Quaternion.identity;
            float length, width, height;
            float wheelZ;
            if (style == 2)
            {
                length = 7.5f; width = 2.4f; height = 3.2f; wheelZ = 2.6f;
                mb.AddBox(0, new Vector3(0f, 1.35f, 2.75f), new Vector3(2.3f, 1.9f, 1.9f), q);          // cab
                mb.AddBox(1, new Vector3(0f, 1.8f, 3.71f), new Vector3(2.0f, 0.7f, 0.04f), q);          // windscreen
                mb.AddBox(5, new Vector3(0f, 1.75f, -0.95f), new Vector3(2.4f, 2.7f, 5.3f), q);          // cargo box
                mb.AddBox(2, new Vector3(0f, 0.55f, 0f), new Vector3(2.1f, 0.3f, 7.4f), q);              // chassis
                mb.AddBox(3, new Vector3(-0.85f, 0.75f, 3.71f), new Vector3(0.3f, 0.18f, 0.04f), q);
                mb.AddBox(3, new Vector3(0.85f, 0.75f, 3.71f), new Vector3(0.3f, 0.18f, 0.04f), q);
                mb.AddBox(4, new Vector3(-0.95f, 0.75f, -3.62f), new Vector3(0.25f, 0.2f, 0.04f), q);
                mb.AddBox(4, new Vector3(0.95f, 0.75f, -3.62f), new Vector3(0.25f, 0.2f, 0.04f), q);
            }
            else if (style == 1)
            {
                length = 4.7f; width = 1.95f; height = 1.85f; wheelZ = 1.5f;
                mb.AddBox(0, new Vector3(0f, 0.75f, 0f), new Vector3(1.95f, 0.7f, 4.7f), q);
                mb.AddBox(1, new Vector3(0f, 1.4f, -0.2f), new Vector3(1.85f, 0.6f, 3.4f), q);
                mb.AddBox(0, new Vector3(0f, 1.74f, -0.2f), new Vector3(1.8f, 0.08f, 3.3f), q);
                mb.AddBox(2, new Vector3(0f, 0.5f, 2.36f), new Vector3(1.95f, 0.25f, 0.1f), q);
                mb.AddBox(2, new Vector3(0f, 0.5f, -2.36f), new Vector3(1.95f, 0.25f, 0.1f), q);
                mb.AddBox(3, new Vector3(-0.65f, 0.9f, 2.36f), new Vector3(0.35f, 0.14f, 0.04f), q);
                mb.AddBox(3, new Vector3(0.65f, 0.9f, 2.36f), new Vector3(0.35f, 0.14f, 0.04f), q);
                mb.AddBox(4, new Vector3(-0.7f, 0.95f, -2.36f), new Vector3(0.3f, 0.2f, 0.04f), q);
                mb.AddBox(4, new Vector3(0.7f, 0.95f, -2.36f), new Vector3(0.3f, 0.2f, 0.04f), q);
            }
            else
            {
                length = 4.4f; width = 1.8f; height = 1.45f; wheelZ = 1.35f;
                mb.AddBox(0, new Vector3(0f, 0.62f, 0f), new Vector3(1.8f, 0.55f, 4.4f), q);
                mb.AddBox(1, new Vector3(0f, 1.12f, -0.25f), new Vector3(1.6f, 0.45f, 2.2f), q);
                mb.AddBox(0, new Vector3(0f, 1.37f, -0.3f), new Vector3(1.55f, 0.06f, 1.9f), q);
                mb.AddBox(2, new Vector3(0f, 0.45f, 2.22f), new Vector3(1.82f, 0.22f, 0.1f), q);
                mb.AddBox(2, new Vector3(0f, 0.45f, -2.22f), new Vector3(1.82f, 0.22f, 0.1f), q);
                mb.AddBox(3, new Vector3(-0.6f, 0.75f, 2.21f), new Vector3(0.34f, 0.12f, 0.04f), q);
                mb.AddBox(3, new Vector3(0.6f, 0.75f, 2.21f), new Vector3(0.34f, 0.12f, 0.04f), q);
                mb.AddBox(4, new Vector3(-0.62f, 0.78f, -2.21f), new Vector3(0.36f, 0.12f, 0.04f), q);
                mb.AddBox(4, new Vector3(0.62f, 0.78f, -2.21f), new Vector3(0.36f, 0.12f, 0.04f), q);
            }

            Quaternion axisX = Quaternion.Euler(0f, 0f, -90f);
            float wr = style == 2 ? 0.5f : 0.35f;
            float wx = width * 0.5f - 0.12f;
            float[] zs = style == 2 ? new[] { wheelZ, -wheelZ + 0.4f, -wheelZ - 0.8f } : new[] { wheelZ, -wheelZ };
            foreach (float z in zs)
            {
                mb.AddCylinder(2, new Vector3(-wx - 0.13f, wr, z), wr, 0.26f, 10, axisX, true);
                mb.AddCylinder(2, new Vector3(wx - 0.13f, wr, z), wr, 0.26f, 10, axisX, true);
            }

            var go = new GameObject("TrafficCar");
            go.AddComponent<MeshFilter>().sharedMesh = mb.ToMesh("TrafficCar_" + style);
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { paint, glass, dark, head, tail, cargo };
            mr.shadowCastingMode = ShadowCastingMode.On;

            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, height * 0.5f + 0.1f, 0f);
            box.size = new Vector3(width, height, length);
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            halfExtents = new Vector3(width * 0.5f, height * 0.5f, length * 0.5f);
            return go;
        }
    }
}
