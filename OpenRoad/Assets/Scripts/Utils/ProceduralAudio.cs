using System.Collections.Generic;
using UnityEngine;

namespace OpenWorldDriver
{
    /// <summary>
    /// Synthesises every sound effect at runtime (engine, tyres, brakes, wind, rain, birds,
    /// crickets, city hum, impacts, horn, UI click). No audio files are needed.
    /// </summary>
    public static class ProceduralAudio
    {
        const int SampleRate = 44100;
        static readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>();

        static AudioClip Cached(string key, System.Func<AudioClip> make)
        {
            AudioClip c;
            if (cache.TryGetValue(key, out c) && c != null) return c;
            c = make();
            cache[key] = c;
            return c;
        }

        static AudioClip ToClip(string name, float[] data, float peak = 0.9f)
        {
            float max = 0.0001f;
            for (int i = 0; i < data.Length; i++) max = Mathf.Max(max, Mathf.Abs(data[i]));
            float g = peak / max;
            for (int i = 0; i < data.Length; i++) data[i] *= g;
            AudioClip clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Cross-fades the tail of raw (length + fade samples) into its start for a seamless loop.</summary>
        static float[] Loopify(float[] raw, int length, int fade)
        {
            var o = new float[length];
            for (int i = 0; i < length; i++) o[i] = raw[i];
            for (int i = 0; i < fade; i++)
            {
                float t = i / (float)fade;
                o[i] = raw[i] * t + raw[length + i] * (1f - t);
            }
            return o;
        }

        // Engine loop at 80 Hz base (pitch 1 = 2400 rpm). Integer frequencies over 1 s => perfect loop.
        public static AudioClip Engine()
        {
            return Cached("engine", () =>
            {
                int n = SampleRate;
                var d = new float[n];
                var rnd = new System.Random(5);
                float[] freqs = { 40f, 80f, 160f, 240f, 320f, 400f, 480f, 560f, 120f, 200f };
                float[] amps = { 0.45f, 1f, 0.6f, 0.42f, 0.3f, 0.2f, 0.12f, 0.08f, 0.25f, 0.18f };
                float[] phases = new float[freqs.Length];
                for (int k = 0; k < phases.Length; k++) phases[k] = (float)rnd.NextDouble() * Mathf.PI * 2f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)SampleRate;
                    float s = 0f;
                    for (int k = 0; k < freqs.Length; k++) s += Mathf.Sin(2f * Mathf.PI * freqs[k] * t + phases[k]) * amps[k];
                    // firing-pulse amplitude modulation at 80 Hz gives a throaty character
                    float pulse = 0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 80f * t);
                    d[i] = (float)System.Math.Tanh(s * 0.6f) * pulse;
                }
                return ToClip("Engine", d, 0.8f);
            });
        }

        public static AudioClip Skid()
        {
            return Cached("skid", () =>
            {
                int len = SampleRate, fade = 4000;
                var raw = new float[len + fade];
                var rnd = new System.Random(11);
                float lp1 = 0f, lp2 = 0f;
                for (int i = 0; i < raw.Length; i++)
                {
                    float t = i / (float)SampleRate;
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    lp1 += 0.35f * (white - lp1);
                    lp2 += 0.08f * (lp1 - lp2);
                    float band = lp1 - lp2;
                    float squeal = Mathf.Sin(2f * Mathf.PI * (1050f + 30f * Mathf.Sin(2f * Mathf.PI * 6f * t)) * t);
                    raw[i] = band * 0.8f + squeal * 0.35f;
                }
                return ToClip("Skid", Loopify(raw, len, fade), 0.7f);
            });
        }

        public static AudioClip BrakeSqueal()
        {
            return Cached("brake", () =>
            {
                int n = SampleRate;
                var d = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)SampleRate;
                    float trem = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 7f * t);
                    d[i] = (Mathf.Sin(2f * Mathf.PI * 2900f * t) * 0.7f + Mathf.Sin(2f * Mathf.PI * 5800f * t) * 0.2f) * trem;
                }
                return ToClip("BrakeSqueal", d, 0.5f);
            });
        }

        static float[] FilteredNoise(int length, int seed, float lowpass, float lowpass2)
        {
            var d = new float[length];
            var rnd = new System.Random(seed);
            float a = 0f, b = 0f;
            for (int i = 0; i < length; i++)
            {
                float white = (float)rnd.NextDouble() * 2f - 1f;
                a += lowpass * (white - a);
                b += lowpass2 * (a - b);
                d[i] = b;
            }
            return d;
        }

        public static AudioClip Wind()
        {
            return Cached("wind", () =>
            {
                int len = SampleRate * 3, fade = 8000;
                float[] raw = FilteredNoise(len + fade, 21, 0.08f, 0.2f);
                for (int i = 0; i < raw.Length; i++)
                {
                    float t = i / (float)SampleRate;
                    raw[i] *= 0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 0.4f * t);
                }
                return ToClip("Wind", Loopify(raw, len, fade), 0.8f);
            });
        }

        public static AudioClip Rain()
        {
            return Cached("rain", () =>
            {
                int len = SampleRate * 3, fade = 8000;
                var raw = new float[len + fade];
                var rnd = new System.Random(31);
                float a = 0f, hp = 0f;
                for (int i = 0; i < raw.Length; i++)
                {
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    a += 0.5f * (white - a);
                    hp += 0.02f * (a - hp);
                    float s = (a - hp) * 0.6f;
                    if (rnd.NextDouble() < 0.0015) s += ((float)rnd.NextDouble() - 0.5f) * 1.5f; // drops
                    raw[i] = s;
                }
                return ToClip("Rain", Loopify(raw, len, fade), 0.8f);
            });
        }

        public static AudioClip CityHum()
        {
            return Cached("city", () =>
            {
                int len = SampleRate * 4, fade = 10000;
                float[] raw = FilteredNoise(len + fade, 41, 0.03f, 0.1f);
                for (int i = 0; i < raw.Length; i++)
                {
                    float t = i / (float)SampleRate;
                    raw[i] = raw[i] * 0.8f + Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.03f;
                }
                return ToClip("CityHum", Loopify(raw, len, fade), 0.7f);
            });
        }

        public static AudioClip Birds()
        {
            return Cached("birds", () =>
            {
                int n = SampleRate * 8;
                var d = new float[n];
                var rnd = new System.Random(51);
                int chirps = 26;
                for (int c = 0; c < chirps; c++)
                {
                    int start = rnd.Next(0, n - SampleRate / 2);
                    float baseF = 2200f + (float)rnd.NextDouble() * 2500f;
                    float sweep = ((float)rnd.NextDouble() - 0.3f) * 1800f;
                    int notes = 1 + rnd.Next(4);
                    float noteLen = 0.05f + (float)rnd.NextDouble() * 0.08f;
                    for (int k = 0; k < notes; k++)
                    {
                        int s0 = start + (int)(k * noteLen * 1.6f * SampleRate);
                        int count = (int)(noteLen * SampleRate);
                        float phase = 0f;
                        for (int i = 0; i < count && s0 + i < n; i++)
                        {
                            float t = i / (float)count;
                            float f = baseF + sweep * t;
                            phase += 2f * Mathf.PI * f / SampleRate;
                            float env = Mathf.Sin(t * Mathf.PI);
                            d[s0 + i] += Mathf.Sin(phase) * env * 0.3f;
                        }
                    }
                }
                // fade the ends so the loop is clean
                int edge = 2000;
                for (int i = 0; i < edge; i++)
                {
                    float g = i / (float)edge;
                    d[i] *= g;
                    d[n - 1 - i] *= g;
                }
                return ToClip("Birds", d, 0.6f);
            });
        }

        public static AudioClip Crickets()
        {
            return Cached("crickets", () =>
            {
                int n = SampleRate * 4;
                var d = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)SampleRate;
                    // 4.5 kHz carrier, 30 Hz pulses grouped in 3 Hz bursts
                    float pulse = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 30f * t));
                    float burst = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 3f * t));
                    float burst2 = Mathf.Max(0f, Mathf.Sin(2f * Mathf.PI * 2f * t + 1.3f));
                    d[i] = Mathf.Sin(2f * Mathf.PI * 4500f * t) * pulse * burst * 0.6f
                         + Mathf.Sin(2f * Mathf.PI * 5200f * t) * pulse * burst2 * 0.3f;
                }
                return ToClip("Crickets", d, 0.5f);
            });
        }

        public static AudioClip Impact()
        {
            return Cached("impact", () =>
            {
                int n = (int)(SampleRate * 0.45f);
                var d = new float[n];
                var rnd = new System.Random(61);
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)SampleRate;
                    float env = Mathf.Exp(-t * 14f);
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    lp += 0.25f * (white - lp);
                    d[i] = (lp * 0.9f + Mathf.Sin(2f * Mathf.PI * 70f * t) * 0.6f) * env;
                }
                return ToClip("Impact", d, 0.9f);
            });
        }

        public static AudioClip Horn()
        {
            return Cached("horn", () =>
            {
                int n = SampleRate;
                var d = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)SampleRate;
                    float a = (float)System.Math.Tanh(Mathf.Sin(2f * Mathf.PI * 370f * t) * 3f);
                    float b = (float)System.Math.Tanh(Mathf.Sin(2f * Mathf.PI * 466f * t) * 3f);
                    d[i] = (a + b) * 0.5f;
                }
                return ToClip("Horn", d, 0.6f);
            });
        }

        /// <summary>Door handle pull + latch release.</summary>
        public static AudioClip DoorOpen()
        {
            return Cached("dooropen", () =>
            {
                int n = (int)(SampleRate * 0.32f);
                var d = new float[n];
                var rnd = new System.Random(17);
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)SampleRate;
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    lp += 0.35f * (white - lp);
                    float clack = (t < 0.03f ? Mathf.Exp(-t * 160f) : 0f) * (Mathf.Sin(2f * Mathf.PI * 1250f * t) * 0.6f + white * 0.5f);
                    float release = t > 0.06f ? Mathf.Exp(-(t - 0.06f) * 70f) * (lp * 0.8f + Mathf.Sin(2f * Mathf.PI * 180f * t) * 0.4f) : 0f;
                    float seal = t > 0.09f ? Mathf.Exp(-(t - 0.09f) * 14f) * lp * 0.18f : 0f;
                    d[i] = clack + release + seal;
                }
                return ToClip("DoorOpen", d, 0.7f);
            });
        }

        /// <summary>Solid door slam: low thud + latch click.</summary>
        public static AudioClip DoorClose()
        {
            return Cached("doorclose", () =>
            {
                int n = (int)(SampleRate * 0.4f);
                var d = new float[n];
                var rnd = new System.Random(29);
                float lp = 0f;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)SampleRate;
                    float white = (float)rnd.NextDouble() * 2f - 1f;
                    lp += 0.12f * (white - lp);
                    float thud = Mathf.Exp(-t * 22f) * (Mathf.Sin(2f * Mathf.PI * 62f * t) * 0.9f + Mathf.Sin(2f * Mathf.PI * 118f * t) * 0.4f + lp * 1.2f);
                    float latch = t > 0.012f && t < 0.04f ? Mathf.Exp(-(t - 0.012f) * 200f) * Mathf.Sin(2f * Mathf.PI * 2100f * t) * 0.35f : 0f;
                    d[i] = thud + latch;
                }
                return ToClip("DoorClose", d, 0.95f);
            });
        }

        public static AudioClip Click()
        {
            return Cached("click", () =>
            {
                int n = (int)(SampleRate * 0.05f);
                var d = new float[n];
                for (int i = 0; i < n; i++)
                {
                    float t = i / (float)SampleRate;
                    d[i] = Mathf.Sin(2f * Mathf.PI * 1800f * t) * Mathf.Exp(-t * 90f);
                }
                return ToClip("Click", d, 0.5f);
            });
        }
    }
}
