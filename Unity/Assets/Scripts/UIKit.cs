using System.Collections.Generic;
using BianHe.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// UI helpers: everything is built from code. Since 2026-11-28 it is drawn with the user's UI kit (green and gold on
    /// cream: plaques, square slots, the window frame with its cloud title tab, clouds, tassel and hills, round buttons
    /// and icons), cut into Resources/UI/Kit by Unity/Tools/ui_kit.py: Panel() and Button() pick the kit's piece by their
    /// colour's role and their size (KitSkin), Window() frames a page. Without the kit the greybox stays: one rounded
    /// 9-slice sprite in the paper-and-ink colours of the level art.
    /// </summary>
    public static class UIKit
    {
        public static readonly Color Paper = Hex("#f4ecd9");
        public static readonly Color Card = Hex("#e9dcbc");
        public static readonly Color CardDark = Hex("#d9c79d");
        public static readonly Color Ink = Hex("#4a3322");
        public static readonly Color InkSoft = Hex("#8a6d52");
        public static readonly Color Accent = Hex("#5d88b6");   // the blue of the door curtains
        public static readonly Color Good = Hex("#7d9d3f");
        public static readonly Color Fire = Hex("#e0822f");
        public static readonly Color Locked = Hex("#cfc6b3");

        static Sprite rounded;
        static Font font, fontBold;

        public static Color Hex(string s) => ColorUtility.TryParseHtmlString(s, out var c) ? c : Color.magenta;

        /// <summary>BianHe Sans (Noto Sans SC subset, bundled) so every platform, WebGL included, shows the same Chinese text.</summary>
        public static Font Font => font ??= LoadFont("Fonts/BianHeSans-Regular");
        public static Font FontBold => fontBold ??= LoadFont("Fonts/BianHeSans-Bold");

        static Font brushZh, brushEn;

        /// <summary>The brush hand the lines of the market argument are said in (the user, 2026-11-30: "中文用毛笔可爱的，英文
        /// 你选一个合适的"): BianHe Brush (马善政毛笔楷书 Ma Shan Zheng, subset) in Chinese, Caveat Brush in English; both SIL
        /// OFL (Resources/Fonts, Unity/Tools/build_brush_font.py).</summary>
        public static Font Brush => Loc.English ? brushEn ??= LoadFont("Fonts/CaveatBrush-Regular") : brushZh ??= LoadFont("Fonts/BianHeBrush-Regular");

        static Font LoadFont(string path)
        {
            var f = Resources.Load<Font>(path);
            return f != null ? f : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        static Sprite circle, halfRing, halfDisc;

        /// <summary>White disc with a soft 1-px edge (wok, glow, dots), tinted by the Image colour.</summary>
        public static Sprite Circle => circle ??= MakeSprite(128, 128, (x, y) =>
        {
            float d = Mathf.Sqrt((x - 64) * (x - 64) + (y - 64) * (y - 64));
            return Mathf.Clamp01(63.5f - d);
        });

        /// <summary>Upper half of a ring, for the 火候 gauge: use with Image.Type.Filled, Radial180, origin Bottom.</summary>
        public static Sprite HalfRing => halfRing ??= MakeSprite(256, 128, (x, y) =>
        {
            float d = Mathf.Sqrt((x - 128) * (x - 128) + y * y);
            return Mathf.Clamp01(Mathf.Min(127.5f - d, d - 80f));
        });

        /// <summary>Upper half of a disc, the same size as HalfRing: the solid face behind the gauge.</summary>
        public static Sprite HalfDisc => halfDisc ??= MakeSprite(256, 128, (x, y) =>
            Mathf.Clamp01(127.5f - Mathf.Sqrt((x - 128) * (x - 128) + y * y)));

        static Sprite MakeSprite(int w, int h, System.Func<float, float, float> alpha)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color32(255, 255, 255, (byte)(alpha(x + 0.5f, y + 0.5f) * 255));
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100);
        }

        /// <summary>A plain image with a sprite, no outline, not a raycast target unless asked.</summary>
        public static Image Img(Transform parent, string name, Sprite sprite, Color color, Vector2 anchorMin, Vector2 anchorMax,
            bool raycast = false, bool preserveAspect = false)
        {
            var rt = Rect(parent, name, anchorMin, anchorMax);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            img.preserveAspect = preserveAspect;
            return img;
        }

        /// <summary>White rounded rectangle, 9-sliced, tinted by the Image colour.</summary>
        public static Sprite Rounded
        {
            get
            {
                if (rounded != null) return rounded;
                const int size = 64, r = 20;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Max(r - x - 0.5f, x + 0.5f - (size - r)));
                    float dy = Mathf.Max(0, Mathf.Max(r - y - 0.5f, y + 0.5f - (size - r)));
                    float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
                }
                tex.SetPixels32(px);
                tex.Apply();
                rounded = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0,
                    SpriteMeshType.FullRect, new Vector4(r, r, r, r));
                return rounded;
            }
        }

        public static RectTransform Rect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Vector2 offsetMin = default, Vector2 offsetMax = default)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.offsetMin = offsetMin;
            rt.offsetMax = offsetMax;
            return rt;
        }

        /// <summary>A rect placed by its top-left corner inside a parent that is anchored top-left.</summary>
        public static RectTransform Place(Transform parent, string name, float x, float y, float w, float h)
        {
            var rt = Rect(parent, name, new Vector2(0, 1), new Vector2(0, 1));
            rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(x, -y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        public static Image Panel(RectTransform rt, Color color, bool outline = true)
        {
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Rounded;
            img.type = Image.Type.Sliced;
            img.color = color;
            if (HasKit && RoleOf(color) != Skin.None)
            {
                rt.gameObject.AddComponent<KitSkin>();   // the kit's piece for its colour and size, and again whenever either changes
                return img;
            }
            if (outline)
            {
                var o = rt.gameObject.AddComponent<Outline>();
                o.effectColor = new Color(Ink.r, Ink.g, Ink.b, 0.55f);
                o.effectDistance = new Vector2(2, -2);
            }
            return img;
        }

        public static Text Label(Transform parent, string text, int size, Color color,
            TextAnchor align = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Normal)
        {
            var rt = Rect(parent, "Text", Vector2.zero, Vector2.one, new Vector2(12, 6), new Vector2(-12, -6));
            var t = rt.gameObject.AddComponent<Text>();
            t.font = style == FontStyle.Bold ? FontBold : Font;
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = style == FontStyle.Bold ? FontStyle.Normal : style;   // real bold weight, not faked
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            t.raycastTarget = false;
            return t;
        }

        /// <summary>The text shrinks (down to min) to stay inside its box rather than run out of it: English is longer
        /// than the Chinese the boxes were sized for.</summary>
        public static Text Fit(this Text t, int min = 12)
        {
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = Mathf.Min(min, t.fontSize);
            t.resizeTextMaxSize = t.fontSize;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            if (!t.GetComponent<LineRoom>()) t.gameObject.AddComponent<LineRoom>();   // and room for one line, whatever its box
            return t;
        }

        /// <summary>
        /// A paragraph in a wrapping label laid out by the rules of Chinese type: no line begins with a closing mark
        /// (，。、；：？！）」』》” …) and none ends with an opening one (（「『《“). Unity breaks Chinese anywhere; here each
        /// such break is moved back by a line break of our own, so the mark goes down with the character next to it.
        /// Call it once the label has its size and font (each time the text changes).
        /// </summary>
        public static void SetWrapped(this Text t, string s)
        {
            t.text = s;
            if (string.IsNullOrEmpty(s) || !t.gameObject.activeInHierarchy) return;
            const string noStart = "，。、；：？！…）」』》〉”’·,.;:?!)%";
            const string noEnd = "（「『《〈“‘(";
            for (int pass = 0; pass < 16; pass++)
            {
                var text = t.text;
                var gen = t.cachedTextGenerator;
                gen.PopulateWithErrors(text, t.GetGenerationSettings(t.rectTransform.rect.size), t.gameObject);
                int brk = -1;
                var lines = gen.lines;
                for (int i = 1; i < lines.Count && brk < 0; i++)
                {
                    int at = lines[i].startCharIdx;
                    if (at <= 0 || at >= text.Length || text[at - 1] == '\n') continue;
                    if (noStart.IndexOf(text[at]) < 0 && noEnd.IndexOf(text[at - 1]) < 0) continue;
                    int j = at - 1;   // back over the closing marks, and the character before them
                    while (j > 0 && noStart.IndexOf(text[j]) >= 0) j--;
                    while (j > 0 && noEnd.IndexOf(text[j - 1]) >= 0) j--;   // an opening mark goes down with it too
                    if (j > lines[i - 1].startCharIdx) brk = j;
                }
                if (brk < 0) return;
                t.text = text.Insert(brk, "\n");
            }
        }

        public static Button Button(RectTransform rt, string text, int size, Color bg, Color fg,
            UnityEngine.Events.UnityAction onClick)
        {
            var img = Panel(rt, bg);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.highlightedColor = new Color(1.05f, 1.05f, 1.05f);
            cb.pressedColor = new Color(0.85f, 0.85f, 0.85f);
            b.colors = cb;
            if (!string.IsNullOrEmpty(text))
            {
                var words = Readable(Label(rt, text, size, fg).Fit(Mathf.Max(12, size / 2)), bg);
                words.gameObject.AddComponent<OneLine>();
                if (rt.GetComponent<KitSkin>() is { } skin)
                {
                    skin.Words = words.rectTransform;   // between the piece's ends
                    skin.Restyle();
                }
            }
            b.Clicks();   // (a quiet click: the user, 2026-12-01: "按钮声可以声音小一点")
            if (onClick != null) b.onClick.AddListener(onClick);
            return b;
        }

        // ------------------------------------------------------------------ the UI kit (the user's art, 2026-11-28)

        static readonly Dictionary<string, Sprite> kitSprites = new();
        static JObject kitMeta;

        /// <summary>A sprite of the UI kit (Resources/UI/Kit), with its 9-slice borders from kit.json; null without the kit.</summary>
        public static Sprite Kit(string name)
        {
            if (kitSprites.TryGetValue(name, out var s)) return s;
            if (kitMeta == null)
            {
                var ta = Resources.Load<TextAsset>("UI/Kit/kit");
                kitMeta = ta != null ? JObject.Parse(ta.text) : new JObject();
            }
            var tex = Resources.Load<Texture2D>("UI/Kit/" + name);
            if (tex != null)
            {
                var b = kitMeta["sprites"]?[name]?["border"];
                var border = b != null ? new Vector4((float)b[0], (float)b[1], (float)b[2], (float)b[3]) : Vector4.zero;
                s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100, 0, SpriteMeshType.FullRect, border);
                s.name = name;
            }
            kitSprites[name] = s;
            return s;
        }

        /// <summary>The kit's data for one of its sprites (size, borders; where a window decoration sits).</summary>
        public static JToken KitInfo(string name) => Kit(name) != null ? kitMeta["sprites"]?[name] : null;

        public static bool HasKit => Kit("plaque") != null;

        /// <summary>What a colour stands for in the kit: cream paper (plaques, slots), yellow (the main actions), green (the
        /// other actions, the old blue included), grey (locked); none for the dark, the see-through and the time portal's
        /// purple, which stay as they were.</summary>
        public enum Skin { None, Cream, Yellow, Green, Blue, Grey }

        public static Skin RoleOf(Color c)
        {
            if (c.a < 0.5f) return Skin.None;
            if (Mathf.Abs(c.r - Locked.r) + Mathf.Abs(c.g - Locked.g) + Mathf.Abs(c.b - Locked.b) < 0.02f) return Skin.Grey;
            Color.RGBToHSV(c, out float h, out float s, out float v);
            if (v < 0.5f) return Skin.None;
            if (s < 0.2f || (s < 0.45f && h < 0.17f)) return Skin.Cream;   // paper, cards, white, light wood, the warm creams
            if (h < 0.15f || h > 0.95f) return Skin.Yellow;                // orange, the fire
            if (h > 0.65f) return Skin.None;                               // purple: the time portal's own colour
            return h > 0.45f ? Skin.Blue : Skin.Green;                     // the old blue (as green, but gold-rimmed in a square box)
        }

        /// <summary>The colour a kit piece is drawn in for a colour asked for: the creams as a shade of the kit's own cream
        /// (Card a little darker than Paper, wood warmer), the yellow and green as they are; the alpha kept.</summary>
        public static Color TintFor(Skin role, Color c) => role switch
        {
            Skin.Cream => new Color(Mathf.Min(1, c.r / Paper.r), Mathf.Min(1, c.g / Paper.g), Mathf.Min(1, c.b / Paper.b), c.a),
            Skin.Grey => new Color(0.8f, 0.8f, 0.78f, c.a),
            _ => new Color(1, 1, 1, c.a),
        };

        /// <summary>A button's words kept readable on the kit's piece: dark on the yellow, a soft shadow under light words on
        /// the green.</summary>
        static Text Readable(Text t, Color bg)
        {
            if (!HasKit) return t;
            var role = RoleOf(bg);
            bool light = t.color.grayscale > 0.6f;
            if (role == Skin.Yellow && light) t.color = Ink;
            else if ((role == Skin.Green || role == Skin.Blue) && light)
            {
                var sh = t.gameObject.AddComponent<Shadow>();
                sh.effectColor = new Color(0.16f, 0.24f, 0.1f, 0.6f);
                sh.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return t;
        }

        /// <summary>
        /// A page framed as in the kit: the green and gold frame, 9-sliced, and on it at their own size the decorations
        /// cut from the kit's big panel: the hills at the bottom left, the tassel down the right side (when the page is
        /// tall enough), a cloud at each top corner, and the cloud title tab at the top centre (the hills, the tassel and the
        /// tab each can be left off: a box full of words). Returns the tab's slot for the title (null with no tab, or
        /// without the kit). Call it before filling the page: the decorations are its first
        /// children, under what follows.
        /// </summary>
        public static RectTransform Window(RectTransform page, bool tab = true, bool tassel = true, bool hills = true)
        {
            if (!HasKit) return null;
            var skin = page.GetComponent<KitSkin>();
            if (skin == null && page.GetComponent<Image>() is { } im)
            {
                im.sprite = Kit("frame");
                im.type = Image.Type.Sliced;
                im.color = new Color(1, 1, 1, im.color.a);
            }
            else if (skin != null)
            {
                skin.Variant = "frame";
                skin.Restyle();
            }
            foreach (var o in page.GetComponents<Outline>()) Object.Destroy(o);
            if (hills) Deco(page, "frame_hills");
            if (tassel && page.rect.height >= 420) Deco(page, "frame_tassel");
            Deco(page, "frame_cloud_l");
            Deco(page, "frame_cloud_r");
            if (!tab) return null;
            var t = Deco(page, "frame_tab");
            // the title on the tab's yellow dome, over the frame's top band
            return Rect(t, "Title", new Vector2(0, 1), new Vector2(1, 1), new Vector2(34, -96), new Vector2(-34, -16));
        }

        /// <summary>One of the window's decorations, where kit.json puts it against the frame's sides.</summary>
        static RectTransform Deco(RectTransform page, string name)
        {
            var s = Kit(name);
            var info = KitInfo(name);
            var img = Img(page, name, s, Color.white, Vector2.zero, Vector2.zero);
            var rt = img.rectTransform;
            rt.sizeDelta = new Vector2(s.rect.width, s.rect.height);
            float ox = (float)info["offset"][0], oy = (float)info["offset"][1];   // (in the picture's pixels, y down)
            switch ((string)info["at"])
            {
                case "top":
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1);
                    rt.anchoredPosition = new Vector2(0, -oy);
                    break;
                case "topleft":
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 1);
                    rt.anchoredPosition = new Vector2(ox, -oy);
                    break;
                case "topright":
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(1, 1);
                    rt.anchoredPosition = new Vector2(ox, -oy);
                    break;
                default:   // bottomleft
                    rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0, 0);
                    rt.anchoredPosition = new Vector2(ox, -oy);
                    break;
            }
            return rt;
        }

        /// <summary>A window's title on its cloud tab (or, without the kit, in the slot it had before), on one line inside
        /// the tab's dome: the tab drawn bigger when the title is too long for it (the English), see TabTitle.</summary>
        public static Text Title(RectTransform tabSlot, RectTransform fallback, string text, int size)
        {
            if (tabSlot != null)
            {
                var t = Label(tabSlot, text, Mathf.Min(size, 42), Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.gameObject.AddComponent<TabTitle>();
                return t;
            }
            return Label(fallback, text, size, Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(Mathf.Max(20, size / 2));
        }

        /// <summary>The cloud tab a window's title is on (its slot from Window) drawn `k` times its size, its foot kept on the
        /// frame where it was: more room for a long title at a readable size.</summary>
        public static void WidenTab(RectTransform tabSlot, float k = 1.3f)
        {
            if (tabSlot == null || !(tabSlot.parent is RectTransform tab) || tab.name != "frame_tab" || tab.sizeDelta.x > 300) return;
            float foot = tab.anchoredPosition.y - tab.sizeDelta.y;   // (the tab hangs from its top edge)
            tab.sizeDelta *= k;
            tab.anchoredPosition = new Vector2(tab.anchoredPosition.x, foot + tab.sizeDelta.y);
            tabSlot.offsetMin = new Vector2(34, -96) * k;
            tabSlot.offsetMax = new Vector2(-34, -16) * k;
        }

        /// <summary>How wide a label's text is on one line at its full size, in canvas units.</summary>
        public static float Width(Text t, string text)
        {
            var s = t.GetGenerationSettings(Vector2.zero);
            s.scaleFactor = 1;
            s.resizeTextForBestFit = false;
            s.fontSize = t.resizeTextForBestFit && t.resizeTextMaxSize > 0 ? t.resizeTextMaxSize : t.fontSize;
            s.horizontalOverflow = HorizontalWrapMode.Overflow;
            s.verticalOverflow = VerticalWrapMode.Overflow;
            return t.cachedTextGeneratorForLayout.GetPreferredWidth(text ?? "", s);
        }

        /// <summary>How tall a label's text is at `size`, its lines unbroken but its own, in canvas units.</summary>
        public static float Height(Text t, string text, int size)
        {
            var s = t.GetGenerationSettings(Vector2.zero);
            s.scaleFactor = 1;
            s.resizeTextForBestFit = false;
            s.fontSize = size;
            s.horizontalOverflow = HorizontalWrapMode.Overflow;
            s.verticalOverflow = VerticalWrapMode.Overflow;
            return t.cachedTextGeneratorForLayout.GetPreferredHeight(text ?? "", s);
        }

        /// <summary>A label on a kit plaque (its parent panel, or the one above that) kept between the plaque's curled ends,
        /// and on one line where it fits at `least` of its size or more (OneLine).</summary>
        public static Text Between(this Text t, float least = 0.72f)
        {
            var one = t.GetComponent<OneLine>();
            if (one == null) one = t.gameObject.AddComponent<OneLine>();
            one.Least = least;
            var up = t.transform.parent;
            var skin = up != null ? up.GetComponent<KitSkin>() : null;
            if (skin == null && up != null && up.parent != null) skin = up.parent.GetComponent<KitSkin>();
            if (skin != null && skin.Variant != "frame")
            {
                skin.Words = t.rectTransform;
                skin.Restyle();
            }
            return t;
        }

        /// <summary>The kit's round ✕ on a window's top-right corner (the corner's cloud makes way for it); without the kit,
        /// the 关上 button it replaces.</summary>
        public static Button CloseButton(RectTransform page, UnityEngine.Events.UnityAction onClick)
        {
            var rt = Rect(page, "Close", new Vector2(1, 1), new Vector2(1, 1));
            if (!HasKit)
            {
                rt.pivot = new Vector2(1, 1);
                rt.anchoredPosition = new Vector2(-24, -24);
                rt.sizeDelta = new Vector2(150, 80);
                return Button(rt, Loc.T("关上"), 34, Card, Ink, onClick);
            }
            var cloud = page.Find("frame_cloud_r");
            if (cloud) cloud.gameObject.SetActive(false);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(-34, -30);
            rt.sizeDelta = new Vector2(82, 82);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = Kit("icon_close");
            img.preserveAspect = true;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = img;
            var cb = b.colors;
            cb.highlightedColor = new Color(1.05f, 1.05f, 1.05f);
            cb.pressedColor = new Color(0.85f, 0.85f, 0.85f);
            b.colors = cb;
            b.Clicks();
            b.onClick.AddListener(onClick);
            return b;
        }

        /// <summary>A kit picture (an icon, the pouch, a ribbon) in a box, its own shape kept; null without the kit.</summary>
        public static Image Icon(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            var s = Kit(name);
            if (s == null) return null;
            var img = Img(parent, name, s, Color.white, anchor, anchor, false, true);
            img.rectTransform.pivot = anchor;
            img.rectTransform.anchoredPosition = pos;
            img.rectTransform.sizeDelta = size;
            return img;
        }

        /// <summary>A panel drawn as the kit's banded plaque (cream in a green band: the HUD's plates and bars).</summary>
        public static void Band(RectTransform rt)
        {
            if (rt.GetComponent<KitSkin>() is { } k) { k.Variant = "plaque_band"; k.Restyle(); }
        }

        /// <summary>The banded plaque with the kit's lotus on its top edge (the shop's level plate).</summary>
        public static void Crown(RectTransform rt, float scale = 0.6f)
        {
            Band(rt);
            var s = Kit("lotus");
            if (s == null) return;
            var img = Img(rt, "Lotus", s, Color.white, new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            img.rectTransform.pivot = new Vector2(0.5f, 0);
            img.rectTransform.sizeDelta = new Vector2(s.rect.width, s.rect.height) * scale;
            img.rectTransform.anchoredPosition = new Vector2(0, -10 * scale);
        }

        public static Canvas Canvas(string name, int order)
        {
            var go = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var c = go.GetComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = order;
            var s = go.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1920, 1080);
            s.matchWidthOrHeight = 0.5f;
            return c;
        }
    }
}
