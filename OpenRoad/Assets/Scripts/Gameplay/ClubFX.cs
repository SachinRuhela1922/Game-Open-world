using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// The nightclub light show: dance-floor tiles pulsing in waves to the beat, moving-head spotlights
    /// sweeping the floor, a turning disco ball and a beat-synced wash light.
    /// </summary>
    public class ClubFX : MonoBehaviour
    {
        struct Tile { public Renderer R; public int X, Z; }

        readonly List<Tile> tiles = new List<Tile>();
        readonly List<Light> spots = new List<Light>();
        readonly List<float> spotPhase = new List<float>();
        Vector3 floor;
        MaterialPropertyBlock block;
        Material tileMat;
        public Transform Ball;
        public Light Strobe;
        public List<NpcWalker> Crowd;
        int pattern;
        float patternTimer;

        float Bpm { get { return Interiors.Music != null && Interiors.Music.clip != null && Interiors.Music.clip.name == "Radio5" ? 100f : 124f; } }

        public void AddTile(Renderer r, int x, int z)
        {
            if (tileMat == null) tileMat = MaterialLibrary.Emissive("ClubTile", new Color(0.2f, 0.2f, 0.25f), new Color(1f, 1f, 1f), null, null, false, 0.6f);
            r.sharedMaterial = tileMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tiles.Add(new Tile { R = r, X = x, Z = z });
        }

        public void AddSpot(Light l, Vector3 danceFloor)
        {
            floor = danceFloor;
            spots.Add(l);
            spotPhase.Add(spots.Count * 1.7f);
        }

        void Update()
        {
            if (block == null) block = new MaterialPropertyBlock();
            float t = Time.time;
            float beatLen = 60f / Bpm;
            float beat = t / beatLen;
            float inBeat = beat - Mathf.Floor(beat);
            float pulse = Mathf.Exp(-inBeat * 5f);
            patternTimer -= Time.deltaTime;
            if (patternTimer <= 0f) { patternTimer = beatLen * 16f; pattern = (pattern + 1) % 4; }

            int b = Mathf.FloorToInt(beat);
            for (int i = 0; i < tiles.Count; i++)
            {
                Tile tile = tiles[i];
                if (tile.R == null) continue;
                float hue, v;
                switch (pattern)
                {
                    case 0: // diagonal waves
                        hue = Mathf.Repeat((tile.X + tile.Z) * 0.06f + beat * 0.08f, 1f);
                        v = 0.35f + 0.65f * Mathf.Max(0f, Mathf.Sin((tile.X + tile.Z) * 0.8f - beat * Mathf.PI));
                        break;
                    case 1: // checkerboard flipping on the beat
                        hue = (b % 2 == 0) ? 0.85f : 0.55f;
                        v = ((tile.X + tile.Z + b) % 2 == 0) ? 0.3f + pulse : 0.08f;
                        break;
                    case 2: // rings from the centre
                        float r = Mathf.Sqrt((tile.X - 4.5f) * (tile.X - 4.5f) + (tile.Z - 3.5f) * (tile.Z - 3.5f));
                        hue = Mathf.Repeat(r * 0.1f + beat * 0.05f, 1f);
                        v = 0.25f + 0.75f * Mathf.Max(0f, Mathf.Cos(r * 1.3f - beat * Mathf.PI * 0.5f));
                        break;
                    default: // random sparkle per beat
                        int h = (tile.X * 73 + tile.Z * 151 + b * 37) % 7;
                        hue = h / 7f;
                        v = h < 3 ? 0.2f + pulse * 0.9f : 0.06f;
                        break;
                }
                Color c = Color.HSVToRGB(hue, 0.85f, 1f);
                block.SetColor("_BaseColor", c * 0.25f);
                block.SetColor("_EmissionColor", c * v * 2.2f);
                tile.R.SetPropertyBlock(block);
            }

            for (int i = 0; i < spots.Count; i++)
            {
                Light l = spots[i];
                if (l == null) continue;
                float ph = spotPhase[i] + t * 0.7f;
                Vector3 target = floor + new Vector3(Mathf.Sin(ph) * 6f, 0f, Mathf.Cos(ph * 1.3f) * 5f);
                l.transform.rotation = Quaternion.LookRotation(target - l.transform.position);
                l.intensity = 6f + pulse * 6f;
                if (b % 8 == 0 && inBeat < 0.05f) l.color = Color.HSVToRGB(Random.value, 0.9f, 1f);
            }
            if (Ball != null) Ball.Rotate(0f, 35f * Time.deltaTime, 0f, Space.World);
            if (Strobe != null) Strobe.intensity = 0.7f + pulse * 1.2f;
        }
    }
}
