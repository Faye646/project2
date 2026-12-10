using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BianHe.Core;
using Unity.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Key = UnityEngine.InputSystem.Key;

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
        static readonly int StorybookId = Shader.PropertyToID("_Storybook");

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
        Tutorial tutorial;          // 新手教程: day one's first dish taught step by step
        KeyHelp keyHelp;            // 按键说明 (F1)
        Button startBtn;            // 进入游戏 (Space / Enter too)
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
        MarketStreet street;   // the market street the player walks (none in a copy without its model)
        bool viaStreet;        // the market page opens from the street in play; the scripted runs open the page itself
        bool travelling;       // the map's market tapped: into the painting and over to the street (hands off meanwhile)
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
            LoadingScreen.Clear();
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
            bool levelDemo = System.Array.IndexOf(args, "-leveldemo") >= 0;
            session = new GameSession(firstDay || gameDemo || stageDemo || levelDemo ? FirstDaySeed() : null);
            // the story plays in ordinary play; the screenshot and demo runs go as they always went (-nostory: off in play too)
            string[] scriptedRuns = { "-shots", "-shopshot", "-buyshots", "-stoveshots", "-marketshots", "-portalshots", "-autoshots", "-uishots", "-physshots", "-museumshots", "-startshots",
                                      "-video", "-hallvideo", "-firstday", "-gamedemo", "-stagedemo", "-showshop", "-wok", "-nostory", "-streetshots", "-streetvideo", "-haggledemo", "-bubbleshots", "-curtainshots", "-curtainvideo", "-crowdshots",
                                      "-loadingvideo", "-eatclose", "-leveldemo", "-travelshots" };
            bool storyRun = System.Array.IndexOf(args, "-storyshots") >= 0 || System.Array.IndexOf(args, "-tutorialshots") >= 0;
            bool storyOn = !scriptedRuns.Any(a => System.Array.IndexOf(args, a) >= 0) || storyRun;
            // (-leveldemo and -travelshots go to market as one plays: 采购, the scroll map, the street, the argument)
            // (-viastreet: a screenshot run, -tutorialshots, going that way too)
            viaStreet = !scriptedRuns.Any(a => System.Array.IndexOf(args, a) >= 0) && !storyRun
                        || levelDemo || System.Array.IndexOf(args, "-travelshots") >= 0 || System.Array.IndexOf(args, "-viastreet") >= 0;
            if (storyRun) SaveGame.Disabled = true;   // the test run plays a new game and saves nothing over the player's
            if (!storyOn || storyRun) Application.runInBackground = true;   // the screenshot and demo runs go on behind other windows
            else
            {   // in play too, so the music plays on behind another window; but the game's clock stands meanwhile (OnApplicationFocus)
                Application.runInBackground = true;
                focusPause = true;
            }
            // the screenshot runs play silently (they go on behind whatever else is open on this machine, someone's game
            // included); a recorded run (-record) keeps its sound for the video
            string[] silentRuns = { "-shots", "-shopshot", "-buyshots", "-stoveshots", "-marketshots", "-portalshots", "-autoshots", "-uishots",
                                    "-physshots", "-museumshots", "-startshots", "-storyshots", "-streetshots", "-bubbleshots", "-curtainshots", "-crowdshots", "-wok",
                                    "-tutorialshots", "-travelshots" };
            if (silentRuns.Any(a => System.Array.IndexOf(args, a) >= 0) && System.Array.IndexOf(args, "-record") < 0)
                AudioListener.volume = 0f;
            // clips for an edit (2026-12-01, the NYU video: the music laid under it afterwards as one bed): -nomusic, the
            // sound effects only; -nopointer, the demo's mouse arrow and click rings left out
            if (System.Array.IndexOf(args, "-nomusic") >= 0) Sound.MusicVolume = 0f;
            if (System.Array.IndexOf(args, "-nopointer") >= 0) DemoPointer.Hidden = true;
            session.Scripted = !storyOn;
            // the scene painted as the figures are (the user, 2026-11-29: "厨房和餐厅的光影…和人物一个画风"): 淡彩, WatercolorLit's
            // _Storybook (the patch's big colour shapes only, no dappled light, lighter and warmer shade, paler colours, a
            // heavier line). -style now: the watercolour light as before; -style plain (or -plaintoon): plain 三渲二
            string style = Arg("-style") ?? (System.Array.IndexOf(args, "-plaintoon") >= 0 ? "plain" : "story");
            Shader.SetGlobalFloat(StorybookId, style == "story" ? 1f : 0f);
            Shader.SetGlobalFloat(PlainToonId, style == "plain" ? 1f : 0f);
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
            // the ground round the shop: only its shadow on the paper (the user, 2026-11-30: "不要那些土路和建筑了，你给地面上
            // 加上一大块阴影，符合整个建筑物的的那种")
            GroundShadow.Make(level ? level.position + new Vector3(8f, 0f, 6f) : Vector3.zero);
            market = new GameObject("Market").AddComponent<MarketScreen>();
            market.Build(session);
            street = MarketStreet.Make(session, market, rig.pitch, rig.yaw);
            if (street) street.Closed += OnStreetClosed;
            portal = new GameObject("Portal").AddComponent<PortalScreen>();
            portal.Build(session);
            session.Service.Notice += Notice;
            session.Service.Paid += OnPaid;
            // 客人进店: the wind chime as a party comes in to its table (only its first few seconds: the user's file name)
            session.Service.Seated += _ => Sound.Play("chime");

            dialogue = new GameObject("Dialogue").AddComponent<DialogueScreen>();
            story = new GameObject("Story").AddComponent<StoryDirector>();
            dialogue.Build(s => story.Fill(s));
            dialogue.ChefName = () => session.CustomChefName;   // (on the chef's name tab)
            // (typed out with blips in play; whole lines in the scripted runs, unless -typewriter asks for it there too)
            dialogue.Typewriter = storyOn && !storyRun || System.Array.IndexOf(args, "-typewriter") >= 0;
            story.On = storyOn;
            story.Setup(session, dialogue, Notice, (t, line, secs) => guests.Say(t, line, secs));
            story.Ready = () => !building;   // (the story's scenes come first: the lesson waits for them, Tutorial "hold")
            story.MarketOpen = () => market.IsOpen || (street && street.IsOpen);   // (the street is the market too)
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
                if (id is not ("market" or "dock") || session.Day.Phase != DayPhase.BeforeOpening || travelling) return;
                StartCoroutine(MapToMarket(id));
            };

            // the sun over the shop from the upper left of the view, high: every shadow falls to the lower right of what casts
            // it, where the camera sees it, under the tables, the stools, the walls and the neighbours (the user,
            // 2026-11-30: "模型下面要有影子"); the painted light, from the left too, stays as it was
            var sunLight = RenderSettings.sun ? RenderSettings.sun : FindObjectsByType<Light>(FindObjectsInactive.Exclude).FirstOrDefault(l => l.type == LightType.Directional);
            if (sunLight) sunLight.transform.rotation = ShadeLight.ShadowSun(new Vector3(1f, 0f, 0.3f), 45f);   // (lower: the whole shop's shadow lies out on the ground beside it)

            cooking = new GameObject("Cooking").AddComponent<CookingScreen>();
            cooking.Build(session, cookSet);
            cooking.Closed += OnCookingClosed;
            tutorial = new GameObject("Tutorial").AddComponent<Tutorial>();
            tutorial.Build(session, cooking, () => rig.Cam,
                           () => station && station.GetComponent<BoxCollider>() is { } tutStationBox ? tutStationBox.bounds : (Bounds?)null,
                           tutAt => rig.Frame(tutAt, Mathf.Clamp(rig.Cam.orthographicSize, homeSize * 0.4f, homeSize * 0.8f)),
                           () => openingCooking, () => StartCoroutine(OpenCooking()));
            tutorial.Map(() => map.IsOpen && !travelling, () => map.PinOf("market"), () => map.Go("market"));
            tutorial.Hall(() => marketButton, () => dayButton ? (RectTransform)dayButton.transform : null,
                          () => market.IsOpen || (street && street.IsOpen) || travelling, () => story.Busy,
                          () =>
                          {
                              if (recipeBook.IsOpen) recipeBook.Close();
                              if (map.IsOpen) map.Close();
                              if (staffScreen.IsOpen) staffScreen.Close();
                              if (portal.IsOpen) portal.Close();
                              if (shopPanel && shopPanel.gameObject.activeSelf) CloseShopPanel();
                          },
                          () => StartCoroutine(OpenMarket()), OnDayButton);

            rig.Tapped += OnTap;
            sceneMask = rig.Cam.cullingMask;
            ApplyStage();
            BuildHud();
            keyHelp = new GameObject("KeyHelp").AddComponent<KeyHelp>();
            keyHelp.Build();
            // the start screen (进入游戏) in play and in the stage demo; the other runs start straight in
            string[] straightIn = { "-shots", "-shopshot", "-buyshots", "-stoveshots", "-marketshots", "-portalshots", "-autoshots", "-uishots", "-storyshots", "-physshots", "-museumshots", "-video", "-streetshots",
                                    "-hallvideo", "-firstday", "-gamedemo", "-showshop", "-wok", "-streetvideo", "-haggledemo", "-bubbleshots", "-curtainshots", "-curtainvideo", "-crowdshots",
                                    "-tutorialshots", "-eatclose", "-travelshots" };
            if (!straightIn.Any(a => System.Array.IndexOf(args, a) >= 0))
            {
                BuildStartScreen();
                Sound.Music("theme", 0.3f);
            }
            else EnterGame();

            if (Arg("-record") is { } recordDir) StartCoroutine(RecordFrames(recordDir));
            if (Arg("-shots") is { } shots) StartCoroutine(TakeShots(shots));
            if (Arg("-shopshot") is { } shopShots) StartCoroutine(ShopShot(shopShots));
            if (Arg("-buyshots") is { } buyShots) StartCoroutine(BuyShots(buyShots));
            if (Arg("-stoveshots") is { } stoveShots) StartCoroutine(StoveShots(stoveShots));
            if (Arg("-marketshots") is { } marketShots) StartCoroutine(MarketShots(marketShots));
            if (Arg("-portalshots") is { } portalShots) StartCoroutine(PortalShots(portalShots));
            if (Arg("-uishots") is { } uiShots) StartCoroutine(UiShots(uiShots));
            if (Arg("-startshots") is { } startShots) StartCoroutine(StartShots(startShots));
            if (Arg("-physshots") is { } physShots) StartCoroutine(PhysShots(physShots));
            if (Arg("-museumshots") is { } museumShots) StartCoroutine(MuseumShots(museumShots));
            if (Arg("-storyshots") is { } storyShots) StartCoroutine(PlayStoryShots(storyShots));
            if (Arg("-tutorialshots") is { } tutorialShots) StartCoroutine(TutorialShots(tutorialShots));
            if (Arg("-autoshots") is { } autoShots) StartCoroutine(AutoShots(autoShots));
            if (Arg("-streetshots") is { } streetShots) StartCoroutine(StreetShots(streetShots));
            if (Arg("-bubbleshots") is { } bubbleShots) StartCoroutine(BubbleShots(bubbleShots));
            if (Arg("-curtainshots") is { } curtainShots) StartCoroutine(CurtainShots(curtainShots));
            if (Arg("-crowdshots") is { } crowdShots) StartCoroutine(CrowdShots(crowdShots));
            if (Arg("-crowdlook") is { } crowdLook) HaggleScreen.CrowdLook = crowdLook;   // (plain, ink, paper: crowd.py)
            if (System.Array.IndexOf(args, "-streetvideo") >= 0) StartCoroutine(StreetVideo());
            if (System.Array.IndexOf(args, "-haggledemo") >= 0) StartCoroutine(HaggleVideo());
            if (System.Array.IndexOf(args, "-loadingvideo") >= 0) StartCoroutine(LoadingVideo());
            if (System.Array.IndexOf(args, "-eatclose") >= 0) StartCoroutine(EatCloseVideo(Arg("-eatposes"), Arg("-eatsize")));
            if (System.Array.IndexOf(args, "-hallvideo") >= 0) StartCoroutine(PlayHallVideo());   // stocks its own storeroom
            if (System.Array.IndexOf(args, "-curtainvideo") >= 0) StartCoroutine(PlayCurtainVideo());   // (and this one too)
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
            if (levelDemo) StartCoroutine(PlayStageDemo(true));
            if (System.Array.IndexOf(args, "-travelshots") >= 0) StartCoroutine(TravelShots(Arg("-travelshots")));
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
            // far enough back that the ground at the bottom edge of the widest view (its shadows) is in front of the camera
            // (an orthographic view looks the same from any distance; only what it clips changes)
            rig.distance = Mathf.Max(rig.distance, rig.maxSize * Mathf.Cos(rig.pitch * Mathf.Deg2Rad) / Mathf.Sin(rig.pitch * Mathf.Deg2Rad) + 16f);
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
            UIKit.Crown(title);
            titleText = UIKit.Label(title, Loc.T("初始·1桌"), 40, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            var status = UIKit.Place(root, "Status", 32, 136, 330, 110);
            UIKit.Panel(status, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.92f));
            statusText = UIKit.Label(status, "", 28, UIKit.Ink, TextAnchor.MiddleLeft).Fit(16);
            statusText.gameObject.AddComponent<OneLine>().Least = 0.6f;   // (each of its two lines whole: "Money 1000 wen")
            if (UIKit.Icon(status, "pouch", new Vector2(0, 0.5f), new Vector2(26, 0), new Vector2(66, 72)))
            {
                statusText.rectTransform.offsetMin = new Vector2(100, statusText.rectTransform.offsetMin.y);   // (the money's pouch on its left)
                statusText.rectTransform.offsetMax = new Vector2(-30, statusText.rectTransform.offsetMax.y);   // (and the plaque's curl on its right)
            }
            var notice = UIKit.Rect(root, "Notice", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            notice.anchorMin = notice.anchorMax = new Vector2(0.5f, 0);
            notice.pivot = new Vector2(0.5f, 0);
            notice.anchoredPosition = new Vector2(0, 120);   // just above the hint bar, clear of the table bubble
            notice.sizeDelta = new Vector2(1200, 80);
            UIKit.Panel(notice, UIKit.HasKit ? UIKit.Good : new Color(UIKit.Ink.r, UIKit.Ink.g, UIKit.Ink.b, 0.88f), false);
            noticeText = UIKit.Label(notice, "", 32, Color.white).Fit(18).Between(0.6f);
            notice.gameObject.SetActive(false);

            // business day: phase / time left, and the one button that moves the day on
            var day = UIKit.Rect(root, "Day", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            day.pivot = new Vector2(0.5f, 1);
            day.anchoredPosition = new Vector2(-150, -28);
            day.sizeDelta = new Vector2(640, 96);
            UIKit.Panel(day, UIKit.Paper);
            UIKit.Band(day);
            dayText = UIKit.Label(day, "", 32, UIKit.Ink);
            var dayBtn = UIKit.Rect(root, "DayButton", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            dayBtn.pivot = new Vector2(0, 1);
            dayBtn.anchoredPosition = new Vector2(170, -28);
            dayBtn.sizeDelta = new Vector2(260, 96);
            dayButton = UIKit.Button(dayBtn, Loc.T("开门营业"), 38, UIKit.HasKit ? UIKit.Fire : UIKit.Accent, Color.white, OnDayButton);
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
            UIKit.Button(mapButton, Loc.T("地图"), 40, UIKit.Paper, UIKit.Ink, () => StartCoroutine(OpenMap()));

            // 按键说明 (F1), under 地图: every key of the PC build (KeyHelp)
            var keysButton = UIKit.Place(root, "KeysButton", 32, 586, 200, 66);
            UIKit.Button(keysButton, Loc.T("F1 按键说明"), 26, UIKit.Paper, UIKit.InkSoft, () => keyHelp.Toggle());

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
            var sTab = UIKit.Window(settlement);
            var sTitle = UIKit.Rect(settlement, "Title", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -110), new Vector2(0, -20));
            UIKit.Title(sTab, sTitle, Loc.T("打烊结算"), 52);
            var sBody = UIKit.Rect(settlement, "Body", Vector2.zero, Vector2.one, new Vector2(60, 150), new Vector2(UIKit.HasKit ? -130 : -60, -120));   // (short of the tassel)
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
            if (up && session.TierAt(session.Stage) != session.TierAt(before)) news.Add(Loc.F("四口锅都换成{0}了", CookRules.Name(session.TierAt(session.Stage))));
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
            Sound.Music("kitchen", 1.5f);
            StartCoroutine(story.Begin());
        }

        /// <summary>采购: the first time on day one, 第一关's walk to the market comes first. In play the scroll map then
        /// (the user, 2026-12-03: "点击进去，然后还可以看到张择端原画作为地图那个界面，然后从中选择地点进入桥对岸"; the
        /// design's 一级从地图上的集市进采购): 《清明上河图》 on the Rainbow Bridge, the places to buy at glowing; the market tapped,
        /// over the bridge to the market street (MapToMarket). In the scripted runs the buying page itself, as before.</summary>
        IEnumerator OpenMarket()
        {
            if (travelling || map.IsOpen && map.Travel) yield break;
            yield return story.BeforeMarket();
            if (session.Day.Phase != DayPhase.BeforeOpening) yield break;
            if (!viaStreet || street == null) { market.Open(); yield break; }
            yield return OpenMap("bridge", true);   // (the bridge in the middle: our shop to its right, the market to its left)
        }

        /// <summary>
        /// A place on the map to buy at, tapped before opening (the user, 2026-12-03: "从中选择地点进入桥对岸"): the view goes
        /// in on it, the painting gives way to paper and the market street comes up out of it, one standing at the far end
        /// of its wooden bridge (MarketStreet.Open), the market across it. Day one's walk to the market (the story) first.
        /// The scripted runs that buy on the page go to the page.
        /// </summary>
        IEnumerator MapToMarket(string id)
        {
            if (travelling) yield break;
            travelling = true;
            bool input = rig.InputEnabled;
            rig.InputEnabled = false;
            yield return story.BeforeMarket();
            if (session.Day.Phase != DayPhase.BeforeOpening || !map.IsOpen)
            {
                travelling = false;
                rig.InputEnabled = input;
                yield break;
            }
            if (!viaStreet || street == null)
            {
                map.Close();
                market.Open();
                travelling = false;
                rig.InputEnabled = input;
                yield break;
            }
            yield return new WaitForSeconds(0.45f);   // (its line read: 过桥去买菜……)
            var (cover, group) = PaperDip();
            StartCoroutine(map.ZoomInto(id, 1.3f));
            yield return new WaitForSeconds(0.75f);
            yield return FadeTo(group, 1f, 0.5f);      // the painting gives way to paper as the view goes in
            map.Close();
            yield return EnterStreet(false);           // (the hall's HUD and camera off, the street's music)
            yield return null;
            yield return new WaitForSeconds(0.1f);
            yield return FadeTo(group, 0f, 0.6f);      // the street comes up out of the paper
            Destroy(cover.gameObject);
            travelling = false;
        }

        /// <summary>A sheet of paper over the whole screen (under the loading pictures and the demo's pointer), clear to start.</summary>
        (Canvas, CanvasGroup) PaperDip()
        {
            var canvas = UIKit.Canvas("PaperDip", 940);
            var group = canvas.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.blocksRaycasts = true;   // (no taps meanwhile)
            UIKit.Img(canvas.transform, "Paper", null, UIKit.Hex("#efe4cc"), Vector2.zero, Vector2.one, raycast: true);
            return (canvas, group);
        }

        IEnumerator EnterStreet(bool loading)
        {
            rig.InputEnabled = false;
            void Go()
            {
                hud.gameObject.SetActive(false);
                rig.Cam.enabled = false;           // the street has its own camera
                street.Open();
                Sound.Music("theme");
            }
            if (loading) yield return LoadingScreen.Play("loading_map", Loc.T("集市"), Go, 1.6f, 0.6f);
            else Go();
        }

        void OnStreetClosed()
        {
            Sound.Music("kitchen");
            rig.Cam.enabled = true;
            hud.gameObject.SetActive(true);
            rig.InputEnabled = true;
        }

        /// <summary>-streetshots: the market street walked: in over the bridge, to each of the three shops (their keepers
        /// speaking under the eaves), one's page opened there, on to the gate; the townsfolk about, measured.</summary>
        /// <summary>
        /// -streetvideo (with -record, Unity/Tools/record_video.py): the market street for a short video: in over the bridge
        /// and up the street past the shops and stalls, the townsfolk coming and going round one; then a while stood in the
        /// street between the shops, watching them; then it quits. On the game's clock throughout (the recording steps it).
        /// </summary>
        IEnumerator StreetVideo()
        {
            yield return new WaitForSeconds(1.0f);
            if (street == null) { Application.Quit(); yield break; }
            yield return EnterStreet(false);
            yield return new WaitForSeconds(2.5f);
            foreach (var b in new[] { new UnityEngine.Vector2(6.0f, -12.7f), new UnityEngine.Vector2(2.8f, -11.0f),
                                      new UnityEngine.Vector2(2.6f, 0.8f), new UnityEngine.Vector2(2.8f, 7.6f) })
            {
                street.WalkTo(b);
                yield return null;
                float until = Time.time + 30f;
                while (!street.Arrived && Time.time < until) yield return null;
            }
            yield return new WaitForSeconds(12f);
            Application.Quit();
        }

        /// <summary>
        /// -haggledemo (with -record, Unity/Tools/record_video.py): a haggle for a video, paced to be watched: over the bridge
        /// to the 菜铺; 讲价; an offer far too low, the die thrown on its tray (a 5: 时估价); that card; his retort and the
        /// 漏洞 it leaves; the cards that answer it, one by one, until his price is down to the offer; the deal; the goods.
        /// Then it quits. On the game's clock throughout.
        /// </summary>
        IEnumerator HaggleVideo()
        {
            yield return new WaitForSeconds(1.0f);
            if (street == null) { Application.Quit(); yield break; }
            yield return EnterStreet(false);
            yield return new WaitForSeconds(1.5f);
            foreach (var b in new[] { new UnityEngine.Vector2(6.0f, -12.7f), street.SpotOf("Greengrocer") })
            {
                street.WalkTo(b);
                yield return null;
                float until = Time.time + 30f;
                while (!street.Arrived && Time.time < until) yield return null;
            }
            yield return new WaitForSeconds(1.8f);
            var hs = street.Haggling;
            IEnumerator Settle(float after)
            {
                float until = Time.time + 20f;
                yield return null;
                while (hs.Busy && Time.time < until) yield return null;
                yield return new WaitForSeconds(after);
            }
            street.DemoHaggle();
            yield return new WaitForSeconds(2.6f);
            hs.Duel.ForceDie = true;
            hs.Duel.ForceRoll = 5;
            hs.DemoOffer(80);
            yield return Settle(1.6f);
            hs.DemoAngryNext();   // the seller's first retort the angry one, 爱买不买！: it stings, "哼！" and the crowd jeers (the
                                  // NYU edit, 2026-12-01, wants the whole argument: offended, inspiration, 哼, 一针见血, the deal)
            for (int k = 0; k < 10 && !hs.Duel.Over && hs.DemoSayBest(); k++) yield return Settle(1.3f);
            float wait = Time.time + 10f;
            while (!hs.ShowingResult && Time.time < wait) yield return null;
            yield return new WaitForSeconds(3.0f);
            hs.DemoFinish(true);
            yield return new WaitForSeconds(2.5f);
            Application.Quit();
        }

        /// <summary>
        /// -loadingvideo (with -record, Unity/Tools/record_video.py; 2026-12-01, for the NYU edit, the user: "我的原画出现的都要走
        /// loading screen"): the start screen five seconds untouched, 进入游戏, then the game's own loading pictures in turn, as
        /// in play but each held 3.2 s so that its tip can be read (LoadingScreen.MinSeconds): the market's into the street,
        /// the stove's into the kitchen, the scroll map's; a moment of each place after its picture, then back. Then it quits.
        /// Each step is logged ([loadingvideo], game time) for the edit's in and out points.
        /// </summary>
        IEnumerator LoadingVideo()
        {
            SaveGame.Disabled = true;   // (nothing saved over the player's game)
            void Mark(string what) => Debug.Log($"[loadingvideo] {what} at {Time.time:0.00}");
            Mark("start screen");
            yield return new WaitForSeconds(5.0f);
            Mark("enter pressed");
            if (startBtn) startBtn.onClick.Invoke();
            yield return new WaitForSeconds(2.0f);
            LoadingScreen.MinSeconds = 3.2f;
            Mark("market loading");
            if (street != null)
            {
                yield return EnterStreet(true);
                Mark("street shown");
                yield return new WaitForSeconds(2.5f);
                street.Close();
            }
            else yield return LoadingScreen.Play("loading_map", Loc.T("集市"), null, 1.6f, 0.6f);
            yield return new WaitForSeconds(1.5f);
            Mark("stove loading");
            yield return OpenCooking();
            Mark("kitchen shown");
            yield return new WaitForSeconds(2.5f);
            cooking.Close();
            yield return new WaitForSeconds(1.5f);
            Mark("map loading");
            yield return OpenMap();
            Mark("map shown");
            yield return new WaitForSeconds(2.5f);
            map.Close();
            yield return new WaitForSeconds(1.0f);
            Mark("end");
            Application.Quit();
        }

        /// <summary>
        /// -travelshots dir (2026-12-03): 采购 as one plays it now, a picture at each step: the loading picture, the scroll
        /// map opened to buy (the market glowing, the line along the bottom), ＋, the market tapped (its line), the view going
        /// in on it, the paper, the street coming up, the street; then the map from the HUD's 地图 (not to buy) for comparison.
        /// Every picture goes through the text check (TextAudit). Then it quits.
        /// </summary>
        IEnumerator TravelShots(string dir)
        {
            Directory.CreateDirectory(dir);
            SaveGame.Disabled = true;
            int n = 0;
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                TextAudit.Capture(Path.Combine(dir, $"{n++:00}_{name}.png"));
            }
            yield return new WaitForSeconds(1.5f);
            StartCoroutine(OpenMarket());
            yield return new WaitForSeconds(1.0f);
            yield return Shot("loading");
            while (LoadingScreen.Showing) yield return null;
            yield return new WaitForSeconds(0.6f);
            yield return Shot("map_to_buy");
            map.DemoBarButton("ZoomIn").GetComponent<Button>().onClick.Invoke();
            yield return new WaitForSeconds(0.6f);
            yield return Shot("map_zoomed");
            map.Go("market");
            yield return null;
            yield return Shot("market_tapped");
            foreach (float at in new[] { 0.6f, 0.4f, 0.3f, 0.3f, 0.3f, 0.3f })
            {
                yield return new WaitForSeconds(at);
                yield return Shot("going");
            }
            while (travelling) yield return null;
            yield return new WaitForSeconds(0.5f);
            yield return Shot("street");
            street.Close();
            yield return new WaitForSeconds(0.8f);
            StartCoroutine(OpenMap());
            while (!map.IsOpen || LoadingScreen.Showing) yield return null;
            yield return new WaitForSeconds(0.6f);
            yield return Shot("map_from_hud");
            map.DemoTap("market");
            yield return new WaitForSeconds(0.3f);
            yield return Shot("map_from_hud_market_line");
            map.Close();
            yield return new WaitForSeconds(0.3f);
            Application.Quit();
        }

        /// <summary>
        /// -eatclose (with -stage 2 -own 3, and -record for a video; 2026-12-01, for the NYU edit): three workers at a table,
        /// their dishes cooked by 自动做菜 and carried out; the camera closing in on them as they eat (the nod), held until
        /// they pay; then it quits. Logged ([eatclose], game time). With -eatposes <dir>: eight stills of the close-up,
        /// 0.2 s apart (the eating motion), then it quits; -eatsize the close-up's size (0.72, as the demo's).
        /// </summary>
        IEnumerator EatCloseVideo(string posesDir, string sizeArg)
        {
            SaveGame.Disabled = true;
            void Mark(string what) => Debug.Log($"[eatclose] {what} at {Time.time:0.00}");
            var menu = session.OpenRecipes().ToList();
            DemoRestock(20);
            session.Book.Counting = true;
            foreach (var r in menu)
                for (int k = 0; k < CookRules.AutoCookThreshold(r.Difficulty); k++)
                    session.Book.RecordHandCooked(r, CookRules.AutoQuality(r.Difficulty));
            StartCoroutine(CarryOut());
            rig.InputEnabled = false;
            yield return new WaitForSeconds(1.0f);
            OnDayButton();
            session.Service.EndArrivals();                    // (only this table: nobody walking through the shot)
            yield return new WaitForSeconds(0.5f);
            var simple = menu.Where(r => r.Difficulty == 1).Select(r => r.Id).ToList();
            if (simple.Count == 0) simple = menu.Select(r => r.Id).ToList();
            var medium = menu.FirstOrDefault(r => r.Difficulty == 2);
            DemoParty(simple[0], simple[1 % simple.Count], medium?.Id ?? simple[2 % simple.Count]);   // three workers; one
                                                              // medium dish: a 15 s meal, time for a long close-up
            Mark("party in");
            Party eating = null;
            float until = Time.time + 120f;
            while (eating == null && Time.time < until)
            {
                eating = session.Service.Parties.FirstOrDefault(p => p.State == PartyState.Dining);
                yield return null;
            }
            if (eating == null) { Mark("nobody ate"); Application.Quit(); yield break; }
            Mark($"table {eating.Table + 1} eating");
            rig.minSize = 0.5f;
            float size = float.TryParse(sizeArg, System.Globalization.NumberStyles.Float,
                                        System.Globalization.CultureInfo.InvariantCulture, out float es) ? es : 0.72f;   // (as the demo's)
            yield return Glide(TableTop(FindDeep(level, $"D_Table_{eating.Table + 1}")), size, 2.2f);
            Mark("close");
            if (posesDir != null)
            {
                Directory.CreateDirectory(posesDir);
                for (int s = 0; s < 8; s++)                     // (a cycle and a bit: the hand up, the nod, down)
                {
                    yield return new WaitForSeconds(0.2f);
                    yield return new WaitForEndOfFrame();
                    TextAudit.Capture(Path.Combine(posesDir, $"eat_{s}.png"));
                }
                Application.Quit();
                yield break;
            }
            while (eating.State == PartyState.Dining) yield return null;
            Mark("paid");
            yield return new WaitForSeconds(3.0f);
            Mark("end");
            Application.Quit();
        }

        IEnumerator StreetShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                TextAudit.Capture(Path.Combine(dir, name + ".png"));
                yield return new WaitForSecondsRealtime(0.3f);
            }
            IEnumerator WalkTo(UnityEngine.Vector2 b)
            {
                street.WalkTo(b);
                float until = Time.realtimeSinceStartup + 25f;
                yield return null;
                while (!street.Arrived && Time.realtimeSinceStartup < until) yield return null;
                yield return new WaitForSecondsRealtime(0.8f);
            }
            yield return new WaitForSecondsRealtime(1.2f);
            if (street == null) { Application.Quit(); yield break; }
            yield return EnterStreet(false);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Shot("street_1_bridge");
            // the crowd: 30 seconds of it measured (walking, standing, pairs closer than 0.45 m), and a spot by the butcher's
            // seen four times, three seconds apart
            yield return WalkTo(new UnityEngine.Vector2(2.6f, -1.0f));
            int worst = 0, biggest = 0, threes = 0;
            float longest = 0f;
            for (int k = 0; k < 60; k++)
            {
                var (walking, standing, close, nearest, group, overlap, who) = street.CrowdStats();
                worst = Mathf.Max(worst, close);
                biggest = Mathf.Max(biggest, group);
                longest = Mathf.Max(longest, overlap);
                if (group >= 3) threes++;
                Debug.Log($"[crowd] t={k * 0.5f:0.0} walking={walking} standing={standing} close={close} nearest={nearest:0.00} group={group} overlap={overlap:0.0}s {who}");
                if (k % 6 == 0 && k <= 18) yield return Shot($"street_crowd_{k / 6 + 1}");
                yield return new WaitForSecondsRealtime(0.5f);
            }
            Debug.Log($"[crowd] worst close pairs: {worst}; biggest group on screen: {biggest}; samples with 3 or more together: {threes} of 60; longest two overlapping: {longest:0.0}s");
            yield return WalkTo(new UnityEngine.Vector2(6.0f, -12.7f));
            yield return Shot("street_2_over_the_bridge");
            // 讲价 at the 菜铺, an argument on a plane of its own: the prices to name (three bubbles by one's head), one far too
            // low (inspiration by luck, made sure of here: 时估价), the 话术 to say, one said (his figure shakes), his retort (one's own shakes)
            // and the 漏洞 it leaves, what answers it, until his price is down to the offer: a deal; the page with it
            yield return WalkTo(street.SpotOf("Greengrocer"));
            yield return Shot("street_3_greengrocer");
            var hs = street.Haggling;
            IEnumerator Idle()
            {
                float until = Time.realtimeSinceStartup + 20f;
                yield return null;
                while (hs.Busy && Time.realtimeSinceStartup < until) yield return null;
                yield return new WaitForSecondsRealtime(0.45f);
            }
            IEnumerator Until(System.Func<bool> ok, float most)
            {
                float until = Time.realtimeSinceStartup + most;
                while (!ok() && Time.realtimeSinceStartup < until) yield return null;
            }
            street.DemoHaggle();
            yield return new WaitForSecondsRealtime(1.8f);
            yield return Shot("street_3a_argument");
            hs.Duel.ForceDie = true;
            hs.Duel.ForceRoll = 5;
            hs.DemoOffer(80);
            yield return Until(() => hs.Busy, 3f);
            yield return new WaitForSecondsRealtime(3.15f);
            yield return Shot("street_3b_inspired");
            yield return Idle();
            yield return Shot("street_3c_bonus");
            hs.DemoAngryNext();   // (her retort a hard one, so that its shout and the shake on one's own figure are seen)
            if (hs.DemoSayBest())
            {
                yield return Until(() => hs.Hitting, 6f);
                yield return new WaitForSecondsRealtime(0.08f);
                yield return Shot("street_3d_hit");
                yield return Until(() => !hs.Hitting, 3f);
                yield return Until(() => hs.Hitting || !hs.Busy, 6f);
                if (hs.Hitting)
                {
                    yield return new WaitForSecondsRealtime(0.3f);   // (past the flash)
                    yield return Shot("street_3e_stung");
                }
                yield return Idle();
                hs.DemoGapCard();     // (a card in hand that answers the 漏洞 she left: its gold outline seen)
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot("street_3f_opening");
            }
            for (int k = 0; k < 10 && !hs.Duel.Over && hs.DemoSayBest(); k++) yield return Idle();
            yield return Until(() => hs.ShowingResult, 10f);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("street_3g_deal");
            Debug.Log($"[haggle] 菜铺: {hs.Duel.Result} at {hs.Duel.Price} in round {hs.Duel.Round}, 耐心 {hs.Duel.Patience}");
            hs.DemoFinish(true);
            yield return new WaitForSecondsRealtime(0.9f);
            yield return Shot("street_3h_page_deal");
            market.Close();
            // at the 肉铺 (a tough one): a fair offer, a word or two, then his price taken
            yield return WalkTo(street.SpotOf("Butcher"));
            street.DemoHaggle();
            yield return new WaitForSecondsRealtime(1.8f);
            hs.DemoOffer(90);
            yield return Idle();
            if (!hs.Duel.Over && hs.DemoSayBest()) yield return Idle();
            yield return Shot("street_4a_butcher");
            if (!hs.Duel.Over) hs.DemoTake();
            yield return Until(() => hs.ShowingResult, 10f);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot("street_4b_took");
            Debug.Log($"[haggle] 肉铺: {hs.Duel.Result} at {hs.Duel.Price} in round {hs.Duel.Round}, 耐心 {hs.Duel.Patience}");
            hs.DemoFinish(false);
            yield return new WaitForSecondsRealtime(0.8f);
            yield return Shot("street_4c_after");
            // at the 调料铺: the little girl who keeps it (her 立绘), a word or two
            yield return WalkTo(street.SpotOf("Seasoning"));
            street.DemoHaggle();
            yield return new WaitForSecondsRealtime(1.8f);
            yield return Shot("street_5a_girl");
            hs.DemoOffer(90);
            yield return Idle();
            if (!hs.Duel.Over && hs.DemoSayBest())
            {
                yield return Until(() => hs.Hitting, 6f);
                yield return new WaitForSecondsRealtime(0.1f);
                yield return Shot("street_5b_girl_hit");
                yield return Idle();
            }
            hs.Leave();
            yield return new WaitForSecondsRealtime(0.8f);
            yield return WalkTo(new UnityEngine.Vector2(3.0f, 26.0f));
            yield return Shot("street_6_gate");
            Application.Quit();
        }

        /// <summary>
        /// -bubbleshots dir: every bubble of the argument looked at (the user, 2026-12-01: "全部泡泡看有没有bug"). At each of
        /// the three keepers (菜铺's old lady and 调料铺's girl: her wording; 肉铺's butcher: his): the prices to name; an
        /// offer; then every 话术 there is (the deck's six and the die's six), three bubbles at a time, the first answering
        /// his 漏洞 (its gold glow and ×2), the die's with their 灵感 tag; then the three ways it ends (成交 at the 菜铺, his
        /// price taken at the 肉铺, 说不过他 at the 调料铺). Each shot through TextAudit: every word inside its bubble.
        /// </summary>
        IEnumerator BubbleShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                TextAudit.Capture(Path.Combine(dir, name + ".png"));
                yield return new WaitForSecondsRealtime(0.3f);
            }
            IEnumerator WalkTo(UnityEngine.Vector2 b)
            {
                street.WalkTo(b);
                float until = Time.realtimeSinceStartup + 25f;
                yield return null;
                while (!street.Arrived && Time.realtimeSinceStartup < until) yield return null;
                yield return new WaitForSecondsRealtime(0.6f);
            }
            yield return new WaitForSecondsRealtime(1.2f);
            if (street == null) { Application.Quit(); yield break; }
            yield return EnterStreet(false);
            yield return new WaitForSecondsRealtime(1.5f);
            var hs = street.Haggling;
            IEnumerator Idle()
            {
                float until = Time.realtimeSinceStartup + 20f;
                yield return null;
                while (hs.Busy && Time.realtimeSinceStartup < until) yield return null;
                yield return new WaitForSecondsRealtime(0.45f);
            }
            IEnumerator Until(System.Func<bool> ok, float most)
            {
                float until = Time.realtimeSinceStartup + most;
                while (!ok() && Time.realtimeSinceStartup < until) yield return null;
            }
            var cards = HaggleDuel.Basic.GroupBy(c => c.Name).Select(g => g.First())
                                  .Concat(HaggleDuel.DieCards.Where(c => c != null)).ToList();
            foreach (var (shop, tag) in new[] { ("Greengrocer", "a_greengrocer"), ("Butcher", "b_butcher"), ("Seasoning", "c_girl") })
            {
                yield return WalkTo(street.SpotOf(shop));
                street.DemoHaggle();
                yield return new WaitForSecondsRealtime(1.8f);
                yield return Shot($"{tag}_0_prices");
                hs.DemoOffer(90);
                yield return Until(() => hs.Busy, 3f);
                yield return Idle();
                for (int k = 0; k * 3 < cards.Count; k++)
                {
                    var set = cards.Skip(k * 3).Take(3).ToList();
                    hs.DemoShowHand(set, set[0].Kind);
                    yield return new WaitForSecondsRealtime(0.7f);   // (popped up, one after another)
                    yield return Shot($"{tag}_{k + 1}_cards");
                }
                if (shop == "Butcher") hs.DemoTake();
                else if (shop == "Seasoning")
                {   // out of 耐心: one pays his price (说不过他): one weak word in hand, his angry answer, one 耐心 left
                    hs.DemoShowHand(new[] { HaggleDuel.Basic.First(c => c.Name == "夸他好货") }, null);
                    yield return new WaitForSecondsRealtime(0.5f);
                    hs.Duel.Patience = 1;
                    hs.DemoAngryNext();
                    hs.DemoSayBest();
                }
                else
                    for (int k = 0; k < 12 && !hs.Duel.Over && hs.DemoSayBest(); k++) yield return Idle();
                yield return Until(() => hs.ShowingResult, 12f);
                yield return new WaitForSecondsRealtime(0.5f);
                yield return Shot($"{tag}_9_end_{hs.Duel.Result}");
                Debug.Log($"[bubbles] {shop}: {hs.Duel.Result} at {hs.Duel.Price}");
                hs.DemoFinish(false);
                yield return new WaitForSecondsRealtime(0.8f);
            }
            // 回血: the harshest offer, under the 菜贩's bottom (78); his 底线 worn out there, he digs in and gets some of it
            // back, and worn out again he sells at it (the user, 2026-12-01, after a playtest: "我把他血条都砍完了他还不卖")
            yield return WalkTo(street.SpotOf("Greengrocer"));
            street.DemoHaggle();
            yield return new WaitForSecondsRealtime(1.8f);
            hs.DemoOffer(70);
            yield return Until(() => hs.Busy, 3f);
            yield return Idle();
            hs.Duel.Resolve = 2;                                   // (worn nearly out already)
            hs.DemoShowHand(new[] { HaggleDuel.Basic.First(c => c.Name == "转身要走") }, null);
            yield return new WaitForSecondsRealtime(0.6f);
            hs.DemoSayBest();
            yield return Until(() => hs.Duel.DugIn && hs.Duel.Healed == 0, 8f);   // (DigIn showing it)
            yield return new WaitForSecondsRealtime(0.55f);
            yield return Shot("d_greengrocer_1_digs_in");
            yield return Idle();
            yield return Shot("d_greengrocer_2_after");
            for (int k = 0; k < 12 && !hs.Duel.Over; k++)
            {
                hs.Duel.Patience = HaggleDuel.PatienceFull;        // (the 耐心 kept up: it's the 底线 this shows)
                if (!hs.DemoSayBest()) break;
                yield return Idle();
            }
            yield return Until(() => hs.ShowingResult, 12f);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot($"d_greengrocer_9_end_{hs.Duel.Result}");
            Debug.Log($"[bubbles] dig-in: {hs.Duel.Result} at {hs.Duel.Price}, dug in {hs.Duel.DugIn}");
            hs.DemoFinish(false);
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        /// <summary>
        /// -curtainshots dir: the curtains watched for flicker, frame by frame (the user, 2026-12-01: "餐厅的窗帘还是在高频闪动
        /// 那个表面，尤其是廊道附近那些窗帘"). The one nearest where the 小二 waits (the corridor door), close, forty frames
        /// running in each of: as it is (the 小二 by it); a body standing half in it, held still; the body walking on
        /// through it; three seconds after it has gone. Then each of the others, a shot. The frames are dir/frames_*.
        /// </summary>
        IEnumerator CurtainShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Frames(string name, int count, System.Action<int> each = null)
            {
                var to = Path.Combine(dir, "frames_" + name);
                Directory.CreateDirectory(to);
                for (int k = 0; k < count; k++)
                {
                    each?.Invoke(k);
                    yield return new WaitForEndOfFrame();
                    var tex = ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(to, $"{k:000}.png"), tex.EncodeToPNG());
                    Destroy(tex);
                }
            }
            yield return new WaitForSecondsRealtime(2.0f);
            var sheets = guests.Curtains.Where(c => c && c.gameObject.activeInHierarchy).ToList();
            Debug.Log($"[curtains] {sheets.Count} sheets");
            if (sheets.Count == 0) { Application.Quit(); yield break; }
            var c0 = sheets.OrderBy(x => Vector3.Distance(x.transform.position, guests.Home)).First();
            Vector3 OnGround(Vector3 p)
            {
                var f = rig.Cam.transform.forward;
                return p + f * ((rig.groundHeight - p.y) / f.y);
            }
            rig.Frame(OnGround(c0.transform.position - Vector3.up * 0.35f), 0.9f);
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Frames("1_as_is", 40);
            var probe = new GameObject("Probe").AddComponent<CapsuleCollider>();
            probe.radius = 0.18f;
            probe.height = 1.3f;
            probe.center = new Vector3(0, 0.65f, 0);
            CurtainCloth.Extra.Add(probe);
            var fwd = c0.transform.forward;
            var basePos = c0.transform.position - Vector3.up * 1.0f;
            probe.transform.position = basePos - fwd * 0.12f;   // half in it, still
            yield return new WaitForSecondsRealtime(1.5f);
            yield return Frames("2_body_still", 40);
            yield return Frames("3_body_walking", 40, k => probe.transform.position = basePos + fwd * (-0.12f + 0.02f * k));
            CurtainCloth.Extra.Remove(probe);
            Destroy(probe.gameObject);
            yield return new WaitForSecondsRealtime(3.0f);
            yield return Frames("4_after", 40);
            Debug.Log($"[curtains] asleep after: {c0.Asleep}; asleep now: {sheets.Count(s => s.Asleep)} of {sheets.Count}");
            int n = 0;
            foreach (var s in sheets.Where(s => s != c0))
            {
                rig.Frame(OnGround(s.transform.position - Vector3.up * 0.35f), 0.9f);
                yield return new WaitForSecondsRealtime(0.5f);
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"other_{n++:00}.png"));
                yield return new WaitForSecondsRealtime(0.2f);
                if (n >= 8) break;
            }
            yield return new WaitForSecondsRealtime(0.5f);
            Application.Quit();
        }

        /// <summary>
        /// -crowdshots dir: the onlookers behind the argument in each of their looks, side by side for the user to choose
        /// (2026-12-01: "灰色小人剪影有些糊成一团，你看如果描边会不会好一些"): at each of the three keepers, as drawn, with an
        /// ink line, with a paper edge; then one point scored in the chosen look (they go up on their toes).
        /// </summary>
        IEnumerator CrowdShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
                yield return new WaitForSecondsRealtime(0.3f);
            }
            yield return new WaitForSecondsRealtime(1.2f);
            if (street == null) { Application.Quit(); yield break; }
            yield return EnterStreet(false);
            yield return new WaitForSecondsRealtime(1.5f);
            var hs = street.Haggling;
            foreach (var (shop, tag) in new[] { ("Greengrocer", "a_greengrocer"), ("Butcher", "b_butcher"), ("Seasoning", "c_girl") })
            {
                street.WalkTo(street.SpotOf(shop));
                float until = Time.realtimeSinceStartup + 25f;
                yield return null;
                while (!street.Arrived && Time.realtimeSinceStartup < until) yield return null;
                yield return new WaitForSecondsRealtime(0.6f);
                street.DemoHaggle();
                yield return new WaitForSecondsRealtime(2.0f);
                foreach (var look in new[] { "paper", "paper_d1", "paper_d2" })
                {
                    hs.DemoCrowdLook(look);
                    yield return new WaitForSecondsRealtime(0.25f);
                    yield return Shot($"{tag}_{look}");
                }
                hs.DemoCrowdLook("");
                hs.DemoFinish(false);
                yield return new WaitForSecondsRealtime(0.8f);
            }
            Application.Quit();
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
            var tab = UIKit.Window(page);
            var title = UIKit.Rect(page, "Title", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -104), new Vector2(0, -18));
            UIKit.Title(tab, title, Loc.T("添置桌椅"), 52);
            var summary = UIKit.Rect(page, "Summary", new Vector2(0, 1), new Vector2(1, 1), new Vector2(50, -164), new Vector2(-50, -104));
            panelSummary = UIKit.Label(summary, "", 32, UIKit.InkSoft);

            // the next thing for sale: what it is on the left; its price, the button and what stands in the way on the right
            var card = UIKit.Rect(page, "Offer", new Vector2(0, 1), new Vector2(1, 1), new Vector2(50, -424), new Vector2(-50, -184));
            UIKit.Panel(card, UIKit.Card, false);
            offerName = UIKit.Label(UIKit.Rect(card, "Name", new Vector2(0, 0.62f), new Vector2(0.64f, 1), new Vector2(24, 0), new Vector2(0, -8)),
                                    "", 44, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(24);
            offerName.gameObject.AddComponent<OneLine>().Least = 0.6f;   // (the English names are long: one line, smaller)
            offerDetail = UIKit.Label(UIKit.Rect(card, "Detail", new Vector2(0, 0), new Vector2(0.64f, 0.62f), new Vector2(24, 14), new Vector2(0, 0)),
                                      "", 30, UIKit.InkSoft, TextAnchor.UpperLeft).Fit(18);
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
                UIKit.Label(label, Loc.T(rows[r].Item1), 34, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(16)
                    .gameObject.AddComponent<OneLine>().Least = 0.5f;   // ("Downstairs" whole, not broken in two)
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
            Sound.Play("page");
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
                // what the menu can't make yet: on day one (and whenever nothing at all can be made) the doors stay shut until
                // it is bought, else a word on it (the user, 2026-12-01: "我菜都没买完，你要提醒我缺什么让我去买，说我现在这样开不了店")
                var shortOf = session.ShortDishes();
                if (shortOf.Count > 0)
                {
                    string what = ShortList(shortOf);
                    if (day.Day == 1 || shortOf.Count == session.OpenRecipes().Count())
                    {
                        NoticeFor(Loc.F("这样开不了店：{0}。先点「采购」买齐。", what), 6f);
                        return;
                    }
                    NoticeFor(Loc.F("有的菜做不了：{0}。客人只会点做得出的菜。", what), 5f);
                }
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

        /// <summary>A notice up longer than the usual three seconds (a list to read).</summary>
        void NoticeFor(string msg, float seconds)
        {
            Notice(null, msg);
            noticeUntil = Time.time + seconds;
        }

        /// <summary>"菜面缺葱、猪肉；馄饨缺姜": the dishes the storeroom can't make, each with what it lacks.</summary>
        string ShortList(List<(Recipe dish, List<string> missing)> shortOf) =>
            string.Join(Loc.T("；"), shortOf.Select(x => Loc.F("{0}缺{1}", x.dish.Name, string.Join(Loc.T("、"), x.missing.Select(session.Data.IngredientName)))));

        void Notice(Party party, string msg)
        {
            if (msg == Loc.T("没有空桌，走了") && session.CanBuyNow) msg += Loc.T("（点「添置」加桌）");
            noticeText.text = msg;
            noticeText.transform.parent.gameObject.SetActive(true);
            noticeUntil = Time.time + 3f;
        }

        // what the shop sounds like: the coins whenever money changes hands (bought, paid, the day's takings), and from
        // the kitchen 滋啦 as a wok starts a dish and the 锅铲 as one comes out (up close in the cooking screen, from the
        // hall softer, not at all from the street)
        int cashWas = int.MinValue;
        StoveState[] stoveWas;

        void Listen(long now)
        {
            if (cashWas != int.MinValue && session.Cash != cashWas && gameEntered) Sound.Play("coins");
            cashWas = session.Cash;
            var stoves = session.Stoves;
            bool first = stoveWas == null || stoveWas.Length != stoves.Count;
            if (first) stoveWas = new StoveState[stoves.Count];
            bool heard = !(street && street.IsOpen) && !LoadingScreen.Showing && startCanvas == null;
            float near = cooking.IsOpen ? 1f : 0.35f;
            for (int k = 0; k < stoves.Count; k++)
            {
                var st = stoves[k].State(now);
                var was = stoveWas[k];
                stoveWas[k] = st;
                if (first || !heard) continue;
                if (was == StoveState.Idle && st == StoveState.Cooking) Sound.Play("sizzle", near);
                else if (was is StoveState.Cooking or StoveState.Burning && st == StoveState.Idle) Sound.Play("clink", near);
            }
        }

        /// <summary>The bill over the table that paid: 结账 N 文.</summary>
        void OnPaid(Party party)
        {
            guests.Flash(party.Table, Loc.F("结账 {0} 文", party.Bill / 100));
            Sound.Play("coins");
        }

        void Update()
        {
            if (session == null) return;
            HandleKeys();
            long now = GameSession.NowMs;
            var day = session.Day;
            session.Tick();
            session.TickKitchen();
            Listen(now);
            // 新手教程: all of day one, from the start screen gone (the market, the doors opened, the first dish), once; it
            // waits for the story's scenes in between
            if (tutorial && !tutorial.Active && story.On && day.Day == 1 && !session.Flags.Contains(Tutorial.DoneFlag)
                && startCanvas == null && !LoadingScreen.Showing)
                tutorial.Begin();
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
            if (!morning && street && street.IsOpen) street.Close();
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
                if (session.TierAt(session.Stage) != session.TierAt(session.StageBefore))
                    lines.Add(Loc.F("明天四口锅都换成{0}", CookRules.Name(session.TierAt(session.Stage))));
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
            if (cooking.IsOpen || openingCooking || building || LoadingScreen.Showing || session.Day.Phase == DayPhase.Settlement) return;
            var ray = rig.Cam.ScreenPointToRay(screen);
            if (Physics.Raycast(ray, out var hit, 500f) && station && hit.collider.GetComponentInParent<CookStation>() == station)
                StartCoroutine(OpenCooking());
            else if (floor.HitSale(screen))   // the table (or the 二楼) for sale, or its price tag
                OpenShopPanel();
        }

        // ------------------------------------------------------------------ the keyboard

        /// <summary>
        /// The keyboard (KeyInput; the table is KeyHelp, F1): each key to whatever is on top — the key table, the start
        /// screen (Space / Enter 进入游戏), a loading picture (it hurries itself), the story's lines, the lesson's step
        /// (Tutorial: only what it asks), the market street and its argument, the market page, the kitchen, a page over the
        /// hall (Esc, or its own key again, shuts it), the day's settlement (Space / Enter 下一天), else the hall's own keys.
        /// </summary>
        void HandleKeys()
        {
            if (KeyInput.Kb == null || demoPointer != null || session.Scripted) return;   // (a demo plays itself)
            if (KeyInput.Down(Key.F1)) { keyHelp.Toggle(); return; }
            if (keyHelp.IsOpen) { if (KeyInput.Back || KeyInput.Go) keyHelp.Close(); return; }
            if (startCanvas != null) { if (KeyInput.Go && startBtn) startBtn.onClick.Invoke(); return; }
            if (LoadingScreen.Showing || travelling) return;
            if (dialogue.Busy) { dialogue.Keys(); return; }
            if (tutorial && tutorial.Active && tutorial.Step is not ("wait" or "hold" or "")) { tutorial.Keys(); return; }
            if (street && street.IsOpen) { street.Keys(); return; }
            if (market.IsOpen) { if (KeyInput.Back) market.Close(); return; }
            if (cooking.IsOpen) { cooking.Keys(); return; }
            if (settlement.gameObject.activeSelf) { if (KeyInput.Go) NextDay(); return; }
            if (map.IsOpen)
            {   // (B, or Space / Enter when it was opened to buy: off to the market, as a tap on it)
                if (KeyInput.Back || KeyInput.Down(Key.M)) map.Close();
                else if ((KeyInput.Down(Key.B) || map.Travel && KeyInput.Go) && session.Day.Phase == DayPhase.BeforeOpening && !map.Touring) map.Go("market");
                return;
            }
            if (recipeBook.IsOpen) { if (KeyInput.Back || KeyInput.Down(Key.R)) recipeBook.Close(); return; }
            if (staffScreen.IsOpen) { if (KeyInput.Back || KeyInput.Down(Key.H)) staffScreen.Close(); return; }
            if (portal.IsOpen) { if (KeyInput.Back || KeyInput.Down(Key.P)) portal.Close(); return; }
            if (shopPanel && shopPanel.gameObject.activeSelf) { if (KeyInput.Back || KeyInput.Down(Key.F)) CloseShopPanel(); return; }
            if (building || openingCooking || !rig.InputEnabled) return;
            HallKeys();
        }

        /// <summary>The hall: W A S D or the arrows move the view, Q / E (or - / =) zoom, V the whole shop; K into the
        /// kitchen, O 开门营业 / 提前打烊, B 采购, M 地图, R 菜谱, H 伙计, F 添置, P 时空门 (each only while its button is up).</summary>
        void HallKeys()
        {
            var d = Vector2.zero;
            if (KeyInput.Held(Key.W) || KeyInput.Held(Key.UpArrow)) d.y += 1;
            if (KeyInput.Held(Key.S) || KeyInput.Held(Key.DownArrow)) d.y -= 1;
            if (KeyInput.Held(Key.D) || KeyInput.Held(Key.RightArrow)) d.x += 1;
            if (KeyInput.Held(Key.A) || KeyInput.Held(Key.LeftArrow)) d.x -= 1;
            var mid = new Vector2(Screen.width, Screen.height) / 2;
            if (d != Vector2.zero) rig.DemoPan(mid, mid - d.normalized * Screen.height * 0.8f * Time.unscaledDeltaTime);   // (as a drag the other way)
            float z = (KeyInput.Held(Key.E) || KeyInput.Held(Key.Equals) || KeyInput.Held(Key.NumpadPlus) ? 1 : 0)
                    - (KeyInput.Held(Key.Q) || KeyInput.Held(Key.Minus) || KeyInput.Held(Key.NumpadMinus) ? 1 : 0);
            if (z != 0) rig.DemoZoom(mid, Mathf.Pow(1.12f, -z * Time.unscaledDeltaTime * 8f));
            if (KeyInput.Down(Key.V) || KeyInput.Down(Key.Home)) rig.Frame(homeCenter, homeSize);
            if (KeyInput.Down(Key.K) && station && session.Day.Phase != DayPhase.Settlement) StartCoroutine(OpenCooking());
            else if (KeyInput.Down(Key.O) && dayButton.gameObject.activeInHierarchy && dayButton.interactable) OnDayButton();
            else if (KeyInput.Down(Key.B) && marketButton.gameObject.activeInHierarchy) StartCoroutine(OpenMarket());
            else if (KeyInput.Down(Key.M)) StartCoroutine(OpenMap());
            else if (KeyInput.Down(Key.R)) recipeBook.Open();
            else if (KeyInput.Down(Key.H)) staffScreen.Open();
            else if (KeyInput.Down(Key.F) && buyButton.gameObject.activeInHierarchy) OpenShopPanel();
            else if (KeyInput.Down(Key.P) && portalButton.gameObject.activeInHierarchy) portal.Open();
        }

        bool focusPause, pausedForFocus;
        int fpsBeforeFocus = -1;

        /// <summary>
        /// The game's window not in front, in play (the user, 2026-12-01: "我咋音乐没了": the player used to stop altogether,
        /// its music with it, whenever another window was in front, as when one went to type): it goes on running, so the music
        /// plays on, but the game's clock stands (no guest's patience runs out, no dish burns) and it draws 15 frames a second.
        /// Back in front, all as it was. (Not in the screenshot and demo runs: they run behind other windows on purpose.)
        /// </summary>
        void OnApplicationFocus(bool focus)
        {
            if (!focusPause || session == null) return;
            if (!focus)
            {
                if (!GameSession.Paused) { GameSession.Pause(); pausedForFocus = true; }
                fpsBeforeFocus = Application.targetFrameRate;
                Application.targetFrameRate = 15;
            }
            else
            {
                if (pausedForFocus && GameSession.Paused) GameSession.Resume();
                pausedForFocus = false;
                Application.targetFrameRate = fpsBeforeFocus;
            }
        }

        bool openingCooking;   // from the 案台's tap until the loading picture has gone off the cooking screen

        /// <summary>The 案台 tapped: the user's picture of the kitchen while the cooking screen opens under it.</summary>
        IEnumerator OpenCooking()
        {
            openingCooking = true;
            rig.InputEnabled = false;
            station.Flash();
            yield return new WaitForSeconds(0.18f);
            yield return LoadingScreen.Play("loading_stove", Loc.T("灶台"), () =>
            {
                hud.gameObject.SetActive(false);
                station.ShowTag(false);
                rig.Cam.enabled = false;           // the cooking screen has its own camera on the counter set
                cooking.Open();
            }, 1.8f, 0.6f);   // (time to read its tip; a tap ends it sooner)
            openingCooking = false;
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
        /// <summary>
        /// -curtainvideo (with -record, Unity/Tools/record_video.py): the curtains after their rewrite, for the user to see
        /// (2026-12-01: "出图出视频给我看看"): a business day at 二级 as -hallvideo stocks it, the camera held close on the
        /// curtain of the corridor door, where the 小二 waits and goes through with every dish; then on the way in from
        /// the street, new guests coming in. Then it quits.
        /// </summary>
        IEnumerator PlayCurtainVideo()
        {
            session.Flags.Add("portal_first_upgrade");
            var menu = session.OpenRecipes().ToList();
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
            rig.minSize = 0.5f;
            Vector3 OnGround(Vector3 p)
            {
                var f = rig.Cam.transform.forward;
                return p + f * ((rig.groundHeight - p.y) / f.y);
            }
            var sheets = guests.Curtains.Where(c => c && c.gameObject.activeInHierarchy).ToList();
            if (sheets.Count == 0) { Application.Quit(); yield break; }
            var corridor = sheets.OrderBy(x => Vector3.Distance(x.transform.position, guests.Home)).First();
            var queue = FindDeep(level, "Spot_Queue_1");
            var entrance = queue ? sheets.OrderBy(x => Vector3.Distance(x.transform.position, queue.position)).First() : corridor;
            rig.Frame(OnGround(corridor.transform.position - Vector3.up * 0.7f), 1.7f);
            yield return new WaitForSeconds(3.0f);                      // before opening: the 小二 by it
            OnDayButton();                                              // 开门营业
            session.Service.ArriveNow(GameSession.NowMs);
            yield return new WaitForSeconds(3.0f);
            session.Service.ArriveNow(GameSession.NowMs);
            yield return new WaitForSeconds(28.0f);                     // their dishes carried out through it
            yield return Glide(OnGround(entrance.transform.position - Vector3.up * 0.7f), 1.9f, 2.5f);
            session.Service.ArriveNow(GameSession.NowMs);               // new guests in under the door's curtain
            yield return new WaitForSeconds(13.0f);
            Application.Quit();
        }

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
            while (openingCooking) yield return null;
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
                while (openingCooking) yield return null;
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

        Canvas startCanvas;

        /// <summary>
        /// The start screen (the user's picture, 2026-11-29: the girl on the shop's step, the street going by): the game's
        /// name on a signboard under the eaves, 进入游戏 on the street below her, the other language at the top right. With
        /// a saved game, where it got to over 进入游戏 and 新的一局 beside it. (`demoSaved`: so for the screenshots.)
        /// </summary>
        void BuildStartScreen(bool demoSaved = false)
        {
            var canvas = startCanvas = UIKit.Canvas("StartScreen", 800);
            var root = (RectTransform)canvas.transform;
            var group = canvas.gameObject.AddComponent<CanvasGroup>();
            LoadingScreen.Cover(root, "start", 0.45f).raycastTarget = true;   // (the shop behind it takes no taps)
            rig.InputEnabled = false;

            // the name as art lettering, no frame (the user's ask, 2026-11-29): baked by Unity/Tools/title_art.py, Pacifico
            // for the English and ZCOOL KuaiLe for the Chinese; a signboard with the name in words if the picture is missing
            var art = Resources.Load<Sprite>(Loc.English ? "UI/Screens/title_en" : "UI/Screens/title_zh");
            if (art != null)
            {
                var lettering = UIKit.Img(root, "Title", art, Color.white, new Vector2(0.5f, 1), new Vector2(0.5f, 1), preserveAspect: true);
                float w = Loc.English ? 1100 : 720;
                lettering.rectTransform.sizeDelta = new Vector2(w, w * art.rect.height / art.rect.width);
                lettering.rectTransform.anchoredPosition = new Vector2(0, -160);
            }
            else
            {
                var sign = UIKit.Rect(root, "Sign", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
                sign.sizeDelta = new Vector2(900, 168);
                sign.anchoredPosition = new Vector2(0, -150);
                UIKit.Panel(sign, UIKit.Paper);
                if (sign.GetComponent<KitSkin>() is { } signSkin) signSkin.Grow = 1.6f;
                UIKit.Crown(sign, 0.9f);
                UIKit.Label(sign, Loc.T("汴河两岸"), Loc.English ? 70 : 84, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(36);
            }

            startButton = UIKit.Rect(root, "Enter", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            startButton.sizeDelta = new Vector2(480, 112);
            startButton.anchoredPosition = new Vector2(0, 100);
            startBtn = UIKit.Button(startButton, Loc.T("进入游戏"), 50, UIKit.HasKit ? UIKit.Fire : UIKit.Ink, UIKit.Paper, () =>
            {
                if (startCanvas != canvas) return;
                startCanvas = null;
                startButton = null;
                if (demoPointer == null) rig.InputEnabled = true;
                StartCoroutine(FadeAway(canvas, group));
                EnterGame();
            });
            if (startButton.GetComponent<KitSkin>() is { } startSkin) startSkin.Grow = 1.25f;

            // the other language: the game starts again in it
            var language = UIKit.Rect(root, "Language", new Vector2(1, 1), new Vector2(1, 1));
            language.pivot = new Vector2(1, 1);
            language.sizeDelta = new Vector2(190, 76);
            language.anchoredPosition = new Vector2(-40, -40);
            UIKit.Button(language, Loc.English ? "中文" : "English", 34, UIKit.Paper, UIKit.Ink, SwitchLanguage);

            // a saved game goes on with 进入游戏; 新的一局 throws it away and starts again from 第一关
            if ((!session.Scripted && SaveGame.Exists) || demoSaved)
            {
                var info = UIKit.Rect(root, "Saved", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
                info.sizeDelta = new Vector2(620, 66);
                info.anchoredPosition = new Vector2(0, 208);
                UIKit.Panel(info, UIKit.Paper);
                UIKit.Label(info, demoSaved ? Loc.F("接着上次：{0} · 第 {1} 天", Loc.English ? "Bianhe Kitchen" : "汴河小馆", 3)
                                            : Loc.F("接着上次：{0} · 第 {1} 天", session.ShopName, session.Day.Day), 30, UIKit.Ink).Fit(18);
                var fresh = UIKit.Rect(root, "NewGame", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
                fresh.sizeDelta = new Vector2(220, 76);
                fresh.anchoredPosition = new Vector2(390, 100);
                UIKit.Button(fresh, Loc.T("新的一局"), 30, UIKit.Card, UIKit.InkSoft, () =>
                {
                    if (demoSaved) return;
                    SaveGame.Delete();
                    UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
                });
            }
        }

        /// <summary>The start screen fading off the game it opens onto, then gone (and its picture let go).</summary>
        IEnumerator FadeAway(Canvas canvas, CanvasGroup group)
        {
            group.blocksRaycasts = false;
            for (float t = 0; t < 0.45f; t += Time.unscaledDeltaTime)
            {
                group.alpha = 1 - t / 0.45f;
                yield return null;
            }
            var pic = canvas.GetComponentInChildren<AspectRatioFitter>()?.GetComponent<Image>();
            var tex = pic != null && pic.sprite != null ? pic.sprite.texture : null;
            Destroy(canvas.gameObject);
            if (tex != null) Resources.UnloadAsset(tex);
        }

        /// <summary>地图: the user's picture of the river at sunset while the scroll's tiles load, then the map (on a place;
        /// `travel`: from 采购, to choose where to buy).</summary>
        IEnumerator OpenMap(string centre = "shop", bool travel = false)
        {
            if (building || travelling || map.IsOpen || LoadingScreen.Showing) yield break;
            bool input = rig.InputEnabled;
            rig.InputEnabled = false;
            yield return LoadingScreen.Play("loading_map", Loc.T("卷轴地图"), () => map.Open(centre, travel), 2.4f, 0.6f);   // (time to read its tip)
            rig.InputEnabled = input;
        }

        /// <summary>
        /// -stagedemo: 一级① and 一级② played as a player plays (the user's ask, 2026-11-26): the view only ever moves as the
        /// player moves it, a drag of the pointer across the shop or the wheel's zoom (a pinch on the phone), never a camera
        /// gliding by itself onto the guests. 进入游戏 on the start screen; 一级①'s first day: the market, 开门营业, a look at
        /// the way in as the guests come up and sit down, a drag over to the kitchen and the 案台 tapped, their orders
        /// cooked, back in the hall the 小二 followed out with the dishes, the shop looked round while they eat, the bill,
        /// the guests seen out, 提前打烊 and the settlement. Some days on (a card: DemoSkip), 一级②: the bigger shop, a second
        /// table bought off its sketch, two tables of guests, two woks, the settlement. Then it quits.
        ///
        /// -leveldemo (viaMap; the user, 2026-12-03: "主要就是增加一张桌子的那个关卡的程度，然后需要有买菜砍价和做饭，还有
        /// 客人来吃，都英文版本…点击进去，然后还可以看到张择端原画作为地图那个界面，然后从中选择地点进入桥对岸"): the same,
        /// with chapter cards, and the morning's buying as one plays it now: 采购, the scroll map (《清明上河图》), the market
        /// across the Rainbow Bridge tapped, over the wooden bridge into the market street, 讲价 with the 菜贩大娘 (the whole
        /// argument), her goods and the other stalls' bought on the page, back to the street and home (BuyAtMarket).
        /// Each part is logged ([leveldemo], game time) for the edit.
        /// </summary>
        IEnumerator PlayStageDemo(bool viaMap = false)
        {
            if (viaMap) SaveGame.Disabled = true;   // (nothing saved over the player's game)
            void Mark(string what) { if (viaMap) Debug.Log($"[leveldemo] {what} at {Time.time:0.00}"); }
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
                while (openingCooking) yield return null;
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
                for (float t = 0; t < (viaMap ? 1.6f : 20f) && guests.Leaving; t += Time.deltaTime) yield return null;   // (-leveldemo: not all the way out)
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
            // a tap on the street ahead (as far toward `to` as can be seen, clear of the words along the bottom), walked,
            // again until there
            IEnumerator StreetWalk(Vector2 to)
            {
                for (int leg = 0; leg < 4; leg++)
                {
                    var from = street.PlayerAt;
                    var aim = to;
                    for (float f = 1f; f > 0.15f; f -= 0.05f)
                    {
                        aim = Vector2.Lerp(from, to, f);
                        var s = street.ScreenOf(aim);
                        if (s.x > Screen.width * 0.08f && s.x < Screen.width * 0.92f && s.y > Screen.height * 0.3f && s.y < Screen.height * 0.85f) break;
                    }
                    var go = aim;
                    yield return pointer.ClickAt(street.ScreenOf(go), () => street.DemoWalk(go), 0.1f, 0.1f);
                    yield return null;
                    for (float t = 0; t < 20f && !street.Arrived; t += Time.deltaTime) yield return null;
                    if (Vector2.Distance(street.PlayerAt, to) < 0.7f) yield break;
                }
            }
            // the argument going on: until whoever spoke is done (and what it did is shown), then a moment to read it
            IEnumerator Argue(HaggleScreen hs, float read)
            {
                float until = Time.time + 20f;
                yield return null;
                while (hs.Busy && Time.time < until) yield return null;
                yield return Wait(read);
            }
            IEnumerator Tap(RectTransform rt, float settle = 0.15f, float linger = 0.12f) =>
                pointer.ClickAt(DemoPointer.Of(rt), () => rt.GetComponentInChildren<Button>().onClick.Invoke(), settle, linger);
            // (-leveldemo) the morning's buying as one plays it now: 采购; the scroll map, 《清明上河图》, the painting dragged
            // a little toward the market and ＋ on the Rainbow Bridge; the market at its far end tapped; into the painting and
            // out on the wooden bridge of the market street; over it and up to the 菜铺; 讲价: the whole argument; her goods
            // and the other stalls' bought on the page, the delivery inspected; back to the street and home to the shop
            IEnumerator BuyAtMarket()
            {
                Mark("market pressed");
                yield return Press(marketButton);
                for (float t = 0; t < 10f && !map.IsOpen; t += Time.deltaTime) yield return null;
                while (LoadingScreen.Showing) yield return null;
                Mark("map shown");
                yield return Wait(1.8f);                                          // the painting; where to buy, along the bottom
                var grab = At(0.55f, 0.55f);
                yield return pointer.MoveTo(grab, 0.5f);
                yield return pointer.Drag(grab + new Vector2(Screen.width * 0.135f, 0f), 1.2f, (a, b) => map.DemoDrag(b - a));
                yield return Wait(0.5f);
                Mark("zoom in");
                yield return Tap(map.DemoBarButton("ZoomIn"));
                yield return Wait(2.0f);                                          // the bridge, its crowd, the boats
                Mark("market tapped");
                yield return Tap(map.PinOf("market"), 0.2f, 0.1f);
                for (float t = 0; t < 10f && !(street && street.IsOpen); t += Time.deltaTime) yield return null;
                while (travelling) yield return null;
                Mark("street shown");
                yield return Wait(0.8f);
                yield return StreetWalk(new Vector2(6.0f, -12.7f));               // over the wooden bridge
                yield return StreetWalk(street.SpotOf("Greengrocer"));            // up to the 菜铺
                Mark("at the greengrocer");
                yield return Wait(2.0f);                                          // she greets
                var ask = street.DemoTalkButton(0);                               // 讲价
                if (ask != null) yield return Tap(ask, 0.2f, 0.2f);
                else street.DemoHaggle();
                var hs = street.Haggling;
                for (float t = 0; t < 5f && !hs.IsOpen; t += Time.deltaTime) yield return null;
                Mark("argument");
                yield return Wait(2.8f);                                          // her ask; the prices by one's head
                hs.Duel.ForceDie = true;                                          // (far under hers: 灵机一动, 时估价)
                hs.Duel.ForceRoll = 5;
                int offer = hs.DemoPriceBubble(80) != null ? 80 : hs.DemoLowestPrice();
                if (hs.DemoPriceBubble(offer) is { } ob) yield return Tap(ob);
                else hs.DemoOffer(offer);
                yield return Argue(hs, 1.6f);
                hs.DemoAngryNext();   // (her first retort the angry one: it stings, 哼！, the crowd jeers)
                for (int k = 0; k < 10 && !hs.Duel.Over; k++)
                {
                    var say = hs.DemoBestBubble();
                    if (say == null) break;
                    yield return Tap(say);
                    yield return Argue(hs, 1.3f);
                }
                for (float t = 0; t < 10f && !hs.ShowingResult; t += Time.deltaTime) yield return null;
                Mark("deal");
                yield return Wait(2.6f);                                          // the deal: her goods 20% off today
                yield return Tap(hs.DemoResultButton(true), 0.2f, 0.15f);         // 去看货
                for (float t = 0; t < 5f && !market.IsOpen; t += Time.deltaTime) yield return null;
                Mark("goods page");
                yield return Wait(1.2f);
                yield return Press(market.DemoControl("Premium", "greens"));
                yield return Wait(0.2f);
                yield return Press(market.DemoControl("Ten", "greens"), 0.04f, 0.06f);
                yield return Wait(0.35f);
                yield return Press(market.DemoControl("Stall_面米铺"));
                yield return Wait(0.35f);
                yield return Press(market.DemoControl("Ten", "flour"), 0.04f, 0.06f);
                yield return Wait(0.2f);
                yield return Press(market.DemoControl("Stall_调料"));
                yield return Wait(0.35f);
                foreach (var id in new[] { "salt", "oil", "ginger", "scallion" })
                    yield return Press(market.DemoControl("Ten", id), 0.04f, 0.06f);
                yield return Wait(0.15f);
                yield return Press(market.DemoControl("Stall_肉铺"));
                yield return Wait(0.35f);
                yield return Press(market.DemoControl("Ten", "pork"), 0.04f, 0.06f);
                yield return Wait(0.5f);
                yield return Press(market.DemoControl("Buy"));
                foreach (var lot in session.Pantry.Lots) lot.HiddenBad = 0;   // (no dish lost to a bad portion in the recording)
                Mark("delivery");
                yield return Wait(2.4f);
                yield return Press(market.DemoControl("Ok"));
                yield return Wait(0.3f);
                yield return Press(market.DemoControl("Back"));                  // 回到街上
                yield return Wait(1.6f);                                          // she: today's price stands
                Mark("home");
                yield return Press(street.DemoBackButton);                       // 回店里
                for (float t = 0; t < 5f && street.IsOpen; t += Time.deltaTime) yield return null;
                yield return Wait(0.8f);
            }

            // ---- 进入游戏; 一级①'s first day
            Mark("start screen");
            yield return Wait(viaMap ? 2.6f : 1.2f);
            if (startButton != null) yield return Press(startButton, 0.2f, viaMap ? 0.02f : 0.2f);
            if (!viaMap) yield return Wait(0.6f);
            if (viaMap)
            {   // the chapter: one table, one cook (the card coming up as the start screen fades: no glimpse of the shop between)
                yield return CardUp(Loc.T("第一天"), Loc.T("一级①：一张桌子，一个厨子。先去集市买菜，再开门做饭"));
                yield return Wait(1.8f);
                yield return CardDown();
            }
            Notice(Loc.T("先点「采购」去集市买菜"));

            // the morning's buying: a heap of flour, 砍价, the seasonings, 优质 vegetables, the meat, the delivery inspected
            yield return Wait(1.1f);
            if (viaMap) yield return BuyAtMarket();
            else yield return BuyOnPage();
            Mark("open shop");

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
            Mark("cook");
            yield return Cook();
            Mark("meal");
            yield return Meal(2.6f);
            yield return Press(homeButton);                                   // 全景
            yield return Wait(0.6f);
            Mark("settle");
            yield return Settle(3.0f);

            // ---- some days on: enough experience for 一级②, the bigger shop; a second table, two woks
            Mark("days later");
            yield return CardUp(Loc.T("几天后"), Loc.T("经验够了，升到一级②：换了大店面，可以添第二张桌，开两口锅"));
            DemoSkip(6, 66, 400, 1, 12);
            yield return Wait(1.6f);
            yield return CardDown();
            cooking.DemoNoStoveText = false;                                  // with several woks each one's card says what it is doing
            yield return Wait(1.0f);
            Mark("buy table");
            yield return BuyTable(2);
            Mark("open shop 2");
            yield return Open(new[] { "D01", "D02" }, new[] { "family", "D04", "D03" });
            Mark("cook 2");
            yield return Cook();
            Mark("meal 2");
            yield return Meal(2.4f);
            yield return Press(homeButton);
            yield return Wait(0.5f);
            Mark("settle 2");
            yield return Settle(3.4f);
            yield return Wait(0.8f);
            if (viaMap)
            {
                Mark("end card");
                yield return CardUp(Loc.T("汴河两岸"), Loc.T("一级：先一张桌子，再添一张"));
                yield return Wait(2.6f);
            }
            Mark("end");
            Application.Quit();

            // (-stagedemo) the morning's buying on the page itself, as it was first done (its old 砍价 row)
            IEnumerator BuyOnPage()
            {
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
            }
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
            // and what is heard, a frame's worth at a time in step with the pictures (AudioRenderer; the speakers are silent
            // meanwhile), as raw 32-bit float samples (audio.f32, its rate and channels in audio.txt) for record_video.py
            int channels = AudioSettings.speakerMode switch
            {
                AudioSpeakerMode.Mono => 1, AudioSpeakerMode.Quad => 4, AudioSpeakerMode.Surround => 5,
                AudioSpeakerMode.Mode5point1 => 6, AudioSpeakerMode.Mode7point1 => 8, _ => 2,
            };
            FileStream pcm = null;
            if (AudioRenderer.Start())
            {
                File.WriteAllText(Path.Combine(dir, "audio.txt"), $"{AudioSettings.outputSampleRate} {channels}");
                pcm = new FileStream(Path.Combine(dir, "audio.f32"), FileMode.Create, FileAccess.Write);
                Application.quitting += () => { pcm.Flush(); pcm.Dispose(); };
            }
            for (int n = 0; ; n++)
            {
                yield return end;
                var tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(dir, $"frame_{n:00000}.jpg"), tex.EncodeToJPG(92));
                Destroy(tex);
                if (pcm == null) continue;
                int count = AudioRenderer.GetSampleCountForCaptureFrame() * channels;
                if (count <= 0) continue;
                var buf = new NativeArray<float>(count, Allocator.Temp);
                AudioRenderer.Render(buf);
                var bytes = new byte[count * 4];
                System.Buffer.BlockCopy(buf.ToArray(), 0, bytes, 0, bytes.Length);
                buf.Dispose();
                pcm.Write(bytes, 0, bytes.Length);
                if (n % 30 == 0) pcm.Flush();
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
                    TextAudit.Capture(Path.Combine(dir, $"wok_{id}_{k}.png"));
                    yield return new WaitForSecondsRealtime(0.17f);
                }
                while (!cooking.NeedleInGold()) yield return null;
                cooking.DemoTakeOut();
                yield return new WaitForSecondsRealtime(1.0f);
                yield return new WaitForEndOfFrame();
                TextAudit.Capture(Path.Combine(dir, $"wok_{id}_done.png"));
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
                TextAudit.Capture(Path.Combine(dir, name + ".png"));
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
            // the widest view the camera allows: the shop and its shadow on the ground
            rig.Frame(homeCenter, rig.maxSize);
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Shot($"shop_{id}_wide");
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
                TextAudit.Capture(Path.Combine(dir, $"buy_{id}_{name}.png"));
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
                TextAudit.Capture(Path.Combine(dir, $"stove_{id}_{name}.png"));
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
                TextAudit.Capture(Path.Combine(dir, name + ".png"));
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
        /// -startshots dir: the user's start and loading pictures in the game (2026-11-29): the start screen, and as it is
        /// with a saved game; 进入游戏; the way into the scroll map half loaded and the map; the way to the stove half
        /// loaded and the cooking screen.
        /// </summary>
        IEnumerator StartShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                TextAudit.Capture(Path.Combine(dir, name + ".png"));
                yield return new WaitForSecondsRealtime(0.3f);
            }
            IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }

            yield return Wait(1.5f);
            yield return Shot("1_start");
            if (startCanvas) Destroy(startCanvas.gameObject);
            BuildStartScreen(demoSaved: true);
            yield return Wait(0.5f);
            yield return Shot("2_start_saved");
            startButton.GetComponent<Button>().onClick.Invoke();
            yield return Wait(0.2f);
            yield return Shot("3_start_fading");
            yield return Wait(1.0f);
            yield return Shot("4_entered");
            StartCoroutine(OpenMap());
            yield return Wait(0.8f);
            yield return Shot("5_loading_map");
            while (LoadingScreen.Showing) yield return null;
            yield return Wait(0.8f);
            yield return Shot("6_map");
            map.Close();
            yield return Wait(0.4f);
            StartCoroutine(OpenCooking());
            yield return Wait(0.85f);
            yield return Shot("7_loading_stove");
            while (openingCooking) yield return null;
            yield return Wait(0.8f);
            yield return Shot("8_stove");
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
                TextAudit.Capture(Path.Combine(dir, name + ".png"));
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
            if (map.SpotCount > 0)
            {   // the museum's tour: its first spot and its last
                map.SetTour(true);
                map.ShowSpot(0);
                yield return Wait(1.2f);
                yield return Shot("09_tour_first");
                map.ShowSpot(map.SpotCount - 1);
                yield return Wait(1.2f);
                yield return Shot("09_tour_last");
            }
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
        /// -tutorialshots dir: a new game played by itself up to day one's first order (the name, 第一关's opening, the
        /// market, the delivery, the doors opened, the three workers' order), then the cooking lesson (Tutorial) followed
        /// step by step as a player would, a picture at each step (and one with the needle in the gold). Saves nothing.
        /// </summary>
        IEnumerator TutorialShots(string dir)
        {
            Directory.CreateDirectory(dir);
            int n = 0;
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                TextAudit.Capture(Path.Combine(dir, $"{n++:000}_{name}.png"));
                yield return new WaitForSecondsRealtime(0.25f);
            }
            IEnumerator Wait(float s) { yield return new WaitForSecondsRealtime(s); }
            var pictured = new HashSet<string>();
            // whatever the story has queued, line by line (the shop's name given, the first option picked: 第一关's A)
            IEnumerator Talk(float upTo = 6f)
            {
                float until = Time.realtimeSinceStartup + upTo;
                while (Time.realtimeSinceStartup < until && !story.Busy) yield return null;
                int guard = 0;
                while (story.Busy && guard++ < 4000)
                {
                    if (!dialogue.Busy) { yield return null; continue; }
                    if (dialogue.Scene == "chef_name")
                    {   // (a name of the player's own: the story then says it where it said 厨师)
                        yield return Wait(0.3f);
                        yield return Shot("chef_name");
                        dialogue.DemoName(Loc.English ? "Lin" : "小林");
                        yield return Wait(0.2f);
                        continue;
                    }
                    if (dialogue.Speaking is "chef" or "system" && pictured.Add(dialogue.Speaking))
                    {   // (the first line of each with a picture of their own)
                        yield return Wait(0.5f);
                        yield return Shot("talk_" + dialogue.Speaking);
                    }
                    if (dialogue.Scene == "name")
                    {
                        yield return Wait(0.2f);
                        dialogue.DemoName(Loc.English ? "Bianhe Kitchen" : "汴河小馆");
                        yield return Wait(0.2f);
                        continue;
                    }
                    if (dialogue.Choosing)
                    {
                        var on = dialogue.Options.ToList();
                        dialogue.DemoPick(on.Contains("A") ? "A" : on.FirstOrDefault());
                        yield return Wait(0.3f);
                        continue;
                    }
                    dialogue.DemoNext();
                    yield return Wait(0.05f);
                }
            }

            yield return Wait(1.2f);
            yield return Talk();                                   // the name, 第一关's opening
            for (float t = 0; t < 5f && !tutorial.Active; t += Time.unscaledDeltaTime) yield return null;
            // the lesson from the morning, a step at a time: the market (the first day's food bought as the story run buys
            // it), the doors opened, the workers' scene and order, the first dish
            string last = null;
            bool bought = false;
            float deadline = Time.realtimeSinceStartup + 300f;
            while (tutorial.Active && Time.realtimeSinceStartup < deadline)
            {
                if (story.Busy) { yield return Talk(0f); continue; }
                string step = tutorial.Step;
                if (step == "wait" && !bought && (market.IsOpen || (street && street.IsOpen)))
                {
                    yield return Wait(0.8f);
                    yield return Shot("market_page");
                    market.Close();
                    if (street && street.IsOpen) street.Close();   // (-viastreet: bought in the street)
                    var need = session.OpenRecipes().SelectMany(r => r.Ingredients.Concat(r.Seasonings)).Where(kv => kv.Value > 0).Select(kv => kv.Key).Distinct();
                    if (session.BuyFood(need.Select(id => new OrderLine { Id = id, Grade = Grade.Normal, Qty = session.Data.Ingredients[id].IsMain ? 6 : 8 }).ToList()) == null)
                        session.StockForDemo();
                    bought = true;
                    continue;
                }
                bool up = step != "wait" && step != "hold" && step != "";
                if (up && step != last)
                {
                    yield return Wait(0.7f);
                    yield return Shot("tut_" + step.Replace(':', '_'));
                    last = step;
                    if (step == "takeout")
                    {
                        for (float t = 0; t < 8f && !cooking.NeedleInGold(); t += Time.unscaledDeltaTime) yield return null;
                        yield return Shot("tut_takeout_gold");
                    }
                }
                if (up) yield return tutorial.DemoAct(step);
                else yield return null;
            }
            yield return Wait(0.8f);
            yield return Shot("after_lesson");
            keyHelp.Open();                                        // (the key table, F1, for the manual)
            yield return Wait(0.5f);
            yield return Shot("key_help");
            keyHelp.Close();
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
                TextAudit.Capture(Path.Combine(dir, $"{n++:000}_{name}.png"));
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
                    if (sc == "chef_name")
                    {   // (the chef left as the story calls them)
                        yield return Wait(0.3f);
                        yield return Shot("chef_name");
                        dialogue.DemoName(Loc.English ? "Chef" : "厨师");
                        yield return Wait(0.2f);
                        continue;
                    }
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

        /// <summary>
        /// -physshots dir: a close look at the collision and the cloth (best at -stage 1_2): a party walking in up the steps,
        /// a frame every quarter second (their feet on the treads); then the curtains, close, three frames apart (heavy
        /// cloth hanging and swaying a little), and once more with a body pushed into the nearest one.
        /// </summary>
        IEnumerator PhysShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                TextAudit.Capture(Path.Combine(dir, name + ".png"));
                yield return null;
            }
            session.StockForDemo();
            yield return new WaitForSecondsRealtime(1.0f);
            rig.InputEnabled = false;
            var door = guests.DoorSpot;
            rig.Frame(door + Vector3.up * 0.4f, 1.5f);
            session.OpenShop();
            session.Service.ArriveNow(GameSession.NowMs);
            session.Service.CloseDoor();
            yield return new WaitForSecondsRealtime(0.5f);
            for (int k = 0; k < 20; k++)
            {
                yield return Shot($"steps_{k:00}");
                yield return new WaitForSecondsRealtime(0.25f);
            }
            var cloth = guests.Curtains.Where(c => c && c.gameObject.activeInHierarchy).ToList();
            Debug.Log($"[physshots] {cloth.Count} curtain sheets");
            if (cloth.Count > 0)
            {
                var c = cloth.OrderBy(x => Vector3.Distance(x.transform.position, guests.Home)).First();
                rig.Frame(c.transform.position - Vector3.up * 0.4f, 1.1f);
                for (int k = 0; k < 3; k++)
                {
                    yield return new WaitForSecondsRealtime(0.6f);
                    yield return Shot($"curtain_{k}");
                }
                // a body walked into it
                var probe = new GameObject("Probe").AddComponent<CapsuleCollider>();
                probe.radius = 0.18f;
                probe.height = 1.3f;
                probe.center = new Vector3(0, 0.65f, 0);
                var start = c.transform.position - c.transform.forward * 0.5f - Vector3.up * 1.0f;
                CurtainCloth.Extra.Add(probe);
                for (int k = 0; k < 10; k++)
                {
                    probe.transform.position = start + c.transform.forward * (0.1f * k);
                    yield return new WaitForSecondsRealtime(0.12f);
                }
                yield return Shot("curtain_pushed");
            }
            yield return new WaitForSecondsRealtime(0.3f);
            Application.Quit();
        }

        /// <summary>-museumshots dir: the scroll map's museum tour, each of its spots in turn (its frame, its card).</summary>
        IEnumerator MuseumShots(string dir)
        {
            Directory.CreateDirectory(dir);
            yield return new WaitForSecondsRealtime(1.0f);
            map.Open();
            yield return new WaitForSecondsRealtime(1.0f);
            map.SetTour(true);
            for (int k = 0; k < map.SpotCount; k++)
            {
                map.ShowSpot(k);
                yield return new WaitForSecondsRealtime(1.3f);
                yield return new WaitForEndOfFrame();
                TextAudit.Capture(Path.Combine(dir, $"tour_{k + 1}.png"));
                yield return null;
            }
            Debug.Log($"[museumshots] {map.SpotCount} spots");
            yield return new WaitForSecondsRealtime(0.3f);
            Application.Quit();
        }

        IEnumerator MarketShots(string dir)
        {
            Directory.CreateDirectory(dir);
            IEnumerator Shot(string name)
            {
                yield return new WaitForEndOfFrame();
                TextAudit.Capture(Path.Combine(dir, $"market_{name}.png"));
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
                TextAudit.Capture(Path.Combine(dir, $"auto_{id}_{name}.png"));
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
                TextAudit.Capture(Path.Combine(dir, name + ".png"));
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
            while (openingCooking) yield return null;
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
