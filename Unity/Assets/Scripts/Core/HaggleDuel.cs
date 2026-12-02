using System;
using System.Collections.Generic;
using System.Linq;

namespace BianHe.Core
{
    /// <summary>The three kinds of talk a 话术卡 is, and the 漏洞 a seller's retort leaves open: 理 reason, 情 heart, 势 pressure.</summary>
    public enum Plea { Reason, Heart, Pressure }

    /// <summary>A 话术卡: what it costs in 思绪 and what it does when played. Name and Line (what one says playing it) are
    /// the Chinese, Loc's keys.</summary>
    public sealed class PleaCard
    {
        public string Name, Line;
        public Plea Kind;
        public int Cost;     // 思绪
        public int Hit;      // off his 底线
        public int Mend;     // back onto one's own 耐心
        public int Boost;    // onto the next card's hit
        public int Nerve;    // off one's own 耐心 (it takes some nerve)
        public bool Hush;    // his next retort stings nothing
        public int Face;     // 1–6: a card the die gave (used once); 0: one of the deck's
        public PleaCard Copy() => (PleaCard)MemberwiseClone();
    }

    /// <summary>What a seller says back at the end of a round: it stings one's 耐心, may firm up his 底线 (or, said giving
    /// in, take it down), and leaves a 漏洞: a card of that kind hits him double next round.</summary>
    public sealed class Retort
    {
        public string Line;
        public int Sting, Firm;
        public Plea Gap;
        public Mood When;
        public int Weight = 2;
    }

    /// <summary>When a retort comes more: Angry after an offer far too low, Soft once his 底线 is low (never before).</summary>
    public enum Mood { Any, Angry, Soft }

    /// <summary>A shop's keeper as a haggler: his 底线 at full, the least he will take (of a hundred), what he says.</summary>
    public sealed class Haggler
    {
        public string Shop;
        public int Resolve, Bottom;
        public Retort[] Lines;
    }

    /// <summary>
    /// 讲价 as a duel of words (the user, 2026-11-30, after 燕云十六声's 话术争锋 and 原神's 七圣召唤; shown as an argument in
    /// the manner of 逆转裁判, HaggleScreen: one thing said at a time from three, his retort straight after): a hundred 文's worth of a
    /// shop's goods, haggled over in rounds. Each round one names a price (出价) and plays 话术卡 with the round's three 思绪;
    /// each card knocks down the seller's 底线, and his asking price comes down with it, from a hundred to his bottom. When
    /// his price comes down to one's offer, it is a deal at one's offer (or one takes his price any time). At the end of a
    /// round he says something back: it stings one's 耐心 and leaves a 漏洞, a kind of talk that hits him double next round.
    /// An offer 20 or more under his price makes him angry (his next retort stings one more), but there is an even chance he
    /// is taken aback and one has a flash of inspiration: a new card by the luck of a die, not shown (the user, 2026-11-30:
    /// "掷骰子环节就不要了，就保留骰子底层逻辑的随机刷新就行"; the higher its face, the better the card). Run out of 耐心 and
    /// one pays his price as it stands. The UI (HaggleScreen) only shows this and asks it.
    ///
    /// An emptied 底线 always ends in a sale (the user, 2026-12-01, after a playtest: "我选了砍价最多的，结果我把他血条都
    /// 砍完了他还不卖…如果选择砍价最狠的话，卖家不愿意卖就可以回血这样。你至少让他血条有血"): with one's offer under his
    /// bottom, his 底线 worn out brings his price only down to his bottom, so there he digs in instead: he gets some of
    /// his 底线 back (回血), as much as the way on down from his bottom to 70 is worth at the rate he came down to it, and
    /// his price now comes down from his bottom toward 70 as it goes. Wear that out too and he sells at one's offer.
    /// </summary>
    public sealed class HaggleDuel
    {
        public const int ListPrice = 100, Floor = 70, Step = 5, LowGap = 20, Wits = 3, HandSize = 3, PatienceFull = 10;
        public const double DieChance = 0.5;

        static PleaCard C(string name, string line, Plea kind, int cost, int hit, int mend = 0, int boost = 0, int nerve = 0,
                          bool hush = false, int face = 0) =>
            new() { Name = name, Line = line, Kind = kind, Cost = cost, Hit = hit, Mend = mend, Boost = boost, Nerve = nerve, Hush = hush, Face = face };

        /// <summary>The deck one starts with (ten cards).</summary>
        public static readonly PleaCard[] Basic =
        {
            C("货比三家", "隔壁那家，同样的货才八十文。", Plea.Reason, 1, 2),
            C("货比三家", "隔壁那家，同样的货才八十文。", Plea.Reason, 1, 2),
            C("挑个毛病", "这品相，可不值这个价。", Plea.Reason, 2, 4),
            C("挑个毛病", "这品相，可不值这个价。", Plea.Reason, 2, 4),
            C("家有老小", "小店刚开张，上有老下有小……", Plea.Heart, 1, 1, mend: 2),
            C("家有老小", "小店刚开张，上有老下有小……", Plea.Heart, 1, 1, mend: 2),
            C("夸他好货", "您家的货，整条街数第一。", Plea.Heart, 1, 1, boost: 2),
            C("转身要走", "那算了，我去别家看看。", Plea.Pressure, 2, 5, nerve: 1),
            C("多买一些", "便宜点，我天天来买。", Plea.Pressure, 1, 2),
            C("多买一些", "便宜点，我天天来买。", Plea.Pressure, 1, 2),
        };

        /// <summary>What the die gives, by its face (the higher, the better).</summary>
        public static readonly PleaCard[] DieCards =
        {
            null,
            C("凑个整数", "零头就抹了吧。", Plea.Reason, 0, 2, face: 1),
            C("顺口溜", "掌柜心肠好，生意年年好！", Plea.Heart, 0, 2, mend: 1, face: 2),
            C("请碗茶", "天热，我请您喝碗茶。", Plea.Heart, 1, 3, mend: 2, face: 3),
            C("同行在场", "对面那家刚才还喊我呢。", Plea.Pressure, 1, 4, face: 4),
            C("时估价", "官府这旬的时估价，可没这么高。", Plea.Reason, 1, 5, face: 5),
            C("常来常往", "咱们常来常往，往后日子长着呢。", Plea.Heart, 0, 4, hush: true, face: 6),
        };

        static Retort R(string line, int sting, Plea gap, int firm = 0, Mood when = Mood.Any, int weight = 2) =>
            new() { Line = line, Sting = sting, Firm = firm, Gap = gap, When = when, Weight = weight };

        static readonly Retort[] Common =
        {
            R("这价？我本钱都不止这个数！", 2, Plea.Reason),
            R("你去别家问问，只会更贵。", 2, Plea.Pressure),
            R("我也要养家糊口啊。", 1, Plea.Heart, firm: 1),
            R("这可是今早刚到的，新鲜着呢。", 2, Plea.Reason),
            R("爱买不买！", 3, Plea.Heart, when: Mood.Angry, weight: 1),
            R("行行行，再让你一点……", 0, Plea.Heart, firm: -1, when: Mood.Soft),
        };

        /// <summary>The keeper of a shop of the street (its vendor key there) as a haggler: the 菜贩 soft-hearted, the 肉铺
        /// tough, the 调料铺 shrewd, the stalls quick to settle.</summary>
        public static Haggler For(string shop) => shop switch
        {
            "菜贩" => new Haggler { Shop = shop, Resolve = 10, Bottom = 78, Lines = Common.Append(R("菜是自家地里种的，金贵着呢。", 1, Plea.Heart, firm: 1, weight: 3)).ToArray() },
            "肉铺" => new Haggler { Shop = shop, Resolve = 14, Bottom = 82, Lines = Common.Append(R("这刀工，你上哪儿找去？", 3, Plea.Reason, weight: 3)).ToArray() },
            "调料" => new Haggler { Shop = shop, Resolve = 12, Bottom = 80, Lines = Common.Append(R("这可是蜀地来的花椒。", 2, Plea.Reason, firm: 1, weight: 3)).ToArray() },
            _ => new Haggler { Shop = shop, Resolve = 8, Bottom = 85, Lines = Common },
        };

        public enum End { None, Deal, Took, Spent }   // he came to one's price; one took his; one's 耐心 ran out (his price)

        readonly Random rng;
        public readonly Haggler Seller;
        public readonly List<PleaCard> Hand = new(), Pile = new(), Used = new();
        public int Resolve, Patience, Thought, Round = 1, Offer, Boost;
        public bool Offended, Hushed, OfferMade;
        public Plea? Gap;          // the 漏洞 his last retort left (none in the first round)
        public Retort LastSaid;
        public End Result;
        public int Price;          // what it settled at, of a hundred
        public bool DugIn;         // he has dug in at his bottom (his 底线 now the way on down from it to 70)
        public int DigFull;        // his 底线 when he dug in
        public int Healed;         // what he got back the moment he dug in (the screen shows it, then sets it to 0)
        public bool? ForceDie;     // (for the screenshot run: the die comes, or not, whatever the luck)
        public int? ForceRoll;
        public Retort ForceRetort; // (for the screenshot run: what he says back next)

        public HaggleDuel(Haggler seller, Random rng)
        {
            Seller = seller;
            this.rng = rng;
            Resolve = seller.Resolve;
            Patience = PatienceFull;
            Thought = Wits;
            Pile.AddRange(Shuffle(Basic.Select(c => c.Copy())));
            Draw();
        }

        /// <summary>His price now: from a hundred at a full 底线 down to his bottom at none, rounded up to the 文; once he has
        /// dug in, from his bottom (at the 底线 he got back) down to 70 at none.</summary>
        public int Ask => DugIn
            ? Floor + (int)Math.Ceiling((Seller.Bottom - Floor) * (double)Resolve / DigFull - 1e-9)
            : Seller.Bottom + (int)Math.Ceiling((ListPrice - Seller.Bottom) * (double)Resolve / Seller.Resolve - 1e-9);

        public bool Over => Result != End.None;
        public bool AtBottom => Resolve <= 0;

        /// <summary>What he gets back digging in: the way from his bottom down to 70 at the rate (底线 per 文) he came
        /// down from a hundred to his bottom, at least one, at most a full 底线 (菜贩 4, 调料 6, 肉铺 10, a stall 8).</summary>
        public int DigAmount => Math.Clamp((int)Math.Ceiling(Seller.Resolve * (double)(Seller.Bottom - Floor) / (ListPrice - Seller.Bottom) - 1e-9),
                                           1, Seller.Resolve);

        /// <summary>His 底线 worn out while one's offer stands under his bottom (he won't sell at that, and his price can't
        /// come down to it): he digs in, his 底线 back up by DigAmount (once).</summary>
        void CheckDigIn()
        {
            if (Result != End.None || DugIn || Resolve > 0 || Offer <= 0 || Offer >= Seller.Bottom) return;
            DugIn = true;
            DigFull = Resolve = Healed = DigAmount;
        }

        /// <summary>The prices one may name now: in fives, under his price, not under 70.</summary>
        public IEnumerable<int> Offers()
        {
            for (int p = (Ask - 1) / Step * Step; p >= Floor; p -= Step) yield return p;
        }

        /// <summary>
        /// 出价 (once a round). One far under his price (20 or more) angers him: his next retort stings one more; but even
        /// odds he is taken aback, and one gets a new card by luck (Roll, then TakeDieCard with its face). A fair one
        /// brings him down a little to meet it (his 底线 one less).
        /// </summary>
        public (bool low, bool die) MakeOffer(int price)
        {
            if (Over || OfferMade || price >= Ask || price < Floor || price % Step != 0) return (false, false);
            Offer = price;
            OfferMade = true;
            bool low = Ask - price >= LowGap;
            if (low) Offended = true;
            else Resolve = Math.Max(0, Resolve - 1);
            bool die = low && (ForceDie ?? rng.NextDouble() < DieChance);
            CheckDigIn();
            CheckDeal();
            return (low, die);
        }

        /// <summary>The luck of a die, unseen: which of the six inspired cards one gets (the higher, the better).</summary>
        public int Roll() => ForceRoll ?? rng.Next(1, 7);

        public PleaCard TakeDieCard(int face)
        {
            var c = DieCards[Math.Clamp(face, 1, 6)].Copy();
            Hand.Add(c);
            return c;
        }

        public bool CanPlay(PleaCard card) => !Over && Hand.Contains(card) && card.Cost <= Thought;

        /// <summary>What a card would knock off his 底线 now (the boost of the card before it, doubled on his 漏洞).</summary>
        public int HitOf(PleaCard card) => (card.Hit + Boost) * (Gap == card.Kind ? 2 : 1);

        /// <summary>出牌: its 思绪 paid, his 底线 knocked down (his price with it), one's 耐心 mended or spent. A deal, if
        /// his price is down to one's offer.</summary>
        public (int hit, bool gap) Play(PleaCard card)
        {
            if (!CanPlay(card)) return (0, false);
            Thought -= card.Cost;
            Hand.Remove(card);
            if (card.Face == 0) Used.Add(card);   // (the die's cards are for once)
            bool gap = Gap == card.Kind;
            int hit = HitOf(card);
            Boost = card.Boost;
            Resolve = Math.Max(0, Resolve - hit);
            Patience = Math.Max(1, Math.Min(PatienceFull, Patience + card.Mend) - card.Nerve);   // (nerve spent never ends it)
            if (card.Hush) Hushed = true;
            CheckDigIn();
            CheckDeal();
            return (hit, gap);
        }

        void CheckDeal()
        {
            if (Result == End.None && Offer > 0 && Ask <= Offer)
            {
                Result = End.Deal;
                Price = Offer;
            }
        }

        /// <summary>就这个价: his price as it stands.</summary>
        public void TakeAsk()
        {
            if (Over) return;
            Result = End.Took;
            Price = Ask;
        }

        /// <summary>
        /// 结束本轮: he says something back. It stings one's 耐心 (one more if angry, none if hushed), may firm up his 底线
        /// or let it down, and leaves its 漏洞. Out of 耐心, one pays his price; else a new round: three 思绪 again, the hand
        /// filled to four, a new offer allowed.
        /// </summary>
        public (Retort said, int sting) EndRound()
        {
            if (Over) return (null, 0);
            var r = ForceRetort ?? Pick();
            ForceRetort = null;
            LastSaid = r;
            int sting = Hushed ? 0 : r.Sting + (Offended ? 1 : 0);
            Hushed = Offended = false;
            Resolve = Math.Clamp(Resolve + r.Firm, 0, DugIn ? DigFull : Seller.Resolve);
            Gap = r.Gap;
            Patience = Math.Max(0, Patience - sting);
            if (Patience == 0)
            {
                Result = End.Spent;
                Price = Ask;
                return (r, sting);
            }
            Round++;
            Thought = Wits;
            OfferMade = false;   // (the boost of a card stays for the next thing one says)
            Draw();
            CheckDigIn();        // (再让你一点 can take the last of it)
            CheckDeal();
            return (r, sting);
        }

        /// <summary>What he says: by the weights, more often 爱买不买 when angry, 再让一点 only once his 底线 is low.</summary>
        Retort Pick()
        {
            bool low = Resolve * 10 <= Seller.Resolve * 4;
            int W(Retort r) => r.When switch
            {
                Mood.Angry => Offended ? r.Weight * 6 : r.Weight,
                Mood.Soft => low ? r.Weight * 3 : 0,
                _ => r.Weight,
            };
            int total = Seller.Lines.Sum(W);
            int k = rng.Next(total);
            foreach (var r in Seller.Lines)
            {
                k -= W(r);
                if (k < 0) return r;
            }
            return Seller.Lines[0];
        }

        void Draw()
        {
            while (Hand.Count < HandSize)
            {
                if (Pile.Count == 0)
                {
                    if (Used.Count == 0) break;
                    Pile.AddRange(Shuffle(Used));
                    Used.Clear();
                }
                Hand.Add(Pile[^1]);
                Pile.RemoveAt(Pile.Count - 1);
            }
        }

        List<PleaCard> Shuffle(IEnumerable<PleaCard> cards)
        {
            var l = cards.ToList();
            for (int i = l.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (l[i], l[j]) = (l[j], l[i]);
            }
            return l;
        }

        /// <summary>The day's discount it comes to (what MarketDay.Settle takes): 0.15 for a deal at 85.</summary>
        public double Cut => Over ? (ListPrice - Price) / 100.0 : 0;
    }
}
