using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// Whoever speaks is heard as a little "di-di-di" while the words come out, in place of voice acting (the user,
    /// 2026-11-30: "声音你用滴滴代替吧"; as 逆转裁判 does): one short blip, drawn here in code (no recording, nothing to
    /// license), at the speaker's own pitch, a dozen or so to the second as a line is typed out. (On Sound's object,
    /// by the game's one audio listener.)
    /// </summary>
    public static class Voice
    {
        static AudioSource source;
        static AudioClip blip;
        static float lastBlip = -1f;
        static readonly System.Random rng = new();

        /// <summary>How loud the blips are (0 … 1).</summary>
        public static float Volume = 0.4f;

        static void Ensure()
        {
            if (source != null) return;
            source = Sound.Root.AddComponent<AudioSource>();   // (with the music and the effects, by the one listener)
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            blip = MakeBlip();
        }

        /// <summary>The blip: 50 ms of a soft tone with a touch of square in it (a "di", not a whistle), gliding down a
        /// little, quickly in and quickly out.</summary>
        static AudioClip MakeBlip()
        {
            int rate = AudioSettings.outputSampleRate > 0 ? AudioSettings.outputSampleRate : 48000;
            int n = (int)(rate * 0.05f);
            var data = new float[n];
            double phase = 0;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)rate;
                float f = Mathf.Lerp(900f, 780f, t / 0.05f);
                phase += 2.0 * Mathf.PI * f / rate;
                float s = (float)System.Math.Sin(phase);
                float tone = s * 0.7f + Mathf.Sign(s) * 0.3f;
                float env = Mathf.Min(1f, t / 0.003f) * Mathf.Exp(-t / 0.016f);
                data[i] = tone * env * 0.8f;
            }
            var clip = AudioClip.Create("Blip", n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// A speaker's pitch: the main character a young voice, the butcher low, the old lady a little low, the little girl
        /// high; anyone else (by their id or their look) one of their own, the same each time they speak.
        /// </summary>
        public static float PitchOf(string who)
        {
            switch (who)
            {
                case "chef": return 1.12f;
                case "butcher": return 0.62f;
                case "granny": return 0.86f;
                case "girl": return 1.42f;
                case "system": return 1.6f;   // (the little bun who gives the quests)
            }
            if (string.IsNullOrEmpty(who)) return 1f;
            int h = 17;
            foreach (char c in who) h = unchecked(h * 31 + c);
            return 0.78f + (h & 0x3ff) / 1023f * 0.5f;   // 0.78 … 1.28
        }

        /// <summary>One blip at a pitch (no more than one every 70 ms, however fast the words come).</summary>
        public static void Blip(float pitch)
        {
            if (pitch <= 0f) return;
            Ensure();
            float now = Time.unscaledTime;
            if (now - lastBlip < 0.07f) return;
            lastBlip = now;
            source.pitch = pitch * (0.97f + 0.06f * (float)rng.NextDouble());
            source.PlayOneShot(blip, Volume);
        }

        /// <summary>
        /// A line typed out into a label, a blip as it goes (not on spaces or marks; none at a pitch of 0, for narration):
        /// Chinese 22 characters to the second, English 45. On the real clock, the same with the game paused.
        /// </summary>
        public static IEnumerator Type(Text label, string s, float pitch)
        {
            s ??= "";
            bool cjk = s.Any(c => c >= 0x3400 && c <= 0x9fff);
            float cps = cjk ? 22f : 45f;
            int shown = 0;
            label.text = "";
            for (float n = 0; shown < s.Length; n += Time.unscaledDeltaTime * cps)
            {
                int k = Mathf.Min(s.Length, (int)n + 1);
                if (k > shown)
                {
                    for (int i = shown; i < k; i++)
                        if (char.IsLetterOrDigit(s[i])) { Blip(pitch); break; }
                    shown = k;
                    label.text = s.Substring(0, shown);
                }
                yield return null;
            }
            label.text = s;
        }
    }
}
