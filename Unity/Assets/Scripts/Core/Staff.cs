using System.Collections.Generic;
using System.Linq;

namespace BianHe.Core
{
    /// <summary>One 店小二: his level, when he was taken on and started work, and how far he has got with bargaining.</summary>
    public class Waiter
    {
        public int Id, Level = 1, HiredDay, StartDay, BargainWins;
        public bool Bargains;          // 学会砍价
        public long BusyUntilMs;       // off after a 跑单客 (not serving meanwhile)

        public string Name => Id == 1 ? Loc.T("小二") : Loc.F("小二 {0}", Id);
    }

    /// <summary>
    /// The 店小二 (StaffRules; 《玩法与数值》05): taking them on (once 第二关 is done; as many as the 声望 stage allows), their
    /// levels, their wages (owed day by day, paid at the closing of every tenth day; when the money isn't there they are
    /// owed, 欠薪, and paid as soon as it is, and meanwhile none of them learns to bargain), and the 跑单客 they bring back.
    /// </summary>
    public class Staff
    {
        readonly GameData data;
        public readonly List<Waiter> Waiters = new();
        public int Owed;          // 欠薪, 1/100 文
        public int Accrued;       // this month's wages so far
        public int Catches;       // 跑单客 caught by a 小二 sent after him by hand
        public bool Unlocked;     // 第二关 is done: 小二 can be taken on
        int nextId = 1;

        public Staff(GameData data) => this.data = data;

        public StaffRules Rules => data.Staff;

        /// <summary>After three caught by hand, a free 小二 goes after a 跑单客 by himself (and new ones do too).</summary>
        public bool AutoChase => Catches >= data.Runaway.AutoChaseAfter;

        public IEnumerable<Waiter> OnDuty(int day) => Waiters.Where(w => day >= w.StartDay);

        public int Cap(StageInfo s) => s.WaiterCap;

        public int HireFee => Waiters.Count == 0 ? Rules.FirstRecruitFee : Rules.RecruitFee;

        public int Wage(Waiter w) => Rules.Wage.TryGetValue(w.Level, out var v) ? v : 0;

        /// <summary>A day's wages: a tenth of each month's wage for each 小二 at work that day.</summary>
        public int DailyWages(int day) => OnDuty(day).Sum(w => Wage(w) / Rules.MonthDays);

        public bool IsPayday(int day) => day % Rules.MonthDays == 0;

        public int DaysToPayday(int day) => (Rules.MonthDays - day % Rules.MonthDays) % Rules.MonthDays;

        /// <summary>What this month's wages will come to on payday, the days up to it included.</summary>
        public int DueOnPayday(int day) => Accrued + DailyWages(day) * (DaysToPayday(day) + 1) + Owed;

        /// <summary>Why another 小二 can't be taken on now; null: he can.</summary>
        public string CantHire(StageInfo s, int cash)
        {
            if (!Unlocked) return Loc.T("第二关完成后才能招小二");
            if (Waiters.Count >= Cap(s)) return Loc.F("「{0}」最多 {1} 名小二", Loc.Stage(s.Id, s.Name), Cap(s));
            if (cash < HireFee) return Loc.F("钱不够：还差 {0} 文", (HireFee - cash) / 100);
            return null;
        }

        /// <summary>Takes one on: he starts work today (taken on before opening) or the next business day.</summary>
        public Waiter Hire(int day, bool startsToday)
        {
            var w = new Waiter { Id = nextId++, HiredDay = day, StartDay = startsToday ? day : day + 1 };
            Waiters.Add(w);
            return w;
        }

        public int UpgradeFee(Waiter w) => w.Level == 1 ? Rules.Level2Fee : w.Level == 2 ? Rules.Level3Fee : 0;

        /// <summary>Why a 小二 can't go up a level now; null: he can.</summary>
        public string CantUpgrade(Waiter w, StageInfo s, int day, int cash)
        {
            if (w.Level >= 3) return Loc.T("已经是 3 级");
            var needs = data.Stages.FirstOrDefault(x => x.Id == (w.Level == 1 ? Rules.Level2Stage : Rules.Level3Stage));
            if (needs != null && data.StageIndex(s.Id) < data.StageIndex(needs.Id))
                return Loc.F("店铺到「{0}」才能升 {1} 级", Loc.Stage(needs.Id, needs.Name), w.Level + 1);
            if (w.Level == 1 && day - w.HiredDay < Rules.Level2Days)
                return Loc.F("入职满 {0} 天才能升 2 级（还差 {1} 天）", Rules.Level2Days, Rules.Level2Days - (day - w.HiredDay));
            if (w.Level == 2 && !w.Bargains) return Loc.T("学会砍价才能升 3 级");
            if (cash < UpgradeFee(w)) return Loc.F("钱不够：还差 {0} 文", (UpgradeFee(w) - cash) / 100);
            return null;
        }

        public void Upgrade(Waiter w) => w.Level = System.Math.Min(3, w.Level + 1);

        /// <summary>At the closing: the day's wages are owed, and on payday the month's fall due; what is due is paid if the
        /// money is there (else it stays owed). Returns what was paid and whether anything is still owed.</summary>
        public (int paid, bool owing) Close(int day, ref int cash)
        {
            Accrued += DailyWages(day);
            if (IsPayday(day))
            {
                Owed += Accrued;
                Accrued = 0;
            }
            int paid = 0;
            if (Owed > 0 && cash >= Owed)
            {
                cash -= Owed;
                paid = Owed;
                Owed = 0;
            }
            return (paid, Owed > 0);
        }

        /// <summary>The chef talked a vendor down with a 2 级 小二 along: he learns from it (three times and he can do it
        /// himself). The one who learnt it now, or null. Not while wages are owed.</summary>
        public Waiter Watch(int day)
        {
            if (Owed > 0) return null;
            var w = OnDuty(day).FirstOrDefault(x => x.Level >= 2 && !x.Bargains);
            if (w == null) return null;
            w.BargainWins++;
            if (w.BargainWins < Rules.BargainWinsToLearn) return null;
            w.Bargains = true;
            return w;
        }

        /// <summary>How often the best 小二 at work steers a guest to what suits them (none below 2 级).</summary>
        public double Accuracy(int day) =>
            OnDuty(day).Select(w => Rules.Accuracy.TryGetValue(w.Level, out var a) ? a : 0).DefaultIfEmpty(0).Max();

        /// <summary>The best serving speed-up of those at work (2 级 10%, 3 级 20%).</summary>
        public double ServeSpeed(int day) =>
            OnDuty(day).Select(w => Rules.ServeSpeed.TryGetValue(w.Level, out var a) ? a : 0).DefaultIfEmpty(0).Max();

        /// <summary>A 小二 free to go after someone now (none: all chasing, or none at work).</summary>
        public Waiter Free(int day, long now) => OnDuty(day).FirstOrDefault(w => now >= w.BusyUntilMs);

        public bool AnyBargainer(int day) => OnDuty(day).Any(w => w.Bargains);

        // ---------------------------------------------------------------- the save

        public int NextId { get => nextId; set => nextId = value; }
    }
}
