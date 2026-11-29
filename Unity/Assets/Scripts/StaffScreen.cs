using System;
using System.Linq;
using BianHe.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 伙计: the 店小二 (《玩法与数值》05). Each one's level, how long he has worked, his wage and what he can do; going up
    /// a level (and why not yet); taking on another (as many as the 声望 stage allows, once 第二关 is done); and the
    /// month's wages so far, the days to payday and anything owed.
    /// </summary>
    public class StaffScreen : MonoBehaviour
    {
        GameSession session;
        Canvas canvas;
        RectTransform list;
        Text summary, hireNote;
        Button hireButton;
        Text hireLabel;

        /// <summary>A 小二 went up a level (for the story's lines).</summary>
        public event Action<Waiter> Upgraded;

        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;

        public void Build(GameSession s)
        {
            session = s;
            canvas = UIKit.Canvas("Staff", 12);
            var veil = UIKit.Img(canvas.transform, "Veil", null, new Color(0.1f, 0.07f, 0.04f, 0.4f), Vector2.zero, Vector2.one);
            veil.gameObject.AddComponent<Button>().onClick.AddListener(Close);
            var page = UIKit.Rect(canvas.transform, "Page", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            page.sizeDelta = new Vector2(1500, 920);
            UIKit.Panel(page, UIKit.Paper);
            var t = UIKit.Rect(page, "Title", new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -110), new Vector2(-40, -20));
            UIKit.Label(t, Loc.T("伙计"), 52, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);
            var close = UIKit.Rect(page, "Close", new Vector2(1, 1), new Vector2(1, 1));
            close.pivot = new Vector2(1, 1);
            close.anchoredPosition = new Vector2(-24, -24);
            close.sizeDelta = new Vector2(150, 80);
            UIKit.Button(close, Loc.T("关上"), 34, UIKit.Card, UIKit.Ink, Close);
            var sum = UIKit.Rect(page, "Summary", new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -200), new Vector2(-60, -112));
            summary = UIKit.Label(sum, "", 28, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(18);
            list = UIKit.Rect(page, "List", new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -760), new Vector2(-60, -210));

            var hire = UIKit.Rect(page, "Hire", new Vector2(0, 0), new Vector2(0, 0));
            hire.pivot = new Vector2(0, 0);
            hire.anchoredPosition = new Vector2(60, 40);
            hire.sizeDelta = new Vector2(380, 100);
            hireButton = UIKit.Button(hire, Loc.T("招一名小二"), 36, UIKit.Accent, Color.white, Hire);
            hireLabel = hire.GetComponentInChildren<Text>();
            var hn = UIKit.Rect(page, "HireNote", new Vector2(0, 0), new Vector2(1, 0), new Vector2(470, 40), new Vector2(-60, 140));
            hireNote = UIKit.Label(hn, "", 28, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(18);
            canvas.gameObject.SetActive(false);
        }

        public void Open()
        {
            Refresh();
            canvas.gameObject.SetActive(true);
        }

        public void Close() => canvas.gameObject.SetActive(false);

        void Hire()
        {
            if (session.HireWaiter()) Refresh();
        }

        void Upgrade(Waiter w)
        {
            if (!session.UpgradeWaiter(w)) return;
            Refresh();
            Upgraded?.Invoke(w);
        }

        /// <summary>What a 小二 of a level can do.</summary>
        string Can(Waiter w)
        {
            var st = session.Staff;
            string s = Loc.T("迎客、记单、传菜、收桌，派他去追跑单");
            if (w.Level >= 2) s += Loc.T("；按客人口味推荐（准七成），传菜快一成，跟你去集市学砍价");
            if (w.Level >= 3) s = Loc.T("迎客、记单、传菜、收桌，派他去追跑单；按客人口味推荐（准九成），传菜快两成，会验货");
            if (w.Level >= 2) s += w.Bargains ? Loc.T("；已学会砍价") : Loc.F("；看你砍价成功 {0}/{1} 次", w.BargainWins, st.Rules.BargainWinsToLearn);
            return s;
        }

        void Refresh()
        {
            foreach (Transform c in list) Destroy(c.gameObject);
            var st = session.Staff;
            int day = session.Day.Day;
            if (!st.Unlocked && st.Waiters.Count == 0)
            {
                var none = UIKit.Rect(list, "None", Vector2.zero, Vector2.one);
                UIKit.Label(none, Loc.T("还没有店小二。第二关招待完国子监学生后，会有人来应聘。"), 34, UIKit.InkSoft).Fit(20);
            }
            const float h = 170;
            int k = 0;
            foreach (var w in st.Waiters)
            {
                var row = UIKit.Rect(list, "Waiter" + w.Id, new Vector2(0, 1), new Vector2(1, 1));
                row.pivot = new Vector2(0.5f, 1);
                row.anchoredPosition = new Vector2(0, -k * (h + 14));
                row.sizeDelta = new Vector2(0, h);
                UIKit.Panel(row, UIKit.Card, false);
                var name = UIKit.Rect(row, "Name", new Vector2(0, 0.5f), new Vector2(0, 1), new Vector2(24, 0), new Vector2(460, -8));
                string when = day < w.StartDay ? Loc.T("明天起上工") : Loc.F("上工第 {0} 天", day - w.StartDay + 1);
                UIKit.Label(name, Loc.F("{0} · {1} 级 · {2}", w.Name, w.Level, when), 34, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(20);
                var wage = UIKit.Rect(row, "Wage", new Vector2(0, 0.5f), new Vector2(0, 1), new Vector2(470, 0), new Vector2(820, -8));
                UIKit.Label(wage, Loc.F("工钱每月 {0} 文", st.Wage(w) / 100), 30, UIKit.Ink, TextAnchor.MiddleLeft).Fit(18);
                var can = UIKit.Rect(row, "Can", new Vector2(0, 0), new Vector2(1, 0.5f), new Vector2(24, 6), new Vector2(-380, 0));
                UIKit.Label(can, Can(w), 26, UIKit.InkSoft, TextAnchor.UpperLeft).Fit(16);

                var up = UIKit.Rect(row, "Up", new Vector2(1, 0.5f), new Vector2(1, 0.5f));
                up.pivot = new Vector2(1, 0.5f);
                up.anchoredPosition = new Vector2(-20, 18);
                up.sizeDelta = new Vector2(330, 84);
                string why = st.CantUpgrade(w, session.Stage, day, session.Cash);
                if (w.Level < 3)
                {
                    var b = UIKit.Button(up, Loc.F("升 {0} 级 · {1} 文", w.Level + 1, st.UpgradeFee(w) / 100), 30,
                        why == null ? UIKit.Good : UIKit.Locked, why == null ? Color.white : UIKit.InkSoft, () => Upgrade(w));
                    b.interactable = why == null;
                    if (why != null)
                    {
                        var wn = UIKit.Rect(row, "Why", new Vector2(1, 0), new Vector2(1, 0));
                        wn.pivot = new Vector2(1, 0);
                        wn.anchoredPosition = new Vector2(-20, 8);
                        wn.sizeDelta = new Vector2(360, 56);
                        UIKit.Label(wn, why, 22, UIKit.InkSoft, TextAnchor.MiddleRight).Fit(14);
                    }
                }
                k++;
            }

            string pay = st.Waiters.Count == 0 ? "" :
                Loc.F("这个月工钱已记 {0} 文，第 {1} 天打烊时发（还有 {2} 天）", st.Accrued / 100, day + st.DaysToPayday(day), st.DaysToPayday(day));
            if (st.Owed > 0) pay += Loc.F("；还欠 {0} 文", st.Owed / 100);
            if (st.AutoChase) pay += Loc.T("；跑单的客人小二会自己去追");
            summary.text = Loc.F("钱 {0} 文", session.Cash / 100) + (pay.Length > 0 ? (Loc.English ? "  ·  " : "　·　") + pay : "");

            string cant = st.CantHire(session.Stage, session.Cash);
            hireButton.interactable = cant == null;
            hireButton.image.color = cant == null ? UIKit.Accent : UIKit.Locked;
            hireLabel.text = st.HireFee > 0 ? Loc.F("招一名小二 · {0} 文", st.HireFee / 100) : Loc.T("招一名小二");
            hireLabel.color = cant == null ? Color.white : UIKit.InkSoft;
            hireNote.text = cant ?? (session.Day.Phase == DayPhase.BeforeOpening ? Loc.T("今天就上工") : Loc.T("明天起上工"));
        }
    }
}
