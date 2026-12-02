using System;
using System.Collections.Generic;
using System.Linq;

namespace BianHe.Core
{
    public enum Review { Good, Normal, Bad }

    /// <summary>At the door → seated with the order in (Waiting) → Dining → Paid; or gone from the door, or gone angry. A
    /// 跑单客 goes from Dining to Running, then Paid (caught) or Escaped.</summary>
    public enum PartyState { AtDoor, Waiting, Dining, Paid, LeftAtDoor, LeftAngry, Running, Escaped }

    /// <summary>One portion a guest ordered; filled when a dish comes out of the kitchen.</summary>
    public class Plate
    {
        public Recipe Dish;
        public bool Served;
        public Quality Quality;
        public bool Premium;       // its main ingredients all 优质
        public bool ByHand;        // the chef cooked it (not 自动做菜)
        public bool Free;          // a remake: not on the bill
        public bool Replaced;      // sent back and made again: the remake is judged instead
    }

    public class Guest
    {
        public string Type;
        public readonly List<Plate> Plates = new();
        public Review? Review;
        public Review? Forced;     // the story's own review (第一关、第二关 are teaching levels)
        public bool Counts = true; // false: the emperor's attendant, who orders nothing and isn't counted or judged
        public string Reaction;    // 新菜反应 to a dish new to the shop's guests: welcome, confused or dislike
    }

    /// <summary>A group of guests (一桌客人) from the door to the bill.</summary>
    public class Party
    {
        public int Id;
        public string Type;
        public string Script;      // the story's table (ch1, ch2, regular_1 …, immortal, emperor); null: an ordinary one
        public readonly List<Guest> Guests = new();
        public PartyState State;
        public int Table = -1;
        public long ArrivedMs, OrderedMs, PatienceMs, DiningEndsMs, RunUntilMs;
        public bool Late;          // 催单: patience ran out before everything was served
        public bool Waived;        // the story let the 催单 go (it doesn't lower the reviews)
        public bool Shared;        // 整桌合点: the table's dishes are shared, each guest judged on one drawn from them
        public bool Runner;        // a 跑单客: gets up and makes for the door without paying
        public bool Explained;     // told how long it will be (耐心 +10 s, once)
        public bool WaitsForTable; // never gives up at the door (the emperor: a table is kept for him)
        public bool Recommended;   // a 小二 recommended their dishes by their taste
        public int Bill, Xp;

        public IEnumerable<Guest> Counted => Guests.Where(g => g.Counts);
        public IEnumerable<Plate> Plates => Guests.SelectMany(g => g.Plates);
        public int HardestDifficulty => Plates.Any() ? Plates.Max(p => p.Dish.Difficulty) : 1;
        public bool AllServed => Plates.All(p => p.Served);
        public long WaitedMs(long now) => now - OrderedMs;
        public long LeaveAtMs => OrderedMs + PatienceMs + ServiceRules.LeaveAfterLateMs;
        public bool Done => State is PartyState.Paid or PartyState.LeftAngry or PartyState.LeftAtDoor or PartyState.Escaped;
    }

    /// <summary>
    /// A table the day has to bring in (the story's, a regular's visit, the 仙人, a 跑单客, the emperor): who and how
    /// many, when (AtMs after opening; else at the next arrival), whether it is outside the day's plan, and what they
    /// order (Order; null: they choose as anyone would).
    /// </summary>
    public class PartyPlan
    {
        public string Type = "worker";
        public int Size = 1;
        public string Script;
        public long? AtMs;
        public bool Runner, OutsideCap, WaitsForTable;
        public int Attendants;                       // come along, order nothing, aren't counted (the emperor's)
        public Func<Party, List<Recipe>> Order;
    }

    /// <summary>
    /// Numbers from 《玩法与数值》03 and rules.service in the design data: patience, dining time,
    /// review odds and modifiers, experience per guest.
    /// </summary>
    public static class ServiceRules
    {
        public const long DoorWaitMs = 10_000;
        public const long LeaveAfterLateMs = 20_000;
        public const long ExplainWaitMs = 10_000;

        /// <summary>耐心 = 基础 (by the hardest dish: 45/55/70 s) + 8 s per extra guest. Longer than the design data's
        /// 25/35/45 + 5 (rules.service.patience; the user, 2026-12-01, after a playtest: "30s挺紧急的"): three workers on
        /// simple dishes wait 61 s, not 35. A late table leaves 20 s after (the data: 15).</summary>
        public static long PatienceMs(int hardestDifficulty, int guests) =>
            (hardestDifficulty switch { 1 => 45_000, 2 => 55_000, _ => 70_000 }) + 8_000L * Math.Max(0, guests - 1);

        /// <summary>用餐时长 by the hardest dish: 10/15/20 s (the design data's 30/40/50; the user, 2026-12-01, after playtests:
        /// "他们咋吃这么久啊", then "吃饭速度再快几秒最好").</summary>
        public static long DiningMs(int hardestDifficulty) => hardestDifficulty switch { 1 => 10_000, 2 => 15_000, _ => 20_000 };

        public static (double good, double normal, double bad) BaseOdds(Quality q) => q switch
        {
            Quality.Immortal => (1.0, 0.0, 0.0),
            Quality.Perfect => (0.70, 0.25, 0.05),
            Quality.Good => (0.60, 0.35, 0.05),
            Quality.Underdone => (0.20, 0.40, 0.40),
            _ => (0.0, 0.20, 0.80),
        };

        /// <summary>
        /// Applies percentage-point modifiers to 好评: a bonus is taken from 一般 first, then 差评; a
        /// penalty moves to 一般. Every column stays within 0–1.
        /// </summary>
        public static (double good, double normal, double bad) Modify((double good, double normal, double bad) o, double goodPp)
        {
            double d = goodPp / 100.0;
            if (d >= 0)
            {
                d = Math.Min(d, o.normal + o.bad);
                double fromNormal = Math.Min(d, o.normal);
                return (o.good + d, o.normal - fromNormal, o.bad - (d - fromNormal));
            }
            double take = Math.Min(-d, o.good);
            return (o.good - take, o.normal + take, o.bad);
        }

        public static Review Draw((double good, double normal, double bad) o, double roll) =>
            roll < o.good ? Review.Good : roll < o.good + o.normal ? Review.Normal : Review.Bad;

        /// <summary>降一档: 好评→一般, 一般→差评, 差评 stays.</summary>
        public static Review ShiftDown(Review r) => r == Review.Good ? Review.Normal : Review.Bad;

        public static int Xp(Review r) => r switch { Review.Good => 6, Review.Normal => 4, _ => 2 };

        public static string Name(Review r) => r switch { Review.Good => Loc.T("好评"), Review.Normal => Loc.T("一般"), _ => Loc.T("差评") };

        /// <summary>口味合心意: the dish hits a preference (temperature counts) and no avoided tag.</summary>
        public static bool TasteMatch(Recipe r, CustomerProfile p) =>
            (p.Prefer.Contains(r.Temperature) || r.TasteTags.Any(p.Prefer.Contains)) && !r.TasteTags.Any(p.Avoid.Contains);

        public static bool Avoided(Recipe r, CustomerProfile p) => r.TasteTags.Any(p.Avoid.Contains);

        /// <summary>
        /// 新菜反应 (rules.new_dish_reaction) for the first 20 portions of a dish from later times: 欢迎 65% (counts as 好评),
        /// 疑惑 25% (一般), 不喜欢 10% (差评); 完美 +5, 仙味 +20, 次等 −15 to 欢迎, and 糊菜 is always 不喜欢; recommended to a
        /// guest whose taste it suits +5, to one who avoids it −10; 欢迎 never under 51%. It replaces the ordinary modifiers.
        /// </summary>
        public static (double good, double normal, double bad) NovelOdds(NovelRules n, Quality q, bool recommended, bool suits, bool avoided)
        {
            if (q == Quality.Burnt) return (0, 0, 1);
            double pp = q switch { Quality.Perfect => n.Perfect, Quality.Immortal => n.Immortal, Quality.Underdone => n.Underdone, _ => 0 };
            if (recommended && suits) pp += n.RecommendedMatch;
            if (recommended && avoided) pp += n.RecommendedAvoided;
            var o = Modify((n.Welcome, n.Confused, n.Dislike), pp);
            if (o.good < n.MinWelcome)
            {
                double need = n.MinWelcome - o.good, fromNormal = Math.Min(need, o.normal);
                o = (n.MinWelcome, o.normal - fromNormal, Math.Max(0, o.bad - (need - fromNormal)));
            }
            return o;
        }
    }

    /// <summary>
    /// 营业中的客人: arrivals at the stage's pace, seating, ordering, patience, dining, the bill and the
    /// reviews. Pure logic; time comes in from the caller and randomness from the given Random.
    /// Who comes (the design's customer mix, as in 《经营数值核算》): 普通工人 from 一级①; from 一级② 妇女与儿童 (a woman
    /// alone, two women, or a mother with one or two children); 国子监学生 once 第二关 is done. Students, and women
    /// who come two or with children, order for the whole table (整桌合点). The story adds tables of its own (PartyPlan).
    /// </summary>
    public class Service
    {
        public readonly List<Party> Parties = new();
        public readonly List<string> Log = new();
        public event Action<Party, string> Notice;
        /// <summary>A party has paid (its bill is set).</summary>
        public event Action<Party> Paid;
        /// <summary>A party sat down and gave its order.</summary>
        public event Action<Party> Seated;
        /// <summary>A plate was set before its guest.</summary>
        public event Action<Party, Plate> PlateServed;
        /// <summary>A table's patience ran out (催单).</summary>
        public event Action<Party> WentLate;
        /// <summary>A 跑单客 got up and is heading out without paying: a 小二 must be sent after him in time (Chase).</summary>
        public event Action<Party> RunawayStarted;
        /// <summary>A 跑单客 got away (true) or was brought back and paid (false).</summary>
        public event Action<Party, bool> RunawayEnded;
        /// <summary>A party gave up and went without eating (no table at the door, waited too long, or sent away).</summary>
        public event Action<Party> Left;

        /// <summary>Can the kitchen still make this dish after the ones listed (the party's orders so far), and after every
        /// order already waiting for it? Null: always (no storeroom).</summary>
        public Func<Recipe, IReadOnlyList<Recipe>, bool> CanOffer;

        /// <summary>国子监学生 come (第二关 is done).</summary>
        public bool StudentsOpen;

        /// <summary>How often a 小二 steers a guest to a dish that suits their taste (2 级 70%, 3 级 90%; none without one).</summary>
        public double RecommendAccuracy;

        /// <summary>A 跑单客's head start: a 小二 sent after him within this catches him.</summary>
        public long RunawayWindowMs = 5_000;

        /// <summary>A 跑单客 is chased without being told to (after three caught by hand).</summary>
        public bool AutoChase;

        /// <summary>新菜反应: how many portions of each dish from later times have been judged so far (kept by the
        /// session across days), and the rules.</summary>
        public Dictionary<string, int> NovelServed = new();
        public NovelRules Novel = new();

        readonly GameData data;
        readonly Random rng;
        readonly Random seatRng;              // which free table a party takes (its own, so the guests' draws keep their order)
        StageInfo stage;
        readonly List<int> tables = new();   // the tables guests may sit at (0-based), filled in this order
        readonly List<PartyPlan> plans = new();
        List<Recipe> menu;
        int planned, arrived;
        long nextArrivalMs, openedMs;
        double reputation;
        int nextId = 1;

        // day totals
        public int GuestsArrived => arrived;
        public int Planned => planned;
        public int Revenue, Xp, GuestsPaid, GuestsLeft, Good, Normal, Bad, Wasted, OnTime, Escaped, Caught;

        public Service(GameData data, Random rng, Random seating = null)
        {
            this.data = data;
            this.rng = rng;
            seatRng = seating ?? new Random();
        }

        /// <summary>The day opens with the first n tables of the shop (no more than the stage's cap).</summary>
        public void StartDay(long nowMs, StageInfo stageInfo, int tablesInShop, IEnumerable<Recipe> openMenu, double reputationFactor) =>
            StartDay(nowMs, stageInfo, Enumerable.Range(0, Math.Max(1, Math.Min(stageInfo.TableCap, tablesInShop))), openMenu, reputationFactor);

        /// <summary>The day opens with these tables (0-based: the shop's D_Table_&lt;t+1&gt;), the ones bought and open.</summary>
        public void StartDay(long nowMs, StageInfo stageInfo, IEnumerable<int> openTables, IEnumerable<Recipe> openMenu, double reputationFactor,
                             int? visitorCap = null)
        {
            stage = stageInfo;
            tables.Clear();
            tables.AddRange(openTables.Distinct().OrderBy(t => t));
            if (tables.Count == 0) tables.Add(0);
            menu = openMenu.ToList();
            reputation = reputationFactor;
            planned = (int)Math.Floor((visitorCap ?? stageInfo.VisitorCap) * reputationFactor);
            arrived = 0;
            Parties.Clear();
            Revenue = Xp = GuestsPaid = GuestsLeft = Good = Normal = Bad = Wasted = OnTime = Escaped = Caught = 0;
            openedMs = nowMs;
            nextArrivalMs = nowMs + 4_000;   // the first group shows up right after opening
        }

        /// <summary>The story's tables for today, brought in as they fall due (added after StartDay).</summary>
        public void Plan(PartyPlan p) => plans.Add(p);

        /// <summary>None more of the day's own arrivals (a recording's tables only: GameFlow -eatclose).</summary>
        public void EndArrivals() => planned = arrived;

        /// <summary>Tables still to come today by plan.</summary>
        public IReadOnlyList<PartyPlan> Plans => plans;

        /// <summary>The tables guests may sit at today (0-based).</summary>
        public IReadOnlyList<int> Tables => tables;

        /// <summary>A table bought while the shop is open takes guests from now on (the next group at the door sits there).</summary>
        public void OpenTable(int t)
        {
            if (tables.Contains(t)) return;
            tables.Add(t);
            tables.Sort();
        }

        public bool AllDone => Parties.All(p => p.Done);
        public int SeatedParties => Parties.Count(p => p.State is PartyState.Waiting or PartyState.Dining);

        /// <summary>Guests in the seats now (ordering, waiting or eating; not those at the door): 仙家密法 counts them.</summary>
        public int SeatedGuests => Parties.Where(p => p.State is PartyState.Waiting or PartyState.Dining).Sum(p => p.Counted.Count());

        public double GoodRate => Good + Normal + Bad == 0 ? 1.0 : (double)Good / (Good + Normal + Bad);

        /// <summary>Plates still to cook, oldest order first.</summary>
        public IEnumerable<(Party party, Plate plate)> Pending() =>
            Parties.Where(p => p.State == PartyState.Waiting).OrderBy(p => p.OrderedMs)
                .SelectMany(p => p.Plates.Where(pl => !pl.Served).Select(pl => (p, pl)));

        public void Tick(long now, bool doorOpen)
        {
            // the story's timed tables (the emperor, a 跑单客 …), then the day's arrivals at the stage's pace
            foreach (var plan in plans.Where(pl => pl.AtMs is { } at && now >= openedMs + at).ToList())
            {
                plans.Remove(plan);
                if (doorOpen) SpawnParty(now, plan);
            }
            if (doorOpen && arrived < planned && now >= nextArrivalMs)
            {
                var plan = plans.FirstOrDefault(pl => pl.AtMs == null);
                if (plan != null) plans.Remove(plan);
                SpawnParty(now, plan);
                double mean = stage.ArrivalIntervalMs / Math.Max(0.6, reputation);
                nextArrivalMs = now + (long)(mean * (0.7 + 0.6 * rng.NextDouble()));
            }

            foreach (var p in Parties.ToList())
            {
                switch (p.State)
                {
                    case PartyState.AtDoor:
                        int free = FreeTable(p);
                        if (free >= 0) Seat(p, free, now);
                        else if (!p.WaitsForTable && now - p.ArrivedMs > ServiceRules.DoorWaitMs)
                        {
                            p.State = PartyState.LeftAtDoor;
                            GuestsLeft += p.Counted.Count();
                            Say(p, Loc.T("没有空桌，走了"));
                            Left?.Invoke(p);
                        }
                        break;
                    case PartyState.Waiting:
                        if (!p.Late && p.WaitedMs(now) > p.PatienceMs)
                        {
                            p.Late = true;
                            Say(p, Loc.T("催单了！"));
                            WentLate?.Invoke(p);
                        }
                        if (p.State == PartyState.Waiting && now > p.LeaveAtMs)
                        {
                            p.State = PartyState.LeftAngry;
                            GuestsLeft += p.Counted.Count();
                            Wasted += p.Plates.Count(pl => pl.Served);
                            Say(p, Loc.T("等不及，离店了"));
                            Left?.Invoke(p);
                        }
                        break;
                    case PartyState.Dining:
                        if (now >= p.DiningEndsMs) Checkout(p, now);
                        break;
                    case PartyState.Running:
                        if (AutoChase && Chaser?.Invoke(p) == true) Chase(p);
                        else if (now > p.RunUntilMs) GetAway(p);
                        break;
                }
            }
        }

        /// <summary>Who can be sent after a 跑单客 (a 小二 free to run): asked when he is chased automatically.</summary>
        public Func<Party, bool> Chaser;

        /// <summary>A party comes in at once (if the day's plan has room left): for the shop's photographs.</summary>
        public void ArriveNow(long nowMs)
        {
            if (stage != null && arrived < planned) SpawnParty(nowMs);
        }

        /// <summary>For the demo recording: a party comes in at once having chosen these dishes, one list for each guest.
        /// type "family": a woman and, after her, children.</summary>
        public void ArriveWith(long nowMs, IEnumerable<IEnumerable<Recipe>> guests, string type = "worker")
        {
            var profile = data.Profiles.TryGetValue(type, out var pf) ? pf : data.Profiles["worker"];
            var party = new Party { Id = nextId++, Type = profile.Id, ArrivedMs = nowMs, State = PartyState.AtDoor };
            foreach (var dishes in guests)
            {
                var g = new Guest { Type = profile.Id == "family" && party.Guests.Count > 0 ? "child" : profile.Id };
                g.Plates.AddRange(dishes.Select(d => new Plate { Dish = d }));
                party.Guests.Add(g);
            }
            party.Shared = profile.Id == "student" || (profile.Id == "family" && party.Guests.Count > 1);
            arrived += party.Guests.Count;
            planned = Math.Max(planned, arrived);
            Parties.Add(party);
            Say(party, Loc.F("{0} 位{1}进门", party.Guests.Count, profile.Name));
        }

        /// <summary>No more guests today than have come already (the hall video's last minute).</summary>
        public void CloseDoor() => planned = Math.Min(planned, arrived);

        /// <summary>A free table for this party, any of them (guests sit where they like: the user's ask, 2026-11-28); the
        /// emperor, kept waiting for one, goes first when one frees.</summary>
        int FreeTable(Party who)
        {
            if (!who.WaitsForTable && Parties.Any(o => o != who && o.WaitsForTable && o.State == PartyState.AtDoor)) return -1;
            var free = tables.Where(t => !Parties.Any(p => p.Table == t && p.State is PartyState.Waiting or PartyState.Dining or PartyState.Running)).ToList();
            return free.Count == 0 ? -1 : free.Count == 1 ? free[0] : free[seatRng.Next(free.Count)];
        }

        /// <summary>Who comes in: 普通工人 40%, 妇女与儿童 30% (from 一级②), 国子监学生 30% (after 第二关), out of those who come yet.</summary>
        string PickType()
        {
            bool women = data.Profiles.ContainsKey("family") && data.Profiles.ContainsKey("child") && data.StageIndex(stage.Id) >= data.StageIndex("1_2");
            bool students = StudentsOpen && data.Profiles.ContainsKey("student");
            if (!women && !students) return "worker";
            double w = 0.40, f = women ? 0.30 : 0, s = students ? 0.30 : 0, roll = rng.NextDouble() * (w + f + s);
            return roll < w ? "worker" : roll < w + f ? "family" : "student";
        }

        /// <summary>Who sits at the table: workers 2–4 (mostly 3), students 2–4 (mostly 4), and of 妇女与儿童 a woman alone
        /// 35%, two women 30%, a mother and a child 25%, a mother and two children 10%.</summary>
        List<CustomerProfile> Members(string type, int? size)
        {
            var p = data.Profiles[type];
            if (type == "family")
            {
                var child = data.Profiles["child"];
                if (size is { } n) return Enumerable.Range(0, n).Select(i => i == 0 ? p : child).ToList();
                double r = rng.NextDouble();
                return r < 0.35 ? new List<CustomerProfile> { p } : r < 0.65 ? new List<CustomerProfile> { p, p }
                     : r < 0.90 ? new List<CustomerProfile> { p, child } : new List<CustomerProfile> { p, child, child };
            }
            int count = size ?? (type == "student" ? rng.NextDouble() switch { < 0.15 => 2, < 0.40 => 3, _ => 4 }
                                                   : rng.NextDouble() switch { < 0.25 => 2, < 0.75 => 3, _ => 4 });
            return Enumerable.Repeat(p, count).ToList();
        }

        Party SpawnParty(long now, PartyPlan plan = null)
        {
            string type = plan?.Type ?? PickType();
            if (!data.Profiles.ContainsKey(type)) type = "worker";
            var members = Members(type, plan?.Size);
            var lead = data.Profiles[type];
            int room = planned - arrived;
            if (plan == null || !plan.OutsideCap)
            {
                if (members.Count > room) members = members.Take(Math.Max(1, room)).ToList();
            }
            else planned += members.Count;   // outside the day's plan: the plan grows by them
            var party = new Party
            {
                Id = nextId++, Type = lead.Id, ArrivedMs = now, State = PartyState.AtDoor, Script = plan?.Script,
                Runner = plan?.Runner ?? false, WaitsForTable = plan?.WaitsForTable ?? false,
            };
            arrived += members.Count;
            bool shared = type == "student" || (type == "family" && members.Count > 1);
            bool ok;
            if (plan?.Order != null)
            {
                foreach (var m in members) party.Guests.Add(new Guest { Type = m.Id });
                var dishes = plan.Order(party) ?? new List<Recipe>();
                Hand(party, dishes);
                party.Shared = shared;
                ok = dishes.Count > 0;
            }
            else if (shared) ok = OrderShared(party, members);
            else
            {
                var ordered = new List<Recipe>();   // the party's orders so far: the kitchen has to make those too
                foreach (var m in members)
                {
                    var g = Order(m, ordered, party);
                    if (g == null) continue;
                    party.Guests.Add(g);
                    ordered.AddRange(g.Plates.Select(pl => pl.Dish));
                }
                ok = party.Guests.Count > 0;
                int none = members.Count - party.Guests.Count;   // nothing left they could have: they go again at once
                if (ok && none > 0)
                {
                    GuestsLeft += none;
                    Parties.Add(party);
                    Say(party, Loc.F("{0} 位{1}进门，{2} 位没有能吃的，走了", members.Count, lead.Name, none));
                    return party;
                }
            }
            for (int i = 0; plan != null && i < plan.Attendants; i++) party.Guests.Add(new Guest { Type = type, Counts = false });
            if (!ok)
            {
                GuestsLeft += members.Count;
                Say(party, Loc.F("{0} 位{1}进门，没有能做的菜了，走了", members.Count, lead.Name));
                return null;
            }
            Parties.Add(party);
            Say(party, Loc.F("{0} 位{1}进门", members.Count, lead.Name));
            return party;
        }

        /// <summary>Sets a table's dishes down round its guests (who ate what, for the hall), the first guest first.</summary>
        static void Hand(Party p, IList<Recipe> dishes)
        {
            var eaters = p.Guests.Where(g => g.Counts).ToList();
            foreach (var g in eaters) g.Plates.Clear();
            for (int k = 0; k < dishes.Count; k++) eaters[k % eaters.Count].Plates.Add(new Plate { Dish = dishes[k] });
        }

        /// <summary>A guest with a 小二 who recommends by taste is steered to what suits them, as often as he gets it right.</summary>
        bool Steered(Party p)
        {
            if (RecommendAccuracy <= 0 || rng.NextDouble() >= RecommendAccuracy) return false;
            p.Recommended = true;
            return true;
        }

        double Weight(Recipe r, CustomerProfile profile) => (ServiceRules.TasteMatch(r, profile) ? 2.0 : 1.0) *
                                                              (r.SuggestedGroups.Contains(profile.Id) ? 1.5 : 1.0);

        /// <summary>
        /// 各点各的: each guest picks a dish within budget that the kitchen can still make (after `ordered`, the party's
        /// orders so far), favouring ones that suit their taste; if one portion is short of 90% of their appetite and
        /// money allows, they add the cheapest such dish. Null when nothing on the menu can be made any more.
        /// </summary>
        Guest Order(CustomerProfile profile, List<Recipe> ordered, Party party = null)
        {
            bool Can(Recipe r, params Recipe[] more) => CanOffer == null || CanOffer(r, ordered.Concat(more).ToList());
            var open = menu.Where(r => Can(r)).ToList();
            if (open.Count == 0) return null;
            var g = new Guest { Type = profile.Id };
            int budget = profile.BudgetWen * 100;
            var affordable = open.Where(r => r.Price <= budget).ToList();
            if (affordable.Count == 0) affordable = open.OrderBy(r => r.Price).Take(1).ToList();
            if (party != null && affordable.Any(r => ServiceRules.TasteMatch(r, profile)) && Steered(party))
                affordable = affordable.Where(r => ServiceRules.TasteMatch(r, profile)).ToList();
            var pick = WeightedPick(affordable, r => Weight(r, profile));
            g.Plates.Add(new Plate { Dish = pick });
            var cheapest = affordable.Where(r => Can(r, pick)).OrderBy(r => r.Price).FirstOrDefault();
            if (cheapest != null && pick.Satiety < 0.9 * profile.TargetSatiety && pick.Price + cheapest.Price <= budget)
                g.Plates.Add(new Plate { Dish = cheapest });
            return g;
        }

        /// <summary>
        /// 整桌合点 (rules.service.shared_order_plates_ratio): three quarters of a plate a head, at least one (2 people 2, 3
        /// people 2, 4 people 3), out of the table's money together, by the lead guest's taste and what none of them
        /// avoid, different dishes where it can; one more if that leaves them short of 90% of their appetite.
        /// </summary>
        bool OrderShared(Party party, List<CustomerProfile> members)
        {
            foreach (var m in members) party.Guests.Add(new Guest { Type = m.Id });
            var lead = members[0];
            int n = Math.Max(1, (int)Math.Floor(0.75 * members.Count + 0.5));
            int budget = members.Sum(m => m.BudgetWen) * 100;
            int appetite = members.Sum(m => m.TargetSatiety);
            var picks = new List<Recipe>();
            bool Can(Recipe r) => CanOffer == null || CanOffer(r, picks);
            bool Kept(Recipe r) => !members.Any(m => ServiceRules.Avoided(r, m));
            bool steer = menu.Any(r => ServiceRules.TasteMatch(r, lead)) && Steered(party);
            for (int i = 0; i < n; i++)
            {
                int left = budget - picks.Sum(p => p.Price);
                var open = menu.Where(r => Can(r) && r.Price <= left).ToList();
                if (open.Count == 0 && picks.Count == 0) open = menu.Where(Can).OrderBy(r => r.Price).Take(1).ToList();
                if (open.Count == 0) break;
                var fit = open.Where(Kept).ToList();
                if (fit.Count > 0) open = fit;
                if (steer && open.Any(r => ServiceRules.TasteMatch(r, lead))) open = open.Where(r => ServiceRules.TasteMatch(r, lead)).ToList();
                picks.Add(WeightedPick(open, r => Weight(r, lead) * (picks.Contains(r) ? 0.4 : 1.0)));
            }
            if (picks.Count == 0) return false;
            if (picks.Sum(r => r.Satiety) < 0.9 * appetite)
            {
                int left = budget - picks.Sum(p => p.Price);
                var more = menu.Where(r => Can(r) && r.Price <= left && Kept(r)).OrderByDescending(r => (double)r.Satiety / Math.Max(1, r.Price)).FirstOrDefault();
                if (more != null) picks.Add(more);
            }
            Hand(party, picks);
            party.Shared = true;
            return true;
        }

        Recipe WeightedPick(List<Recipe> items, Func<Recipe, double> weight)
        {
            double total = items.Sum(weight), roll = rng.NextDouble() * total;
            foreach (var r in items)
            {
                roll -= weight(r);
                if (roll <= 0) return r;
            }
            return items[^1];
        }

        void Seat(Party p, int table, long now)
        {
            p.Table = table;
            p.State = PartyState.Waiting;
            p.OrderedMs = now;   // the chef takes the order as they sit down
            p.PatienceMs = ServiceRules.PatienceMs(p.HardestDifficulty, p.Counted.Count());
            Say(p, Loc.F("{0} 号桌点了 {1}", table + 1, OrderText(p)));
            Seated?.Invoke(p);
        }

        /// <summary>"菜面×3、胡饼×2": what a table ordered.</summary>
        public static string OrderText(Party p)
        {
            var dishes = p.Plates.Where(pl => !pl.Replaced).GroupBy(pl => pl.Dish.Name)
                .Select(gr => gr.Count() > 1 ? $"{gr.Key}{(Loc.English ? " x" : "×")}{gr.Count()}" : gr.Key);
            return string.Join(Loc.T("、"), dishes);
        }

        /// <summary>The story changes a seated table's order (what the chef recommended and they took): the order is taken
        /// afresh now, patience from now.</summary>
        public void SetOrder(Party p, IList<Recipe> dishes, long now, bool? shared = null)
        {
            Hand(p, dishes);
            if (shared is { } s) p.Shared = s;
            p.OrderedMs = now;
            p.Late = false;
            p.PatienceMs = ServiceRules.PatienceMs(p.HardestDifficulty, p.Counted.Count());
            if (p.Table >= 0) Say(p, Loc.F("{0} 号桌点了 {1}", p.Table + 1, OrderText(p)));
        }

        /// <summary>
        /// One more plate for a table: added to the order (加点: on the bill, patience counted afresh for it), or a remake
        /// for a guest whose dish didn't suit (free; the guest is judged on the remake). A table already eating waits for it.
        /// </summary>
        public Plate AddPlate(Party p, Recipe dish, long now, Guest guest = null, Plate remakes = null)
        {
            guest ??= p.Counted.First();
            var plate = new Plate { Dish = dish, Free = remakes != null };
            if (remakes != null) remakes.Replaced = true;
            guest.Plates.Add(plate);
            if (p.State is PartyState.Dining or PartyState.Waiting)
            {
                if (p.State == PartyState.Dining) p.State = PartyState.Waiting;
                p.OrderedMs = now;
                p.Late = false;
                p.PatienceMs = ServiceRules.PatienceMs(dish.Difficulty, 1);
            }
            return plate;
        }

        /// <summary>A seated table gets up and goes without eating or paying (the story sends them away).</summary>
        public void Leave(Party p)
        {
            if (p.Done) return;
            p.State = PartyState.LeftAngry;
            GuestsLeft += p.Counted.Count();
            Wasted += p.Plates.Count(pl => pl.Served);
            Say(p, Loc.T("客人走了"));
            Left?.Invoke(p);
        }

        /// <summary>说明等待: telling a table how long it will be buys 10 s of patience, once.</summary>
        public bool ExplainWait(Party p)
        {
            if (p.Explained || p.State != PartyState.Waiting) return false;
            p.Explained = true;
            p.PatienceMs += ServiceRules.ExplainWaitMs;
            return true;
        }

        /// <summary>
        /// A dish came out of the stove. It goes to the oldest waiting plate of that recipe. 糊菜 is
        /// thrown away for a remake (never served here); a dish nobody ordered is wasted.
        /// </summary>
        public bool Deliver(Recipe dish, Quality q, long now, bool premium = false, bool byHand = false)
        {
            if (q == Quality.Burnt) { Wasted++; return false; }
            var target = Pending().FirstOrDefault(x => x.plate.Dish.Id == dish.Id);
            if (target.plate == null) { Wasted++; return false; }
            Serve(target.party, target.plate, q, now, premium, byHand);
            return true;
        }

        /// <summary>One plate set before its guest; the party starts eating once everything is on the table.</summary>
        public void Serve(Party p, Plate plate, Quality q, long now, bool premium = false, bool byHand = false)
        {
            plate.Served = true;
            plate.Quality = q;
            plate.Premium = premium;
            plate.ByHand = byHand;
            if (p.State == PartyState.Waiting && p.AllServed)
            {
                p.State = PartyState.Dining;
                p.DiningEndsMs = Math.Max(p.DiningEndsMs, now + ServiceRules.DiningMs(p.HardestDifficulty));
                Say(p, Loc.F("{0} 号桌菜上齐了，开吃", p.Table + 1));
            }
            PlateServed?.Invoke(p, plate);
        }

        /// <summary>Done eating: an ordinary table pays; a 跑单客 gets up and heads for the door.</summary>
        void Checkout(Party p, long now)
        {
            if (p.Runner)
            {
                p.State = PartyState.Running;
                p.RunUntilMs = now + RunawayWindowMs;
                Say(p, Loc.F("{0} 号桌有客人没结账就往外走！", p.Table + 1));
                RunawayStarted?.Invoke(p);
                return;
            }
            Settle(p, null);
        }

        /// <summary>A 小二 sent after a 跑单客 in time brings him back: he pays the bill and is judged 差评 (2 经验).</summary>
        public bool Chase(Party p)
        {
            if (p.State != PartyState.Running) return false;
            Caught++;
            Settle(p, Review.Bad);
            RunawayEnded?.Invoke(p, false);
            return true;
        }

        /// <summary>Nobody went after him: no money for the meal, the food used is gone, 0 经验.</summary>
        void GetAway(Party p)
        {
            p.State = PartyState.Escaped;
            Escaped += p.Counted.Count();
            Say(p, Loc.T("客人已经走远了，这一单没收到钱"));
            RunawayEnded?.Invoke(p, true);
        }

        /// <summary>The bill and the reviews: each guest judged once on their own plate (the worst if two), or at a shared
        /// table on one drawn from it; dishes from later times by 新菜反应 for their first 20 portions.</summary>
        void Settle(Party p, Review? all)
        {
            var table = p.Plates.Where(pl => !pl.Replaced).ToList();
            foreach (var g in p.Counted)
            {
                var profile = data.Profiles.TryGetValue(g.Type, out var gp) ? gp : data.Profiles[p.Type];
                var own = g.Plates.Where(pl => !pl.Replaced).ToList();
                var plate = p.Shared || own.Count == 0 ? table[rng.Next(table.Count)] : own.OrderBy(pl => QualityRank(pl.Quality)).First();
                Review r;
                if (all is { } a) r = a;
                else if (g.Forced is { } f) r = f;
                else
                {
                    if (plate.Dish.IsNovel && NovelCount(plate.Dish) < Novel.Portions)
                    {
                        var o = ServiceRules.NovelOdds(Novel, plate.Quality, p.Recommended, ServiceRules.TasteMatch(plate.Dish, profile), ServiceRules.Avoided(plate.Dish, profile));
                        r = ServiceRules.Draw(o, rng.NextDouble());
                        g.Reaction = r == Review.Good ? "welcome" : r == Review.Normal ? "confused" : "dislike";
                    }
                    else
                    {
                        var mine = p.Shared ? table : own;
                        double pp = mine.Any(pl => ServiceRules.TasteMatch(pl.Dish, profile)) ? 15 : 0;   // 合心意 +15, once
                        if (plate.Premium) pp += data.Procurement.PremiumGoodPp;                           // 主料全用优质 +10
                        r = ServiceRules.Draw(ServiceRules.Modify(ServiceRules.BaseOdds(plate.Quality), pp), rng.NextDouble());
                    }
                    if (p.Late && !p.Waived) r = ServiceRules.ShiftDown(r);
                }
                g.Review = r;
                p.Xp += ServiceRules.Xp(r);
                if (r == Review.Good) Good++; else if (r == Review.Normal) Normal++; else Bad++;
            }
            foreach (var pl in table.Where(pl => pl.Dish.IsNovel)) NovelServed[pl.Dish.Id] = NovelCount(pl.Dish) + 1;
            p.Bill = p.Plates.Where(pl => !pl.Free).Sum(pl => pl.Dish.Price);
            p.State = PartyState.Paid;
            Revenue += p.Bill;
            Xp += p.Xp;
            int counted = p.Counted.Count();
            GuestsPaid += counted;
            if (!p.Late) OnTime += counted;
            int good = p.Counted.Count(g => g.Review == Review.Good);
            Say(p, Loc.F("{0} 号桌结账 {1} 文 · 好评 {2}/{3} · 经验 +{4}", p.Table + 1, p.Bill / 100, good, counted, p.Xp));
            Paid?.Invoke(p);
        }

        int NovelCount(Recipe r) => NovelServed.TryGetValue(r.Id, out var n) ? n : 0;

        static int QualityRank(Quality q) => q switch
        {
            Quality.Burnt => 0, Quality.Underdone => 1, Quality.Good => 2, Quality.Perfect => 3, _ => 4,
        };

        void Say(Party p, string msg)
        {
            Log.Add(msg);
            Notice?.Invoke(p, msg);
        }
    }
}
