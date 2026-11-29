using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BianHe.Core;
using NUnit.Framework;

namespace BianHe.Tests
{
    /// <summary>The rules added with the story: 整桌合点, 新菜反应, 跑单, 店小二 and their wages, 仙家密法 and the 比拼's score
    /// (《玩法与数值》03, 05, 08, 10; 总文档第一部分 06).</summary>
    public class StoryRulesTests
    {
        static GameData data;
        static GameData Data => data ??= GameData.Parse(File.ReadAllText("Assets/Resources/GameData.json"));

        static Recipe R(string id) => Data.Recipes.First(r => r.Id == id);

        static Service Day(int seed, string stage, IEnumerable<Recipe> menu, int tables = 4)
        {
            var s = new Service(Data, new Random(seed));
            s.StartDay(0, Data.Stages.First(x => x.Id == stage), Enumerable.Range(0, tables), menu, 1.0);
            return s;
        }

        [Test]
        public void StudentsShareThreeQuartersOfAPlateAHead()
        {
            var s = Day(1, "2", Data.Recipes.Where(r => r.Difficulty == 1 && r.RequiredFlags.Length == 0));
            s.StudentsOpen = true;
            s.Plan(new PartyPlan { Type = "student", Size = 4 });
            s.Tick(4_000, true);
            var p = s.Parties.Single();
            Assert.IsTrue(p.Shared);
            Assert.AreEqual(4, p.Guests.Count);
            int plates = p.Plates.Count();
            Assert.IsTrue(plates == 3 || plates == 4, $"4 students share 3 plates (one more if short of 90% of their appetite), got {plates}");
            Assert.LessOrEqual(p.Plates.Sum(x => x.Dish.Price), 4 * Data.Profiles["student"].BudgetWen * 100 + 1600);
        }

        [Test]
        public void SharedTableJudgedOnTheTablesPlates()
        {
            var s = Day(2, "2", new[] { R("D01"), R("D02"), R("D03") });
            s.StudentsOpen = true;
            s.Plan(new PartyPlan { Type = "student", Size = 4 });
            s.Tick(4_000, true);
            s.Tick(4_000, true);
            var p = s.Parties.Single();
            foreach (var pl in p.Plates.ToList()) s.Serve(p, pl, Quality.Perfect, 10_000);
            s.Tick(10_000 + 30_000, true);
            Assert.AreEqual(PartyState.Paid, p.State);
            Assert.IsTrue(p.Guests.All(g => g.Review != null), "every student is judged, plate or not");
            Assert.AreEqual(4, s.GuestsPaid);
        }

        [Test]
        public void NovelDishOddsHaveAFloor()
        {
            var n = Data.Novel;
            var perfect = ServiceRules.NovelOdds(n, Quality.Perfect, false, false, false);
            Assert.AreEqual(0.70, perfect.good, 1e-9);
            var under = ServiceRules.NovelOdds(n, Quality.Underdone, true, false, true);   // 65 − 15 − 10 = 40 → 51
            Assert.AreEqual(0.51, under.good, 1e-9);
            Assert.AreEqual(1.0, under.good + under.normal + under.bad, 1e-9);
            Assert.AreEqual(1.0, ServiceRules.NovelOdds(n, Quality.Burnt, false, false, false).bad, 1e-9);
        }

        [Test]
        public void RunawayCaughtPaysAsBadOrGetsAway()
        {
            foreach (bool chase in new[] { true, false })
            {
                var s = Day(3, "2", new[] { R("D01") }, 1);
                s.Plan(new PartyPlan { Type = "worker", Size = 1, Runner = true });
                s.Tick(4_000, true);
                var p = s.Parties.Single();
                foreach (var pl in p.Plates.ToList()) s.Serve(p, pl, Quality.Perfect, 5_000);
                s.Tick(5_000 + 30_000, false);   // (the door shut: nobody else comes in)
                Assert.AreEqual(PartyState.Running, p.State);
                Assert.IsFalse(s.AllDone);
                if (chase)
                {
                    Assert.IsTrue(s.Chase(p));
                    Assert.AreEqual(PartyState.Paid, p.State);
                    Assert.AreEqual(Review.Bad, p.Guests[0].Review);
                    Assert.AreEqual(2, s.Xp);
                    Assert.Greater(s.Revenue, 0);
                }
                else
                {
                    s.Tick(5_000 + 30_000 + s.RunawayWindowMs + 1, false);
                    Assert.AreEqual(PartyState.Escaped, p.State);
                    Assert.AreEqual(0, s.Revenue);
                    Assert.AreEqual(0, s.Xp);
                }
                Assert.IsTrue(s.AllDone);
            }
        }

        [Test]
        public void WagesAccrueAndArePaidOnTheTenthDay()
        {
            var st = new Staff(Data) { Unlocked = true };
            st.Hire(2, startsToday: false);   // 第二关 on day 2: at work from day 3
            int cash = 1_000_000;
            for (int d = 2; d <= 9; d++) Assert.AreEqual(0, st.Close(d, ref cash).paid);
            var (paid, owing) = st.Close(10, ref cash);
            Assert.AreEqual(8 * 3000, paid, "days 3–10 at 300 文 a month = 30 文 a day");
            Assert.IsFalse(owing);
            // short of money on payday: owed, and paid at a later closing once it is there
            for (int d = 11; d <= 19; d++) st.Close(d, ref cash);
            int poor = 100;
            (paid, owing) = st.Close(20, ref poor);
            Assert.AreEqual(0, paid);
            Assert.IsTrue(owing);
            Assert.AreEqual(30000, st.Owed);
            Assert.IsNull(st.Watch(21), "nobody learns while wages are owed");
            int rich = 50000;
            (paid, owing) = st.Close(21, ref rich);
            Assert.AreEqual(30000, paid);
            Assert.IsFalse(owing);
        }

        [Test]
        public void WaiterLevelsNeedTheShopAndTheDays()
        {
            var st = new Staff(Data) { Unlocked = true };
            var w = st.Hire(2, startsToday: false);
            var one = Data.Stages.First(x => x.Id == "1_3");
            var two = Data.Stages.First(x => x.Id == "2");
            Assert.IsNotNull(st.CantUpgrade(w, one, 10, 100_000));        // 二级 first
            Assert.IsNotNull(st.CantUpgrade(w, two, 5, 100_000));         // 5 days' work first
            Assert.IsNull(st.CantUpgrade(w, two, 7, 100_000));
            st.Upgrade(w);
            Assert.AreEqual(0.7, st.Accuracy(7), 1e-9);
            Assert.IsNotNull(st.CantUpgrade(w, Data.Stages.First(x => x.Id == "4"), 20, 1_000_000), "3 级 wants bargaining learnt");
            for (int i = 0; i < 2; i++) Assert.IsNull(st.Watch(8));
            Assert.AreEqual(w, st.Watch(8));
            Assert.IsTrue(w.Bargains);
            Assert.AreEqual(1, Data.Stages.First(x => x.Id == "1_1").WaiterCap);
            Assert.AreEqual(2, two.WaiterCap);
        }

        [Test]
        public void ImmortalCutBySeatedGuests()
        {
            var im = Data.Immortal;
            Assert.AreEqual(0, im.CutFor(0), 1e-9);
            Assert.AreEqual(0.05, im.CutFor(3), 1e-9);
            Assert.AreEqual(0.10, im.CutFor(4), 1e-9);
            Assert.AreEqual(0.50, im.CutFor(30), 1e-9);
            Assert.AreEqual(3000 * 0.95 + 3000, CookRules.BurnAt(0, 3000, (float)im.CutFor(2)), 1);
        }

        [Test]
        public void ContestScoreMatchesTheDesignsExample()
        {
            // 《玩法与数值》10's sample with the full version's scale: 84 paid (63/17/4), 71 on time, 1100 文, special 20 → 763
            var full = new ContestRules { ServedOutOf = 96, ProfitOutOf = 150000 };
            var parts = full.Score(63, 17, 4, 71, 110000, 20);
            CollectionAssert.AreEqual(new[] { 360, 158, 152, 73, 20 }, parts);
            Assert.AreEqual(763, parts.Sum());
            // the trial's scale (served out of 54, profit out of 850 文) and its rivals
            var trial = Data.Contest;
            Assert.AreEqual(54, trial.ServedOutOf);
            Assert.AreEqual(180, trial.Score(50, 5, 0, 55, 90000, 0)[1]);
            Assert.AreEqual(new[] { 585, 630, 685 }, trial.Rivals.Select(r => r.total).ToArray());
            Assert.AreEqual(180_000, trial.EmperorFromMs);
        }

        [Test]
        public void TheEmperorWaitsForATableAndAnAttendantDoesntCount()
        {
            var s = Day(4, "3", new[] { R("D01"), R("D02") }, 1);
            s.Plan(new PartyPlan { Type = "worker", Size = 3 });
            s.Tick(4_000, true);
            s.Tick(4_000, true);
            s.Plan(new PartyPlan { Type = "student", Size = 1, Attendants = 1, WaitsForTable = true, Script = "emperor", AtMs = 5_000,
                                   Order = _ => new List<Recipe> { R("D02"), R("D01") } });
            s.Tick(5_000, true);
            var emperor = s.Parties.Single(p => p.Script == "emperor");
            Assert.AreEqual(2, emperor.Guests.Count);
            Assert.AreEqual(1, emperor.Counted.Count());
            s.Tick(5_000 + ServiceRules.DoorWaitMs + 1, false);
            Assert.AreEqual(PartyState.AtDoor, emperor.State, "he waits for a table");
            var first = s.Parties.First();
            foreach (var pl in first.Plates.ToList()) s.Serve(first, pl, Quality.Perfect, 20_000);
            s.Tick(20_000 + 30_000, false);
            s.Tick(20_000 + 30_001, false);
            Assert.AreEqual(PartyState.Waiting, emperor.State);
        }
    }
}
