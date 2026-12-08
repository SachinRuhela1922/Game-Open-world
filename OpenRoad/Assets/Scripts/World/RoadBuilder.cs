using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Builds all asphalt roads (with MeshColliders), concrete center dividers + streetlights on
    /// divided highways, aligned water &amp; overpass bridges with cable-stayed pylons/guardrails,
    /// concrete underpasses with ceiling lights, speed breakers, crosswalks, and working traffic signals.
    /// </summary>
    public static class RoadBuilder
    {
        public static void Build(WorldGenerator w, Transform parent)
        {
            var root = new GameObject("RoadsAndBridges").transform;
            root.SetParent(parent, false);

            Material road1 = MaterialLibrary.Lit("Road_1Lane", Color.white, TextureFactory.Road(1), 0.12f);
            Material road2 = MaterialLibrary.Lit("Road_2Lane", Color.white, TextureFactory.Road(2), 0.12f);
            Material conc = MaterialLibrary.Lit("BridgeConcrete", new Color(0.75f, 0.76f, 0.78f), null, 0.14f);
            Material steel = MaterialLibrary.Lit("BridgeSteel", new Color(0.84f, 0.22f, 0.16f), null, 0.5f, 0.25f);
            Material bumpYellow = MaterialLibrary.Lit("BreakerYellow", new Color(0.96f, 0.75f, 0.10f), null, 0.25f);
            Material bumpBlack = MaterialLibrary.Lit("BreakerBlack", new Color(0.10f, 0.10f, 0.11f), null, 0.25f);
            Material dividerMat = MaterialLibrary.Lit("RoadDivider", new Color(0.70f, 0.71f, 0.73f), null, 0.15f);
            Material poleMat = MaterialLibrary.Lit("SignalPole", new Color(0.22f, 0.24f, 0.27f), null, 0.45f, 0.3f);
            Material whiteMark = MaterialLibrary.Lit("RoadMarking", new Color(0.95f, 0.95f, 0.95f), null, 0.1f);
            Material postReflect = MaterialLibrary.Emissive("RoadPostReflect", new Color(1f, 0.48f, 0.08f), new Color(1.6f, 0.55f, 0.05f), null, null, true);
            Material tunnelLamp = MaterialLibrary.Emissive("UnderpassLamp", Color.white, new Color(1.9f, 1.85f, 1.6f), null, null, true);

            var bridgeMb = new MeshBuilder(2);  // 0 concrete, 1 steel pylon/cable
            var dividerMb = new MeshBuilder(2); // 0 concrete median, 1 yellow cap/reflector
            var bumpMb = new MeshBuilder(2);    // 0 yellow, 1 black
            var underMb = new MeshBuilder(2);   // 0 concrete wall, 1 tunnel light strip
            var lampMb = new MeshBuilder(2);    // 0 pole, 1 lamp head
            bool realLamps = CityDresser.HasRealLamps;
            var markMb = new MeshBuilder(1);    // white crosswalks & stop lines

            var colParent = new GameObject("RoadStructureColliders");
            colParent.transform.SetParent(root, false);

            foreach (RoadPath road in w.Roads)
            {
                var mb = new MeshBuilder(1);
                int count = road.Points.Count;
                float hw = road.HalfWidth;
                float uvDist = 0f;

                for (int i = 0; i < count - 1; i++)
                {
                    Vector3 a = road.Points[i];
                    Vector3 b = road.Points[i + 1];
                    Vector3 fwd = b - a;
                    float segLen = fwd.magnitude;
                    if (segLen < 0.05f) continue;
                    Vector3 flat = new Vector3(fwd.x, 0f, fwd.z).normalized;
                    Vector3 right = new Vector3(flat.z, 0f, -flat.x);

                    float u0 = uvDist / 12f;
                    uvDist += segLen;
                    float u1 = uvDist / 12f;

                    Vector3 aL = a - right * hw + Vector3.up * 0.08f;
                    Vector3 aR = a + right * hw + Vector3.up * 0.08f;
                    Vector3 bL = b - right * hw + Vector3.up * 0.08f;
                    Vector3 bR = b + right * hw + Vector3.up * 0.08f;
                    mb.AddQuad(0, aL, bL, bR, aR, new Vector2(0f, u0), new Vector2(1f, u1));

                    Vector3 mid = (a + b) * 0.5f;
                    Quaternion rot = Quaternion.LookRotation(fwd.normalized, Vector3.up);
                    Quaternion flatRot = Quaternion.LookRotation(flat, Vector3.up);

                    bool waterBridge = w.IsInLake(a.x, a.z, 10f) || w.IsInLake(b.x, b.z, 10f);
                    bool overpassBridge = w.IsOverpassSpan(mid.x, mid.z, flat);
                    if (waterBridge || overpassBridge)
                    {
                        bridgeMb.AddBox(0, mid - right * (hw + 0.45f) + Vector3.up * 0.48f, new Vector3(0.45f, 0.92f, segLen + 0.06f), rot);
                        bridgeMb.AddBox(0, mid + right * (hw + 0.45f) + Vector3.up * 0.48f, new Vector3(0.45f, 0.92f, segLen + 0.06f), rot);
                        // Keep bridge slab cleanly below asphalt (+0.08f) so deck edges never poke up into the lane
                        bridgeMb.AddBox(0, mid + Vector3.down * 0.44f, new Vector3(hw * 2f + 0.95f, 0.64f, segLen), rot);

                        AddColliderBox(colParent, mid - right * (hw + 0.45f) + Vector3.up * 0.48f, new Vector3(0.45f, 0.92f, segLen + 0.06f), rot);
                        AddColliderBox(colParent, mid + right * (hw + 0.45f) + Vector3.up * 0.48f, new Vector3(0.45f, 0.92f, segLen + 0.06f), rot);

                        if (waterBridge && i % 6 == 0)
                        {
                            bridgeMb.AddBox(0, mid - right * (hw - 0.5f) + Vector3.down * 4.5f, new Vector3(1.1f, 8.5f, 1.1f));
                            bridgeMb.AddBox(0, mid + right * (hw - 0.5f) + Vector3.down * 4.5f, new Vector3(1.1f, 8.5f, 1.1f));
                        }

                        Interchange icMatch;
                        if (overpassBridge && w.TryGetInterchange(mid.x, mid.z, 26f, out icMatch))
                        {
                            float dIc = Vector2.Distance(new Vector2(mid.x, mid.z), icMatch.Pos);
                            // Support piers outside the underpass lanes (13.5m..24m from crossing center)
                            if (dIc > 13.5f && dIc < 24.5f && i % 2 == 0)
                            {
                                float colBot = icMatch.BaseY - 1.5f;
                                float colTop = mid.y - 0.5f;
                                float colH = colTop - colBot;
                                if (colH > 0.6f)
                                {
                                    float colCy = (colBot + colTop) * 0.5f;
                                    bridgeMb.AddBox(0, new Vector3(mid.x - right.x * (hw - 0.6f), colCy, mid.z - right.z * (hw - 0.6f)), new Vector3(1.0f, colH, 1.0f));
                                    bridgeMb.AddBox(0, new Vector3(mid.x + right.x * (hw - 0.6f), colCy, mid.z + right.z * (hw - 0.6f)), new Vector3(1.0f, colH, 1.0f));
                                }
                            }
                        }
                    }

                    // Underpass retaining walls capped cleanly at parapet/abutment height (never piercing overpass above)
                    Interchange underIc;
                    if (w.IsUnderpassSpan(mid.x, mid.z, flat) && w.TryGetInterchange(mid.x, mid.z, 55f, out underIc))
                    {
                        float dIc = Vector2.Distance(new Vector2(mid.x, mid.z), underIc.Pos);
                        float botY = mid.y - 0.45f;
                        // Directly beneath the perpendicular overpass deck, walls rise seamlessly to deck underside (+2.5m) as bridge abutments;
                        // outside that span they stay as ground-level safety parapets (+0.35m)
                        float topY = dIc < 10.5f ? underIc.BaseY + 2.5f : underIc.BaseY + 0.35f;
                        float wallH = topY - botY;
                        if (wallH > 0.35f)
                        {
                            float cy = (botY + topY) * 0.5f;
                            float wallDist = hw + 0.7f;
                            Vector3 wl = new Vector3(mid.x - right.x * wallDist, cy, mid.z - right.z * wallDist);
                            Vector3 wr = new Vector3(mid.x + right.x * wallDist, cy, mid.z + right.z * wallDist);
                            underMb.AddBox(0, wl, new Vector3(0.9f, wallH, segLen + 0.15f), flatRot);
                            underMb.AddBox(0, wr, new Vector3(0.9f, wallH, segLen + 0.15f), flatRot);
                            AddColliderBox(colParent, wl, new Vector3(0.9f, wallH, segLen + 0.15f), flatRot);
                            AddColliderBox(colParent, wr, new Vector3(0.9f, wallH, segLen + 0.15f), flatRot);

                            if (i % 2 == 0 && (topY - mid.y) >= 3.2f)
                            {
                                float ly = Mathf.Min(mid.y + 3.2f, topY - 0.45f);
                                underMb.AddBox(1, new Vector3(mid.x - right.x * (wallDist - 0.55f), ly, mid.z - right.z * (wallDist - 0.55f)), new Vector3(0.18f, 0.25f, 2.2f), flatRot);
                                underMb.AddBox(1, new Vector3(mid.x + right.x * (wallDist - 0.55f), ly, mid.z + right.z * (wallDist - 0.55f)), new Vector3(0.18f, 0.25f, 2.2f), flatRot);
                            }
                        }
                    }

                    // Center Road Divider on 4-lane divided highways (skip intersections & underpass crossings)
                    bool gap = w.IsNearSignal(mid.x, mid.z, 24f) || w.IsNearInterchange(mid.x, mid.z, 18f) || w.IsNearTJunction(mid.x, mid.z, 18f);
                    if (road.LanesPerDirection >= 2 && !gap)
                    {
                        dividerMb.AddBox(0, mid + Vector3.up * 0.22f, new Vector3(0.55f, 0.44f, segLen + 0.08f), rot);
                        dividerMb.AddBox(1, mid + Vector3.up * 0.45f, new Vector3(0.32f, 0.05f, segLen + 0.08f), rot);
                        AddColliderBox(colParent, mid + Vector3.up * 0.22f, new Vector3(0.55f, 0.44f, segLen + 0.08f), rot);
                    }
                }

                GameObject roadGo = mb.ToGameObject("Road_" + road.Name, root, new[] { road.LanesPerDirection >= 2 ? road2 : road1 }, false);
                Mesh rm = roadGo.GetComponent<MeshFilter>().sharedMesh;
                roadGo.AddComponent<MeshCollider>().sharedMesh = rm;

                // Speed breakers, streetlamps, and centered cable-stayed pylons over water bridges
                float nextBreaker = 100f;
                float nextLamp = 24f;
                float d = 0f;
                int lakeSpanStart = -1;
                for (int i = 0; i < count; i++)
                {
                    Vector3 p = road.Points[i];
                    if (i > 0) d += Vector3.Distance(road.Points[i - 1], p);
                    Vector3 fwd = i < count - 1 ? (road.Points[i + 1] - p) : (p - road.Points[i - 1]);
                    fwd.y = 0f;
                    if (fwd.sqrMagnitude < 1e-4f) continue;
                    fwd.Normalize();
                    Vector3 right = new Vector3(fwd.z, 0f, -fwd.x);
                    Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);

                    // (realistic roadside lamps from CityDresser replace these box lamps when imported)
                    if (road.LanesPerDirection >= 2 && d >= nextLamp && !realLamps)
                    {
                        nextLamp += 56f;
                        if (!w.IsNearSignal(p.x, p.z, 26f) && !w.IsNearInterchange(p.x, p.z, 26f) && !w.IsNearTJunction(p.x, p.z, 26f))
                        {
                            // Dual-arm streetlight pole on center divider
                            lampMb.AddBox(0, p + Vector3.up * 3.4f, new Vector3(0.22f, 6.8f, 0.22f));
                            lampMb.AddBox(0, p + Vector3.up * 6.7f, new Vector3(4.2f, 0.16f, 0.16f), rot);
                            lampMb.AddBox(1, p + Vector3.up * 6.55f - right * 1.9f, new Vector3(0.6f, 0.14f, 0.4f), rot);
                            lampMb.AddBox(1, p + Vector3.up * 6.55f + right * 1.9f, new Vector3(0.6f, 0.14f, 0.4f), rot);
                        }
                    }

                    bool inWater = w.IsInLake(p.x, p.z, -1f);
                    if (inWater && lakeSpanStart < 0) lakeSpanStart = i;
                    else if (!inWater && lakeSpanStart >= 0)
                    {
                        int midIdx = (lakeSpanStart + i - 1) / 2;
                        Vector3 mp = road.Points[midIdx];
                        Vector3 mf = midIdx < count - 1 ? (road.Points[midIdx + 1] - mp) : fwd;
                        mf.y = 0f;
                        if (mf.sqrMagnitude > 1e-4f)
                            AddBridgePylons(bridgeMb, mp, hw, Quaternion.LookRotation(mf.normalized, Vector3.up));
                        lakeSpanStart = -1;
                    }

                    if (d >= nextBreaker && d < road.Length - 60f)
                    {
                        nextBreaker += road.LanesPerDirection >= 2 ? 220f : 165f;
                        if (!w.IsInLake(p.x, p.z, 18f) && !w.IsNearSignal(p.x, p.z, 38f) && !w.IsNearInterchange(p.x, p.z, 55f) && !w.IsNearTJunction(p.x, p.z, 34f))
                        {
                            AddSpeedBreaker(bumpMb, colParent, p + Vector3.up * 0.08f, hw * 1.88f, rot);
                        }
                    }
                }
            }

            // Traffic Signals & Crosswalks at all major intersections
            BuildTrafficSignals(w, root, markMb, poleMat, whiteMark);

            // Road surfaces carry smooth continuous MeshColliders; bridge barriers use BoxColliders (no overlapping deck MeshCollider)
            if (!bridgeMb.IsEmpty)
                bridgeMb.ToGameObject("BridgesAndPylons", root, new[] { conc, steel }, false);
            if (!dividerMb.IsEmpty)
                dividerMb.ToGameObject("RoadDividers", root, new[] { dividerMat, bumpYellow }, true);
            if (!bumpMb.IsEmpty)
                bumpMb.ToGameObject("SpeedBreakers", root, new[] { bumpYellow, bumpBlack }, true);
            if (!underMb.IsEmpty)
                underMb.ToGameObject("UnderpassWalls", root, new[] { conc, tunnelLamp }, true);
            if (!lampMb.IsEmpty)
                lampMb.ToGameObject("HighwayStreetlights", root, new[] { poleMat, tunnelLamp }, false);
            if (!markMb.IsEmpty)
                markMb.ToGameObject("Crosswalks", root, new[] { whiteMark }, false);
        }

        static void AddBridgePylons(MeshBuilder mb, Vector3 center, float hw, Quaternion rot)
        {
            float px = hw + 0.85f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector3 baseP = center + rot * new Vector3(side * px, 0f, 0f);
                mb.AddBox(1, baseP + Vector3.up * 8.5f, new Vector3(0.9f, 17f, 1.2f), rot);
                for (int c = -1; c <= 1; c += 2)
                {
                    Vector3 topP = baseP + Vector3.up * 15.5f;
                    Vector3 deckP = baseP + rot * new Vector3(0f, 0.6f, c * 18f);
                    Vector3 mid = (topP + deckP) * 0.5f;
                    float len = Vector3.Distance(topP, deckP);
                    Quaternion cableRot = Quaternion.LookRotation((deckP - topP).normalized, Vector3.up);
                    mb.AddBox(1, mid, new Vector3(0.14f, 0.14f, len), cableRot);
                }
            }
            mb.AddBox(1, center + Vector3.up * 15.8f, new Vector3(px * 2f + 1.2f, 0.9f, 1.0f), rot);
        }

        static void BuildTrafficSignals(WorldGenerator w, Transform root, MeshBuilder markMb, Material poleMat, Material whiteMark)
        {
            Material housingMat = MaterialLibrary.Lit("SignalHousing", new Color(0.08f, 0.08f, 0.09f), null, 0.2f);
            Material lensOff = MaterialLibrary.Lit("SignalOff", new Color(0.14f, 0.14f, 0.14f), null, 0.4f);
            Material redOn = MaterialLibrary.Emissive("SignalRed", Color.red, new Color(3.2f, 0.15f, 0.1f), null, null, true);
            Material yellowOn = MaterialLibrary.Emissive("SignalYellow", Color.yellow, new Color(3.2f, 2.2f, 0.1f), null, null, true);
            Material greenOn = MaterialLibrary.Emissive("SignalGreen", Color.green, new Color(0.2f, 3.2f, 0.35f), null, null, true);

            var poleMb = new MeshBuilder(2); // 0 steel pole, 1 black signal housing
            var sigParent = new GameObject("TrafficSignals").transform;
            sigParent.SetParent(root, false);

            for (int idx = 0; idx < w.SignalIntersections.Count; idx++)
            {
                Vector2 c2 = w.SignalIntersections[idx];
                float y = w.SampleHeight(c2.x, c2.y);
                Vector3 center = new Vector3(c2.x, y, c2.y);

                // Zebra crosswalks on all 4 sides of intersection
                for (int s = 0; s < 4; s++)
                {
                    Quaternion rot = Quaternion.Euler(0f, s * 90f, 0f);
                    for (int stripe = -3; stripe <= 3; stripe++)
                    {
                        Vector3 sp = center + rot * new Vector3(stripe * 1.4f, 0.10f, 13.5f);
                        markMb.AddBox(0, sp, new Vector3(0.75f, 0.02f, 3.2f), rot);
                    }
                }

                var sigGo = new GameObject("Signal_" + idx);
                sigGo.transform.SetParent(sigParent, false);
                var ts = sigGo.AddComponent<TrafficSignal>();
                ts.redOn = redOn; ts.yellowOn = yellowOn; ts.greenOn = greenOn; ts.lensOff = lensOff;
                ts.cycleOffset = idx * 3.5f;
                ts.Pos = c2;

                var nsR = new Renderer[2]; var nsY = new Renderer[2]; var nsG = new Renderer[2];
                var ewR = new Renderer[2]; var ewY = new Renderer[2]; var ewG = new Renderer[2];

                // 4 corners: 0=NE (faces South for Northbound), 1=SW (faces North for Southbound), 2=SE (faces West), 3=NW (faces East)
                Vector3[] corners =
                {
                    new Vector3(11f, 0f, 11f),
                    new Vector3(-11f, 0f, -11f),
                    new Vector3(11f, 0f, -11f),
                    new Vector3(-11f, 0f, 11f)
                };
                float[] yaws = { 180f, 0f, 270f, 90f };

                for (int c = 0; c < 4; c++)
                {
                    Vector3 baseP = center + corners[c];
                    Quaternion rot = Quaternion.Euler(0f, yaws[c], 0f);
                    poleMb.AddBox(0, baseP + Vector3.up * 3.0f, new Vector3(0.24f, 6.0f, 0.24f));
                    poleMb.AddBox(0, baseP + rot * new Vector3(3.2f, 5.85f, 0f), new Vector3(6.6f, 0.20f, 0.20f), rot);
                    Vector3 headP = baseP + rot * new Vector3(4.8f, 5.45f, 0f);
                    poleMb.AddBox(1, headP, new Vector3(0.55f, 1.45f, 0.42f), rot);

                    Renderer rL = MakeLens(sigGo.transform, headP + rot * new Vector3(0f, 0.42f, -0.23f), rot, lensOff);
                    Renderer yL = MakeLens(sigGo.transform, headP + rot * new Vector3(0f, 0.00f, -0.23f), rot, lensOff);
                    Renderer gL = MakeLens(sigGo.transform, headP + rot * new Vector3(0f, -0.42f, -0.23f), rot, lensOff);
                    if (c < 2) { nsR[c] = rL; nsY[c] = yL; nsG[c] = gL; }
                    else { ewR[c - 2] = rL; ewY[c - 2] = yL; ewG[c - 2] = gL; }
                }

                ts.nsRed = nsR; ts.nsYellow = nsY; ts.nsGreen = nsG;
                ts.ewRed = ewR; ts.ewYellow = ewY; ts.ewGreen = ewG;
            }

            if (!poleMb.IsEmpty)
                poleMb.ToGameObject("SignalPoles", sigParent, new[] { poleMat, housingMat }, false);
        }

        static Mesh lensMesh;
        static Renderer MakeLens(Transform parent, Vector3 pos, Quaternion rot, Material mat)
        {
            if (lensMesh == null)
            {
                var mb = new MeshBuilder(1);
                mb.AddBox(0, Vector3.zero, new Vector3(0.32f, 0.32f, 0.08f));
                lensMesh = mb.ToMesh("SignalLens");
            }
            var go = new GameObject("Lens");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.AddComponent<MeshFilter>().sharedMesh = lensMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            return mr;
        }

        static void AddSpeedBreaker(MeshBuilder mb, GameObject colParent, Vector3 pos, float width, Quaternion rot)
        {
            const int stripes = 6;
            float sw = width / stripes;
            for (int s = 0; s < stripes; s++)
            {
                float xOff = -width * 0.5f + (s + 0.5f) * sw;
                Vector3 c = pos + rot * new Vector3(xOff, 0.03f, 0f);
                mb.AddBox(s % 2, c, new Vector3(sw - 0.02f, 0.06f, 1.55f), rot);
            }
            Vector3 rampSize = new Vector3(width, 0.05f, 0.95f);
            AddColliderBox(colParent, pos + rot * new Vector3(0f, 0.015f, -0.40f), rampSize, rot * Quaternion.Euler(-7f, 0f, 0f));
            AddColliderBox(colParent, pos + rot * new Vector3(0f, 0.015f, 0.40f), rampSize, rot * Quaternion.Euler(7f, 0f, 0f));
        }

        static void AddColliderBox(GameObject parent, Vector3 pos, Vector3 size, Quaternion rot)
        {
            var go = new GameObject("Col");
            go.transform.SetParent(parent.transform, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot;
            go.AddComponent<BoxCollider>().size = size;
        }
    }
}
