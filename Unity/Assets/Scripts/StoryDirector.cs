using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// Plays 《剧情与对话》 at its moments in the game (DialogueScreen shows the lines; scenes queue up and play one at a
    /// time): 第一关 from the shop's name to the first table's bill, 第二关 the next business day with the students and
    /// the first 小二, the 小二's first day and his rises, the 熟客 visits, the 时空门's first upgrade and the first 可乐, the
    /// 仙人, 跑单 (with the 5-second prompt to send a 小二), the invitation, the 正店比拼 (the emperor, the change of taste,
    /// the reveal and the result) and the ending. Choices in 第一关 and 第二关 change what the table orders and how it is
    /// judged (GameSession.ChapterOrder, ScriptReview, SendAway). Each scene plays once (flag seen_&lt;scene&gt;) except
    /// where it is meant to come back. Guests' small talk goes into their table's bubble (the story's barks).
    /// </summary>
    public class StoryDirector : MonoBehaviour
    {
        GameSession session;
        DialogueScreen dialogue;
        Action<string> notice;
        Action<int, string, float> bubble;
        readonly Queue<(string scene, Party party, Plate plate, JArray extra)> queue = new();
        readonly Dictionary<int, string> reviewLines = new();   // a story table's scripted 结账评价, by party
        readonly System.Random rng = new();
        bool playing;

        /// <summary>The story is on (normal play; off in the screenshot and demo runs).</summary>
        public bool On = true;

        /// <summary>Asked before a scene starts: false holds it (the cooking screen's dish flying, a panel animating …).</summary>
        public Func<bool> Ready = () => true;

        /// <summary>The 比拼's result board (ContestScreen), shown between the reveal and the win or loss.</summary>
        public ContestScreen contest;

        // the 跑单 prompt: who is making for the door (two at once on the 比拼), and the button that sends a 小二 after him
        Canvas promptCanvas;
        RectTransform prompt;
        Text promptText;
        readonly List<Party> runners = new();

        public void Setup(GameSession s, DialogueScreen d, Action<string> notice, Action<int, string, float> bubble)
        {
            session = s;
            dialogue = d;
            this.notice = notice;
            this.bubble = bubble;
            var sv = s.Service;
            sv.Seated += OnSeated;
            sv.PlateServed += OnServed;
            sv.WentLate += OnLate;
            sv.Paid += OnPaid;
            sv.RunawayStarted += OnRunaway;
            sv.RunawayEnded += OnRunawayEnded;
            s.AchievementUnlocked += a => { if (On) notice(Loc.F("获得成就「{0}」", Loc.T(a))); };
            BuildPrompt();
        }

        bool Seen(string scene) => session.Flags.Contains("seen_" + scene);

        /// <summary>Queues a scene (once, unless again).</summary>
        void Queue(string scene, Party party = null, Plate plate = null, bool again = false, JArray extra = null)
        {
            if (!On || !dialogue.Has(scene) && extra == null) return;
            if (!again && (Seen(scene) || queue.Any(q => q.scene == scene))) return;
            queue.Enqueue((scene, party, plate, extra));
        }

        /// <summary>The market page is up (第一关's line on the delivery waits until it is closed).</summary>
        public Func<bool> MarketOpen = () => false;

        void Update()
        {
            if (!On) return;
            // 第一关: back from the first morning's buying, the delivery looked over
            if (session.Day.Day == 1 && session.Food.Bought > 0 && !MarketOpen() && !Seen("ch1_inspect")) Queue("ch1_inspect");
            if (playing || dialogue.Busy || queue.Count == 0 || !Ready()) return;
            StartCoroutine(PlayNext());
        }

        IEnumerator PlayNext()
        {
            playing = true;
            var (scene, party, plate, extra) = queue.Dequeue();
            session.Flags.Add("seen_" + scene);
            yield return dialogue.Play(scene, (effect, option) => Apply(effect, option, party, plate), extra);
            After(scene, party);
            playing = false;
        }

        /// <summary>Waits for every queued scene to have played.</summary>
        public IEnumerator Idle()
        {
            while (On && (playing || dialogue.Busy || queue.Count > 0)) yield return null;
        }

        public bool Busy => On && (playing || dialogue.Busy || queue.Count > 0);

        // ------------------------------------------------------------------ the beginning

        /// <summary>A new game: the shop's name, then 第一关's opening (before the first morning's buying).</summary>
        public IEnumerator Begin()
        {
            if (!On) yield break;
            // the chef's own name first (the user, 2026-12-01: "厨师的昵称也可以自己取"; a game saved before there was one is
            // asked too, once): the story says it where it said 厨师
            if (string.IsNullOrEmpty(session.ChefName))
                yield return dialogue.AskName(Loc.T("厨师"), n => session.ChefName = n, Loc.T("昵称"), Loc.T("你叫什么名字？"),
                                              Loc.T("系统和客人会这样叫你"), "chef_name");
            if (Seen("ch1_intro")) yield break;
            if (string.IsNullOrEmpty(session.ShopName))
                yield return dialogue.AskName(Loc.T("汴河小馆"), n => session.ShopName = n);
            Queue("ch1_intro");
            yield return Idle();
        }

        /// <summary>The first time the market opens on day one: 第一关's walk to the market (before the page opens).</summary>
        public IEnumerator BeforeMarket()
        {
            if (!On || session.Day.Day != 1 || Seen("ch1_market")) yield break;
            Queue("ch1_market");
            yield return Idle();
        }

        /// <summary>A morning: what it brings (the ending, the 二楼 open, the 时空门's upgrade, the invitation …).</summary>
        public void Morning()
        {
            if (!On) return;
            if (session.JustWon) Queue("ending");
            var p = session.Premises;
            if (p.Expanded && p.ExpansionDay == session.Day.Day - 1) Queue("expansion_done");
            if (session.PortalJustOpened) Queue("portal_upgrade");
            if (session.JustInvited) Queue("invite");
            var st = session.Staff;
            if (st.Waiters.Count > 0 && st.DaysToPayday(session.Day.Day) == 3)
                notice(Loc.F("3 天后发工钱，约 {0} 文", st.DueOnPayday(session.Day.Day) / 100));
            if (st.Owed > 0) notice(Loc.F("还欠小二工钱 {0} 文：欠薪的小二这个月学不了砍价", st.Owed / 100));
        }

        /// <summary>The first 可乐 through the 时空门: 可乐鸡翅试菜.</summary>
        public void AfterPortal()
        {
            if (session.ColaJustBrought)
            {
                session.ColaJustBrought = false;
                Queue("cola_wings");
            }
        }

        public void WaiterUp(Waiter w)
        {
            if (w.Level == 2) Queue("waiter_l2");
            else if (w.Level == 3) Queue("waiter_l3");
        }

        // ------------------------------------------------------------------ the tables

        void OnSeated(Party p)
        {
            if (!On) return;
            switch (p.Script)
            {
                case "ch1": Queue("ch1_arrive", p, again: true); return;
                case "ch2": Queue("ch2_arrive", p, again: true); return;
                case "immortal": Queue("immortal_arrive", p, again: true); return;
                case "emperor": Queue("emperor_arrive", p); return;
            }
            if (p.Script?.StartsWith("regular_") == true) { Queue(p.Script, p); return; }
            if (session.ContestToday && !tasteAsked && GameSession.NowMs - session.Day.OpenedAtMs >= session.Data.Contest.TasteChangeMs)
            {
                tasteAsked = true;
                Queue("contest_taste", p, again: true, extra: TasteChoice());
                return;
            }
            var w = session.Staff.OnDuty(session.Day.Day).FirstOrDefault();
            if (w != null && !Seen("waiter_first")) Queue("waiter_first", p);
            else if (rng.NextDouble() < 0.35 && dialogue.Bark(p.Type, "arrive", rng) is { } line) bubble(p.Table, line, 3.5f);
        }

        bool tasteAsked;

        /// <summary>A new 比拼 day: its once-a-day happenings start over.</summary>
        public void ContestDay()
        {
            tasteAsked = false;
            rushSaid = false;
        }

        bool rushSaid;

        JArray TasteChoice()
        {
            var options = new JArray
            {
                new JObject { ["id"] = "self", ["zh"] = "亲自确认：清淡、分着吃", ["en"] = "Check it yourself: mild, shared", ["effect"] = "contest_mild" },
            };
            if (session.Staff.OnDuty(session.Day.Day).Any(w => w.Level >= 2))
                options.Add(new JObject { ["id"] = "waiter", ["zh"] = "交给小二推荐", ["en"] = "Let the waiter suggest", ["effect"] = "contest_mild" });
            return new JArray { new JObject { ["choice"] = options } };
        }

        void OnServed(Party p, Plate plate)
        {
            if (!On) return;
            if (p.Script == "ch1" && plate.Quality == Quality.Underdone) Queue("ch1_taste", p, plate);
            if (p.Script == "ch1" && p.AllServed && p.Plates.Sum(x => x.Dish.Satiety) < 0.9 * p.Counted.Sum(g => session.Data.Profiles[g.Type].TargetSatiety))
                Queue("ch1_portion", p);
            if (p.Script == "ch2") Queue("ch2_spill", p);
        }

        void OnLate(Party p)
        {
            if (!On) return;
            if (p.Script == "ch1") Queue("ch1_late", p);
        }

        void OnPaid(Party p)
        {
            if (!On) return;
            switch (p.Script)
            {
                case "ch1": Queue("ch1_done", p); break;
                case "ch2": Queue("ch2_done", p); break;
                case "immortal": Queue(session.Flags.Contains(GameSession.ImmortalDone) ? "immortal_pass" : "immortal_fail", p, again: true); break;
                case "emperor":
                    Queue(p.Plates.FirstOrDefault() is { ByHand: true, Quality: Quality.Perfect or Quality.Immortal } ? "emperor_best" : "emperor_good", p);
                    break;
            }
            if (p.Script?.StartsWith("regular_") == true) Queue(p.Script + "_after", p);
            // what they say on the way out: the story's line for its own tables, a guest's word on a new dish, small talk
            string say = reviewLines.TryGetValue(p.Id, out var r) ? r : null;
            if (say == null && p.Counted.FirstOrDefault(g => g.Reaction != null) is { } novel)
            {
                // the story's words on the 时空门's first dishes: 番茄炒蛋, 宫保鸡丁 (the first taste of chili), 可乐鸡翅
                var dish = novel.Plates.FirstOrDefault(x => x.Dish.IsNovel)?.Dish ?? p.Plates.First(x => x.Dish.IsNovel).Dish;
                say = dish.Id switch
                {
                    "D06" => dialogue.Reaction("tomato", novel.Reaction, rng),
                    "D07" => dialogue.Reaction("chili_first", null, rng),
                    "D08" => dialogue.Reaction("cola", novel.Reaction, rng),
                    _ => null,
                };
            }
            if (say == null && p.Script == null && rng.NextDouble() < 0.6)
            {
                int good = p.Counted.Count(g => g.Review == Review.Good), bad = p.Counted.Count(g => g.Review == Review.Bad);
                string bucket = p.Late ? "late" : bad > good ? "bad" : good * 2 >= p.Counted.Count() ? "good" : "normal";
                say = dialogue.Bark(p.Type, bucket, rng);
            }
            if (say != null) bubble(p.Table, say, 4f);
        }

        // ------------------------------------------------------------------ what the choices do

        void Apply(string effect, JObject option, Party p, Plate plate)
        {
            if (option?["review"] is JObject review && p != null)
                reviewLines[p.Id] = (string)review[Loc.English ? "en" : "zh"] is { } t ? t.Replace("{shop}", session.ShopName) : null;
            switch (effect)
            {
                case "ch1_order_A":
                    session.ChapterOrder(p, "ch1");
                    if (session.ToppedUp) notice(Loc.T("（教学关：缺的食材系统先补上了）"));
                    break;
                case "ch2_order_A":
                    session.ChapterOrder(p, "ch2");
                    if (session.ToppedUp) notice(Loc.T("（教学关：缺的食材系统先补上了）"));
                    break;
                case "ch2_C2":
                    session.ChapterOrder(p, "ch2");
                    session.ScriptReview(p, 0, Review.Normal);
                    break;
                case "ch1_leave":
                case "ch2_leave":
                    session.SendAway(p);
                    break;
                case "ch1_C1":
                    session.Service.ExplainWait(p);
                    p.Waived = true;
                    break;
                case "ch1_C2":
                case "ch1_E2":
                case "ch2_E2":
                    session.ScriptReview(p, effect == "ch1_E2" ? 2 : 0, Review.Normal);
                    break;
                case "ch1_D1":
                    if (plate != null)
                    {
                        var g = p.Counted.FirstOrDefault(x => x.Plates.Contains(plate)) ?? p.Counted.First();
                        session.Service.AddPlate(p, plate.Dish, GameSession.NowMs, g, remakes: plate);
                        g.Forced = Review.Good;
                    }
                    session.AddRegular(5, "worker", 2, session.Day.Day + 2, session.Day.Day + 4);
                    break;
                case "ch1_D2":
                    if (plate != null)
                    {
                        var g = p.Counted.FirstOrDefault(x => x.Plates.Contains(plate)) ?? p.Counted.First();
                        g.Forced = Review.Bad;
                    }
                    break;
                case "ch1_E1":
                    session.Service.AddPlate(p, session.Data.Recipes.First(r => r.Id == "D02"), GameSession.NowMs, p.Counted.ElementAtOrDefault(2));
                    break;
                case "contest_mild":
                    session.MakeMild(p);
                    break;
            }
        }

        /// <summary>After a scene: what it leaves behind.</summary>
        void After(string scene, Party p)
        {
            switch (scene)
            {
                case "ch2_done":
                    notice(Loc.T("店小二明天起上工：他会端菜、照看前堂（点「伙计」看他）"));
                    break;
                case "invite":
                    notice(Loc.T("早上点「开始比拼」就能参加正店比拼；也可以先照常营业，备好人手和库存"));
                    break;
                case "cola_wings":
                    break;
            }
        }

        // ------------------------------------------------------------------ 跑单

        void BuildPrompt()
        {
            promptCanvas = UIKit.Canvas("Runaway", 26);
            prompt = UIKit.Rect(promptCanvas.transform, "Prompt", new Vector2(0.5f, 1), new Vector2(0.5f, 1));
            prompt.pivot = new Vector2(0.5f, 1);
            prompt.anchoredPosition = new Vector2(0, -150);
            prompt.sizeDelta = new Vector2(900, 120);
            UIKit.Panel(prompt, UIKit.Fire);
            // (on the kit's yellow plaque: dark words, clear of its curled left end)
            var text = UIKit.Rect(prompt, "Text", Vector2.zero, Vector2.one, new Vector2(UIKit.HasKit ? 64 : 24, 0), new Vector2(-300, 0));
            promptText = UIKit.Label(text, "", 32, UIKit.HasKit ? UIKit.Ink : Color.white, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(18);
            var go = UIKit.Rect(prompt, "Chase", new Vector2(1, 0.5f), new Vector2(1, 0.5f));
            go.pivot = new Vector2(1, 0.5f);
            go.anchoredPosition = new Vector2(-16, 0);
            go.sizeDelta = new Vector2(260, 92);
            UIKit.Button(go, Loc.T("派小二去追"), 34, UIKit.Paper, UIKit.Ink, Chase);
            prompt.gameObject.SetActive(false);
        }

        void OnRunaway(Party p)
        {
            if (!On) return;
            if (!Seen("runaway_start")) Queue("runaway_start", p);
            if (session.Staff.AutoChase) return;   // a free 小二 goes by himself
            runners.Add(p);
        }

        /// <summary>The prompt's button: a free 小二 goes after the 跑单客 who left first (if anyone is free).</summary>
        public void Chase()
        {
            runners.RemoveAll(r => r.State != PartyState.Running);
            if (runners.Count == 0) return;
            var first = runners[0];
            if (!session.ChaseRunaway(first))
            {
                notice(dialogue.Line("runaway_busy", 0) ?? Loc.T("店小二都在忙，没人能去追"));
                return;
            }
            runners.Remove(first);   // (caught: RunawayEnded has most likely taken him off already)
        }

        void OnRunawayEnded(Party p, bool escaped)
        {
            if (!On) return;
            runners.Remove(p);
            if (escaped)
            {
                notice(dialogue.Line("runaway_escaped", 0) ?? Loc.T("客人已经走远了"));
                return;
            }
            var line = dialogue.Line("runaway_caught", 0);
            if (line != null) bubble(p.Table, line, 3f);
            if (session.Staff.AutoChase) Queue("runaway_auto");
        }

        void LateUpdate()
        {
            runners.RemoveAll(r => r.State != PartyState.Running);
            bool show = On && runners.Count > 0 && !dialogue.Busy;
            if (prompt.gameObject.activeSelf != show) prompt.gameObject.SetActive(show);
            if (!show) return;
            long left = Math.Max(0, runners[0].RunUntilMs - GameSession.NowMs);
            promptText.text = runners.Count > 1
                ? Loc.F("{0} 位客人没结账就往外走！{1:0.0} 秒内派小二去追", runners.Count, left / 1000.0)
                : Loc.F("有客人没结账就往外走！{0:0.0} 秒内派小二去追", left / 1000.0);
        }

        // ------------------------------------------------------------------ the 比拼

        /// <summary>Per frame on the 比拼: two groups come at once at 1:40 (said, not stopped for); at 5:00 a table wants it
        /// 清淡 and shared: the next to sit down, or, if all today's guests are in already, the last table to order that
        /// has nothing served yet.</summary>
        public void ContestTick()
        {
            if (!On || !session.ContestToday || session.Day.Phase != DayPhase.Service) return;
            long since = GameSession.NowMs - session.Day.OpenedAtMs;
            if (!rushSaid && since >= session.Data.Contest.RushMs)
            {
                rushSaid = true;
                notice(dialogue.Line("contest_rush", 0) ?? Loc.T("一下来了两组客人"));
            }
            var sv = session.Service;
            if (tasteAsked || since < session.Data.Contest.TasteChangeMs || sv.GuestsArrived < sv.Planned ||
                sv.Parties.Any(x => x.State == PartyState.AtDoor)) return;
            var table = sv.Parties.Where(x => x.Script == null && x.State == PartyState.Waiting && x.Plates.All(pl => !pl.Served))
                .OrderByDescending(x => x.OrderedMs).FirstOrDefault();
            if (table == null) return;
            tasteAsked = true;
            Queue("contest_taste", table, again: true, extra: TasteChoice());
        }

        /// <summary>The 比拼's closing: the reveal of the special customer, the board, then first place or not.</summary>
        public IEnumerator ContestResult(ContestResult r)
        {
            if (r == null) yield break;
            Queue("contest_reveal", again: true);
            if (r.EmperorBest) Queue("contest_reveal_praise", again: true);
            yield return Idle();
            if (contest != null) yield return contest.ShowResult(r);
            if (r.Won) Queue("contest_win", again: true);
            else
            {
                rank = r.Rank;
                Queue("contest_lose", again: true);
            }
            yield return Idle();
        }

        int rank;

        /// <summary>{shop} and {rank} in the story's lines.</summary>
        public string Fill(string s)
        {
            s = s.Replace("{shop}", session?.ShopName ?? "").Replace("{rank}", rank.ToString());
            // the chef by the player's name for them, where the story says 厨师 / the chef (as it was if they kept that)
            if (session?.CustomChefName is { } name)
                s = Loc.English
                    ? s.Replace("The chef's", name + "'s").Replace("the chef's", name + "'s").Replace("The chef", name).Replace("the chef", name)
                    : s.Replace("厨师", name);
            return s;
        }
    }
}
