using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 正店比拼's two boards (the trial's version, 总文档第一部分 06 and 《玩法与数值》10): before it starts, the three rival
    /// shops' scores from their last match and how the score is made up, with 开始比拼 or not yet; after it, the four
    /// shops ranked, the player's own parts beside the rivals'.
    /// </summary>
    public class ContestScreen : MonoBehaviour
    {
        GameSession session;
        Canvas canvas;
        RectTransform panel, rows;
        Text title, note;
        RectTransform startButton, laterButton, okButton;
        int answer;   // 0 waiting, 1 start, 2 not yet / done

        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;

        static readonly string[] PartNames = { "顾客评价", "接待人数", "准时上菜", "营业收益", "特殊顾客" };

        public void Build(GameSession s)
        {
            session = s;
            canvas = UIKit.Canvas("Contest", 28);
            var veil = UIKit.Img(canvas.transform, "Veil", null, new Color(0.1f, 0.07f, 0.04f, 0.45f), Vector2.zero, Vector2.one);
            veil.raycastTarget = true;
            panel = UIKit.Rect(canvas.transform, "Board", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            panel.sizeDelta = new Vector2(1500, 900);
            UIKit.Panel(panel, UIKit.Paper);
            var tab = UIKit.Window(panel);
            var t = UIKit.Rect(panel, "Title", new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -120), new Vector2(-40, -24));
            title = UIKit.Title(tab, t, "", 54);   // (on one line on the tab, the tab bigger for "Great Tavern Contest · First!")
            var n = UIKit.Rect(panel, "Note", new Vector2(0, 1), new Vector2(1, 1), new Vector2(70, -250), new Vector2(UIKit.HasKit ? -150 : -70, -124));   // (short of the tassel)
            note = UIKit.Label(n, "", 28, UIKit.InkSoft, TextAnchor.UpperLeft).Fit(18);
            rows = UIKit.Rect(panel, "Rows", new Vector2(0, 1), new Vector2(1, 1), new Vector2(70, -720), new Vector2(-70, -260));

            startButton = Btn("Start", Loc.T("开始比拼"), UIKit.Accent, Color.white, new Vector2(-200, 40), () => answer = 1);
            laterButton = Btn("Later", Loc.T("再准备一下"), UIKit.Card, UIKit.Ink, new Vector2(200, 40), () => answer = 2);
            okButton = Btn("OK", Loc.T("好"), UIKit.Accent, Color.white, new Vector2(0, 40), () => answer = 2);
            canvas.gameObject.SetActive(false);
        }

        RectTransform Btn(string name, string label, Color bg, Color fg, Vector2 at, UnityEngine.Events.UnityAction act)
        {
            var rt = UIKit.Rect(panel, name, new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            rt.pivot = new Vector2(0.5f, 0);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(340, 96);
            UIKit.Button(rt, label, 38, bg, fg, act);
            return rt;
        }

        void Row(int k, string name, IEnumerable<string> cells, int total, bool mine)
        {
            const float h = 74;
            var rt = UIKit.Rect(rows, "Row" + k, new Vector2(0, 1), new Vector2(1, 1));
            rt.pivot = new Vector2(0.5f, 1);
            rt.anchoredPosition = new Vector2(0, -k * (h + 8));
            rt.sizeDelta = new Vector2(0, h);
            if (k > 0) UIKit.Panel(rt, mine ? UIKit.Hex("#f3d9a6") : UIKit.Card, false);
            var all = new List<string> { name };
            all.AddRange(cells);
            all.Add(total >= 0 ? total.ToString() : Loc.T("总分"));
            float[] widths = { 0.3f, 0.11f, 0.11f, 0.11f, 0.11f, 0.11f, 0.15f };
            float x = 0;
            for (int c = 0; c < all.Count && c < widths.Length; c++)
            {
                var cell = UIKit.Rect(rt, "C" + c, new Vector2(x, 0), new Vector2(x + widths[c], 1));
                if (UIKit.HasKit && c == 0) cell.offsetMin = new Vector2(30, 0);                // (off the plaque's curled ends)
                if (UIKit.HasKit && c == all.Count - 1) cell.offsetMax = new Vector2(-24, 0);
                var lab = UIKit.Label(cell, all[c], k == 0 ? 26 : 32, k == 0 ? UIKit.InkSoft : UIKit.Ink,
                    c == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, c == all.Count - 1 && k > 0 ? FontStyle.Bold : FontStyle.Normal).Fit(16);
                x += widths[c];
            }
        }

        void Clear()
        {
            foreach (Transform c in rows) Destroy(c.gameObject);
        }

        void Header() => Row(0, Loc.T("正店"), PartNames.Select(Loc.T), -1, false);

        static string Rival(string zh) => Loc.T(zh);

        /// <summary>Before the 比拼: the rivals' last scores and how scoring works; true if the player starts it now.</summary>
        public IEnumerator AskStart(Action<bool> done)
        {
            Clear();
            title.text = Loc.T("正店比拼");
            note.text = Loc.T("一局完整的营业：先采购备料，开门六分钟接客，打烊后和三家正店用同一套公式算分（满分 1000）。今天会有一位特殊顾客。下面是三家对手上一场的成绩。");
            Header();
            var c = session.Data.Contest;
            int k = 1;
            foreach (var r in c.Rivals)
                Row(k++, Rival(r.name), r.parts.Length == 5 ? r.parts.Select(x => x.ToString()) : Enumerable.Repeat("-", 5), r.total, false);
            startButton.gameObject.SetActive(true);
            laterButton.gameObject.SetActive(true);
            okButton.gameObject.SetActive(false);
            answer = 0;
            canvas.gameObject.SetActive(true);
            while (answer == 0) yield return null;
            canvas.gameObject.SetActive(false);
            done?.Invoke(answer == 1);
        }

        /// <summary>After the 比拼: the four shops by total, the player's own parts beside the rivals'.</summary>
        public IEnumerator ShowResult(ContestResult r)
        {
            Clear();
            title.text = r.Won ? Loc.T("正店比拼 · 第一") : Loc.F("正店比拼 · 第 {0} 名", r.Rank);
            note.text = Loc.F("付款 {0} 人（好评 {1}，一般 {2}，差评 {3}），准时上齐 {4} 人，毛收益 {5} 文。",
                r.Paid, r.Good, r.Normal, r.Bad, r.OnTime, r.Gross / 100);
            Header();
            var c = session.Data.Contest;
            var all = c.Rivals.Select(x => (name: Rival(x.name), parts: x.parts, total: x.total, mine: false))
                .Append((name: string.IsNullOrEmpty(session.ShopName) ? Loc.T("本店") : session.ShopName, parts: r.Parts, total: r.Total, mine: true))
                .OrderByDescending(x => x.total).ThenByDescending(x => x.mine).ToList();
            int k = 1;
            foreach (var x in all) Row(k++, $"{k - 1}. {x.name}", x.parts.Select(v => v.ToString()), x.total, x.mine);
            startButton.gameObject.SetActive(false);
            laterButton.gameObject.SetActive(false);
            okButton.gameObject.SetActive(true);
            answer = 0;
            canvas.gameObject.SetActive(true);
            while (answer == 0) yield return null;
            canvas.gameObject.SetActive(false);
        }

        /// <summary>For the demo recording: as if 开始比拼 (or 好) were tapped.</summary>
        public void DemoAnswer(bool start) => answer = start ? 1 : 2;
    }
}
