using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 讲价 as an argument on a plane of its own, in the manner of 逆转裁判 (the user, 2026-11-30, with concept.jpg: "两个人物
    /// 立绘在两边，然后头旁边有三个气泡，然后进入吵架时进入另一个平面进行砍价，背景是店铺，后面有人群。看他俩吵架，然后
    /// 人物吵赢了对对面会有受击效果，就是立绘震动"). The rules are HaggleDuel's; this shows them and asks them:
    ///   · behind, the shop straight on with a crowd come to watch (MarketStreet draws it); in front, oneself big on the left
    ///     and the keeper big on the right: the user's 立绘 (the main character, the three keepers: Unity/Tools/portraits.py),
    ///     breathing, hopping as they speak (a keeper not drawn yet, the street's paper figure, drawn live);
    ///   · what is said, in a brush hand (UIKit.Brush);
    ///   · beside one's head three bubbles, what one may say: at first the prices one may name, then 话术 of the three kinds
    ///     (理 情 势); the keeper's 漏洞 by his head (the kind of talk that hits him double);
    ///   · what is said, in the box along the bottom with the speaker's name on its edge;
    ///   · one's 耐心 top left, his 底线 top right, the price between them (his and one's offer), 再出价 and 就这个价;
    ///   · a hit shakes the one it lands on (his figure when one's words find his 漏洞, one's own when his retort stings), and
    ///     the crowd stirs; an offer far too low may give one a flash of inspiration, a new 话术 drawn by luck (the die's, unseen:
    ///     "掷骰子环节就不要了，就保留骰子底层逻辑的随机刷新就行");
    ///   · the bubbles cut paper as in 燕云十六声's 话术 (a flat white sheet cut to an irregular polygon, blunt corners, a short
    ///     tail: the comic's jagged ones were "太尖了"), the box along the bottom and the names on it plain ("人物对话框 …
    ///     长方形或者没有装饰物的").
    /// </summary>
    public class HaggleScreen : MonoBehaviour
    {
        const float SW = 1920, SH = 1080;
        static readonly Color ReasonC = UIKit.Hex("#5d88b6"), HeartC = UIKit.Hex("#c4697f"), PressureC = UIKit.Hex("#d9772f");
        static readonly Color Gold = UIKit.Hex("#e8b84a"), Hurt = UIKit.Hex("#c8452f");
        const float HisX = 1500, HisY = 122, OwnX = 320, OwnY = 132;   // where the numbers rise: over his head, over one's own
        static readonly Vector2 OwnPicAt = new(10, 236), HisPicAt = new(1350, 236), PicSize = new(560, 790);   // (a paper figure)
        // a 立绘: its 1400 square canvas in a 980 square frame, its foot under the box along the bottom; oneself toward the
        // left edge, the keeper toward the right
        const float Frame = 980;
        static readonly Vector2 OwnFrameAt = new(-170, 120), HisFrameAt = new(1000, 120);

        Canvas canvas;
        RectTransform root, bubbleRow, gapBadge, textBox, namePlate, resultBox, floaters;
        RawImage backdrop;
        Image flash, gapImage;
        Text speaker, line, tip, gapText, priceText, resolveNum, patienceNum, resolveName, resultTitle,
             resultNote, reofferLabel, takeLabel;
        RectTransform resolveFill, patienceFill;
        Image resolveImg;
        float resolveTrack, patienceTrack, resolveShown = 1, patienceShown = 1;
        float healGlow;    // his bar flashing green as it fills back (DigIn), 1 → 0
        static readonly Color DugInC = UIKit.Hex("#9e2f1c");   // his bar once he has dug in: a deeper red
        Button reofferBtn, takeBtn;
        Coroutine typing;

        /// <summary>One of the two arguing: a 立绘 in its frame, or a paper figure drawn live from the little stage; it
        /// breathes, hops as it speaks, shakes when a word hits it.</summary>
        sealed class Side
        {
            public RectTransform Slot, Body;
            public RawImage Pic;
            public Camera Cam;              // (the paper figure's)
            public Vector3 At;              // (where on the stage it stands)
            public PaperPuppet Fig;
            public bool OnRight;
            public float TalkAt = -9f, Phase;
            public Vector2 Shake;
        }

        Side ownSide, hisSide;

        // the little stage a paper figure is drawn from (far off, out of every other camera's way)
        static readonly Vector3 StageAt = new(2000f, 0f, 2000f);
        Transform stage;
        readonly System.Random rng = new();

        HaggleDuel duel;
        string vendorName, keeper;
        float hisVoice = 1f;   // the keeper's pitch (Voice)
        bool her;            // the keeper a woman: 她 in what is said of her (she, her in the English)

        string He(string zh) => her ? zh.Replace("他", "她") : zh;
        bool busy, hitting;
        public bool IsOpen { get; private set; }

        /// <summary>Over (or left): the duel as it ended (Result None if one left before saying a word) and whether one
        /// wants to see the goods now.</summary>
        public event Action<HaggleDuel, bool> Closed;

        /// <summary>A hit landed (+1 one's own words on him, −1 his on one): the crowd stirs.</summary>
        public event Action<int> Cheer;

        public static HaggleScreen Make()
        {
            var go = new GameObject("HaggleScreen");
            var s = go.AddComponent<HaggleScreen>();
            s.Build();
            return s;
        }

        /// <summary>One of the cut-paper pieces (Unity/Tools/paper_bubbles.py: Resources/UI/Paper).</summary>
        static Sprite Paper(string name) => Resources.Load<Sprite>("UI/Paper/" + name);

        int laying;                                                     // the bubble being made (its shape of the three)
        static readonly float[] Tilts = { -1.4f, 1.0f, -0.7f };          // each laid a little askew, as cut paper is

        // ------------------------------------------------------------------ building

        static RectTransform P(Transform parent, string name, float x, float y, float w, float h) => UIKit.Place(parent, name, x, y, w, h);

        void Build()
        {
            canvas = UIKit.Canvas("Haggle", 20);
            var bd = new GameObject("Backdrop", typeof(RectTransform));
            bd.transform.SetParent(canvas.transform, false);
            backdrop = bd.AddComponent<RawImage>();
            var br = backdrop.rectTransform;
            br.anchorMin = Vector2.zero;
            br.anchorMax = Vector2.one;
            br.offsetMin = br.offsetMax = Vector2.zero;
            backdrop.raycastTarget = true;
            root = UIKit.Rect(canvas.transform, "Root", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            root.sizeDelta = new Vector2(SW, SH);
            BuildCrowd();
            Cheer += how =>
            {   // a point scored sets the onlookers off: a jump running along them, twice for a big one (a 漏洞 hit, a deal)
                crowdCheerAt = Time.time;
                crowdBig = how > 0;
                crowdCheerHeight = how > 0 ? 34f : 24f;
                crowdExcite = 1f;
            };

            ownSide = MakeSide("Self", false, new Vector3(4f, 0f, 0f), 1.1f);
            hisSide = MakeSide("Seller", true, Vector3.zero, 0.3f);
            BuildTop();
            bubbleRow = P(root, "Bubbles", 0, 0, SW, SH);
            gapBadge = P(root, "Gap", 1000, 178, 290, 62);   // (by his head, on the inner side; room inside the plate's ends)
            gapImage = gapBadge.gameObject.AddComponent<Image>();
            var gp = Paper("plate");
            gapImage.sprite = gp ?? UIKit.Rounded;
            gapImage.type = gp ? Image.Type.Simple : Image.Type.Sliced;
            gapImage.raycastTarget = false;
            var go = gapBadge.gameObject.AddComponent<Outline>();
            go.effectColor = new Color(1, 0.96f, 0.86f, 0.9f);
            go.effectDistance = new Vector2(2, -2);
            gapText = UIKit.Label(gapBadge, "", 27, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(14);
            BuildTextBox();
            floaters = UIKit.Rect(root, "Floaters", Vector2.zero, Vector2.one);
            BuildResult();
            flash = UIKit.Img(canvas.transform, "Flash", null, new Color(1, 1, 1, 0), Vector2.zero, Vector2.one);
            BuildStage();
            canvas.gameObject.SetActive(false);
        }

        Side MakeSide(string name, bool right, Vector3 at, float phase)
        {
            var s = new Side { OnRight = right, At = at, Phase = phase };
            s.Slot = P(root, name, 0, 0, Frame, Frame);
            s.Body = UIKit.Rect(s.Slot, "Body", Vector2.zero, Vector2.one);
            s.Body.pivot = new Vector2(0.5f, 0f);   // (it breathes and hops from its foot)
            s.Pic = s.Body.gameObject.AddComponent<RawImage>();
            s.Pic.raycastTarget = false;
            return s;
        }

        /// <summary>A 立绘 (Resources/UI/Portraits), or null.</summary>
        static Texture2D Portrait(string key) => string.IsNullOrEmpty(key) ? null : Resources.Load<Texture2D>("UI/Portraits/" + key);

        /// <summary>Drawn facing right (the butcher, the little girl): on the right they are turned round, to face one.</summary>
        static bool FacesRight(string key) => key is "butcher" or "girl";

        /// <summary>
        /// Where a 立绘 stands: its frame's top-left and size. The little girl is drawn down past her waist, and is shown so
        /// (the user, 2026-11-30: "小女孩那个可以放到腰部以下，因为我画了"): smaller and higher than the others, her sash and
        /// its ends above the box (the drawing's foot, at 1364 of its 1400, just under it).
        /// </summary>
        static (Vector2 at, float size) FrameOf(string key, bool right) => key switch
        {
            "girl" => (new Vector2(1093, 56), 817f),
            _ => (right ? HisFrameAt : OwnFrameAt, Frame),
        };

        /// <summary>Who stands on a side: the 立绘 `key` if there is one (turned round if `turn`), else the street's paper
        /// figure.</summary>
        void SetSide(Side s, string key, string look, bool turn)
        {
            var portrait = Portrait(key);
            s.Fig?.Destroy();
            s.Fig = null;
            s.Shake = Vector2.zero;
            s.TalkAt = -9f;
            s.Pic.color = Color.white;
            if (portrait != null)
            {
                s.Pic.texture = portrait;
                s.Pic.uvRect = turn ? new Rect(1, 0, -1, 1) : new Rect(0, 0, 1, 1);
                var (at, size) = FrameOf(key, s.OnRight);
                Place(s.Slot, at, size, size);
                s.Cam.enabled = false;
            }
            else
            {
                s.Fig = PaperPuppet.Make(look, s.OnRight ? "Seller" : "Self", stage, GuestViews.BlobShadow);
                s.Pic.texture = s.Cam.targetTexture;
                s.Pic.uvRect = new Rect(0, 0, 1, 1);
                Place(s.Slot, s.OnRight ? HisPicAt : OwnPicAt, PicSize.x, PicSize.y);
                s.Cam.enabled = true;
            }
        }

        static void Place(RectTransform rt, Vector2 at, float w, float h)
        {
            rt.anchoredPosition = new Vector2(at.x, -at.y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>What is said, in the brush hand (UIKit.Brush), at its size for the language (Caveat Brush runs smaller).</summary>
        static Text Brush(Text t, int zh, int en)
        {
            t.font = UIKit.Brush;
            t.fontStyle = FontStyle.Normal;
            t.fontSize = Loc.English ? en : zh;
            if (t.resizeTextForBestFit) t.resizeTextMaxSize = t.fontSize;
            return t;
        }

        void BuildTop()
        {
            // one's 耐心 (top left), his 底线 (top right), the price between, the two price buttons under it
            var own = P(root, "Patience", 30, 22, 640, 70);
            UIKit.Panel(own, UIKit.Card);
            UIKit.Band(own);
            (patienceFill, patienceNum, patienceTrack, _) = Bar(own, Loc.T("耐心"), UIKit.Good, true);
            var his = P(root, "Resolve", 1170, 22, 640, 70);
            UIKit.Panel(his, UIKit.Card);
            UIKit.Band(his);
            (resolveFill, resolveNum, resolveTrack, resolveName) = Bar(his, "", UIKit.Fire, false);
            resolveImg = resolveFill.GetComponent<Image>();
            var price = P(root, "Price", 700, 14, 450, 84);
            UIKit.Panel(price, UIKit.Card);
            UIKit.Band(price);
            priceText = Inset(price, 48, 32, UIKit.Ink);
            var rb = P(root, "Reoffer", 716, 106, 206, 62);
            reofferBtn = UIKit.Button(rb, Loc.T("再出价"), 26, UIKit.Accent, Color.white, () => { if (!busy && duel != null && !duel.Over) ShowPrices(); });
            reofferLabel = rb.GetComponentInChildren<Text>();
            var tb = P(root, "Take", 930, 106, 206, 62);
            takeBtn = UIKit.Button(tb, Loc.F("按 {0} 文成交", 100), 24, UIKit.Card, UIKit.Ink, () => { if (!busy) Take(); });
            takeLabel = tb.GetComponentInChildren<Text>();
            var close = P(root, "Close", 1826, 26, 66, 66);
            var ci = close.gameObject.AddComponent<Image>();
            var cs = UIKit.Kit("icon_close");
            ci.sprite = cs ?? UIKit.Circle;
            ci.color = cs ? Color.white : UIKit.Card;
            ci.preserveAspect = true;
            var cb = close.gameObject.AddComponent<Button>();
            cb.targetGraphic = ci;
            cb.Clicks().onClick.AddListener(() => { if (!busy) Leave(); });
        }

        /// <summary>A bar on a plaque: its name, the kit's track filled, its numbers.</summary>
        (RectTransform fill, Text num, float width, Text name) Bar(RectTransform parent, string label, Color c, bool kitFill)
        {
            const float nameW = 210, numW = 86;
            float w = parent.sizeDelta.x - 70;
            var lab = P(parent, "Name", 36, 10, nameW, 50);
            var name = UIKit.Label(lab, label, 26, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(14);
            float tw = w - nameW - numW;
            var trackRt = P(parent, "Track", 36 + nameW, 12, tw, 46);
            var trackSprite = UIKit.Kit("bar_track");
            var ti = UIKit.Img(trackRt, "Shape", trackSprite ?? UIKit.Rounded, trackSprite ? Color.white : UIKit.CardDark, Vector2.zero, Vector2.one);
            ti.type = Image.Type.Sliced;
            var fillSprite = kitFill ? UIKit.Kit("bar_fill") : null;
            var fill = P(trackRt, "Fill", 18, 12, tw - 36, 22);
            var fi = fill.gameObject.AddComponent<Image>();
            fi.sprite = fillSprite ?? UIKit.Rounded;
            fi.type = Image.Type.Sliced;
            fi.color = fillSprite ? Color.white : c;
            fi.raycastTarget = false;
            var n = P(parent, "Num", 36 + nameW + tw + 4, 10, numW, 50);
            var num = UIKit.Label(n, "", 26, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(14);
            return (fill, num, tw - 36, name);
        }

        /// <summary>Words on a plaque, kept in from its curled ends and made smaller rather than run out of it.</summary>
        static Text Inset(RectTransform plaque, float inset, int size, Color c)
        {
            var box = UIKit.Rect(plaque, "Words", Vector2.zero, Vector2.one, new Vector2(inset, 4), new Vector2(-inset, -4));
            var t = UIKit.Label(box, "", size, c, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(14);
            var rt = t.rectTransform;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            return t;
        }

        static readonly Color Ink = UIKit.Hex("#2c1f16");

        /// <summary>A plain rectangle filling a box but for an inset: no frame, no curls, nothing on it.</summary>
        static Image Plain(RectTransform box, Color c, float inset)
        {
            var r = UIKit.Rect(box, "Plain", Vector2.zero, Vector2.one, new Vector2(inset, inset), new Vector2(-inset, -inset));
            var img = r.gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = false;
            return img;
        }

        void BuildTextBox()
        {
            // a bar along the screen's bottom, its full width whatever the screen (over everything of the argument but the
            // flash): paper, an ink line along its top
            textBox = UIKit.Rect(canvas.transform, "TextBox", new Vector2(0, 0), new Vector2(1, 0));
            textBox.pivot = new Vector2(0.5f, 0);
            textBox.sizeDelta = new Vector2(0, 244);
            Plain(textBox, UIKit.Paper, 0);
            var edge = UIKit.Rect(textBox, "Edge", new Vector2(0, 1), new Vector2(1, 1));
            edge.pivot = new Vector2(0.5f, 1);
            edge.sizeDelta = new Vector2(0, 5);
            edge.gameObject.AddComponent<Image>().color = Ink;
            var lb = UIKit.Rect(textBox, "Line", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            lb.pivot = new Vector2(0.5f, 1);
            lb.anchoredPosition = new Vector2(0, -84);   // (under the name, inside the box)
            lb.sizeDelta = new Vector2(1740, 108);
            line = Brush(UIKit.Label(lb, "", 38, UIKit.Ink, TextAnchor.UpperLeft).Fit(22), 44, 50);
            var lr = line.rectTransform;
            lr.offsetMin = lr.offsetMax = Vector2.zero;
            var tp = UIKit.Rect(textBox, "Tip", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            tp.pivot = new Vector2(0.5f, 1);
            tp.anchoredPosition = new Vector2(0, -198);
            tp.sizeDelta = new Vector2(1740, 40);
            tip = UIKit.Label(tp, "", 24, UIKit.InkSoft, TextAnchor.MiddleLeft, FontStyle.Italic).Fit(14);
            namePlate = UIKit.Rect(textBox, "Speaker", new Vector2(0, 1), new Vector2(0, 1));
            namePlate.sizeDelta = new Vector2(330, 54);
            Plain(namePlate, Ink, 0);
            speaker = Inset(namePlate, 22, 30, UIKit.Paper);
        }

        void BuildResult()
        {
            resultBox = P(root, "Result", 500, 230, 920, 440);
            UIKit.Panel(resultBox, UIKit.Paper);
            UIKit.Window(resultBox, tab: false, tassel: false, hills: false);
            var tt = P(resultBox, "Title", 60, 56, 800, 100);
            resultTitle = UIKit.Label(tt, "", 58, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(26);
            var nt = P(resultBox, "Note", 60, 160, 800, 110);
            resultNote = UIKit.Label(nt, "", 30, UIKit.InkSoft, TextAnchor.MiddleCenter).Fit(16);
            var g = P(resultBox, "Goods", 120, 300, 320, 92);
            UIKit.Button(g, Loc.T("去看货"), 34, UIKit.Fire, UIKit.Ink, () => Finish(true));
            var b = P(resultBox, "Back", 480, 300, 320, 92);
            UIKit.Button(b, Loc.T("回到街上"), 34, UIKit.Card, UIKit.Ink, () => Finish(false));
            resultBox.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ the stage the figures and the die are drawn from

        void BuildStage()
        {
            stage = new GameObject("HaggleStage").transform;
            stage.position = StageAt;
            hisSide.Cam = Cam("SellerCam", new Vector3(0f, 0.8f, 0f), 0.92f, 560, 790);
            ownSide.Cam = Cam("PlayerCam", new Vector3(4f, 0.8f, 0f), 0.92f, 560, 790);
            stage.gameObject.SetActive(false);
        }

        Camera Cam(string name, Vector3 look, float size, int w, int h)
        {
            var go = new GameObject(name);
            go.transform.SetParent(stage, false);
            var c = go.AddComponent<Camera>();
            c.orthographic = true;
            c.orthographicSize = size;
            go.transform.localRotation = Quaternion.Euler(5f, 0f, 0f);
            go.transform.localPosition = look - go.transform.localRotation * Vector3.forward * 6f;
            c.nearClipPlane = 1f;
            c.farClipPlane = 11f;
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0, 0, 0, 0);
            c.targetTexture = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { name = name, antiAliasing = 4 };
            Plain(c);
            return c;
        }

        static void Plain(Camera c)
        {
            var d = c.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() ??
                    c.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            d.renderPostProcessing = false;
            d.renderShadows = true;
            d.antialiasing = UnityEngine.Rendering.Universal.AntialiasingMode.None;
        }

        // ------------------------------------------------------------------ open / close

        /// <summary>An argument with a shop's keeper: his name, his look (the street's figure), the shop's name, the plane
        /// it is had on (the shop straight on with its crowd, MarketStreet.BeginScene), his 立绘 (Resources/UI/Portraits;
        /// none: the street's figure stands in for it).</summary>
        public void Open(HaggleDuel d, string keeperName, string look, string shop, Texture scene, bool female = false, string portrait = null)
        {
            duel = d;
            her = female;
            vendorName = shop;
            keeper = keeperName;
            IsOpen = true;
            crowdExcite = 0.8f;   // (an argument! the onlookers keen)
            busy = hitting = false;
            canvas.gameObject.SetActive(true);
            stage.gameObject.SetActive(true);
            resultBox.gameObject.SetActive(false);
            foreach (Transform c in floaters) Destroy(c.gameObject);
            ClearBubbles();
            backdrop.texture = scene;
            backdrop.color = scene ? Color.white : UIKit.Paper;
            resolveName.text = Loc.T("底线");
            speaker.text = "";
            line.text = "";
            tip.text = "";
            Brush(line, 44, 50);   // (the language may have changed since)
            SetSide(ownSide, "chef", "xiaoer", false);   // (the main character)
            SetSide(hisSide, portrait, look, FacesRight(portrait));
            hisVoice = Voice.PitchOf(portrait ?? look);
            resolveShown = patienceShown = 1;
            healGlow = 0;
            Refresh();
            StartCoroutine(Opening());
        }

        IEnumerator Opening()
        {
            busy = true;
            yield return Flash(0.9f, 0.45f);
            Say(keeper, Loc.T("百文的货，你出个价？"), true);
            tip.text = Loc.T(He("他的要价降到你的出价就成交；说中他话里的漏洞，伤害翻倍。"));
            yield return new WaitForSeconds(0.5f);
            busy = false;
            ShowPrices();
        }

        /// <summary>Left before the end (✕, or the street closing): his last word stands if a word was said (one haggle a
        /// day); before any, nothing is settled.</summary>
        public void Leave()
        {
            if (duel != null && !duel.Over && (duel.Offer > 0 || duel.Round > 1 || duel.Resolve < duel.Seller.Resolve)) duel.TakeAsk();
            Finish(false);
        }

        void Finish(bool wantGoods)
        {
            IsOpen = false;
            StopAllCoroutines();
            busy = hitting = false;
            canvas.gameObject.SetActive(false);
            stage.gameObject.SetActive(false);
            foreach (var s in new[] { ownSide, hisSide })
            {
                s.Fig?.Destroy();
                s.Fig = null;
            }
            Closed?.Invoke(duel, wantGoods);
        }

        // ------------------------------------------------------------------ the bubbles by one's head

        readonly List<RectTransform> bubbles = new();

        /// <summary>The prices one may name now, as three bubbles: a fair one, a middling one, one far under his (that may
        /// bring the die), as far as there are such.</summary>
        void ShowPrices()
        {
            if (duel == null || duel.Over || duel.OfferMade) { ShowPleas(); return; }
            var offers = duel.Offers().ToList();
            if (offers.Count == 0) { ShowPleas(); return; }
            var pick = new List<int> { offers.Count > 1 ? offers[1] : offers[0] };
            if (offers.Count > 2) pick.Add(offers[2]);
            int steep = offers.FirstOrDefault(p => duel.Ask - p >= HaggleDuel.LowGap);
            pick.Add(steep > 0 ? steep : offers[^1]);
            Lay(pick.Distinct().OrderByDescending(p => p).Select(p => (Action<RectTransform>)(b => PriceBubble(b, p))).ToList());
        }

        void ShowPleas()
        {
            if (duel == null) return;
            Lay(duel.Hand.Select(c => (Action<RectTransform>)(b => PleaBubble(b, c))).ToList());
        }

        /// <summary>The bubbles, one under another beside one's head (their tails toward it), popping up one after another.</summary>
        void Lay(List<Action<RectTransform>> fill)
        {
            ClearBubbles();
            Refresh();
            if (duel == null || duel.Over) return;
            for (int i = 0; i < fill.Count; i++)
            {
                var b = P(bubbleRow, "Bubble" + i, 520, 214 + i * 146, 480, 138);
                b.localRotation = Quaternion.Euler(0, 0, Tilts[i % Tilts.Length]);
                laying = i;
                fill[i](b);
                bubbles.Add(b);
                StartCoroutine(Pop(b, i * 0.07f));
            }
        }

        void ClearBubbles()
        {
            foreach (var b in bubbles) if (b) Destroy(b.gameObject);
            bubbles.Clear();
        }

        IEnumerator Pop(RectTransform b, float after)
        {
            b.localScale = Vector3.one * 0.01f;
            yield return new WaitForSeconds(after);
            Sound.Play("pop");   // (啵, one after another)
            for (float u = 0; u < 1f && b; u += Time.deltaTime / 0.18f)
            {
                float e = 1f + 0.12f * Mathf.Sin(u * Mathf.PI) - (1f - u) * (1f - u) * 0.9f;
                b.localScale = Vector3.one * Mathf.Max(0.01f, e);
                yield return null;
            }
            if (b) b.localScale = Vector3.one;
        }

        /// <summary>A bubble: a sheet of cut paper (its tail at its foot, toward one's head), and on it a six-sided tag, a
        /// title, a line under it.</summary>
        Button Bubble(RectTransform b, Color badge, string badgeText, string head, string sub, bool glow, Color tint, Action act)
        {
            var bs = Paper($"bubble_{laying % 3}");
            if (glow)
            {   // a gold halo, the bubble's own shape
                var gs = Paper($"bubble_glow_{laying % 3}");
                var g = P(b, "Glow", -12, -12, 504, 162);
                var gi = g.gameObject.AddComponent<Image>();
                gi.sprite = gs ?? UIKit.Rounded;
                gi.type = gs ? Image.Type.Simple : Image.Type.Sliced;
                gi.color = new Color(1f, 0.76f, 0.2f, 1f);
                gi.raycastTarget = false;
            }
            var face = P(b, "Face", 0, 0, 480, 138);
            var img = face.gameObject.AddComponent<Image>();
            img.sprite = bs ?? UIKit.Rounded;
            img.type = bs ? Image.Type.Simple : Image.Type.Sliced;
            img.color = bs ? tint : UIKit.Card;
            var btn = face.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;
            btn.onClick.AddListener(() => { if (!busy) { Sound.Click(); act(); } });
            var bd = P(face, "Badge", 60, 38, 58, 58);
            var bi = bd.gameObject.AddComponent<Image>();
            bi.sprite = Paper("tag") ?? UIKit.Circle;
            bi.preserveAspect = true;
            bi.color = badge;
            bi.raycastTarget = false;
            var bt = UIKit.Label(bd, badgeText, 30, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            bt.horizontalOverflow = HorizontalWrapMode.Overflow;
            bt.rectTransform.offsetMin = bt.rectTransform.offsetMax = Vector2.zero;
            var hd = P(face, "Head", 132, 18, 300, 50);
            Brush(UIKit.Label(hd, head, 29, UIKit.Ink, TextAnchor.MiddleLeft).Fit(16), 40, 40);
            var sb = P(face, "Sub", 132, 64, 310, 44);
            UIKit.Label(sb, sub, 21, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(13);
            return btn;
        }

        void PriceBubble(RectTransform b, int price)
        {
            b.name = "Price_" + price;   // (the recording's pointer finds it by its price)
            bool steep = duel.Ask - price >= HaggleDuel.LowGap;
            Bubble(b, Gold, "文", Loc.F("出价 {0} 文", price),
                   steep ? Loc.T(He("太狠：他会恼，但可能灵机一动")) : Loc.T(He("他多半会让一点")), false, Color.white,
                   () => StartCoroutine(Offering(price)));
        }

        void PleaBubble(RectTransform b, PleaCard card)
        {
            bool gap = duel.Gap == card.Kind;
            string sub = Loc.English ? KindName(card.Kind) + " · " + Effect(card) : Effect(card);
            var btn = Bubble(b, KindColor(card.Kind), KindSeal(card.Kind), Loc.T(card.Name), sub, gap,
                             card.Face > 0 ? new Color(1f, 0.93f, 0.72f) : Color.white, () => StartCoroutine(Saying(card)));
            if (gap)
            {
                var x2 = P(btn.transform, "Double", 416, -6, 60, 38);
                var xi = x2.gameObject.AddComponent<Image>();
                var xp = Paper("plate");
                xi.sprite = xp ?? UIKit.Rounded;
                xi.type = xp ? Image.Type.Simple : Image.Type.Sliced;
                xi.color = Hurt;
                xi.raycastTarget = false;
                var xt = UIKit.Label(x2, "×2", 24, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                xt.horizontalOverflow = HorizontalWrapMode.Overflow;
                xt.rectTransform.offsetMin = xt.rectTransform.offsetMax = Vector2.zero;
            }
            if (card.Face > 0)
            {   // one that came to one by luck
                var df = P(btn.transform, "Idea", 392, 100, 76, 34);
                var di = df.gameObject.AddComponent<Image>();
                var dp = Paper("plate");
                di.sprite = dp ?? UIKit.Rounded;
                di.type = dp ? Image.Type.Simple : Image.Type.Sliced;
                di.color = Gold;
                di.raycastTarget = false;
                UIKit.Label(df, Loc.T("灵感"), 19, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(12);
            }
        }

        // ------------------------------------------------------------------ the argument

        IEnumerator Offering(int price)
        {
            if (duel.Over || duel.OfferMade || !duel.Offers().Contains(price)) yield break;
            busy = true;
            tip.text = "";
            ClearBubbles();
            int before = duel.Ask;
            var (low, dieComes) = duel.MakeOffer(price);
            Say(Loc.T("你"), Loc.F("{0} 文，卖不卖？", price), false);
            Refresh();
            yield return new WaitForSeconds(1.1f);
            if (duel.Result == HaggleDuel.End.Deal) { yield return Done(); yield break; }
            if (low)
            {
                Say(keeper, Loc.F("{0} 文？你这是砍价还是抢钱！", price), true);
                yield return Hit(hisSide, 0.5f, false);   // (he bristles)
            }
            else if (duel.Healed == 0)
            {
                Say(keeper, Loc.F("{0} 文……顶多 {1} 文。", price, duel.Ask), true);
                if (duel.Ask < before) Float(Loc.F("底线 −{0}", 1), HisX, HisY, Hurt);
            }
            Refresh();
            yield return new WaitForSeconds(duel.Healed > 0 && !low ? 0.2f : 1.3f);
            if (duel.Healed > 0) yield return DigIn();   // (worn out already, and an offer under his bottom)
            if (dieComes)
            {   // taken aback, he gives one a moment: a flash of inspiration, a new 话术 by luck (the die's, unseen)
                var card = duel.TakeDieCard(duel.Roll());
                Shout(Loc.T("灵机一动！"), new Vector2(520, 150), UIKit.Hex("#2f5f8a"), true);
                Sound.Play("ding");
                Say(Loc.T("你"), Loc.F("（灵机一动：「{0}」）", Loc.T(card.Name)), false);
                yield return new WaitForSeconds(1.4f);
            }
            busy = false;
            ShowPleas();
        }

        IEnumerator Saying(PleaCard card)
        {
            if (!duel.CanPlay(card)) yield break;
            busy = true;
            ClearBubbles();
            var (hit, gap) = duel.Play(card);
            Say(Loc.T("你"), Loc.F("「{0}」", Loc.T(card.Line)), false);
            Refresh();
            yield return new WaitForSeconds(1.0f);
            // the words land: hard on his 漏洞 (one wins the exchange), lightly else
            if (hit > 0)
            {
                Float(gap ? Loc.F("漏洞！底线 −{0}", hit) : Loc.F("底线 −{0}", hit), HisX, HisY, gap ? Gold : Hurt);
                if (gap) Shout(Loc.T("一针见血！"), new Vector2(560, 150), Hurt, true);
                Cheer?.Invoke(gap ? 1 : 0);
                yield return Hit(hisSide, gap ? 1f : 0.45f, gap);
            }
            if (card.Mend > 0) Float(Loc.F("耐心 +{0}", card.Mend), OwnX, OwnY + 60, UIKit.Good);
            if (card.Nerve > 0) Float(Loc.F("耐心 −{0}", card.Nerve), OwnX, OwnY + 60, Hurt);
            Refresh();
            yield return new WaitForSeconds(0.8f);
            if (duel.Healed > 0) yield return DigIn();
            if (duel.Result == HaggleDuel.End.Deal) { yield return Done(); yield break; }
            // his retort: it stings (his win of the exchange shakes one), and leaves its 漏洞
            var (said, sting) = duel.EndRound();
            Say(keeper, Loc.T(said.Line), true);
            Refresh();
            yield return new WaitForSeconds(0.9f);
            if (sting > 0)
            {
                Float(Loc.F("耐心 −{0}", sting), OwnX, OwnY, Hurt);
                if (sting >= 3)
                {
                    Shout(Loc.T("哼！"), new Vector2(1290, 112), Hurt, false);   // (over his head, clear of the 漏洞 by it)
                    Cheer?.Invoke(-1);
                }
                yield return Hit(ownSide, Mathf.Clamp01(sting / 3f), sting >= 3);
            }
            if (said.Firm > 0) Float(Loc.F("底线 +{0}", said.Firm), HisX, HisY + 60, UIKit.InkSoft);
            if (said.Firm < 0) Float(Loc.F("底线 −{0}", -said.Firm), HisX, HisY + 60, Hurt);
            Refresh();
            yield return new WaitForSeconds(0.9f);
            if (duel.Healed > 0) yield return DigIn();
            if (duel.Over) { yield return Done(); yield break; }
            busy = false;
            ShowPleas();
        }

        /// <summary>
        /// His 底线 worn out with one's offer under his bottom: he won't sell at that, so he digs in and gets some of it
        /// back (HaggleDuel.CheckDigIn; the user, 2026-12-01: "卖家不愿意卖就可以回血这样。你至少让他血条有血"). Shown as a
        /// 回血: his bar flashes green and fills back, he names his bottom, the tip says what now; wear it out again and
        /// he sells at one's offer.
        /// </summary>
        IEnumerator DigIn()
        {
            int healed = duel.Healed;
            duel.Healed = 0;
            Say(keeper, Loc.F("{0} 文是我的底了！再低，我就亏本了！", duel.Seller.Bottom), true);
            Shout(Loc.T("死撑！"), new Vector2(1290, 112), UIKit.Good, false);
            Float(Loc.F("回血 +{0}", healed), HisX, HisY, UIKit.Good);
            healGlow = 1f;
            Sound.Play("chime", 0.8f);
            Cheer?.Invoke(-1);
            tip.text = Loc.T(He("出价低过他的底线，他就回血死撑；把血条再砍光，他就按你的出价卖。"));
            Refresh();
            yield return new WaitForSeconds(1.7f);
        }

        void Take()
        {
            if (duel.Over) return;
            duel.TakeAsk();
            StartCoroutine(Done());
        }

        IEnumerator Done()
        {
            busy = true;
            ClearBubbles();
            Refresh();
            switch (duel.Result)
            {
                case HaggleDuel.End.Deal:
                    Say(keeper, Loc.F("行吧行吧，{0} 文，拿去！", duel.Price), true);
                    resultTitle.text = Loc.F("成交！{0} 文", duel.Price);
                    Cheer?.Invoke(1);
                    Sound.Play("gong");   // (成交: the gong)
                    break;
                case HaggleDuel.End.Took:
                    Say(keeper, Loc.F("{0} 文，成交。", duel.Price), true);
                    resultTitle.text = Loc.F("就按 {0} 文", duel.Price);
                    Sound.Play("gong", 0.6f);
                    break;
                default:   // 耐心 run out, his 底线 not: his price, not one's offer (the user, 2026-12-01: "如果最后卖家比玩家血量高…
                           // 就是没讲成80文，以卖家说的价格为准")
                    Say(Loc.T("你"), Loc.F(He("说不过他……就 {0} 文吧。"), duel.Price), false);
                    resultTitle.text = duel.Offer > 0 ? Loc.F(He("没讲成 {0} 文：按他的价 {1} 文"), duel.Offer, duel.Price)
                                                      : Loc.F(He("说不过他：{0} 文"), duel.Price);
                    break;
            }
            resultNote.text = duel.Cut > 0 ? Loc.F("今天{0}的货都按{1}。", vendorName, Loc.Discount(duel.Cut))
                                           : Loc.F("今天{0}按原价。", vendorName);
            yield return new WaitForSeconds(1.3f);
            resultBox.gameObject.SetActive(true);
            resultBox.SetAsLastSibling();
            busy = false;   // (over: nothing but the result's two buttons does anything now)
            Refresh();
        }

        // ------------------------------------------------------------------ what is said, and how it lands

        /// <summary>A line in the box along the bottom, typed out, the speaker's name on the box's edge (on his side or
        /// one's own), the speaker's figure gesturing.</summary>
        void Say(string who, string s, bool his)
        {
            speaker.text = who;
            // inside the box, in its top corner at the speaker's end (the user, 2026-11-30: it floated above the box, half
            // out of it: "一直在文字框上面飞着没有在框内")
            namePlate.anchorMin = namePlate.anchorMax = namePlate.pivot = new Vector2(his ? 1 : 0, 1);
            namePlate.anchoredPosition = new Vector2(his ? -60 : 60, -18);
            (his ? hisSide : ownSide).TalkAt = Time.time;
            crowdExcite = Mathf.Max(crowdExcite, 0.45f);   // (the onlookers liven up at every word)
            if (typing != null) StopCoroutine(typing);
            typing = StartCoroutine(Voice.Type(line, s, his ? hisVoice : Voice.PitchOf("chef")));   // (di-di-di, each their own)
        }

        /// <summary>A hit on a figure: it shakes (and reddens a moment); a hard one flashes the whole screen too.</summary>
        IEnumerator Hit(Side s, float strength, bool hard)
        {
            hitting = true;
            // 啪 as a point lands on him, 咚 as his comes back at one: the harder, the louder (and a touch lower)
            Sound.Play(s == hisSide ? "pa" : "dong", 0.7f + 0.3f * Mathf.Clamp01(strength), hard ? 0.93f : 1f);
            if (hard) StartCoroutine(Flash(0.55f, 0.22f));
            float dur = 0.35f + 0.25f * strength, amp = 10f + 26f * strength;
            for (float u = 0; u < 1f; u += Time.deltaTime / dur)
            {
                float k = (1f - u) * (1f - u);
                s.Shake = new Vector2(((float)rng.NextDouble() * 2f - 1f) * amp * k, ((float)rng.NextDouble() * 2f - 1f) * amp * 0.45f * k);
                s.Pic.color = Color.Lerp(Color.white, new Color(1f, 0.62f, 0.58f), k * (hard ? 1f : 0.6f));
                yield return null;
            }
            s.Shake = Vector2.zero;
            s.Pic.color = Color.white;
            hitting = false;
        }

        IEnumerator Flash(float alpha, float dur)
        {
            for (float u = 0; u < 1f; u += Time.deltaTime / dur)
            {
                flash.color = new Color(1, 1, 1, alpha * (1f - u));
                yield return null;
            }
            flash.color = new Color(1, 1, 1, 0);
        }

        /// <summary>A shout (一针见血！), big, on a sheet of cut paper laid askew, by the one who scored: one's own a white
        /// sheet with the word in colour, his a dark one with the word pale; popping up and fading.</summary>
        void Shout(string s, Vector2 at, Color c, bool own = true)
        {
            var rt = P(floaters, "Shout", at.x, at.y, 460, 110);
            var plate = Paper("plate");
            if (plate)
            {
                var bi = UIKit.Img(rt, "Plate", plate, own ? new Color(1f, 0.99f, 0.96f) : new Color(0.3f, 0.21f, 0.16f), Vector2.zero, Vector2.one);
                bi.rectTransform.offsetMin = new Vector2(-38, -24);
                bi.rectTransform.offsetMax = new Vector2(38, 24);
            }
            var t = Brush(UIKit.Label(rt, s, 58, own ? c : new Color(1f, 0.9f, 0.82f), TextAnchor.MiddleCenter), 62, 70);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var sh = t.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0.2f, 0.12f, 0.06f, 0.35f);
            sh.effectDistance = new Vector2(2, -2);
            StartCoroutine(ShoutAnim(rt, t));
        }

        IEnumerator ShoutAnim(RectTransform rt, Text t)
        {
            var group = rt.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            for (float u = 0; u < 1f; u += Time.deltaTime / 1.1f)
            {
                float s = u < 0.15f ? Mathf.Lerp(1.6f, 1f, u / 0.15f) : 1f;
                rt.localScale = Vector3.one * s;
                rt.localRotation = Quaternion.Euler(0, 0, -6f);
                group.alpha = u < 0.7f ? 1f : 1f - (u - 0.7f) / 0.3f;
                yield return null;
            }
            Destroy(rt.gameObject);
        }

        /// <summary>A number that rises and fades where something happened (−4 off his 底线, +2 to one's 耐心 …).</summary>
        void Float(string s, float x, float y, Color c)
        {
            var rt = P(floaters, "Float", x - 200, y, 400, 66);
            var t = UIKit.Label(rt, s, 34, c, TextAnchor.MiddleCenter, FontStyle.Bold);
            var o = t.gameObject.AddComponent<Outline>();
            o.effectColor = new Color(1f, 0.97f, 0.9f, 0.9f);
            o.effectDistance = new Vector2(2, -2);
            StartCoroutine(Rise(rt, t));
        }

        IEnumerator Rise(RectTransform rt, Text t)
        {
            var from = rt.anchoredPosition;
            var c = t.color;
            for (float u = 0; u < 1f; u += Time.deltaTime / 1.4f)
            {
                rt.anchoredPosition = from + new Vector2(0, 70f * u);
                t.color = new Color(c.r, c.g, c.b, u < 0.6f ? 1f : 1f - (u - 0.6f) / 0.4f);
                yield return null;
            }
            Destroy(rt.gameObject);
        }

        // ------------------------------------------------------------------ showing it

        static string KindName(Plea k) => k switch { Plea.Reason => Loc.T("理"), Plea.Heart => Loc.T("情"), _ => Loc.T("势") };
        static string KindSeal(Plea k) => k switch { Plea.Reason => "理", Plea.Heart => "情", _ => "势" };   // (a seal: the same in every language)
        static Color KindColor(Plea k) => k switch { Plea.Reason => ReasonC, Plea.Heart => HeartC, _ => PressureC };

        string Effect(PleaCard c)
        {
            var parts = new List<string> { Loc.F("底线 −{0}", c.Hit) };
            if (c.Mend > 0) parts.Add(Loc.F("耐心 +{0}", c.Mend));
            if (c.Nerve > 0) parts.Add(Loc.F("耐心 −{0}", c.Nerve));
            if (c.Boost > 0) parts.Add(Loc.F("下一句 +{0}", c.Boost));
            if (c.Hush) parts.Add(Loc.T(He("他下一句不伤人")));
            return string.Join(" · ", parts);
        }

        void Refresh()
        {
            if (duel == null) return;
            resolveNum.text = $"{duel.Resolve}/{duel.Seller.Resolve}";
            patienceNum.text = $"{duel.Patience}/{HaggleDuel.PatienceFull}";
            // his price as it stands, never shown under one's offer: once it is down to the offer it is a deal there (one
            // blow can take his 底线 past it, and it read "她要 81 文 · 你出 90 文" beside a deal at 90)
            int ask = duel.Offer > 0 ? Math.Max(duel.Ask, duel.Offer) : duel.Ask;
            priceText.text = duel.Offer > 0 ? Loc.F(He("他要 {0} 文 · 你出 {1} 文"), ask, duel.Offer) : Loc.F(He("他要 {0} 文"), ask);
            gapBadge.gameObject.SetActive(duel.Gap != null && !duel.Over);
            if (duel.Gap is { } g)
            {
                gapImage.color = KindColor(g);
                gapText.text = Loc.F("漏洞：{0}", KindName(g));
            }
            reofferBtn.interactable = !busy && !duel.Over && !duel.OfferMade && duel.Offers().Any();
            reofferLabel.text = duel.OfferMade ? Loc.T("已出价") : Loc.T("再出价");
            takeBtn.interactable = !busy && !duel.Over;
            takeLabel.text = Loc.F("按 {0} 文成交", ask);
        }

        void Update()
        {
            if (!IsOpen || duel == null) return;
            float dt = Time.deltaTime;
            resolveShown = Mathf.MoveTowards(resolveShown, duel.Resolve / (float)duel.Seller.Resolve, dt * 1.2f);
            patienceShown = Mathf.MoveTowards(patienceShown, duel.Patience / (float)HaggleDuel.PatienceFull, dt * 1.2f);
            resolveFill.sizeDelta = new Vector2(Mathf.Max(0.001f, resolveTrack * resolveShown), resolveFill.sizeDelta.y);
            resolveFill.gameObject.SetActive(resolveShown > 0.004f);
            // his bar: deeper red once he has dug in, flashing green the moment it fills back (DigIn)
            healGlow = Mathf.Max(0f, healGlow - dt / 1.4f);
            if (resolveImg) resolveImg.color = Color.Lerp(duel.DugIn ? DugInC : UIKit.Fire, UIKit.Good, healGlow);
            patienceFill.sizeDelta = new Vector2(Mathf.Max(0.001f, patienceTrack * patienceShown), patienceFill.sizeDelta.y);
            patienceFill.gameObject.SetActive(patienceShown > 0.004f);
            // the two: breathing at ease; a little hop as each speaks; shaken when hit (Hit); a paper figure gesturing too
            float t = Time.time;
            // the onlookers, each on their own (the user, 2026-12-01: "让后面那群灰色的人看起来激动一些，看热闹的感觉"):
            // bouncing on their toes, each at their own pace and height, the more the hotter it gets (every word said warms
            // them, a point scored sets them off, and it cools in a few seconds); a point scored runs a jump along them from
            // the left, a big one twice. Up and down only: side to side would open slits between neighbours.
            crowdExcite = Mathf.MoveTowards(crowdExcite, 0f, Time.deltaTime / 3.5f);
            foreach (var o in crowd)
            {
                float e = crowdExcite;
                float bob = Mathf.Abs(Mathf.Sin(t * o.Freq * (1f + 0.7f * e) + o.Phase)) * o.Amp * (0.7f + 0.9f * e);
                float u = (t - crowdCheerAt - o.Across * 0.45f) / 0.42f;
                float jump = u is > 0 and < 1 ? Mathf.Sin(u * Mathf.PI) * crowdCheerHeight : 0f;
                float u2 = (t - crowdCheerAt - 0.45f - o.Across * 0.45f) / 0.38f;
                if (crowdBig && u2 is > 0 and < 1) jump += Mathf.Sin(u2 * Mathf.PI) * crowdCheerHeight * 0.6f;
                o.Rt.anchoredPosition = o.Home + new Vector2(0f, bob + jump);
            }
            foreach (var s in new[] { ownSide, hisSide })
            {
                float u = (t - s.TalkAt) / 0.34f;
                float hop = u is >= 0 and < 1 ? 16f * Mathf.Sin(u * Mathf.PI) : 0f;
                s.Body.anchoredPosition = s.Shake + new Vector2(0f, hop);
                s.Body.localScale = new Vector3(1f, 1f + 0.008f * Mathf.Sin((t + s.Phase) * 2f * Mathf.PI / 3.6f), 1f);
                if (s.Fig == null) continue;
                float g = (t - s.TalkAt) / 0.9f;
                var pose = g is >= 0 and < 1 ? PaperPuppet.Serve(t, g) : PaperPuppet.Idle(t, s.Phase);
                s.Fig.Put(stage.TransformPoint(s.At), s.OnRight, pose, StageAt.y, s.Cam.transform.rotation);
            }
        }

        // ------------------------------------------------------------------ the onlookers

        [Serializable] class CrowdLayer { public string name; public int x, y, w, h; public int[] cuts; }
        [Serializable] class CrowdMeta { public int width, height, ext; public CrowdLayer[] layers; }

        /// <summary>One of the onlookers (a person cut from a layer of the row): where they stand, how they bounce, and
        /// how far along the row they are (0 left … 1 right: the jump runs along them).</summary>
        sealed class Onlooker { public RectTransform Rt; public Vector2 Home; public float Phase, Freq, Amp, Across; }
        readonly List<Onlooker> crowd = new();
        readonly List<(RawImage img, string layer)> crowdImages = new();
        float crowdCheerAt = -9f, crowdCheerHeight = 26f, crowdExcite;
        bool crowdBig;
        static bool? crowdArt;

        /// <summary>Which look of the onlookers (crowd.py: plain, ink, paper; empty: the one chosen, crowd_N.png).</summary>
        public static string CrowdLook = "";

        static Texture2D CrowdTexture(string layer, string look) =>
            (string.IsNullOrEmpty(look) ? null : Resources.Load<Texture2D>($"UI/Crowd/{layer}_{look}")) ?? Resources.Load<Texture2D>("UI/Crowd/" + layer);

        /// <summary>For the comparison run: the onlookers in another look, there and then.</summary>
        public void DemoCrowdLook(string look)
        {
            CrowdLook = look;
            foreach (var (img, layer) in crowdImages)
                if (img) img.texture = CrowdTexture(layer, look);
        }

        /// <summary>The user's drawn onlookers are there (Resources/UI/Crowd): they stand behind the two in place of the
        /// street's paper figures (MarketStreet.BeginScene).</summary>
        public static bool CrowdArt => crowdArt ??= Resources.Load<TextAsset>("UI/Crowd/crowd") != null;

        /// <summary>
        /// The onlookers behind the two (the user's 看热闹.psd, 2026-12-01: "看戏的人群立绘…替换后面的npc小人"; Unity/Tools/
        /// crowd.py): a row of grey silhouettes in three layers, the back one darkest, standing from one side of the screen
        /// to the other at the two's chest height (as the concept sketch has the crowd), their feet behind the text box; a
        /// second row beside the first, turned the other way, so the row reaches across. The layers go up back to front
        /// over both rows, each cut into its five people, every one of them bouncing on their own (Update).
        /// </summary>
        void BuildCrowd()
        {
            var meta = Resources.Load<TextAsset>("UI/Crowd/crowd");
            if (meta == null) return;
            var m = JsonUtility.FromJson<CrowdMeta>(meta.text);
            if (m?.layers == null || m.layers.Length == 0) return;
            var area = UIKit.Rect(root, "Crowd", Vector2.zero, Vector2.one);
            int minX = m.layers.Min(l => l.x), minY = m.layers.Min(l => l.y);
            int maxX = m.layers.Max(l => l.x + l.w), maxY = m.layers.Max(l => l.y + l.h - m.ext);   // (the bottom as drawn)
            const float feet = 856f, tall = 470f;     // where they stand (behind the box's top edge), and how tall the row is
            float s = tall / (maxY - minY), rowW = (maxX - minX) * s, overlap = rowW * 0.14f;
            float x0 = (SW - (2 * rowW - overlap)) / 2f;
            var rnd = new System.Random(7);
            for (int k = 0; k < m.layers.Length; k++)
                for (int row = 0; row < 2; row++)
                {
                    var l = m.layers[k];
                    var tex = CrowdTexture(l.name, CrowdLook);
                    if (tex == null) continue;
                    // the layer in its people (cut at the dips between their heads: crowd.py), each one on their own
                    var edges = new List<int> { 0 };
                    if (l.cuts != null) edges.AddRange(l.cuts);
                    edges.Add(l.w);
                    for (int i = 0; i + 1 < edges.Count; i++)
                    {
                        int a = edges[i], b = edges[i + 1];
                        float u0 = a / (float)l.w, u1 = b / (float)l.w;
                        float w = (b - a) * s, lx = (l.x - minX + a) * s;
                        if (row == 1) lx = rowW - lx - w;   // (the second row the other way round)
                        var rt = P(area, $"Crowd{row}_{k}_{i}", x0 + row * (rowW - overlap) + lx, feet - tall + (l.y - minY) * s, w, l.h * s);
                        var img = rt.gameObject.AddComponent<RawImage>();
                        img.texture = tex;
                        img.uvRect = row == 1 ? new Rect(u1, 0, u0 - u1, 1) : new Rect(u0, 0, u1 - u0, 1);
                        img.raycastTarget = false;
                        crowdImages.Add((img, l.name));
                        crowd.Add(new Onlooker
                        {
                            Rt = rt, Home = rt.anchoredPosition, Phase = (float)rnd.NextDouble() * 6.3f,
                            Freq = 2.4f + (float)rnd.NextDouble() * 2.2f, Amp = 5f + (float)rnd.NextDouble() * 5f,
                            Across = (rt.anchoredPosition.x + w / 2f) / SW,
                        });
                    }
                }
        }

        /// <summary>The keyboard (MarketStreet.Keys): 1–3 the bubbles by one's head (prices, then what to say), R 再出价,
        /// T 按他的价成交, Esc away; at the end Space / Enter 去看货, Esc 回到街上.</summary>
        public void Keys()
        {
            if (!IsOpen) return;
            if (resultBox.gameObject.activeSelf)
            {
                if (KeyInput.Go) Finish(true);
                else if (KeyInput.Back) Finish(false);
                return;
            }
            if (busy) return;
            int n = KeyInput.Number();
            if (n >= 0)
            {
                if (n < bubbles.Count && bubbles[n]) bubbles[n].GetComponentInChildren<Button>()?.onClick.Invoke();
                return;
            }
            if (KeyInput.Down(UnityEngine.InputSystem.Key.R) && reofferBtn.interactable) reofferBtn.onClick.Invoke();
            else if (KeyInput.Down(UnityEngine.InputSystem.Key.T) && takeBtn.interactable) takeBtn.onClick.Invoke();
            else if (KeyInput.Back) Leave();
        }

        // ------------------------------------------------------------------ for the screenshot run and the video

        public HaggleDuel Duel => duel;
        public bool Busy => busy;
        public bool Hitting => hitting;
        public bool ShowingResult => resultBox.gameObject.activeSelf;
        public void DemoOffer(int price) { if (!busy) StartCoroutine(Offering(price)); }
        public void DemoTake() { if (!busy) Take(); }
        public void DemoFinish(bool wantGoods) => Finish(wantGoods);

        /// <summary>For the screenshot run: his next retort the angry one (爱买不买！: it stings hard, and leaves 情 open).</summary>
        public void DemoAngryNext()
        {
            if (duel != null) duel.ForceRetort = duel.Seller.Lines.FirstOrDefault(r => r.When == Mood.Angry);
        }

        /// <summary>For the screenshot run: a card in hand that answers his 漏洞 (one of the deck's, in place of the first).</summary>
        public void DemoGapCard()
        {
            if (busy || duel?.Gap is not { } g || duel.Hand.Count == 0 || duel.Hand.Any(c => c.Kind == g)) return;
            var basic = HaggleDuel.Basic.FirstOrDefault(c => c.Kind == g);
            if (basic == null) return;
            duel.Hand[0] = basic.Copy();
            ShowPleas();
        }

        /// <summary>For the screenshot run: these cards in hand (as if dealt), his 漏洞 this kind (null: none), the round's
        /// 思绪 full; laid out as the bubbles by one's head.</summary>
        public void DemoShowHand(IList<PleaCard> cards, Plea? gap)
        {
            if (busy || duel == null || duel.Over) return;
            duel.Hand.Clear();
            duel.Hand.AddRange(cards.Select(c => c.Copy()));
            duel.Gap = gap;
            duel.OfferMade = true;
            duel.Thought = HaggleDuel.Wits;
            ShowPleas();
        }

        /// <summary>Says what would hit hardest now (what answers his 漏洞 first); false if nothing can be said.</summary>
        public bool DemoSayBest()
        {
            var best = Best();
            if (best == null) return false;
            StartCoroutine(Saying(best));
            return true;
        }

        PleaCard Best() => busy || duel == null || duel.Over ? null
            : duel.Hand.Where(duel.CanPlay).OrderByDescending(duel.HitOf).ThenBy(c => c.Cost).FirstOrDefault();

        /// <summary>For the recording's pointer: the bubble of what DemoSayBest would say (null: nothing to say).</summary>
        public RectTransform DemoBestBubble()
        {
            var best = Best();
            int k = best == null ? -1 : duel.Hand.IndexOf(best);
            return k >= 0 && k < bubbles.Count ? bubbles[k] : null;
        }

        /// <summary>For the recording's pointer: the price bubble offering this much (null: none such now).</summary>
        public RectTransform DemoPriceBubble(int price) => bubbles.FirstOrDefault(b => b && b.name == "Price_" + price);

        /// <summary>For the recording: the lowest price on offer in the bubbles now (0: none).</summary>
        public int DemoLowestPrice() => bubbles.Where(b => b && b.name.StartsWith("Price_"))
            .Select(b => int.TryParse(b.name.Substring(6), out int p) ? p : 0).DefaultIfEmpty(0).Min();

        /// <summary>For the recording's pointer: the result's buttons (看货 or 回到街上).</summary>
        public RectTransform DemoResultButton(bool goods) => (RectTransform)resultBox.Find(goods ? "Goods" : "Back");
    }
}
