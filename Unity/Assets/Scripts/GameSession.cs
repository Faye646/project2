using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using UnityEngine;

namespace BianHe
{
    /// <summary>A regular's visit the 熟客簿 owes (《剧情与对话》熟客回访): which one, who comes, and the business days it falls in.</summary>
    public class RegularVisit
    {
        public int Event, Size, FromDay, ToDay;
        public string Type;
        public bool Done;
    }

    /// <summary>How a 正店比拼 went: the four parts and the special customers' points, the total, the place among the four
    /// shops, and the emperor's dish.</summary>
    public class ContestResult
    {
        public int[] Parts;           // 顾客评价, 接待人数, 准时上菜, 营业收益, 特殊顾客
        public int Total, Rank;
        public bool Won, EmperorServed, EmperorBest;
        public int Paid, Good, Normal, Bad, OnTime, Gross;
    }

    /// <summary>
    /// Everything that outlives a screen: design data, stoves (they keep cooking while the player is
    /// back in the hall), the 放置区 trays, the guests of the day, money, experience, 自动做菜
    /// counters, the tables bought, the storeroom and the morning's market, the business day and
    /// first-time achievements; the 店小二 and their wages, the story's progress (第一关、第二关, the 熟客簿, the 仙人, the
    /// 正店比拼) and the game's clock, which the story stops while it talks.
    /// </summary>
    public class GameSession
    {
        public const int TrayCount = 3;

        // the story's flags (besides the design data's portal_first_upgrade, first_cola_import, zhengdian_invited)
        public const string Chapter1Done = "chapter1_done", Chapter2Done = "chapter2_done", ImmortalDone = "immortal_done",
                            Invited = "zhengdian_invited", ContestWon = "contest_won";

        public readonly GameData Data;
        public readonly CookBook Book = new() { Counting = false };   // 初始·1桌 is 第一关: nothing counts yet
        public readonly BusinessDay Day = new();
        public readonly Service Service;
        public readonly Premises Premises;                               // the tables bought and the 二楼
        public readonly Pantry Pantry;                                   // the storeroom: 采购、验货、库存
        public readonly MarketDay Market = new();                        // who came down at the market this morning
        public readonly Staff Staff;                                     // the 店小二
        public readonly System.Random Rng;                               // the market's and the storeroom's chances

        /// <summary>
        /// 自动验货: deliveries are inspected for the chef, missing a twentieth of the bad portions (found at 出锅). The
        /// design gives it to a 3 级 小二 and has the player inspect by hand before that; there is no art for bad goods yet,
        /// so for now it is on from the start (the user asked for it, 2026-10-12).
        /// </summary>
        public bool AutoInspect = true;
        public readonly List<Stove> Stoves = new();                      // the stove's four blocks, open by 声望 (OpenStoves)
        public readonly HashSet<string> Achievements = new();
        public readonly HashSet<string> Flags = new();
        public int Xp;
        public int Cash;                                                 // 1/100 文
        public double Reputation = 1.0;                                  // 口碑系数; day 1 counts as 1
        public int TablesInModel = 1;                                    // D_Table_1…n in the shop on show (GameFlow)

        /// <summary>The shop's name, given by the player before 第一关 (the story's 【店名】).</summary>
        public string ShopName = "";

        /// <summary>The chef's name as the player gave it (asked before 第一关, after the shop's; the user, 2026-12-01:
        /// "厨师的昵称也可以自己取，要加上"). Empty: not asked yet.</summary>
        public string ChefName = "";

        /// <summary>The chef's name if the player gave one of their own (not the suggested 厨师 / Chef): the dialogue's name
        /// tab and the story's lines say it in place of 厨师 / the chef. Null: the story's own word.</summary>
        public string CustomChefName =>
            string.IsNullOrWhiteSpace(ChefName) || ChefName.Trim() == "厨师" || ChefName.Trim().Equals("Chef", System.StringComparison.OrdinalIgnoreCase)
                ? null : ChefName.Trim();

        /// <summary>The menu's dishes the storeroom can't make even one of, each with what it lacks (the user, 2026-12-01:
        /// "我菜都没买完，你要提醒我缺什么让我去买，说我现在这样开不了店").</summary>
        public List<(Recipe dish, List<string> missing)> ShortDishes() =>
            OpenRecipes().Where(r => Pantry.Portions(r) == 0).Select(r => (r, Pantry.Short(r).ToList())).ToList();

        /// <summary>Dishes the player has taken off the menu on the recipe page (they stay unlocked).</summary>
        public readonly HashSet<string> OffMenu = new();

        /// <summary>新菜反应: portions judged so far of each dish from later times (its first 20 go by the reaction odds).</summary>
        public readonly Dictionary<string, int> NovelServed = new();

        /// <summary>The 熟客簿: visits owed.</summary>
        public readonly List<RegularVisit> Regulars = new();

        public int Chapter1Day = -1;     // the business day 第一关 was done (第二关 is the next one's first table)
        public int ImmortalDay = -1;     // the business day the 仙人 comes (set the first morning at 二级)

        /// <summary>Today's business day is the 正店比拼 (the player started it instead of an ordinary opening).</summary>
        public bool ContestToday;
        public ContestResult LastContest;

        /// <summary>What was bought today, for the settlement page: (what, price in 1/100 文).</summary>
        public readonly List<(string what, int price)> BoughtToday = new();

        /// <summary>放置区: finished dishes waiting to be carried out (null = empty tray), and whether each was made of 优质.</summary>
        public readonly (Recipe dish, Quality q, bool premium)?[] Trays = new (Recipe, Quality, bool)?[TrayCount];

        /// <summary>Who cooked what is on each tray and in each wok: the chef by hand (true) or 自动做菜.</summary>
        public readonly bool[] TrayByHand = new bool[TrayCount];
        public readonly bool[] WokByHand = new bool[CookRules.StoveBlocks];

        /// <summary>The storeroom's day, for the settlement page: portions bought and what they cost, bad ones thrown out at
        /// inspection, portions used in dishes (and what they had cost), dishes lost at 出锅 to a bad portion inspection
        /// missed, and what spoiled overnight (at the closing).</summary>
        public class FoodDay
        {
            public int Bought, Spent, Thrown, Used, UsedCost, LostAtWok, AutoCooked;
            public Dictionary<string, int> Spoiled = new();
        }

        public FoodDay Food = new();

        // what the last settlement brought, for the settlement page
        public int XpBefore;
        public List<Recipe> NewlyOpened = new();
        public StageInfo StageBefore;
        public int WagesPaid;            // paid at the last closing
        public bool WagesOwing;          // and still owed after it

        // said once, the morning they happen
        public bool JustInvited, JustWon, ImmortalArrivesToday;

        /// <summary>The 比拼 was won at the last closing: the ending plays the next morning.</summary>
        public bool EndingDue;

        /// <summary>A screenshot or demo run: the story's tables, the 仙人, 跑单 and the saved game are all left out, and
        /// 自动做菜 counts from day 2 as it always did.</summary>
        public bool Scripted;

        // ------------------------------------------------------------------ the saved game

        /// <summary>Saves the game (ordinary play only).</summary>
        public void Save()
        {
            if (!Scripted) SaveGame.From(this).Write();
        }

        /// <summary>Picks up a saved game: its morning, or (saved at a closing) the next one.</summary>
        public void Resumed(int day, bool settled, string portalKind, int portalBrought)
        {
            Day.SkipTo(settled ? day + 1 : day);
            OpenStoves();
            Book.Counting = Flags.Contains(Chapter1Done);
            if (settled)
            {
                PortalJustOpened = OpenPortalIfDue();
                MorningEvents();
            }
            else
            {
                PortalKind = portalKind;
                PortalBrought = portalBrought;
                ImmortalArrivesToday = !Flags.Contains(ImmortalDone) && ImmortalDay >= 0 && Day.Day >= ImmortalDay;
            }
        }

        /// <summary>Started further on (-stage): 第一关 and 第二关 behind, the first 小二 at work.</summary>
        public void SkipChapters()
        {
            Flags.Add(Chapter1Done);
            Flags.Add(Chapter2Done);
            Chapter1Day = 0;
            Staff.Unlocked = true;
            if (Staff.Waiters.Count == 0) Staff.Hire(Day.Day, startsToday: true);
            Book.Counting = true;
            foreach (var seen in new[] { "ch1_intro", "ch1_market", "ch1_inspect", "ch1_done", "ch2_done", "waiter_first" }) Flags.Add("seen_" + seen);
        }

        /// <summary>A new achievement (besides 有点生 and 糊啦！, which the cooking screen announces itself).</summary>
        public event System.Action<string> AchievementUnlocked;

        // ------------------------------------------------------------------ the clock

        static double pausedAt = -1, pausedTotal;

        /// <summary>The game's clock in ms: the frame clock less the time the story held it (Pause … Resume).</summary>
        public static long NowMs => (long)(((pausedAt >= 0 ? pausedAt : Time.timeAsDouble) - pausedTotal) * 1000.0);

        public static bool Paused => pausedAt >= 0;

        /// <summary>Stops the game's clock: the stoves, the guests' patience and the business day all wait.</summary>
        public static void Pause()
        {
            if (pausedAt < 0) pausedAt = Time.timeAsDouble;
        }

        public static void Resume()
        {
            if (pausedAt < 0) return;
            pausedTotal += Time.timeAsDouble - pausedAt;
            pausedAt = -1;
        }

        public StageInfo Stage => Data.StageFor(Xp);

        /// <param name="seed">the guests' and the market's chances from this seed (a recording that should go the same way each take)</param>
        public GameSession(int? seed = null)
        {
            Resume();
            Data = GameData.Parse(Resources.Load<TextAsset>("GameData").text);
            Service = new Service(Data, seed is { } s ? new System.Random(s) : new System.Random(),
                                  seed is { } s2 ? new System.Random(s2 + 2) : new System.Random());
            Rng = seed is { } m ? new System.Random(m + 1) : new System.Random();
            Premises = new Premises(Data);
            Pantry = new Pantry(Data);
            Staff = new Staff(Data);
            Service.CanOffer = CanOffer;
            Service.Novel = Data.Novel;
            Service.NovelServed = NovelServed;
            Service.Chaser = AutoChaser;
            Service.Paid += OnPaid;
            Service.Left += OnLeft;
            Cash = Data.StartCash;
            for (int i = 0; i < CookRules.StoveBlocks; i++) Stoves.Add(new Stove(StoveTier.Basic, unlocked: false));
            OpenStoves();
        }

        /// <summary>The stove's blocks open by 声望: one at 一级①, one more with each upgrade, all four from 二级 on; and all four
        /// go up a tier together (the user's rule, 2026-11-28): 初等 to 一级③, 中等 from 二级 (the 中等菜), 高等 from 四级.</summary>
        public void OpenStoves()
        {
            int open = CookRules.StovesOpen(Data.Stages.IndexOf(Stage));
            var tier = TierAt(Stage);
            for (int i = 0; i < Stoves.Count; i++)
            {
                Stoves[i].Unlocked = i < open;
                Stoves[i].Tier = tier;
            }
        }

        /// <summary>The stove's tier at a stage: 初等, 中等 from 二级, 高等 from 四级.</summary>
        public StoveTier TierAt(StageInfo s) =>
            Data.StageIndex(s.Id) >= Data.StageIndex("4") ? StoveTier.Advanced :
            Data.StageIndex(s.Id) >= Data.StageIndex("2") ? StoveTier.Medium : StoveTier.Basic;

        /// <summary>A stove at work could cook it (its tier is high enough).</summary>
        public bool Cookable(Recipe r) => Stoves.Any(s => s.Unlocked && CookRules.CanCook(s.Tier, r.Difficulty));

        /// <summary>The dishes guests can order: unlocked (experience and the story), cookable on a stove that is open, and
        /// not taken off the menu.</summary>
        public IEnumerable<Recipe> OpenRecipes() =>
            Data.Recipes.Where(r => r.IsOpen(Xp, Flags) && Cookable(r) && !OffMenu.Contains(r.Id));

        /// <summary>Unlocked, whether or not the stoves can do it yet or it is on the menu (the recipe page).</summary>
        public bool Unlocked(Recipe r) => r.IsOpen(Xp, Flags);

        /// <summary>The tables guests may sit at today, 0-based (the shop's D_Table_&lt;t+1&gt;): bought, open, and in the shop on show.</summary>
        public List<int> SeatTables() =>
            Premises.OpenTables(Day.Day).Where(n => n <= TablesInModel).Select(n => n - 1).ToList();

        /// <summary>Opens for the day (or for the 正店比拼): the story's tables, a 跑单客 and the 仙人 are planned in.</summary>
        public void OpenShop(bool contest = false)
        {
            long now = NowMs;
            ContestToday = contest;
            Day.Open(now);
            Service.StudentsOpen = Flags.Contains(Chapter2Done);
            Service.RecommendAccuracy = Staff.Accuracy(Day.Day);
            Service.AutoChase = Staff.AutoChase;
            Service.RunawayWindowMs = Data.Runaway.WindowMs;
            Service.StartDay(now, Stage, SeatTables(), OpenRecipes(), contest ? 1.0 : Reputation);
            PlanDay();
        }

        /// <summary>The next morning: an upgrade at the last settlement opens its stove block now.</summary>
        public void NextDay()
        {
            Day.NextDay();
            OpenStoves();
            BoughtToday.Clear();
            Market.NextDay();
            Food = new FoodDay();
            PortalKind = null;
            PortalBrought = 0;
            PortalJustOpened = OpenPortalIfDue();
            Book.Counting = Scripted ? Day.Day >= 2 : Flags.Contains(Chapter1Done);   // 自动做菜 counts from 第二关 (the students' table) on
            MorningEvents();
        }

        /// <summary>What a morning brings by itself: the 仙人's day fixed the first morning at 二级; the 正店's invitation the
        /// first morning at 三级 (the trial's version); the ending the morning after the 比拼 was won.</summary>
        void MorningEvents()
        {
            JustWon = EndingDue;
            EndingDue = false;
            ContestToday = false;
            if (ImmortalDay < 0 && !Flags.Contains(ImmortalDone) && Data.StageIndex(Stage.Id) >= Data.StageIndex("2"))
                ImmortalDay = Day.Day + Rng.Next(Data.Immortal.ComesWithinDays);
            ImmortalArrivesToday = !Flags.Contains(ImmortalDone) && ImmortalDay >= 0 && Day.Day >= ImmortalDay;
            JustInvited = false;
            if (!Flags.Contains(Invited) && Data.StageIndex(Stage.Id) >= Data.StageIndex(Data.Contest.InviteStage))
            {
                Flags.Add(Invited);
                JustInvited = true;
            }
            CheckUnlocks();
        }

        // ------------------------------------------------------------------ the day's planned tables

        /// <summary>
        /// The tables today has to bring: 第一关's three workers as the first table until it is done, then 第二关's four
        /// students the next business day; at most one regular's visit; the 仙人 on his day; on most days from 二级 on a
        /// 跑单客 (40% a day, 四级 on 50%, sometimes two together); and on the 比拼 the emperor and its fixed happenings.
        /// </summary>
        void PlanDay()
        {
            if (Scripted) return;
            if (!Flags.Contains(Chapter1Done)) Service.Plan(ChapterTable("ch1"));
            else if (!Flags.Contains(Chapter2Done) && Day.Day > Chapter1Day) Service.Plan(ChapterTable("ch2"));
            Regulars.RemoveAll(r => !r.Done && Day.Day > r.ToDay);
            var due = Regulars.FirstOrDefault(r => !r.Done && Day.Day >= r.FromDay && Day.Day <= r.ToDay);
            if (due != null)
            {
                due.Done = true;
                Service.Plan(new PartyPlan { Type = due.Type, Size = due.Size, Script = "regular_" + due.Event });
            }
            if (ImmortalArrivesToday)
                Service.Plan(new PartyPlan
                {
                    Type = new[] { "worker", "family", "student" }[Rng.Next(Flags.Contains(Chapter2Done) ? 3 : 2)], Size = 1,
                    Script = "immortal", AtMs = 40_000 + Rng.Next(80_000), OutsideCap = true, Order = _ => ImmortalOrder(),
                });
            if (ContestToday) PlanContest();
            else if (Data.StageIndex(Stage.Id) >= Data.StageIndex(Data.Runaway.FromStage) &&
                     Data.Runaway.Daily.TryGetValue(Stage.Id, out var ra) && Rng.NextDouble() < ra.chance)
            {
                int n = ra.max >= 2 && Rng.NextDouble() < ra.pair ? 2 : 1;
                long at = 50_000 + Rng.Next(150_000);
                for (int i = 0; i < n; i++) Service.Plan(new PartyPlan { Type = "worker", Size = 1, Runner = true, AtMs = at + i * 1500 });
            }
        }

        PartyPlan ChapterTable(string ch) => new() { Type = ch == "ch1" ? "worker" : "student", Size = ch == "ch1" ? 3 : 4, Script = ch };

        /// <summary>The 仙人 asks the chef to cook him something himself: the hardest dish the kitchen can make now.</summary>
        List<Recipe> ImmortalOrder()
        {
            var can = OpenRecipes().Where(r => Pantry.Has(r, OrdersAhead())).ToList();
            if (can.Count == 0) return null;
            int top = can.Max(r => r.Difficulty);
            var best = can.Where(r => r.Difficulty == top).ToList();
            return new List<Recipe> { best[Rng.Next(best.Count)] };
        }

        /// <summary>The 仙人 is satisfied with a plate the chef made himself 完美 (高等菜: 不错 or better).</summary>
        public static bool ImmortalPleased(Plate p) =>
            p.Served && p.ByHand && (p.Quality is Quality.Perfect or Quality.Immortal || (p.Dish.Difficulty >= 3 && p.Quality == Quality.Good));

        // ------------------------------------------------------------------ the story's tables as they go

        /// <summary>The story's effect on a 第一关 / 第二关 table (what the chef recommended and they took, a remake …).</summary>
        public void ChapterOrder(Party p, string ch)
        {
            var d = Data.Recipes.ToDictionary(r => r.Id);
            var dishes = ch == "ch1"
                ? new List<Recipe> { d["D02"], d["D02"], d["D02"], d["D01"], d["D01"] }          // 菜面三碗，胡饼两个
                : new List<Recipe> { d["D02"], d["D02"], d["D03"], d["D01"], d["D01"] };         // 两碗菜面、一碗馄饨分着吃，再配胡饼
            Service.SetOrder(p, dishes, NowMs, shared: ch == "ch2");
            foreach (var g in p.Counted) g.Forced = Review.Good;   // teaching levels: the reviews go by the script
            ToppedUp = TopUp();
        }

        /// <summary>The story's table got what the chef recommended even if the storeroom was short of it (a teaching
        /// level shouldn't fail on the morning's buying): what was short is put in, and said.</summary>
        public bool ToppedUp;

        /// <summary>Puts into the storeroom whatever every order waiting for the kitchen lacks (the teaching tables only).</summary>
        bool TopUp()
        {
            var need = new Dictionary<string, int>();
            foreach (var r in OrdersAhead())
                foreach (var kv in r.Ingredients.Concat(r.Seasonings).Where(kv => kv.Value > 0))
                    need[kv.Key] = (need.TryGetValue(kv.Key, out var n) ? n : 0) + kv.Value;
            bool any = false;
            foreach (var kv in need)
            {
                int lack = kv.Value - Pantry.Count(kv.Key);
                if (lack <= 0) continue;
                Pantry.Lots.Add(new Lot { Id = kv.Key, Grade = Grade.Normal, Count = lack, UnitCost = Data.Ingredients[kv.Key].UnitCost });
                any = true;
            }
            return any;
        }

        /// <summary>The script sets one guest's review (the one the line was about).</summary>
        public void ScriptReview(Party p, int guest, Review r)
        {
            var g = p.Counted.ElementAtOrDefault(guest) ?? p.Counted.First();
            g.Forced = r;
        }

        /// <summary>A table the story sends away (第一关 / 第二关 when the chef sticks to a dear recommendation): they leave,
        /// and the next table of their kind starts the level again.</summary>
        public void SendAway(Party p) => Service.Leave(p);

        void OnLeft(Party p)
        {
            if (p.Script is "ch1" or "ch2" && Day.Phase == DayPhase.Service) Service.Plan(ChapterTable(p.Script));
            if (p.Script == "immortal") ImmortalDay = Day.Day + 1;
        }

        void OnPaid(Party p)
        {
            int d = Day.Day;
            switch (p.Script)
            {
                case "ch1":
                    Flags.Add(Chapter1Done);
                    Chapter1Day = d;
                    AddRegular(1, "worker", 3, d + 1, d + 1);
                    break;
                case "ch2":
                    Flags.Add(Chapter2Done);
                    Staff.Unlocked = true;
                    if (Staff.Waiters.Count == 0) Staff.Hire(d, startsToday: false);   // the first 小二: free, from tomorrow
                    AddRegular(4, "student", 4, d + 2, d + 4);
                    break;
                case "immortal":
                    if (p.Plates.Any(ImmortalPleased))
                    {
                        Flags.Add(ImmortalDone);
                        Achieve("仙家密法");
                    }
                    else ImmortalDay = d + 1;
                    break;
            }
            // 熟客: a woman who liked it the first time she came (from 一级②), a child who liked it
            if (p.Script == null && p.Type == "family" && Data.StageIndex(Stage.Id) >= Data.StageIndex("1_2"))
            {
                var lead = p.Counted.FirstOrDefault();
                if (lead?.Review == Review.Good) AddRegular(2, "family", 1, d + 2, d + 4);
                if (p.Counted.Any(g => g.Type == "child" && g.Review == Review.Good)) AddRegular(3, "family", 3, d + 2, d + 4);
            }
        }

        /// <summary>Into the 熟客簿 (each visit happens once in a game).</summary>
        public void AddRegular(int ev, string type, int size, int from, int to)
        {
            if (Regulars.Any(r => r.Event == ev)) return;
            Regulars.Add(new RegularVisit { Event = ev, Type = type, Size = size, FromDay = from, ToDay = to });
        }

        // ------------------------------------------------------------------ 店小二 and 跑单

        /// <summary>Takes on another 小二 (before opening he starts today, else tomorrow). False if he can't be.</summary>
        public bool HireWaiter()
        {
            if (Staff.CantHire(Stage, Cash) != null) return false;
            Cash -= Staff.HireFee;
            if (Staff.HireFee > 0) BoughtToday.Add((Loc.T("招小二"), Staff.HireFee));
            Staff.Hire(Day.Day, startsToday: Day.Phase == DayPhase.BeforeOpening);
            return true;
        }

        public bool UpgradeWaiter(Waiter w)
        {
            if (Staff.CantUpgrade(w, Stage, Day.Day, Cash) != null) return false;
            int fee = Staff.UpgradeFee(w);
            Cash -= fee;
            BoughtToday.Add((Loc.F("{0}升 {1} 级", w.Name, w.Level + 1), fee));
            Staff.Upgrade(w);
            Service.RecommendAccuracy = Staff.Accuracy(Day.Day);
            return true;
        }

        public const long ChaseMs = 8_000;   // a 小二 after a 跑单客 is off his work this long

        /// <summary>Sends a free 小二 after a 跑单客 (in time, he brings him back). False: nobody free, or he is gone.</summary>
        public bool ChaseRunaway(Party p)
        {
            long now = NowMs;
            var w = Staff.Free(Day.Day, now);
            if (w == null || p.State != PartyState.Running) return false;
            w.BusyUntilMs = now + ChaseMs;
            Service.Chase(p);
            Staff.Catches++;
            Service.AutoChase = Staff.AutoChase;
            return true;
        }

        bool AutoChaser(Party p)
        {
            long now = NowMs;
            var w = Staff.Free(Day.Day, now);
            if (w == null) return false;
            w.BusyUntilMs = now + ChaseMs;
            return true;
        }

        // ------------------------------------------------------------------ achievements

        public bool Achieve(string id)
        {
            if (!Achievements.Add(id)) return false;
            AchievementUnlocked?.Invoke(id);
            return true;
        }

        /// <summary>小摊全都会 once every simple dish is unlocked (the last is 可乐鸡翅, with the first 可乐).</summary>
        public void CheckUnlocks()
        {
            var simple = Data.Recipes.Where(r => r.Difficulty == 1).ToList();
            if (simple.Count > 0 && simple.All(Unlocked)) Achieve("小摊全都会");
        }

        // ------------------------------------------------------------------ 正店比拼 (the trial's version)

        /// <summary>The 比拼 can be started this morning: invited, and not on a day already open.</summary>
        public bool ContestOpen => Flags.Contains(Invited) && Day.Phase == DayPhase.BeforeOpening;

        Party emperor;

        /// <summary>The 比拼's table plan: the emperor at 3–4 minutes (a table kept for him; an attendant who doesn't count),
        /// two groups at once at 1:40; the two runaways at 3:40 and the change of taste at 5:00 come in Tick.</summary>
        void PlanContest()
        {
            var c = Data.Contest;
            emperor = null;
            contestRunawaysDone = false;
            Service.Plan(new PartyPlan
            {
                Type = "student", Size = 1, Script = "emperor", Attendants = 1, WaitsForTable = true,
                AtMs = c.EmperorFromMs + (long)(Rng.NextDouble() * (c.EmperorToMs - c.EmperorFromMs)), Order = EmperorOrder,
            });
            Service.Plan(new PartyPlan { Type = Rng.NextDouble() < 0.5 ? "worker" : "family", Size = 3, AtMs = c.RushMs });
            Service.Plan(new PartyPlan { Type = Flags.Contains(Chapter2Done) ? "student" : "worker", Size = 4, AtMs = c.RushMs + 1500 });
        }

        /// <summary>The emperor orders the best dish the kitchen can do today (the trial: a 中等菜, or the hardest there is)
        /// and a staple with it.</summary>
        List<Recipe> EmperorOrder(Party p)
        {
            emperor = p;
            // he comes whatever: first call on the storeroom (before the orders waiting), else whatever the menu has
            var can = OpenRecipes().Where(r => Pantry.Has(r)).ToList();
            if (can.Count == 0) can = OpenRecipes().ToList();
            if (can.Count == 0) return null;
            int top = can.Max(r => r.Difficulty);
            var mains = can.Where(r => r.Difficulty == top).OrderByDescending(r => r.Price).ToList();
            var main = mains[Rng.Next(System.Math.Min(2, mains.Count))];
            var order = new List<Recipe> { main };
            var staple = can.Where(r => r.IsStaple && r != main && Pantry.Has(r, new[] { main })).OrderBy(r => r.Price).FirstOrDefault();
            if (!main.IsStaple && staple != null) order.Add(staple);
            return order;
        }

        bool contestRunawaysDone;

        /// <summary>At 3:40 of the 比拼 two guests make for the door together: the two tables nearest their bill.</summary>
        void ContestTick(long now)
        {
            if (!ContestToday || contestRunawaysDone || now - Day.OpenedAtMs < Data.Contest.DoubleRunawayMs) return;
            var eating = Service.Parties.Where(p => p.Script == null && p.State == PartyState.Dining).OrderBy(p => p.DiningEndsMs).Take(2).ToList();
            if (eating.Count < 2)
                eating.AddRange(Service.Parties.Where(p => p.Script == null && p.State == PartyState.Waiting && !eating.Contains(p)).Take(2 - eating.Count));
            if (eating.Count == 0) return;
            contestRunawaysDone = true;
            foreach (var p in eating)
            {
                p.Runner = true;
                if (p.State == PartyState.Dining) p.DiningEndsMs = now;
            }
        }

        /// <summary>The 比拼's change of taste (5:00): a table wants it 清淡, shared; the chef (or a 小二) makes it so.</summary>
        public void MakeMild(Party p)
        {
            var mild = OpenRecipes().Where(r => r.TasteTags.Contains("mild") && Pantry.Has(r, OrdersAhead())).OrderBy(r => r.Price).ToList();
            if (mild.Count == 0) return;
            int n = System.Math.Max(1, (int)System.Math.Floor(0.75 * p.Counted.Count() + 0.5));
            var dishes = Enumerable.Range(0, n).Select(i => mild[i % mild.Count]).ToList();
            Service.SetOrder(p, dishes, NowMs, shared: true);
        }

        /// <summary>The 比拼's score at its closing, the place among the four, and the emperor's dish.</summary>
        ContestResult ScoreContest()
        {
            var c = Data.Contest;
            var sv = Service;
            int special = 0;
            bool best = false, served = false;
            if (emperor is { State: PartyState.Paid } e)
            {
                served = true;
                var main = e.Plates.FirstOrDefault();
                var who = e.Counted.FirstOrDefault();
                best = main != null && main.ByHand && main.Quality is Quality.Perfect or Quality.Immortal;
                bool pleased = who?.Review is Review.Good or Review.Normal;
                special = best ? c.EmperorHandPerfect : pleased ? c.EmperorPleased : 0;
            }
            int gross = sv.Revenue - Food.UsedCost;
            var parts = c.Score(sv.Good, sv.Normal, sv.Bad, sv.OnTime, gross, special);
            int total = parts.Sum();
            int rank = 1 + c.Rivals.Count(r => r.total > total);
            return new ContestResult
            {
                Parts = parts, Total = total, Rank = rank, Won = rank == 1, EmperorServed = served, EmperorBest = best,
                Paid = sv.Good + sv.Normal + sv.Bad, Good = sv.Good, Normal = sv.Normal, Bad = sv.Bad, OnTime = sv.OnTime, Gross = gross,
            };
        }

        // ------------------------------------------------------------------ 时空门

        /// <summary>The 时空门 has had its first upgrade: modern food can come through it.</summary>
        public bool PortalOpen => Flags.Contains(Data.Portal.UnlockFlag);

        /// <summary>The first upgrade came this morning (said once).</summary>
        public bool PortalJustOpened;

        /// <summary>Today's kind (one a day) and how much of it has come through.</summary>
        public string PortalKind;
        public int PortalBrought;

        /// <summary>The first 可乐 came through just now (可乐鸡翅试菜: said once).</summary>
        public bool ColaJustBrought;

        /// <summary>The first upgrade, if it is due: the morning after reaching 一级③ (the stage changes at a settlement,
        /// so the first morning at it). True if it came now. 番茄炒蛋 and 宫保鸡丁 open with it.</summary>
        public bool OpenPortalIfDue()
        {
            if (PortalOpen || Data.StageIndex(Stage.Id) < Data.StageIndex("1_3")) return false;
            Flags.Add(Data.Portal.UnlockFlag);
            return true;
        }

        /// <summary>A day's portions through the 时空门 at this stage (none before 一级③), and the most of each kind kept.</summary>
        public int PortalCap => Data.Portal.Caps.TryGetValue(Stage.Id, out var c) ? c : 0;

        /// <summary>The modern food, in the data's order.</summary>
        public IEnumerable<Ingredient> PortalGoods() => Data.Ingredients.Values.Where(i => i.Source == "portal");

        /// <summary>This kind can come through now: the door is open and the shop has come far enough for it (番茄、辣椒、
        /// 土豆 with the first upgrade, 可乐 from 二级, 玉米淀粉 from 四级).</summary>
        public bool PortalHas(Ingredient i) => PortalOpen && Xp >= i.MinXp;

        /// <summary>How many more of this kind may come through now: none if it can't, or if today's kind is another; else
        /// what is left of today's cap, and no more than brings the storeroom's stock of it to the cap.</summary>
        public int PortalRoom(string id)
        {
            var i = Data.Ingredients[id];
            if (!PortalHas(i)) return 0;
            if (Data.Portal.OneKindPerDay && PortalKind != null && PortalKind != id) return 0;
            int cap = PortalCap;
            return System.Math.Max(0, System.Math.Min(cap - (PortalKind == id ? PortalBrought : 0), cap - Pantry.Count(id)));
        }

        /// <summary>Brings qty of a modern food through the 时空门 at its price (no haggling, and no bad ones: the chef picks
        /// it himself). False, and nothing bought, if that is more than PortalRoom or than the money.</summary>
        public bool BringThroughPortal(string id, int qty)
        {
            var i = Data.Ingredients[id];
            int cost = i.UnitCost * qty;
            if (qty <= 0 || qty > PortalRoom(id) || cost > Cash) return false;
            Cash -= cost;
            Pantry.Lots.Add(new Lot { Id = id, Grade = Grade.Normal, Count = qty, UnitCost = i.UnitCost });
            PortalKind = id;
            PortalBrought += qty;
            Food.Bought += qty;
            Food.Spent += cost;
            if (id == "cola" && Flags.Add("first_cola_import")) ColaJustBrought = true;   // 可乐鸡翅试菜: the first 可乐 unlocks 可乐鸡翅
            CheckUnlocks();
            return true;
        }

        // ------------------------------------------------------------------ 采购、验货与库存

        /// <summary>What the market sells at this point (by experience), vendor by vendor: the market's own goods (the
        /// 时空门's modern food and the wine merchant come later).</summary>
        public List<IGrouping<string, Ingredient>> MarketGoods() =>
            Data.Ingredients.Values.Where(i => i.Source == "market" && i.Condition == null && Xp >= i.MinXp)
                .GroupBy(i => i.Vendor).ToList();

        /// <summary>The open dishes that use an ingredient.</summary>
        public IEnumerable<Recipe> DishesUsing(string id) =>
            OpenRecipes().Where(r => r.Ingredients.ContainsKey(id) || r.Seasonings.ContainsKey(id));

        /// <summary>Main ingredients an order adds to the storeroom (what the stage's cap counts).</summary>
        public int MainPortions(IEnumerable<OrderLine> order) => order.Where(l => Data.Ingredients[l.Id].IsMain).Sum(l => l.Qty);

        /// <summary>
        /// Buys a market order and takes delivery, inspected at once (自动验货 lets a twentieth of the bad portions through,
        /// to be found at 出锅). Null, and nothing bought, if it costs more than there is or would put the storeroom over
        /// the stage's cap on main ingredients.
        /// </summary>
        public List<Arrival> BuyFood(List<OrderLine> order)
        {
            int cost = Pantry.Total(order, Market.Discount);
            if (cost <= 0 || cost > Cash || Pantry.MainCount + MainPortions(order) > Stage.InventoryCap) return null;
            Cash -= cost;
            var got = Pantry.Receive(order, Market.Discount, AutoInspect ? Data.Procurement.AutoInspectionMiss : 0, Rng);
            Food.Bought += got.Sum(a => a.Bought);
            Food.Spent += cost;
            Food.Thrown += got.Sum(a => a.Found);
            return got;
        }

        /// <summary>Asks a vendor to come down (once a day each): true if he does. A 2 级 小二 along learns from it.</summary>
        public bool Bargain(string vendor, int option)
        {
            bool ok = Market.Bargain(vendor, option, Data.Procurement, Rng);
            if (ok) LearntBargaining = Staff.Watch(Day.Day) ?? LearntBargaining;
            return ok;
        }

        /// <summary>
        /// 讲价 at a shop of the street (its vendor key there: 菜贩, 肉铺, 调料 …), a duel of words (HaggleDuel) on the
        /// session's own luck (a run with a seed haggles the same). The caller settles it (SettleHaggle) once it is over.
        /// </summary>
        public HaggleDuel StartHaggle(string shop) => new(HaggleDuel.For(shop), Rng);

        /// <summary>A haggle over: the vendor sells at `cut` off today (0: his own price). Won in front of a 2 级 小二, it
        /// counts toward his learning to bargain, as a won bargain always did.</summary>
        public void SettleHaggle(string vendor, double cut)
        {
            Market.Settle(vendor, cut);
            if (cut > 0) LearntBargaining = Staff.Watch(Day.Day) ?? LearntBargaining;
        }

        /// <summary>The 小二 who just learnt to bargain (said once by the market page, which clears it).</summary>
        public Waiter LearntBargaining;

        /// <summary>A 小二 at work who has learnt to bargain (he can do the buying: WaiterShop).</summary>
        public Waiter Buyer => Staff.OnDuty(Day.Day).Where(w => w.Bargains).OrderByDescending(w => w.Level).FirstOrDefault();

        /// <summary>
        /// 小二代买 (《玩法与数值》05: once he has learnt to bargain he can do the buying alone, bargaining as he goes): an
        /// order that brings the storeroom up to a fair day's worth of every dish on the menu (the stage's visitors shared
        /// out over the dishes, at least three of each), within the storeroom's cap and the money, with each vendor in it
        /// asked to come down a tenth (a 3 级 小二 succeeds more often). What each vendor said comes back with it, for the
        /// page to show; the player still buys it. Null without such a 小二.
        /// </summary>
        public (List<OrderLine> order, List<(string vendor, double cut)> deals) WaiterShop()
        {
            var w = Buyer;
            if (w == null) return (null, null);
            var dishes = OpenRecipes().ToList();
            int each = System.Math.Max(3, Stage.VisitorCap / System.Math.Max(1, dishes.Count));
            var need = new Dictionary<string, int>();
            foreach (var r in dishes)
                foreach (var kv in r.Ingredients.Concat(r.Seasonings).Where(kv => kv.Value > 0))
                    need[kv.Key] = (need.TryGetValue(kv.Key, out var n) ? n : 0) + kv.Value * each;
            var order = need.Select(kv => new OrderLine { Id = kv.Key, Grade = Grade.Normal, Qty = kv.Value - Pantry.Count(kv.Key) })
                .Where(l => l.Qty > 0 && Data.Ingredients[l.Id].Source == "market").ToList();
            // no more main ingredients than the storeroom takes
            int room = System.Math.Max(0, Stage.InventoryCap - Pantry.MainCount), mains = MainPortions(order);
            if (mains > room)
                foreach (var l in order.Where(l => Data.Ingredients[l.Id].IsMain)) l.Qty = l.Qty * room / mains;
            order.RemoveAll(l => l.Qty <= 0);
            // each vendor asked for a tenth off
            var deals = new List<(string vendor, double cut)>();
            foreach (var vendor in order.Select(l => Data.Ingredients[l.Id].Vendor).Distinct().ToList())
            {
                if (!Market.Asked(vendor)) Market.Bargain(vendor, 1, Data.Procurement, Rng, w.Level >= 3 ? 0.15 : 0);
                deals.Add((vendor, Market.Discount(vendor)));
            }
            // and no more than the money: the biggest lines cut down first
            while (order.Count > 0 && Pantry.Total(order, Market.Discount) > Cash)
            {
                var big = order.OrderByDescending(l => l.Qty).First();
                big.Qty = big.Qty * 3 / 4;
                order.RemoveAll(l => l.Qty <= 0);
            }
            return (order, deals);
        }

        /// <summary>仙家密法: how much quicker a dish going in now cooks (by the guests seated; none before the 仙人 came,
        /// and none with nobody in).</summary>
        public double ImmortalCut => Flags.Contains(ImmortalDone) && Day.Phase == DayPhase.Service ? Data.Immortal.CutFor(Service.SeatedGuests) : 0;

        /// <summary>
        /// Starts a dish on stove k, its ingredients taken off the shelf at once: not if the stove can't take it, or if
        /// anything is short (shortOf says what). The dish counts as 优质 if all its main ingredients were; a bad portion
        /// inspection missed, if one is among them, is found when it comes out.
        /// </summary>
        public Stove.StartResult StartDish(int k, Recipe dish, out List<string> shortOf)
        {
            var s = Stoves[k];
            shortOf = Pantry.Short(dish).ToList();
            if (!s.Unlocked) return Stove.StartResult.Locked;
            if (s.Dish != null) return Stove.StartResult.Busy;
            if (!CookRules.CanCook(s.Tier, dish.Difficulty)) return Stove.StartResult.TierTooLow;
            if (shortOf.Count > 0) return Stove.StartResult.Short;
            var taken = Pantry.Take(dish, Rng);
            s.Start(dish, NowMs, (float)ImmortalCut);
            s.Premium = taken.Premium;
            s.Spoiled = taken.Bad;
            Food.Used += dish.Ingredients.Values.Sum();
            Food.UsedCost += taken.Cost;
            return Stove.StartResult.Ok;
        }

        /// <summary>The guests only order what the storeroom can still make: this dish after the ones listed (the party's
        /// orders so far) and after every order already waiting for the kitchen.</summary>
        bool CanOffer(Recipe r, IReadOnlyList<Recipe> before) => Pantry.Has(r, OrdersAhead().Concat(before));

        /// <summary>The dishes ordered and not started: every plate still to come at a table or at the door, less, dish by
        /// dish, those already cooking, out in a wok or on a tray (their ingredients are off the shelf already). For
        /// 自动做菜 (forAuto), the 仙人's are left out: he wants the chef's own.</summary>
        public IEnumerable<Recipe> OrdersAhead(bool forAuto = false)
        {
            var inHand = new Dictionary<string, int>();
            void Count(Recipe r) => inHand[r.Id] = (inHand.TryGetValue(r.Id, out var n) ? n : 0) + 1;
            foreach (var s in Stoves) if (s.Dish != null) Count(s.Dish);
            foreach (var w in InWok) if (w != null && w.Value.q != Quality.Burnt) Count(w.Value.dish);
            foreach (var t in Trays) if (t != null && t.Value.q != Quality.Burnt) Count(t.Value.dish);
            foreach (var p in Service.Parties.Where(p => p.State is PartyState.AtDoor or PartyState.Waiting))
                foreach (var pl in p.Plates.Where(x => !x.Served))
                {
                    if (inHand.TryGetValue(pl.Dish.Id, out var n) && n > 0) inHand[pl.Dish.Id] = n - 1;
                    else if (!(forAuto && p.Script == "immortal")) yield return pl.Dish;
                }
        }

        /// <summary>For the screenshot and video runs: enough of everything the open dishes need, none of it bad.</summary>
        public void StockForDemo() => Pantry.Fill(OpenRecipes(), 30);

        // ------------------------------------------------------------------ 添置桌椅

        /// <summary>The next table or the 二楼, and whether the stage allows it yet (null: nothing left, or the 二楼 opens tomorrow).</summary>
        public Offer NextOffer => Premises.Next(Stage, Day.Day);

        /// <summary>Something can be bought this very moment: the stage allows it, the money is there, it isn't 打烊结算.</summary>
        public bool CanBuyNow => NextOffer is { Allowed: true } o && Cash >= o.Price && Day.Phase != DayPhase.Settlement;

        /// <summary>
        /// Buys the next table or the 二楼 with 雅间一. A table stands at once and, while the shop is open, takes the next
        /// guests; the 二楼 is built now and opens tomorrow. False, and nothing changes, if it isn't the next thing for sale,
        /// the stage doesn't allow it yet, the money isn't there, or the day is being settled.
        /// </summary>
        public bool Buy(Offer o)
        {
            var next = NextOffer;
            if (o == null || next == null || next.Kind != o.Kind || next.Table != o.Table || !next.Allowed ||
                Cash < next.Price || Day.Phase == DayPhase.Settlement) return false;
            Cash -= next.Price;
            Premises.Buy(next, Day.Day);
            BoughtToday.Add((OfferName(next), next.Price));
            if (Day.Phase == DayPhase.Service && next.Kind == OfferKind.Table && next.Table <= TablesInModel)
                Service.OpenTable(next.Table - 1);
            return true;
        }

        /// <summary>What an offer is called on the page and in the settlement: 第 2 张桌, 扩建二楼与雅间, 雅间二.</summary>
        public string OfferName(Offer o) =>
            o.Kind == OfferKind.Expansion ? Loc.T("扩建二楼与雅间") :
            Premises.Place(o.Table) == "雅间二" ? Loc.T("雅间二") : Loc.F("第 {0} 张桌", o.Table);

        /// <summary>Per frame while open: guests arrive, wait, eat and pay; the day ends by itself once
        /// the door has shut and the last table has paid.</summary>
        public void Tick()
        {
            if (Day.Phase != DayPhase.Service) return;
            long now = NowMs;
            Day.Tick(now);
            ContestTick(now);
            Service.Tick(now, Day.DoorOpen(now));
            if (!Day.DoorOpen(now) && Service.AllDone) CloseShop();
        }

        /// <summary>提前打烊 is fine once nobody is seated or waiting at the door.</summary>
        public bool CanCloseEarly => Day.Phase == DayPhase.Service && Service.AllDone;

        public void CloseShop()
        {
            long now = NowMs;
            Day.Close(now);
            StageBefore = Stage;
            XpBefore = Xp;
            var before = OpenRecipes().ToList();
            Xp += Service.Xp;
            Cash += Service.Revenue;
            // (the stoves go up a tier the next morning with the stage: what they can cook then counts as new)
            NewlyOpened = Data.Recipes.Where(r => r.IsOpen(Xp, Flags) && (int)TierAt(Stage) >= r.Difficulty && !OffMenu.Contains(r.Id) &&
                                                  !before.Contains(r)).ToList();
            if (!ContestToday) Reputation = 0.6 + 0.4 * Service.GoodRate;   // 口碑系数 for tomorrow (the 比拼 doesn't count)
            Food.Spoiled = Pantry.Overnight(Rng);                          // 过夜: what is left spoils at its rate
            (WagesPaid, WagesOwing) = Staff.Close(Day.Day, ref Cash);       // 工钱: owed by the day, paid every tenth
            if (ContestToday)
            {
                LastContest = ScoreContest();
                if (LastContest.Won && Flags.Add(ContestWon))
                {
                    Achieve("七十二正店之首");
                    EndingDue = true;
                }
            }
            CheckUnlocks();
        }

        /// <summary>A wok of the player's is on the fire (自动做菜's look after themselves).</summary>
        public bool AnyStoveCooking()
        {
            long now = NowMs;
            return Stoves.Where((s, i) => !AutoStove[i]).Any(s => s.State(now) is StoveState.Cooking or StoveState.Burning);
        }

        public bool AnyTrayWaiting => Trays.Any(t => t != null && t.Value.q != Quality.Burnt && PendingCount(t.Value.dish) > 0);

        public int PendingCount(Recipe r) => Service.Pending().Count(x => x.plate.Dish.Id == r.Id);

        public int FreeTray() => System.Array.FindIndex(Trays, t => t == null);

        /// <summary>出锅 but not yet 装盘: the finished dish in each stove's wok (null = none), when it came out, and whether
        /// it was made of 优质. The stove is free again, but nothing new goes into its wok until this is plated.</summary>
        public readonly (Recipe dish, Quality q, long atMs, bool premium)?[] InWok = new (Recipe, Quality, long, bool)?[CookRules.StoveBlocks];

        /// <summary>自动装盘 (the player's switch): a finished dish goes onto a free tray by itself, AutoPlateMs after 出锅.</summary>
        public bool AutoPlate;
        public const int AutoPlateMs = 1200;

        /// <summary>装盘 happened: (stove, tray), for the cooking screen to fly the dish across.</summary>
        public event System.Action<int, int> Plated;

        public bool AnyWokDone => InWok.Where((w, i) => !AutoStove[i]).Any(w => w != null);

        /// <summary>出锅 by hand: judge and count; the finished dish stays in the wok until 装盘 (Plate). A bad portion that
        /// got past inspection is found now: the dish is lost (spoiled), nothing stays in the wok and nothing counts.</summary>
        public (Recipe dish, Quality q, string achievement, bool autoUnlocked, bool spoiled) TakeOut(Stove s)
        {
            var dish = s.Dish;
            bool premium = s.Premium, spoiled = s.Spoiled;
            var q = s.TakeOut(NowMs, byHand: true);
            if (spoiled)
            {
                Food.LostAtWok++;
                Service.Deliver(dish, Quality.Burnt, NowMs);   // counts as wasted
                return (dish, q, null, false, true);
            }
            string ach = null;
            if (q == Quality.Underdone && Achievements.Add("有点生")) ach = "有点生";
            if (q == Quality.Burnt && Achievements.Add("糊啦！")) ach = "糊啦！";
            bool auto = Book.RecordHandCooked(dish, q);
            if (Day.Phase == DayPhase.Service) Day.RecordServed(q);
            int k = Stoves.IndexOf(s);
            InWok[k] = (dish, q, NowMs, premium);
            WokByHand[k] = true;
            return (dish, q, ach, auto, false);
        }

        /// <summary>装盘: the finished dish in stove i's wok onto a free tray. False when there is nothing to plate or
        /// no tray is free.</summary>
        public bool Plate(int i)
        {
            if (InWok[i] == null) return false;
            int tray = FreeTray();
            if (tray < 0) return false;
            var (dish, q, _, premium) = InWok[i].Value;
            Trays[tray] = (dish, q, premium);
            TrayByHand[tray] = WokByHand[i];
            InWok[i] = null;
            Plated?.Invoke(i, tray);
            return true;
        }

        /// <summary>The stoves 自动做菜 is using: the dish on it cooks by itself, comes out at its time and goes onto a tray.</summary>
        public readonly bool[] AutoStove = new bool[CookRules.StoveBlocks];

        /// <summary>The stoves the player is putting a dish together in (the cooking screen says so): auto-cook leaves them.</summary>
        public readonly bool[] Preparing = new bool[CookRules.StoveBlocks];

        /// <summary>
        /// Per frame. 自动做菜 (《玩法与数值》02): once a dish has been cooked well by hand often enough, its orders go onto
        /// free stoves by themselves (open ones good enough for it, not one the player is filling), at most two at a time,
        /// while the storeroom has what it takes; each comes out at its ready time as auto-cook makes it and goes onto a
        /// free tray as soon as there is one (a bad portion that got past inspection is found then, and the dish is lost).
        /// With 自动装盘 on, the player's own dishes are plated a moment after 出锅 too.
        /// </summary>
        public void TickKitchen()
        {
            long now = NowMs;
            for (int i = 0; i < Stoves.Count; i++)
            {
                var s = Stoves[i];
                if (!AutoStove[i]) continue;
                if (s.Dish != null && now >= s.ReadyMs)
                {
                    var dish = s.Dish;
                    bool premium = s.Premium, spoiled = s.Spoiled;
                    var q = s.AutoTakeOut();
                    if (spoiled)
                    {
                        Food.LostAtWok++;
                        Service.Deliver(dish, Quality.Burnt, now);   // counts as wasted
                        AutoStove[i] = false;
                        continue;
                    }
                    if (Day.Phase == DayPhase.Service) Day.RecordServed(q);
                    Food.AutoCooked++;
                    InWok[i] = (dish, q, now, premium);
                    WokByHand[i] = false;
                }
                if (s.Dish == null && InWok[i] != null && Plate(i)) AutoStove[i] = false;
                else if (s.Dish == null && InWok[i] == null) AutoStove[i] = false;
            }
            if (Day.Phase == DayPhase.Service)
            {
                int busy = AutoStove.Count(a => a);
                while (busy < CookRules.MaxAutoStoves)
                {
                    var dish = OrdersAhead(forAuto: true).FirstOrDefault(r => Book.IsAuto(r) && Pantry.Has(r));
                    if (dish == null) break;
                    int k = Enumerable.Range(0, Stoves.Count).Where(j => !AutoStove[j] && !Preparing[j] && InWok[j] == null &&
                        Stoves[j].State(now) == StoveState.Idle && CookRules.CanCook(Stoves[j].Tier, dish.Difficulty)).DefaultIfEmpty(-1).First();
                    if (k < 0 || StartDish(k, dish, out _) != Stove.StartResult.Ok) break;
                    AutoStove[k] = true;
                    busy++;
                }
            }
            if (!AutoPlate) return;
            for (int i = 0; i < InWok.Length; i++)
                if (!AutoStove[i] && InWok[i] is { } w && now - w.atMs >= AutoPlateMs) Plate(i);
        }

        /// <summary>
        /// Tap a tray: carry the dish to the oldest table waiting for it. 糊菜 is thrown away. A dish
        /// nobody has ordered stays on the tray unless `discard` (a second tap) says to throw it out.
        /// Returns what happened, for the toast; `kept` is true when the dish is still on the tray.
        /// </summary>
        public (string msg, bool kept, bool served) ServeTray(int i, bool discard)
        {
            if (Trays[i] == null) return (null, false, false);
            var (dish, q, premium) = Trays[i].Value;
            bool byHand = TrayByHand[i];
            var target = Service.Pending().FirstOrDefault(x => x.plate.Dish.Id == dish.Id && (byHand || x.party.Script != "immortal"));
            if (q != Quality.Burnt && target.plate == null && !discard)
                return (Loc.F("还没有客人点{0}，先放着（再点一次倒掉）", dish.Name), true, false);
            Trays[i] = null;
            if (q == Quality.Burnt || target.plate == null)
            {
                Service.Deliver(dish, Quality.Burnt, NowMs);   // counts as wasted
                return (q == Quality.Burnt ? Loc.F("{0}糊了，倒掉重做", dish.Name) : Loc.F("{0}倒掉了", dish.Name), false, false);
            }
            Service.Serve(target.party, target.plate, q, NowMs, premium, byHand);
            return (Loc.F("{0}端给 {1} 号桌", dish.Name, target.party.Table + 1), false, true);
        }
    }
}
