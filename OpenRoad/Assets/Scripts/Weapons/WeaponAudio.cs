using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Synthesised weapon sounds (no audio files): gunshots with a supersonic crack, body thump and
    /// an outdoor echo tail, reload / pump mechanics, dry fire, bullet impacts and shell casings.
    /// </summary>
    public static class WeaponAudio
    {
        const int Rate = 44100;
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

        static AudioClip Cached(string key, System.Func<float[]> make, float peak)
        {
            AudioClip c;
            if (cache.TryGetValue(key, out c) && c != null) return c;
            float[] d = make();
            float max = 0.0001f;
            for (int i = 0; i < d.Length; i++) max = Mathf.Max(max, Mathf.Abs(d[i]));
            float g = peak / max;
            for (int i = 0; i < d.Length; i++) d[i] *= g;
            c = AudioClip.Create(key, d.Length, 1, Rate, false);
            c.SetData(d, 0);
            cache[key] = c;
            return c;
        }

        /// <summary>
        /// Gunshot: a very short broadband crack, a low "thump" from the muzzle blast, a filtered noise
        /// body and a delayed, darker echo off the surroundings.
        /// </summary>
        static float[] Shot(int seed, float length, float crackDecay, float thumpHz, float thumpDecay, float bodyLp, float bodyDecay, float echoDelay, float echoGain, float drive)
        {
            int n = (int)(Rate * length);
            var d = new float[n];
            var rnd = new System.Random(seed);
            float lp = 0f, lp2 = 0f, hp = 0f, prevWhite = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float white = (float)rnd.NextDouble() * 2f - 1f;
                hp = 0.6f * (hp + white - prevWhite);
                prevWhite = white;
                lp += bodyLp * (white - lp);
                lp2 += 0.04f * (lp - lp2);
                float attack = Mathf.Clamp01(t / 0.0008f);
                float crack = hp * Mathf.Exp(-t * crackDecay) * 1.3f;
                float thump = Mathf.Sin(2f * Mathf.PI * thumpHz * t * (1f - t * 1.5f)) * Mathf.Exp(-t * thumpDecay) * 1.4f;
                float body = lp * Mathf.Exp(-t * bodyDecay) * 1.6f;
                float rumble = lp2 * Mathf.Exp(-t * 4f) * 2.5f;
                d[i] = (float)System.Math.Tanh((crack + thump + body + rumble) * attack * drive);
            }
            // Echo: a darker, delayed copy (two reflections)
            int e1 = (int)(Rate * echoDelay), e2 = (int)(Rate * echoDelay * 2.3f);
            float elp = 0f;
            var outp = new float[n];
            for (int i = 0; i < n; i++)
            {
                float s = d[i];
                float src = i >= e1 ? d[i - e1] * echoGain : 0f;
                if (i >= e2) src += d[i - e2] * echoGain * 0.5f;
                elp += 0.08f * (src - elp);
                outp[i] = s + elp;
            }
            return outp;
        }

        public static AudioClip PistolShot()
        {
            return Cached("w_pistol", () => Shot(301, 1.1f, 160f, 150f, 38f, 0.35f, 26f, 0.16f, 0.55f, 1.6f), 0.95f);
        }

        public static AudioClip RifleShot()
        {
            return Cached("w_rifle", () => Shot(302, 1.2f, 210f, 120f, 30f, 0.45f, 22f, 0.19f, 0.6f, 2.2f), 0.95f);
        }

        public static AudioClip ShotgunShot()
        {
            return Cached("w_shotgun", () => Shot(303, 1.6f, 120f, 70f, 16f, 0.22f, 12f, 0.22f, 0.7f, 2.0f), 1f);
        }

        /// <summary>Metallic click with a short ring (building block for the mechanical sounds).</summary>
        static void Click(float[] d, float at, float freq, float amp, float decay, System.Random rnd)
        {
            int s = (int)(Rate * at);
            int len = (int)(Rate * 0.12f);
            for (int i = 0; i < len && s + i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float white = (float)rnd.NextDouble() * 2f - 1f;
                float ring = Mathf.Sin(2f * Mathf.PI * freq * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * freq * 1.47f * t) * 0.35f;
                d[s + i] += (white * Mathf.Exp(-t * decay * 2.5f) + ring * Mathf.Exp(-t * decay)) * amp;
            }
        }

        /// <summary>Slide / sliding parts: a short filtered noise sweep.</summary>
        static void Slide(float[] d, float at, float dur, float amp, System.Random rnd)
        {
            int s = (int)(Rate * at);
            int len = (int)(Rate * dur);
            float lp = 0f;
            for (int i = 0; i < len && s + i < d.Length; i++)
            {
                float t = i / (float)len;
                float white = (float)rnd.NextDouble() * 2f - 1f;
                lp += (0.15f + t * 0.4f) * (white - lp);
                d[s + i] += lp * Mathf.Sin(t * Mathf.PI) * amp;
            }
        }

        public static AudioClip PistolReload()
        {
            return Cached("w_pistol_reload", () =>
            {
                var d = new float[(int)(Rate * 1.45f)];
                var rnd = new System.Random(311);
                Click(d, 0.05f, 2300f, 0.6f, 60f, rnd);   // mag release
                Slide(d, 0.10f, 0.12f, 0.5f, rnd);       // mag out
                Click(d, 0.72f, 1700f, 0.9f, 45f, rnd);  // mag seated
                Slide(d, 1.05f, 0.1f, 0.7f, rnd);        // slide back
                Click(d, 1.17f, 2600f, 1f, 50f, rnd);    // slide forward
                return d;
            }, 0.7f);
        }

        public static AudioClip RifleReload()
        {
            return Cached("w_rifle_reload", () =>
            {
                var d = new float[(int)(Rate * 2.15f)];
                var rnd = new System.Random(312);
                Click(d, 0.08f, 2000f, 0.6f, 55f, rnd);
                Slide(d, 0.14f, 0.18f, 0.55f, rnd);
                Slide(d, 0.95f, 0.14f, 0.5f, rnd);
                Click(d, 1.1f, 1500f, 1f, 40f, rnd);     // mag slapped in
                Click(d, 1.16f, 900f, 0.6f, 30f, rnd);
                Slide(d, 1.62f, 0.12f, 0.8f, rnd);       // charging handle
                Click(d, 1.78f, 2400f, 1f, 45f, rnd);    // bolt home
                return d;
            }, 0.7f);
        }

        public static AudioClip ShellInsert()
        {
            return Cached("w_shell_insert", () =>
            {
                var d = new float[(int)(Rate * 0.35f)];
                var rnd = new System.Random(313);
                Slide(d, 0.0f, 0.08f, 0.5f, rnd);
                Click(d, 0.08f, 1300f, 0.8f, 50f, rnd);
                return d;
            }, 0.55f);
        }

        public static AudioClip Pump()
        {
            return Cached("w_pump", () =>
            {
                var d = new float[(int)(Rate * 0.55f)];
                var rnd = new System.Random(314);
                Slide(d, 0.0f, 0.12f, 0.9f, rnd);
                Click(d, 0.12f, 1100f, 1f, 35f, rnd);   // back
                Slide(d, 0.24f, 0.1f, 0.8f, rnd);
                Click(d, 0.34f, 1500f, 1f, 40f, rnd);   // forward
                return d;
            }, 0.8f);
        }

        public static AudioClip DryFire()
        {
            return Cached("w_dry", () =>
            {
                var d = new float[(int)(Rate * 0.15f)];
                Click(d, 0f, 3100f, 1f, 70f, new System.Random(315));
                return d;
            }, 0.5f);
        }

        public static AudioClip Draw()
        {
            return Cached("w_draw", () =>
            {
                var d = new float[(int)(Rate * 0.4f)];
                var rnd = new System.Random(316);
                Slide(d, 0f, 0.18f, 0.5f, rnd);
                Click(d, 0.2f, 1900f, 0.6f, 55f, rnd);
                return d;
            }, 0.45f);
        }

        /// <summary>Brass casing bouncing on the ground.</summary>
        public static AudioClip ShellDrop()
        {
            return Cached("w_shell", () =>
            {
                var d = new float[(int)(Rate * 0.5f)];
                var rnd = new System.Random(317);
                float[] at = { 0f, 0.13f, 0.22f, 0.28f };
                float[] amp = { 1f, 0.55f, 0.35f, 0.2f };
                for (int k = 0; k < at.Length; k++)
                {
                    int s = (int)(Rate * at[k]);
                    for (int i = 0; i < Rate * 0.06f && s + i < d.Length; i++)
                    {
                        float t = i / (float)Rate;
                        d[s + i] += (Mathf.Sin(2f * Mathf.PI * 5200f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * 7900f * t) * 0.4f) * Mathf.Exp(-t * 70f) * amp[k];
                    }
                }
                return d;
            }, 0.35f);
        }

        /// <summary>Bullet hitting dirt / concrete: dull thud with grit.</summary>
        public static AudioClip ImpactGround()
        {
            return Cached("w_imp_ground", () =>
            {
                var d = new float[(int)(Rate * 0.25f)];
                var rnd = new System.Random(318);
                float lp = 0f;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)Rate;
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    lp += 0.3f * (white - lp);
                    d[i] = (lp * 0.9f + white * 0.3f * Mathf.Exp(-t * 200f) + Mathf.Sin(2f * Mathf.PI * 180f * t) * 0.4f) * Mathf.Exp(-t * 28f);
                }
                return d;
            }, 0.6f);
        }

        /// <summary>Bullet hitting metal: bright ping.</summary>
        public static AudioClip ImpactMetal()
        {
            return Cached("w_imp_metal", () =>
            {
                var d = new float[(int)(Rate * 0.45f)];
                var rnd = new System.Random(319);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)Rate;
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    d[i] = white * Mathf.Exp(-t * 300f) * 0.8f
                         + (Mathf.Sin(2f * Mathf.PI * 3400f * t) * 0.5f + Mathf.Sin(2f * Mathf.PI * 5150f * t) * 0.3f + Mathf.Sin(2f * Mathf.PI * 1270f * t) * 0.3f) * Mathf.Exp(-t * 14f);
                }
                return d;
            }, 0.55f);
        }

        /// <summary>Bullet hitting a body: wet, low slap.</summary>
        public static AudioClip ImpactFlesh()
        {
            return Cached("w_imp_flesh", () =>
            {
                var d = new float[(int)(Rate * 0.22f)];
                var rnd = new System.Random(320);
                float lp = 0f;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)Rate;
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    lp += 0.12f * (white - lp);
                    d[i] = (lp * 1.4f + Mathf.Sin(2f * Mathf.PI * 95f * t) * 0.9f) * Mathf.Exp(-t * 32f) + white * Mathf.Exp(-t * 400f) * 0.4f;
                }
                return d;
            }, 0.8f);
        }

        /// <summary>Body hitting the ground.</summary>
        public static AudioClip BodyFall()
        {
            return Cached("w_bodyfall", () =>
            {
                var d = new float[(int)(Rate * 0.5f)];
                var rnd = new System.Random(321);
                float lp = 0f;
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)Rate;
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    lp += 0.08f * (white - lp);
                    float second = t > 0.12f ? Mathf.Exp(-(t - 0.12f) * 20f) * 0.5f : 0f;
                    d[i] = (lp * 2f + Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.8f) * (Mathf.Exp(-t * 18f) + second);
                }
                return d;
            }, 0.75f);
        }

        /// <summary>
        /// Big explosion: sharp blast crack, a deep sub-bass boom that falls in pitch, a long rolling
        /// rumble with debris crackle, and two late echoes. Normalised to full scale - it is loud.
        /// </summary>
        public static AudioClip Explosion()
        {
            return Cached("w_explosion", () =>
            {
                int n = (int)(Rate * 4.2f);
                var d = new float[n];
                var rnd = new System.Random(401);
                float lp = 0f, lp2 = 0f, hp = 0f, prev = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate;
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    hp = 0.7f * (hp + white - prev);
                    prev = white;
                    lp += 0.06f * (white - lp);
                    lp2 += 0.012f * (lp - lp2);
                    float attack = Mathf.Clamp01(t / 0.002f);
                    float crack = hp * Mathf.Exp(-t * 40f) * 1.6f;
                    float f0 = Mathf.Lerp(62f, 28f, Mathf.Clamp01(t / 0.9f));
                    float boom = Mathf.Sin(2f * Mathf.PI * f0 * t) * Mathf.Exp(-t * 3.2f) * 2.2f;
                    float body = lp * Mathf.Exp(-t * 4.5f) * 3.2f;
                    float rumble = lp2 * Mathf.Exp(-t * 1.1f) * 9f;
                    float crackle = (rnd.NextDouble() < 0.0016 * Mathf.Exp(-t * 1.3f) ? 1f : 0f) * white * 3f;
                    d[i] = (float)System.Math.Tanh((crack + boom + body + rumble + crackle) * attack * 1.8f);
                }
                // Late echoes off buildings / hills
                var o = new float[n];
                int e1 = (int)(Rate * 0.31f), e2 = (int)(Rate * 0.74f);
                float elp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float src = (i >= e1 ? d[i - e1] * 0.45f : 0f) + (i >= e2 ? d[i - e2] * 0.28f : 0f);
                    elp += 0.05f * (src - elp);
                    o[i] = d[i] + elp;
                }
                return o;
            }, 1f);
        }

        public static AudioClip RocketLaunch()
        {
            return Cached("w_rocket_launch", () =>
            {
                int n = (int)(Rate * 1.6f);
                var d = new float[n];
                var rnd = new System.Random(402);
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)Rate;
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    lp += 0.25f * (white - lp);
                    float pop = Mathf.Sin(2f * Mathf.PI * 85f * t) * Mathf.Exp(-t * 18f) * 1.5f + white * Mathf.Exp(-t * 60f);
                    float hiss = lp * Mathf.Exp(-t * 1.6f) * (0.6f + 0.4f * Mathf.Sin(t * 90f));
                    d[i] = (float)System.Math.Tanh((pop + hiss) * 1.6f);
                }
                return d;
            }, 0.95f);
        }

        /// <summary>Rocket motor roar (loops on the flying rocket).</summary>
        public static AudioClip RocketLoop()
        {
            return Cached("w_rocket_loop", () =>
            {
                int n = Rate;
                var d = new float[n];
                var rnd = new System.Random(403);
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    lp += 0.3f * (white - lp);
                    d[i] = lp;
                }
                for (int i = 0; i < 2000; i++) { float k = i / 2000f; d[i] = d[i] * k + d[n - 2000 + i] * (1f - k); }
                return d;
            }, 0.7f);
        }

        /// <summary>Crackling fire (loops on burning wrecks).</summary>
        public static AudioClip FireLoop()
        {
            return Cached("w_fire_loop", () =>
            {
                int n = Rate * 2;
                var d = new float[n];
                var rnd = new System.Random(404);
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    lp += 0.04f * (white - lp);
                    float pop = rnd.NextDouble() < 0.0009 ? white * 3f : 0f;
                    d[i] = lp * 2.5f + pop;
                }
                for (int i = 0; i < 3000; i++) { float k = i / 3000f; d[i] = d[i] * k + d[n - 3000 + i] * (1f - k); }
                return d;
            }, 0.6f);
        }

        /// <summary>High steady tone heard after a close blast.</summary>
        public static AudioClip EarRing()
        {
            return Cached("w_earring", () =>
            {
                var d = new float[Rate];
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)Rate;
                    d[i] = Mathf.Sin(2f * Mathf.PI * 3600f * t) * 0.8f + Mathf.Sin(2f * Mathf.PI * 3610f * t) * 0.2f;
                }
                return d;
            }, 0.5f);
        }

        /// <summary>Short "tick" confirming a hit (higher and doubled for a kill).</summary>
        public static AudioClip HitTick(bool kill)
        {
            return Cached(kill ? "w_tick_kill" : "w_tick", () =>
            {
                var d = new float[(int)(Rate * (kill ? 0.16f : 0.06f))];
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)Rate;
                    float a = Mathf.Sin(2f * Mathf.PI * (kill ? 1500f : 2400f) * t) * Mathf.Exp(-t * 90f);
                    float b = kill && t > 0.07f ? Mathf.Sin(2f * Mathf.PI * 1100f * t) * Mathf.Exp(-(t - 0.07f) * 60f) : 0f;
                    d[i] = a + b;
                }
                return d;
            }, 0.5f);
        }

        public static AudioClip GrenadeBounce()
        {
            return Cached("w_gren_bounce", () =>
            {
                var d = new float[(int)(Rate * 0.12f)];
                var rnd = new System.Random(405);
                for (int i = 0; i < d.Length; i++)
                {
                    float t = i / (float)Rate;
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    d[i] = (Mathf.Sin(2f * Mathf.PI * 1900f * t) * 0.6f + white * 0.5f) * Mathf.Exp(-t * 55f);
                }
                return d;
            }, 0.6f);
        }

        public static AudioClip PinPull()
        {
            return Cached("w_pin", () =>
            {
                var d = new float[(int)(Rate * 0.3f)];
                var rnd = new System.Random(406);
                Click(d, 0f, 3300f, 0.7f, 60f, rnd);
                Click(d, 0.12f, 2600f, 0.9f, 50f, rnd);
                return d;
            }, 0.5f);
        }

        public static AudioClip Throw()
        {
            return Cached("w_throw", () =>
            {
                var d = new float[(int)(Rate * 0.3f)];
                var rnd = new System.Random(407);
                Slide(d, 0f, 0.28f, 1f, rnd);
                return d;
            }, 0.45f);
        }

        // ------------------------------------------------------------------ playback

        static readonly List<AudioSource> pool = new List<AudioSource>();
        static Transform poolRoot;

        /// <summary>Plays a one-shot at a world position (3D) or on the listener (spatial = 0).</summary>
        public static void PlayAt(AudioClip clip, Vector3 pos, float volume, float spatial = 1f, float pitch = 1f, float minDistance = 4f)
        {
            if (clip == null) return;
            AudioSource src = null;
            foreach (AudioSource s in pool) if (s != null && !s.isPlaying) { src = s; break; }
            if (src == null)
            {
                if (poolRoot == null) poolRoot = new GameObject("WeaponAudio").transform;
                if (pool.Count >= 24) { src = pool[0]; pool.RemoveAt(0); pool.Add(src); }
                else
                {
                    var go = new GameObject("Shot");
                    go.transform.SetParent(poolRoot, false);
                    src = go.AddComponent<AudioSource>();
                    src.playOnAwake = false;
                    src.rolloffMode = AudioRolloffMode.Logarithmic;
                    src.maxDistance = 600f;
                    src.dopplerLevel = 0f;
                    pool.Add(src);
                }
            }
            src.transform.position = pos;
            src.spatialBlend = spatial;
            src.minDistance = minDistance;
            src.pitch = pitch;
            src.volume = volume;
            src.clip = clip;
            src.Play();
        }
    }
}
