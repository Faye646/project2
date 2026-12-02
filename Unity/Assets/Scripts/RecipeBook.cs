using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 菜谱: every dish of the game (《菜谱与食材》), the ones unlocked bright, the others with what opens them. A dish
    /// picked shows its ingredients, price, cooking time, how far it is from 自动做菜, whether it is on today's menu (it can
    /// be taken off and put back), and its card (《菜谱与食材》10 科普卡: for a dish named in the Song records, the name as
    /// recorded, the source, the passage, what can be said for certain and what the game makes of it; for a later
    /// dish, that it is a later recipe and the checked facts). A second page lists the achievements.
    /// </summary>
    public class RecipeBook : MonoBehaviour
    {
        GameSession session;
        JObject cards;
        Canvas canvas;
        RectTransform listContent, detail, achievements, recipesPage;
        Image tabRecipes, tabAchievements;
        Recipe shown;

        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;

        static string Tr(JToken t) => t == null ? "" : (string)t[Loc.English ? "en" : "zh"] ?? (string)t["zh"] ?? "";

        public void Build(GameSession s)
        {
            session = s;
            var asset = Resources.Load<TextAsset>("Story/cards");
            cards = asset != null ? JObject.Parse(asset.text) : new JObject();
            canvas = UIKit.Canvas("RecipeBook", 12);
            var veil = UIKit.Img(canvas.transform, "Veil", null, new Color(0.1f, 0.07f, 0.04f, 0.4f), Vector2.zero, Vector2.one);
            veil.gameObject.AddComponent<Button>().onClick.AddListener(Close);
            var page = UIKit.Rect(canvas.transform, "Page", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            page.sizeDelta = new Vector2(1760, 980);
            UIKit.Panel(page, UIKit.Paper);
            UIKit.Window(page, tab: false);   // (its own two tabs at the top left)

            // the two pages' tabs and 关上
            tabRecipes = Tab(page, "TabRecipes", Loc.T("菜谱"), 40, () => ShowPage(false));
            tabAchievements = Tab(page, "TabAchievements", Loc.T("成就"), 300, () => ShowPage(true));
            UIKit.CloseButton(page, Close);

            recipesPage = UIKit.Rect(page, "Recipes", Vector2.zero, Vector2.one, new Vector2(30, 30), new Vector2(-30, -120));
            // the list of dishes down the left, scrolling
            var scroll = UIKit.Rect(recipesPage, "List", new Vector2(0, 0), new Vector2(0, 1), new Vector2(0, UIKit.HasKit ? 96 : 0), new Vector2(620, 0));   // (above the frame's hills)
            UIKit.Panel(scroll, UIKit.Card, false);
            var sr = scroll.gameObject.AddComponent<ScrollRect>();
            sr.horizontal = false;
            sr.movementType = ScrollRect.MovementType.Clamped;
            var viewport = UIKit.Rect(scroll, "Viewport", Vector2.zero, Vector2.one, new Vector2(10, 10), new Vector2(-10, -10));
            viewport.gameObject.AddComponent<RectMask2D>();
            listContent = UIKit.Rect(viewport, "Content", new Vector2(0, 1), new Vector2(1, 1));
            listContent.pivot = new Vector2(0.5f, 1);
            sr.viewport = viewport;
            sr.content = listContent;
            sr.scrollSensitivity = 40;

            detail = UIKit.Rect(recipesPage, "Detail", Vector2.zero, Vector2.one, new Vector2(650, 0), Vector2.zero);

            achievements = UIKit.Rect(page, "Achievements", Vector2.zero, Vector2.one, new Vector2(40, 40), new Vector2(UIKit.HasKit ? -120 : -40, -130));   // (short of the tassel)
            canvas.gameObject.SetActive(false);
        }

        Image Tab(RectTransform page, string name, string label, float x, UnityEngine.Events.UnityAction act)
        {
            var rt = UIKit.Place(page, name, x, 24, 240, 80);
            return UIKit.Button(rt, label, 38, UIKit.Card, UIKit.Ink, act).image;
        }

        public void Open()
        {
            Sound.Play("page");
            ShowPage(false);
            canvas.gameObject.SetActive(true);
        }

        public void Close() => canvas.gameObject.SetActive(false);

        void ShowPage(bool ach)
        {
            recipesPage.gameObject.SetActive(!ach);
            achievements.gameObject.SetActive(ach);
            tabRecipes.color = ach ? UIKit.Card : UIKit.Hex("#f3d9a6");
            tabAchievements.color = ach ? UIKit.Hex("#f3d9a6") : UIKit.Card;
            if (ach) FillAchievements();
            else
            {
                FillList();
                Show(shown ?? session.Data.Recipes.FirstOrDefault(session.Unlocked) ?? session.Data.Recipes[0]);
            }
        }

        static string Tier(int d) => d switch { 1 => Loc.T("简单菜"), 2 => Loc.T("中等菜"), _ => Loc.T("高等菜") };

        void FillList()
        {
            foreach (Transform c in listContent) Destroy(c.gameObject);
            const float h = 118;
            int k = 0;
            foreach (var r in session.Data.Recipes)
            {
                bool open = session.Unlocked(r);
                var row = UIKit.Rect(listContent, "Dish_" + r.Id, new Vector2(0, 1), new Vector2(1, 1));
                row.pivot = new Vector2(0.5f, 1);
                row.anchoredPosition = new Vector2(0, -k * (h + 8));
                row.sizeDelta = new Vector2(0, h);
                var b = UIKit.Button(row, null, 30, open ? UIKit.Paper : UIKit.Locked, UIKit.Ink, () => Show(r));
                var icon = UIKit.Img(row, "Icon", Resources.Load<Sprite>("Food3D/" + r.Id), open ? Color.white : new Color(1, 1, 1, 0.35f),
                    new Vector2(0, 0.5f), new Vector2(0, 0.5f));
                icon.rectTransform.anchoredPosition = new Vector2(64, 0);
                icon.rectTransform.sizeDelta = new Vector2(104, 104);
                icon.preserveAspect = true;
                var name = UIKit.Rect(row, "Name", new Vector2(0, 0.45f), new Vector2(1, 1), new Vector2(130, 0), new Vector2(-14, -6));
                UIKit.Label(name, r.Name, 32, open ? UIKit.Ink : UIKit.InkSoft, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(18);
                var sub = UIKit.Rect(row, "Sub", new Vector2(0, 0), new Vector2(1, 0.45f), new Vector2(130, 6), new Vector2(-14, 0));
                string state = !open ? Loc.T("未解锁") : session.OffMenu.Contains(r.Id) ? Loc.T("撤下了") :
                               !session.Cookable(r) ? Loc.F("要{0}", CookRules.Name(r.StoveTier)) : session.Book.IsAuto(r) ? Loc.T("已自动做") : Loc.T("在菜单上");
                UIKit.Label(sub, $"{Tier(r.Difficulty)} · {state}", 24, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(14);
                k++;
            }
            listContent.sizeDelta = new Vector2(0, k * (h + 8));
        }

        /// <summary>What it takes to unlock a dish not yet open.</summary>
        string Needs(Recipe r)
        {
            var parts = new List<string>();
            if (session.Xp < r.UnlockXp)
            {
                var st = session.Data.Stages.LastOrDefault(s => s.Xp <= r.UnlockXp);
                parts.Add(Loc.F("经验 {0}（{1}）", r.UnlockXp, st != null ? Loc.Stage(st.Id, st.Name) : ""));
            }
            foreach (var f in r.RequiredFlags.Where(f => !session.Flags.Contains(f)))
                parts.Add(f switch
                {
                    "portal_first_upgrade" => Loc.T("时空门第一次升级"),
                    "first_cola_import" => Loc.T("第一次从时空门带回可乐"),
                    _ => f,
                });
            return string.Join(Loc.T("，"), parts);
        }

        void Show(Recipe r)
        {
            shown = r;
            foreach (Transform c in detail) Destroy(c.gameObject);
            bool open = session.Unlocked(r);
            var head = UIKit.Rect(detail, "Head", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -250), Vector2.zero);
            var icon = UIKit.Img(head, "Icon", Resources.Load<Sprite>("Food3D/" + r.Id), open ? Color.white : new Color(1, 1, 1, 0.4f),
                new Vector2(0, 0.5f), new Vector2(0, 0.5f));
            icon.rectTransform.anchoredPosition = new Vector2(120, 0);
            icon.rectTransform.sizeDelta = new Vector2(230, 230);
            icon.preserveAspect = true;
            var nm = UIKit.Rect(head, "Name", new Vector2(0, 0.55f), new Vector2(1, 1), new Vector2(260, 0), new Vector2(UIKit.HasKit ? -110 : -10, -10));   // (clear of the frame's tassel)
            bool song = cards["song"]?[r.Id] != null;
            string label = song ? Loc.T("宋录菜") : r.IsNovel ? Loc.T("后世菜") : "";
            UIKit.Label(nm, r.Name + (label.Length > 0 ? $"  ·  {label}" : ""), 46, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(24)
                .gameObject.AddComponent<OneLine>();   // (one line, or two broken at the ·)
            var facts = UIKit.Rect(head, "Facts", new Vector2(0, 0), new Vector2(1, 0.55f), new Vector2(260, 0), new Vector2(UIKit.HasKit ? -110 : -10, 0));   // (short of the tassel)
            var d = session.Data;
            string seasonings = string.Join(Loc.T("、"), r.Seasonings.Select(kv => $"{d.IngredientName(kv.Key)}{(Loc.English ? " " : "")}{kv.Value}"));   // (盐1; Salt 1)
            string line1 = Loc.F("{0} · 售价 {1} 文 · 出锅 {2} 秒 · {3}", Tier(r.Difficulty), r.Price / 100, r.CookMs / 1000.0, CookRules.Name(r.StoveTier));
            string line2 = Loc.T("主料：") + d.IngredientList(r) + (seasonings.Length > 0 ? Loc.T("；调料：") + seasonings : "");
            string line3 = !open ? Loc.T("解锁：") + Needs(r)
                         : Loc.T("自动做菜：") + session.Book.Progress(r) + (session.Book.IsAuto(r) ? "" : Loc.T("（亲手做好的次数）"));
            UIKit.Label(facts, line1 + "\n" + line2 + "\n" + line3, 26, UIKit.InkSoft, TextAnchor.UpperLeft).Fit(16);

            // on today's menu or not (unlocked dishes the stoves can do)
            if (open && session.Cookable(r))
            {
                bool on = !session.OffMenu.Contains(r.Id);
                var tog = UIKit.Rect(detail, "Menu", new Vector2(1, 1), new Vector2(1, 1));
                tog.pivot = new Vector2(1, 1);
                tog.anchoredPosition = new Vector2(-10, -262);
                tog.sizeDelta = new Vector2(300, 80);
                UIKit.Button(tog, on ? Loc.T("撤下这道菜") : Loc.T("放回菜单"), 30, on ? UIKit.Card : UIKit.Good, on ? UIKit.Ink : Color.white, () =>
                {
                    if (!session.OffMenu.Remove(r.Id)) session.OffMenu.Add(r.Id);
                    if (session.OpenRecipes().Any()) { FillList(); Show(r); }
                    else { session.OffMenu.Remove(r.Id); Show(r); }   // (never the whole menu off)
                });
                var note = UIKit.Rect(detail, "MenuNote", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -342), new Vector2(-320, -262));
                UIKit.Label(note, on ? Loc.T("在菜单上：客人点得到") : Loc.T("撤下了：客人点不到，明天开门前可以放回"), 26, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(16);
            }

            // the card
            var card = UIKit.Rect(detail, "Card", Vector2.zero, new Vector2(1, 1), new Vector2(0, 0), new Vector2(0, -360));
            UIKit.Panel(card, UIKit.Card, false);
            var body = UIKit.Rect(card, "Body", Vector2.zero, Vector2.one, new Vector2(30, 20), new Vector2(-30, -20));
            var t = UIKit.Label(body, CardText(r), 26, UIKit.Ink, TextAnchor.UpperLeft);
            t.lineSpacing = 1.1f;
            t.resizeTextForBestFit = true;
            t.resizeTextMinSize = 16;
            t.resizeTextMaxSize = 26;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            t.supportRichText = true;
        }

        /// <summary>For the screenshot run: a dish's page, or the achievements.</summary>
        public void DemoShow(string id)
        {
            ShowPage(false);
            Show(session.Data.Recipes.First(r => r.Id == id));
        }

        public void DemoAchievements() => ShowPage(true);

        string CardText(Recipe r)
        {
            if (cards["song"]?[r.Id] is JObject c)
            {
                // (no space after a label in Chinese: Unity wraps at spaces, and would push a whole unspaced sentence down a line)
                string sep = Loc.English ? ": " : "：";
                string Row(string zh, string key) => $"<b>{Loc.T(zh)}</b>{sep}{Tr(c[key])}";
                var quote = c["quote"];
                string q = Loc.English ? $"\"{(string)quote?["en"]}\"\n{(string)quote?["zh"]}" : $"“{(string)quote?["zh"]}”";
                return string.Join("\n", new[]
                {
                    Row("记载中的菜名", "recorded_name"), Row("原文出处", "source"), $"<b>{Loc.T("原文摘句")}</b>{sep}{q}",
                    Row("能确认的信息", "confirmed"), Row("游戏采用的做法", "game_method"), "", Tr(cards["note"]),
                });
            }
            if (cards["modern"]?[r.Id] is JObject m)
            {
                var lines = new List<string> { $"<b>{Tr(m["label"])}</b>" };
                if (m["notes"] is JArray notes) lines.AddRange(notes.Select(n => (Loc.English ? "· " : "·") + Tr(n)));
                return string.Join("\n", lines);
            }
            return r.IsNovel ? $"<b>{Loc.T("现代／后世做法")}</b>" : "";
        }

        void FillAchievements()
        {
            foreach (Transform c in achievements) Destroy(c.gameObject);
            var list = new List<(string name, string cond)>
            {
                ("有点生", "第一次做出次等菜"), ("糊啦！", "第一次做出糊菜"), ("小摊全都会", "解锁全部 8 道简单菜"),
                ("家常菜馆有名气！", "解锁全部 9 道中等菜"), ("我就说我是大厨吧！", "解锁全部 6 道高等菜"), ("仙家密法", "完成仙人事件"),
                ("未来的名篇", "完成苏轼事件"), ("醉翁亭记", "完成欧阳修（一）"), ("醉翁亭记怎么×2了？", "完成欧阳修（二）"),
                ("掌勺入名门", "第一次名流家宴获得满意及以上"), ("七十二正店之首", "正店比拼夺得第一"),
            };
            const float h = 74;
            for (int k = 0; k < list.Count; k++)
            {
                var (name, cond) = list[k];
                bool got = session.Achievements.Contains(name);
                int col = k % 2, row = k / 2;
                var rt = UIKit.Rect(achievements, "Ach" + k, new Vector2(col * 0.5f, 1), new Vector2(col * 0.5f + 0.5f, 1));
                rt.pivot = new Vector2(0.5f, 1);
                rt.anchoredPosition = new Vector2(0, -row * (h + 12));
                rt.sizeDelta = new Vector2(-24, h);
                UIKit.Panel(rt, got ? UIKit.Hex("#f3d9a6") : UIKit.Locked, false);
                UIKit.Label(rt, (got ? "★ " : "☆ ") + Loc.T(name) + "　" + Loc.T(cond), 28, got ? UIKit.Ink : UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(14).Between(0.6f);
            }
        }
    }
}
