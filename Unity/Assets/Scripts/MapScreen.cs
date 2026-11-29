using System;
using System.Collections.Generic;
using System.Linq;
using BianHe.Core;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// 卷轴地图 (《玩法与数值》12, 总文档第一部分 02): 《清明上河图》 itself, its public-domain image in tiles
    /// (Resources/Map, Unity/Tools/map_tiles.py), dragged sideways like a handscroll, a tile loaded only while it is near
    /// the view. On it the places of the game: the market by the 虹桥 and the dock on the river (where the buying is done:
    /// a tap there before opening goes to 采购), the shop (where it stands is the game's own, not a shop of the painting),
    /// and the 正店 by the city gate (孙羊店, its 彩楼欢门).
    /// </summary>
    public class MapScreen : MonoBehaviour
    {
        GameSession session;
        Canvas canvas;
        RectTransform viewport, content;
        ScrollRect scroll;
        readonly List<RawImage> tiles = new();
        int[] widths;
        int width, height = 1800, tileWidth = 2048;
        float zoom = 1f;
        Text infoText;
        RectTransform info;
        readonly List<(RectTransform rt, Vector2 at)> markers = new();

        /// <summary>A place on the painting was tapped: "market", "dock", "shop", "zhengdian".</summary>
        public event Action<string> Picked;

        public bool IsOpen => canvas != null && canvas.gameObject.activeSelf;

        // where the game's places are, in the painting's pixels (x from its left end, y from its top)
        static readonly (string id, string zh, Vector2 at)[] Places =
        {
            ("zhengdian", "正店", new Vector2(4900, 520)),
            ("gate", "城门", new Vector2(7000, 430)),
            ("market", "集市", new Vector2(18150, 1250)),
            ("bridge", "虹桥", new Vector2(19000, 330)),
            ("shop", "本店", new Vector2(19950, 1420)),
            ("dock", "码头", new Vector2(23500, 820)),
        };

        public void Build(GameSession s)
        {
            session = s;
            var meta = Resources.Load<TextAsset>("Map/map");
            if (meta != null)
            {
                var j = JObject.Parse(meta.text);
                width = (int)j["width"];
                height = (int)j["height"];
                tileWidth = (int)j["tile"];
                widths = j["widths"].Select(x => (int)x).ToArray();
            }
            canvas = UIKit.Canvas("Map", 14);
            var bg = UIKit.Img(canvas.transform, "Paper", null, UIKit.Hex("#e8dcc0"), Vector2.zero, Vector2.one);
            bg.raycastTarget = true;

            // the scroll, under the bar
            viewport = UIKit.Rect(canvas.transform, "Viewport", Vector2.zero, Vector2.one, new Vector2(0, 0), new Vector2(0, -110));
            viewport.gameObject.AddComponent<RectMask2D>();
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = new Color(0, 0, 0, 0);
            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = true;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scroll.decelerationRate = 0.12f;
            scroll.scrollSensitivity = 60;
            content = UIKit.Rect(viewport, "Content", new Vector2(0, 1), new Vector2(0, 1));
            content.pivot = new Vector2(0, 1);
            scroll.viewport = viewport;
            scroll.content = content;
            if (widths != null)
                for (int k = 0; k < widths.Length; k++)
                {
                    var t = UIKit.Rect(content, $"Tile{k:00}", new Vector2(0, 1), new Vector2(0, 1));
                    t.pivot = new Vector2(0, 1);
                    var img = t.gameObject.AddComponent<RawImage>();
                    img.color = UIKit.Hex("#d8c8a4");
                    img.raycastTarget = false;
                    tiles.Add(img);
                }
            foreach (var (id, zh, at) in Places) markers.Add((Marker(id, zh), at));

            // the bar: the title, the source, zoom, 关上
            var bar = UIKit.Rect(canvas.transform, "Bar", new Vector2(0, 1), new Vector2(1, 1), new Vector2(0, -110), Vector2.zero);
            UIKit.Panel(bar, UIKit.Paper, false);
            var title = UIKit.Rect(bar, "Title", new Vector2(0, 0), new Vector2(0, 1), new Vector2(36, 0), new Vector2(560, 0));
            UIKit.Label(title, Loc.T("卷轴地图 · 清明上河图"), 40, UIKit.Ink, TextAnchor.MiddleLeft, FontStyle.Bold).Fit(22);
            var src = UIKit.Rect(bar, "Source", new Vector2(0, 0), new Vector2(1, 1), new Vector2(580, 0), new Vector2(-560, 0));
            UIKit.Label(src, Loc.T("北宋 张择端《清明上河图》（维基共享资源，公有领域）。拖动浏览，点地点"), 24, UIKit.InkSoft, TextAnchor.MiddleLeft).Fit(14);
            Btn(bar, "ZoomOut", "－", new Vector2(-400, 0), () => SetZoom(zoom / 1.6f));
            Btn(bar, "ZoomIn", "＋", new Vector2(-290, 0), () => SetZoom(zoom * 1.6f));
            var close = UIKit.Rect(bar, "Close", new Vector2(1, 0.5f), new Vector2(1, 0.5f));
            close.pivot = new Vector2(1, 0.5f);
            close.anchoredPosition = new Vector2(-24, 0);
            close.sizeDelta = new Vector2(170, 84);
            UIKit.Button(close, Loc.T("关上"), 34, UIKit.Card, UIKit.Ink, Close);

            info = UIKit.Rect(canvas.transform, "Info", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            info.pivot = new Vector2(0.5f, 0);
            info.anchoredPosition = new Vector2(0, 40);
            info.sizeDelta = new Vector2(1300, 110);
            UIKit.Panel(info, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.96f));
            infoText = UIKit.Label(info, "", 30, UIKit.Ink).Fit(18);
            info.gameObject.SetActive(false);
            canvas.gameObject.SetActive(false);
        }

        void Btn(RectTransform bar, string name, string label, Vector2 at, UnityEngine.Events.UnityAction act)
        {
            var rt = UIKit.Rect(bar, name, new Vector2(1, 0.5f), new Vector2(1, 0.5f));
            rt.pivot = new Vector2(1, 0.5f);
            rt.anchoredPosition = at;
            rt.sizeDelta = new Vector2(96, 84);
            UIKit.Button(rt, label, 44, UIKit.Card, UIKit.Ink, act);
        }

        RectTransform Marker(string id, string zh)
        {
            var rt = UIKit.Rect(content, "Place_" + id, new Vector2(0, 1), new Vector2(0, 1));
            rt.pivot = new Vector2(0.5f, 0);
            rt.sizeDelta = new Vector2(220, 120);
            bool ours = id == "shop";
            var pin = UIKit.Img(rt, "Pin", UIKit.Circle, ours ? UIKit.Fire : UIKit.Accent, new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            pin.rectTransform.sizeDelta = new Vector2(34, 34);
            pin.rectTransform.anchoredPosition = new Vector2(0, 17);
            var tag = UIKit.Rect(rt, "Tag", new Vector2(0, 1), new Vector2(1, 1));
            tag.pivot = new Vector2(0.5f, 1);
            tag.sizeDelta = new Vector2(0, 70);
            var b = UIKit.Button(tag, Loc.T(zh), 32, ours ? UIKit.Fire : UIKit.Paper, ours ? Color.white : UIKit.Ink, () => Tap(id));
            return rt;
        }

        void Tap(string id)
        {
            Info(id);
            Picked?.Invoke(id);
        }

        /// <summary>A place's line along the bottom.</summary>
        void Info(string id)
        {
            string text = id switch
            {
                "market" => Loc.T("集市：在虹桥一带。开门前点这里去采购"),
                "dock" => Loc.T("码头：汴河上的货船在这里卸货。开门前点这里去采购"),
                "shop" => string.IsNullOrEmpty(session.ShopName) ? Loc.T("本店：店开在画里哪一处是游戏的设定，不是画中的哪一家")
                          : Loc.F("{0}：店开在画里哪一处是游戏的设定，不是画中的哪一家", session.ShopName),
                "zhengdian" => Loc.T("正店：城门内的孙羊店，门前搭着彩楼欢门。“七十二正店”出自《东京梦华录》卷二「酒楼」"),
                "gate" => Loc.T("城门：进了城门就是城里的街市"),
                "bridge" => Loc.T("虹桥：汴河上的拱桥，桥上桥下都是人"),
                _ => "",
            };
            infoText.text = text;
            info.gameObject.SetActive(text.Length > 0);
        }

        public void Open(string centreOn = "shop")
        {
            canvas.gameObject.SetActive(true);
            info.gameObject.SetActive(false);
            Layout();
            var at = Places.FirstOrDefault(p => p.id == centreOn).at;
            CentreOn(at);
        }

        public void Close()
        {
            canvas.gameObject.SetActive(false);
            for (int k = 0; k < tiles.Count; k++) Unload(k);
        }

        float Scale => (viewport.rect.height / height) * zoom;   // canvas units per painting pixel

        void SetZoom(float z)
        {
            var mid = PaintingAtViewCentre();
            zoom = Mathf.Clamp(z, 1f, 2.56f);
            Layout();
            CentreOn(mid);
        }

        Vector2 PaintingAtViewCentre()
        {
            float s = Scale;
            var v = viewport.rect;
            return new Vector2((-content.anchoredPosition.x + v.width / 2) / s, (content.anchoredPosition.y + v.height / 2) / s);
        }

        void CentreOn(Vector2 at)
        {
            float s = Scale;
            var v = viewport.rect;
            float x = Mathf.Clamp(at.x * s - v.width / 2, 0, Mathf.Max(0, content.sizeDelta.x - v.width));
            float y = Mathf.Clamp(at.y * s - v.height / 2, 0, Mathf.Max(0, content.sizeDelta.y - v.height));
            content.anchoredPosition = new Vector2(-x, y);
            scroll.velocity = Vector2.zero;
        }

        void Layout()
        {
            if (widths == null) return;
            float s = Scale;
            content.sizeDelta = new Vector2(width * s, height * s);
            float x = 0;
            for (int k = 0; k < tiles.Count; k++)
            {
                var rt = tiles[k].rectTransform;
                rt.anchoredPosition = new Vector2(x * s, 0);
                // (each tile's texture is a 2048 square with the painting in its top-left corner: only that part is drawn)
                rt.sizeDelta = new Vector2(widths[k] * s, height * s);
                x += widths[k];
            }
            foreach (var (rt, at) in markers)
            {
                rt.anchoredPosition = new Vector2(at.x * s, -at.y * s);
                rt.localScale = Vector3.one * Mathf.Lerp(1f, 1.25f, (zoom - 1f) / 1.56f);
            }
        }

        void Update()
        {
            if (!IsOpen || widths == null) return;
            // tiles near the view loaded, the others let go
            float s = Scale, left = -content.anchoredPosition.x / s, right = left + viewport.rect.width / s;
            float x = 0;
            for (int k = 0; k < tiles.Count; k++)
            {
                float x1 = x + widths[k];
                bool near = x1 > left - tileWidth && x < right + tileWidth;
                if (near && tiles[k].texture == null) Load(k);
                else if (!near && tiles[k].texture != null) Unload(k);
                x = x1;
            }
            // the mouse wheel zooms too
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null)
            {
                float wheel = mouse.scroll.ReadValue().y;
                if (Mathf.Abs(wheel) > 0.01f) SetZoom(zoom * (wheel > 0 ? 1.15f : 1 / 1.15f));
            }
        }

        void Load(int k)
        {
            var tex = Resources.Load<Texture2D>($"Map/qm_{k:00}");
            if (tex == null) return;
            tiles[k].texture = tex;
            tiles[k].color = Color.white;
            // the painting is the square's top-left part: its width, and its height down from the top (UV v runs upward)
            tiles[k].uvRect = new Rect(0, 1 - height / (float)tex.height, widths[k] / (float)tex.width, height / (float)tex.height);
        }

        void Unload(int k)
        {
            var tex = tiles[k].texture;
            if (tex == null) return;
            tiles[k].texture = null;
            tiles[k].color = UIKit.Hex("#d8c8a4");
            Resources.UnloadAsset(tex);
        }

        /// <summary>For the screenshot run: the view centred on a place, at a zoom.</summary>
        public void DemoView(string place, float z)
        {
            zoom = Mathf.Clamp(z, 1f, 2.56f);
            Layout();
            CentreOn(Places.FirstOrDefault(p => p.id == place).at);
        }

        /// <summary>For the screenshot run: a place's line shown as if tapped (without going to the market).</summary>
        public void DemoTap(string place) => Info(place);
    }
}
