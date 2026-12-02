using System.Collections.Generic;
using UnityEngine;

namespace BianHe
{
    /// <summary>
    /// The game's music and sound effects, from the user's own files (2026-12-01: "音乐我放进project2文件夹里面…音频可以
    /// 循环，你看看怎么循环好"; cut, levelled and looped by Unity/Tools/make_audio.py into Resources/Audio).
    ///
    /// Music: one piece for where one is: "theme", the market street's (the user's video's sound, its crowd and all), at
    /// the start screen and in the street; "kitchen" in the shop; "haggle" in an argument. One fades into the next, and
    /// each takes up where it left off when it comes back. Each file is a loop already joined on its beat, so the clip
    /// simply loops.
    ///
    /// Effects: by name, each at its own loudness (the user: the button quieter, the coins louder, and the coins for
    /// paying too), a touch of pitch either way so a run of the same one does not sound stamped out, and not again
    /// sooner than it makes sense. The game's one audio listener is here too (the scene has none).
    /// </summary>
    public static class Sound
    {
        /// <summary>How loud the music is under everything else (0 … 1).</summary>
        public static float MusicVolume = 0.5f;
        /// <summary>How loud the effects are (0 … 1).</summary>
        public static float EffectsVolume = 1f;

        // each effect: its loudness here (the files are levelled already: the button's quiet, the coins' loud) and how
        // soon it may come again
        static readonly Dictionary<string, (float volume, float gap)> Effects = new()
        {
            ["button"] = (1f, 0.05f),     // 按钮
            ["coins"] = (1f, 0.09f),      // 铜钱: buying, paying, being paid
            ["page"] = (1f, 0.15f),       // 翻页: a page, the recipe book, the map
            ["chime"] = (0.85f, 0.6f),    // 风铃: guests coming in
            ["pa"] = (1f, 0.05f),         // 啪: a point that lands
            ["dong"] = (1f, 0.05f),       // 咚: one's own taken back at one
            ["pop"] = (0.8f, 0.03f),      // 啵: a bubble popping up
            ["ding"] = (1f, 0.2f),        // 叮: 灵机一动
            ["gong"] = (1f, 0.5f),        // 锣: 成交
            ["chop"] = (0.9f, 0.06f),     // 切菜: something into the wok
            ["sizzle"] = (0.8f, 0.5f),    // 下锅「滋啦」: a wok starting a dish
            ["clink"] = (0.8f, 0.12f),    // 锅铲: a dish out of the wok, onto a plate
        };

        // the music's own levels, one against another
        // (the argument's a little lower: its words, typed out in blips, and its hits come first)
        static readonly Dictionary<string, float> TrackLevel = new() { ["theme"] = 1f, ["kitchen"] = 0.85f, ["haggle"] = 0.7f };

        static GameObject root;
        static Driver driver;
        static readonly Dictionary<string, AudioClip> clips = new();
        static readonly Dictionary<string, float> lastPlayed = new();
        static readonly List<AudioSource> pool = new();
        static readonly System.Random rng = new();

        sealed class Track
        {
            public AudioSource Source;
            public float Level, Target, Gain;
            public bool Started;
        }
        static readonly Dictionary<string, Track> tracks = new();
        static float fadeSeconds = 1.2f;

        /// <summary>What music is on now (null: none).</summary>
        public static string Current { get; private set; }

        /// <summary>The object the game's sound lives on (with the one audio listener), made the first time it is wanted.</summary>
        public static GameObject Root
        {
            get
            {
                if (root != null) return root;
                root = new GameObject("Sound");
                Object.DontDestroyOnLoad(root);
                if (Object.FindAnyObjectByType<AudioListener>() == null) root.AddComponent<AudioListener>();
                driver = root.AddComponent<Driver>();
                return root;
            }
        }

        // ------------------------------------------------------------------ effects

        /// <summary>An effect by name (Resources/Audio/Sfx/name), louder or softer by `volume`, higher or lower by `pitch`.</summary>
        public static void Play(string name, float volume = 1f, float pitch = 1f)
        {
            if (volume <= 0f) return;
            if (!Effects.TryGetValue(name, out var fx)) fx = (1f, 0.05f);
            float now = Time.unscaledTime;
            if (lastPlayed.TryGetValue(name, out float t) && now - t < fx.gap) return;
            var clip = Clip(name);
            if (clip == null) return;
            lastPlayed[name] = now;
            var src = FreeSource();
            src.clip = clip;
            src.volume = Mathf.Clamp01(fx.volume * volume * EffectsVolume);
            src.pitch = pitch * (1f + ((float)rng.NextDouble() * 2f - 1f) * 0.03f);
            src.Play();
        }

        /// <summary>The button's click (for a Button's onClick).</summary>
        public static void Click() => Play("button");

        /// <summary>A button that clicks when pressed (as UIKit's do).</summary>
        public static UnityEngine.UI.Button Clicks(this UnityEngine.UI.Button b)
        {
            b.onClick.AddListener(Click);
            return b;
        }

        static AudioClip Clip(string name)
        {
            if (clips.TryGetValue(name, out var c)) return c;
            c = Resources.Load<AudioClip>("Audio/Sfx/" + name);
            if (c == null) Debug.LogWarning($"Sound: no effect '{name}' (Resources/Audio/Sfx)");
            clips[name] = c;
            return c;
        }

        /// <summary>A source not playing (a new one, up to a dozen); all busy, the one nearest its end.</summary>
        static AudioSource FreeSource()
        {
            foreach (var s in pool)
                if (!s.isPlaying) return s;
            if (pool.Count < 12)
            {
                var s = Root.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                pool.Add(s);
                return s;
            }
            AudioSource best = pool[0];
            float least = float.MaxValue;
            foreach (var s in pool)
            {
                float left = s.clip ? s.clip.length - s.time : 0f;
                if (left < least) { least = left; best = s; }
            }
            return best;
        }

        // ------------------------------------------------------------------ music

        /// <summary>The music for where one is now (Resources/Audio/Music/key; null: none): what was on fades out (and
        /// waits, paused, where it was) as this fades in, from where it was last left or from the top.</summary>
        public static void Music(string key, float fade = 1.2f)
        {
            if (key == Current) return;
            Current = key;
            fadeSeconds = Mathf.Max(0.05f, fade);
            if (key != null && !tracks.ContainsKey(key))
            {
                var clip = Resources.Load<AudioClip>("Audio/Music/" + key);
                if (clip == null) Debug.LogWarning($"Sound: no music '{key}' (Resources/Audio/Music)");
                else
                {
                    var src = Root.AddComponent<AudioSource>();
                    src.clip = clip;
                    src.loop = true;
                    src.playOnAwake = false;
                    src.spatialBlend = 0f;
                    src.priority = 0;   // (never the one cut when many sounds are going)
                    src.volume = 0f;
                    tracks[key] = new Track { Source = src, Gain = TrackLevel.TryGetValue(key, out float g) ? g : 1f };
                }
            }
            _ = Root;   // (the driver that does the fading)
            foreach (var kv in tracks)
            {
                var tr = kv.Value;
                tr.Target = kv.Key == key ? 1f : 0f;
                if (tr.Target > 0f && !tr.Source.isPlaying)
                {
                    if (tr.Started) tr.Source.UnPause();
                    else tr.Source.Play();
                    tr.Started = true;
                }
            }
        }

        /// <summary>Fades the music up and down, on the real clock (the same with the game paused).</summary>
        sealed class Driver : MonoBehaviour
        {
            void Update()
            {
                float step = Time.unscaledDeltaTime / fadeSeconds;
                foreach (var tr in tracks.Values)
                {
                    tr.Level = Mathf.MoveTowards(tr.Level, tr.Target, step);
                    tr.Source.volume = tr.Level * tr.Level * tr.Gain * MusicVolume;   // (squared: an even-sounding fade)
                    if (tr.Level <= 0f && tr.Target <= 0f && tr.Source.isPlaying) tr.Source.Pause();
                }
            }
        }
    }
}
