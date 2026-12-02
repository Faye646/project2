using System;
using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 集市采购 (《玩法与数值》06), before the shop opens: the market's stalls down the left (the vendors whose goods are on
    /// sale at this point; the seasonings, which the 面米铺 sells, on a stall card of their own), and the stall on show on
    /// the right, its goods one card each: the picture, how many the storeroom holds and which dishes use it, 普通 or 优质
    /// with each one's price, how many to buy, and what that comes to (a heap of ten or more of a main ingredient is
    /// cheaper, and comes bad a little more often). Each vendor can be asked once a day to come down (three ways to ask,
    /// each riskier for more). The order is bought all at once: the cost, and whether it fits the money and the
    /// storeroom, are at the bottom. Delivery is inspected at once (自动验货): the page says what was thrown out and what
    /// went on the shelf.
    /// </summary>
    public class MarketScreen : MonoBehaviour
    {
        public event Action Closed;
        public bool IsOpen => canvas && canvas.gameObject.activeSelf;

        const string Seasonings = "调料";        // the 面米铺's seasonings, on a stall card of their own

        /// <summary>A stall card on the left: the vendor (or 调料) it shows.</summary>
        class Stall
        {
            public string Key, Vendor;
            public Image Bg;
            public Text Name, Note;
        }

        /// <summary>A card for one of the goods: what it shows that changes.</summary>
        class Goods
        {
            public Ingredient Ing;
            public Text Have, Uses, Qty, Line;
            public Image Normal, Premium;
            public Text NormalText, PremiumText;
        }

        GameSession session;
        Canvas canvas;
        readonly List<Stall> stalls = new();
        readonly List<Goods> goods = new();
        string shown;                                                     // the stall on show
        readonly Dictionary<string, (Grade grade, int qty)> cart = new();  // by ingredient
        RectTransform stallList, goodsArea, bargainRow, report;
        Text info, vendorName, bargainNote, cartText, cartWarn, reportNote, reportLeft, reportRight, reportSum;
        Button buyButton;
        readonly List<Button> bargainButtons = new();

        static readonly Color Green = UIKit.Hex("#6f9a45");

        public void Build(GameSession s)
        {
            session = s;
            canvas = UIKit.Canvas("Market", 8);
            canvas.transform.SetParent(transform, false);
            var root = canvas.transform;

            var dim = UIKit.Rect(root, "Dim", Vector2.zero, Vector2.one);
            dim.gameObject.AddComponent<Image>().color = new Color(0.16f, 0.1f, 0.05f, 0.45f);   // blocks the hall behind it
            var page = UIKit.Rect(root, "Page", Vector2.zero, Vector2.one, new Vector2(60, 40), new Vector2(-60, -40));
            UIKit.Panel(page, UIKit.Paper);
            UIKit.Window(page, tab: false, tassel: false, hills: false);   // (the page fills the screen: its title stays at its top left)

            // the head: what the page is, the money and the storeroom, and the way back
            float hx = UIKit.HasKit ? 70 : 40, hy = UIKit.HasKit ? 34 : 18;   // (inside the kit frame's band)
            UIKit.Label(UIKit.Place(page, "Title", hx, hy, 330, 76), Loc.T("集市采购"), 48, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(28);
            info = UIKit.Label(UIKit.Place(page, "Info", hx + 360, hy, 1030, 76), "", 30, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(18);
            var back = UIKit.Rect(page, "Back", new Vector2(1, 1), new Vector2(1, 1));
            back.pivot = new Vector2(1, 1);
            back.anchoredPosition = UIKit.HasKit ? new Vector2(-170, -34) : new Vector2(-30, -20);   // (clear of the frame's corner cloud)
            back.sizeDelta = new Vector2(Loc.English ? 270 : 230, 80);   // ("Back to Shop" on one line)
            backText = UIKit.Button(back, Loc.T("回店里"), 36, UIKit.Accent, Color.white, Close).GetComponentInChildren<Text>();

            stallList = UIKit.Place(page, "Stalls", 30, 120, 300, 740);
            goodsArea = UIKit.Place(page, "Goods", 360, 230, 1410, 640);

            // the stall on show and asking its vendor to come down
            vendorName = UIKit.Label(UIKit.Place(page, "Vendor", 360, 120, 300, 90), "", 44, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(24);
            bargainRow = UIKit.Place(page, "Bargain", 640, 125, 1130, 80);
            UIKit.Label(UIKit.Place(bargainRow, "Ask", 0, 0, 100, 80), Loc.T("砍价"), 32, UIKit.InkSoft, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(18);
            var options = session.Data.Procurement.Bargains;
            for (int i = 0; i < options.Count; i++)
            {
                int k = i;
                var (line, cut, odds) = options[i];
                var b = UIKit.Place(bargainRow, "Option" + i, 100 + i * 343, 0, 335, 80);
                bargainButtons.Add(UIKit.Button(b, $"“{Loc.T(line)}”\n{Pct(cut)} · {Chance(odds)}", 24, UIKit.Card, UIKit.Ink, () => Bargain(k)));
            }
            bargainNote = UIKit.Label(UIKit.Place(bargainRow, "Note", 100, 0, 1020, 80), "", 30, UIKit.Ink, TextAnchor.MiddleLeft).Fit(18);

            // the order: what it holds, what it costs, what stands in the way; 清空 and 买下
            var foot = UIKit.HasKit   // (with the kit: above the frame's bottom band)
                ? UIKit.Rect(page, "Foot", new Vector2(0, 0), new Vector2(1, 0), new Vector2(44, 50), new Vector2(-44, 150))
                : UIKit.Rect(page, "Foot", new Vector2(0, 0), new Vector2(1, 0), new Vector2(30, 20), new Vector2(-30, 120));
            UIKit.Panel(foot, UIKit.Card, false);
            float footIn = UIKit.HasKit ? 30 : 0, rim = UIKit.HasKit ? 13 : 0;   // (off the plaque's left curl and its rim)
            cartText = UIKit.Label(UIKit.Rect(foot, "Cart", new Vector2(0, 0.5f), new Vector2(0.68f, 1), new Vector2(footIn, 0), new Vector2(0, -rim)), "", 28, UIKit.Ink, TextAnchor.MiddleLeft).Fit(16);
            cartWarn = UIKit.Label(UIKit.Rect(foot, "Warn", new Vector2(0, 0), new Vector2(0.68f, 0.5f), new Vector2(footIn, rim), Vector2.zero), "", 26, UIKit.Fire, TextAnchor.MiddleLeft).Fit(16);
            // 小二代买: once a 小二 has learnt to bargain, he fills the order himself and talks the vendors down
            waiterBuy = UIKit.Rect(foot, "WaiterBuy", new Vector2(0.555f, 0.15f), new Vector2(0.69f, 0.85f));
            UIKit.Button(waiterBuy, Loc.T("小二代买"), 32, UIKit.Good, Color.white, WaiterShop);
            var clear = UIKit.Rect(foot, "Clear", new Vector2(0.7f, 0.15f), new Vector2(0.83f, 0.85f));
            UIKit.Button(clear, Loc.T("清空"), 34, UIKit.Paper, UIKit.Ink, () => { cart.Clear(); Refresh(); });
            var buy = UIKit.Rect(foot, "Buy", new Vector2(0.845f, 0.12f), new Vector2(0.99f, 0.88f));
            buyButton = UIKit.Button(buy, Loc.T("买下"), 40, UIKit.Accent, Color.white, Buy);
            var cb = buyButton.colors;
            cb.disabledColor = Color.white;   // its colour is set by hand
            buyButton.colors = cb;

            // delivery and inspection, over the page: how inspection goes, a line per thing bought (in two columns when
            // there are many), what it cost
            report = UIKit.Rect(root, "Report", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            report.sizeDelta = new Vector2(1500, 860);
            UIKit.Panel(report, UIKit.Paper);
            UIKit.Title(UIKit.Window(report), UIKit.Rect(report, "Title", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -100), new Vector2(0, -16)), Loc.T("到货验货"), 50);
            // (the words clear of the tassel that hangs at the top right, about 110 px in from the frame's edge)
            reportNote = UIKit.Label(UIKit.Place(report, "Note", 60, 100, 1300, 50), "", 26, UIKit.InkSoft).Fit(16);
            reportLeft = UIKit.Label(UIKit.Place(report, "Left", 60, 165, 640, 470), "", 28, UIKit.Ink, TextAnchor.UpperLeft).Fit(16);
            reportRight = UIKit.Label(UIKit.Place(report, "Right", 730, 165, 630, 470), "", 28, UIKit.Ink, TextAnchor.UpperLeft).Fit(16);
            reportLeft.lineSpacing = reportRight.lineSpacing = 1.1f;
            reportSum = UIKit.Label(UIKit.Place(report, "Sum", 60, 645, 1380, 56), "", 32, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(20);
            var ok = UIKit.Rect(report, "Ok", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            ok.pivot = new Vector2(0.5f, 0);
            ok.anchoredPosition = new Vector2(0, 30);
            ok.sizeDelta = new Vector2(240, 84);
            UIKit.Button(ok, Loc.T("好"), 40, UIKit.Accent, Color.white, () => report.gameObject.SetActive(false));
            report.gameObject.SetActive(false);

            canvas.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ open / close

        Text backText;

        /// <summary>Whether a vendor (a stall key: 面米铺, 调料, 菜贩, 肉铺 …) has anything on sale now.</summary>
        public bool HasStall(string key) =>
            session.MarketGoods().Any(g => key == Seasonings ? g.Any(i => i.IsSeasoning) : g.Key == key && g.Any(i => !i.IsSeasoning));

        /// <summary>The page at one vendor's stall (from the market street, its way back named `back`). From the street the
        /// haggling is done at the shop with its keeper and the die (MarketStreet): the page shows the price agreed.</summary>
        public void OpenAt(string key, string back = null, bool street = false)
        {
            Open();
            fromStreet = street;
            if (backText) backText.text = back ?? Loc.T("回店里");
            if (stalls.Any(st => st.Key == key)) ShowStall(key);
            else Refresh();
        }

        bool fromStreet;

        /// <summary>The vendor whose prices a stall card's key stands for (the seasonings' card: the vendor who sells them).</summary>
        public string VendorFor(string key) =>
            key == Seasonings ? session.MarketGoods().FirstOrDefault(g => g.Any(i => i.IsSeasoning))?.Key ?? key : key;

        public void Open()
        {
            if (IsOpen) return;
            Sound.Play("page");
            fromStreet = false;
            if (backText) backText.text = Loc.T("回店里");
            canvas.gameObject.SetActive(true);
            report.gameObject.SetActive(false);
            BuildStalls();
            if (shown == null || stalls.All(st => st.Key != shown)) shown = stalls.FirstOrDefault()?.Key;
            ShowStall(shown);
        }

        public void Close()
        {
            if (!IsOpen) return;
            canvas.gameObject.SetActive(false);
            Closed?.Invoke();
        }

        /// <summary>The stall cards: the vendors with goods on sale now, in the data's order, the seasonings after the 面米铺.</summary>
        void BuildStalls()
        {
            foreach (Transform c in stallList) Destroy(c.gameObject);
            stalls.Clear();
            var keys = new List<(string key, string vendor)>();
            foreach (var g in session.MarketGoods())
            {
                if (g.Any(i => !i.IsSeasoning)) keys.Add((g.Key, g.Key));
                if (g.Any(i => i.IsSeasoning)) keys.Add((Seasonings, g.Key));
            }
            float h = Mathf.Min(92, (750 - (keys.Count - 1) * 10) / (float)Mathf.Max(1, keys.Count));
            for (int k = 0; k < keys.Count; k++)
            {
                var st = new Stall { Key = keys[k].key, Vendor = keys[k].vendor };
                var rt = UIKit.Place(stallList, "Stall_" + st.Key, 0, k * (h + 10), 300, h);
                var btn = UIKit.Button(rt, null, 0, UIKit.Card, UIKit.Ink, () => ShowStall(st.Key));
                st.Bg = (Image)btn.targetGraphic;
                // the stall itself (WhiteModel/build_stall.py, baked to Food3D/Stall_<key>), then its name
                float pic = 0;
                if (StallModel.TryGetValue(st.Key, out var model) && Resources.Load<Sprite>("Food3D/Stall_" + model) is { } stallPic)
                {
                    pic = h - 6;
                    var img = UIKit.Img(rt, "Stall", stallPic, Color.white, new Vector2(0, 0.5f), new Vector2(0, 0.5f), preserveAspect: true);
                    img.rectTransform.anchoredPosition = new Vector2(6 + pic / 2, 0);
                    img.rectTransform.sizeDelta = new Vector2(pic, pic);
                }
                float curl = UIKit.HasKit ? -26 : 0;   // (off the plaque's right curl)
                st.Name = UIKit.Label(UIKit.Rect(rt, "Name", new Vector2(0, 0.42f), Vector2.one, new Vector2(14 + pic, 0), new Vector2(curl, 0)), Loc.T(st.Key), 34, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(14);
                st.Note = UIKit.Label(UIKit.Rect(rt, "Note", Vector2.zero, new Vector2(1, 0.48f), new Vector2(14 + pic, 4), new Vector2(curl, 0)), "", 22, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(10);
                stalls.Add(st);
            }
        }

        /// <summary>Which dressing of the stall model each stall card shows.</summary>
        static readonly Dictionary<string, string> StallModel = new()
        {
            ["面米铺"] = "grain", [Seasonings] = "seasoning", ["菜贩"] = "greens", ["肉铺"] = "meat", ["禽蛋铺"] = "poultry",
            ["鱼行"] = "fish", ["豆腐坊"] = "tofu", ["酱菜干货铺"] = "dried",
        };

        IEnumerable<Ingredient> GoodsOf(string key)
        {
            if (key == null) return Enumerable.Empty<Ingredient>();
            var vendor = VendorOf(key);
            return session.MarketGoods().Where(g => g.Key == vendor).SelectMany(g => g).Where(i => i.IsSeasoning == (key == Seasonings));
        }

        string VendorOf(string key) => stalls.FirstOrDefault(st => st.Key == key)?.Vendor ?? key;

        /// <summary>The goods of a stall, a card each, four to a row.</summary>
        void ShowStall(string key)
        {
            shown = key;
            foreach (Transform c in goodsArea) Destroy(c.gameObject);
            goods.Clear();
            var list = GoodsOf(key).ToList();
            int rows = Mathf.Max(1, (list.Count + 3) / 4);
            float w = (1410 - 3 * 18) / 4f, h = Mathf.Min(300, (640 - (rows - 1) * 16) / (float)rows);
            for (int n = 0; n < list.Count; n++)
                goods.Add(BuildCard(list[n], (n % 4) * (w + 18), (n / 4) * (h + 16), w, h));
            vendorName.text = key == Seasonings ? $"{Loc.T(key)}·{Loc.T(VendorOf(key))}" : Loc.T(key);
            Refresh();
        }

        Goods BuildCard(Ingredient ing, float x, float y, float w, float h)
        {
            var g = new Goods { Ing = ing };
            var card = UIKit.Place(goodsArea, "Card_" + ing.Id, x, y, w, h);
            UIKit.Panel(card, UIKit.Card, false);
            float pic = Mathf.Min(104, h * 0.36f);
            var sprite = Resources.Load<Sprite>("Food3D/" + ing.Id) ?? Resources.Load<Sprite>("Food/" + ing.Id);
            var img = UIKit.Img(card, "Pic", sprite, Color.white, new Vector2(0, 1), new Vector2(0, 1), preserveAspect: true);
            img.rectTransform.pivot = new Vector2(0, 1);
            img.rectTransform.anchoredPosition = new Vector2(12, -10);
            img.rectTransform.sizeDelta = new Vector2(pic, pic);
            UIKit.Label(UIKit.Place(card, "Name", pic + 20, 8, w - pic - 28, 46), ing.Name, 32, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(18);
            g.Have = UIKit.Label(UIKit.Place(card, "Have", pic + 20, 52, w - pic - 28, 30), "", 24, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(13);
            g.Uses = UIKit.Label(UIKit.Place(card, "Uses", pic + 20, 80, w - pic - 32, Mathf.Max(30, pic + 14 - 80)), "", 19, UIKit.InkSoft, TextAnchor.UpperLeft).Fit(12);   // (two lines for the English dishes, down to the price row)

            // 普通 / 优质, each with its price for this many
            float row = pic + 18;
            if (ing.HasPremium)
            {
                var n = UIKit.Place(card, "Normal", 12, row, (w - 36) / 2, 44);
                var nb = UIKit.Button(n, null, 0, UIKit.Paper, UIKit.Ink, () => SetGrade(ing, Grade.Normal));
                g.Normal = (Image)nb.targetGraphic;
                g.NormalText = UIKit.Label(n, "", 24, UIKit.Ink).Fit(12).Between();
                var pr = UIKit.Place(card, "Premium", 24 + (w - 36) / 2, row, (w - 36) / 2, 44);
                var pb = UIKit.Button(pr, null, 0, UIKit.Paper, UIKit.Ink, () => SetGrade(ing, Grade.Premium));
                g.Premium = (Image)pb.targetGraphic;
                g.PremiumText = UIKit.Label(pr, "", 24, UIKit.Ink).Fit(12).Between();
            }
            else
                g.NormalText = UIKit.Label(UIKit.Place(card, "Price", 12, row, w - 24, 44), "", 24, UIKit.Ink, TextAnchor.MiddleLeft).Fit(14);

            // how many: −, the count, +, +10
            float q = row + 52, bw = (w - 24 - 3 * 8) / 4;
            UIKit.Button(UIKit.Place(card, "Less", 12, q, bw, 50), "−", 34, UIKit.Paper, UIKit.Ink, () => Add(ing, -1));
            var qty = UIKit.Place(card, "Qty", 12 + (bw + 8), q, bw, 50);
            UIKit.Panel(qty, Color.white, false);
            g.Qty = UIKit.Label(qty, "0", 30, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            UIKit.Button(UIKit.Place(card, "More", 12 + 2 * (bw + 8), q, bw, 50), "+", 34, UIKit.Paper, UIKit.Ink, () => Add(ing, 1));
            UIKit.Button(UIKit.Place(card, "Ten", 12 + 3 * (bw + 8), q, bw, 50), "+10", 28, UIKit.Paper, UIKit.Ink, () => Add(ing, 10));
            g.Line = UIKit.Label(UIKit.Place(card, "Line", 16, q + 54, w - 32, Mathf.Max(28, h - q - 54 - 14)), "", 21, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(13);   // (clear of the card's rim)
            return g;
        }

        // ------------------------------------------------------------------ actions

        void SetGrade(Ingredient ing, Grade grade)
        {
            cart.TryGetValue(ing.Id, out var c);
            cart[ing.Id] = (grade, c.qty);
            Refresh();
        }

        void Add(Ingredient ing, int n)
        {
            cart.TryGetValue(ing.Id, out var c);
            cart[ing.Id] = (c.grade, Mathf.Max(0, c.qty + n));
            Refresh();
        }

        RectTransform waiterBuy;
        string waiterNote;

        /// <summary>小二代买: his order in the cart, the vendors' answers along the foot (原价、成交价、省下的).</summary>
        void WaiterShop()
        {
            var (order, deals) = session.WaiterShop();
            if (order == null) return;
            cart.Clear();
            foreach (var l in order) cart[l.Id] = (l.Grade, l.Qty);
            int list = session.Pantry.Total(order, _ => 0), paid = session.Pantry.Total(order, session.Market.Discount);
            var got = deals.Where(d => d.cut > 0).Select(d => Loc.F("{0}{1}", Loc.T(d.vendor), Pct(d.cut))).ToList();
            waiterNote = Loc.F("{0}照着菜单配好了：原价 {1} 文，成交 {2} 文，省下 {3} 文", session.Buyer?.Name ?? Loc.T("小二"), Wen(list), Wen(paid), Wen(list - paid))
                         + (got.Count > 0 ? Loc.T("（") + string.Join(Loc.T("、"), got) + Loc.T("）") : "");
            Refresh();
        }

        void Bargain(int option)
        {
            var vendor = VendorOf(shown);
            if (vendor == null || session.Market.Asked(vendor)) return;
            session.Bargain(vendor, option);
            Refresh();
        }

        List<OrderLine> Order() =>
            cart.Where(kv => kv.Value.qty > 0).Select(kv => new OrderLine { Id = kv.Key, Grade = kv.Value.grade, Qty = kv.Value.qty }).ToList();

        void Buy()
        {
            var order = Order();
            var got = session.BuyFood(order);
            if (got == null) { Refresh(); return; }
            int cost = got.Sum(a => a.UnitPrice * a.Bought);
            cart.Clear();
            waiterNote = null;
            var lines = got.Select(a =>
            {
                var ing = session.Data.Ingredients[a.Id];
                string what = Loc.F("{0}{1} {2} 份", ing.Name, (ing.HasPremium ? (a.Grade == Grade.Premium ? Loc.T("（优质）") : Loc.T("（普通）")) : ""), a.Bought);
                return a.Found > 0 ? Loc.F("{0}：挑出坏料 {1} 份丢掉，入库 {2}", what, a.Found, a.Kept)
                     : session.Pantry.BadRate(ing, a.Grade, a.Bought) > 0 ? Loc.F("{0}：没挑出坏料，入库 {1}", what, a.Kept) : Loc.F("{0}：入库 {1}", what, a.Kept);
            }).ToList();
            int half = lines.Count > (Loc.English ? 5 : 9) ? (lines.Count + 1) / 2 : lines.Count;   // two columns when there are many (the English lines are longer)
            reportLeft.text = string.Join("\n", lines.Take(half));
            reportRight.text = string.Join("\n", lines.Skip(half));
            reportNote.text = session.AutoInspect
                ? Loc.T("自动验货：坏料挑出来丢掉；约有二十分之一会漏掉，出锅时才发现，那份作废")
                : Loc.T("坏料要自己挑出来丢掉；漏掉的出锅时才发现，那份作废");
            reportSum.text = Loc.F("花了 {0} 文，还剩 {1} 文", Wen(cost), Wen(session.Cash));
            report.gameObject.SetActive(true);
            Refresh();
        }

        // ------------------------------------------------------------------ what the page shows

        void Refresh()
        {
            var data = session.Data;
            var stage = session.Stage;
            var order = Order();
            int cost = session.Pantry.Total(order, session.Market.Discount);
            int mainsAfter = session.Pantry.MainCount + session.MainPortions(order);
            waiterBuy.gameObject.SetActive(session.Buyer != null);
            if (session.LearntBargaining != null)
            {
                waiterNote = Loc.F("{0}看你砍了三回价，学会了：以后可以让他代买", session.LearntBargaining.Name);
                session.LearntBargaining = null;
            }
            info.text = Loc.F("钱 {0} 文　·　库存（主料）{1} / {2} 份　·　{3}", Wen(session.Cash), session.Pantry.MainCount, stage.InventoryCap, (session.AutoInspect ? Loc.T("自动验货") : Loc.T("到货自己验")));

            foreach (var st in stalls)
            {
                bool on = st.Key == shown;
                st.Bg.color = on ? UIKit.Accent : UIKit.Card;
                st.Name.color = on ? Color.white : UIKit.Ink;
                double d = session.Market.Discount(st.Vendor);
                int inCart = order.Where(l => data.Ingredients[l.Id].Vendor == st.Vendor && data.Ingredients[l.Id].IsSeasoning == (st.Key == Seasonings)).Sum(l => l.Qty);
                string asked = d > 0 ? Loc.F("砍成了{0}", Pct(d)) : session.Market.Asked(st.Vendor) ? Loc.T("没砍下来") : "";
                st.Note.text = string.Join(Loc.T("　"), new[] { asked, inCart > 0 ? Loc.F("这趟 {0} 份", inCart) : "" }.Where(x => x != ""));
                st.Note.color = on ? Color.white : UIKit.InkSoft;
            }

            var vendor = VendorOf(shown);
            bool askedHere = vendor != null && session.Market.Asked(vendor);
            foreach (var b in bargainButtons) b.gameObject.SetActive(!fromStreet && !askedHere && vendor != null);
            double cut = session.Market.Discount(vendor);
            bargainNote.text = fromStreet
                ? (!askedHere ? Loc.T("还没讲价：回到街上，在店门口跟店主讲") : cut > 0 ? Loc.F("讲好了：{0}今天的东西都{1}", Loc.T(vendor), Pct(cut)) : Loc.F("{0}今天按原价", Loc.T(vendor)))
                : !askedHere ? "" : cut > 0 ? Loc.F("砍成了：{0}今天的东西都{1}", Loc.T(vendor), Pct(cut)) : Loc.F("没砍下来：{0}今天按原价，不再讲价", Loc.T(vendor));
            bargainNote.color = cut > 0 ? Green : UIKit.InkSoft;

            foreach (var g in goods)
            {
                var ing = g.Ing;
                cart.TryGetValue(ing.Id, out var c);
                int qty = c.qty, n = Mathf.Max(1, qty);
                double bargain = session.Market.Discount(ing.Vendor);
                int have = session.Pantry.Count(ing.Id), haveP = session.Pantry.Count(ing.Id, Grade.Premium);
                g.Have.text = ing.HasPremium && haveP > 0 ? Loc.F("库存 {0} 份（优质 {1}）", have, haveP) : Loc.F("库存 {0} 份", have);
                var uses = session.DishesUsing(ing.Id).Select(r => r.Name).ToList();
                string all = string.Join(Loc.T("、"), uses);
                // (the English dish names run long: past a line's worth, the first and how many more)
                g.Uses.text = uses.Count == 0 ? Loc.T("暂时用不上")
                    : Loc.English && uses.Count > 1 && all.Length > 24
                        ? (uses[0].Length <= 14 ? Loc.F("做{0}等 {1} 道", uses[0], uses.Count - 1) : Loc.F("做 {0} 道菜", uses.Count))   // (a long first name: just how many)
                    : Loc.T("做") + all;
                int pn = session.Pantry.UnitPrice(ing, Grade.Normal, n, bargain);
                if (ing.HasPremium)
                {
                    int pp = session.Pantry.UnitPrice(ing, Grade.Premium, n, bargain);
                    bool prem = c.grade == Grade.Premium;
                    g.Normal.color = prem ? UIKit.Paper : UIKit.Accent;
                    g.Premium.color = prem ? UIKit.Accent : UIKit.Paper;
                    g.NormalText.text = Loc.F("普通 {0} 文", Wen(pn));
                    g.PremiumText.text = Loc.F("优质 {0} 文", Wen(pp));
                    g.NormalText.color = prem ? UIKit.Ink : Color.white;
                    g.PremiumText.color = prem ? Color.white : UIKit.Ink;
                }
                else g.NormalText.text = Loc.F("{0} 文一份", Wen(pn));
                g.Qty.text = qty.ToString();
                // what this line comes to, and what goes with it: the heap discount, how often it comes bad
                int unit = session.Pantry.UnitPrice(ing, c.grade, n, bargain);
                double bad = session.Pantry.BadRate(ing, c.grade, n);
                var notes = new List<string>();
                if (qty > 0) notes.Add(Loc.F("小计 {0} 文", Wen(unit * qty)));
                if (c.grade == Grade.Normal && ing.IsMain && ing.Source == "market")
                    notes.Add(qty >= 20 ? Loc.T("整筐八折") : qty >= 10 ? Loc.T("满十份九折") : Loc.T("十份起九折"));
                if (bad > 0) notes.Add(Loc.F("坏料约 {0}%", Math.Round(bad * 100)));
                if (!ing.IsMain) notes.Add(ing.IsSeasoning ? Loc.T("调料不占库存") : Loc.T("不占库存"));
                g.Line.text = string.Join(" · ", notes);
            }

            // the order as a whole: what it holds, what it costs, what stands in the way
            cartText.text = order.Count == 0 ? Loc.T("还没选东西：点各样东西下面的“+”")
                : Loc.T("这趟：") + string.Join(Loc.T("、"), order.Select(l => $"{data.IngredientName(l.Id)}{(l.Grade == Grade.Premium ? Loc.T("（优）") : "")} {l.Qty}"))
                  + Loc.F("　共 {0} 文", Wen(cost));
            string warn = cost > session.Cash ? Loc.F("钱不够：还差 {0} 文", Wen(cost - session.Cash))
                        : mainsAfter > stage.InventoryCap ? Loc.F("库存放不下：主料会到 {0} / {1} 份", mainsAfter, stage.InventoryCap)
                        : order.Count > 0 ? Loc.F("买下后库存（主料）{0} / {1} 份", mainsAfter, stage.InventoryCap) : "";
            bool blocked = cost > session.Cash || mainsAfter > stage.InventoryCap;
            if (order.Count == 0) waiterNote = null;
            cartWarn.text = !blocked && waiterNote != null ? waiterNote : warn;
            cartWarn.color = blocked ? UIKit.Fire : UIKit.InkSoft;
            // (the order's text makes room for 小二代买 when he is there)
            float right = waiterBuy.gameObject.activeSelf ? 0.545f : 0.68f;
            ((RectTransform)cartText.transform.parent).anchorMax = new Vector2(right, 1);
            ((RectTransform)cartWarn.transform.parent).anchorMax = new Vector2(right, 0.45f);
            bool ok = order.Count > 0 && cost <= session.Cash && mainsAfter <= stage.InventoryCap;
            buyButton.interactable = ok;
            buyButton.image.color = ok ? UIKit.Accent : UIKit.Locked;
        }

        /// <summary>Money in 文 from 1/100 文: whole 文 plainly, else with the fraction.</summary>
        public static string Wen(int cents) => cents % 100 == 0 ? (cents / 100).ToString() : (cents / 100.0).ToString("0.##");

        /// <summary>A price cut as the market says it: 九五折, 九折, 八折.</summary>
        static string Pct(double cut) => Loc.Discount(cut);

        /// <summary>How likely a way of asking works: 九成, 六成, 三成.</summary>
        static string Chance(double p) => Loc.Chance(p);

        // ------------------------------------------------------------------ for the screenshot run

        /// <summary>For the screenshots: show a stall (by its card's name), put things in the order, ask the vendor down.</summary>
        public void DemoShow(string key) => ShowStall(key);
        public void DemoAdd(string id, int n, Grade grade = Grade.Normal)
        {
            var ing = session.Data.Ingredients[id];
            SetGrade(ing, grade);
            Add(ing, n);
        }
        public void DemoBargain(int option) => Bargain(option);
        public void DemoBuy() => Buy();
        public IEnumerable<string> DemoStalls => stalls.Select(st => st.Key);

        /// <summary>For the recording's pointer: a control of the page by its name (Stall_肉铺, Option0, Buy, Ok, Back), or on
        /// the card of one of the goods (Ten, More, Premium on flour).</summary>
        public RectTransform DemoControl(string name, string goodsId = null)
        {
            var within = goodsId == null ? canvas.transform : Find(canvas.transform, "Card_" + goodsId);
            return (RectTransform)Find(within, name);
        }

        static Transform Find(Transform t, string name)
        {
            foreach (Transform c in t)
            {
                if (!c.gameObject.activeSelf) continue;
                if (c.name == name) return c;
                var f = Find(c, name);
                if (f) return f;
            }
            return null;
        }
    }
}
