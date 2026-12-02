using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// For a recording of the demo: a mouse pointer drawn over the game, an arrow like the editor's own, that glides to
    /// what the demo is about to tap and shows each click with a ring, so that the video reads like someone playing.
    /// Positions are in screen pixels; it takes no input itself.
    /// </summary>
    public class DemoPointer : MonoBehaviour
    {
        const float Height = 46f;   // pixels: the system arrow at 150 % display scaling

        RectTransform arrow;
        readonly Image[] rings = new Image[3];
        int nextRing;
        float pressed;              // the arrow pressed down until then

        /// <summary>Where the arrow's tip is.</summary>
        public Vector2 Pos { get; private set; }

        /// <summary>Whether the arrow shows (a chapter card or a camera tour has none).</summary>
        public bool Visible { set => arrow.gameObject.SetActive(value && !Hidden); }

        /// <summary>No arrow and no click rings at all (-nopointer: clips for an edit, 2026-12-01), the demo playing as ever.</summary>
        public static bool Hidden;

        public static DemoPointer Create(Vector2 start)
        {
            var p = new GameObject("DemoPointer").AddComponent<DemoPointer>();
#if UNITY_EDITOR
            p.gameObject.hideFlags |= HideFlags.HideInHierarchy;   // a recording of the editor shows the game's own things only
#endif
            p.Build(start);
            return p;
        }

        void Build(Vector2 start)
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;   // over every screen of the game
            var scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = 1f;
            var ring = RingSprite();
            for (int i = 0; i < rings.Length; i++)
            {
                rings[i] = UIKit.Img(transform, "Click" + i, ring, Color.clear, Vector2.zero, Vector2.zero);
                rings[i].rectTransform.sizeDelta = Vector2.zero;
            }
            var sprite = ArrowSprite();
            var img = UIKit.Img(transform, "Arrow", sprite, Color.white, Vector2.zero, Vector2.zero);
            arrow = img.rectTransform;
            arrow.pivot = new Vector2(TipX, 1f - TipY);   // the tip, where it points
            arrow.sizeDelta = new Vector2(Height * sprite.rect.width / sprite.rect.height, Height);
            Pos = start;
            Place();
            if (Hidden) arrow.gameObject.SetActive(false);
        }

        void Place() => arrow.anchoredPosition = Pos;

        void Update()
        {
            arrow.localScale = Vector3.one * (Time.time < pressed ? 0.86f : 1f);
            Place();
        }

        /// <summary>Glides to a point, a little curved and eased as a hand moves a mouse (by its distance when no time is given).</summary>
        public IEnumerator MoveTo(Vector2 to, float seconds = -1f)
        {
            Vector2 from = Pos;
            float d = Vector2.Distance(from, to);
            if (d < 0.5f) yield break;
            if (seconds < 0) seconds = Mathf.Clamp(0.22f + d / 2600f, 0.22f, 0.7f);
            var side = new Vector2(-(to - from).y, (to - from).x) / d;
            float bow = d * 0.06f * (from.x < to.x ? 1 : -1);
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float u = t / seconds, e = u * u * u * (u * (u * 6 - 15) + 10);   // smootherstep
                Pos = Vector2.Lerp(from, to, e) + side * (bow * Mathf.Sin(Mathf.PI * e));
                Place();
                yield return null;
            }
            Pos = to;
            Place();
        }

        /// <summary>A click where it is: the arrow pressed and a ring going out from the tip.</summary>
        public void Click()
        {
            pressed = Time.time + 0.12f;
            if (!Hidden) StartCoroutine(Ripple(rings[nextRing++ % rings.Length], Pos));
        }

        /// <summary>Glides there, waits a moment and clicks (then `action`, the tap itself), and lingers a moment.</summary>
        public IEnumerator ClickAt(Vector2 at, Action action = null, float settle = 0.12f, float linger = 0.16f)
        {
            yield return MoveTo(at);
            yield return new WaitForSeconds(settle);
            Click();
            action?.Invoke();
            yield return new WaitForSeconds(linger);
        }

        /// <summary>A drag from where it is to `to`: pressed the whole way; `moved(from, to)` each frame (the view panned under it).</summary>
        public IEnumerator Drag(Vector2 to, float seconds, Action<Vector2, Vector2> moved)
        {
            Vector2 from = Pos;
            pressed = float.MaxValue;
            yield return new WaitForSeconds(0.1f);
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / seconds), e = u * u * (3 - 2 * u);
                var p = Vector2.Lerp(from, to, e);
                moved?.Invoke(Pos, p);
                Pos = p;
                Place();
                yield return null;
            }
            moved?.Invoke(Pos, to);
            Pos = to;
            Place();
            yield return new WaitForSeconds(0.08f);
            pressed = 0;
        }

        IEnumerator Ripple(Image ring, Vector2 at)
        {
            var rt = ring.rectTransform;
            rt.anchoredPosition = at;
            for (float t = 0; t < 0.42f; t += Time.deltaTime)
            {
                float u = t / 0.42f;
                rt.sizeDelta = Vector2.one * Mathf.Lerp(14f, 74f, 1 - (1 - u) * (1 - u));
                ring.color = new Color(1f, 0.6f, 0.12f, 0.9f * (1 - u));
                yield return null;
            }
            ring.color = Color.clear;
        }

        /// <summary>Screen pixels of a point of a UI rect (its middle by default) on an overlay canvas.</summary>
        public static Vector2 Of(RectTransform rt, float u = 0.5f, float v = 0.5f) =>
            RectTransformUtility.WorldToScreenPoint(null, rt.TransformPoint(Rect.NormalizedToPoint(rt.rect, new Vector2(u, v))));

        // ------------------------------------------------------------------ the pictures

        // the arrow's outline in its own units, tip at the origin, y down (the shape of the standard pointer)
        static readonly Vector2[] Shape =
        {
            new(0, 0), new(0, 16.6f), new(4.1f, 12.9f), new(6.9f, 19.3f), new(9.5f, 18.2f), new(6.7f, 11.9f), new(11.9f, 11.9f),
        };
        const float Unit = 4.2f, Pad = 4f;                       // texture pixels per unit, and the margin
        const int TexW = 64, TexH = 96;
        static float TipX => Pad / TexW;
        static float TipY => Pad / TexH;

        static Sprite arrowSprite, ringSprite;

        /// <summary>The arrow: white with a black edge and a soft shadow, drawn 4×4 supersampled.</summary>
        static Sprite ArrowSprite()
        {
            if (arrowSprite) return arrowSprite;
            var px = new Color[TexW * TexH];
            const int ss = 4;
            for (int y = 0; y < TexH; y++)
            for (int x = 0; x < TexW; x++)
            {
                float white = 0, black = 0, shadow = 0;
                for (int sy = 0; sy < ss; sy++)
                for (int sx = 0; sx < ss; sx++)
                {
                    // texture rows run bottom up; the shape's y runs down from the tip
                    var q = new Vector2((x + (sx + 0.5f) / ss - Pad) / Unit, (TexH - 1 - y + (sy + 0.5f) / ss - Pad) / Unit);
                    float d = EdgeDistance(q);
                    if (Inside(q)) { if (d > 0.85f) white++; else black++; }
                    var s = q - new Vector2(0.55f, 0.75f);
                    shadow += Inside(s) ? 1f : Mathf.Clamp01(1f - EdgeDistance(s) / 1.1f) * 0.6f;
                }
                float n = ss * ss;
                white /= n; black /= n; shadow = shadow / n * 0.32f;
                float a = white + black;
                var c = a > 0 ? new Color(white / a, white / a, white / a) : Color.black;
                // the arrow over its shadow
                float outA = a + shadow * (1 - a);
                var outC = outA > 0 ? (c * a) / outA : Color.black;
                outC.a = outA;
                px[y * TexW + x] = outC;
            }
            var tex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels(px);
            tex.Apply();
            return arrowSprite = Sprite.Create(tex, new Rect(0, 0, TexW, TexH), new Vector2(TipX, 1f - TipY), 100);
        }

        static Sprite RingSprite()
        {
            if (ringSprite) return ringSprite;
            const int s = 128;
            var px = new Color32[s * s];
            for (int y = 0; y < s; y++)
            for (int x = 0; x < s; x++)
            {
                float d = Mathf.Sqrt((x + 0.5f - 64) * (x + 0.5f - 64) + (y + 0.5f - 64) * (y + 0.5f - 64));
                float a = Mathf.Clamp01(Mathf.Min(63.5f - d, d - 52f));
                px[y * s + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply();
            return ringSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), 100);
        }

        static bool Inside(Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = Shape.Length - 1; i < Shape.Length; j = i++)
                if ((Shape[i].y > p.y) != (Shape[j].y > p.y) &&
                    p.x < (Shape[j].x - Shape[i].x) * (p.y - Shape[i].y) / (Shape[j].y - Shape[i].y) + Shape[i].x)
                    inside = !inside;
            return inside;
        }

        static float EdgeDistance(Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0, j = Shape.Length - 1; i < Shape.Length; j = i++)
            {
                Vector2 a = Shape[j], b = Shape[i], ab = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
                best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
            }
            return best;
        }
    }
}
