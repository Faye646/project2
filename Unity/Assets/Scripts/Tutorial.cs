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
    /// 新手教程: the first dish cooked, taught step by step (the user, 2026-12-01, after a playtest: "你要出新手教程，你要
    /// 教我怎么做饭，该点哪里，就像桃源深处有人家的做饭教程那样，现在我完全不会做"). The screen goes dim but for the one
    /// place to tap next, a hand taps at it, and the 系统 (the story's own voice) says in a line what it is and why; only
    /// the lit place takes a tap (a step that only explains goes on at a tap anywhere). The steps: the 案台 from the hall,
    /// the orders, the recipe card, each ingredient into the wok, the 火候 gauge, 出锅 in the gold, 装盘, the tray carried
    /// to the table. Which step is up is read off the game each frame (Decide), so leaving the kitchen half way, or a
    /// dish gone wrong, just brings the right step back.
    ///
    /// The game's clock stands for the whole lesson (no guest's patience runs out while one learns) but while the wok
    /// cooks and one waits for the gold; and there it stops again just before the dish would burn, so the first dish never
    /// burns. Played once, at the first order of day one (flag tut_cook, saved with the game).
    ///
    /// Nothing else can be done meanwhile (the user, 2026-12-01: "指引的意思是，假设我没点，你的游戏手指就一直停在那里等我
    /// 点，也不准我干别的事情"): no way to skip it, Esc doesn't leave the kitchen (Holding), the hand waits at the one place
    /// to tap, every step (those that only explain too) goes on only from there, and a tap anywhere else makes the hand
    /// jump. Where more is lit than is to be tapped (the gauge beside 出锅), the rest is only to be seen.
    /// </summary>
    public class Tutorial : MonoBehaviour
    {
        public const string DoneFlag = "tut_cook";

        GameSession session;
        CookingScreen cooking;
        Func<Camera> hallCam;
        Func<Bounds?> stationBounds;     // the 案台 in the shop, where it is in the world
        Action<Vector3> bringIntoView;   // the shop's camera on a point of it
        Action openKitchen;              // (for the screenshot run: the 案台 tapped)
        Func<bool> kitchenOpening;       // the 案台 tapped, the loading picture up
        Func<RectTransform> marketButton, dayButton;   // the hall's 采购 and 开门营业
        Func<bool> buying;               // the market street (or its page) open
        Func<bool> storyBusy;            // a scene of the story playing or about to: its turn first
        Action closePanels;              // the hall's other pages (菜谱, 地图, 伙计 …) shut when the lesson needs the hall
        Action demoMarket, demoOpen;     // (for the screenshot run: 采购, 开门营业 tapped)
        Func<bool> mapOpen;              // the scroll map up (采购 opens it: the market is chosen on 《清明上河图》)
        Func<RectTransform> marketPin;   // the market's tag on the painting
        Action tapMarketPin;

        Canvas canvas;
        RectTransform root, hand, box;
        readonly Image[] dim = new Image[4];
        readonly Image[] block = new Image[4];   // over what is lit only to be seen (the gauge beside 出锅): taps stop there
        readonly Image[] edges = new Image[4];
        Image catcher, boxTap, ringImg;
        Text speaker, line, more, keyText;
        float ringAt = -9f, nudgeAt = -9f;

        public bool Active { get; private set; }

        /// <summary>The lesson is on: nothing else is to be done (the cooking screen's Esc waits too).</summary>
        public static bool Holding { get; private set; }

        /// <summary>The step up now: "market", "map" (the market chosen on the scroll map), "open" (the morning), "hall", "orders", "pick_open", "pick_card:D02",
        /// "recipe", "put:flour", "gauge", "takeout", "plate", "serve:0", "discard:0", "done"; "back" (out of the kitchen
        /// while there is nothing to cook yet); "wait" while nothing is to be tapped and the game goes on (buying at the
        /// market, the guests coming in), "hold" while it waits for the story's scene or a loading picture.</summary>
        public string Step { get; private set; } = "";

        readonly HashSet<string> seen = new();   // the steps that only explain, gone on from
        bool pausedByMe, served;
        int servingTray = -1;
        Quality? lastOut;                        // what the dish came out as (said at 装盘)
        static readonly Color Dim = new(0.08f, 0.05f, 0.03f, 0.62f);
        static readonly Color DimLight = new(0.08f, 0.05f, 0.03f, 0.36f);   // (the ingredients going in: the recipe card readable)
        int orderPicks;                                                     // the order slip's picks when the lesson began
        static readonly Color Gold = UIKit.Hex("#f2b53a");

        /// <summary>The hall's two buttons of the morning, what is open, and the story's turn (GameFlow's).</summary>
        public void Hall(Func<RectTransform> market, Func<RectTransform> day, Func<bool> atMarket, Func<bool> story, Action shutPanels,
                         Action tapMarket, Action tapOpen)
        {
            marketButton = market;
            dayButton = day;
            buying = atMarket;
            storyBusy = story;
            closePanels = shutPanels;
            demoMarket = tapMarket;
            demoOpen = tapOpen;
        }

        /// <summary>The scroll map (采购 opens it in play): whether it is up, the market's tag on it, and a tap on that.</summary>
        public void Map(Func<bool> open, Func<RectTransform> pin, Action tap)
        {
            mapOpen = open;
            marketPin = pin;
            tapMarketPin = tap;
        }

        public void Build(GameSession s, CookingScreen cook, Func<Camera> cam, Func<Bounds?> station, Action<Vector3> look,
                          Func<bool> opening, Action open)
        {
            session = s;
            cooking = cook;
            hallCam = cam;
            stationBounds = station;
            bringIntoView = look;
            kitchenOpening = opening;
            openKitchen = open;

            canvas = UIKit.Canvas("Tutorial", 25);   // over the cooking screen (10) and the hall, under the story (30)
            canvas.transform.SetParent(transform, false);
            root = (RectTransform)canvas.transform;

            // the dark round the lit place: four panels, each taking the taps that land on it (and making the hand jump);
            // and, inside the lit place, clear ones over what is only to be seen
            for (int i = 0; i < 4; i++)
            {
                dim[i] = UIKit.Img(root, "Dim" + i, null, Dim, Vector2.zero, Vector2.zero);
                dim[i].rectTransform.pivot = Vector2.zero;
                dim[i].raycastTarget = true;
                dim[i].gameObject.AddComponent<Button>().onClick.AddListener(Nudge);
                block[i] = UIKit.Img(root, "Block" + i, null, Color.clear, Vector2.zero, Vector2.zero);
                block[i].rectTransform.pivot = Vector2.zero;
                block[i].raycastTarget = true;
                block[i].gameObject.AddComponent<Button>().onClick.AddListener(Nudge);
            }
            // a gold edge round the lit place, breathing
            for (int i = 0; i < 4; i++)
            {
                edges[i] = UIKit.Img(root, "Edge" + i, null, Gold, Vector2.zero, Vector2.zero);
                edges[i].rectTransform.pivot = Vector2.zero;
                edges[i].raycastTarget = false;
            }
            // a step that only explains: a tap on the lit place (or on what is said) goes on
            catcher = UIKit.Img(root, "Catcher", null, Color.clear, Vector2.zero, Vector2.zero);
            catcher.rectTransform.pivot = Vector2.zero;
            catcher.raycastTarget = true;
            catcher.gameObject.AddComponent<Button>().onClick.AddListener(GoOn);

            ringImg = UIKit.Img(root, "Ripple", RingSprite(), Color.clear, Vector2.zero, Vector2.zero);
            ringImg.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            ringImg.raycastTarget = false;
            var hs = HandSprite();
            var hi = UIKit.Img(root, "Hand", hs, Color.white, Vector2.zero, Vector2.zero);
            hi.raycastTarget = false;
            hand = hi.rectTransform;
            hand.pivot = new Vector2(hs.pivot.x / hs.rect.width, hs.pivot.y / hs.rect.height);   // (at the fingertip)
            hand.sizeDelta = new Vector2(112f * hs.rect.width / hs.rect.height, 112f);

            // what the 系统 says: a paper slip, its name on its corner
            box = UIKit.Rect(root, "Box", Vector2.zero, Vector2.zero);
            box.pivot = Vector2.zero;
            box.sizeDelta = new Vector2(660, 172);
            UIKit.Panel(box, UIKit.Paper).raycastTarget = false;
            var tab = UIKit.Rect(box, "Speaker", new Vector2(0, 1), new Vector2(0, 1));
            tab.pivot = new Vector2(0, 0.5f);
            tab.anchoredPosition = new Vector2(30, 0);
            tab.sizeDelta = new Vector2(150, 44);
            UIKit.Panel(tab, UIKit.Accent, false).raycastTarget = false;
            speaker = UIKit.Label(tab, Loc.T("系统"), 26, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(14);
            line = UIKit.Label(UIKit.Rect(box, "Line", Vector2.zero, Vector2.one, new Vector2(34, 40), new Vector2(-34, -30)), "", 30,
                               UIKit.Ink, TextAnchor.MiddleLeft).Fit(16);
            more = UIKit.Label(UIKit.Rect(box, "More", new Vector2(0, 0), new Vector2(1, 0), new Vector2(34, 8), new Vector2(-30, 40)),
                               Loc.T("点亮处继续 ▸"), 22, UIKit.InkSoft, TextAnchor.MiddleRight, FontStyle.Italic).Fit(12);
            keyText = UIKit.Label(UIKit.Rect(box, "Keys", new Vector2(0, 0), new Vector2(0.6f, 0), new Vector2(34, 8), new Vector2(0, 40)),
                                  "", 22, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(12);
            boxTap = UIKit.Img(box, "Tap", null, Color.clear, Vector2.zero, Vector2.one);
            boxTap.raycastTarget = true;
            boxTap.gameObject.AddComponent<Button>().onClick.AddListener(GoOn);
            foreach (var t in box.GetComponentsInChildren<Text>()) t.raycastTarget = false;
            // (no 跳过: the lesson is the only way on, the user's wish)

            canvas.gameObject.SetActive(false);
        }

        /// <summary>Starts the lesson (GameFlow: day one's first order, once).</summary>
        public void Begin()
        {
            if (Active) return;
            Active = Holding = true;
            seen.Clear();
            orderPicks = cooking.OrderPicks;
            served = false;
            servingTray = -1;
            lastOut = null;
            Step = "";
            canvas.gameObject.SetActive(true);
        }

        /// <summary>Over (its last word tapped). The clock goes on; not again.</summary>
        void Finish()
        {
            if (!Active) return;
            Active = Holding = false;
            Step = "";
            session.Flags.Add(DoneFlag);
            if (pausedByMe) GameSession.Resume();
            pausedByMe = false;
            canvas.gameObject.SetActive(false);
        }

        /// <summary>A step that only explains, gone on from (a tap anywhere); the last one ends the lesson.</summary>
        void GoOn()
        {
            if (!Active || !Explains(Step)) return;
            Sound.Click();
            if (Step == "done") { Finish(); return; }
            seen.Add(Step);
        }

        /// <summary>A tap off the place to tap: the hand jumps, to show where.</summary>
        void Nudge()
        {
            nudgeAt = Time.unscaledTime;
            ringAt = -9f;
        }

        static bool Explains(string step) => step is "recipe" or "gauge" or "done";

        static string Kind(string step) => step.Split(':')[0];
        static string Arg(string step) => step.Contains(':') ? step.Substring(step.IndexOf(':') + 1) : null;

        // ------------------------------------------------------------------ which step

        /// <summary>The step up now, read off the game: what is under way first (a dish on a tray, out of the wok, in the
        /// wok), then what comes before it.</summary>
        string Decide()
        {
            if (served) return "done";
            // the story's turn first (its scenes come between the steps), and nothing under a loading picture
            if (storyBusy != null && storyBusy() || LoadingScreen.Showing || kitchenOpening()) return "hold";
            var phase = session.Day.Phase;
            // the morning: to the market for the food, then the doors open (the user, 2026-12-01: the lesson began only at
            // the first order, and they had gone into the kitchen in the morning and seen none of it: "没看到指引")
            if (phase == DayPhase.BeforeOpening)
            {
                if (buying != null && buying()) return "wait";   // (the street has its own words)
                if (cooking.IsOpen) return "back";
                bool shortOf = session.ShortDishes().Count > 0;   // (every dish of the menu bought for, first)
                if (shortOf && mapOpen != null && mapOpen()) return "map";   // (采购 tapped: the market on the painting next)
                return shortOf ? "market" : "open";
            }
            if (phase != DayPhase.Service) return "wait";
            bool ordered = session.Service.Pending().Any() || session.Trays.Any(t => t != null) || session.InWok.Any(w => w != null);
            if (!ordered && !session.Stoves.Any(s => s.Dish != null))
                return cooking.IsOpen ? "back" : "wait";         // (open, the guests on their way in: nothing to cook yet)
            if (!cooking.IsOpen) return "hall";
            if (!cooking.Ready) return "hold";
            // a dish on a tray: carried out (or, burnt, thrown away)
            for (int i = 0; i < GameSession.TrayCount; i++)
                if (session.Trays[i] is { } t)
                {
                    if (t.q == Quality.Burnt) return "discard:" + i;
                    if (session.PendingCount(t.dish) > 0) return "serve:" + i;
                }
            int k = cooking.PickedStove;
            if (session.InWok[k] is { } w)
            {   // (with 自动装盘 on too: the clock stands, so the tap does it)
                lastOut = w.q;
                return "plate";
            }
            var st = session.Stoves[k].State(GameSession.NowMs);
            if (st is StoveState.Cooking or StoveState.Burning) return seen.Contains("gauge") ? "takeout" : "gauge";
            if (!seen.Contains("orders") && cooking.OrderPicks > orderPicks) seen.Add("orders");   // (a dish picked from the slip)
            if (!seen.Contains("orders")) return "orders";
            var pending = session.Service.Pending().Select(x => x.plate.Dish).FirstOrDefault();
            if (cooking.Selected == null || session.PendingCount(cooking.Selected) == 0)
                return pending == null ? "wait" : cooking.PickerOpen ? "pick_card:" + pending.Id : "pick_open";
            if (!seen.Contains("recipe")) return "recipe";
            var miss = cooking.StillNeeded().FirstOrDefault();
            return miss != null ? "put:" + cooking.StillNeeded().Count() : "wait";   // (how many to go: a step for each)
        }

        // ------------------------------------------------------------------ each frame

        void LateUpdate()
        {
            if (!Active) return;
            string was = Step;
            Step = Decide();
            if (Step != was && Kind(was) == "serve" && Kind(Step) != "serve" && servingTray >= 0 && session.Trays[servingTray] == null)
            {
                served = true;   // the dish carried out: the lesson's last word
                Step = "done";
            }
            if (Kind(Step) == "serve") servingTray = int.Parse(Arg(Step));

            // the clock: standing through the cooking lesson (no guest's patience runs out while one learns) but while the
            // wok cooks and one waits for the gold, and then again just before it burns; running through the morning and
            // while the guests come in (they must be able to); left to the story while its scene plays (it holds it)
            long left = 0;
            if (Step == "takeout") left = session.Stoves[cooking.PickedStove].LeftMs(GameSession.NowMs);
            bool lesson = Step is not ("market" or "map" or "open" or "wait" or "hold" or "back");
            bool stand = lesson && !(Step == "takeout" && left >= 450)   // (the first dish never burns: it waits for the tap)
                         || Step == "hold" && LoadingScreen.Showing && session.Day.Phase == DayPhase.Service;
            if (stand)
            {
                if (!GameSession.Paused) { GameSession.Pause(); pausedByMe = true; }
            }
            else if (pausedByMe)
            {
                if (GameSession.Paused && !(storyBusy != null && storyBusy())) GameSession.Resume();
                pausedByMe = false;
            }
            // the hall's other pages shut when the lesson wants the hall (they would be over what it lights)
            if (Step is "market" or "open" or "hall") closePanels?.Invoke();

            Show(Step, left);
        }

        void Show(string step, long left)
        {
            if (step is "wait" or "hold")
            {
                foreach (var d in dim) d.gameObject.SetActive(false);
                foreach (var b in block) b.gameObject.SetActive(false);
                foreach (var e in edges) e.gameObject.SetActive(false);
                hand.gameObject.SetActive(false);
                ringImg.gameObject.SetActive(false);
                box.gameObject.SetActive(false);
                catcher.gameObject.SetActive(false);
                return;
            }
            var size = root.rect.size;
            Rect? hole = Target(step);
            Rect h = hole ?? new Rect(size.x / 2, size.y / 2, 0, 0);
            if (hole != null)
            {   // a little room round it, and kept on the screen
                h = Rect.MinMaxRect(Mathf.Max(0, h.xMin - 12), Mathf.Max(0, h.yMin - 12), Mathf.Min(size.x, h.xMax + 12), Mathf.Min(size.y, h.yMax + 12));
            }
            Place(dim[0], 0, 0, size.x, h.yMin);                         // under
            Place(dim[1], 0, h.yMax, size.x, size.y - h.yMax);           // over
            Place(dim[2], 0, h.yMin, h.xMin, h.height);                  // left
            Place(dim[3], h.xMax, h.yMin, size.x - h.xMax, h.height);    // right
            foreach (var d in dim)
            {
                d.gameObject.SetActive(true);
                d.color = Kind(step) == "put" ? DimLight : Dim;
            }
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4f);
            const float ew = 5f;   // (the gold edge's width)
            Place(edges[0], h.xMin - ew, h.yMin - ew, h.width + 2 * ew, ew);
            Place(edges[1], h.xMin - ew, h.yMax, h.width + 2 * ew, ew);
            Place(edges[2], h.xMin - ew, h.yMin, ew, h.height);
            Place(edges[3], h.xMax, h.yMin, ew, h.height);
            foreach (var g in edges)
            {
                g.gameObject.SetActive(hole != null);
                g.color = new Color(Gold.r, Gold.g, Gold.b, pulse);
            }

            // inside the lit place, what is only to be seen takes no tap (出锅's gauge): clear panels round the place to tap
            Rect t = h;
            if (hole != null && TapRect(step) is { } tr)
                t = Rect.MinMaxRect(Mathf.Max(h.xMin, tr.xMin - 12), Mathf.Max(h.yMin, tr.yMin - 12), Mathf.Min(h.xMax, tr.xMax + 12), Mathf.Min(h.yMax, tr.yMax + 12));
            Place(block[0], h.xMin, h.yMin, h.width, t.yMin - h.yMin);
            Place(block[1], h.xMin, t.yMax, h.width, h.yMax - t.yMax);
            Place(block[2], h.xMin, t.yMin, t.xMin - h.xMin, t.height);
            Place(block[3], t.xMax, t.yMin, h.xMax - t.xMax, t.height);
            foreach (var b in block) b.gameObject.SetActive(true);

            // a step that only explains: on at a tap on the lit place, or on what is said
            bool explains = Explains(step);
            catcher.gameObject.SetActive(explains && hole != null);
            if (explains) Place(catcher, h.xMin, h.yMin, h.width, h.height);
            boxTap.gameObject.SetActive(explains);
            catcher.transform.SetAsLastSibling();
            box.SetAsLastSibling();

            // the hand: waiting at the place to tap; a tap anywhere else makes it jump
            bool gold = step == "takeout" && cooking.NeedleInGold();
            bool tapHere = hole != null;
            hand.gameObject.SetActive(tapHere);
            ringImg.gameObject.SetActive(tapHere);
            if (tapHere)
            {
                Vector2 tip = TipOf(step, h);
                Vector2 from = tip - size / 2;
                Vector2 p = from.magnitude < size.y * 0.16f ? new Vector2(-0.6f, 0.8f) : from.normalized;   // pointing out from the middle
                float bob = gold ? 6f + 14f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 14f)) : 8f + 16f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 6f));
                float nudge = Mathf.Clamp01(1f - (Time.unscaledTime - nudgeAt) / 0.5f);   // (just tapped off it)
                bob += nudge * 26f * Mathf.Abs(Mathf.Sin((Time.unscaledTime - nudgeAt) * 18f));
                hand.anchoredPosition = tip - p * bob;
                hand.localEulerAngles = new Vector3(0, 0, Mathf.Atan2(p.y, p.x) * Mathf.Rad2Deg - 90f);
                hand.localScale = Vector3.one * (1f + 0.25f * nudge);
                hand.SetAsLastSibling();
                // a ring going out from the fingertip now and then
                float every = gold ? 0.35f : 0.9f;
                if (Time.unscaledTime - ringAt > every) ringAt = Time.unscaledTime;
                float u = Mathf.Clamp01((Time.unscaledTime - ringAt) / 0.5f);
                var rr = ringImg.rectTransform;
                rr.anchoredPosition = tip;
                rr.sizeDelta = Vector2.one * Mathf.Lerp(20f, 96f, 1 - (1 - u) * (1 - u));
                ringImg.color = new Color(1f, 0.72f, 0.2f, 0.9f * (1 - u));
            }

            // what is said, by the lit place (not over it)
            line.text = Say(step, left, gold);
            line.color = gold ? UIKit.Hex("#b8460f") : UIKit.Ink;
            keyText.text = Loc.F("键盘：{0}", KeyName(step));
            more.gameObject.SetActive(explains);
            box.gameObject.SetActive(true);
            box.anchoredPosition = BoxAt(h, hole != null, size);
        }

        static void Place(Image img, float x, float y, float w, float h)
        {
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.zero;
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(Mathf.Max(0, w), Mathf.Max(0, h));
        }

        /// <summary>The place to tap inside the lit one, where they differ: 出锅's button (the gauge beside it only to be
        /// seen). Null: the whole lit place.</summary>
        Rect? TapRect(string step) => step == "takeout" ? Local(cooking.CookButtonRect) : null;

        /// <summary>Where the hand points: the middle of the lit place (of the button, for 出锅 with the gauge lit too).</summary>
        Vector2 TipOf(string step, Rect h)
        {
            if (step == "takeout" && Local(cooking.CookButtonRect) is { } b) return b.center;
            if (Kind(step) == "put" && Local(cooking.ItemRect(cooking.StillNeeded().FirstOrDefault())) is { } first)
                return new Vector2(first.center.x, first.yMin + first.height * 0.55f);   // (one of them shown; any will do)
            return h.center;
        }

        /// <summary>The slip beside the lit place: under it, over it, to its left or right, whichever fits (the bottom middle
        /// with nothing lit).</summary>
        Vector2 BoxAt(Rect h, bool lit, Vector2 size)
        {
            var bs = box.sizeDelta;
            const float m = 26f;
            float cx = Mathf.Clamp(h.center.x - bs.x / 2, 20, size.x - bs.x - 20);
            float cy = Mathf.Clamp(h.center.y - bs.y / 2, 100, size.y - bs.y - 20);
            if (!lit) return new Vector2((size.x - bs.x) / 2, 110);
            var tries = new[]
            {
                new Vector2(cx, h.yMin - m - bs.y),       // under
                new Vector2(cx, h.yMax + m),              // over
                new Vector2(h.xMin - m - bs.x, cy),       // left
                new Vector2(h.xMax + m, cy),              // right
            };
            foreach (var t in tries)
                if (t.x >= 10 && t.y >= 96 && t.x + bs.x <= size.x - 10 && t.y + bs.y <= size.y - 10) return t;
            return new Vector2((size.x - bs.x) / 2, 110);
        }

        // ------------------------------------------------------------------ what is lit, what is said

        /// <summary>The lit place for a step, in the overlay's units from its bottom left corner (null: nothing lit).</summary>
        Rect? Target(string step)
        {
            switch (Kind(step))
            {
                case "hall":
                    if (stationBounds() is not { } b || hallCam() is not { } cam) return null;
                    var r = ScreenRect(b, cam);
                    if (r is not { } sr || sr.xMin < 0 || sr.yMin < 0 || sr.xMax > Screen.width || sr.yMax > Screen.height)
                    {
                        bringIntoView(b.center);   // (off the screen: the camera over it)
                        r = ScreenRect(b, cam);
                    }
                    return r is { } s ? FromScreen(s) : (Rect?)null;
                case "market": return Local(marketButton?.Invoke());
                case "map": return Local(marketPin?.Invoke());
                case "open": return Local(dayButton?.Invoke());
                case "back": return Local(cooking.BackRect);
                case "orders": return Local(cooking.OrdersRect);
                case "pick_open": return Local(cooking.HeaderRect);
                case "pick_card": return Local(cooking.PickerCardRect(Arg(step)));
                case "recipe": return Local(cooking.RecipeRect);
                case "put":   // every ingredient still wanted, lit together
                    Rect? all = null;
                    foreach (var need in cooking.StillNeeded())
                        if (Local(cooking.ItemRect(need)) is { } nr)
                            all = all is { } a ? Rect.MinMaxRect(Mathf.Min(a.xMin, nr.xMin), Mathf.Min(a.yMin, nr.yMin), Mathf.Max(a.xMax, nr.xMax), Mathf.Max(a.yMax, nr.yMax)) : nr;
                    return all;
                case "gauge": return Local(cooking.GaugeRect);
                case "takeout":
                    var g = Local(cooking.GaugeRect);
                    var bt = Local(cooking.CookButtonRect);
                    if (g is { } gr && bt is { } br)
                        return Rect.MinMaxRect(Mathf.Min(gr.xMin, br.xMin), Mathf.Min(gr.yMin, br.yMin), Mathf.Max(gr.xMax, br.xMax), Mathf.Max(gr.yMax, br.yMax));
                    return bt ?? g;
                case "plate": return Local(cooking.CookButtonRect);
                case "serve":
                case "discard": return Local(cooking.TrayRect(int.Parse(Arg(step))));
                case "done": return Local(cooking.HeaderRect);
            }
            return null;
        }

        string Say(string step, long left, bool gold)
        {
            var dish = cooking.Selected;
            switch (Kind(step))
            {
                case "market":
                    if (session.Pantry.MainCount == 0) return Loc.T("开店先得有菜：点「采购」，去集市买菜。");
                    var shortOf = session.ShortDishes();
                    string what = string.Join(Loc.T("；"), shortOf.Select(x => Loc.F("{0}缺{1}", x.dish.Name,
                                                    string.Join(Loc.T("、"), x.missing.Select(session.Data.IngredientName)))));
                    return Loc.F("菜还没买齐，这样开不了店：{0}。点「采购」接着买。", what);
                case "map": return Loc.T("这是卷轴地图：张择端的《清明上河图》。集市在虹桥对岸，点「集市」过桥去买菜。");
                case "open": return Loc.T("菜买好了！点「开门营业」，等客人上门。");
                case "back":
                    return session.Day.Phase == DayPhase.BeforeOpening ? Loc.T("还没开门，厨房先不用：点「返回前堂」。")
                                                                       : Loc.T("客人还没点菜：先点「返回前堂」，等一会儿。");
                case "hall": return Loc.T("客人点好菜了！点「案台」，进后厨做菜。");
                case "orders": return Loc.T("这是客人点的菜：几号桌、点了什么、还能等多久。点一道你想先做的菜，旁边就出现它的配方。");
                case "pick_open": return Loc.T("先选要做的菜：点这里。");
                case "pick_card":
                    var r = session.Data.Recipes.FirstOrDefault(x => x.Id == Arg(step));
                    return Loc.F("选「{0}」，客人点了它。", r?.Name ?? "");
                case "recipe": return Loc.F("这张卡写着「{0}」要用的食材。照着它，一样一样放进锅里。", dish?.Name ?? "");
                case "put":
                    return Loc.F("把配方上的食材点进锅里，亮着的都能点，先后随你（还差 {0} 样）。放齐了就自动开火。", cooking.StillNeeded().Count());
                case "gauge": return Loc.T("开火了！火候表上的指针会左右摆：摆到金色里出锅，就是「完美」。");
                case "takeout":
                    if (left < 450) return Loc.T("时间快到了！马上点「出锅」！");
                    return gold ? Loc.T("就是现在！点「出锅」！") : Loc.T("盯着指针：它一走进金色，就点「出锅」。");
                case "plate":
                    string said = lastOut switch
                    {
                        Quality.Perfect or Quality.Immortal => Loc.T("完美！"),
                        Quality.Underdone => Loc.T("没熟……也能端上去，只是评价差些；下回等指针进金色再点。"),
                        Quality.Good => Loc.T("不错！"),
                        _ => "",
                    };
                    return said + Loc.T("点「装盘」，菜会放到左边的托盘上。");
                case "serve": return Loc.T("点这个托盘，把菜端给客人。");
                case "discard": return Loc.T("这盘糊了，点托盘倒掉，再做一份。");
                case "done": return Loc.T("端上桌了！其余的菜也这样做：放食材 → 金色里出锅 → 装盘 → 点托盘。换菜点左上角。");
            }
            return "";
        }

        /// <summary>A UI rect of another overlay canvas, in this overlay's units from its bottom left corner.</summary>
        Rect? Local(RectTransform rt)
        {
            if (rt == null || !rt.gameObject.activeInHierarchy) return null;
            var c = new Vector3[4];
            rt.GetWorldCorners(c);   // (an overlay canvas: world is screen pixels)
            return FromScreen(Rect.MinMaxRect(c.Min(v => v.x), c.Min(v => v.y), c.Max(v => v.x), c.Max(v => v.y)));
        }

        Rect FromScreen(Rect s)
        {
            float k = canvas.scaleFactor <= 0 ? 1f : canvas.scaleFactor;
            return new Rect(s.x / k, s.y / k, s.width / k, s.height / k);
        }

        /// <summary>A box of the world on the screen (pixels), or null when it is behind the camera.</summary>
        static Rect? ScreenRect(Bounds b, Camera cam)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var p = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var s = cam.WorldToScreenPoint(p);
                if (s.z < 0) return null;
                x0 = Mathf.Min(x0, s.x); y0 = Mathf.Min(y0, s.y); x1 = Mathf.Max(x1, s.x); y1 = Mathf.Max(y1, s.y);
            }
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        // ------------------------------------------------------------------ the keyboard

        /// <summary>A step's own key, besides Space and Enter (which do what the lit place does in every step).</summary>
        static UnityEngine.InputSystem.Key OwnKey(string step) => Kind(step) switch
        {
            "put" => UnityEngine.InputSystem.Key.E,
            "hall" => UnityEngine.InputSystem.Key.K,
            "market" or "map" => UnityEngine.InputSystem.Key.B,
            "open" => UnityEngine.InputSystem.Key.O,
            "serve" or "discard" => UnityEngine.InputSystem.Key.F,
            "back" => UnityEngine.InputSystem.Key.Escape,
            "pick_open" => UnityEngine.InputSystem.Key.Q,
            _ => UnityEngine.InputSystem.Key.None,
        };

        static string KeyName(string step)
        {
            var k = OwnKey(step);
            string own = k == UnityEngine.InputSystem.Key.None ? null : k == UnityEngine.InputSystem.Key.Escape ? "Esc" : k.ToString();
            return own == null ? Loc.T("空格") : own + " / " + Loc.T("空格");
        }

        /// <summary>The keyboard in a step (GameFlow.HandleKeys gives it every key while a step is up, and nothing else gets
        /// any): Space or Enter, or the step's own key, does what the lit place does; any other key, nothing.</summary>
        public void Keys()
        {
            if (!Active || Step is "wait" or "hold" or "") return;
            var own = OwnKey(Step);
            bool go = KeyInput.Go || own != UnityEngine.InputSystem.Key.None && KeyInput.Down(own);
            if (go) ActNow(Step);
        }

        /// <summary>What a tap on the lit place does in a step.</summary>
        void ActNow(string step)
        {
            switch (Kind(step))
            {
                case "market": demoMarket?.Invoke(); break;
                case "map": tapMarketPin?.Invoke(); break;
                case "open": demoOpen?.Invoke(); break;
                case "back": cooking.Close(); break;
                case "hall": openKitchen?.Invoke(); break;
                case "orders": seen.Add("orders"); break;   // (Space: the dish picked already, the oldest order's)
                case "recipe": case "gauge": case "done": GoOn(); break;
                case "pick_open": cooking.DemoOpenPicker(); break;
                case "pick_card": cooking.DemoChoose(Arg(step)); break;
                case "put": if (cooking.StillNeeded().FirstOrDefault() is { } next) cooking.DemoTap(next); break;
                case "takeout": cooking.DemoTakeOut(); break;
                case "plate": cooking.DemoPlate(); break;
                case "serve": case "discard": cooking.DemoServe(int.Parse(Arg(step))); break;
            }
        }

        // ------------------------------------------------------------------ for the screenshot run

        /// <summary>Does what the step `step` asks, as a player following it would (a moment after it came up), if it is
        /// still the one up; then waits for the next (the screenshot run pictures each before it is done).</summary>
        public IEnumerator DemoAct(string step)
        {
            yield return new WaitForSecondsRealtime(0.35f);
            if (Step != step) yield break;
            if (step == "takeout")
            {   // (as a player would: the moment the needle is in the gold)
                float until = Time.realtimeSinceStartup + 8f;
                while (Step == "takeout" && !cooking.NeedleInGold() && Time.realtimeSinceStartup < until) yield return null;
                if (Step != "takeout") yield break;
            }
            ActNow(step);
            float done = Time.realtimeSinceStartup + 4f;
            while (Active && Step == step && Time.realtimeSinceStartup < done) yield return null;
        }

        // ------------------------------------------------------------------ the pictures

        static Sprite handSprite, ringSprite;

        /// <summary>A cartoon hand pointing up (a fist, the forefinger out, a blue cuff: the shop's curtain blue), white
        /// with an ink edge and a soft shadow, drawn 4×4 supersampled; its pivot at the fingertip.</summary>
        static Sprite HandSprite()
        {
            if (handSprite) return handSprite;
            const int W = 128, H = 168, ss = 4;
            var skin = new Color(1f, 0.973f, 0.925f);
            var ink = UIKit.Ink;
            var cuff = UIKit.Accent;
            var px = new Color[W * H];
            float Hand(Vector2 p) => Mathf.Min(Mathf.Min(Capsule(p, new Vector2(48, 98), new Vector2(48, 146), 13.5f),
                                                         RoundBox(p, new Vector2(66, 70), new Vector2(36, 34), 18)),
                                               Mathf.Min(Mathf.Min(Circle(p, new Vector2(70, 99), 12.5f), Circle(p, new Vector2(88, 95), 12f)),
                                                         Capsule(p, new Vector2(32, 64), new Vector2(44, 80), 11f)));
            float Cuff(Vector2 p) => RoundBox(p, new Vector2(68, 24), new Vector2(31, 15), 7);
            for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                Color sum = Color.clear;
                for (int sy = 0; sy < ss; sy++)
                for (int sx = 0; sx < ss; sx++)
                {
                    var p = new Vector2(x + (sx + 0.5f) / ss, y + (sy + 0.5f) / ss);
                    float dc = Cuff(p), dh = Hand(p);
                    Color c;
                    if (dc <= 0) c = dc < -3.5f ? cuff : ink;
                    else if (dh <= 0)
                    {
                        // the forefinger parted from the fist by a line where it comes out of it; a little shade to the right
                        bool crease = Mathf.Abs(p.y - 101f) < 1.6f && p.x > 36f && p.x < 60f && dh < -3.5f;
                        c = dh < -3.5f && !crease ? Color.Lerp(skin, new Color(0.93f, 0.86f, 0.78f), Mathf.Clamp01((p.x - 60f) / 50f)) : ink;
                    }
                    else
                    {
                        float sh = Mathf.Min(Hand(p - new Vector2(3, -4)), Cuff(p - new Vector2(3, -4)));
                        c = sh <= 0 ? new Color(0, 0, 0, 0.22f) : Color.clear;
                    }
                    sum += new Color(c.r * c.a, c.g * c.a, c.b * c.a, c.a);
                }
                float n = ss * ss;
                float a = sum.a / n;
                px[y * W + x] = a > 0 ? new Color(sum.r / n / a, sum.g / n / a, sum.b / n / a, a) : Color.clear;
            }
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            tex.SetPixels(px);
            tex.Apply();
            return handSprite = Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(48f / W, 159f / H), 100);
        }

        static float Capsule(Vector2 p, Vector2 a, Vector2 b, float r)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude - r;
        }

        static float RoundBox(Vector2 p, Vector2 c, Vector2 half, float r)
        {
            var q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + Vector2.one * r;
            return new Vector2(Mathf.Max(q.x, 0), Mathf.Max(q.y, 0)).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0) - r;
        }

        static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;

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
    }
}
