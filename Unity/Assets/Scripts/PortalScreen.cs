using System;
using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 时空门 as the system's own panel, not a door in the shop (the user, 2026-11-26: "ui点一下然后出现一个栏目，里面就是现代
    /// 食材，可以滑动挑选，就不是一个专门的门的意思"). Its button, under 采购, raises a strip from the bottom of the screen with
    /// the modern food side by side on cards that are swiped through; one is picked, how many is set, and 带回来 puts it in
    /// the storeroom. The rules are GameSession's (rules.portal_normal): from the first upgrade (the morning after reaching
    /// 一级③), one kind a day, no more than the stage's cap; 可乐 from 二级, 玉米淀粉 from 四级; bought on the modern side
    /// at its price with no haggling and nothing bad in it, but 番茄 and 辣椒 spoil overnight. Before the first upgrade the
    /// strip shows the cards locked, and says when it opens.
    /// </summary>
    public class PortalScreen : MonoBehaviour
    {
        const float SheetHeight = 580f, Rest = 20f, Slide = 0.28f, CardW = 360f, Gap = 24f;
        /// <summary>The system's colour: the 时空门 button's text, the picked card.</summary>
        public static readonly Color Glow = UIKit.Hex("#6c55a8");
        static readonly Color GlowSoft = UIKit.Hex("#e6dff4");

        class Card
        {
            public string Id;
            public Image Bg, Pic;
            public Outline Ring;
            public Text Name, Price, Uses, Stock, Tag;
            public GameObject TagBox;
        }

        GameSession session;
        Canvas canvas;
        Image veil;
        RectTransform sheet, content;
        ScrollRect strip;
        Text info, note, countText, totalText, leftHint, rightHint;
        Button bringButton, lessButton, moreButton, maxButton;
        readonly List<Card> cards = new();
        string picked, flash;
        int qty;
        float t0, flashUntil;
        bool closing;

        public bool IsOpen => canvas && canvas.gameObject.activeSelf;

        /// <summary>Something came through: the money and the storeroom changed.</summary>
        public event Action Brought;

        GameData Data => session.Data;

        public void Build(GameSession s)
        {
            session = s;
            canvas = UIKit.Canvas("Portal", 9);
            var root = canvas.transform;

            // the shop behind, dimmed; a tap on it closes the strip
            var veilRt = UIKit.Rect(root, "Veil", Vector2.zero, Vector2.one);
            veil = veilRt.gameObject.AddComponent<Image>();
            veil.color = new Color(0.12f, 0.08f, 0.16f, 0.3f);
            veilRt.gameObject.AddComponent<Button>().onClick.AddListener(Close);

            sheet = UIKit.Rect(root, "Sheet", new Vector2(0, 0), new Vector2(1, 0));
            sheet.pivot = new Vector2(0.5f, 0);
            sheet.sizeDelta = new Vector2(-96, SheetHeight);
            sheet.anchoredPosition = new Vector2(0, Rest);
            UIKit.Panel(sheet, UIKit.Paper);
            UIKit.Window(sheet, tab: false, tassel: false, hills: false);   // (the count and its buttons run along the foot)

            // the head: what it is, today's allowance, 关上
            UIKit.Label(UIKit.Place(sheet, "Title", 40, 22, 420, 76), Loc.T("时空门"), 48, Glow, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(28);
            info = UIKit.Label(UIKit.Place(sheet, "Info", 400, 26, 980, 68), "", 30, UIKit.Ink, TextAnchor.MiddleLeft).Fit(18);
            UIKit.CloseButton(sheet, Close);
            note = UIKit.Label(UIKit.Rect(sheet, "Note", new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -150), new Vector2(-40, -100)),
                               "", 26, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(16);

            // the cards, swiped through sideways
            var stripRt = UIKit.Rect(sheet, "Strip", Vector2.zero, Vector2.one, new Vector2(24, 132), new Vector2(-24, -156));
            strip = stripRt.gameObject.AddComponent<ScrollRect>();
            strip.horizontal = true;
            strip.vertical = false;
            strip.movementType = ScrollRect.MovementType.Elastic;
            strip.inertia = true;
            strip.decelerationRate = 0.1f;
            strip.scrollSensitivity = 40f;
            var viewport = UIKit.Rect(stripRt, "Viewport", Vector2.zero, Vector2.one);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;   // drags between the cards swipe too
            strip.viewport = viewport;
            content = UIKit.Rect(viewport, "Content", new Vector2(0, 0), new Vector2(0, 1));
            content.pivot = new Vector2(0, 0.5f);
            strip.content = content;
            strip.onValueChanged.AddListener(_ => ShowEdges());
            var goods = session.PortalGoods().ToList();
            content.sizeDelta = new Vector2(Gap + goods.Count * (CardW + Gap), 0);
            for (int k = 0; k < goods.Count; k++) cards.Add(MakeCard(goods[k], k));
            // ‹ › at the ends while there is more to swipe to
            leftHint = UIKit.Label(UIKit.Rect(stripRt, "More<", new Vector2(0, 0), new Vector2(0, 1), new Vector2(-6, 0), new Vector2(54, 0)), "〈", 64, Glow);
            rightHint = UIKit.Label(UIKit.Rect(stripRt, "More>", new Vector2(1, 0), new Vector2(1, 1), new Vector2(-54, 0), new Vector2(6, 0)), "〉", 64, Glow);

            // the foot: how many, what it costs, 带回来
            lessButton = UIKit.Button(BottomLeft(sheet, "Less", 40, 26, 88, 86), "−", 40, UIKit.Paper, UIKit.Ink, () => SetQty(qty - 1));
            var count = BottomLeft(sheet, "Count", 136, 26, 120, 86);
            UIKit.Panel(count, Color.white, false);
            countText = UIKit.Label(count, "0", 38, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            moreButton = UIKit.Button(BottomLeft(sheet, "More", 264, 26, 88, 86), "+", 40, UIKit.Paper, UIKit.Ink, () => SetQty(qty + 1));
            maxButton = UIKit.Button(BottomLeft(sheet, "Max", 364, 26, 150, 86), Loc.T("最多"), 30, UIKit.Paper, UIKit.Ink, () => SetQty(Room()));
            totalText = UIKit.Label(BottomLeft(sheet, "Total", 536, 26, 860, 86), "", 32, UIKit.Ink, TextAnchor.MiddleLeft).Fit(18);
            var bring = UIKit.Rect(sheet, "Bring", new Vector2(1, 0), new Vector2(1, 0));
            bring.pivot = new Vector2(1, 0);
            bring.anchoredPosition = new Vector2(-32, 26);
            bring.sizeDelta = new Vector2(300, 86);
            bringButton = UIKit.Button(bring, Loc.T("带回来"), 40, Glow, Color.white, Bring);

            canvas.gameObject.SetActive(false);
        }

        static RectTransform BottomLeft(Transform parent, string name, float x, float y, float w, float h)
        {
            var rt = UIKit.Rect(parent, name, Vector2.zero, Vector2.zero);
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
            return rt;
        }

        Card MakeCard(Ingredient ing, int k)
        {
            var c = new Card { Id = ing.Id };
            var rt = UIKit.Rect(content, "Card_" + ing.Id, new Vector2(0, 0), new Vector2(0, 1), new Vector2(Gap + k * (CardW + Gap), 6), new Vector2(Gap + k * (CardW + Gap) + CardW, -6));
            c.Bg = UIKit.Panel(rt, UIKit.Card);
            c.Ring = rt.GetComponent<Outline>();
            if (c.Ring == null) c.Ring = rt.gameObject.AddComponent<Outline>();   // (a panel drawn with the UI kit has none of its own)
            var btn = rt.gameObject.AddComponent<Button>();
            btn.targetGraphic = c.Bg;
            btn.Clicks().onClick.AddListener(() => Pick(ing.Id));
            var sprite = Resources.Load<Sprite>("Food3D/" + ing.Id) ?? Resources.Load<Sprite>("Food/" + ing.Id);
            // (the rows inside the card's rim: the kit's card frame is some 20 px all round)
            float rim = UIKit.HasKit ? 18 : 4;
            c.Pic = UIKit.Img(rt, "Pic", sprite, Color.white, new Vector2(0.16f, 0.47f), new Vector2(0.84f, 0.95f), preserveAspect: true);
            c.Name = UIKit.Label(UIKit.Rect(rt, "Name", new Vector2(0, 0.35f), new Vector2(1, 0.47f), new Vector2(rim, 0), new Vector2(-rim, 0)), ing.Name, 34, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(20);
            c.Price = UIKit.Label(UIKit.Rect(rt, "Price", new Vector2(0, 0.26f), new Vector2(1, 0.35f), new Vector2(rim, 0), new Vector2(-rim, 0)), "", 24, UIKit.Ink).Fit(12);
            c.Uses = UIKit.Label(UIKit.Rect(rt, "Uses", new Vector2(0, 0.17f), new Vector2(1, 0.26f), new Vector2(rim, 0), new Vector2(-rim, 0)), "", 21, UIKit.InkSoft).Fit(10);
            c.Stock = UIKit.Label(UIKit.Rect(rt, "Stock", new Vector2(0, 0.08f), new Vector2(1, 0.17f), new Vector2(rim, 0), new Vector2(-rim, 0)), "", 21, UIKit.InkSoft).Fit(10);
            var tag = UIKit.Rect(rt, "Tag", new Vector2(0, 1), new Vector2(0, 1));
            tag.pivot = new Vector2(0, 1);
            tag.anchoredPosition = new Vector2(10, -10);
            tag.sizeDelta = new Vector2(CardW - 20, 44);
            UIKit.Panel(tag, Glow, false);
            c.Tag = UIKit.Label(tag, "", 22, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(12);
            c.TagBox = tag.gameObject;
            return c;
        }

        // ------------------------------------------------------------------ open, close

        public void Open()
        {
            if (IsOpen && !closing) return;
            Sound.Play("page");
            canvas.gameObject.SetActive(true);
            closing = false;
            t0 = Time.unscaledTime;
            flash = null;
            // today's kind if one came through already, else the first that can come
            picked = session.PortalKind ?? cards.Select(c => c.Id).FirstOrDefault(id => session.PortalRoom(id) > 0);
            qty = Room();
            strip.horizontalNormalizedPosition = 0;
            Place(0f);
            Refresh();
        }

        public void Close()
        {
            if (!IsOpen || closing) return;
            closing = true;
            t0 = Time.unscaledTime;
        }

        void Update()
        {
            if (!IsOpen) return;
            float u = Mathf.Clamp01((Time.unscaledTime - t0) / Slide);
            Place(closing ? 1f - u * u : 1f - (1f - u) * (1f - u) * (1f - u));   // up easing out, down easing in
            if (closing && u >= 1f)
            {
                canvas.gameObject.SetActive(false);
                closing = false;
                return;
            }
            if (flash != null && Time.unscaledTime > flashUntil)
            {
                flash = null;
                Refresh();
            }
        }

        /// <summary>The strip raised by k (0: below the screen, 1: in place), the shop dimmed with it.</summary>
        void Place(float k)
        {
            sheet.anchoredPosition = new Vector2(0, Mathf.Lerp(-SheetHeight - 20f, Rest, k));
            veil.color = new Color(veil.color.r, veil.color.g, veil.color.b, 0.3f * k);
        }

        void ShowEdges()
        {
            bool more = content.rect.width > strip.viewport.rect.width + 1f;
            float x = strip.horizontalNormalizedPosition;
            leftHint.enabled = more && x > 0.02f;
            rightHint.enabled = more && x < 0.98f;
        }

        // ------------------------------------------------------------------ picking and bringing

        string StageName(string id)
        {
            var s = Data.Stages.FirstOrDefault(x => x.Id == id);
            return s == null ? id : Loc.Stage(s.Id, s.Name);
        }

        /// <summary>The first stage with experience enough for a kind (可乐 二级, 玉米淀粉 四级), but not before the first
        /// upgrade's 一级③.</summary>
        string OpensAt(Ingredient i)
        {
            var s = Data.Stages.FirstOrDefault(x => x.Xp >= i.MinXp && Data.StageIndex(x.Id) >= Data.StageIndex("1_3"));
            return s == null ? "" : Loc.Stage(s.Id, s.Name);
        }

        int Room() => picked == null ? 0 : session.PortalRoom(picked);

        void SetQty(int n)
        {
            int room = Room();
            qty = Mathf.Clamp(n, room > 0 ? 1 : 0, room);
            Refresh();
        }

        void Say(string msg)
        {
            flash = msg;
            flashUntil = Time.unscaledTime + 3f;
            Refresh();
        }

        void Pick(string id)
        {
            var i = Data.Ingredients[id];
            if (!session.PortalOpen) { Say(Loc.F("时空门还没升级：升到「{0}」后的第二天开放", StageName("1_3"))); return; }
            if (!session.PortalHas(i)) { Say(Loc.F("{0}要到「{1}」才能带", i.Name, OpensAt(i))); return; }
            if (session.PortalKind != null && session.PortalKind != id)
            {
                Say(Loc.F("今天已经带了{0}：一天只能带一种", Data.IngredientName(session.PortalKind)));
                return;
            }
            int room = session.PortalRoom(id);
            if (room <= 0)
            {
                Say(session.PortalKind == id ? Loc.F("今天的{0}带满了", i.Name) : Loc.F("{0}的库存满了（最多 {1} 份）", i.Name, session.PortalCap));
                return;
            }
            picked = id;
            qty = room;
            Refresh();
        }

        void Bring()
        {
            if (picked == null || qty <= 0) return;
            var i = Data.Ingredients[picked];
            int cost = i.UnitCost * qty;
            if (cost > session.Cash) { Say(Loc.F("钱不够：还差 {0} 文", MarketScreen.Wen(cost - session.Cash))); return; }
            if (!session.BringThroughPortal(picked, qty)) return;
            Say(Loc.F("带回来了：{0} {1} 份（{2} 文）", i.Name, qty, MarketScreen.Wen(cost)));
            qty = Room();
            Brought?.Invoke();
            Refresh();
        }

        void Refresh()
        {
            bool open = session.PortalOpen;
            int cap = session.PortalCap;
            info.text = !open ? Loc.T("还没升级")
                : session.PortalKind == null ? Loc.F("今天可以带一种现代食材，最多 {0} 份", cap)
                : Loc.F("今天带的是{0}：{1} / {2} 份", Data.IngredientName(session.PortalKind), session.PortalBrought, cap);
            note.text = flash ?? (open ? Loc.T("在现代那边买，不砍价；主角亲手挑的，没有坏料。番茄和辣椒过夜会坏。左右滑动挑选")
                                       : Loc.F("升到「{0}」后的第二天，时空门第一次升级，每天可以带一种现代食材。现在只有你本人能往返", StageName("1_3")));
            note.color = flash != null ? Glow : UIKit.InkSoft;

            var open_ = session.OpenRecipes().ToList();
            foreach (var c in cards)
            {
                var i = Data.Ingredients[c.Id];
                bool has = session.PortalHas(i), mine = session.PortalKind == c.Id, other = session.PortalKind != null && !mine;
                int room = session.PortalRoom(c.Id);
                bool on = c.Id == picked && room > 0;
                c.Price.text = Loc.F("{0} 文一份", MarketScreen.Wen(i.UnitCost)) + (i.OvernightBad > 0 ? Loc.T(" · 过夜会坏") : "");
                var uses = Data.Recipes.Where(r => r.Ingredients.ContainsKey(c.Id)).ToList();
                c.Uses.text = uses.Count == 0 ? "" : Loc.T("做") + Loc.List(uses.Take(2).Select(r => r.Name)) + (uses.Count > 2 ? "…" : "")
                                                    + (uses.Any(open_.Contains) ? "" : Loc.T("（还没解锁）"));
                int stock = session.Pantry.Count(c.Id);
                c.Stock.text = open && has ? Loc.F("库存 {0} / {1} 份", stock, cap) : Loc.F("库存 {0} 份", stock);
                string tag = !has ? Loc.F("「{0}」开放", OpensAt(i)) : mine ? Loc.F("今天带的 · 已带 {0}", session.PortalBrought)
                           : other ? Loc.T("今天带了别的") : room <= 0 ? Loc.T("库存满了") : "";
                c.TagBox.SetActive(tag != "");
                c.Tag.text = tag;
                c.TagBox.GetComponent<Image>().color = !has || other || room <= 0 && !mine ? UIKit.InkSoft : Glow;
                c.Bg.color = on ? GlowSoft : has && !other ? UIKit.Card : UIKit.Locked;
                c.Ring.effectColor = on ? Glow : UIKit.HasKit ? Color.clear : new Color(UIKit.Ink.r, UIKit.Ink.g, UIKit.Ink.b, 0.55f);
                c.Ring.effectDistance = on ? new Vector2(4, -4) : new Vector2(2, -2);
                c.Pic.color = has && !other ? Color.white : new Color(1f, 1f, 1f, 0.45f);
            }

            int r = Room();
            qty = Mathf.Clamp(qty, r > 0 ? 1 : 0, r);
            countText.text = qty.ToString();
            var p = picked != null ? Data.Ingredients[picked] : null;
            totalText.text = !open ? Loc.T("时空门还没升级")
                : p == null ? Loc.T("点一样现代食材")
                : r <= 0 ? Loc.F("{0}今天带不了了", p.Name)
                : Loc.F("{0} {1} 份 · 共 {2} 文", p.Name, qty, MarketScreen.Wen(p.UnitCost * qty));
            bringButton.interactable = r > 0 && qty > 0;
            lessButton.interactable = r > 0 && qty > 1;
            moreButton.interactable = r > 0 && qty < r;
            maxButton.interactable = r > 0 && qty < r;
            ShowEdges();
        }

        // ------------------------------------------------------------------ for the screenshot runs

        public void DemoPick(string id, int n = -1)
        {
            Pick(id);
            if (n > 0) SetQty(n);
        }

        public void DemoBring() => Bring();

        public void DemoSwipe(float to) => strip.horizontalNormalizedPosition = to;
    }
}
