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
        /// <summary>Player height. 1.65 m (was 1.78) so the player fits through the models' doorways and tight gaps.</summary>
        public const float TargetHeight = 1.65f;

        public static PlayerCharacterController Build(GameObject customPrefab = null)
        {
            if (customPrefab == null)
                customPrefab = ModelLoader.Load("Characters/cyberpunk_character");
            if (customPrefab == null)
                customPrefab = Resources.Load<GameObject>("Characters/PlayerCharacter");

            var root = new GameObject("PlayerCharacter");
            var cc = root.AddComponent<CharacterController>();
            cc.height = TargetHeight;
            cc.radius = 0.26f;
            cc.center = new Vector3(0f, TargetHeight * 0.5f, 0f);
            cc.stepOffset = 0.42f;
            cc.slopeLimit = 52f;
            cc.skinWidth = 0.04f;

            var ctrl = root.AddComponent<PlayerCharacterController>();
            ctrl.BodyHeight = TargetHeight;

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

        // ------------------------------------------------------------------ NPC characters

        static string NormalizeBoneName(string n)
        {
            n = n.ToLowerInvariant().Replace('.', '_').Replace(' ', '_').Replace('-', '_');
            // strip glTF index suffixes such as "_028"
            while (true)
            {
                int u = n.LastIndexOf('_');
                if (u <= 0 || u == n.Length - 1) break;
                bool digits = true;
                for (int i = u + 1; i < n.Length; i++) if (!char.IsDigit(n[i])) { digits = false; break; }
                if (!digits) break;
                n = n.Substring(0, u);
            }
            return n;
        }

        static Transform FindAny(Transform[] all, params string[] names)
        {
            foreach (string want in names)
                foreach (Transform t in all)
                    if (NormalizeBoneName(t.name) == want) return t;
            return null;
        }

        /// <summary>Finds humanoid bones across naming styles (Mixamo / Ready Player Me, VRChat, Blender Rigify-style).</summary>
        public static bool FindHumanoid(Transform root, out Transform[] b)
        {
            Transform[] all = root.GetComponentsInChildren<Transform>(true);
            b = new Transform[14];
            // Also: Character Creator (CC_Base_*), Unreal (thigh_l / calf_l / ball_l) and SMPL scans (left_hip / left_knee / left_ankle)
            b[7] = FindAny(all, "leftupleg", "upper_leg_l", "upperleg_l", "thigh_l", "l_leg", "leftupperleg", "leftthigh", "cc_base_l_thigh", "left_hip", "j_bip_l_upperleg");
            b[8] = FindAny(all, "rightupleg", "upper_leg_r", "upperleg_r", "thigh_r", "r_leg", "rightupperleg", "rightthigh", "cc_base_r_thigh", "right_hip", "j_bip_r_upperleg");
            b[0] = FindAny(all, "hips", "pelvis", "hip", "cc_base_hip", "j_bip_c_hips") ?? (b[7] != null ? b[7].parent : null);
            b[1] = FindAny(all, "spine2", "chest", "spine_002", "spine1", "upperchest", "spine_001", "spine", "spine_02", "spine3", "cc_base_spine02", "j_bip_c_chest");
            b[2] = FindAny(all, "head", "face", "neck", "cc_base_head", "j_bip_c_head");
            b[3] = FindAny(all, "leftarm", "upper_arm_l", "upperarm_l", "l_arm", "arm_l", "leftupperarm", "cc_base_l_upperarm", "left_shoulder", "j_bip_l_upperarm");
            b[4] = FindAny(all, "rightarm", "upper_arm_r", "upperarm_r", "r_arm", "arm_r", "rightupperarm", "cc_base_r_upperarm", "right_shoulder", "j_bip_r_upperarm");
            b[5] = FindAny(all, "leftforearm", "lower_arm_l", "lowerarm_l", "forearm_l", "l_forearm", "leftlowerarm", "cc_base_l_forearm", "left_elbow", "j_bip_l_lowerarm");
            b[6] = FindAny(all, "rightforearm", "lower_arm_r", "lowerarm_r", "forearm_r", "r_forearm", "rightlowerarm", "cc_base_r_forearm", "right_elbow", "j_bip_r_lowerarm");
            b[9] = FindAny(all, "leftleg", "lower_leg_l", "lowerleg_l", "shin_l", "calf_l", "l_knee", "leftlowerleg", "leftcalf", "cc_base_l_calf", "left_knee", "j_bip_l_lowerleg");
            b[10] = FindAny(all, "rightleg", "lower_leg_r", "lowerleg_r", "shin_r", "calf_r", "r_knee", "rightlowerleg", "rightcalf", "cc_base_r_calf", "right_knee", "j_bip_r_lowerleg");
            b[11] = FindAny(all, "leftfoot", "foot_l", "l_foot", "cc_base_l_foot", "left_ankle", "j_bip_l_foot");
            b[12] = FindAny(all, "rightfoot", "foot_r", "r_foot", "cc_base_r_foot", "right_ankle", "j_bip_r_foot");
            b[13] = FindAny(all, "lefttoebase", "toe_l", "toes_l", "l_toes", "lefttoe", "toe_base_l", "ball_l", "cc_base_l_toebase", "left_foot", "j_bip_l_toebase");
            return b[0] != null && b[7] != null && b[8] != null && b[9] != null && b[10] != null;
        }

        /// <summary>
        /// Builds a walking NPC from a character GLB: normalises height from the skeleton (not the
        /// renderer bounds, which stray props can inflate), hides geometry far away from the body,
        /// faces it along +Z and binds the procedural walk rig.
        /// </summary>
        public static PlayerCharacterController BuildNpc(GameObject prefab, float targetHeight)
        {
            var root = new GameObject("NPC_" + prefab.name);
            var cc = root.AddComponent<CharacterController>();
            cc.enabled = false;
            var ctrl = root.AddComponent<PlayerCharacterController>();
            ctrl.walkSpeed = 1.4f;
            ctrl.sprintSpeed = 4.2f;

            var holder = new GameObject("Model").transform;
            holder.SetParent(root.transform, false);
            GameObject model = Object.Instantiate(prefab, holder, false);
            model.name = prefab.name;
            foreach (Camera c in model.GetComponentsInChildren<Camera>(true)) Object.Destroy(c);
            foreach (AudioListener al in model.GetComponentsInChildren<AudioListener>(true)) Object.Destroy(al);
            foreach (Light l in model.GetComponentsInChildren<Light>(true)) Object.Destroy(l);
            foreach (Rigidbody rb in model.GetComponentsInChildren<Rigidbody>(true)) Object.Destroy(rb);
            foreach (Collider col in model.GetComponentsInChildren<Collider>(true)) Object.Destroy(col);
            foreach (Animator a in model.GetComponentsInChildren<Animator>(true)) a.enabled = false;
            foreach (Animation a in model.GetComponentsInChildren<Animation>(true)) a.enabled = false;

            Transform[] b;
            if (!FindHumanoid(model.transform, out b))
            {
                Debug.LogWarning("[Open World Driver] NPC '" + prefab.name + "' has no recognisable leg bones - skipped.");
                Object.Destroy(root);
                return null;
            }

            // Face +Z (toes in front of the heels)
            Transform toe = b[13] ?? b[11];
            if (toe != null && toe.position.z < b[0].position.z - 0.02f * Mathf.Abs(b[0].position.y))
                model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);

            // Height from the skeleton: feet up to the head bone, plus the top of the skull
            float footY = Mathf.Min(b[11] != null ? b[11].position.y : b[9].position.y, toe != null ? toe.position.y : float.MaxValue);
            float headY = b[2] != null ? b[2].position.y : b[0].position.y * 1.85f;
            float hipsToFoot = b[0].position.y - footY;
            float rawHeight = Mathf.Max(headY - footY + hipsToFoot * 0.28f, 0.1f);
            float s = targetHeight / rawHeight;
            holder.localScale = Vector3.one * s;
            Vector3 hips = b[0].position;
            float soleOffset = toe != null ? Mathf.Max(0f, toe.position.y - footY) : 0f;
            holder.localPosition = new Vector3(-hips.x * s, -(footY - soleOffset * 0.5f) * s + 0.02f, -hips.z * s);

            // Hide stray geometry (props, particles) that is nowhere near the body
            var skel = new Bounds(root.transform.position + Vector3.up * targetHeight * 0.5f, new Vector3(targetHeight * 1.6f, targetHeight * 1.5f, targetHeight * 1.6f));
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = false;
                    smr.quality = SkinQuality.Bone2;
                }
                if (!skel.Intersects(r.bounds) || r.bounds.size.magnitude > targetHeight * 4f) r.enabled = false;
            }

            ctrl.visualRoot = holder;
            ctrl.animator = null;
            ctrl.useProceduralLimbs = false;
            ctrl.InitBoneRig(holder, b[0], b[1], b[2], b[3], b[4], b[5], b[6], b[7], b[8], b[9], b[10], b[11], b[12]);
            Layers.SetLayerRecursive(root, Layers.Pedestrian);
            return ctrl;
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
