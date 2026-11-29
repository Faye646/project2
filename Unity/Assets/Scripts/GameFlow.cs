using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BianHe.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 初始·1桌 demo flow. The shop floor is a pannable, zoomable 3D view; tapping the 案台 switches
    /// to the flat cooking screen, and 返回前堂 switches back. While the cooking screen is up the 3D
    /// camera draws nothing, so the two screens never overlap. The hall HUD runs the business day:
    /// 开门前 → 营业 (6 minutes) → 打烊结算 → next day.
    ///
    /// The shop grows with the 声望 stage: shops[0] is 初始·1桌, shops[1…5] the shop at 一级 … 五级 (build_shop.py); the day
    /// after an upgrade opens in the new shop. Its tables are bought one at a time, and the 二楼 with the 雅间 is paid for
    /// once (《玩法与数值》04 桌椅与扩建; Premises): the 添置 page, or a tap on the next table standing as a sketch.
    ///
    /// Run a player with  -shots &lt;folder&gt;  to save the demo screenshots there and quit;  -stage &lt;id&gt;  (1_1, 1_2, 1_3, 2 … 5)
    /// starts at that stage, with every table it allows bought;  -own &lt;n&gt;  makes it the first n tables instead (6 and up:
    /// the 二楼 among them, open);  -cash &lt;文&gt;  sets the money;  -shopshot &lt;folder&gt;  photographs that stage's shop with
    /// every table taken, then quits;  -buyshots &lt;folder&gt;  photographs buying the next table or the 二楼, then quits.
    /// -plaintoon  draws everything in plain 三渲二, the watercolor off;  -firstday  plays the first day by itself
    /// (PlayFirstDay: the editor recording, Unity/Tools/record_editor.py);  -showshop  shows the restaurant off,
    /// nothing played (PlayShopShowcase, the same recording with --showshop);  -gamedemo  plays the whole game as it stands by
    /// itself, from the first morning to 五级 and the later dishes (PlayGameDemo, for Unity/Tools/record_video.py).
    /// </summary>
    public class GameFlow : MonoBehaviour
    {
        public CameraRig rig;
        public Transform level;     // the shop on show (one of shops)
        public Transform[] shops;   // 初始, 一级 … 五级 (missing ones null: the nearest lower one stands in)
        public Transform cookSet;   // the 3D kitchen counter set the cooking screen looks at
        public string stationName = "K_AnTai";

        static readonly int PlainToonId = Shader.PropertyToID("_PlainToon");

        GameSession session;
        CookingScreen cooking;
        CookStation station;
        Canvas hud;
        GuestViews guests;
        ShopFloor floor;
        MarketScreen market;
        RectTransform marketButton;
        GameObject marketDot;
        // 时空门: its button under 采购 (a dot on it the morning it first opens) and its strip of modern food
        PortalScreen portal;
        RectTransform portalButton;
        GameObject portalDot;
        // the story (《剧情与对话》), the 伙计 page, the 正店比拼's boards, and their HUD buttons
        DialogueScreen dialogue;
        StoryDirector story;
        StaffScreen staffScreen;
        ContestScreen contestScreen;
        RecipeBook recipeBook;
        MapScreen map;
        RectTransform staffButton, contestButton, champion;
        GameObject staffDot;
        bool contestBoardShown, gameEntered;
        Text titleText, statusText, noticeText;
        float noticeUntil;
        Text dayText;
        Button dayButton;
        Text dayButtonText;
        RectTransform homeButton;   // 全景
        RectTransform settlement;
        Text settlementText;
        int sceneMask;
        Vector3 homeCenter;
        float homeSize;
        int shopIndex = -1;
        bool building;              // a bought table popping in or the 二楼 going up: hands off meanwhile
        int panelCash;              // the money the 添置 page last showed

        // 添置桌椅: the button under 全景 (a dot on it when something can be bought now) and its page
        RectTransform buyButton, shopPanel;
        GameObject buyDot;
        Text panelSummary, offerName, offerDetail, offerPrice, offerHint, offerButtonText, upstairsNote;
        Button offerButton;
        readonly List<(int table, Image cell, Text label)> mapCells = new();

        void Start()
        {
            Application.targetFrameRate = 60;
            if (EventSystem.current == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));

            var args = System.Environment.GetCommandLineArgs();
            string Arg(string name)
            {
                int k = System.Array.IndexOf(args, name);
                return k >= 0 && k + 1 < args.Length ? args[k + 1] : null;
            }
            SetUpLanguage(Arg("-lang"));
            bool firstDay = System.Array.IndexOf(args, "-firstday") >= 0;
            bool gameDemo = System.Array.IndexOf(args, "-gamedemo") >= 0;
            bool stageDemo = System.Array.IndexOf(args, "-stagedemo") >= 0;
            session = new GameSession(firstDay || gameDemo || stageDemo ? FirstDaySeed() : null);
            // the story plays in ordinary play; the screenshot and demo runs go as they always went (-nostory: off in play too)
            string[] scriptedRuns = { "-shots", "-shopshot", "-buyshots", "-stoveshots", "-marketshots", "-portalshots", "-autoshots", "-uishots",
                                      "-video", "-hallvideo", "-firstday", "-gamedemo", "-stagedemo", "-showshop", "-wok", "-nostory" };
            bool storyRun = System.Array.IndexOf(args, "-storyshots") >= 0;
            bool storyOn = !scriptedRuns.Any(a => System.Array.IndexOf(args, a) >= 0) || storyRun;
            if (storyRun) SaveGame.Disabled = true;   // the test run plays a new game and saves nothing over the player's
            if (!storyOn || storyRun) Application.runInBackground = true;   // the screenshot and demo runs go on behind other windows
            session.Scripted = !storyOn;
            // -plaintoon: plain 三渲二, the watercolor off (WatercolorLit's _PlainToon)
            Shader.SetGlobalFloat(PlainToonId, System.Array.IndexOf(args, "-plaintoon") >= 0 ? 1f : 0f);
            if (Arg("-stage") is { } stageId)
            {
                var stage = session.Data.Stages.FirstOrDefault(x => x.Id == stageId);
                if (stage != null)
                {
                    session.Xp = stage.Xp;
                    session.Premises.Grant(stage.TableCap, session.Day.Day);   // as if every table it allows were bought
                }
                else Debug.LogError($"GameFlow: no stage '{stageId}'");
            }
            if (int.TryParse(Arg("-own"), out int own)) session.Premises.Grant(own, session.Day.Day);
            if (Arg("-stage") is { } st0 && st0 != "1_1") session.SkipChapters();   // started further on: 第一关、第二关 behind
            session.OpenPortalIfDue();   // started at 一级③ or later: the 时空门's first upgrade is behind
            if (int.TryParse(Arg("-cash"), out int cash)) session.Cash = cash * 100;
            session.OpenStoves();   // the stove blocks of the stage started at
            // ordinary play picks up the saved game (if there is one; -newgame starts afresh)
            if (storyOn && System.Array.IndexOf(args, "-newgame") >= 0) SaveGame.Delete();
            if (storyOn && !storyRun && Arg("-stage") == null && SaveGame.Read() is { } saved) saved.Into(session);
            if (shops == null || shops.Length == 0) shops = new[] { level };

            guests = new GameObject("Guests").AddComponent<GuestViews>();
            floor = new GameObject("ShopFloor").AddComponent<ShopFloor>();
            market = new GameObject("Market").AddComponent<MarketScreen>();
            market.Build(session);
            portal = new GameObject("Portal").AddComponent<PortalScreen>();
            portal.Build(session);
            session.Service.Notice += Notice;
            session.Service.Paid += OnPaid;

            dialogue = new GameObject("Dialogue").AddComponent<DialogueScreen>();
            story = new GameObject("Story").AddComponent<StoryDirector>();
            dialogue.Build(s => story.Fill(s));
            story.On = storyOn;
            story.Setup(session, dialogue, Notice, (t, line, secs) => guests.Say(t, line, secs));
            story.Ready = () => !building;
            story.MarketOpen = () => market.IsOpen;
            staffScreen = new GameObject("Staff").AddComponent<StaffScreen>();
            staffScreen.Build(session);
            staffScreen.Upgraded += w => story.WaiterUp(w);
            contestScreen = new GameObject("Contest").AddComponent<ContestScreen>();
            contestScreen.Build(session);
            story.contest = contestScreen;
            recipeBook = new GameObject("RecipeBook").AddComponent<RecipeBook>();
            recipeBook.Build(session);
            map = new GameObject("Map").AddComponent<MapScreen>();
            map.Build(session);
            map.Picked += id =>
            {
                if (id is not ("market" or "dock") || session.Day.Phase != DayPhase.BeforeOpening) return;
                map.Close();
                StartCoroutine(OpenMarket());
            };

            cooking = new GameObject("Cooking").AddComponent<CookingScreen>();
            cooking.Build(session, cookSet);
            cooking.Closed += OnCookingClosed;

            rig.Tapped += OnTap;
            sceneMask = rig.Cam.cullingMask;
            ApplyStage();
            BuildHud();
            // the start screen (进入游戏) in play and in the stage demo; the other runs start straight in
            string[] straightIn = { "-shots", "-shopshot", "-buyshots", "-stoveshots", "-marketshots", "-portalshots", "-autoshots", "-uishots", "-storyshots", "-video",
                                    "-hallvideo", "-firstday", "-gamedemo", "-showshop", "-wok" };
            if (!straightIn.Any(a => System.Array.IndexOf(args, a) >= 0)) BuildStartScreen();
            else EnterGame();

            if (Arg("-record") is { } recordDir) StartCoroutine(RecordFrames(recordDir));
            if (Arg("-shots") is { } shots) StartCoroutine(TakeShots(shots));
            if (Arg("-shopshot") is { } shopShots) StartCoroutine(ShopShot(shopShots));
            if (Arg("-buyshots") is { } buyShots) StartCoroutine(BuyShots(buyShots));
            if (Arg("-stoveshots") is { } stoveShots) StartCoroutine(StoveShots(stoveShots));
            if (Arg("-marketshots") is { } marketShots) StartCoroutine(MarketShots(marketShots));
            if (Arg("-portalshots") is { } portalShots) StartCoroutine(PortalShots(portalShots));
            if (Arg("-uishots") is { } uiShots) StartCoroutine(UiShots(uiShots));
            if (Arg("-storyshots") is { } storyShots) StartCoroutine(PlayStoryShots(storyShots));
            if (Arg("-autoshots") is { } autoShots) StartCoroutine(AutoShots(autoShots));
            if (System.Array.IndexOf(args, "-hallvideo") >= 0) StartCoroutine(PlayHallVideo());   // stocks its own storeroom
            // the screenshot and video runs cook straight away: a storeroom with enough of everything (the first day's: a
            // first morning's buying, 12 of each, well within the storeroom's 60 main portions at 一级①)
            if (firstDay) session.Pantry.Fill(session.OpenRecipes(), 12);
            else if (new[] { "-shots", "-shopshot", "-buyshots", "-stoveshots", "-video", "-wok", "-autoshots" }.Any(a => System.Array.IndexOf(args, a) >= 0))
                session.StockForDemo();
            else if (session.Pantry.MainCount == 0) Notice(Loc.T("先点「采购」去集市买菜"));
            if (System.Array.IndexOf(args, "-video") >= 0) StartCoroutine(PlayForVideo());
            if (firstDay) StartCoroutine(PlayFirstDay());
            if (System.Array.IndexOf(args, "-showshop") >= 0) StartCoroutine(PlayShopShowcase());
            if (gameDemo) StartCoroutine(PlayGameDemo());
            if (stageDemo) StartCoroutine(PlayStageDemo());
            int w = System.Array.IndexOf(args, "-wok");
            if (w >= 0 && w + 1 < args.Length)
                StartCoroutine(WokShots(args[w + 1], w + 2 < args.Length && !args[w + 2].StartsWith("-") ? args[w + 2] : "D08"));
        }

        /// <summary>Which shop a stage keeps: 初始·1桌 for 一级①, the 一级 shop for ②③, then one per level.</summary>
        static int ShopFor(StageInfo s) => s.Id switch { "1_1" => 0, "1_2" or "1_3" => 1, "2" => 2, "3" => 3, "4" => 4, "5" => 5, _ => 0 };

        /// <summary>The shop for the current stage on show, with the tables bought standing in it and the next one for sale
        /// as a sketch; the camera framed on it afresh when the shop changed.</summary>
        void ApplyStage()
        {
            bool changed = UseShop(ShopFor(session.Stage));
            session.TablesInModel = guests.TableCount;
            ShowFloor();
            FitRig(changed);
        }

        /// <summary>The shop's furniture as bought, and the next thing for sale.</summary>
        void ShowFloor() => floor.Show(session.Premises, session.NextOffer, session.Day.Day);

        bool UseShop(int idx)
        {
            idx = Mathf.Clamp(idx, 0, shops.Length - 1);
            while (idx > 0 && shops[idx] == null) idx--;
            if (idx == shopIndex) return false;
            shopIndex = idx;
            for (int k = 0; k < shops.Length; k++)
                if (shops[k]) shops[k].gameObject.SetActive(k == idx);
            level = shops[idx];
            var st = FindDeep(level, stationName);
            station = st ? st.GetComponent<CookStation>() : null;
            if (st && !station)
            {
                station = st.gameObject.AddComponent<CookStation>();
                station.Setup(rig.Cam);
            }
            if (!st) Debug.LogError($"GameFlow: no '{stationName}' under {level.name}");
            guests.Setup(level, rig.Cam);   // (everything in the new shop still stands: its tables are measured whole)
            floor.Setup(level, rig.Cam);
            return true;
        }

        /// <summary>Clamp and zoom limits from what of the shop stands (a sketch included), and with `frame` the whole of it on show.</summary>
        void FitRig(bool frame)
        {
            var b = new Bounds(level.position, Vector3.zero);
            var parts = level.GetComponentsInChildren<Renderer>();
            foreach (var r in parts) b.Encapsulate(r.bounds);
            rig.bounds = new Rect(b.min.x, b.min.z, b.size.x, b.size.z);

            // the shop as the camera sees it: the corners of each part's box in view space (not the corners of the
            // whole shop's box, whose empty corners would push an L-shaped shop off the middle of the screen)
            var rot = Quaternion.Euler(rig.pitch, rig.yaw, 0);
            var inv = Quaternion.Inverse(rot);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var r in parts)
            {
                var rb = r.bounds;
                for (int k = 0; k < 8; k++)
                {
                    var corner = new Vector3((k & 1) == 0 ? rb.min.x : rb.max.x, (k & 2) == 0 ? rb.min.y : rb.max.y, (k & 4) == 0 ? rb.min.z : rb.max.z);
                    var v = inv * corner;
                    x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x);
                    y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
                }
            }
            if (x0 > x1) { x0 = x1 = y0 = y1 = 0; }
            float aspect = (float)Screen.width / Screen.height;
            // room above and below for the HUD (the title and the day's bar at the top, the hint at the bottom)
            homeSize = Mathf.Max((y1 - y0) / 2 * 1.3f, (x1 - x0) / 2 / aspect * 1.08f);
            rig.maxSize = homeSize * 1.15f;
            rig.minSize = 1.8f;
            // pivot on the ground plane where the view ray through the middle of all that meets it
            var c = rot * new Vector3((x0 + x1) / 2, (y0 + y1) / 2, Vector3.Dot(inv * b.center, Vector3.forward));
            var fwd = rot * Vector3.forward;
            float t = (rig.groundHeight - c.y) / fwd.y;
            homeCenter = c + fwd * t;
            if (frame) rig.Frame(homeCenter, homeSize);
        }

        /// <summary>Where the camera's pivot goes, and how much it shows, for this box to fill the view (times `margin`).</summary>
        (Vector3 center, float size) FrameOf(Bounds b, float margin)
        {
            var rot = Quaternion.Euler(rig.pitch, rig.yaw, 0);
            var inv = Quaternion.Inverse(rot);
            float w = 0, h = 0;
            for (int k = 0; k < 8; k++)
            {
                var corner = new Vector3((k & 1) == 0 ? b.min.x : b.max.x, (k & 2) == 0 ? b.min.y : b.max.y, (k & 4) == 0 ? b.min.z : b.max.z);
                var v = inv * (corner - b.center);
                w = Mathf.Max(w, Mathf.Abs(v.x));
                h = Mathf.Max(h, Mathf.Abs(v.y));
            }
            var fwd = rot * Vector3.forward;
            return (b.center + fwd * ((rig.groundHeight - b.center.y) / fwd.y), Mathf.Max(h, w / ((float)Screen.width / Screen.height)) * margin);
        }

        void BuildHud()
        {
            hud = UIKit.Canvas("HUD", 5);
            var root = hud.transform;
            var title = UIKit.Place(root, "Title", 32, 28, 330, 96);
            UIKit.Panel(title, UIKit.Paper);
            titleText = UIKit.Label(title, Loc.T("初始·1桌"), 40, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            var status = UIKit.Place(root, "Status", 32, 136, 330, 110);
            UIKit.Panel(status, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.92f));
            statusText = UIKit.Label(status, "", 28, UIKit.Ink, TextAnchor.MiddleLeft);
            var notice = UIKit.Rect(root, "Notice", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            notice.anchorMin = notice.anchorMax = new Vector2(0.5f, 0);
            notice.pivot = new Vector2(0.5f, 0);
            notice.anchoredPosition = new Vector2(0, 120);   // just above the hint bar, clear of the table bubble
            notice.sizeDelta = new Vector2(1200, 80);
            UIKit.Panel(notice, new Color(UIKit.Ink.r, UIKit.Ink.g, UIKit.Ink.b, 0.88f), false);
            noticeText = UIKit.Label(notice, "", 32, Color.white);
            notice.gameObject.SetActive(false);

            // business day: phase / time left, and the one button that moves the day on
            var day = UIKit.Rect(root, "Day", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            day.pivot = new Vector2(0.5f, 1);
            day.anchoredPosition = new Vector2(-150, -28);
            day.sizeDelta = new Vector2(640, 96);
            UIKit.Panel(day, UIKit.Paper);
            dayText = UIKit.Label(day, "", 32, UIKit.Ink);
            var dayBtn = UIKit.Rect(root, "DayButton", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            dayBtn.pivot = new Vector2(0, 1);
            dayBtn.anchoredPosition = new Vector2(170, -28);
            dayBtn.sizeDelta = new Vector2(260, 96);
            dayButton = UIKit.Button(dayBtn, Loc.T("开门营业"), 38, UIKit.Accent, Color.white, OnDayButton);
            dayButtonText = dayBtn.GetComponentInChildren<Text>();

            var home = homeButton = UIKit.Rect(root, "Home", new Vector2(1, 1), new Vector2(1, 1));
            home.pivot = new Vector2(1, 1);
            home.anchoredPosition = new Vector2(-32, -28);
            home.sizeDelta = new Vector2(200, 96);
            UIKit.Button(home, Loc.T("全景"), 40, UIKit.Paper, UIKit.Ink, () => rig.Frame(homeCenter, homeSize));

            // 添置桌椅, under 全景: a dot on it when something can be bought this moment
            buyButton = UIKit.Rect(root, "Buy", new Vector2(1, 1), new Vector2(1, 1));
            buyButton.pivot = new Vector2(1, 1);
            buyButton.anchoredPosition = new Vector2(-32, -136);
            buyButton.sizeDelta = new Vector2(200, 96);
            UIKit.Button(buyButton, Loc.T("添置"), 40, UIKit.Paper, UIKit.Ink, OpenShopPanel);
            var dot = UIKit.Img(buyButton, "Dot", UIKit.Circle, UIKit.Fire, new Vector2(1, 1), new Vector2(1, 1));
            dot.rectTransform.sizeDelta = new Vector2(30, 30);
            dot.rectTransform.anchoredPosition = new Vector2(-10, -10);
            buyDot = dot.gameObject;

            // 采购, under 添置: before opening only; a dot on it while the storeroom has no main ingredient
            marketButton = UIKit.Rect(root, "Market", new Vector2(1, 1), new Vector2(1, 1));
            marketButton.pivot = new Vector2(1, 1);
            marketButton.anchoredPosition = new Vector2(-32, -244);
            marketButton.sizeDelta = new Vector2(200, 96);
            UIKit.Button(marketButton, Loc.T("采购"), 40, UIKit.Paper, UIKit.Ink, () => { if (!building) StartCoroutine(OpenMarket()); });
            var mdot = UIKit.Img(marketButton, "Dot", UIKit.Circle, UIKit.Fire, new Vector2(1, 1), new Vector2(1, 1));
            mdot.rectTransform.sizeDelta = new Vector2(30, 30);
            mdot.rectTransform.anchoredPosition = new Vector2(-10, -10);
            marketDot = mdot.gameObject;

            // 时空门, under 采购: the system's strip of modern food (before opening, like the market)
            portalButton = UIKit.Rect(root, "Portal", new Vector2(1, 1), new Vector2(1, 1));
            portalButton.pivot = new Vector2(1, 1);
            portalButton.anchoredPosition = new Vector2(-32, -352);
            portalButton.sizeDelta = new Vector2(200, 96);
            UIKit.Button(portalButton, Loc.T("时空门"), 40, UIKit.Paper, PortalScreen.Glow, () => { if (!building) portal.Open(); });
            var pdot = UIKit.Img(portalButton, "Dot", UIKit.Circle, PortalScreen.Glow, new Vector2(1, 1), new Vector2(1, 1));
            pdot.rectTransform.sizeDelta = new Vector2(30, 30);
            pdot.rectTransform.anchoredPosition = new Vector2(-10, -10);
            portalDot = pdot.gameObject;

            // 冠军招牌: once the 正店比拼 is won, a plaque under the money
            champion = UIKit.Place(root, "Champion", 32, 250, 330, 0);
            champion.gameObject.SetActive(false);

            // 伙计, under the money: the 店小二 (a dot on it while one can go up a level, or be taken on)
            staffButton = UIKit.Place(root, "Staff", 32, 262, 200, 96);
            UIKit.Button(staffButton, Loc.T("伙计"), 40, UIKit.Paper, UIKit.Ink, () => { if (!building) staffScreen.Open(); });
            var sdot = UIKit.Img(staffButton, "Dot", UIKit.Circle, UIKit.Fire, new Vector2(1, 1), new Vector2(1, 1));
            sdot.rectTransform.sizeDelta = new Vector2(30, 30);
            sdot.rectTransform.anchoredPosition = new Vector2(-10, -10);
            staffDot = sdot.gameObject;

            // 菜谱, under 伙计: every dish, its card, the achievements
            var book = UIKit.Place(root, "Book", 32, 370, 200, 96);
            UIKit.Button(book, Loc.T("菜谱"), 40, UIKit.Paper, UIKit.Ink, () => { if (!building) recipeBook.Open(); });

            // 地图, under 菜谱: 《清明上河图》 as the scroll map
            var mapButton = UIKit.Place(root, "MapButton", 32, 478, 200, 96);
            UIKit.Button(mapButton, Loc.T("地图"), 40, UIKit.Paper, UIKit.Ink, () => { if (!building) map.Open(); });

            // 开始比拼, beside 开门营业 the mornings after the invitation
            contestButton = UIKit.Rect(root, "Contest", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            contestButton.pivot = new Vector2(0, 1);
            contestButton.anchoredPosition = new Vector2(450, -28);
            contestButton.sizeDelta = new Vector2(260, 96);
            UIKit.Button(contestButton, Loc.T("开始比拼"), 38, UIKit.Fire, Color.white, OnContestButton);
            contestButton.gameObject.SetActive(false);

            var hint = UIKit.Rect(root, "Hint", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            hint.pivot = new Vector2(0.5f, 0);
            hint.anchoredPosition = new Vector2(0, 28);
            hint.sizeDelta = new Vector2(Loc.English ? 1120 : 900, 76);
            UIKit.Panel(hint, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.9f));
            UIKit.Label(hint, Loc.T("单指拖动·双指缩放·点「案台」进入做菜"), 32, UIKit.InkSoft).Fit(20);

            // 打烊结算 panel
            settlement = UIKit.Rect(root, "Settlement", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            settlement.sizeDelta = new Vector2(1000, 820);
            UIKit.Panel(settlement, UIKit.Paper);
            var sTitle = UIKit.Rect(settlement, "Title", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -110), new Vector2(0, -20));
            UIKit.Label(sTitle, Loc.T("打烊结算"), 52, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            var sBody = UIKit.Rect(settlement, "Body", Vector2.zero, Vector2.one, new Vector2(60, 150), new Vector2(-60, -120));
            settlementText = UIKit.Label(sBody, "", 30, UIKit.Ink, TextAnchor.UpperLeft);
            settlementText.lineSpacing = 1.15f;
            settlementText.resizeTextForBestFit = true;   // a day with an upgrade has many lines: they stay clear of 下一天
            settlementText.resizeTextMinSize = 20;
            settlementText.resizeTextMaxSize = 30;
            settlementText.verticalOverflow = VerticalWrapMode.Truncate;
            var next = UIKit.Rect(settlement, "Next", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            next.pivot = new Vector2(0.5f, 0);
            next.anchoredPosition = new Vector2(0, 40);
            next.sizeDelta = new Vector2(300, 90);
            UIKit.Button(next, Loc.T("下一天"), 40, UIKit.Accent, Color.white, NextDay);
            settlement.gameObject.SetActive(false);

            BuildShopPanel(root);
        }

        /// <summary>
        /// 下一天: an upgrade at the settlement opens it in the bigger shop, with one more block of the stove; a 二楼 built
        /// yesterday opens to guests. What is new is said once.
        /// </summary>
        void NextDay()
        {
            session.NextDay();
            ApplyStage();
            var p = session.Premises;
            var before = session.StageBefore;
            bool up = before != null && before != session.Stage;
            var stages = session.Data.Stages;
            int stoves = CookRules.StovesOpen(stages.IndexOf(session.Stage));
            var news = new List<string>();
            if (p.Expanded && p.ExpansionDay == session.Day.Day - 1) news.Add(Loc.T("二楼和雅间开张了，客人可以上楼了"));
            if (up && stoves > CookRules.StovesOpen(stages.IndexOf(before))) news.Add(Loc.F("灶台第 {0} 口锅开了", stoves));
            if (up && session.NextOffer is { Allowed: true } o && p.Next(before, session.Day.Day) is not { Allowed: true })
                news.Add(Loc.F("可以添置{0}了（{1} 文）", session.OfferName(o), o.Price / 100));
            if (session.PortalJustOpened)
            {
                news.Add(Loc.T("时空门第一次升级：每天可以带一种现代食材过来（点「时空门」）"));
                var opened = session.OpenRecipes().Where(r => r.RequiredFlags.Contains(session.Data.Portal.UnlockFlag)).Select(r => r.Name).ToList();
                if (opened.Count > 0) news.Add(Loc.T("新菜：") + Loc.List(opened));
            }
            if (session.Pantry.MainCount == 0) news.Add(Loc.T("库存空了，先点「采购」"));
            var waiter = session.Staff.Waiters.FirstOrDefault(w => w.StartDay == session.Day.Day);
            if (waiter != null) news.Add(Loc.F("{0}今天起上工", waiter.Name));
            if (news.Count > 0) Notice(string.Join(Loc.T("；"), news));
            story.Morning();
            contestBoardShown = false;
            session.Save();
        }

        bool championShown;

        /// <summary>The 冠军招牌 (《玩法与数值》10: hung after the 比拼 is won, for good): a gilt plaque under the money, the
        /// HUD's buttons down the left moved below it.</summary>
        void ShowChampion(bool on)
        {
            if (on == championShown) return;
            championShown = on;
            if (on && champion.childCount == 0)
            {
                champion.sizeDelta = new Vector2(330, 64);
                UIKit.Panel(champion, UIKit.Hex("#f3d9a6"));
                var o = champion.gameObject.AddComponent<Outline>();
                o.effectColor = UIKit.Hex("#b8862f");
                o.effectDistance = new Vector2(3, -3);
                UIKit.Label(champion, Loc.T("冠军招牌·七十二正店之首"), 30, UIKit.Hex("#7a4b12"), TextAnchor.MiddleCenter, FontStyle.Bold).Fit(16);
            }
            champion.gameObject.SetActive(on);
            float shift = on ? 76 : 0;
            foreach (var name in new[] { "Staff", "Book", "MapButton" })
                if (hud.transform.Find(name) is RectTransform rt)
                    rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, -(name == "Staff" ? 262 : name == "Book" ? 370 : 478) - shift);
        }

        int savedState;

        /// <summary>The morning's buying (food, the 时空门, tables, a 小二) is saved as it happens.</summary>
        void AutoSave()
        {
            if (session.Scripted || !gameEntered || session.Day.Phase != DayPhase.BeforeOpening) return;
            int state = session.Cash ^ (session.Pantry.Lots.Count << 20) ^ (session.Staff.Waiters.Count << 26) ^ (session.Premises.Bought.Count << 28) ^ session.Day.Day * 7919;
            if (state == savedState) return;
            savedState = state;
            session.Save();
        }

        /// <summary>The start screen's 进入游戏 (or straight in): a new game asks the shop's name and plays 第一关's opening.</summary>
        void EnterGame()
        {
            if (gameEntered) return;
            gameEntered = true;
            StartCoroutine(story.Begin());
        }

        /// <summary>采购: the first time on day one, 第一关's walk to the market comes first.</summary>
        IEnumerator OpenMarket()
        {
            yield return story.BeforeMarket();
            if (session.Day.Phase == DayPhase.BeforeOpening) market.Open();
        }

        /// <summary>开始比拼: the rivals' board first; then the 比拼 opens as the day's business.</summary>
        void OnContestButton()
        {
            if (!session.ContestOpen || building || contestScreen.IsOpen) return;
            if (session.Pantry.MainCount == 0) { Notice(Loc.T("还没买菜：先点「采购」去集市")); return; }
            StartCoroutine(contestScreen.AskStart(go =>
            {
                if (!go) return;
                market.Close();
                portal.Close();
                story.ContestDay();
                session.OpenShop(contest: true);
                Notice(Loc.T("正店比拼开始：六分钟，今天会有一位特殊顾客"));
            }));
        }

        // ------------------------------------------------------------------ 添置桌椅

        /// <summary>
        /// The 添置 page: what can be bought next (a table, or the 二楼 with 雅间一), its price, and why it can't be bought
        /// yet if it can't; under it every table of the shop by floor, those bought filled in.
        /// </summary>
        void BuildShopPanel(Transform root)
        {
            shopPanel = UIKit.Rect(root, "Shop", Vector2.zero, Vector2.one);
            var dim = UIKit.Rect(shopPanel, "Dim", Vector2.zero, Vector2.one);   // a tap beside the page closes it
            var dimImg = dim.gameObject.AddComponent<Image>();
            dimImg.color = new Color(0.16f, 0.1f, 0.05f, 0.35f);
            var dimBtn = dim.gameObject.AddComponent<Button>();
            dimBtn.transition = Selectable.Transition.None;
            dimBtn.onClick.AddListener(CloseShopPanel);

            var page = UIKit.Rect(shopPanel, "Page", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            page.sizeDelta = new Vector2(1120, 840);
            UIKit.Panel(page, UIKit.Paper);
            var title = UIKit.Rect(page, "Title", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -104), new Vector2(0, -18));
            UIKit.Label(title, Loc.T("添置桌椅"), 52, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            var summary = UIKit.Rect(page, "Summary", new Vector2(0, 1), new Vector2(1, 1), new Vector2(50, -164), new Vector2(-50, -104));
            panelSummary = UIKit.Label(summary, "", 32, UIKit.InkSoft);

            // the next thing for sale: what it is on the left; its price, the button and what stands in the way on the right
            var card = UIKit.Rect(page, "Offer", new Vector2(0, 1), new Vector2(1, 1), new Vector2(50, -424), new Vector2(-50, -184));
            UIKit.Panel(card, UIKit.Card, false);
            offerName = UIKit.Label(UIKit.Rect(card, "Name", new Vector2(0, 0.62f), new Vector2(0.64f, 1), new Vector2(24, 0), new Vector2(0, -8)),
                                    "", 44, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            offerDetail = UIKit.Label(UIKit.Rect(card, "Detail", new Vector2(0, 0), new Vector2(0.64f, 0.62f), new Vector2(24, 14), new Vector2(0, 0)),
                                      "", 30, UIKit.InkSoft, TextAnchor.UpperLeft);
            offerDetail.lineSpacing = 1.15f;
            offerPrice = UIKit.Label(UIKit.Rect(card, "Price", new Vector2(0.64f, 0.66f), new Vector2(1, 1)), "", 46, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            var btn = UIKit.Rect(card, "Buy", new Vector2(0.68f, 0.26f), new Vector2(0.96f, 0.64f));
            offerButton = UIKit.Button(btn, Loc.T("买下"), 40, UIKit.Accent, Color.white, BuyNext);
            var cb = offerButton.colors;
            cb.disabledColor = Color.white;   // its colour is set by hand (grey when it can't be bought)
            offerButton.colors = cb;
            offerButtonText = btn.GetComponentInChildren<Text>();
            offerHint = UIKit.Label(UIKit.Rect(card, "Hint", new Vector2(0.62f, 0), new Vector2(1, 0.26f)), "", 28, UIKit.Fire);

            // every table of the shop, by floor: bought (green), for sale now (blue), the rest (grey)
            var rows = new[] { ("一楼", new[] { 1, 2, 3, 4 }), ("二楼", new[] { 5, 7, 8, 9, 10, 11 }), ("雅间", new[] { 6, 12 }) };
            for (int r = 0; r < rows.Length; r++)
            {
                float y = -452 - r * 82;
                var label = UIKit.Place(page, "Row" + r, 50, -y, 130, 66);
                UIKit.Label(label, Loc.T(rows[r].Item1), 34, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
                var tables = rows[r].Item2;
                for (int i = 0; i < tables.Length; i++)
                {
                    var cell = UIKit.Place(page, $"Table{tables[i]}", 180 + i * 80, -y, 66, 66);
                    var img = UIKit.Panel(cell, UIKit.Locked, false);
                    mapCells.Add((tables[i], img, UIKit.Label(cell, tables[i].ToString(), 32, UIKit.InkSoft, TextAnchor.MiddleCenter, FontStyle.Bold)));
                }
                if (r == 1)
                    upstairsNote = UIKit.Label(UIKit.Place(page, "UpNote", 180 + tables.Length * 80 + 10, -y, 380, 66), "", 28, UIKit.InkSoft, TextAnchor.MiddleLeft);
            }

            var close = UIKit.Rect(page, "Close", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            close.pivot = new Vector2(0.5f, 0);
            close.anchoredPosition = new Vector2(0, 30);
            close.sizeDelta = new Vector2(240, 84);
            UIKit.Button(close, Loc.T("关上"), 36, UIKit.Paper, UIKit.Ink, CloseShopPanel);
            shopPanel.gameObject.SetActive(false);
        }

        void OpenShopPanel()
        {
            if (building || cooking.IsOpen || session.Day.Phase == DayPhase.Settlement) return;
            RefreshShopPanel();
            panelCash = session.Cash;
            shopPanel.gameObject.SetActive(true);
        }

        void CloseShopPanel() => shopPanel.gameObject.SetActive(false);

        void RefreshShopPanel()
        {
            var p = session.Premises;
            int day = session.Day.Day;
            var stage = session.Stage;
            var o = session.NextOffer;
            var open = p.OpenTables(day).ToList();
            panelSummary.text = Loc.F("钱 {0} 文　·　现有 {1} 张桌，「{2}」最多 {3} 张", session.Cash / 100, open.Count, StageShort(stage), stage.TableCap);
            if (o == null)
            {
                bool soon = p.Expanded && !p.ExpansionOpen(day);
                offerName.text = soon ? Loc.T("二楼和雅间修好了") : Loc.T("桌椅都添齐了");
                offerDetail.text = soon ? Loc.T("明天开张，客人就能上楼了。\n二楼再添桌，等开张以后。")
                                        : Loc.F("一楼 4 张，二楼 6 张，雅间 2 间，\n一共 {0} 张桌。", p.Bought.Count);
                offerPrice.text = offerHint.text = "";
                offerButton.gameObject.SetActive(false);
            }
            else
            {
                string where = p.Place(o.Table);
                offerName.text = o.Kind == OfferKind.Expansion ? Loc.T("扩建二楼与雅间")
                               : where == "雅间二" ? Loc.T("雅间二（第 12 张桌）") : Loc.F("第 {0} 张桌（{1}）", o.Table, Loc.T(where));
                offerDetail.text = o.Kind == OfferKind.Expansion ? Loc.T("二楼散座和雅间一，各摆一张桌，连楼梯。\n今天修好，明天开张。")
                                 : where == "雅间二" ? Loc.T("二楼的第二间雅间，配四把凳子。\n买下就摆好，马上能坐客人。")
                                 : Loc.F("摆在{0}，配四把凳子。\n买下就摆好，马上能坐客人。", where == "一楼" ? Loc.T("一楼大堂") : Loc.T("二楼散座"));
                offerPrice.text = Loc.F("{0} 文", o.Price / 100);
                bool money = session.Cash >= o.Price;
                bool ok = o.Allowed && money && session.Day.Phase != DayPhase.Settlement;
                offerButton.gameObject.SetActive(true);
                offerButton.interactable = ok;
                offerButton.image.color = ok ? UIKit.Accent : UIKit.Locked;
                offerButtonText.text = o.Kind == OfferKind.Expansion ? Loc.T("扩建") : Loc.T("买下");
                offerButtonText.color = ok ? Color.white : UIKit.InkSoft;
                offerHint.text = !o.Allowed ? Loc.F("升到「{0}」才能{1}", StageShort(o.NeedsStage), (o.Kind == OfferKind.Expansion ? Loc.T("扩建") : Loc.T("添")))
                               : !money ? Loc.F("还差 {0} 文", (o.Price - session.Cash + 99) / 100) : "";
                offerHint.color = o.Allowed ? UIKit.Fire : UIKit.InkSoft;
            }
            foreach (var (table, cell, label) in mapCells)
            {
                bool bought = p.Bought.Contains(table), seated = open.Contains(table);
                bool forSale = o is { Allowed: true } && o.Tables.Contains(table);
                cell.color = seated ? UIKit.Good : bought ? Color.Lerp(UIKit.Good, UIKit.Paper, 0.55f) : forSale ? UIKit.Accent : UIKit.Locked;
                label.color = seated || forSale ? Color.white : bought ? UIKit.Ink : UIKit.InkSoft;
            }
            var expansionStage = session.Data.Stages.FirstOrDefault(s => s.Id == session.Data.Premises.ExpansionMinStage);
            bool expansionLater = session.Data.Stages.IndexOf(stage) < session.Data.Stages.IndexOf(expansionStage);
            upstairsNote.text = p.Expanded ? (p.ExpansionOpen(day) ? "" : Loc.T("明天开张"))
                              : expansionLater ? Loc.F("「{0}」起可以扩建", StageShort(expansionStage)) : Loc.T("一楼 4 张桌买齐后可以扩建");
            if (o is { Kind: OfferKind.Expansion }) upstairsNote.text = "";
        }

        static string StageShort(StageInfo s) => s == null ? "" : Loc.Stage(s.Id, s.Name);

        /// <summary>买下 on the 添置 page: pays and puts it in, the table popping into place or the 二楼 going up.</summary>
        void BuyNext()
        {
            var o = session.NextOffer;
            if (building || !session.Buy(o))
            {
                RefreshShopPanel();
                return;
            }
            CloseShopPanel();
            StartCoroutine(o.Kind == OfferKind.Expansion ? BuildExpansion(o) : PlaceTable(o));
        }

        /// <summary>A bought table pops into place, then the next one for sale (if any) shows as a sketch.</summary>
        IEnumerator PlaceTable(Offer o)
        {
            building = true;
            floor.Show(session.Premises, null, session.Day.Day);   // the bought one stands, no sketch meanwhile
            yield return floor.PopIn(o.Table);
            building = false;
            ShowFloor();
            FitRig(false);
            Notice(Loc.F("{0}摆好了{1}", session.OfferName(o), (session.Day.Phase == DayPhase.Service ? Loc.T("，马上能坐客人") : "")));
        }

        /// <summary>The 二楼 goes up with the camera on it, then a sign over it says it opens tomorrow; back to the whole shop.</summary>
        IEnumerator BuildExpansion(Offer o)
        {
            building = true;
            rig.InputEnabled = false;
            var (center, size) = FrameOf(floor.ExpansionBounds(o.Tables), 1.25f);
            yield return Glide(center, Mathf.Clamp(size, rig.minSize, homeSize), 0.8f);
            yield return floor.Build(o.Tables);
            ShowFloor();
            Notice(Loc.T("二楼和雅间修好了，明天开张"));
            yield return new WaitForSeconds(1.2f);
            FitRig(false);
            yield return Glide(homeCenter, homeSize, 0.9f);
            rig.InputEnabled = true;
            building = false;
        }

        void OnDayButton()
        {
            var day = session.Day;
            if (day.Phase == DayPhase.BeforeOpening)
            {
                if (session.Pantry.MainCount == 0) { Notice(Loc.T("还没买菜：先点「采购」去集市")); return; }
                market.Close();
                session.OpenShop();
            }
            else if (day.Phase == DayPhase.Service)
            {
                if (session.CanCloseEarly) session.CloseShop();
                else Notice(Loc.T("还有客人在店里，招待完才能打烊"));
            }
        }

        void Notice(string msg) => Notice(null, msg);

        void Notice(Party party, string msg)
        {
            if (msg == Loc.T("没有空桌，走了") && session.CanBuyNow) msg += Loc.T("（点「添置」加桌）");
            noticeText.text = msg;
            noticeText.transform.parent.gameObject.SetActive(true);
            noticeUntil = Time.time + 3f;
        }

        /// <summary>The bill over the table that paid: 结账 N 文.</summary>
        void OnPaid(Party party) => guests.Flash(party.Table, Loc.F("结账 {0} 文", party.Bill / 100));

        void Update()
        {
            if (session == null) return;
            long now = GameSession.NowMs;
            var day = session.Day;
            session.Tick();
            session.TickKitchen();
            story.ContestTick();
            if (session.ColaJustBrought) story.AfterPortal();
            AutoSave();
            guests.Staffed = session.Scripted || session.Staff.OnDuty(day.Day).Any();
            guests.Sync(session.Service, now);
            if (noticeText.transform.parent.gameObject.activeSelf && Time.time > noticeUntil)
                noticeText.transform.parent.gameObject.SetActive(false);
            var stage = session.Stage;
            var next = session.Data.NextStage(session.Xp);
            titleText.text = Loc.Stage(stage.Id, stage.Name);
            statusText.text = Loc.F("钱 {0} 文\n经验 {1}{2}", session.Cash / 100, session.Xp, (next != null ? $" / {next.Xp}" : ""));
            switch (day.Phase)
            {
                case DayPhase.BeforeOpening:
                    dayText.text = Loc.F("第 {0} 天·开门前", day.Day);
                    dayButtonText.text = Loc.T("开门营业");
                    break;
                case DayPhase.Service:
                    long left = day.RemainingMs(now);
                    var sv = session.Service;
                    dayText.text = left > 0
                        ? Loc.F("第 {0} 天·营业 {1}:{2:00}·来客 {3}/{4}", day.Day, left / 60000, left / 1000 % 60, sv.GuestsArrived, sv.Planned)
                        : Loc.F("第 {0} 天·已关门，招待完在座客人", day.Day);
                    dayButtonText.text = Loc.T("提前打烊");
                    break;
                case DayPhase.Settlement:
                    dayText.text = Loc.F("第 {0} 天·打烊结算", day.Day);
                    break;
            }
            bool settling = day.Phase == DayPhase.Settlement;
            dayButton.gameObject.SetActive(!settling);
            var offer = session.NextOffer;
            bool affordable = offer != null && session.Cash >= offer.Price;
            buyButton.gameObject.SetActive(!settling && !building);
            bool morning = day.Phase == DayPhase.BeforeOpening;
            marketButton.gameObject.SetActive(morning && !building);
            contestButton.gameObject.SetActive(morning && !building && session.ContestOpen);
            ShowChampion(session.Flags.Contains(GameSession.ContestWon));
            staffDot.SetActive(session.Staff.Waiters.Any(w => session.Staff.CantUpgrade(w, stage, day.Day, session.Cash) == null) ||
                               session.Staff.Unlocked && session.Staff.CantHire(stage, session.Cash) == null && session.Staff.Waiters.Count == 0);
            marketDot.SetActive(session.Pantry.MainCount == 0);
            if (!morning && market.IsOpen) market.Close();
            portalButton.gameObject.SetActive(morning && !building);
            portalDot.SetActive(session.PortalJustOpened && session.PortalKind == null);
            if (!morning && portal.IsOpen) portal.Close();
            buyDot.SetActive(offer is { Allowed: true } && affordable);
            floor.SetAffordable(affordable);
            if (shopPanel.gameObject.activeSelf)
            {
                if (settling || building) CloseShopPanel();
                else if (session.Cash != panelCash) { panelCash = session.Cash; RefreshShopPanel(); }   // a bill came in
            }
            if (settling && !settlement.gameObject.activeSelf)
            {
                settlementText.text = SettlementText();
                session.Save();
                if (session.ContestToday && !contestBoardShown)
                {
                    contestBoardShown = true;
                    StartCoroutine(story.ContestResult(session.LastContest));
                }
            }
            settlement.gameObject.SetActive(settling && !(session.ContestToday && (story.Busy || contestScreen.IsOpen)));
            if (settling) noticeText.transform.parent.gameObject.SetActive(false);

            station?.SetAlert(session.AnyStoveCooking() ? Loc.T("锅里有菜！") : session.AnyWokDone ? Loc.T("可以装盘") :
                              session.AnyTrayWaiting ? Loc.T("有菜待端") : null);
        }

        string SettlementText()
        {
            var day = session.Day;
            var sv = session.Service;
            int Get(Quality q) => day.Served.TryGetValue(q, out var n) ? n : 0;
            var lines = new List<string>
            {
                Loc.F("第 {0} 天{1}　来客 {2} 人，结账 {3} 人{4}", day.Day, (day.ClosedEarly ? Loc.T("（提前打烊）") : ""), sv.GuestsArrived, sv.GuestsPaid, (sv.GuestsLeft > 0 ? Loc.F("，走了 {0} 人", sv.GuestsLeft) : "")),
                Loc.F("好评 {0}　一般 {1}　差评 {2}", sv.Good, sv.Normal, sv.Bad),
                Loc.F("出菜：完美 {0}　没熟 {1}　糊了 {2}{3}", Get(Quality.Perfect), Get(Quality.Underdone), Get(Quality.Burnt), (sv.Wasted > 0 ? Loc.F("　倒掉 {0}", sv.Wasted) : "")),
                Loc.F("收入 {0} 文　经验 +{1}（共 {2}）", sv.Revenue / 100, sv.Xp, session.Xp),
                Loc.F("明天口碑系数 {0:0.00}", session.Reputation),
            };
            if (session.BoughtToday.Count > 0)
                lines.Add(Loc.T("今天添置：") + string.Join(Loc.T("、"), session.BoughtToday.Select(b => Loc.F("{0} {1} 文", b.what, b.price / 100))));
            if (session.Premises.ExpansionDay == day.Day) lines.Add(Loc.T("二楼和雅间明天开张"));
            if (session.Stage != session.StageBefore)
            {
                lines.Add(Loc.F("升到「{0}」！", Loc.Stage(session.Stage.Id, session.Stage.Name, full: true)));
                var stages = session.Data.Stages;
                int stoves = CookRules.StovesOpen(stages.IndexOf(session.Stage));
                if (stoves > CookRules.StovesOpen(stages.IndexOf(session.StageBefore))) lines.Add(Loc.F("明天灶台多开一口锅（共 {0} 口）", stoves));
                if (session.Premises.Next(session.Stage, day.Day + 1) is { Allowed: true } o &&
                    session.Premises.Next(session.StageBefore, day.Day + 1) is not { Allowed: true })
                    lines.Add(Loc.F("明天可以添置{0}（{1} 文）", session.OfferName(o), o.Price / 100));
            }
            if (session.NewlyOpened.Count > 0) lines.Add(Loc.T("新菜：") + string.Join(Loc.T("、"), session.NewlyOpened.Select(r => r.Name)));
            // the storeroom's day: bought, thrown out at inspection, used, lost at 出锅, spoiled overnight, what is left
            var f = session.Food;
            var data = session.Data;
            var food = new List<string>();
            if (f.Bought > 0) food.Add(Loc.F("买 {0} 份（{1} 文），验货丢掉坏料 {2} 份", f.Bought, MarketScreen.Wen(f.Spent), f.Thrown));
            if (f.Used > 0) food.Add(Loc.F("做菜用掉 {0} 份", f.Used));
            if (f.LostAtWok > 0) food.Add(Loc.F("出锅发现坏料倒掉 {0} 盘", f.LostAtWok));
            if (f.AutoCooked > 0) food.Add(Loc.F("自动做菜 {0} 盘", f.AutoCooked));
            if (food.Count > 0) lines.Add(Loc.T("食材：") + string.Join(Loc.T("，"), food));
            if (f.Spoiled.Count > 0)
                lines.Add(Loc.T("过夜坏掉：") + string.Join(Loc.T("、"), f.Spoiled.Select(kv => $"{data.IngredientName(kv.Key)} {kv.Value}")));
            var left = session.Pantry.Lots.Where(l => data.Ingredients[l.Id].IsMain).GroupBy(l => l.Id)
                .Select(g => $"{data.IngredientName(g.Key)} {g.Sum(l => l.Count)}").ToList();
            lines.Add(Loc.F("剩下（主料 {0}/{1}）：{2}", session.Pantry.MainCount, session.Stage.InventoryCap, (left.Count > 0 ? string.Join(Loc.T("、"), left) : Loc.T("空了，明天要采购"))));
            if (session.WagesPaid > 0) lines.Add(Loc.F("发工钱 {0} 文", session.WagesPaid / 100));
            if (session.WagesOwing) lines.Add(Loc.F("钱不够发工钱：欠小二 {0} 文，有钱了再补", session.Staff.Owed / 100));
            if (session.ContestToday && session.LastContest is { } c)
                lines.Insert(0, Loc.F("正店比拼：{0} 分，第 {1} 名", c.Total, c.Rank));
            return string.Join("\n", lines);
        }

        void OnTap(Vector2 screen)
        {
            if (cooking.IsOpen || building || session.Day.Phase == DayPhase.Settlement) return;
            var ray = rig.Cam.ScreenPointToRay(screen);
            if (Physics.Raycast(ray, out var hit, 500f) && station && hit.collider.GetComponentInParent<CookStation>() == station)
                StartCoroutine(OpenCooking());
            else if (floor.HitSale(screen))   // the table (or the 二楼) for sale, or its price tag
                OpenShopPanel();
        }

        IEnumerator OpenCooking()
        {
            rig.InputEnabled = false;
            station.Flash();
            yield return new WaitForSeconds(0.18f);
            hud.gameObject.SetActive(false);
            station.ShowTag(false);
            rig.Cam.enabled = false;           // the cooking screen has its own camera on the counter set
            cooking.Open();
        }

        void OnCookingClosed()
        {
            rig.Cam.enabled = true;
            hud.gameObject.SetActive(true);
            station.ShowTag(true);
            rig.InputEnabled = true;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var f = FindDeep(c, name);
                if (f) return f;
            }
            return null;
        }

        // ------------------------------------------------------------------ the demo video

        /// <summary>The camera eased from where it is to a new centre and size over `seconds`.</summary>
        IEnumerator Glide(Vector3 center, float size, float seconds)
        {
            Vector3 c0 = rig.Pivot;
            float s0 = rig.Cam.orthographicSize;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float e = Mathf.SmoothStep(0f, 1f, t / seconds);
                rig.Frame(Vector3.Lerp(c0, center, e), Mathf.Lerp(s0, size, e));
                yield return null;
            }
            rig.Frame(center, size);
        }

        /// <summary>
        /// Run a player with  -video  to play the demo by itself for a screen recording (about a minute and a half),
        /// then quit: the shop opens and the first table orders; in the kitchen each ordered dish is cooked the
        /// player's way (its raw ingredients tapped into the wok one by one, tossed, 出锅 in the gold, 装盘 to a
        /// tray) and carried out; the table eating in the hall; then back in the kitchen a run of the other dishes
        /// (raw ingredients tossed, 出锅 in the gold, the finished dish in the wok, plated onto the trays); and the
        /// whole shop again.
        /// </summary>
        IEnumerator PlayForVideo()
        {
            var table = FindDeep(level, "D_Table_1");
            var atTable = table.position + new Vector3(-0.5f, 0, -0.8f);
            yield return new WaitForSecondsRealtime(3.0f);              // the whole shop
            OnDayButton();                                              // 开门营业
            yield return Glide(atTable, 3.2f, 2.5f);
            yield return new WaitForSecondsRealtime(4.0f);              // the guests come in and sit down
            yield return OpenCooking();
            yield return new WaitForSecondsRealtime(1.5f);
            // the orders, cooked the player's way and carried out
            while (cooking.DemoSelectPending() != null)
            {
                yield return new WaitForSecondsRealtime(0.6f);
                foreach (var id in cooking.DemoNeeds())
                {
                    cooking.DemoTap(id);                                // dropped into the wok
                    yield return new WaitForSecondsRealtime(0.35f);
                }
                yield return new WaitForSecondsRealtime(1.8f);          // tossed about
                while (!cooking.NeedleInGold()) yield return null;
                cooking.DemoTakeOut();                                  // 出锅: the finished dish in the wok
                yield return new WaitForSecondsRealtime(1.3f);
                cooking.DemoPlate();                                    // 装盘
                yield return new WaitForSecondsRealtime(1.0f);
                cooking.DemoServeAll();                                 // carried to the table
                yield return new WaitForSecondsRealtime(0.4f);
            }
            // the table eating, their dishes in front of them, and close up on the table
            yield return new WaitForSecondsRealtime(1.0f);
            cooking.Close();
            rig.Frame(atTable, 3.2f);
            yield return new WaitForSecondsRealtime(0.8f);
            float minSize = rig.minSize;
            rig.minSize = 0.5f;
            // the pivot moved back along the view so that the table top (0.78 m up) sits in the middle of it
            var f = rig.Cam.transform.forward;
            var fh = new Vector3(f.x, 0, f.z);
            float tanPitch = -f.y / Mathf.Max(fh.magnitude, 1e-4f);
            var tableTop = table.position + fh.normalized * (0.78f / Mathf.Max(tanPitch, 0.1f));
            yield return Glide(tableTop, 0.62f, 3.0f);
            yield return new WaitForSecondsRealtime(3.5f);
            yield return Glide(table.position + new Vector3(-0.2f, 0, -0.3f), 2.3f, 2.0f);
            rig.minSize = minSize;
            // back in the kitchen, the other dishes: raw ingredients tossed, 出锅 in the gold, plated; now and then
            // close up on the wok (raw → the finished dish) and on the trays (the plated dishes)
            yield return OpenCooking();
            cooking.DemoQuiet = true;
            yield return new WaitForSecondsRealtime(1.0f);
            var dishes = new[] { "D10", "D07", "D19", "D18", "D12", "D14", "D15", "D13", "D22" };
            for (int k = 0; k < dishes.Length; k++)
            {
                bool closeUp = k % 3 == 1;                              // the middle dish of each three, in the wok
                cooking.DemoShowcase(dishes[k]);
                if (closeUp) yield return cooking.DemoCloseUp(cooking.DemoWok + Vector3.up * 0.05f, 1.35f, 1.2f);
                yield return new WaitForSecondsRealtime(closeUp ? 2.2f : 2.0f);   // tossed about
                while (!cooking.NeedleInGold()) yield return null;
                cooking.DemoTakeOut();
                yield return new WaitForSecondsRealtime(closeUp ? 2.0f : 1.4f);
                if (closeUp) yield return cooking.DemoCloseUp(Vector3.zero, 0f, 1.0f);
                cooking.DemoPlate();
                yield return new WaitForSecondsRealtime(1.0f);
                if (cooking.DemoTraysFull())                            // three plated: close up on them
                {
                    yield return cooking.DemoCloseUp(cooking.DemoTrays + Vector3.up * 0.06f, 1.45f, 1.4f);
                    yield return new WaitForSecondsRealtime(3.0f);
                    yield return cooking.DemoCloseUp(Vector3.zero, 0f, 1.2f);
                    cooking.DemoClearTrays();
                    yield return new WaitForSecondsRealtime(0.4f);
                }
            }
            yield return new WaitForSecondsRealtime(1.0f);
            cooking.DemoClearTrays();
            cooking.Close();                                            // the whole shop again
            rig.Frame(table.position + new Vector3(-0.2f, 0, -0.3f), 2.3f);
            yield return Glide(homeCenter, homeSize, 3.0f);
            yield return new WaitForSecondsRealtime(2.0f);
            Application.Quit();
        }

        /// <summary>
        /// Run a player with  -hallvideo  (the recording uses -stage 2 -own 3 -cash 300) to film a business day in the 大堂
        /// alone, then quit: the whole shop; 开门营业; guests coming in, sitting down and ordering, their dishes arriving at
        /// the tables (the kitchen stays off screen: every open dish is one 自动做菜 makes, carried out as soon as it is
        /// plated); a party waiting at the door with every table taken, and the next table bought for them on the 添置
        /// page; close on the tables; guests paying, with their reviews; the door shut, the last tables paying,
        /// 提前打烊 and the day's settlement.
        /// </summary>
        IEnumerator PlayHallVideo()
        {
            // at 二级 the portal's first upgrade is behind: 番茄炒蛋 and 宫保鸡丁 are on the menu too
            session.Flags.Add("portal_first_upgrade");
            var menu = session.OpenRecipes().ToList();
            // the morning's buying: seasonings by the jar, main ingredients about the storeroom's cap (more flour: three
            // of the dishes take it)
            foreach (var id in menu.SelectMany(r => r.Seasonings.Keys).Distinct())
                session.Pantry.Lots.Add(new Lot { Id = id, Count = 60, UnitCost = session.Data.Ingredients[id].UnitCost });
            session.Pantry.Fill(menu.Where(r => r.Ingredients.ContainsKey("flour")), 16);
            session.Pantry.Fill(menu, 9);
            session.Book.Counting = true;
            foreach (var r in menu)
                for (int k = 0; k < CookRules.AutoCookThreshold(r.Difficulty); k++)
                    session.Book.RecordHandCooked(r, CookRules.AutoQuality(r.Difficulty));
            StartCoroutine(CarryOut());
            rig.InputEnabled = false;

            Bounds Union(Bounds a, Bounds b) { a.Encapsulate(b); return a; }
            Bounds Box(Transform t)
            {
                var rs = t.GetComponentsInChildren<Renderer>();
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                return b;
            }
            Bounds Seated(params int[] tables)                          // tables with their stools and the guests on them
            {
                var b = floor.TableBounds(tables[0]);
                foreach (int n in tables) b.Encapsulate(floor.TableBounds(n));
                b.Encapsulate(b.center + Vector3.up * 1.0f);
                return b;
            }
            IEnumerator Close((Vector3 center, float size) f, float seconds)
            {
                rig.minSize = 0.5f;                                     // (a table bought sets it back)
                yield return Glide(f.center, f.size, seconds);
            }
            var hall = FrameOf(Box(FindDeep(level, "Hall")), 1.0f);
            var door = new Bounds(FindDeep(level, "Spot_Queue_1").position, Vector3.one * 1.2f);
            for (int k = 2; FindDeep(level, $"Spot_Queue_{k}") is { } spot; k++) door.Encapsulate(spot.position);

            yield return new WaitForSeconds(3.0f);                      // the whole shop before opening
            OnDayButton();                                              // 开门营业
            yield return Glide(hall.center, hall.size, 2.5f);
            session.Service.ArriveNow(GameSession.NowMs);               // the first guests (the day's own first comes too)
            yield return new WaitForSeconds(3.0f);
            session.Service.ArriveNow(GameSession.NowMs);
            yield return new WaitForSeconds(6.0f);                      // their orders cooked and carried out
            // every table taken: the next party waits at the door, by the table for sale (a sketch with its price)
            yield return Close(FrameOf(Union(door, floor.TableBounds(4)), 1.25f), 2.0f);
            session.Service.ArriveNow(GameSession.NowMs);
            yield return new WaitForSeconds(3.0f);
            OpenShopPanel();                                            // 添置: 第 4 张桌
            yield return new WaitForSeconds(2.5f);
            BuyNext();                                                  // it pops into place, and they sit down at it
            yield return new WaitForSeconds(3.5f);
            // close on the tables one after another: the guests and the dishes in front of them
            foreach (int n in new[] { 1, 2, 3 })
            {
                yield return Close(FrameOf(Seated(n), 1.2f), 2.2f);
                yield return new WaitForSeconds(3.5f);
            }
            // and right onto the top of the table with the most dishes on it (0.78 m up: the pivot moved back along the view)
            int most = session.Service.Parties.Where(p => p.State == PartyState.Dining && p.Table >= 0)
                .OrderByDescending(p => p.Plates.Count()).Select(p => p.Table + 1).DefaultIfEmpty(1).First();
            var view = rig.Cam.transform.forward;
            var flat = new Vector3(view.x, 0, view.z);
            var tableTop = FindDeep(level, $"D_Table_{most}").position + flat.normalized * (0.78f / Mathf.Max(-view.y / Mathf.Max(flat.magnitude, 1e-4f), 0.1f));
            yield return Close((tableTop, 0.55f), 2.5f);
            yield return new WaitForSeconds(3.5f);
            yield return Glide(hall.center, hall.size, 2.5f);
            // eating and paying (the bill over the table, the reviews in the bar below); the day's last guests
            yield return new WaitForSeconds(8.0f);
            session.Service.ArriveNow(GameSession.NowMs);
            yield return new WaitForSeconds(7.0f);
            session.Service.ArriveNow(GameSession.NowMs);
            session.Service.CloseDoor();
            yield return new WaitForSeconds(6.0f);
            yield return Close(FrameOf(Seated(1, 2), 1.1f), 2.5f);
            yield return new WaitForSeconds(8.0f);
            yield return Glide(hall.center, hall.size, 2.5f);
            yield return new WaitForSeconds(6.0f);
            yield return Close(FrameOf(Seated(3, 4), 1.1f), 2.5f);
            yield return new WaitForSeconds(7.0f);
            yield return Glide(hall.center, hall.size, 2.5f);
            for (float t = 0; t < 70f && !session.CanCloseEarly; t += 0.25f)
                yield return new WaitForSeconds(0.25f);                 // the last tables pay and go
            yield return new WaitForSeconds(1.0f);
            yield return Glide(homeCenter, homeSize, 2.0f);
            OnDayButton();                                              // 提前打烊: the day's settlement
            yield return new WaitForSeconds(7.0f);
            Application.Quit();
        }

        /// <summary>For the hall video: each plated dish carried out to its table a moment after it is on the tray (off
        /// screen, as a 小二 would); one nobody waits for any more is thrown out after a while.</summary>
        IEnumerator CarryOut()
        {
            var since = new float[GameSession.TrayCount];
            while (true)
            {
                for (int i = 0; i < GameSession.TrayCount; i++)
                {
                    if (session.Trays[i] == null) { since[i] = 0; continue; }
                    if (since[i] == 0) since[i] = Time.time;
                    float waited = Time.time - since[i];
                    if (waited >= 0.8f && !session.ServeTray(i, discard: waited >= 4f).kept) since[i] = 0;
                }
                yield return null;
            }
        }

        /// <summary>
        /// -firstday: the first day at 初始·1桌 played by itself, for a screen recording of the editor (Unity/Tools/
        /// record_editor.py), with a pointer showing every tap: the shop before opening; 开门营业; the view zoomed in on
        /// the table and the 案台 and dragged to the middle, as a player would; the day's first guests, three workers, coming
        /// in and ordering (the seed has them order every dish of the first menu between them, and like it); in the kitchen
        /// each order cooked the player's way and quickly, as their patience asks (another dish picked under the header,
        /// what it needs tapped into the wok, the dish before it carried out while it cooks, 出锅 in the gold, 装盘; no words on the stove); back in
        /// the hall the table eating, zoomed in close, a look at the kitchen meanwhile; their bill; 全景, 提前打烊 and the
        /// day's settlement. Then it stops (in the editor, Play mode ends).
        /// </summary>
        IEnumerator PlayFirstDay()
        {
            Application.runInBackground = true;   // the editor keeps playing it when the recorder has the focus
            rig.InputEnabled = false;             // only the pointer plays: the real mouse over the game moves nothing
#if UNITY_EDITOR
            // the first day only: the bigger shops (put away until their stage) stay out of the editor's Hierarchy
            foreach (var s in shops.Skip(1))
                if (s) s.gameObject.hideFlags |= HideFlags.HideInHierarchy;
            UnityEditor.EditorApplication.RepaintHierarchyWindow();
#endif
            cooking.DemoNoStoveText = true;       // nothing written on the stove (its closed blocks would say what opens them)
            var pointer = DemoPointer.Create(new Vector2(Screen.width * 0.55f, Screen.height - 6f));   // in from Play, above
            var mid = new Vector2(Screen.width / 2f, Screen.height / 2f);
            WaitForSecondsRealtime Wait(float s) => new WaitForSecondsRealtime(s);
            Vector2 OnScreen(Vector3 world) => rig.Cam.WorldToScreenPoint(world);

            yield return Wait(2.4f);                                          // the shop before opening
            yield return pointer.ClickAt(DemoPointer.Of((RectTransform)dayButton.transform), OnDayButton);   // 开门营业
            // the wheel in on the table, about the pointer, and the table dragged to the middle: the guests are coming
            var stationBox = station.GetComponent<BoxCollider>().bounds;
            var seated = floor.TableBounds(1);
            seated.Encapsulate(seated.center + Vector3.up * 1.7f);             // the guests and the bubble over them
            var (tableAt, tableSize) = FrameOf(seated, 1.45f);
            yield return Wait(0.3f);
            yield return pointer.MoveTo(OnScreen(tableAt));
            yield return ScrollZoom(pointer.Pos, tableSize, 1.3f);
            yield return Wait(0.15f);
            yield return DragTo(pointer, tableAt, mid);
            // the first guests come in and sit down at the table (about 4 s after opening): no more today
            for (float t = 0; t < 15f && !session.Service.Parties.Any(p => p.State == PartyState.Waiting); t += Time.deltaTime)
                yield return null;
            session.Service.CloseDoor();
            yield return Wait(0.8f);                                          // their order: the notice, the bubble
            // over to the kitchen, dragged until the 案台 is in view, and into it (their patience runs from now on)
            yield return DragTo(pointer, stationBox.center, new Vector2(Screen.width * 0.42f, Screen.height * 0.5f));
            yield return Wait(0.1f);
            yield return pointer.ClickAt(OnScreen(stationBox.center), () => OnTap(OnScreen(stationBox.center)), 0.04f, 0.1f);
            yield return Wait(0.45f);
            for (var next = cooking.DemoNextPending(); next != null; next = cooking.DemoNextPending())
            {
                if (cooking.DemoSelected != next)
                {   // another dish: picked from the list under the header
                    var dish = next;
                    yield return pointer.ClickAt(cooking.DemoHeaderPoint(), cooking.DemoOpenPicker, 0.04f, 0.1f);
                    yield return Wait(0.35f);
                    yield return pointer.ClickAt(cooking.DemoCardPoint(dish.Id), () => cooking.DemoChoose(dish.Id), 0.04f, 0.1f);
                    yield return Wait(0.15f);
                }
                foreach (var id in cooking.DemoNeeds())                       // what it needs, into the wok one by one
                {
                    var item = id;
                    yield return pointer.ClickAt(cooking.DemoItemPoint(item), () => cooking.DemoTap(item), 0.03f, 0.12f);
                }
                float started = Time.time;                            // the wok going, the raw food tossed about
                int tray = cooking.DemoFullTray();                            // meanwhile the dish before it carried out
                if (tray >= 0) yield return pointer.ClickAt(cooking.DemoTrayPoint(tray), () => cooking.DemoServe(tray), 0.04f, 0.1f);
                yield return pointer.MoveTo(cooking.DemoCookButtonPoint());   // and 出锅 when the needle is in the gold
                while (Time.time - started < 0.9f || !cooking.NeedleInGold()) yield return null;
                pointer.Click();
                cooking.DemoTakeOut();
                yield return Wait(0.6f);                                      // 完美！ the finished dish in the wok
                pointer.Click();
                cooking.DemoPlate();                                          // 装盘: it flies onto a tray
                yield return Wait(0.3f);
            }
            for (int tray = cooking.DemoFullTray(); tray >= 0; tray = cooking.DemoFullTray())   // the last one carried out
            {
                int t = tray;
                yield return Wait(0.3f);
                yield return pointer.ClickAt(cooking.DemoTrayPoint(t), () => cooking.DemoServe(t));
            }
            yield return Wait(0.9f);
            yield return pointer.ClickAt(cooking.DemoBackPoint(), () => { cooking.Close(); rig.InputEnabled = false; });   // 返回前堂
            // the table eating: dragged back to the middle, the wheel in close on it and out again; their bill there
            yield return Wait(0.8f);
            yield return DragTo(pointer, tableAt, mid);
            float minSize = rig.minSize;
            rig.minSize = 1.1f;
            yield return pointer.MoveTo(OnScreen(TableTop(FindDeep(level, "D_Table_1"))));
            yield return ScrollZoom(pointer.Pos, 1.5f, 1.5f);
            yield return Wait(4.5f);                                          // the guests and their dishes
            yield return ScrollZoom(pointer.Pos, tableSize, 1.3f);
            rig.minSize = minSize;
            yield return Wait(2.5f);
            yield return DragTo(pointer, stationBox.center, new Vector2(Screen.width * 0.45f, Screen.height * 0.5f));   // the kitchen
            yield return Wait(2.6f);
            yield return DragTo(pointer, tableAt, mid);                       // back to the table
            yield return pointer.MoveTo(pointer.Pos + new Vector2(170, -190));
            // until they pay and go (the bill over the table, the review in the bar below)
            for (float t = 0; t < 60f && !session.CanCloseEarly; t += Time.deltaTime) yield return null;
            yield return Wait(2.6f);
            yield return pointer.ClickAt(DemoPointer.Of(homeButton), () => rig.Frame(homeCenter, homeSize));   // 全景
            yield return Wait(1.4f);
            yield return pointer.ClickAt(DemoPointer.Of((RectTransform)dayButton.transform), OnDayButton);   // 提前打烊
            yield return Wait(1.0f);
            yield return pointer.MoveTo(DemoPointer.Of(settlement, 0.62f, 0.4f), 1.2f);
            yield return Wait(5.5f);                                          // the day's settlement
            if (ArgValue("-videodir") is { } videoDir)                        // (for the recorder: the day is done)
                File.WriteAllText(Path.Combine(videoDir, "done.txt"), System.DateTime.Now.ToString("o"));
#if UNITY_EDITOR
            UnityEditor.EditorApplication.ExitPlaymode();
#else
            Application.Quit();
#endif
        }

        /// <summary>The view dragged by the pointer until `world` is at `to` on the screen, in strokes the screen has room for.</summary>
        IEnumerator DragTo(DemoPointer pointer, Vector3 world, Vector2 to)
        {
            var mid = new Vector2(Screen.width / 2f, Screen.height / 2f);
            for (int k = 0; k < 3; k++)
            {
                Vector2 delta = to - (Vector2)rig.Cam.WorldToScreenPoint(world);
                if (delta.magnitude < 8f) yield break;
                delta = Vector2.ClampMagnitude(delta, Screen.width * 0.55f);
                yield return pointer.MoveTo(mid - delta / 2);                 // grabbed so that the stroke stays on the screen
                yield return pointer.Drag(mid + delta / 2, Mathf.Clamp(delta.magnitude / 1100f, 0.45f, 0.9f), rig.DemoPan);
                yield return new WaitForSeconds(0.12f);
            }
        }

        static string ArgValue(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            int k = System.Array.IndexOf(args, name);
            return k >= 0 && k + 1 < args.Length ? args[k + 1] : null;
        }

        /// <summary>
        /// -showshop: the restaurant shown off in Play mode, nothing played (for record_editor.py --showshop): no HUD, the
        /// shop not opened, the 案台's tag off; the camera glides from the whole of 初始·1桌 into the dining hall (its
        /// table and stools, the windows and curtains over the side cabinet, the way in from the street), along the
        /// corridor into the kitchen (the stove and the 案台, the counter and shelves by the back wall), and back out to
        /// the whole of it, turning a little round it either way. Then it stops (in the editor, Play mode ends).
        /// </summary>
        IEnumerator PlayShopShowcase()
        {
            Application.runInBackground = true;
            rig.InputEnabled = false;
            hud.gameObject.SetActive(false);      // only the restaurant on the screen
            station.ShowTag(false);
            station.Quiet = true;                 // and the 案台 not pulsing for a tap
#if UNITY_EDITOR
            foreach (var s in shops.Skip(1))      // the bigger shops stay out of the editor's Hierarchy
                if (s) s.gameObject.hideFlags |= HideFlags.HideInHierarchy;
            UnityEditor.EditorApplication.RepaintHierarchyWindow();
#endif
            float yaw0 = rig.yaw, minSize = rig.minSize;
            rig.minSize = 0.9f;
            WaitForSecondsRealtime Wait(float s) => new WaitForSecondsRealtime(s);
            List<Renderer> Parts(params string[] names)
            {
                var rs = new List<Renderer>();
                foreach (var n in names)
                    if (FindDeep(level, n) is { } t) rs.AddRange(t.GetComponentsInChildren<Renderer>());
                return rs;
            }
            var table = Parts("D_Table_1", "D_Stool_1", "D_Stool_2", "D_Stool_3", "D_Stool_4");
            var whole = Parts("Kitchen", "Corridor", "Hall");

            yield return Wait(2.6f);                                          // the whole restaurant
            yield return Fly(Fit(Parts("Hall"), 1.0f, yaw0, 0), yaw0, 3.2f);  // the dining hall
            yield return Drift(new Vector3(0.25f, 0, 0.2f), 2.2f);
            yield return Fly(Fit(table, 1.5f, yaw0 - 16f, 0.9f), yaw0 - 16f, 3.0f);            // its table and stools
            yield return Drift(new Vector3(-0.2f, 0, 0.15f), 2.6f);
            yield return Fly(Fit(Parts("D_Cabinet"), 1.7f, yaw0 + 10f, 1.6f), yaw0 + 10f, 3.0f);   // windows, curtains, the cabinet
            yield return Drift(new Vector3(0.2f, 0, -0.2f), 2.4f);
            yield return Fly(Fit(Parts("D_Path", "D_Railings"), 1.08f, yaw0 + 4f, 0), yaw0 + 4f, 3.0f);   // the way in from the street
            yield return Drift(new Vector3(-0.25f, 0, 0), 2.2f);
            yield return Fly(Fit(Parts("Corridor"), 1.2f, yaw0, 0), yaw0, 3.2f);    // the corridor, its lantern and brackets
            yield return Drift(new Vector3(0, 0, 0.2f), 2.2f);
            yield return Fly(Fit(Parts("K_ZaoTai", "K_AnTai"), 1.3f, yaw0 - 10f, 0.3f), yaw0 - 10f, 3.0f);   // the stove and the 案台
            yield return Drift(new Vector3(0.2f, 0, 0.15f), 2.4f);
            yield return Fly(Fit(Parts("K_Counter", "K_ShuiChi", "K_WanGui"), 1.2f, yaw0 - 4f, 0), yaw0 - 4f, 2.8f);  // the counter and shelves
            yield return Drift(new Vector3(0.25f, 0, 0), 2.0f);
            // back out to the whole of it, turning a little round it either way
            yield return Fly(Fit(whole, 1.06f, yaw0 + 16f, 0), yaw0 + 16f, 3.6f);
            yield return Fly(Fit(whole, 1.06f, yaw0 - 16f, 0), yaw0 - 16f, 5.5f);
            yield return Fly(Fit(whole, 1.04f, yaw0, 0), yaw0, 3.2f);
            yield return Wait(2.0f);
            rig.minSize = minSize;
            if (ArgValue("-videodir") is { } videoDir)                        // (for the recorder: the tour is done)
                File.WriteAllText(Path.Combine(videoDir, "done.txt"), System.DateTime.Now.ToString("o"));
#if UNITY_EDITOR
            UnityEditor.EditorApplication.ExitPlaymode();
#else
            Application.Quit();
#endif
        }

        // ------------------------------------------------------------------ the whole game as it stands (-gamedemo)

        CanvasGroup demoCard, demoCardWords;
        Text demoCardTitle, demoCardNote;
        DemoPointer demoPointer;

        /// <summary>
        /// -gamedemo: the whole game as it stands, played by itself for a recording (record_video.py), a pointer showing
        /// every tap, a card between the chapters. The first day at 初始·1桌: the market (a heap, 砍价, 优质, the delivery
        /// inspected), 开门营业, three workers served, their bill, the settlement. Some days on: 没熟 and 糊了 with their
        /// achievements, the upgrade at the settlement. 一级②: the next morning's bigger shop, a table bought off its sketch,
        /// two woks, 自动做菜 earned. 二级: four woks, 自动做菜 at work, 自动装盘, a party at the door and a table bought for
        /// them, close on the tables, the upgrade. 三级: the 二楼 paid for and going up, the next day's guests upstairs and
        /// in the 雅间. 四级 and 五级 full of guests. Then the dishes of the later levels, four woks at once.
        /// Guests come sooner and eat faster than in play, and order what suits the chapter (DemoParty, HurryMeals), so that
        /// the video keeps moving; the days between the chapters are skipped behind the cards (DemoSkip). Then it quits.
        /// </summary>
        IEnumerator PlayGameDemo()
        {
            rig.InputEnabled = false;             // only the pointer plays: the real mouse over the game moves nothing
            cooking.DemoNoStoveText = true;       // one wok open: nothing to say on the stove yet
            BuildDemoCard();
            var pointer = demoPointer = DemoPointer.Create(new Vector2(Screen.width * 0.72f, Screen.height + 30f));
            pointer.Visible = false;
            var mid = new Vector2(Screen.width / 2f, Screen.height / 2f);
            var parked = new Vector2(Screen.width * 0.86f, Screen.height * 0.16f);   // out of the way of what is going on
            var dayBtn = (RectTransform)dayButton.transform;
            var offerBtn = (RectTransform)offerButton.transform;
            var nextBtn = (RectTransform)settlement.Find("Next");
            WaitForSeconds Wait(float s) => new WaitForSeconds(s);
            Vector2 OnScreen(Vector3 world) => rig.Cam.WorldToScreenPoint(world);
            IEnumerator Press(RectTransform rt, float settle = 0.1f, float linger = 0.12f) =>
                pointer.ClickAt(DemoPointer.Of(rt), () => rt.GetComponent<Button>().onClick.Invoke(), settle, linger);
            IEnumerator IntoKitchen(float settle = 0.1f)
            {
                var at = station.GetComponent<BoxCollider>().bounds.center;
                yield return pointer.ClickAt(OnScreen(at), () => OnTap(OnScreen(at)), settle, 0.1f);
                yield return Wait(0.4f);
            }
            void LeaveKitchen()
            {
                cooking.Close();
                rig.InputEnabled = false;
            }
            IEnumerator UntilAllPaid()
            {
                for (float t = 0; t < 60f && !session.CanCloseEarly; t += Time.deltaTime) yield return null;
            }
            IEnumerator Settle(float read)
            {   // 提前打烊, the day's settlement read, 下一天
                yield return Press(dayBtn);
                yield return Wait(0.4f);
                yield return pointer.MoveTo(DemoPointer.Of(settlement, 0.62f, 0.4f), 0.8f);
                yield return Wait(read);
                yield return Press(nextBtn);
            }
            IEnumerator GlideTo((Vector3 center, float size) f, float seconds)
            {
                rig.minSize = 0.5f;                                     // (a table bought sets it back)
                yield return Glide(f.center, f.size, seconds);
            }
            Bounds Seated(params int[] tables)                          // tables with their stools and the guests on them
            {
                var b = floor.TableBounds(tables[0]);
                foreach (int n in tables) b.Encapsulate(floor.TableBounds(n));
                b.Encapsulate(b.center + Vector3.up * 1.0f);
                return b;
            }
            List<Renderer> Parts(params string[] names)
            {
                var rs = new List<Renderer>();
                foreach (var n in names)
                    if (FindDeep(level, n) is { } t) rs.AddRange(t.GetComponentsInChildren<Renderer>());
                return rs;
            }

            // ---- the title; the first day
            demoCardTitle.text = Loc.T("汴河两岸");
            demoCardNote.text = Loc.T("游戏演示 · 2026 年 10 月");
            demoCard.alpha = 1f;
            yield return Wait(2.2f);
            yield return CardSwap(Loc.T("第一天"), Loc.T("买菜、开门、做菜、上桌、结账"));
            yield return Wait(1.3f);
            yield return CardDown();
            Notice(Loc.T("先点「采购」去集市买菜"));

            // the morning's buying: a heap of flour, 砍价, the seasonings, 优质 vegetables, the meat, the delivery inspected
            yield return Wait(1.1f);
            yield return Press(marketButton);
            yield return Wait(0.6f);
            yield return Press(market.DemoControl("Ten", "flour"));
            yield return Wait(0.35f);
            yield return Press(market.DemoControl("Option0"));
            yield return Wait(1.0f);
            yield return Press(market.DemoControl("Stall_调料"));
            yield return Wait(0.35f);
            foreach (var id in new[] { "salt", "oil", "ginger", "scallion" })
                yield return Press(market.DemoControl("Ten", id), 0.04f, 0.06f);
            yield return Wait(0.15f);
            yield return Press(market.DemoControl("Stall_菜贩"));
            yield return Wait(0.35f);
            yield return Press(market.DemoControl("Premium", "greens"));
            yield return Wait(0.2f);
            yield return Press(market.DemoControl("Ten", "greens"), 0.04f, 0.06f);
            yield return Wait(0.15f);
            yield return Press(market.DemoControl("Stall_肉铺"));
            yield return Wait(0.35f);
            yield return Press(market.DemoControl("Ten", "pork"), 0.04f, 0.06f);
            yield return Wait(0.4f);
            yield return Press(market.DemoControl("Buy"));
            foreach (var lot in session.Pantry.Lots) lot.HiddenBad = 0;   // (no dish lost to a bad portion in the recording)
            yield return Wait(2.2f);
            yield return Press(market.DemoControl("Ok"));
            yield return Wait(0.2f);
            yield return Press(market.DemoControl("Back"));
            yield return Wait(0.5f);

            // 开门营业; the wheel in on the table and the table dragged to the middle, as a player would; the first guests
            yield return Press(dayBtn);
            var stationBox = station.GetComponent<BoxCollider>().bounds;
            var seated = floor.TableBounds(1);
            seated.Encapsulate(seated.center + Vector3.up * 1.7f);             // the guests and the bubble over them
            var (tableAt, tableSize) = FrameOf(seated, 1.45f);
            yield return Wait(0.2f);
            yield return pointer.MoveTo(OnScreen(tableAt));
            yield return ScrollZoom(pointer.Pos, tableSize, 1.1f);
            yield return DragTo(pointer, tableAt, mid);
            for (float t = 0; t < 15f && !session.Service.Parties.Any(p => p.State == PartyState.Waiting); t += Time.deltaTime)
                yield return null;
            session.Service.CloseDoor();
            yield return Wait(1.0f);                                          // their order: the notice, the bubble
            // over to the kitchen and into it; each order cooked, served; back in the hall the table eating
            yield return DragTo(pointer, stationBox.center, new Vector2(Screen.width * 0.42f, Screen.height * 0.5f));
            yield return IntoKitchen(0.04f);
            yield return CookOrders(pointer);
            yield return Wait(0.5f);
            yield return pointer.ClickAt(cooking.DemoBackPoint(), LeaveKitchen);
            yield return Wait(0.35f);
            yield return DragTo(pointer, tableAt, mid);
            float minSize = rig.minSize;
            rig.minSize = 1.1f;
            yield return pointer.MoveTo(OnScreen(TableTop(FindDeep(level, "D_Table_1"))));
            yield return ScrollZoom(pointer.Pos, 1.5f, 1.2f);
            yield return Wait(2.6f);                                          // the guests and their dishes
            yield return ScrollZoom(pointer.Pos, tableSize, 0.9f);
            rig.minSize = minSize;
            yield return pointer.MoveTo(pointer.Pos + new Vector2(170, -190));
            HurryMeals(0.3f);
            yield return UntilAllPaid();
            yield return Wait(2.4f);                                          // the bill over the table, the review below
            yield return Press(homeButton);                                   // 全景
            yield return Wait(0.7f);
            yield return Settle(3.2f);

            // ---- some days on: the fire not mastered yet; a dish out too early, one left too long and made again
            yield return CardUp(Loc.T("几天后"), Loc.T("火候还没掌握：出锅早了没熟，晚了就糊了"));
            DemoSkip(5, 56, 430, 1, 12);
            yield return Wait(1.3f);
            yield return CardDown();
            yield return Wait(0.4f);
            yield return Press(dayBtn);
            session.Service.CloseDoor();                                      // (only the party below today)
            yield return Wait(0.3f);
            DemoParty("D03", "D02");
            yield return Wait(1.4f);
            yield return IntoKitchen();
            yield return PutTogether(pointer, session.OrdersAhead().First());
            yield return pointer.MoveTo(cooking.DemoCookButtonPoint());
            yield return Wait(0.5f);
            while (!cooking.DemoNeedleFarOff()) yield return null;
            pointer.Click();
            cooking.DemoTakeOut();                                            // 没熟, 成就「有点生」
            yield return Wait(1.3f);
            pointer.Click();
            cooking.DemoPlate();
            yield return Wait(0.7f);
            int tray1 = cooking.DemoFullTray();
            yield return pointer.ClickAt(cooking.DemoTrayPoint(tray1), () => cooking.DemoServe(tray1));
            yield return Wait(0.3f);
            yield return PutTogether(pointer, session.OrdersAhead().First());
            yield return pointer.MoveTo(cooking.DemoCookButtonPoint());
            while (session.Stoves[0].State(GameSession.NowMs) != StoveState.Burning) yield return null;
            yield return Wait(0.9f);                                          // 糊了！ the smoke going dark
            pointer.Click();
            cooking.DemoTakeOut();                                            // 糊了, 成就「糊啦！」
            yield return Wait(1.3f);
            pointer.Click();
            cooking.DemoPlate();
            yield return Wait(1.0f);                                          // the tray says 点击倒掉
            int tray2 = cooking.DemoFullTray();
            yield return pointer.ClickAt(cooking.DemoTrayPoint(tray2), () => cooking.DemoServe(tray2));
            yield return Wait(0.5f);
            yield return CookOrders(pointer);                                 // then done right
            yield return Wait(0.5f);
            yield return pointer.ClickAt(cooking.DemoBackPoint(), LeaveKitchen);
            yield return Wait(0.5f);
            HurryMeals(0.3f);
            yield return UntilAllPaid();
            yield return Wait(2.2f);
            yield return Settle(4.2f);                                        // 升到「一级②」: a new stove block, a table for sale

            // ---- 一级②: the bigger shop the morning after; a table bought off its sketch; two woks; 自动做菜 earned
            cooking.DemoNoStoveText = false;                                  // with several woks each one's card says what it is doing
            DemoRestock(8);                                                   // (the morning's buying, not shown again)
            yield return Wait(2.0f);
            yield return pointer.ClickAt(OnScreen(floor.TableBounds(2).center), OpenShopPanel);
            yield return Wait(1.4f);
            yield return Press(offerBtn);
            while (building) yield return null;
            yield return Wait(0.8f);
            yield return Press(dayBtn);
            session.Service.CloseDoor();
            yield return Wait(0.3f);
            DemoParty("D01", "D01");
            yield return Wait(0.8f);
            DemoParty("D04", "D05");
            yield return Wait(1.3f);
            // (胡饼 has been made well twice already: the third time it can cook itself)
            var practised = session.Data.Recipes.First(r => r.Id == "D01");
            while (session.Book.Count(practised) < 2 && !session.Book.IsAuto(practised))
                session.Book.RecordHandCooked(practised, Quality.Perfect);
            yield return IntoKitchen();
            yield return CookOrders(pointer);
            yield return Wait(0.5f);
            yield return pointer.ClickAt(cooking.DemoBackPoint(), LeaveKitchen);
            yield return pointer.MoveTo(parked, 0.5f);
            yield return GlideTo(FrameOf(Seated(1, 2), 1.2f), 1.5f);
            yield return Wait(1.6f);

            // ---- 二级: four woks and 自动做菜; a party at the door and a table bought for them; close on the tables
            yield return CardUp(Loc.T("二级 · 市井买卖"), Loc.T("四口锅一起开，做熟的菜会自动做"));
            DemoSkip(14, 640, 1200, 3, 12);
            foreach (var id in new[] { "D01", "D02", "D03" })
            {
                var r = session.Data.Recipes.First(x => x.Id == id);
                while (!session.Book.IsAuto(r)) session.Book.RecordHandCooked(r, Quality.Perfect);
            }
            yield return Wait(1.3f);
            yield return CardDown();
            yield return Wait(0.8f);
            yield return Press(dayBtn);
            session.Service.CloseDoor();
            yield return Wait(0.3f);
            DemoParty("D01+D02", "D04", "D03");
            yield return Wait(0.8f);
            DemoParty("D03", "D05");
            yield return Wait(0.8f);
            DemoParty("D02", "D01");
            yield return Wait(0.8f);
            var door = new Bounds(FindDeep(level, "Spot_Queue_1").position, Vector3.one * 1.2f);
            for (int k = 2; FindDeep(level, $"Spot_Queue_{k}") is { } spot; k++) door.Encapsulate(spot.position);
            door.Encapsulate(floor.TableBounds(4));
            yield return GlideTo(FrameOf(door, 1.25f), 1.4f);
            DemoParty("D01", "D02");                                          // every table taken: they wait at the door
            yield return Wait(1.6f);
            yield return Press(buyButton);
            yield return Wait(1.1f);
            yield return Press(offerBtn);
            while (building) yield return null;
            yield return Wait(1.2f);                                          // and they sit down at it
            yield return Glide(homeCenter, homeSize, 1.2f);
            yield return IntoKitchen();
            yield return pointer.ClickAt(cooking.DemoAutoPlatePoint(), cooking.DemoToggleAutoPlate);   // 自动装盘
            yield return Wait(0.25f);
            yield return CookOrders(pointer);
            yield return Wait(0.5f);
            yield return pointer.ClickAt(cooking.DemoBackPoint(), LeaveKitchen);
            yield return pointer.MoveTo(parked, 0.5f);
            yield return GlideTo((TableTop(FindDeep(level, "D_Table_1")), 0.72f), 2.2f);   // the table with the most on it
            yield return Wait(2.6f);
            yield return Glide(homeCenter, homeSize, 1.6f);
            HurryMeals(0.2f, 1.3f);
            yield return UntilAllPaid();
            yield return Wait(2.0f);
            yield return Settle(4.4f);                                        // 升到「三级」: the 二楼 can be built

            // ---- 三级: the 二楼 paid for, going up before the player's eyes
            DemoRestock(20);
            yield return Wait(2.0f);
            yield return pointer.ClickAt(OnScreen(floor.ExpansionBounds(session.NextOffer.Tables).center), OpenShopPanel);
            yield return Wait(1.5f);
            yield return Press(offerBtn);
            yield return pointer.MoveTo(parked, 0.5f);
            while (building) yield return null;
            yield return Wait(0.6f);

            // the next day: guests upstairs and in the 雅间
            yield return CardUp(Loc.T("第二天"), Loc.T("二楼和雅间开张，客人上楼了"));
            OnDayButton();
            session.CloseShop();
            NextDay();
            foreach (var r in session.Data.Recipes) session.Book.SetAuto(r, false);   // (the tours cook nothing)
            DemoRestock(20);
            yield return DemoFillTables();
            yield return Wait(0.9f);
            yield return CardDown(false);
            Notice(Loc.T("二楼和雅间开张了，客人可以上楼了"));
            float yaw0 = rig.yaw;
            rig.minSize = 0.9f;
            yield return Wait(1.6f);
            yield return Fly(Fit(Parts("Upstairs", "Yajian"), 1.12f, yaw0 + 10f, 0.9f), yaw0 + 10f, 2.4f);
            yield return Drift(new Vector3(0.2f, 0, 0.15f), 2.0f);
            yield return Fly(Fit(Parts("Yajian"), 1.3f, yaw0 - 8f, 0.9f), yaw0 - 8f, 2.0f);
            yield return Drift(new Vector3(-0.15f, 0, 0.1f), 1.8f);
            yield return Fly((homeCenter, homeSize), yaw0, 1.8f);
            yield return Wait(0.5f);

            // ---- 四级 and 五级, full of guests
            yield return CardUp(Loc.T("四级 · 声名鹊起"), Loc.T("二楼添桌，一共八张"));
            DemoSkip(30, 1200, 2600, 8, 30);
            yield return DemoFillTables();
            yield return Wait(0.8f);
            yield return CardDown(false);
            yield return Wait(1.2f);
            yield return Fly(Fit(level.GetComponentsInChildren<Renderer>(), 1.1f, yaw0 + 14f, 0), yaw0 + 14f, 2.8f);
            yield return Wait(0.2f);

            yield return CardUp(Loc.T("五级 · 名动一方"), Loc.T("十二张桌，两间雅间"));
            rig.yaw = yaw0;
            DemoSkip(52, 2100, 5200, 12, 40);
            yield return DemoFillTables();
            yield return Wait(0.8f);
            yield return CardDown(false);
            yield return Wait(1.4f);
            rig.minSize = 0.9f;
            yield return Fly(Fit(Parts("Hall"), 1.1f, yaw0 - 10f, 0.8f), yaw0 - 10f, 2.4f);
            yield return Drift(new Vector3(0.2f, 0, 0.15f), 1.6f);
            yield return Fly(Fit(Parts("Upstairs", "Yajian"), 1.08f, yaw0 + 10f, 0.9f), yaw0 + 10f, 2.4f);
            yield return Drift(new Vector3(-0.2f, 0, 0.1f), 1.8f);
            yield return Fly((homeCenter, homeSize), yaw0, 2.2f);
            yield return Wait(0.6f);

            // ---- the later dishes: four woks at once, raw food tossed, 出锅 in the gold (the hardest in the 仙味 core), plated
            yield return CardUp(Loc.T("后面等级的菜"), Loc.T("模型和下锅动画都做好了，还没上菜单"));
            session.CloseShop();
            session.NextDay();
            session.Service.Parties.Clear();
            session.AutoPlate = false;
            session.Pantry.Fill(session.Data.Recipes, 20);
            yield return OpenCooking();
            cooking.DemoQuiet = true;
            cooking.DemoNoStoveText = true;
            cooking.DemoControls(false);
            yield return Wait(1.3f);
            var open = session.OpenRecipes().ToList();
            var later = new Queue<Recipe>(session.Data.Recipes.Where(r => !open.Contains(r)));
            int woksGoing = 0, nextTray = 0;
            IEnumerator Wok(int k, float after)
            {
                woksGoing++;
                yield return Wait(after);
                while (later.Count > 0)
                {
                    var dish = later.Dequeue();
                    cooking.DemoCookOn(k, dish.Id);
                    yield return Wait(2.2f);                                  // tossed about
                    if (dish.Difficulty >= 3)
                        for (float t = 0; t < 1.6f && !cooking.DemoInGold(k, core: true); t += Time.deltaTime) yield return null;
                    while (!cooking.DemoInGold(k)) yield return null;
                    cooking.DemoTapWok(k);                                    // 出锅: the finished dish in the wok
                    yield return Wait(1.9f);
                    if (session.FreeTray() < 0) cooking.DemoClearTray(nextTray++ % GameSession.TrayCount);
                    cooking.DemoTapWok(k);                                    // 装盘: it flies onto a tray
                    yield return Wait(0.35f);
                }
                woksGoing--;
            }
            StartCoroutine(Wok(0, 0.3f));
            StartCoroutine(Wok(1, 1.1f));
            StartCoroutine(Wok(2, 1.9f));
            StartCoroutine(Wok(3, 2.7f));
            var stoveAt = cooking.DemoStove;
            var traysAt = cooking.DemoTrays + Vector3.up * 0.06f;
            yield return CardDown(false);
            yield return Wait(0.4f);
            while (woksGoing > 0)
            {   // the camera on the woks, then on what has come out of them
                yield return cooking.DemoCloseUp(stoveAt, 1.4f, 1.6f);
                yield return Wait(4.4f);
                yield return cooking.DemoCloseUp(traysAt, 1.12f, 1.5f);
                yield return Wait(2.6f);
            }
            yield return Wait(0.6f);

            yield return CardUp(Loc.T("汴河两岸"), Loc.T("现有进度到这里 · 2026 年 10 月"));
            yield return Wait(2.4f);
            Application.Quit();
        }

        RectTransform startButton;

        const string LanguageKey = "BianHe.Language";
        static string languageChosen;   // picked on the start screen during this run: over -lang

        /// <summary>The game's language (the user's ask, 2026-11-26: a switch, English the main version): the one picked
        /// on the start screen, else -lang en|zh, else the one picked last time, else English; and its table.</summary>
        static void SetUpLanguage(string fromArgs)
        {
            Loc.Load(Resources.Load<TextAsset>("Loc/en")?.text);
            string pick = languageChosen ?? fromArgs ?? PlayerPrefs.GetString(LanguageKey, "en");
            Loc.Current = pick == "zh" ? Loc.Language.Chinese : Loc.Language.English;
        }

        /// <summary>Any text the English table lacked this run, in the log (it was shown in Chinese).</summary>
        void OnApplicationQuit()
        {
            if (Loc.English && Loc.Missing.Count > 0) Debug.LogWarning("[Loc] not in Resources/Loc/en.json: " + string.Join(" | ", Loc.Missing));
        }

        /// <summary>The other language: remembered, and the game started again in it (only on the start screen, before
        /// anything has happened).</summary>
        void SwitchLanguage()
        {
            languageChosen = Loc.English ? "zh" : "en";
            PlayerPrefs.SetString(LanguageKey, languageChosen);
            PlayerPrefs.Save();
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        }

        /// <summary>The start screen: the shop behind a veil of paper and one button, 进入游戏, that takes the veil away.</summary>
        void BuildStartScreen()
        {
            var canvas = UIKit.Canvas("StartScreen", 800);
            var veil = UIKit.Rect(canvas.transform, "Veil", Vector2.zero, Vector2.one);
            veil.gameObject.AddComponent<Image>().color = new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.55f);
            startButton = UIKit.Rect(canvas.transform, "Enter", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            startButton.sizeDelta = new Vector2(420, 130);
            rig.InputEnabled = false;
            UIKit.Button(startButton, Loc.T("进入游戏"), 54, UIKit.Ink, UIKit.Paper, () =>
            {
                Destroy(canvas.gameObject);
                startButton = null;
                if (demoPointer == null) rig.InputEnabled = true;
                EnterGame();
            });
            // under it, the other language: the game starts again in it
            var language = UIKit.Rect(canvas.transform, "Language", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            language.sizeDelta = new Vector2(240, 80);
            language.anchoredPosition = new Vector2(0, -135);
            UIKit.Button(language, Loc.English ? "中文" : "English", 34, UIKit.Paper, UIKit.Ink, SwitchLanguage);
            // a saved game goes on with 进入游戏; 新的一局 throws it away and starts again from 第一关
            if (!session.Scripted && SaveGame.Exists)
            {
                var info = UIKit.Rect(canvas.transform, "Saved", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                info.sizeDelta = new Vector2(900, 60);
                info.anchoredPosition = new Vector2(0, 110);
                UIKit.Label(info, Loc.F("接着上次：{0} · 第 {1} 天", session.ShopName, session.Day.Day), 30, UIKit.Ink).Fit(18);
                var fresh = UIKit.Rect(canvas.transform, "NewGame", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                fresh.sizeDelta = new Vector2(240, 80);
                fresh.anchoredPosition = new Vector2(0, -230);
                UIKit.Button(fresh, Loc.T("新的一局"), 32, UIKit.Card, UIKit.InkSoft, () =>
                {
                    SaveGame.Delete();
                    UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
                });
            }
        }

        /// <summary>
        /// -stagedemo: 一级① and 一级② played as a player plays (the user's ask, 2026-11-26): the view only ever moves as the
        /// player moves it, a drag of the pointer across the shop or the wheel's zoom (a pinch on the phone), never a camera
        /// gliding by itself onto the guests. 进入游戏 on the start screen; 一级①'s first day: the market, 开门营业, a look at
        /// the way in as the guests come up and sit down, a drag over to the kitchen and the 案台 tapped, their orders
        /// cooked, back in the hall the 小二 followed out with the dishes, the shop looked round while they eat, the bill,
        /// the guests seen out, 提前打烊 and the settlement. Some days on (a card: DemoSkip), 一级②: the bigger shop, a second
        /// table bought off its sketch, two tables of guests, two woks, the settlement. Then it quits.
        /// </summary>
        IEnumerator PlayStageDemo()
        {
            rig.InputEnabled = false;
            cooking.DemoNoStoveText = true;
            BuildDemoCard();
            var pointer = demoPointer = DemoPointer.Create(new Vector2(Screen.width * 0.64f, Screen.height * 0.34f));
            pointer.Visible = true;
            var dayBtn = (RectTransform)dayButton.transform;
            var offerBtn = (RectTransform)offerButton.transform;
            var nextBtn = (RectTransform)settlement.Find("Next");
            WaitForSeconds Wait(float s) => new WaitForSeconds(s);
            Vector2 OnScreen(Vector3 world) => rig.Cam.WorldToScreenPoint(world);
            Vector2 At(float x, float y) => new Vector2(Screen.width * x, Screen.height * y);
            IEnumerator Press(RectTransform rt, float settle = 0.1f, float linger = 0.12f) =>
                pointer.ClickAt(DemoPointer.Of(rt), () => rt.GetComponent<Button>().onClick.Invoke(), settle, linger);
            void LeaveKitchen()
            {
                cooking.Close();
                rig.InputEnabled = false;
            }
            IEnumerator Settle(float read)
            {   // 提前打烊, the day's settlement read, 下一天
                yield return Press(dayBtn);
                yield return Wait(0.4f);
                yield return pointer.MoveTo(DemoPointer.Of(settlement, 0.62f, 0.4f), 0.8f);
                yield return Wait(read);
                yield return Press(nextBtn);
            }
            Vector3 Tables()
            {
                var b = floor.TableBounds(1);
                for (int k = 2; k <= Mathf.Max(1, session.Service.Tables.Count); k++) b.Encapsulate(floor.TableBounds(k));
                return new Vector3(b.center.x, rig.groundHeight, b.center.z);
            }
            Vector3 Door() => FindDeep(level, "Spot_Queue_1") is { } d ? d.position : Tables();
            Vector3 Kitchen() => station.GetComponent<BoxCollider>().bounds.center;
            // the view dragged by the pointer until that point of the shop is there on the screen (a stroke or two)
            IEnumerator Look(Vector3 world, float x = 0.5f, float y = 0.5f) => DragTo(pointer, world, At(x, y));
            // the wheel turned (a pinch) with the pointer over that point of the shop
            IEnumerator ZoomAt(Vector3 world, float size, float seconds = 0.9f)
            {
                yield return pointer.MoveTo(OnScreen(world));
                yield return Wait(0.1f);
                rig.minSize = Mathf.Min(rig.minSize, size);
                yield return ScrollZoom(pointer.Pos, size, seconds);
            }
            // over to the kitchen by a drag, the 案台 tapped, the orders cooked, back to the hall
            IEnumerator Cook()
            {
                yield return Look(Kitchen(), 0.42f, 0.5f);
                var at = Kitchen();
                yield return pointer.ClickAt(OnScreen(at), () => OnTap(OnScreen(at)), 0.12f, 0.1f);
                yield return Wait(0.4f);
                yield return CookOrders(pointer);
                yield return Wait(0.4f);
                yield return pointer.ClickAt(cooking.DemoBackPoint(), LeaveKitchen);
                yield return Wait(0.4f);
                // the 小二 going out with the last dishes: the view dragged along after him, now and then
                for (int k = 0; k < 3 && guests.Delivering; k++)
                {
                    yield return Look(guests.WaiterAt, 0.45f, 0.52f);
                    yield return Wait(1.0f);
                }
                yield return Look(Tables(), 0.5f, 0.52f);
            }
            // while they eat, the view pulled back a little and moved on round the shop; the bill; seeing them out
            IEnumerator Meal(float eat)
            {
                for (float t = 0; t < 40f && guests.Delivering; t += Time.deltaTime) yield return null;
                yield return Wait(0.8f);
                yield return ZoomAt(Tables(), homeSize * 0.82f, 0.8f);
                yield return Look(Vector3.Lerp(Tables(), Kitchen(), 0.35f), 0.5f, 0.5f);
                yield return Wait(eat);
                HurryMeals(0.3f, 0.9f);
                for (float t = 0; t < 90f && !session.CanCloseEarly; t += Time.deltaTime) yield return null;
                yield return Wait(0.6f);
                yield return Look(Vector3.Lerp(Door(), Tables(), 0.4f), 0.5f, 0.55f);
                for (float t = 0; t < 20f && guests.Leaving; t += Time.deltaTime) yield return null;
                yield return Wait(0.5f);
            }
            // the door opened (no more than these parties today); a look at the way in, a little closer, as they come
            IEnumerator Open(params string[][] parties)
            {
                yield return Press(dayBtn);
                session.Service.CloseDoor();
                yield return Wait(0.3f);
                var way = Vector3.Lerp(Door(), Tables(), 0.45f);
                yield return ZoomAt(way, homeSize * 0.6f, 0.9f);
                yield return Look(way, 0.48f, 0.55f);
                foreach (var party in parties)
                {
                    DemoParty(party);
                    yield return Wait(1.1f);
                }
                yield return Wait(2.2f);
                yield return Look(Tables(), 0.55f, 0.5f);                  // after them to their table
                yield return Wait(2.4f);
            }
            IEnumerator BuyTable(int n)
            {
                yield return pointer.ClickAt(OnScreen(floor.TableBounds(n).center), OpenShopPanel);
                yield return Wait(1.2f);
                yield return Press(offerBtn);
                while (building) yield return null;
                yield return Wait(0.6f);
            }

            // ---- 进入游戏; 一级①'s first day
            yield return Wait(1.2f);
            if (startButton != null) yield return Press(startButton, 0.2f, 0.2f);
            yield return Wait(0.6f);
            Notice(Loc.T("先点「采购」去集市买菜"));

            // the morning's buying: a heap of flour, 砍价, the seasonings, 优质 vegetables, the meat, the delivery inspected
            yield return Wait(1.1f);
            yield return Press(marketButton);
            yield return Wait(0.6f);
            yield return Press(market.DemoControl("Ten", "flour"));
            yield return Wait(0.35f);
            yield return Press(market.DemoControl("Option0"));
            yield return Wait(1.0f);
            yield return Press(market.DemoControl("Stall_调料"));
            yield return Wait(0.35f);
            foreach (var id in new[] { "salt", "oil", "ginger", "scallion" })
                yield return Press(market.DemoControl("Ten", id), 0.04f, 0.06f);
            yield return Wait(0.15f);
            yield return Press(market.DemoControl("Stall_菜贩"));
            yield return Wait(0.35f);
            yield return Press(market.DemoControl("Premium", "greens"));
            yield return Wait(0.2f);
            yield return Press(market.DemoControl("Ten", "greens"), 0.04f, 0.06f);
            yield return Wait(0.15f);
            yield return Press(market.DemoControl("Stall_肉铺"));
            yield return Wait(0.35f);
            yield return Press(market.DemoControl("Ten", "pork"), 0.04f, 0.06f);
            yield return Wait(0.4f);
            yield return Press(market.DemoControl("Buy"));
            foreach (var lot in session.Pantry.Lots) lot.HiddenBad = 0;   // (no dish lost to a bad portion in the recording)
            yield return Wait(2.2f);
            yield return Press(market.DemoControl("Ok"));
            yield return Wait(0.2f);
            yield return Press(market.DemoControl("Back"));
            yield return Wait(0.5f);

            // 开门营业: a look at the way in as the first guests come up the steps and sit down
            yield return Press(dayBtn);
            yield return Wait(0.3f);
            var way0 = Vector3.Lerp(Door(), Tables(), 0.45f);
            yield return ZoomAt(way0, homeSize * 0.6f, 0.9f);
            yield return Look(way0, 0.48f, 0.55f);
            for (float t = 0; t < 20f && !session.Service.Parties.Any(p => p.State == PartyState.Waiting); t += Time.deltaTime)
                yield return null;
            session.Service.CloseDoor();
            yield return Look(Tables(), 0.55f, 0.5f);
            yield return Wait(2.6f);                                          // they sit; their order comes in
            yield return Cook();
            yield return Meal(2.6f);
            yield return Press(homeButton);                                   // 全景
            yield return Wait(0.6f);
            yield return Settle(3.0f);

            // ---- some days on: enough experience for 一级②, the bigger shop; a second table, two woks
            yield return CardUp(Loc.T("几天后"), Loc.T("经验够了，升到一级②：换了大店面，可以添第二张桌，开两口锅"));
            DemoSkip(6, 66, 400, 1, 12);
            yield return Wait(1.6f);
            yield return CardDown();
            cooking.DemoNoStoveText = false;                                  // with several woks each one's card says what it is doing
            yield return Wait(1.0f);
            yield return BuyTable(2);
            yield return Open(new[] { "D01", "D02" }, new[] { "family", "D04", "D03" });
            yield return Cook();
            yield return Meal(2.4f);
            yield return Press(homeButton);
            yield return Wait(0.5f);
            yield return Settle(3.4f);
            yield return Wait(0.8f);
            Application.Quit();
        }

        /// <summary>
        /// The orders cooked the player's way until none is left: a dish picked under the header if it isn't the chosen one, what
        /// it needs tapped into a free wok, 出锅 as the needle comes into the gold, 装盘 (unless 自动装盘 is on), and each dish on a
        /// tray carried out; a tap on the wok does it with several woks open, the big button with one. 自动做菜 looks after the
        /// dishes it knows; their plates are carried out here too.
        /// </summary>
        IEnumerator CookOrders(DemoPointer pointer, float toss = 0.8f)
        {
            bool one = session.Stoves.Count(s => s.Unlocked) == 1;
            var onTray = new float[GameSession.TrayCount];   // since when each tray has held its dish
            var woks = Enumerable.Range(0, session.Stoves.Count).ToList();
            for (float until = Time.time + 120f; Time.time < until;)
            {
                long now = GameSession.NowMs;
                for (int i = 0; i < onTray.Length; i++)
                    if (session.Trays[i] == null) onTray[i] = 0;
                    else if (onTray[i] == 0) onTray[i] = Time.time;
                int tray = Enumerable.Range(0, onTray.Length).Where(i => session.Trays[i] != null && Time.time - onTray[i] > 0.65f &&
                    session.Service.Pending().Any(x => x.plate.Dish == session.Trays[i].Value.dish)).DefaultIfEmpty(-1).First();
                int outOf = woks.Where(k => !session.AutoPlate && !session.AutoStove[k] && session.InWok[k] is { } w && now - w.atMs >= 550).DefaultIfEmpty(-1).First();
                int fire = woks.Where(k => !session.AutoStove[k] && session.Stoves[k].Dish != null && now - session.Stoves[k].StartMs >= toss * 1000)
                    .OrderBy(k => session.Stoves[k].StartMs).DefaultIfEmpty(-1).First();
                bool urgent = fire >= 0 && now - session.Stoves[fire].StartMs >= 3500;
                var next = cooking.DemoHasFreeWok ? session.OrdersAhead().FirstOrDefault(r => !session.Book.IsAuto(r)) : null;
                if (tray >= 0 && !urgent && (session.FreeTray() < 0 || fire < 0))
                    yield return pointer.ClickAt(cooking.DemoTrayPoint(tray), () => cooking.DemoServe(tray), 0.03f, 0.1f);
                else if (outOf >= 0 && !urgent && session.FreeTray() >= 0)
                    yield return pointer.ClickAt(one ? cooking.DemoCookButtonPoint() : cooking.DemoWokPoint(outOf), () => cooking.DemoTapWok(outOf), 0.03f, 0.1f);
                else if (fire >= 0)
                {
                    yield return pointer.MoveTo(one ? cooking.DemoCookButtonPoint() : cooking.DemoWokPoint(fire));
                    while (!cooking.DemoInGold(fire) && session.Stoves[fire].State(GameSession.NowMs) == StoveState.Cooking) yield return null;
                    pointer.Click();
                    cooking.DemoTapWok(fire);
                    yield return new WaitForSeconds(0.1f);
                }
                else if (next != null) yield return PutTogether(pointer, next);
                else if (!session.Service.Pending().Any() && woks.All(k => session.Stoves[k].Dish == null && session.InWok[k] == null)) yield break;
                else yield return null;
            }
        }

        /// <summary>A dish chosen (from the list under the header, if it isn't already) and what it needs tapped into a wok.</summary>
        IEnumerator PutTogether(DemoPointer pointer, Recipe dish)
        {
            if (cooking.DemoSelected != dish)
            {
                yield return pointer.ClickAt(cooking.DemoHeaderPoint(), cooking.DemoOpenPicker, 0.03f, 0.08f);
                yield return new WaitForSeconds(0.3f);
                yield return pointer.ClickAt(cooking.DemoCardPoint(dish.Id), () => cooking.DemoChoose(dish.Id), 0.03f, 0.08f);
                yield return new WaitForSeconds(0.12f);
            }
            foreach (var id in cooking.DemoNeeds())
                yield return pointer.ClickAt(cooking.DemoItemPoint(id), () => cooking.DemoTap(id), 0.02f, 0.08f);
        }

        /// <summary>A party of workers comes in at once with these orders, one string a guest: "D01", or "D01+D02" for two dishes.</summary>
        /// <summary>A party for the recording, one entry per guest: its dishes ("D01+D02"); a first entry "family" makes
        /// it 妇女与儿童 (a woman, then children).</summary>
        void DemoParty(params string[] guests)
        {
            string type = guests.Length > 0 && guests[0] == "family" ? "family" : "worker";
            var who = type == "family" ? guests.Skip(1) : guests;
            session.Service.ArriveWith(GameSession.NowMs, who.Select(g => g.Split('+').Select(id => session.Data.Recipes.First(r => r.Id == id))), type);
        }

        /// <summary>The storeroom holding this much of everything the menu needs, more of the seasonings.</summary>
        void DemoRestock(int portions)
        {
            var menu = session.OpenRecipes().ToList();
            session.Pantry.Lots.Clear();
            session.Pantry.Fill(menu, portions);
            foreach (var id in menu.SelectMany(r => r.Seasonings.Keys).Distinct())
                session.Pantry.Lots.Add(new Lot { Id = id, Count = portions * 2, UnitCost = session.Data.Ingredients[id].UnitCost });
        }

        /// <summary>Days later, behind a card: today closed and its guests gone; the day, the experience, the money and the
        /// tables as they would be by then, the storeroom stocked; that stage's shop on show, whole.</summary>
        void DemoSkip(int day, int xp, int cash, int tables, int portions)
        {
            if (session.Day.Phase == DayPhase.Service) session.CloseShop();
            if (session.Day.Phase == DayPhase.Settlement) session.NextDay();
            session.Service.Parties.Clear();
            session.Day.SkipTo(day);
            session.Xp = xp;
            session.Cash = cash * 100;
            session.Premises.Grant(tables, day);
            session.OpenStoves();
            session.Book.Counting = true;
            DemoRestock(portions);
            noticeText.transform.parent.gameObject.SetActive(false);
            ApplyStage();
            rig.Frame(homeCenter, homeSize);
        }

        /// <summary>The shop opened with a party at every table, two tables in three served and eating (for the whole tour).</summary>
        IEnumerator DemoFillTables()
        {
            OnDayButton();
            for (int k = session.Service.Tables.Count; k > 0; k--) session.Service.ArriveNow(GameSession.NowMs);
            session.Service.CloseDoor();
            yield return new WaitForSeconds(0.3f);
            foreach (var p in session.Service.Parties.Where(p => p.State == PartyState.Waiting && p.Table % 3 != 2).ToList())
            {
                foreach (var pl in p.Plates.Where(x => !x.Served).ToList())
                    session.Service.Serve(p, pl, Quality.Perfect, GameSession.NowMs);
                p.DiningEndsMs += 60_000;
            }
        }

        /// <summary>Those at table finish sooner than they would in play: in `seconds`, each table `apart` seconds after the last.</summary>
        void HurryMeals(float seconds, float apart = 0f)
        {
            long at = GameSession.NowMs + (long)(seconds * 1000);
            foreach (var p in session.Service.Parties.Where(p => p.State == PartyState.Dining).OrderBy(p => p.Table))
            {
                p.DiningEndsMs = System.Math.Min(p.DiningEndsMs, at);
                at += (long)(apart * 1000);
            }
        }

        /// <summary>The paper card between the demo's chapters: over every screen of the game, under the pointer.</summary>
        void BuildDemoCard()
        {
            var canvas = UIKit.Canvas("DemoCard", 900);
            demoCard = canvas.gameObject.AddComponent<CanvasGroup>();
            demoCard.alpha = 0f;
            demoCard.blocksRaycasts = false;
            UIKit.Rect(canvas.transform, "Paper", Vector2.zero, Vector2.one).gameObject.AddComponent<Image>().color = UIKit.Paper;
            var words = UIKit.Rect(canvas.transform, "Words", Vector2.zero, Vector2.one);
            demoCardWords = words.gameObject.AddComponent<CanvasGroup>();
            demoCardTitle = UIKit.Label(UIKit.Rect(words, "Title", new Vector2(0, 0.5f), new Vector2(1, 0.8f)), "", 116, UIKit.Ink, TextAnchor.LowerCenter, FontStyle.Bold);
            demoCardNote = UIKit.Label(UIKit.Rect(words, "Note", new Vector2(0, 0.25f), new Vector2(1, 0.47f)), "", 44, UIKit.InkSoft, TextAnchor.UpperCenter);
        }

        IEnumerator FadeTo(CanvasGroup g, float to, float seconds)
        {
            float from = g.alpha;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                g.alpha = Mathf.Lerp(from, to, t / seconds);
                yield return null;
            }
            g.alpha = to;
        }

        IEnumerator CardUp(string title, string note)
        {
            demoPointer.Visible = false;
            demoCardTitle.text = title;
            demoCardNote.text = note;
            demoCardWords.alpha = 1f;
            yield return FadeTo(demoCard, 1f, 0.4f);
        }

        IEnumerator CardDown(bool withPointer = true)
        {
            yield return FadeTo(demoCard, 0f, 0.4f);
            demoPointer.Visible = withPointer;
        }

        /// <summary>The card's words faded over to new ones.</summary>
        IEnumerator CardSwap(string title, string note)
        {
            yield return FadeTo(demoCardWords, 0f, 0.3f);
            demoCardTitle.text = title;
            demoCardNote.text = note;
            yield return FadeTo(demoCardWords, 1f, 0.3f);
        }

        /// <summary>
        /// Where the camera goes, looking from `yaw`, for these parts to fill the view (times margin): their boxes' corners as
        /// the camera sees them, as FitRig frames the shop, so that an L-shaped room isn't framed by its empty corners.
        /// `up` metres over the parts are kept in view too (what stands on them, the wall behind).
        /// </summary>
        (Vector3 center, float size) Fit(IEnumerable<Renderer> parts, float margin, float yaw, float up)
        {
            var rot = Quaternion.Euler(rig.pitch, yaw, 0);
            var inv = Quaternion.Inverse(rot);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            foreach (var r in parts)
            {
                var rb = r.bounds;
                rb.Encapsulate(rb.max + Vector3.up * up);
                for (int k = 0; k < 8; k++)
                {
                    var v = inv * new Vector3((k & 1) == 0 ? rb.min.x : rb.max.x, (k & 2) == 0 ? rb.min.y : rb.max.y, (k & 4) == 0 ? rb.min.z : rb.max.z);
                    x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x);
                    y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
                }
            }
            var c = rot * new Vector3((x0 + x1) / 2, (y0 + y1) / 2, 0);
            var fwd = rot * Vector3.forward;
            float size = Mathf.Max((y1 - y0) / 2, (x1 - x0) / 2 / ((float)Screen.width / Screen.height)) * margin;
            return (c + fwd * ((rig.groundHeight - c.y) / fwd.y), size);
        }

        /// <summary>The camera eased to a new centre and size while turning to `yaw`, over `seconds`.</summary>
        IEnumerator Fly((Vector3 center, float size) to, float yaw, float seconds)
        {
            Vector3 c0 = rig.Pivot;
            float s0 = rig.Cam.orthographicSize, y0 = rig.yaw;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float u = t / seconds, e = u * u * u * (u * (u * 6 - 15) + 10);   // smootherstep
                rig.yaw = Mathf.Lerp(y0, yaw, e);
                rig.Frame(Vector3.Lerp(c0, to.center, e), Mathf.Lerp(s0, to.size, e));
                yield return null;
            }
            rig.yaw = yaw;
            rig.Frame(to.center, to.size);
        }

        /// <summary>The camera drifting slowly by `by` (world, on the ground) over `seconds`, as a held shot does.</summary>
        IEnumerator Drift(Vector3 by, float seconds)
        {
            Vector3 c0 = rig.Pivot;
            float s = rig.Cam.orthographicSize;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float u = t / seconds;
                rig.Frame(c0 + by * (u * u * (3 - 2 * u)), s);
                yield return null;
            }
        }

        /// <summary>The view zoomed about a screen point to `toSize`, as the scroll wheel does it, smoothly.</summary>
        IEnumerator ScrollZoom(Vector2 at, float toSize, float seconds)
        {
            float from = rig.Cam.orthographicSize;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float want = Mathf.Lerp(from, toSize, Mathf.SmoothStep(0f, 1f, t / seconds));
                rig.DemoZoom(at, want / rig.Cam.orthographicSize);
                yield return null;
            }
            rig.DemoZoom(at, toSize / rig.Cam.orthographicSize);
        }

        /// <summary>The point on the ground plane the camera sees in line with a table's top (0.78 m up).</summary>
        Vector3 TableTop(Transform table)
        {
            var view = rig.Cam.transform.forward;
            var flat = new Vector3(view.x, 0, view.z);
            return table.position + flat.normalized * (0.78f / Mathf.Max(-view.y / Mathf.Max(flat.magnitude, 1e-4f), 0.1f));
        }

        /// <summary>
        /// For -firstday: a seed whose first party is three workers who between them order every dish of the first menu
        /// (胡饼, 菜面, 馄饨), four plates at most, and who all give 好评 for them served 完美 within their patience; tried on
        /// a Service of its own, opened, ticked, served and paid as the day will be (the same draws in the same order).
        /// </summary>
        static int FirstDaySeed()
        {
            var probe = new GameSession();
            var menu = probe.OpenRecipes().ToList();
            for (int seed = 1; seed < 20000; seed++)
            {
                var sv = new Service(probe.Data, new System.Random(seed));
                sv.StartDay(0, probe.Stage, new[] { 0 }, menu, probe.Reputation);
                sv.Tick(4_000, true);
                var p = sv.Parties.FirstOrDefault();
                if (p == null || p.Guests.Count != 3 || p.Plates.Count() > 4 || p.Plates.Select(x => x.Dish).Distinct().Count() != menu.Count)
                    continue;
                sv.CloseDoor();
                foreach (var plate in p.Plates.ToList()) sv.Serve(p, plate, Quality.Perfect, 20_000);
                sv.Tick(20_000 + ServiceRules.DiningMs(p.HardestDifficulty) + 1, true);
                if (p.State == PartyState.Paid && p.Guests.All(g => g.Review == Review.Good)) return seed;
            }
            return 1;
        }

        /// <summary>
        /// -record &lt;folder&gt;: every frame saved there as it is drawn (frame_00000.jpg …) for a video made from them
        /// (Unity/Tools/record_video.py), the game's clock stepping 1/30 s a frame however long the saving takes. Only the
        /// game's own picture is recorded, whatever covers its window, and it keeps running when the window loses focus.
        /// </summary>
        IEnumerator RecordFrames(string dir)
        {
            Directory.CreateDirectory(dir);
            Application.runInBackground = true;
            Time.captureFramerate = int.TryParse(ArgValue("-fps"), out int fps) ? fps : 30;
            var end = new WaitForEndOfFrame();
            for (int n = 0; ; n++)
            {
                yield return end;
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(dir, $"frame_{n:00000}.jpg"), tex.EncodeToJPG(92));
                Destroy(tex);
            }
        }

        // ------------------------------------------------------------------ automated screenshots

        /// <summary>
        /// Run a player with  -wok &lt;dir&gt; [D08,D07,…]  to look at the raw pieces in the wok: each listed dish is cooked
        /// at once (its raw ingredients straight in) and seen close up while they are tossed, a picture every 0.17 s
        /// for a toss and a half (wok_&lt;dish&gt;_&lt;k&gt;.png), then the finished dish in the wok (wok_&lt;dish&gt;_done.png);
        /// then it quits.
        /// </summary>
        IEnumerator WokShots(string dir, string dishes)
        {
            Directory.CreateDirectory(dir);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return OpenCooking();
            cooking.DemoQuiet = true;
            yield return new WaitForSecondsRealtime(0.8f);
            foreach (var id in dishes.Split(','))
            {
                cooking.DemoShowcase(id);
                yield return cooking.DemoCloseUp(cooking.DemoWok + Vector3.up * 0.05f, 1.0f, 0.6f);
                yield return new WaitForSecondsRealtime(0.6f);
                for (int k = 0; k < 8; k++)
                {
                    yield return new WaitForEndOfFrame();
                    ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"wok_{id}_{k}.png"));
                    yield return new WaitForSecondsRealtime(0.17f);
                }
                while (!cooking.NeedleInGold()) yield return null;
                cooking.DemoTakeOut();
                yield return new WaitForSecondsRealtime(1.0f);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"wok_{id}_done.png"));
                yield return new WaitForSecondsRealtime(0.4f);
                cooking.DemoPlate();
                yield return new WaitForSecondsRealtime(1.2f);
                cooking.DemoClearTrays();
                yield return cooking.DemoCloseUp(Vector3.zero, 0f, 0.3f);
            }
            Application.Quit();
        }

        /// <summary>
        /// -shopshot: the shop of the stage it was started at (-stage), photographed empty, then with a party at every
        /// table (every other table served, its dishes on the table; the rest waiting), whole and close on the tables:
        /// shop_&lt;stage&gt;_empty / shop_&lt;stage&gt; / shop_&lt;stage&gt;_tables.png. Then it quits.
        /// </summary>
        IEnumerator ShopShot(string dir)
        {
            Directory.CreateDirectory(dir);
            string id = session.Stage.Id;
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                yield return new WaitForSecondsRealtime(0.4f);
            }
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot($"shop_{id}_empty");
            OnDayButton();                                      // 开门营业
            for (int k = 0; k < session.Service.Tables.Count; k++) session.Service.ArriveNow(GameSession.NowMs);
            yield return new WaitForSecondsRealtime(0.6f);      // seated, orders taken
            foreach (var p in session.Service.Parties.Where(p => p.State == PartyState.Waiting && p.Table % 2 == 0).ToList())
                foreach (var pl in p.Plates.Where(x => !x.Served).ToList())
                    session.Service.Serve(p, pl, Quality.Perfect, GameSession.NowMs);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Shot($"shop_{id}");
            // close on the tables
            var b = new Bounds();
            bool any = false;
            foreach (var t in level.GetComponentsInChildren<Transform>().Where(x => x.name.StartsWith("D_Table_")))
                foreach (var r in t.GetComponentsInChildren<Renderer>())
                {
                    if (!any) { b = r.bounds; any = true; }
                    else b.Encapsulate(r.bounds);
                }
            if (any)
            {
                b.Expand(new Vector3(2.4f, 4.0f, 2.4f));   // the stools round the tables, and the bubbles over them
                var (center, size) = FrameOf(b, 1f);
                float minSize = rig.minSize;
                rig.minSize = 0.5f;
                rig.Frame(center, size);
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot($"shop_{id}_tables");
                rig.minSize = minSize;
            }
            Application.Quit();
        }

        /// <summary>
        /// -buyshots: buying the next thing for sale, photographed (buy_&lt;stage&gt;_…): the shop with it standing as a sketch
        /// under its price (1_sale), the 添置 page (2_page), then a table popping into place (3_pop, 4_bought), or the 二楼
        /// going up (3_build_a…c, 4_built with its sign), the day's settlement (5_settle), the next morning with the 二楼
        /// open (6_next_day) and a party at every table, upstairs too (7_guests). Then it quits.
        /// </summary>
        IEnumerator BuyShots(string dir)
        {
            Directory.CreateDirectory(dir);
            string id = session.Stage.Id;
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"buy_{id}_{name}.png"));
                yield return new WaitForSecondsRealtime(0.2f);
            }
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("1_sale");
            OpenShopPanel();
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot("2_page");
            var o = session.NextOffer;
            if (o is not { Allowed: true } || session.Cash < o.Price)
            {
                Debug.LogError("BuyShots: nothing can be bought now");
                Application.Quit();
                yield break;
            }
            BuyNext();
            if (o.Kind == OfferKind.Table)
            {
                yield return new WaitForSecondsRealtime(0.22f);
                yield return Shot("3_pop");
                while (building) yield return null;
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot("4_bought");
                Application.Quit();
                yield break;
            }
            foreach (var (wait, name) in new[] { (1.5f, "3_build_a"), (0.7f, "3_build_b"), (0.9f, "3_build_c") })
            {
                yield return new WaitForSecondsRealtime(wait);
                yield return Shot(name);
            }
            while (building) yield return null;
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot("4_built");
            OnDayButton();                                      // 开门营业, and 提前打烊 at once: the day's settlement
            session.CloseShop();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("5_settle");
            NextDay();
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("6_next_day");
            OnDayButton();
            for (int k = 0; k < session.Service.Tables.Count; k++) session.Service.ArriveNow(GameSession.NowMs);
            yield return new WaitForSecondsRealtime(0.6f);
            foreach (var p in session.Service.Parties.Where(p => p.State == PartyState.Waiting && p.Table % 2 == 0).ToList())
                foreach (var pl in p.Plates.Where(x => !x.Served).ToList())
                    session.Service.Serve(p, pl, Quality.Perfect, GameSession.NowMs);
            yield return new WaitForSecondsRealtime(1.0f);
            yield return Shot("7_guests");
            Application.Quit();
        }

        /// <summary>
        /// -stoveshots: the cooking screen at the stage it was started at (-stage), photographed (stove_&lt;stage&gt;_…): the
        /// stove with the blocks that stage has open, the rest with their lids on (1_open); a dish cooking in every open wok
        /// (2_cooking); the first one out and waiting for 装盘 while the others cook (3_out); the second wok picked (4_picked).
        /// Then it quits.
        /// </summary>
        IEnumerator StoveShots(string dir)
        {
            Directory.CreateDirectory(dir);
            string id = session.Stage.Id;
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"stove_{id}_{name}.png"));
                yield return new WaitForSecondsRealtime(0.25f);
            }
            yield return new WaitForSecondsRealtime(1.2f);
            yield return OpenCooking();
            cooking.DemoQuiet = true;
            cooking.DemoChoose("D01");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("1_open");
            var dishes = new[] { "D01", "D02", "D03", "D10" };
            int open = Mathf.Min(session.Stoves.Count(x => x.Unlocked), cooking.DemoBlocks);
            for (int k = open - 1; k >= 0; k--)   // the first wok last, so that it is the picked one
            {
                cooking.DemoCookOn(k, dishes[k % dishes.Length]);
                yield return new WaitForSecondsRealtime(0.4f);
            }
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("2_cooking");
            while (!cooking.NeedleInGold()) yield return null;
            cooking.DemoTakeOut();                                  // the first wok: out, waiting for 装盘
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("3_out");
            if (open > 1)
            {
                cooking.DemoCookOn(1);
                yield return new WaitForSecondsRealtime(0.4f);
                yield return Shot("4_picked");
            }
            Application.Quit();
        }

        /// <summary>
        /// -marketshots: buying at the market, photographed (market_…): the first stall with an order in it (1_stall),
        /// after asking the vendor down (2_bargain), the vegetables in 优质 (3_veg), the delivery inspected (4_report), the
        /// cooking screen's board with the storeroom's counts (5_board), and the day's settlement with the food lines
        /// (6_settle). Then it quits.
        /// </summary>
        /// <summary>
        /// -portalshots dir: the 时空门's strip before its first upgrade (locked, saying when it opens); then as at 二级
        /// (番茄、辣椒、土豆 and 可乐; 玉米淀粉 still locked): opened, 辣椒 picked, brought, swiped to the end; the HUD after.
        /// </summary>
        IEnumerator PortalShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                yield return new WaitForSecondsRealtime(0.4f);
            }

            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("0_hud");
            portal.Open();
            yield return new WaitForSecondsRealtime(0.7f);
            yield return Shot("1_locked");
            portal.DemoPick("tomato");
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot("1b_locked_tap");
            portal.Close();
            yield return new WaitForSecondsRealtime(0.6f);
            var two = session.Data.Stages.First(s => s.Id == "2");
            session.Xp = two.Xp;
            session.Cash = Mathf.Max(session.Cash, 20000);
            session.PortalJustOpened = session.OpenPortalIfDue();
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot("2_hud_open");
            portal.Open();
            yield return new WaitForSecondsRealtime(0.7f);
            yield return Shot("3_open");
            portal.DemoPick("chili", 7);
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot("4_picked");
            portal.DemoBring();
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Shot("5_brought");
            portal.DemoPick("cola");
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot("6_one_a_day");
            portal.DemoSwipe(1f);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("7_swiped");
            portal.Close();
            yield return new WaitForSecondsRealtime(0.6f);
            Application.Quit();
        }

        /// <summary>
        /// -uishots dir: the pages added with the story: 伙计, 菜谱 (a Song dish's card, a later dish's, the achievements),
        /// the scroll map (the shop, the market close up, the 正店), the 比拼's two boards, and a scene of the story with
        /// its choice. Best at -stage 2.
        /// </summary>
        IEnumerator UiShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                yield return new WaitForSecondsRealtime(0.4f);
            }
            IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

            yield return Wait(1.5f);
            yield return Shot("00_hud");
            staffScreen.Open();
            yield return Wait(0.4f);
            yield return Shot("01_staff");
            staffScreen.Close();
            recipeBook.Open();
            yield return Wait(0.4f);
            yield return Shot("02_book");
            recipeBook.DemoShow("D04");
            yield return Wait(0.3f);
            yield return Shot("03_card_song");
            recipeBook.DemoShow("D07");
            yield return Wait(0.3f);
            yield return Shot("04_card_modern");
            recipeBook.DemoShow("D10");
            yield return Wait(0.3f);
            yield return Shot("05_card_locked");
            recipeBook.DemoAchievements();
            yield return Wait(0.3f);
            yield return Shot("06_achievements");
            recipeBook.Close();
            map.Open();
            yield return Wait(1.2f);
            yield return Shot("07_map");
            map.DemoView("market", 2.56f);
            map.DemoTap("market");
            yield return Wait(1.2f);
            yield return Shot("08_map_market");
            map.DemoView("zhengdian", 1.6f);
            map.DemoTap("zhengdian");
            yield return Wait(1.2f);
            yield return Shot("09_map_zhengdian");
            map.Close();
            session.Flags.Add(GameSession.Invited);
            StartCoroutine(contestScreen.AskStart(null));
            yield return Wait(0.4f);
            yield return Shot("10_contest_board");
            contestScreen.DemoAnswer(false);
            yield return Wait(0.3f);
            var r = new ContestResult { Parts = new[] { 352, 150, 160, 82, 35 }, Total = 779, Rank = 1, Won = true, Paid = 45, Good = 37,
                                        Normal = 7, Bad = 1, OnTime = 40, Gross = 69800 };
            StartCoroutine(contestScreen.ShowResult(r));
            yield return Wait(0.4f);
            yield return Shot("11_contest_result");
            contestScreen.DemoAnswer(false);
            yield return Wait(0.3f);
            if (dialogue.Has("ch1_arrive"))
            {
                session.ShopName = Loc.English ? "Bianhe Kitchen" : "汴河小馆";
                StartCoroutine(dialogue.Play("ch1_arrive"));
                yield return Wait(0.5f);
                yield return Shot("12_dialogue");
                for (int k = 0; k < 40 && !dialogue.Choosing; k++)
                {
                    dialogue.DemoNext();
                    yield return Wait(0.15f);
                    if (k == 2) yield return Shot("13_dialogue_line");
                }
                yield return Wait(0.3f);
                yield return Shot("14_choice");
                dialogue.DemoPick("A");
                for (int k = 0; k < 30 && dialogue.Busy; k++) { dialogue.DemoNext(); yield return Wait(0.1f); }
            }
            yield return Wait(0.3f);
            Application.Quit();
        }

        /// <summary>
        /// -storyshots dir: the story played through by itself as a player would, a picture at each scene and choice:
        /// the shop's name and 第一关 (the market, the delivery, the three workers: a dear recommendation taken back, a
        /// dish out too soon and made again, the bill), 第二关 the next day (the students, the spilt water, the 小二 taken
        /// on), the first regular, the 小二's first day; then on to 一级③ (the 时空门's upgrade), 二级 (the first 可乐, the
        /// 仙人, a 跑单客 chased), 三级 (the invitation), the 正店比拼 (the emperor, the change of taste, the board) and the
        /// ending. The kitchen is cooked by a bot through the session (no cooking screen); the clock runs 3× between scenes.
        /// Saves nothing.
        /// </summary>
        IEnumerator PlayStoryShots(string dir)
        {
            Directory.CreateDirectory(dir);
            int n = 0;
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"{n++:000}_{name}.png"));
                yield return new WaitForSecondsRealtime(0.25f);
            }
            IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
            var picks = new Dictionary<string, string[]>
            {
                ["ch1_arrive"] = new[] { "B", "B1" }, ["ch1_taste"] = new[] { "D1" }, ["ch1_late"] = new[] { "C1" }, ["ch1_portion"] = new[] { "E1" },
                ["ch2_arrive"] = new[] { "A" }, ["ch2_spill"] = new[] { "E1" }, ["contest_taste"] = new[] { "self" },
            };
            var shotScenes = new HashSet<string>();
            // plays whatever the story has queued, line by line, a picture at the first line of each scene and at each choice
            IEnumerator Talk(float upTo = 6f)
            {
                float until = Time.realtimeSinceStartup + upTo;
                while (Time.realtimeSinceStartup < until && !story.Busy) yield return null;   // (a scene about to start)
                int guard = 0;
                while (story.Busy && guard++ < 4000)
                {
                    if (!dialogue.Busy) { yield return null; continue; }
                    string sc = dialogue.Scene;
                    if (sc == "name")
                    {
                        yield return Wait(0.3f);
                        yield return Shot("name");
                        dialogue.DemoName(Loc.English ? "Bianhe Kitchen" : "汴河小馆");
                        yield return Wait(0.2f);
                        continue;
                    }
                    if (shotScenes.Add(sc)) { yield return Wait(0.25f); yield return Shot(sc); }
                    if (dialogue.Choosing)
                    {
                        yield return Wait(0.2f);
                        yield return Shot(sc + "_choice");
                        var on = dialogue.Options.ToList();
                        string pick = picks.TryGetValue(sc, out var want) ? want.FirstOrDefault(on.Contains) : null;
                        dialogue.DemoPick(pick ?? on.FirstOrDefault());
                        yield return Wait(0.3f);
                        continue;
                    }
                    dialogue.DemoNext();
                    yield return Wait(0.06f);
                }
            }
            // the kitchen, headless: what is ordered goes on a free stove, out in the gold (the first one too soon if
            // asked), plated and carried out
            bool spoilNext = false;
            bool cooking = true;
            IEnumerator Chef()
            {
                while (cooking)
                {
                    if (!GameSession.Paused && session.Day.Phase == DayPhase.Service)
                    {
                        long now = GameSession.NowMs;
                        for (int k = 0; k < session.Stoves.Count; k++)
                        {
                            var s = session.Stoves[k];
                            if (session.AutoStove[k] || s.Dish == null) continue;
                            bool gold = CookRules.InGold(s.Dish.Difficulty, s.Needle(now));
                            if (spoilNext && !gold && now - s.StartMs > 300) { spoilNext = false; session.TakeOut(s); session.Plate(k); continue; }
                            if (gold && !spoilNext) { session.TakeOut(s); session.Plate(k); }
                        }
                        for (int i = 0; i < GameSession.TrayCount; i++)
                            if (session.Trays[i] != null) session.ServeTray(i, discard: true);
                        foreach (var dish in session.OrdersAhead().Distinct().ToList())
                        {
                            int k = Enumerable.Range(0, session.Stoves.Count).Where(j => session.Stoves[j].Unlocked && session.Stoves[j].Dish == null &&
                                session.InWok[j] == null && !session.AutoStove[j] && CookRules.CanCook(session.Stoves[j].Tier, dish.Difficulty)).DefaultIfEmpty(-1).First();
                            if (k < 0) break;
                            if (session.StartDish(k, dish, out _) != Stove.StartResult.Ok) session.Pantry.Fill(new[] { dish }, 2);
                        }
                    }
                    yield return null;
                }
            }
            IEnumerator Until(System.Func<bool> done, float upTo)
            {
                float until = Time.realtimeSinceStartup + upTo;
                while (!done() && Time.realtimeSinceStartup < until)
                {
                    if (story.Busy) { Time.timeScale = 1f; yield return Talk(0f); }
                    Time.timeScale = 3f;
                    yield return null;
                }
                Time.timeScale = 1f;
            }
            IEnumerator Buy()
            {
                var need = session.OpenRecipes().SelectMany(r => r.Ingredients.Concat(r.Seasonings)).Where(kv => kv.Value > 0).Select(kv => kv.Key).Distinct();
                var order = need.Select(id => new OrderLine { Id = id, Grade = Grade.Normal, Qty = session.Data.Ingredients[id].IsMain ? 6 : 8 }).ToList();
                if (session.BuyFood(order) == null) session.StockForDemo();
                yield return Talk();
            }
            IEnumerator Close(string tag)
            {
                session.Service.CloseDoor();
                yield return Until(() => session.CanCloseEarly || session.Day.Phase == DayPhase.Settlement, 240f);
                if (session.Day.Phase == DayPhase.Service) session.CloseShop();
                yield return Wait(0.6f);
                yield return Talk(1.5f);
                yield return Shot(tag + "_settlement");
            }
            IEnumerator Morning(string tag)
            {
                NextDay();
                yield return Wait(0.8f);
                yield return Talk(2f);
                yield return Shot(tag + "_morning");
            }
            void JumpTo(string stage)
            {
                var st = session.Data.Stages.First(x => x.Id == stage);
                session.Xp = Mathf.Max(session.Xp, st.Xp);
                session.Premises.Grant(st.TableCap, session.Day.Day);
                session.Cash = Mathf.Max(session.Cash, 300000);
            }

            yield return Wait(1.2f);
            StartCoroutine(Chef());
            // ---- 第一关
            yield return Talk();                                   // the name, 第一关's opening
            yield return Shot("day1_hud");
            StartCoroutine(OpenMarket());                          // 第一关's walk to the market, then the page
            yield return Talk();
            yield return Until(() => market.IsOpen, 10f);
            yield return Wait(0.6f);
            yield return Shot("day1_market");
            market.Close();
            yield return Buy();                                    // the delivery looked over
            OnDayButton();
            spoilNext = true;                                      // the first dish out too soon: 没熟, made again
            yield return Until(() => session.Flags.Contains(GameSession.Chapter1Done) && !story.Busy, 200f);
            yield return Wait(0.5f);
            yield return Shot("day1_hall");
            yield return Close("day1");
            // ---- 第二关, the first regular, the 小二 taken on
            yield return Morning("day2");
            yield return Buy();
            OnDayButton();
            yield return Until(() => session.Flags.Contains(GameSession.Chapter2Done) && !story.Busy, 200f);
            yield return Until(() => session.Service.Parties.Any(p => p.Script == "regular_1" && p.Done), 120f);
            yield return Shot("day2_hall");
            yield return Close("day2");
            // ---- the 小二's first day
            yield return Morning("day3");
            session.StockForDemo();
            OnDayButton();
            yield return Until(() => session.Flags.Contains("seen_waiter_first") && !story.Busy, 120f);
            yield return Until(() => session.Service.Parties.Any(p => p.State == PartyState.Dining), 60f);
            yield return Wait(1.5f);
            yield return Shot("day3_waiter");
            staffScreen.Open();
            yield return Wait(0.3f);
            yield return Shot("day3_staff");
            staffScreen.Close();
            yield return Close("day3");
            // ---- 一级③: the 时空门's first upgrade the next morning
            JumpTo("1_3");
            yield return Morning("portal");
            portal.Open();
            yield return Wait(0.6f);
            yield return Shot("portal_open");
            portal.Close();
            session.StockForDemo();
            OnDayButton();
            yield return Until(() => session.Service.GuestsPaid >= 4, 120f);
            yield return Close("1_3");
            // ---- 二级: the first 可乐, the 仙人, a 跑单客
            JumpTo("2");
            yield return Morning("level2");
            session.ImmortalDay = session.Day.Day;
            session.ImmortalArrivesToday = true;
            session.BringThroughPortal("cola", 4);
            yield return Wait(0.3f);
            yield return Talk();                                   // 可乐鸡翅试菜
            session.StockForDemo();
            OnDayButton();
            session.Service.Plan(new PartyPlan { Type = "worker", Size = 1, Runner = true, AtMs = 20_000 });
            yield return Until(() => session.Service.Parties.Any(p => p.Runner && p.State == PartyState.Running), 150f);
            yield return Talk(1f);
            yield return Wait(0.2f);
            yield return Shot("runaway_prompt");
            story.Chase();
            yield return Until(() => session.Service.Parties.Any(p => p.Script == "immortal" && p.Done) && !story.Busy, 200f);
            yield return Wait(0.5f);
            yield return Shot("level2_hall");
            yield return Close("level2");
            // ---- 三级: the invitation, then the 比拼
            JumpTo("3");
            yield return Morning("level3");
            session.Pantry.Fill(session.OpenRecipes(), 90);      // (a 比拼 day's worth: 54 guests)
            OnContestButton();
            yield return Wait(0.6f);
            yield return Shot("contest_board");
            contestScreen.DemoAnswer(true);
            yield return Wait(0.3f);
            yield return Until(() => session.Day.Phase == DayPhase.Settlement, 260f);
            yield return Wait(0.5f);
            for (int k = 0; k < 6 && (story.Busy || contestScreen.IsOpen); k++)
            {
                yield return Talk(1f);
                if (contestScreen.IsOpen)
                {
                    yield return Wait(0.3f);
                    yield return Shot("contest_result");
                    contestScreen.DemoAnswer(false);
                    yield return Wait(0.3f);
                }
            }
            yield return Shot("contest_settlement");
            yield return Morning("after_contest");                 // the ending, if it was won
            recipeBook.Open();
            recipeBook.DemoAchievements();
            yield return Wait(0.3f);
            yield return Shot("achievements");
            cooking = false;
            Application.Quit();
        }

        IEnumerator MarketShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"market_{name}.png"));
                yield return new WaitForSecondsRealtime(0.25f);
            }
            yield return new WaitForSecondsRealtime(1.2f);
            market.Open();
            var stalls = market.DemoStalls.ToList();
            market.DemoAdd("flour", 20);
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Shot("1_stall");
            market.DemoBargain(0);
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Shot("2_bargain");
            if (stalls.Contains("调料"))
            {
                market.DemoShow("调料");
                foreach (var id in new[] { "salt", "oil", "scallion", "ginger" }) market.DemoAdd(id, 20);
            }
            if (stalls.Contains("肉铺"))
            {
                market.DemoShow("肉铺");
                market.DemoAdd("pork", 10);
            }
            if (stalls.Contains("菜贩"))
            {
                market.DemoShow("菜贩");
                market.DemoAdd("greens", 12, Core.Grade.Premium);
                market.DemoAdd("radish", 10);
            }
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Shot("3_veg");
            market.DemoBuy();
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("4_report");
            market.Close();
            yield return OpenCooking();
            cooking.DemoChoose("D02");
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("5_board");
            cooking.Close();
            yield return new WaitForSecondsRealtime(0.3f);
            OnDayButton();                                      // 开门营业, and 提前打烊 at once: the settlement
            session.CloseShop();
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("6_settle");
            Application.Quit();
        }

        /// <summary>
        /// -autoshots: 自动做菜 at work, photographed (auto_&lt;stage&gt;_…): the open dishes counted as cooked well often enough,
        /// the shop opened and a party at every table; in the kitchen auto-cook takes two woks for their orders (1_cooking),
        /// and a while later the dishes are out on the trays (2_trays); the hall (3_hall). Then it quits.
        /// </summary>
        IEnumerator AutoShots(string dir)
        {
            Directory.CreateDirectory(dir);
            string id = session.Stage.Id;
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"auto_{id}_{name}.png"));
                yield return new WaitForSecondsRealtime(0.25f);
            }
            session.Book.Counting = true;
            foreach (var r in session.OpenRecipes())
                for (int k = 0; k < CookRules.AutoCookThreshold(r.Difficulty); k++) session.Book.RecordHandCooked(r, Quality.Perfect);
            yield return new WaitForSecondsRealtime(1.2f);
            OnDayButton();                                      // 开门营业
            for (int k = 0; k < session.Service.Tables.Count; k++) session.Service.ArriveNow(GameSession.NowMs);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return OpenCooking();
            cooking.DemoQuiet = false;
            yield return new WaitForSecondsRealtime(1.2f);
            yield return Shot("1_cooking");
            yield return new WaitForSecondsRealtime(3.5f);
            yield return Shot("2_trays");
            cooking.Close();
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("3_hall");
            Application.Quit();
        }

        IEnumerator TakeShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                yield return new WaitForSecondsRealtime(0.4f);
            }

            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("1_overview");
            OnDayButton();                                    // 开门营业: the first group comes in ~4 s
            var table = FindDeep(level, "D_Table_1");
            rig.Frame(table.position + new Vector3(-0.5f, 0, -0.8f), 3.2f);
            yield return new WaitForSecondsRealtime(5f);
            yield return Shot("2_guests_seated");
            var sp = rig.Cam.WorldToScreenPoint(station.GetComponent<BoxCollider>().bounds.center);
            OnTap(sp);
            yield return new WaitForSecondsRealtime(0.6f);
            yield return Shot("3_cooking_orders");
            int n = 0;
            while (cooking.DemoCookPending())
            {
                yield return new WaitForSecondsRealtime(1.0f);
                while (cooking.NeedleInGold()) yield return null;   // wait for the next pass through the gold
                if (n == 0) yield return Shot("4_cooking");
                if (n == 0) yield return Shot("4b_cooking");   // the raw ingredients a moment later, mid-toss
                while (!cooking.NeedleInGold()) yield return null;
                cooking.DemoTakeOut();
                yield return new WaitForSecondsRealtime(0.6f);
                if (n == 0) yield return Shot("5_out_of_the_wok");    // the finished dish in the wok
                cooking.DemoPlate();
                yield return new WaitForSecondsRealtime(0.25f);
                if (n == 0) yield return Shot("5a_plating");           // flying to its tray
                yield return new WaitForSecondsRealtime(0.5f);
                if (n == 0) yield return Shot("5b_plated");
                cooking.DemoServeAll();
                yield return new WaitForSecondsRealtime(0.2f);
                n++;
            }
            yield return Shot("5b_all_served");
            cooking.Close();
            yield return new WaitForSecondsRealtime(1f);
            yield return Shot("6_hall_dining");
            float until = Time.realtimeSinceStartup + 40f;   // the next group may walk in meanwhile
            while (!session.Service.Parties.Where(p => p.Table == 0).All(p => p.State != PartyState.Dining && p.State != PartyState.Waiting) && Time.realtimeSinceStartup < until) yield return null;
            yield return new WaitForSecondsRealtime(0.3f);
            yield return Shot("7_checkout");
            OnDayButton();                                    // 提前打烊 now that the table has paid
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("8_settlement");
            Application.Quit();
        }
    }
}
