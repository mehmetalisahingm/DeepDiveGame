using System;
using UnityEngine;

namespace DeepDive.Composition
{
    // #359: the Warden's voice, synthesised here (no recorded or downloaded source). Each wind-up has its own rhythm and register so it is
    // told apart without looking: Slam = wood cracking faster and faster, Sweep = a dragged chain, Lantern = a rising whine.
    public static class WardenSounds
    {
        public enum Id { Creak, Growl, Slam, Sweep, Lantern, Strike, Hit, Exposed, Defeated }
        public const int Rate = 22050;
        private static readonly float[] Seconds = { 1.6f, 1.8f, 1.5f, 1.5f, 1.6f, .8f, .35f, 1.4f, 2.8f };
        private static readonly AudioClip[] clips = new AudioClip[Seconds.Length];

        public static AudioClip Clip(Id id)
        {
            var i = (int)id;
            if (clips[i] != null) return clips[i];
            var samples = Samples(id);
            var clip = AudioClip.Create("Warden_" + id, samples.Length, 1, Rate, false);
            clip.SetData(samples, 0);
            return clips[i] = clip;
        }

        public static float[] Samples(Id id)
        {
            var seconds = Seconds[(int)id];
            var data = new float[Mathf.RoundToInt(seconds * Rate)];
            var random = new System.Random(359 + (int)id);
            float phase = 0f, beat = 0f, low = 0f, peak = 1e-5f;
            for (var i = 0; i < data.Length; i++)
            {
                var t = i / (float)Rate; var u = t / seconds;
                var noise = (float)(random.NextDouble() * 2 - 1);
                low = Mathf.Lerp(low, noise, .08f);
                float Tone(float hz) { phase += hz / Rate; return Mathf.Sin(phase * 2f * Mathf.PI); }
                // 1 at each beat, falling away: one knock per turn of `beat`.
                float Knock(float hz, float decay) { beat += hz / Rate; return Mathf.Exp(-(beat - Mathf.Floor(beat)) / hz * decay); }
                var edge = Mathf.Min(1f, t * 40f) * Mathf.Min(1f, (seconds - t) * 12f);
                float s;
                switch (id)
                {
                    case Id.Creak: s = (Mathf.Repeat(Tone(58f + 26f * Mathf.Sin(u * 5f)) * .5f + .5f, .4f) + low) * Mathf.Sin(u * Mathf.PI) * Knock(17f, 60f); break;
                    case Id.Growl: s = (Tone(46f + 8f * Mathf.Sin(u * 7f)) + .5f * Mathf.Sin(phase * 3f * Mathf.PI) + low * 1.4f) * (.6f + .4f * Mathf.Sin(t * 68f)) * Mathf.Sin(u * Mathf.PI); break;
                    case Id.Slam: s = (low * 1.8f + Tone(Mathf.Lerp(70f, 150f, u))) * Knock(Mathf.Lerp(5f, 22f, u * u), 55f) * Mathf.Lerp(.45f, 1f, u); break;
                    case Id.Sweep:
                        s = (Mathf.Sin(t * 317f * 6.283f) + .8f * Mathf.Sin(t * 523f * 6.283f) + .6f * Mathf.Sin(t * 811f * 6.283f) + noise * .5f) * Knock(13f, 45f) * Mathf.Lerp(.4f, 1f, u); break;
                    case Id.Lantern: s = (Tone(Mathf.Lerp(420f, 1500f, u * u)) + .3f * Mathf.Sin(phase * 4.02f * Mathf.PI)) * (.55f + .45f * Mathf.Sin(t * t * 60f)) * Mathf.Lerp(.25f, 1f, u); break;
                    case Id.Strike: s = Tone(Mathf.Lerp(82f, 38f, u)) * Mathf.Exp(-t * 6f) * 1.4f + low * 2f * Mathf.Exp(-t * 11f); break;
                    case Id.Hit: s = noise * Mathf.Exp(-t * 34f) + Tone(190f) * Mathf.Exp(-t * 16f) * .8f; break;
                    case Id.Exposed: s = low * 1.6f * Mathf.Sin(u * Mathf.PI) + Tone(56f) * Knock(2.4f, 9f); break;
                    default: s = (Tone(Mathf.Lerp(96f, 31f, u)) + low * .9f) * (1f - u) * (.75f + .25f * Mathf.Sin(t * 30f)); break;
                }
                data[i] = s * edge;
                peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            }
            for (var i = 0; i < data.Length; i++) data[i] *= .85f / peak;
            return data;
        }
    }
}
