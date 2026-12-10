using System;
using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 卷轴地图 (《玩法与数值》12, 总文档第一部分 02): 《清明上河图》 itself, its public-domain image in tiles
    /// (Resources/Map, Unity/Tools/map_tiles.py), dragged sideways like a handscroll, a tile loaded only while it is near
    /// the view. On it the places of the game: the market by the 虹桥 and the dock on the river (where the buying is done:
    /// a tap there before opening goes to 采购), the shop (where it stands is the game's own, not a shop of the painting),
    /// and the 正店 by the city gate (孙羊店, its 彩楼欢门).
    /// 博物馆导览 (the user's ask, 2026-11-28): the five places of the painting that museum guides explain most, each a
    /// frame on the painting with its number, its card (what is there, why it matters) and where that comes from
    /// (Resources/Map/museum.json, read in the painting's own order, right to left as a handscroll is unrolled).
    /// 去采购 (Travel; the user, 2026-12-03: "点击进去，然后还可以看到张择端原画作为地图那个界面，然后从中选择地点进入桥对岸",
    /// as the design has it, 一级从地图上的集市进采购): 采购 opens the map on the Rainbow Bridge (our shop on its right, the market on its left), the places one can buy at glowing and
    /// a line along the bottom saying where to go; the market tapped, the view goes in on it (ZoomInto) and GameFlow takes
    /// one over to the market street, across the Rainbow Bridge from the shop.
    /// </summary>
    public class MapScreen : MonoBehaviour
    {
        GameSession session;
        Canvas canvas;
        RectTransform viewport, content, bar;
        ScrollRect scroll;
        readonly List<RawImage> tiles = new();
        int[] widths;
        int width, height = 1800, tileWidth = 2048;
        float zoom = 1f;
        Text infoText, sourceText;
        RectTransform info, sourceRt;
        readonly List<(RectTransform rt, Vector2 at)> markers = new();
        readonly Dictionary<string, RectTransform> pins = new();   // each place's tag (the button on it)
        readonly List<Image> glows = new();                        // round the tags of the places one buys at (in Travel)
        bool travel;
        Coroutine zooming;

        /// <summary>A place on the painting was tapped: "market", "dock", "shop", "zhengdian".</summary>
        public event Action<string> Picked;

        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;

        /// <summary>Opened from 采购: one is choosing where to buy.</summary>
        public bool Travel => travel && IsOpen;

        /// <summary>A place's tag on the painting (its button): "market", "dock", "shop", "bridge", "gate", "zhengdian".</summary>
        public RectTransform PinOf(string id) => pins.TryGetValue(id, out var rt) ? rt : null;

        // where the game's places are, in the painting's pixels (x from its left end, y from its top)
        static readonly (string id, string zh, Vector2 at)[] Places =
        {
            ("zhengdian", "正店", new Vector2(4900, 520)),
            ("gate", "城门", new Vector2(7000, 430)),
            ("market", "集市", new Vector2(18150, 1250)),
            ("bridge", "虹桥", new Vector2(19000, 330)),
            ("shop", "本店", new Vector2(19950, 1420)),
            ("dock", "码头", new Vector2(23500, 820)),
        };

        public void Build(GameSession s)
        {
            session = s;
            var meta = Resources.Load<TextAsset>("Map/map");
            if (meta != null)
            {
                var j = JObject.Parse(meta.text);
                width = (int)j["width"];
                height = (int)j["height"];
                tileWidth = (int)j["tile"];
                widths = j["widths"].Select(x => (int)x).ToArray();
            }
            canvas = UIKit.Canvas("Map", 14);
            var bg = UIKit.Img(canvas.transform, "Paper", null, UIKit.Hex("#e8dcc0"), Vector2.zero, Vector2.one);
            bg.raycastTarget = true;

            // the scroll, under the bar
            viewport = UIKit.Rect(canvas.transform, "Viewport", Vector2.zero, Vector2.one, new Vector2(0, 0), new Vector2(0, -110));
            viewport.gameObject.AddComponent<RectMask2D>();
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.decelerationRate = 0.12f;
            scroll.scrollSensitivity = 60;
            content = UIKit.Rect(viewport, "Content", new Vector2(0, 1), new Vector2(0, 1));
            content.pivot = new Vector2(0, 1);
            scroll.viewport = viewport;
            scroll.content = content;
            if (widths != null)
                for (int k = 0; k < widths.Length; k++)
                {
                    var t = UIKit.Rect(content, $"Tile{k:00}", new Vector2(0, 1), new Vector2(0, 1));
                    t.pivot = new Vector2(0, 1);
                    var img = t.gameObject.AddComponent<RawImage>();
                    img.color = UIKit.Hex("#d8c8a4");
                    img.raycastTarget = false;
                    tiles.Add(img);
                }
            foreach (var (id, zh, at) in Places) markers.Add((Marker(id, zh), at));

            // the bar: the title, the source, zoom, 关上
            bar = UIKit.Rect(canvas.transform, "Bar", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -110), Vector2.zero);
            UIKit.Panel(bar, UIKit.Paper, false);
            var title = UIKit.Rect(bar, "Title", new Vector2(0, 0), new Vector2(0, 1), new Vector2(36, 0), new Vector2(560, 0));
            UIKit.Label(title, Loc.T("卷轴地图 · 清明上河图"), 40, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(22);
            sourceRt = UIKit.Rect(bar, "Source", new Vector2(0, 0), new Vector2(1, 1), new Vector2(580, 0), new Vector2(-560, 0));
            sourceText = UIKit.Label(sourceRt, Loc.T("北宋 张择端《清明上河图》（维基共享资源，公有领域）。拖动浏览，点地点"), 24, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(14);
            Btn(bar, "ZoomOut", "－", new Vector2(-400, 0), () => ZoomSmooth(zoom / 1.6f));
            Btn(bar, "ZoomIn", "＋", new Vector2(-290, 0), () => ZoomSmooth(zoom * 1.6f));
            var close = UIKit.Rect(bar, "Close", new Vector2(1, 0.5f), new Vector2(1, 0.5f));
            close.pivot = new Vector2(1, 0.5f);
            close.anchoredPosition = new Vector2(-24, 0);
            close.sizeDelta = new Vector2(170, 84);
            UIKit.Button(close, Loc.T("关上"), 34, UIKit.Card, UIKit.Ink, Close);

            info = UIKit.Rect(canvas.transform, "Info", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            info.pivot = new Vector2(0.5f, 0);
            info.anchoredPosition = new Vector2(0, 40);
            info.sizeDelta = new Vector2(1300, 110);
            UIKit.Panel(info, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.96f));
            infoText = UIKit.Label(info, "", 30, UIKit.Ink).Fit(18).Between();   // (clear of the plaque's curled ends)
            info.gameObject.SetActive(false);
            BuildTour(bar);
            canvas.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ 博物馆导览

        /// <summary>One stop of the museum's tour: its box on the painting (painting pixels, x from the left end, y from the
        /// top) and its words in both languages; drawn as a frame over the painting with its number on it.</summary>
        class Spot
        {
            public string Id;
            public Rect Box;
            public JToken Name, Text, Source;
            public RectTransform Frame;
            public Image Fill;
            public Image[] Edges;
        }

        readonly List<Spot> spots = new();
        bool touring;
        int spotAt = -1;
        RectTransform tourCard;
        Text cardTitle, cardBody, cardSource, tourLabel;
        JToken replica;
        const float CardRoom = 380;   // what the card covers of the view, from its foot

        /// <summary>The museum's tour is on: its spots on the painting instead of the game's places.</summary>
        public bool Touring => touring;

        /// <summary>How many spots the tour has (0: no museum.json, no tour).</summary>
        public int SpotCount => spots.Count;

        static string Tr(JToken t) => t == null ? "" : (string)t[Loc.English ? "en" : "zh"] ?? (string)t["zh"] ?? "";

        static readonly string[] Circled = { "①", "②", "③", "④", "⑤", "⑥", "⑦", "⑧" };

        /// <summary>The tour's spots, its button in the bar and its card, from museum.json (no file: no tour).</summary>
        void BuildTour(RectTransform bar)
        {
            var data = Resources.Load<TextAsset>("Map/museum");
            if (data == null) return;
            var j = JObject.Parse(data.text);
            replica = j["replica"];
            foreach (var s in j["spots"])
            {
                var b = s["box"].Select(v => (float)v).ToArray();   // x0, y0, x1, y1
                var spot = new Spot { Id = (string)s["id"], Box = Rect.MinMaxRect(b[0], b[1], b[2], b[3]), Name = s["name"], Text = s["text"], Source = s["source"] };
                int k = spots.Count;
                spot.Frame = UIKit.Rect(content, "Spot_" + spot.Id, new Vector2(0, 1), new Vector2(0, 1));
                spot.Frame.pivot = new Vector2(0, 1);
                spot.Fill = UIKit.Img(spot.Frame, "Fill", null, Color.clear, Vector2.zero, Vector2.one);
                spot.Edges = new[]
                {
                    Edge(spot.Frame, new Vector2(0, 1), new Vector2(1, 1)), Edge(spot.Frame, new Vector2(0, 0), new Vector2(1, 0)),
                    Edge(spot.Frame, new Vector2(0, 0), new Vector2(0, 1)), Edge(spot.Frame, new Vector2(1, 0), new Vector2(1, 1)),
                };
                // its number and name inside its top edge: a tap there opens it
                var tag = UIKit.Rect(spot.Frame, "Tag", new Vector2(0, 1), new Vector2(0, 1));
                tag.pivot = new Vector2(0, 1);
                tag.anchoredPosition = new Vector2(10, -10);
                tag.sizeDelta = new Vector2(Loc.English ? 460 : 340, 64);   // (the spots' English names are long)
                UIKit.Button(tag, $"{Circled[k % Circled.Length]} {Tr(spot.Name)}", 30, UIKit.Paper, UIKit.Ink, () => ShowSpot(k));
                spot.Frame.gameObject.SetActive(false);
                spots.Add(spot);
            }
            if (spots.Count == 0) return;

            // the button in the bar, left of the zoom (the source line gives it room)
            sourceRt.offsetMax = new Vector2(-800, 0);
            var tb = UIKit.Rect(bar, "Tour", new Vector2(1, 0.5f), new Vector2(1, 0.5f));
            tb.pivot = new Vector2(1, 0.5f);
            tb.anchoredPosition = new Vector2(-520, 0);
            tb.sizeDelta = new Vector2(260, 84);
            UIKit.Button(tb, Loc.T("博物馆导览"), 32, UIKit.Accent, Color.white, () => SetTour(!touring));
            tourLabel = tb.GetComponentInChildren<Text>();

            // the card: the spot's name, what is there, where that is from; the next one and the one before
            tourCard = UIKit.Rect(canvas.transform, "TourCard", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            tourCard.pivot = new Vector2(0.5f, 0);
            tourCard.anchoredPosition = new Vector2(0, 24);
            tourCard.sizeDelta = new Vector2(1680, CardRoom - 40);
            UIKit.Panel(tourCard, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.97f));
            // the spot's number and name: on the kit's cloud title tab, or at the card's top left
            var tab = UIKit.Window(tourCard, hills: false);   // (words fill the card)
            if (tab != null)
            {
                cardTitle = UIKit.Label(tab, "", 38, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
                cardTitle.gameObject.AddComponent<TabTitle>();   // (one line on the tab, the tab bigger for the English names)
            }
            else
            {
                var head = UIKit.Rect(tourCard, "Title", new Vector2(0, 1), new Vector2(1, 1), new Vector2(24, -78), new Vector2(-340, -12));
                cardTitle = UIKit.Label(head, "", 40, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(22);
            }
            var body = UIKit.Rect(tourCard, "Body", new Vector2(0, 0), new Vector2(1, 1), new Vector2(48, 74), new Vector2(-340, tab != null ? -44 : -80));
            cardBody = UIKit.Label(body, "", 29, UIKit.Ink, TextAnchor.UpperLeft).Fit(16);
            cardBody.lineSpacing = 1.1f;
            var src = UIKit.Rect(tourCard, "Source", new Vector2(0, 0), new Vector2(1, 0), new Vector2(tab != null ? 48 : 24, 30), new Vector2(-340, 72));   // (clear of the frame's foot)
            cardSource = UIKit.Label(src, "", 22, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(13);
            var prev = UIKit.Rect(tourCard, "Prev", new Vector2(1, 0.5f), new Vector2(1, 0.5f));
            prev.pivot = new Vector2(1, 0.5f);
            prev.anchoredPosition = new Vector2(-176, 0);
            prev.sizeDelta = new Vector2(144, 100);
            UIKit.Button(prev, Loc.T("上一处"), 30, UIKit.Card, UIKit.Ink, () => ShowSpot(spotAt - 1));
            var next = UIKit.Rect(tourCard, "Next", new Vector2(1, 0.5f), new Vector2(1, 0.5f));
            next.pivot = new Vector2(1, 0.5f);
            next.anchoredPosition = new Vector2(-20, 0);
            next.sizeDelta = new Vector2(144, 100);
            UIKit.Button(next, Loc.T("下一处"), 30, UIKit.Fire, Color.white, () => ShowSpot(spotAt + 1));
            tourCard.gameObject.SetActive(false);
        }

        static Image Edge(RectTransform frame, Vector2 a0, Vector2 a1)
        {
            var img = UIKit.Img(frame, "Edge", null, UIKit.Fire, a0, a1);
            img.rectTransform.sizeDelta = a0.y == a1.y ? new Vector2(0, 6) : new Vector2(6, 0);
            img.rectTransform.anchoredPosition = Vector2.zero;
            return img;
        }

        /// <summary>The tour on (its spots, its card, the first spot or the last one seen) or off (the game's places).</summary>
        public void SetTour(bool on)
        {
            touring = on && spots.Count > 0;
            foreach (var (rt, _) in markers) rt.gameObject.SetActive(!touring);
            foreach (var s in spots) s.Frame.gameObject.SetActive(touring);
            if (tourCard) tourCard.gameObject.SetActive(touring);
            info.gameObject.SetActive(false);
            if (tourLabel) tourLabel.text = touring ? Loc.T("回到地图") : Loc.T("博物馆导览");
            sourceText.text = touring && replica != null ? Loc.F("对照复制品：{0}", Tr(replica))
                : Loc.T("北宋 张择端《清明上河图》（维基共享资源，公有领域）。拖动浏览，点地点");
            if (touring) ShowSpot(Mathf.Max(0, spotAt));
        }

        /// <summary>The k-th spot (round the five): its frame lit (the others quiet), its card, the view on it above the card.</summary>
        public void ShowSpot(int k)
        {
            if (spots.Count == 0) return;
            spotAt = (k % spots.Count + spots.Count) % spots.Count;
            var s = spots[spotAt];
            for (int i = 0; i < spots.Count; i++)
            {
                bool on = i == spotAt;
                foreach (var e in spots[i].Edges) e.color = on ? UIKit.Fire : new Color(UIKit.Ink.r, UIKit.Ink.g, UIKit.Ink.b, 0.4f);
                spots[i].Fill.color = on ? new Color(1f, 0.86f, 0.5f, 0.12f) : Color.clear;
                if (on) spots[i].Frame.SetAsLastSibling();
            }
            cardTitle.text = $"{Circled[spotAt % Circled.Length]} {Tr(s.Name)}";
            // (best fit cannot break a line of Chinese, which has no spaces: it would always take the smallest size; the
            // Chinese is shorter and fits at a set size)
            cardBody.resizeTextForBestFit = Loc.English;
            cardBody.fontSize = Loc.English ? 29 : 30;
            cardBody.verticalOverflow = Loc.English ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
            cardBody.SetWrapped(Tr(s.Text));
            cardSource.text = Loc.F("出处：{0}", Tr(s.Source));
            // as near as the box still fits above the card and across the view: zoomed in, its height above the card;
            // zoomed out (the painting then lies along the top of the view, shorter than it), its foot above the card
            var v = viewport.rect;
            float perZoom = v.height / height;   // canvas units per painting pixel at zoom 1
            float room = v.height - CardRoom, across = v.width / (s.Box.width * perZoom);
            float fit = Mathf.Min(room / (s.Box.height * perZoom), across);
            if (fit < 1f) fit = Mathf.Min(room / (s.Box.yMax * perZoom), across);
            zoom = Mathf.Clamp(fit * 0.95f, 0.45f, 2.56f);
            Layout();
            CentreOn(new Vector2(s.Box.center.x, s.Box.center.y + CardRoom / 2 / Scale));
        }

        void Btn(RectTransform bar, string name, string label, Vector2 at, UnityEngine.Events.UnityAction act)
        {
            var rt = UIKit.Rect(bar, name, new Vector2(1, 0.5f), new Vector2(1, 0.5f));
            rt.pivot = new Vector2(1, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(96, 84);
            UIKit.Button(rt, label, 44, UIKit.Card, UIKit.Ink, act);
        }

        RectTransform Marker(string id, string zh)
        {
            var rt = UIKit.Rect(content, "Place_" + id, new Vector2(0, 1), new Vector2(0, 1));
            rt.pivot = new Vector2(0.5f, 0);
            rt.sizeDelta = new Vector2(Loc.English ? 300 : 220, 120);   // ("Rainbow Bridge" on one line)
            bool ours = id == "shop";
            var pin = UIKit.Img(rt, "Pin", UIKit.Circle, ours ? UIKit.Fire : UIKit.Accent, new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            pin.rectTransform.sizeDelta = new Vector2(34, 34);
            pin.rectTransform.anchoredPosition = new Vector2(0, 17);
            if (id is "market" or "dock")
            {   // (in Travel: a gold glow breathing round its tag, behind it)
                var glow = UIKit.Img(rt, "Glow", UIKit.Rounded, Color.clear, new Vector2(0, 1), new Vector2(1, 1));
                glow.type = Image.Type.Sliced;
                glow.rectTransform.pivot = new Vector2(0.5f, 1);
                glow.rectTransform.sizeDelta = new Vector2(16, 86);
                glow.rectTransform.anchoredPosition = new Vector2(0, 8);
                glow.gameObject.SetActive(false);
                glows.Add(glow);
            }
            var tag = UIKit.Rect(rt, "Tag", new Vector2(0, 1), new Vector2(1, 1));
            tag.pivot = new Vector2(0.5f, 1);
            tag.sizeDelta = new Vector2(0, 70);
            var b = UIKit.Button(tag, Loc.T(zh), 32, ours ? UIKit.Fire : UIKit.Paper, ours ? Color.white : UIKit.Ink, () => Tap(id));
            pins[id] = tag;
            return rt;
        }

        void Tap(string id)
        {
            Info(id);
            Picked?.Invoke(id);
        }

        /// <summary>A place tapped as if by the player (the lesson's key, the keyboard, the demo).</summary>
        public void Go(string id)
        {
            Sound.Click();
            Tap(id);
        }

        /// <summary>A place's line along the bottom.</summary>
        void Info(string id)
        {
            bool buying = travel && session.Day.Phase == DayPhase.BeforeOpening;
            string text = id switch
            {
                "market" when buying => Loc.T("集市：在虹桥那头。过桥去买菜……"),
                "dock" when buying => Loc.T("码头：货船在这里卸货。从这里去买菜……"),
                "market" => Loc.T("集市：在虹桥一带。开门前点这里去采购"),
                "dock" => Loc.T("码头：汴河上的货船在这里卸货。开门前点这里去采购"),
                "shop" => string.IsNullOrEmpty(session.ShopName) ? Loc.T("本店：店开在画里哪一处是游戏的设定，不是画中的哪一家")
                          : Loc.F("{0}：店开在画里哪一处是游戏的设定，不是画中的哪一家", session.ShopName),
                "zhengdian" => Loc.T("正店：城门内的孙羊店，门前搭着彩楼欢门。“七十二正店”出自《东京梦华录》卷二「酒楼」"),
                "gate" => Loc.T("城门：进了城门就是城里的街市"),
                "bridge" => Loc.T("虹桥：汴河上的拱桥，桥上桥下都是人"),
                _ => "",
            };
            infoText.text = text;
            info.gameObject.SetActive(text.Length > 0);
        }

        /// <summary>The map, centred on a place; `travel`: opened from 采购, to choose where to buy (the whole painting at
        /// first, the places to buy at glowing, the line along the bottom saying where they are).</summary>
        public void Open(string centreOn = "shop", bool travel = false)
        {
            Sound.Play("page");
            canvas.gameObject.SetActive(true);
            this.travel = travel;
            scroll.enabled = true;
            SetTour(false);
            info.gameObject.SetActive(false);
            if (travel) zoom = 1f;
            Layout();
            var at = Places.FirstOrDefault(p => p.id == centreOn).at;
            CentreOn(at);
            foreach (var g in glows) g.gameObject.SetActive(travel);
            if (travel)
            {
                infoText.text = Loc.T("去哪儿买菜？点「集市」：它在虹桥对岸，过了桥就是买菜的街。");
                info.gameObject.SetActive(true);
            }
        }

        public void Close()
        {
            if (zooming != null) StopCoroutine(zooming);
            zooming = null;
            if (travel) zoom = 1f;   // (gone in on the market: the next time it opens whole)
            travel = false;
            foreach (var g in glows) g.gameObject.SetActive(false);
            canvas.gameObject.SetActive(false);
            for (int k = 0; k < tiles.Count; k++) Unload(k);
        }

        float Scale => (viewport.rect.height / height) * zoom;   // canvas units per painting pixel

        void SetZoom(float z)
        {
            var mid = PaintingAtViewCentre();
            zoom = Mathf.Clamp(z, 1f, 2.56f);
            Layout();
            CentreOn(mid);
        }

        /// <summary>＋ and －: the zoom eased there over a moment about the middle of the view (not in one jump).</summary>
        void ZoomSmooth(float z)
        {
            if (zooming != null) StopCoroutine(zooming);
            zooming = StartCoroutine(ZoomTo(Mathf.Clamp(z, 1f, 2.56f), PaintingAtViewCentre(), 0.3f));
        }

        /// <summary>The zoom and the view's middle (painting pixels) eased together to these, over `seconds`.</summary>
        System.Collections.IEnumerator ZoomTo(float z, Vector2 centre, float seconds)
        {
            float z0 = zoom;
            var c0 = PaintingAtViewCentre();
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float u = t / seconds, e = u * u * (3 - 2 * u);
                zoom = Mathf.Lerp(z0, z, e);
                Layout();
                CentreOn(Vector2.Lerp(c0, centre, e));
                yield return null;
            }
            zoom = z;
            Layout();
            CentreOn(centre);
            zooming = null;
        }

        /// <summary>The view going in on a place as one sets off there (from Travel: GameFlow's way over to the street).</summary>
        public System.Collections.IEnumerator ZoomInto(string id, float seconds)
        {
            if (zooming != null) StopCoroutine(zooming);
            zooming = null;
            scroll.velocity = Vector2.zero;
            scroll.enabled = false;   // (no drag meanwhile)
            var at = Places.FirstOrDefault(p => p.id == id).at;
            // in on the place a little under its pin (the pin and its tag stand over the spot)
            yield return ZoomTo(2.56f, at + new Vector2(0, 60), seconds);
            scroll.enabled = true;
        }

        Vector2 PaintingAtViewCentre()
        {
            float s = Scale;
            var v = viewport.rect;
            return new Vector2((-content.anchoredPosition.x + v.width / 2) / s, (content.anchoredPosition.y + v.height / 2) / s);
        }

        void CentreOn(Vector2 at)
        {
            float s = Scale;
            var v = viewport.rect;
            float x = Mathf.Clamp(at.x * s - v.width / 2, 0, Mathf.Max(0, content.sizeDelta.x - v.width));
            float y = Mathf.Clamp(at.y * s - v.height / 2, 0, Mathf.Max(0, content.sizeDelta.y - v.height));
            content.anchoredPosition = new Vector2(-x, y);
            scroll.velocity = Vector2.zero;
        }

        void Layout()
        {
            if (widths == null) return;
            float s = Scale;
            content.sizeDelta = new Vector2(width * s, height * s);
            float x = 0;
            for (int k = 0; k < tiles.Count; k++)
            {
                var rt = tiles[k].rectTransform;
                rt.anchoredPosition = new Vector2(x * s, 0);
                // (each tile's texture is a 2048 square with the painting in its top-left corner: only that part is drawn)
                rt.sizeDelta = new Vector2(widths[k] * s, height * s);
                x += widths[k];
            }
            foreach (var (rt, at) in markers)
            {
                rt.anchoredPosition = new Vector2(at.x * s, -at.y * s);
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 1.25f, (zoom - 1f) / 1.56f);
            }
            foreach (var sp in spots)
            {
                sp.Frame.anchoredPosition = new Vector2(sp.Box.xMin * s, -sp.Box.yMin * s);
                sp.Frame.sizeDelta = new Vector2(sp.Box.width * s, sp.Box.height * s);
            }
        }

        void Update()
        {
            if (!IsOpen || widths == null) return;
            if (travel)
            {   // the places to buy at: their glow breathing
                float a = 0.5f + 0.3f * Mathf.Sin(Time.time * 4f);
                foreach (var g in glows) g.color = new Color(1f, 0.76f, 0.2f, a);
            }
            // tiles near the view loaded, the others let go
            float s = Scale, left = -content.anchoredPosition.x / s, right = left + viewport.rect.width / s;
            float x = 0;
            for (int k = 0; k < tiles.Count; k++)
            {
                float x1 = x + widths[k];
                bool near = x1 > left - tileWidth && x < right + tileWidth;
                if (near && tiles[k].texture == null) Load(k);
                else if (!near && tiles[k].texture != null) Unload(k);
                x = x1;
            }
            // the mouse wheel zooms too
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f) SetZoom(zoom * (wheel > 0 ? 1.15f : 1 / 1.15f));
            }
        }

        void Load(int k)
        {
            var tex = Resources.Load<Texture2D>($"Map/qm_{k:00}");
            if (tex == null) return;
            tiles[k].texture = tex;
            tiles[k].color = Color.white;
            // the painting is the square's top-left part: its width, and its height down from the top (UV v runs upward)
            tiles[k].uvRect = new Rect(0, 1 - height / (float)tex.height, widths[k] / (float)tex.width, height / (float)tex.height);
        }

        void Unload(int k)
        {
            var tex = tiles[k].texture;
            if (tex == null) return;
            tiles[k].texture = null;
            tiles[k].color = UIKit.Hex("#d8c8a4");
            Resources.UnloadAsset(tex);
        }

        /// <summary>For the screenshot run: the view centred on a place, at a zoom.</summary>
        public void DemoView(string place, float z)
        {
            zoom = Mathf.Clamp(z, 1f, 2.56f);
            Layout();
            CentreOn(Places.FirstOrDefault(p => p.id == place).at);
        }

        /// <summary>For the screenshot run: a place's line shown as if tapped (without going to the market).</summary>
        public void DemoTap(string place) => Info(place);

        /// <summary>For the recording: the painting dragged under the pointer by so many screen pixels (as a drag of the
        /// scroll does it, kept within the painting).</summary>
        public void DemoDrag(Vector2 screenDelta)
        {
            float k = canvas.scaleFactor <= 0 ? 1f : canvas.scaleFactor;
            var p = content.anchoredPosition + screenDelta / k;
            var v = viewport.rect;
            p.x = Mathf.Clamp(p.x, -Mathf.Max(0, content.sizeDelta.x - v.width), 0);
            p.y = Mathf.Clamp(p.y, 0, Mathf.Max(0, content.sizeDelta.y - v.height));
            content.anchoredPosition = p;
            scroll.velocity = Vector2.zero;
        }

        /// <summary>For the recording: the zoom and the view's middle eased to these (as ＋ does it, about a place).</summary>
        public System.Collections.IEnumerator DemoZoomTo(float z, Vector2 centre, float seconds) => ZoomTo(Mathf.Clamp(z, 1f, 2.56f), centre, seconds);

        /// <summary>Where a place is on the painting (its pixels).</summary>
        public static Vector2 PlaceAt(string id) => Places.FirstOrDefault(p => p.id == id).at;

        /// <summary>For the recording's pointer: a button of the bar ("ZoomIn", "ZoomOut", "Close", "Tour").</summary>
        public RectTransform DemoBarButton(string name) => bar ? (RectTransform)bar.Find(name) : null;

        /// <summary>For the recording's pointer: a point of the painting (its pixels) on the screen (pixels).</summary>
        public Vector2 ScreenOf(Vector2 at)
        {
            float s = Scale;
            var local = new Vector3(at.x * s, -at.y * s, 0);   // (the content's pivot is its top-left corner)
            var world = content.TransformPoint(local);   // (an overlay canvas: world is screen pixels)
            return new Vector2(world.x, world.y);
        }
    }
}
