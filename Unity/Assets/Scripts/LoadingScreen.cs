using System;
using System.Collections;
using System.Collections.Generic;
using BianHe.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// The user's loading pictures (2026-11-29, Resources/UI/Screens): the river at sunset on the way into the scroll map
    /// (loading_map), the kitchen on the way to the stove (loading_stove). The picture fills the screen, cropped to it and
    /// never stretched (Cover); where you are going on a plaque at the top left; at the bottom "Loading…" over the kit's
    /// progress bar filling up; over the bar, as Genshin's loading does, a tip (the user's ask, 2026-11-29): a rule of the
    /// game or a piece of history (Resources/Story/tips.json), for where it leads. Under it the screen it leads to is
    /// opened (behind: its first frame's work, the scroll's tiles, hidden), then it fades away. A tap ends it sooner.
    /// </summary>
    public static class LoadingScreen
    {
        /// <summary>From the moment one starts until it has faded away.</summary>
        public static bool Showing { get; private set; }

        /// <summary>None showing (the scene starting afresh: one cut off by a reload is gone with its canvas).</summary>
        public static void Clear() => Showing = false;

        const float FadeIn = 0.2f, FadeOut = 0.3f;
        static Sprite shade;
        static JArray tips;
        static int lastTip = -1;

        /// <summary>A tip for a loading that leads to `where` (stove, map), not the one shown last: its heading (小贴士 for a
        /// rule, 你知道吗 for history) and its words; nulls when there are none. The screen shows only the words (the user,
        /// 2026-11-30: "did you know删掉，只要下面的白字").</summary>
        public static (string head, string body) Tip(string where)
        {
            if (tips == null)
            {
                var ta = Resources.Load<TextAsset>("Story/tips");
                tips = ta != null && JObject.Parse(ta.text)["tips"] is JArray a ? a : new JArray();
            }
            var pool = new List<int>();
            for (int i = 0; i < tips.Count; i++)
            {
                var w = (string)tips[i]["where"];
                if ((w == where || w == "any") && i != lastTip) pool.Add(i);
            }
            if (pool.Count == 0) return (null, null);
            int k = pool[UnityEngine.Random.Range(0, pool.Count)];
            lastTip = k;
            var t = tips[k];
            string head = Loc.T((string)t["kind"] == "rule" ? "小贴士" : "你知道吗");
            return (head, (string)t[Loc.English ? "en" : "zh"] ?? (string)t["zh"]);
        }

        /// <summary>
        /// A picture of Resources/UI/Screens filling `parent`, cropped to its shape rather than stretched; of what is
        /// cropped off, the share `below` goes from the bottom and the rest from the top (the same sideways, from the
        /// middle). A paper-coloured fill if the picture is missing.
        /// </summary>
        public static Image Cover(Transform parent, string picture, float below = 0.5f)
        {
            var s = Resources.Load<Sprite>("UI/Screens/" + picture);
            var img = UIKit.Img(parent, "Picture", s, s != null ? Color.white : UIKit.Paper, Vector2.zero, Vector2.one);
            if (s == null) return img;
            img.rectTransform.pivot = new Vector2(0.5f, below);   // (the fitter grows the box out from its pivot)
            var fit = img.gameObject.AddComponent<AspectRatioFitter>();
            fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fit.aspectRatio = s.rect.width / s.rect.height;
            return img;
        }

        /// <summary>The shortest a loading picture is held, whatever its caller asks (0 in play; -loadingvideo, a recording for
        /// an edit, holds each one longer so its tip can be read).</summary>
        public static float MinSeconds;

        /// <summary>Plays one: `picture` with `title` on its plaque; `behind` is called once it covers the screen, and the
        /// bar fills over `seconds`. Ends when it has faded away.</summary>
        public static IEnumerator Play(string picture, string title, Action behind, float seconds = 1f, float below = 0.5f)
        {
            seconds = Mathf.Max(seconds, MinSeconds);
            Showing = true;
            var canvas = UIKit.Canvas("Loading", 950);   // over every screen of the game (the demo pointer, 1000, over it)
            var group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0;
            var root = (RectTransform)canvas.transform;

            // a tap anywhere: on to the end sooner
            bool hurry = false;
            var shield = UIKit.Img(root, "Shield", null, new Color(0.12f, 0.08f, 0.05f), Vector2.zero, Vector2.one, raycast: true);
            var tap = shield.gameObject.AddComponent<Button>();
            tap.transition = Selectable.Transition.None;
            tap.onClick.AddListener(() => hurry = true);
            var pic = Cover(root, picture, below);

            // a soft shade along the bottom so the words read over any picture
            var band = UIKit.Img(root, "Shade", Shade, Color.white, Vector2.zero, new Vector2(1, 0));
            band.rectTransform.pivot = new Vector2(0.5f, 0);
            band.rectTransform.sizeDelta = new Vector2(0, 440);

            // the tip: only its words (two lines at most), no heading over them
            var (_, body) = Tip(picture.Contains("map") ? "map" : picture.Contains("stove") ? "stove" : "any");
            if (body != null)
            {
                var tb = UIKit.Rect(root, "Tip", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
                tb.sizeDelta = new Vector2(1400, 100);
                tb.anchoredPosition = new Vector2(0, 236);
                var tt = Soft(UIKit.Label(tb, body, 32, UIKit.Paper).Fit(22));
                tt.lineSpacing = 1.05f;
                if (!Loc.English) tt.SetWrapped(body);
            }

            // where you are going
            if (!string.IsNullOrEmpty(title))
            {
                var plate = UIKit.Place(root, "Where", 56, 48, 430, 96);
                UIKit.Panel(plate, UIKit.Paper);
                UIKit.Band(plate);
                UIKit.Label(plate, title, 40, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(22);
            }

            var words = UIKit.Rect(root, "Loading", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            words.sizeDelta = new Vector2(760, 48);
            words.anchoredPosition = new Vector2(0, 148);
            Soft(UIKit.Label(words, Loc.T("加载中…"), 28, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.85f)));

            var setFill = Bar(root, new Vector2(0, 95), new Vector2(760, 52));
            setFill(0);

            float t = 0;
            while (t < FadeIn)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                group.alpha = Mathf.Clamp01(t / FadeIn);
                yield return null;
            }
            group.alpha = 1;
            behind?.Invoke();   // the screen it leads to opens under the picture
            yield return null;

            // the bar as a real load goes: a quick start, a wait, the rest
            float k = 0;
            while (k < 1)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);   // (not one leap for the frame the screen behind took to open)
                var kb = UnityEngine.InputSystem.Keyboard.current;     // (Space, Enter or Esc hurries it as a tap does)
                if (kb != null && (kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame)) hurry = true;
                k = Mathf.Min(1, k + dt / Mathf.Max(0.05f, seconds) * (hurry ? 5f : 1f));
                setFill(k < 0.4f ? 0.62f * Smooth(k / 0.4f) : k < 0.62f ? 0.62f + 0.08f * (k - 0.4f) / 0.22f : 0.7f + 0.3f * Smooth((k - 0.62f) / 0.38f));
                yield return null;
            }
            setFill(1);
            yield return new WaitForSecondsRealtime(hurry ? 0.02f : 0.12f);

            group.blocksRaycasts = false;   // the screen under it is ready for taps as it fades
            t = 0;
            while (t < FadeOut)
            {
                t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);
                group.alpha = 1 - Mathf.Clamp01(t / FadeOut);
                yield return null;
            }
            var tex = pic.sprite != null ? pic.sprite.texture : null;
            UnityEngine.Object.Destroy(canvas.gameObject);
            if (tex != null) Resources.UnloadAsset(tex);
            Showing = false;
        }

        static float Smooth(float x) => x * x * (3 - 2 * x);

        /// <summary>A soft dark shadow under light words, so they read over the picture.</summary>
        static Text Soft(Text t)
        {
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0.08f, 0.05f, 0.02f, 0.85f);
            sh.effectDistance = new Vector2(2, -2);
            return t;
        }

        /// <summary>The kit's progress bar (cream track, green fill in its groove) centred `pos` above the bottom; returns
        /// what sets how full it is (0…1).</summary>
        public static Action<float> Bar(RectTransform parent, Vector2 pos, Vector2 size)
        {
            var track = UIKit.Rect(parent, "Bar", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            track.sizeDelta = size;
            track.anchoredPosition = pos;
            var tImg = track.gameObject.AddComponent<Image>();
            var tSprite = UIKit.Kit("bar_track");
            var fSprite = UIKit.Kit("bar_fill");
            float s = size.y / 50f;   // the track's art is 50 px high, its groove 13 px in from the ends, 14 from top and bottom
            if (tSprite != null && fSprite != null)
            {
                tImg.sprite = tSprite;
                tImg.type = Image.Type.Sliced;
                tImg.pixelsPerUnitMultiplier = 1 / s;
            }
            else
            {
                tImg.sprite = UIKit.Rounded;
                tImg.type = Image.Type.Sliced;
                tImg.color = UIKit.Card;
            }
            tImg.raycastTarget = false;
            float inset = 13 * s, fh = 24 * s;   // the fill's art: 24 px high, just over the groove's edges
            float room = size.x - 2 * inset;
            var fill = UIKit.Rect(track, "Fill", new Vector2(0, 0.5f), new Vector2(0, 0.5f));
            fill.pivot = new Vector2(0, 0.5f);
            fill.anchoredPosition = new Vector2(inset, 0);
            var fImg = fill.gameObject.AddComponent<Image>();
            fImg.raycastTarget = false;
            if (fSprite != null)
            {
                fImg.sprite = fSprite;
                fImg.type = Image.Type.Sliced;
                fImg.pixelsPerUnitMultiplier = 24f / fh;
            }
            else
            {
                fImg.sprite = UIKit.Rounded;
                fImg.type = Image.Type.Sliced;
                fImg.color = UIKit.Good;
            }
            return p =>
            {
                fill.sizeDelta = new Vector2(Mathf.Lerp(fh * 1.4f, room, Mathf.Clamp01(p)), fh);
                fill.gameObject.SetActive(p > 0.001f);
            };
        }

        /// <summary>Clear at the top to a soft dark at the bottom.</summary>
        static Sprite Shade
        {
            get
            {
                if (shade != null) return shade;
                const int h = 64;
                var tex = new Texture2D(1, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < h; y++)
                {
                    float a = Mathf.Pow(1 - y / (h - 1f), 1.3f) * 0.72f;   // y = 0 at the bottom
                    tex.SetPixel(0, y, new Color(0.12f, 0.08f, 0.05f, a));
                }
                tex.Apply();
                shade = Sprite.Create(tex, new Rect(0, 0, 1, h), new Vector2(0.5f, 0.5f), 100);
                return shade;
            }
        }
    }
}
