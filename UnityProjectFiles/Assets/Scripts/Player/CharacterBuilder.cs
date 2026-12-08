using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Instantiates the user-supplied character model (e.g. Assets/Resources/Characters/cyberpunk_character.glb),
    /// auto-calibrates scale, ground contact, forward facing (+Z), and binds its skeletal bone rig
    /// (or falls back to a built-in articulated character if no custom asset exists).
    /// </summary>
    public static class CharacterBuilder
    {
        const float TargetHeight = 1.78f;

        public static PlayerCharacterController Build(GameObject customPrefab = null)
        {
            if (customPrefab == null)
                customPrefab = Resources.Load<GameObject>("Characters/cyberpunk_character");
            if (customPrefab == null)
                customPrefab = Resources.Load<GameObject>("Characters/PlayerCharacter");

            var root = new GameObject("PlayerCharacter");
            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.78f;
            cc.radius = 0.30f;
            cc.center = new Vector3(0f, 0.89f, 0f);
            cc.stepOffset = 0.42f;
            cc.slopeLimit = 52f;
            cc.skinWidth = 0.04f;

            var ctrl = root.AddComponent<PlayerCharacterController>();

            if (customPrefab != null)
            {
                SetupCustomCharacter(root.transform, ctrl, customPrefab);
                return ctrl;
            }

            BuildProceduralCharacter(root.transform, ctrl);
            return ctrl;
        }

        static void SetupCustomCharacter(Transform root, PlayerCharacterController ctrl, GameObject customPrefab)
        {
            var holder = new GameObject("CustomCharacterHolder").transform;
            holder.SetParent(root, false);

            GameObject model = Object.Instantiate(customPrefab, holder, false);
            model.name = customPrefab.name;
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;

            foreach (Camera c in model.GetComponentsInChildren<Camera>(true)) Object.Destroy(c);
            foreach (AudioListener al in model.GetComponentsInChildren<AudioListener>(true)) Object.Destroy(al);
            foreach (Rigidbody rb in model.GetComponentsInChildren<Rigidbody>(true)) Object.Destroy(rb);
            foreach (Collider col in model.GetComponentsInChildren<Collider>(true)) Object.Destroy(col);

            foreach (SkinnedMeshRenderer smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true;

            Animator anim = model.GetComponentInChildren<Animator>(true);
            bool hasController = anim != null && anim.runtimeAnimatorController != null;
            if (anim != null && !hasController) anim.enabled = false;

            // Detect facing direction (+Z vs -Z) from eye/toe bone offsets relative to hips
            Transform hips = FindBone(model.transform, "hips");
            Transform head = FindBone(model.transform, "head");
            Transform toes = FindBone(model.transform, "toes");
            Transform spine = FindBone(model.transform, "spine2") ?? FindBone(model.transform, "spine");
            Transform lArm = FindBone(model.transform, "l arm") ?? FindBone(model.transform, "leftarm") ?? FindBone(model.transform, "upperarm_l");
            Transform rArm = FindBone(model.transform, "r arm") ?? FindBone(model.transform, "rightarm") ?? FindBone(model.transform, "upperarm_r");
            Transform lForearm = FindBone(model.transform, "l forearm") ?? FindBone(model.transform, "leftforearm");
            Transform rForearm = FindBone(model.transform, "r forearm") ?? FindBone(model.transform, "rightforearm");
            Transform lLeg = FindBone(model.transform, "l leg") ?? FindBone(model.transform, "leftupleg");
            Transform rLeg = FindBone(model.transform, "r leg") ?? FindBone(model.transform, "rightupleg");
            Transform lKnee = FindBone(model.transform, "l knee") ?? FindBone(model.transform, "leftleg");
            Transform rKnee = FindBone(model.transform, "r knee") ?? FindBone(model.transform, "rightleg");
            Transform lFoot = FindBone(model.transform, "l foot") ?? FindBone(model.transform, "leftfoot");
            Transform rFoot = FindBone(model.transform, "r foot") ?? FindBone(model.transform, "rightfoot");

            // Check if toes/eyes point along -Z; if so flip holder 180 deg so character faces +Z forward
            if (toes != null && hips != null && toes.position.z < hips.position.z - 0.05f)
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            else if (head != null && hips != null && head.position.z < hips.position.z - 0.05f)
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            // Measure combined renderer bounds at origin and normalize to 1.78m standing height with feet at y = 0
            Bounds b = new Bounds();
            bool hasB = false;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (!hasB) { b = r.bounds; hasB = true; }
                else b.Encapsulate(r.bounds);
            }
            if (hasB && b.size.y > 0.2f)
            {
                float s = TargetHeight / b.size.y;
                holder.localScale = Vector3.one * s;
                holder.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);
            }

            ctrl.visualRoot = holder;
            ctrl.animator = hasController ? anim : null;
            ctrl.useProceduralLimbs = false;

            if (!hasController && hips != null && lLeg != null && rLeg != null)
            {
                ctrl.InitBoneRig(holder, hips, spine, head,
                    lArm, rArm, lForearm, rForearm,
                    lLeg, rLeg, lKnee, rKnee, lFoot, rFoot);
            }
        }

        static Transform FindBone(Transform root, string token)
        {
            string lower = token.ToLowerInvariant();
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            // Exact prefix match first (e.g. "l arm_028" matches "l arm")
            for (int i = 0; i < all.Length; i++)
            {
                string n = all[i].name.ToLowerInvariant();
                if (n.StartsWith(lower)) return all[i];
            }
            for (int i = 0; i < all.Length; i++)
            {
                string n = all[i].name.ToLowerInvariant();
                if (n.Contains(lower)) return all[i];
            }
            return null;
        }

        static void BuildProceduralCharacter(Transform parent, PlayerCharacterController ctrl)
        {
            var bodyRoot = new GameObject("CharacterRig").transform;
            bodyRoot.SetParent(parent, false);
            ctrl.visualRoot = bodyRoot;
            ctrl.useProceduralLimbs = true;

            Material skin = MaterialLibrary.Lit("CharSkin", new Color(0.87f, 0.69f, 0.56f), null, 0.25f);
            Material jacket = MaterialLibrary.Lit("CharJacket", new Color(0.14f, 0.24f, 0.42f), null, 0.22f);
            Material shirt = MaterialLibrary.Lit("CharShirt", new Color(0.92f, 0.92f, 0.94f), null, 0.15f);
            Material pants = MaterialLibrary.Lit("CharPants", new Color(0.14f, 0.15f, 0.18f), null, 0.15f);
            Material shoes = MaterialLibrary.Lit("CharShoes", new Color(0.08f, 0.08f, 0.09f), null, 0.28f);
            Material hair = MaterialLibrary.Lit("CharHair", new Color(0.11f, 0.08f, 0.06f), null, 0.2f);

            var hipsPivot = new GameObject("Hips").transform;
            hipsPivot.SetParent(bodyRoot, false);
            hipsPivot.localPosition = new Vector3(0f, 0.90f, 0f);
            ctrl.hipsPivot = hipsPivot;

            var torsoMb = new MeshBuilder(3); // 0 jacket, 1 shirt, 2 skin
            torsoMb.AddBox(0, new Vector3(0f, 0.04f, 0f), new Vector3(0.36f, 0.14f, 0.22f));
            torsoMb.AddBox(0, new Vector3(0f, 0.30f, 0f), new Vector3(0.44f, 0.42f, 0.24f));
            torsoMb.AddBox(1, new Vector3(0f, 0.30f, 0.03f), new Vector3(0.14f, 0.38f, 0.21f));
            torsoMb.AddCylinder(2, new Vector3(0f, 0.52f, 0f), 0.065f, 0.10f, 10, Quaternion.identity);
            CreatePart("Torso", hipsPivot, torsoMb.ToMesh("CharTorso"), new[] { jacket, shirt, skin });

            var headMb = new MeshBuilder(2); // 0 skin, 1 hair
            headMb.AddBox(0, new Vector3(0f, 0.11f, 0f), new Vector3(0.22f, 0.24f, 0.23f));
            headMb.AddBox(1, new Vector3(0f, 0.22f, -0.01f), new Vector3(0.24f, 0.09f, 0.25f));
            headMb.AddBox(1, new Vector3(0f, 0.14f, -0.10f), new Vector3(0.23f, 0.15f, 0.06f));
            ctrl.headPivot = CreatePart("Head", hipsPivot, headMb.ToMesh("CharHead"), new[] { skin, hair }, new Vector3(0f, 0.58f, 0f)).transform;

            var armMb = new MeshBuilder(2);
            armMb.AddBox(0, new Vector3(0f, -0.25f, 0f), new Vector3(0.12f, 0.46f, 0.12f));
            armMb.AddBox(1, new Vector3(0f, -0.52f, 0f), new Vector3(0.09f, 0.12f, 0.09f));
            Mesh armMesh = armMb.ToMesh("CharArm");
            ctrl.leftArmPivot = CreatePart("LeftArm", hipsPivot, armMesh, new[] { jacket, skin }, new Vector3(-0.29f, 0.48f, 0f)).transform;
            ctrl.rightArmPivot = CreatePart("RightArm", hipsPivot, armMesh, new[] { jacket, skin }, new Vector3(0.29f, 0.48f, 0f)).transform;

            var legMb = new MeshBuilder(2);
            legMb.AddBox(0, new Vector3(0f, -0.38f, 0f), new Vector3(0.16f, 0.74f, 0.17f));
            legMb.AddBox(1, new Vector3(0f, -0.80f, 0.04f), new Vector3(0.15f, 0.12f, 0.25f));
            Mesh legMesh = legMb.ToMesh("CharLeg");
            ctrl.leftLegPivot = CreatePart("LeftLeg", hipsPivot, legMesh, new[] { pants, shoes }, new Vector3(-0.11f, -0.02f, 0f)).transform;
            ctrl.rightLegPivot = CreatePart("RightLeg", hipsPivot, legMesh, new[] { pants, shoes }, new Vector3(0.11f, -0.02f, 0f)).transform;
        }

        static GameObject CreatePart(string name, Transform parent, Mesh mesh, Material[] mats, Vector3 localPos = default(Vector3))
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return go;
        }
    }
}
