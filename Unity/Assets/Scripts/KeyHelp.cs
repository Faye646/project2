using BianHe.Core;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 按键说明 (F1, or the small button on the hall's screen): every key of the PC build, by where it works, over
    /// everything (a tap anywhere, Esc or F1 again closes it). The same table is in the build's README / manual.
    /// </summary>
    public class KeyHelp : MonoBehaviour
    {
        Canvas canvas;
        public bool IsOpen => canvas && canvas.gameObject.activeSelf;

        /// <summary>The table: sections, each its keys and what they do (the Chinese, Loc's keys).</summary>
        public static readonly (string title, (string keys, string what)[] rows)[] Table =
        {
            ("通用", new[]
            {
                ("F1", "按键说明（再按一次关闭）"),
                ("Esc", "返回、关闭页面"),
                ("空格 / 回车", "确定、下一句、跳过加载"),
                ("鼠标左键", "点选"),
                ("Alt + Enter", "全屏 / 窗口"),
            }),
            ("前堂", new[]
            {
                ("W A S D / 方向键", "移动视角"),
                ("滚轮 · Q / E", "缩小 / 放大"),
                ("V", "全景"),
                ("K", "进后厨（案台）"),
                ("O", "开门营业 / 提前打烊"),
                ("B", "采购（开门前）"),
                ("M · R · H", "地图 · 菜谱 · 伙计"),
                ("F · P", "添置 · 时空门"),
            }),
            ("做饭", new[]
            {
                ("E / 回车", "放入下一样食材"),
                ("空格", "出锅 / 装盘"),
                ("1 – 4", "选锅"),
                ("Q", "选菜（再按数字选）"),
                ("F", "端菜"),
                ("A", "自动装盘"),
            }),
            ("买菜街与讲价", new[]
            {
                ("W A S D / 方向键", "走路"),
                ("1 – 3", "选按钮、出价、话术"),
                ("R · T", "再出价 · 按他的价成交"),
            }),
            ("对话", new[]
            {
                ("空格 / 回车", "下一句"),
                ("1 – 3", "选回答"),
            }),
            ("新手教程", new[]
            {
                ("空格", "点亮着的地方"),
            }),
        };

        public void Build()
        {
            canvas = UIKit.Canvas("KeyHelp", 970);   // (over every screen, the loading picture too)
            canvas.transform.SetParent(transform, false);
            var root = (RectTransform)canvas.transform;
            var veil = UIKit.Img(root, "Veil", null, new Color(0.05f, 0.03f, 0.02f, 0.6f), Vector2.zero, Vector2.one);
            veil.gameObject.AddComponent<Button>().onClick.AddListener(Close);
            var page = UIKit.Rect(root, "Page", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            page.sizeDelta = new Vector2(1560, 900);
            UIKit.Panel(page, UIKit.Paper);
            UIKit.Label(UIKit.Place(page, "Title", 0, 26, 1560, 70), Loc.T("按键说明"), 46, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(24);
            UIKit.Label(UIKit.Place(page, "Hint", 0, 846, 1560, 36), Loc.T("点任意处、Esc 或 F1 关闭"), 22, UIKit.InkSoft, TextAnchor.MiddleCenter, FontStyle.Italic).Fit(14);

            // two columns: 通用, 前堂 | 做饭, 买菜街与讲价, 对话, 新手教程
            int[][] cols = { new[] { 0, 1 }, new[] { 2, 3, 4, 5 } };
            const float rowH = 36, keyW = 270, whatW = 400, x0 = 90, colGap = 760;
            for (int c = 0; c < cols.Length; c++)
            {
                float y = 116, x = x0 + c * colGap;
                foreach (int s in cols[c])
                {
                    var (title, rows) = Table[s];
                    UIKit.Label(UIKit.Place(page, "Sec" + s, x, y, keyW + whatW, 42), Loc.T(title), 30, UIKit.Accent, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(16);
                    y += 44;
                    foreach (var (keys, what) in rows)
                    {
                        var kr = UIKit.Place(page, "Key", x + 8, y + 3, keyW - 24, rowH - 6);
                        UIKit.Panel(kr, UIKit.CardDark, false).raycastTarget = false;
                        UIKit.Label(kr, Loc.T(keys), 22, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(12);
                        UIKit.Label(UIKit.Place(page, "What", x + keyW, y, whatW, rowH), Loc.T(what), 24, UIKit.Ink, TextAnchor.MiddleLeft).Fit(13);
                        y += rowH;
                    }
                    y += 14;
                }
            }
            foreach (var t in canvas.GetComponentsInChildren<Text>()) t.raycastTarget = false;
            canvas.gameObject.SetActive(false);
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            Sound.Play("page");
            canvas.gameObject.SetActive(true);
        }

        public void Close() => canvas.gameObject.SetActive(false);
    }
}
