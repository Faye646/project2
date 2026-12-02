using System;
using System.Linq;
using BianHe.Core;
using NUnit.Framework;

namespace BianHe.Tests
{
    /// <summary>讲价 as a duel of words (HaggleDuel): his price with his 底线, offers, cards and the 漏洞, the die's cards, his
    /// retorts and one's 耐心, how it ends and what discount it comes to.</summary>
    public class HaggleDuelTests
    {
        static HaggleDuel Duel(string shop = "菜贩", int seed = 7) => new(HaggleDuel.For(shop), new Random(seed));

        static PleaCard Give(HaggleDuel d, PleaCard card)
        {
            var c = card.Copy();
            d.Hand.Add(c);
            return c;
        }

        [Test]
        public void HisPriceComesDownWithHisBottomLine()
        {
            var d = Duel("菜贩");                       // 底线 10, bottom 78
            Assert.AreEqual(100, d.Ask);
            d.Resolve = 5;
            Assert.AreEqual(89, d.Ask);                 // 78 + 22 × 0.5
            d.Resolve = 0;
            Assert.AreEqual(78, d.Ask);
            Assert.IsTrue(d.AtBottom);
            Assert.AreEqual(HaggleDuel.HandSize, d.Hand.Count);
            Assert.AreEqual(HaggleDuel.Wits, d.Thought);
        }

        [Test]
        public void OffersAreFivesUnderHisPrice()
        {
            var d = Duel();
            CollectionAssert.AreEqual(new[] { 95, 90, 85, 80, 75, 70 }, d.Offers().ToArray());
            d.Resolve = 5;                               // he asks 89
            CollectionAssert.AreEqual(new[] { 85, 80, 75, 70 }, d.Offers().ToArray());
            Assert.AreEqual((false, false), d.MakeOffer(89));   // not in fives
            Assert.AreEqual((false, false), d.MakeOffer(65));   // under 70
        }

        [Test]
        public void AFairOfferMeetsHimALittleALowOneAngersHimAndMayBringTheDie()
        {
            var d = Duel();
            var (low, die) = d.MakeOffer(90);
            Assert.IsFalse(low);
            Assert.IsFalse(die);
            Assert.AreEqual(9, d.Resolve);              // he came down a little
            Assert.AreEqual((false, false), d.MakeOffer(85));   // once a round

            var e = Duel();
            e.ForceDie = true;
            (low, die) = e.MakeOffer(80);              // 20 under his 100
            Assert.IsTrue(low);
            Assert.IsTrue(die);
            Assert.IsTrue(e.Offended);
            Assert.AreEqual(10, e.Resolve);
            e.ForceRoll = 5;
            var card = e.TakeDieCard(e.Roll());
            Assert.AreEqual("时估价", card.Name);
            Assert.AreEqual(HaggleDuel.HandSize + 1, e.Hand.Count);
        }

        [Test]
        public void TheBoostAndTheOpeningAddUp()
        {
            var d = Duel("肉铺");                         // 底线 14
            d.Hand.Clear();
            var praise = Give(d, HaggleDuel.Basic[6]);   // 1 思绪: 1, next +2
            var shop = Give(d, HaggleDuel.Basic[0]);     // 1 思绪: 2
            var flaw = Give(d, HaggleDuel.Basic[2]);     // 2 思绪: 4
            d.Gap = Plea.Reason;
            Assert.AreEqual((1, false), d.Play(praise));
            Assert.AreEqual(8, d.HitOf(shop));           // (2 + 2) × 2
            Assert.AreEqual((8, true), d.Play(shop));
            Assert.AreEqual(5, d.Resolve);
            Assert.IsFalse(d.CanPlay(flaw));             // 1 思绪 left, it costs 2
            Assert.AreEqual((0, false), d.Play(flaw));
        }

        [Test]
        public void ADealWhenHisPriceIsDownToTheOffer()
        {
            var d = Duel("菜贩");
            d.MakeOffer(90);                             // fair: 底线 9, he asks 98
            d.Hand.Clear();
            var walk = Give(d, HaggleDuel.Basic[7]);     // 转身要走: 5, 耐心 −1
            d.Play(walk);                                // 底线 4: he asks 87
            Assert.AreEqual(HaggleDuel.End.Deal, d.Result);
            Assert.AreEqual(90, d.Price);
            Assert.AreEqual(0.10, d.Cut, 1e-9);
            Assert.AreEqual(9, d.Patience);
        }

        [Test]
        public void HisRetortStingsAndLeavesAnOpeningANewRoundFollows()
        {
            var d = Duel("菜贩", seed: 3);
            d.Offended = true;
            int before = d.Patience;
            d.Thought = 0;
            var (said, sting) = d.EndRound();
            Assert.IsNotNull(said);
            Assert.AreEqual(said.Sting + 1, sting);      // one more, angry
            Assert.AreEqual(before - sting, d.Patience);
            Assert.AreEqual(said.Gap, d.Gap);
            Assert.AreEqual(2, d.Round);
            Assert.AreEqual(HaggleDuel.Wits, d.Thought);
            Assert.AreEqual(HaggleDuel.HandSize, d.Hand.Count);
            Assert.IsFalse(d.Offended);
            Assert.IsFalse(d.OfferMade);
        }

        [Test]
        public void HushedHisNextRetortStingsNothing()
        {
            var d = Duel();
            d.Hand.Clear();
            var regular = Give(d, HaggleDuel.DieCards[6]);   // 常来常往
            d.Play(regular);
            Assert.IsTrue(d.Hushed);
            var (_, sting) = d.EndRound();
            Assert.AreEqual(0, sting);
            Assert.AreEqual(HaggleDuel.PatienceFull, d.Patience);
            Assert.IsFalse(d.Used.Contains(regular));         // the die's cards are for once
        }

        [Test]
        public void OutOfPatienceOnePaysHisPrice()
        {
            var d = Duel("肉铺");
            d.Resolve = 7;                                    // he asks 91
            d.Patience = 1;
            var (_, sting) = d.EndRound();
            if (sting == 0) Assert.Pass("(a retort giving in: no sting this time)");
            Assert.AreEqual(HaggleDuel.End.Spent, d.Result);
            Assert.AreEqual(d.Ask, d.Price);
        }

        [Test]
        public void TakingHisPriceEndsIt()
        {
            var d = Duel("调料");
            d.Resolve = 6;                                    // 80 + 20 × 0.5
            d.TakeAsk();
            Assert.AreEqual(HaggleDuel.End.Took, d.Result);
            Assert.AreEqual(90, d.Price);
            Assert.AreEqual(0.10, d.Cut, 1e-9);
            Assert.AreEqual((false, false), d.MakeOffer(85));  // over
        }

        [Test]
        public void TheSameLuckDealsTheSameHand()
        {
            var a = Duel(seed: 11);
            var b = Duel(seed: 11);
            CollectionAssert.AreEqual(a.Hand.Select(c => c.Name).ToArray(), b.Hand.Select(c => c.Name).ToArray());
            Assert.AreEqual(10, a.Hand.Count + a.Pile.Count);
        }

        [Test]
        public void ADealHoldsForTheDay()
        {
            var day = new MarketDay();
            Assert.IsFalse(day.Asked("肉铺"));
            day.Settle("肉铺", 0.2);
            Assert.IsTrue(day.Asked("肉铺"));
            Assert.AreEqual(0.2, day.Discount("肉铺"), 1e-9);
            day.Settle("菜贩", 0);                // his own price: no more haggling there today
            Assert.IsTrue(day.Asked("菜贩"));
            Assert.AreEqual(0, day.Discount("菜贩"), 1e-9);
            day.NextDay();
            Assert.IsFalse(day.Asked("肉铺"));
            Assert.AreEqual(0, day.Discount("肉铺"), 1e-9);
        }

        [Test]
        public void WhatHeGetsBackDiggingInGoesByHowFarUnderHisBottom70Is()
        {
            Assert.AreEqual(4, Duel("菜贩").DigAmount);     // 10 × 8/22
            Assert.AreEqual(6, Duel("调料").DigAmount);     // 12 × 10/20
            Assert.AreEqual(10, Duel("肉铺").DigAmount);    // 14 × 12/18
            Assert.AreEqual(8, Duel("面米铺").DigAmount);   // a stall: 8 × 15/15, a full 底线
        }

        [Test]
        public void UnderHisBottomHeDigsInThenSellsAtTheOfferOnceWornOutAgain()
        {
            var d = Duel("菜贩");                             // bottom 78
            d.MakeOffer(70);                                  // the harshest: under his bottom
            d.Resolve = 1;
            d.Hand.Clear();
            var shop = Give(d, HaggleDuel.Basic[0]);          // 货比三家: 1 思绪, 2
            var walk = Give(d, HaggleDuel.Basic[7]);          // 转身要走: 2 思绪, 5
            d.Play(shop);                                     // worn out at 78, he won't take 70: he digs in
            Assert.IsTrue(d.DugIn);
            Assert.AreEqual(4, d.Resolve);                    // 回血: his 底线 not left empty
            Assert.AreEqual(4, d.Healed);
            Assert.AreEqual(78, d.Ask);                       // his bottom, from where it now comes down to 70
            Assert.IsFalse(d.Over);
            d.Play(walk);                                     // worn out again
            Assert.AreEqual(HaggleDuel.End.Deal, d.Result);
            Assert.AreEqual(70, d.Price);
            Assert.AreEqual(0.30, d.Cut, 1e-9);
        }

        [Test]
        public void AtOrOverHisBottomHeNeverDigsIn()
        {
            var d = Duel("调料");                             // bottom 80
            d.MakeOffer(80);
            d.Resolve = 2;
            d.Hand.Clear();
            d.Play(Give(d, HaggleDuel.Basic[0]));             // 2: down to his bottom, the offer
            Assert.IsFalse(d.DugIn);
            Assert.AreEqual(HaggleDuel.End.Deal, d.Result);
            Assert.AreEqual(80, d.Price);
        }

        [Test]
        public void HisBottomLineWornOutTheOfferStandingThereIsADeal()
        {
            // whatever the luck and the shop, with an offer made and no sale yet his 底线 is never left empty (the
            // playtest's bug: emptied, and still he would not sell), and it always ends
            foreach (var shop in new[] { "菜贩", "肉铺", "调料", "面米铺" })
            for (int seed = 0; seed < 60; seed++)
            {
                var d = Duel(shop, seed);
                void Check(string when)
                {
                    if (!d.Over && d.Offer > 0) Assert.Greater(d.Resolve, 0, $"{shop} seed {seed} {when}: 底线 empty, no sale (offer {d.Offer}, he asks {d.Ask})");
                }
                for (int guard = 0; guard < 200 && !d.Over; guard++)
                {
                    if (!d.OfferMade && d.Offers().Any()) { d.MakeOffer(d.Offers().Last()); Check("after the offer"); }
                    var card = d.Hand.FirstOrDefault(d.CanPlay);
                    if (card != null) { d.Play(card); Check("after a card"); }
                    if (!d.Over) { d.EndRound(); Check("after his retort"); }
                }
                Assert.IsTrue(d.Over, $"{shop} seed {seed}: never ended");
                Assert.GreaterOrEqual(d.Price, HaggleDuel.Floor);
            }
        }

        [Test]
        public void HeGivesInOnlyOnceHisBottomLineIsLow()
        {
            for (int seed = 0; seed < 40; seed++)
            {
                var d = Duel("菜贩", seed);
                var (said, _) = d.EndRound();
                Assert.AreNotEqual(Mood.Soft, said.When, $"seed {seed}: 再让一点 at a full 底线");
            }
        }
    }
}
