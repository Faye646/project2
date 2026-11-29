using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BianHe.Core
{
    /// <summary>新菜反应 (rules.new_dish_reaction): the odds for a dish from later times over its first portions, in
    /// percentage points on 欢迎.</summary>
    public class NovelRules
    {
        public int Portions = 20;
        public double Welcome = 0.65, Confused = 0.25, Dislike = 0.10, MinWelcome = 0.51;
        public double Perfect = 5, Immortal = 20, Underdone = -15, RecommendedMatch = 5, RecommendedAvoided = -10;
    }

    /// <summary>
    /// 店小二 (rules.economy.waiters, rules.service.waiter_levels; 《玩法与数值》05): the first joins once 第二关 is done and
    /// starts the next business day, free; each after him costs 60 文 to take on; 300 / 600 / 900 文 a month (10 days) by
    /// level, paid at the closing of days 10, 20, 30 …; 2 级 from 二级 after 5 days' work (150 文), 3 级 from 四级 once he
    /// has learnt to bargain (500 文). 2 级 recommends by taste (right about 70%, 3 级 90%), serves 10% (3 级 20%) faster
    /// and learns to bargain by watching the chef do it three times.
    /// </summary>
    public class StaffRules
    {
        public int FirstRecruitFee, RecruitFee = 6000, MonthDays = 10, TablesPerWaiter = 3, BargainWinsToLearn = 3;
        public readonly Dictionary<int, int> Wage = new() { [1] = 30000, [2] = 60000, [3] = 90000 };   // a month, 1/100 文
        public int Level2Fee = 15000, Level2Days = 5, Level3Fee = 50000;
        public string Level2Stage = "2", Level3Stage = "4";
        public readonly Dictionary<int, double> ServeSpeed = new() { [1] = 0, [2] = 0.1, [3] = 0.2 };
        public readonly Dictionary<int, double> Accuracy = new() { [1] = 0, [2] = 0.7, [3] = 0.9 };
    }

    /// <summary>跑单 (rules.service.runaway): from 二级, a day's chance of a 跑单客 and how many at most (四、五级 two, a
    /// share of them together); 5 s to send a 小二 after him; after three caught, the 小二 go by themselves.</summary>
    public class RunawayRules
    {
        public string FromStage = "2";
        public readonly Dictionary<string, (double chance, int max, double pair)> Daily = new();
        public long WindowMs = 5000;
        public int AutoChaseAfter = 3;
    }

    /// <summary>仙家密法 (rules.service.immortal_boost): cooking is quicker the more guests are seated when a dish goes in.</summary>
    public class ImmortalRules
    {
        public readonly List<(int min, int max, double cut)> Cuts = new();
        public int ComesWithinDays = 3;   // 升到二级后的第 1–3 个营业日

        public double CutFor(int seated) => seated <= 0 ? 0 : Cuts.Where(c => seated >= c.min && seated <= c.max).Select(c => c.cut).DefaultIfEmpty(0).First();
    }

    /// <summary>
    /// 正店比拼, the 8-week trial's version (rules.contest.trial_8_weeks; 总文档第一部分 06): invited the morning after
    /// reaching 三级; a six-minute day; the emperor comes in at 3–4 minutes and orders the best dish the kitchen can do
    /// with a staple (亲手做出完美 35 points, else 20 if he is pleased); three fixed happenings; the score out of 1000 by
    /// the full version's formula, with 接待人数 out of 54 and 营业收益 out of 850 文; three rivals with fixed scores.
    /// </summary>
    public class ContestRules
    {
        public string InviteStage = "3";
        public long ServiceMs = 360_000;
        public double ServedOutOf = 54, ProfitOutOf = 85000;   // 1/100 文
        public long EmperorFromMs = 180_000, EmperorToMs = 240_000;
        public long RushMs = 100_000, DoubleRunawayMs = 220_000, TasteChangeMs = 300_000;
        public int EmperorHandPerfect = 35, EmperorPleased = 20;
        public readonly List<(string name, int total, int[] parts)> Rivals = new();

        /// <summary>The score: 顾客评价 400, 接待人数 180, 准时上菜 180, 营业收益 100, 特殊顾客 (each part rounded, .5 up).</summary>
        public int[] Score(int good, int normal, int bad, int onTime, int grossProfit, int special)
        {
            int paid = good + normal + bad;
            int R(double x) => (int)System.Math.Floor(x + 0.5);
            int review = paid > 0 ? R(400.0 * (6 * good + 4 * normal + 2 * bad) / (6.0 * paid)) : 0;
            int served = R(System.Math.Min(180, 180.0 * paid / ServedOutOf));
            int timely = paid > 0 ? R(180.0 * onTime / paid) : 0;
            int profit = R(100 * System.Math.Min(1.0, System.Math.Max(0, grossProfit) / ProfitOutOf));
            return new[] { review, served, timely, profit, special };
        }
    }

    public static class MoreRules
    {
        static string[] Strings(JToken t) => t == null ? new string[0] : t.Select(x => (string)x).ToArray();

        /// <summary>The rules beyond the core loop, from the design data (defaults where the file is silent).</summary>
        public static void Parse(GameData d, JToken root)
        {
            var rules = root["rules"];
            if (rules["new_dish_reaction"] is JObject nd)
            {
                var n = d.Novel;
                n.Portions = (int?)nd["first_portions"] ?? n.Portions;
                n.Welcome = (double?)nd["base"]?["welcome"] ?? n.Welcome;
                n.Confused = (double?)nd["base"]?["confused"] ?? n.Confused;
                n.Dislike = (double?)nd["base"]?["dislike"] ?? n.Dislike;
                n.MinWelcome = (double?)nd["min_welcome"] ?? n.MinWelcome;
                var m = nd["welcome_modifiers_percentage_points"];
                n.Perfect = (double?)m?["perfect"] ?? n.Perfect;
                n.Immortal = (double?)m?["immortal"] ?? n.Immortal;
                n.Underdone = (double?)m?["underdone"] ?? n.Underdone;
                n.RecommendedMatch = (double?)m?["recommended_to_matching_taste"] ?? n.RecommendedMatch;
                n.RecommendedAvoided = (double?)m?["recommended_to_avoided_tag"] ?? n.RecommendedAvoided;
            }

            var st = d.Staff;
            if (rules["economy"]?["waiters"] is JObject w)
            {
                st.FirstRecruitFee = (int?)w["first_recruit_fee"] ?? st.FirstRecruitFee;
                st.RecruitFee = (int?)w["recruit_fee"] ?? st.RecruitFee;
                st.MonthDays = (int?)w["month_days"] ?? st.MonthDays;
                st.TablesPerWaiter = (int?)w["tables_per_waiter"] ?? st.TablesPerWaiter;
                if (w["wage_per_month"] is JObject wages)
                    foreach (var p in wages) st.Wage[int.Parse(p.Key)] = (int)p.Value;
                st.Level2Fee = (int?)w["upgrade"]?["2"]?["fee"] ?? st.Level2Fee;
                st.Level3Fee = (int?)w["upgrade"]?["3"]?["fee"] ?? st.Level3Fee;
            }
            if (rules["service"]?["waiter_levels"] is JObject wl)
                foreach (var p in wl)
                    if (int.TryParse(p.Key, out int lv) && p.Value["serve_speed_bonus"] != null) st.ServeSpeed[lv] = (double)p.Value["serve_speed_bonus"];
            if (rules["order_options"]?["waiter_auto_pick_accuracy"] is JObject acc)
                foreach (var p in acc) st.Accuracy[int.Parse(p.Key)] = (double)p.Value;

            if (rules["service"]?["runaway"] is JObject ra)
            {
                var r = d.Runaway;
                r.FromStage = (string)ra["from_stage"] ?? r.FromStage;
                r.WindowMs = (long)(((double?)ra["assign_window_seconds"] ?? 5) * 1000);
                r.AutoChaseAfter = (int?)ra["auto_chase_after_catches"] ?? r.AutoChaseAfter;
                if (ra["daily"] is JObject daily)
                    foreach (var p in daily)
                        r.Daily[p.Key] = ((double?)p.Value["chance"] ?? 0, (int?)p.Value["max"] ?? 1, (double?)p.Value["pair_share"] ?? 0);
            }

            if (rules["service"]?["immortal_boost"]?["by_guests_present"] is JArray cuts)
                foreach (var c in cuts)
                    d.Immortal.Cuts.Add(((int)c["min"], (int?)c["max"] ?? int.MaxValue, (double)c["cut"]));

            var ct = d.Contest;
            if (rules["contest"] is JObject contest)
            {
                ct.ServiceMs = (long)(((double?)contest["business_seconds"] ?? 360) * 1000);
                if (contest["emperor"]?["arrive_seconds"] is JArray ea && ea.Count == 2)
                {
                    ct.EmperorFromMs = (long)((double)ea[0] * 1000);
                    ct.EmperorToMs = (long)((double)ea[1] * 1000);
                }
                if (contest["fixed_events_seconds"] is JObject fe)
                {
                    ct.RushMs = (long)(((double?)fe["rush"] ?? 100) * 1000);
                    ct.DoubleRunawayMs = (long)(((double?)fe["double_runaway"] ?? 220) * 1000);
                    ct.TasteChangeMs = (long)(((double?)fe["taste_change"] ?? 300) * 1000);
                }
                if (contest["trial_8_weeks"] is JObject trial && trial["rivals"] is JArray rivals)
                    foreach (var r in rivals)
                        ct.Rivals.Add(((string)r["name"], (int)r["total"], r["parts"]?.Select(x => (int)x).ToArray() ?? new int[0]));
            }
            if (ct.Rivals.Count == 0)
            {
                ct.Rivals.Add(("河畔正店", 585, new[] { 335, 110, 105, 35, 0 }));
                ct.Rivals.Add(("州桥正店", 630, new[] { 345, 120, 125, 40, 0 }));
                ct.Rivals.Add(("丰乐楼一组", 685, new[] { 360, 130, 150, 45, 0 }));
            }
        }
    }
}
