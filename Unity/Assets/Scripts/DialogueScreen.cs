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
    /// The story's lines (Resources/Story/story.json, written from 《剧情与对话》 in both languages): a strip along the
    /// bottom of the screen over everything else, the speaker's name on a tab, the line, and a tap to go on; where the
    /// chef has a choice, the options as buttons. Narration has no tab and is set softer. While a scene plays the game's
    /// clock stands still (GameSession.Pause), so no guest's patience runs out under it. Also the box that asks for the
    /// shop's name before 第一关.
    /// </summary>
    public class DialogueScreen : MonoBehaviour
    {
        public static readonly Color Narration = UIKit.Hex("#6b5440");

        JObject story;
        Canvas canvas;
        RectTransform strip, nameTab, choices, nameBox;
        Text nameText, lineText, moreText;
        Image veil;
        Button tapArea;
        bool advance;
        string picked;
        Func<string, string> fill = s => s;

        /// <summary>A scene is on.</summary>
        public bool Busy { get; private set; }

        /// <summary>The scene on (or last on).</summary>
        public string Scene { get; private set; }

        /// <summary>Lines the player has skipped through with 跳过: the rest of the scene goes at once (choices still asked).</summary>
        bool skipping;

        public void Build(Func<string, string> placeholders)
        {
            fill = placeholders ?? fill;
            var asset = Resources.Load<TextAsset>("Story/story");
            story = asset != null ? JObject.Parse(asset.text) : new JObject();
            canvas = UIKit.Canvas("Dialogue", 30);
            var root = canvas.transform;

            veil = UIKit.Img(root, "Veil", null, new Color(0.12f, 0.08f, 0.05f, 0.28f), Vector2.zero, Vector2.one);
            tapArea = veil.gameObject.AddComponent<Button>();
            tapArea.transition = Selectable.Transition.None;
            tapArea.onClick.AddListener(() => advance = true);

            strip = UIKit.Rect(root, "Strip", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            strip.pivot = new Vector2(0.5f, 0);
            strip.anchoredPosition = new Vector2(0, 28);
            strip.sizeDelta = new Vector2(1640, 300);
            UIKit.Panel(strip, new Color(UIKit.Paper.r, UIKit.Paper.g, UIKit.Paper.b, 0.97f));
            var stripTap = strip.gameObject.AddComponent<Button>();
            stripTap.transition = Selectable.Transition.None;
            stripTap.onClick.AddListener(() => advance = true);

            nameTab = UIKit.Rect(strip, "Name", new Vector2(0, 1), new Vector2(0, 1));
            nameTab.pivot = new Vector2(0, 0);
            nameTab.anchoredPosition = new Vector2(40, -14);
            nameTab.sizeDelta = new Vector2(300, 72);
            UIKit.Panel(nameTab, UIKit.Ink, false);
            nameText = UIKit.Label(nameTab, "", 34, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(18);

            var body = UIKit.Rect(strip, "Line", Vector2.zero, Vector2.one, new Vector2(56, 40), new Vector2(-56, -44));
            lineText = UIKit.Label(body, "", 38, UIKit.Ink, TextAnchor.UpperLeft);
            lineText.lineSpacing = 1.12f;
            lineText.resizeTextForBestFit = true;
            lineText.resizeTextMinSize = 24;
            lineText.resizeTextMaxSize = 38;
            lineText.verticalOverflow = VerticalWrapMode.Truncate;

            var more = UIKit.Rect(strip, "More", new Vector2(1, 0), new Vector2(1, 0));
            more.pivot = new Vector2(1, 0);
            more.anchoredPosition = new Vector2(-34, 16);
            more.sizeDelta = new Vector2(420, 44);
            moreText = UIKit.Label(more, Loc.T("点一下继续"), 24, UIKit.InkSoft, TextAnchor.MiddleRight);

            var skip = UIKit.Rect(strip, "Skip", new Vector2(1, 1), new Vector2(1, 1));
            skip.pivot = new Vector2(1, 0);
            skip.anchoredPosition = new Vector2(-30, -10);
            skip.sizeDelta = new Vector2(170, 64);
            UIKit.Button(skip, Loc.T("跳过"), 28, UIKit.Card, UIKit.InkSoft, () => { skipping = true; advance = true; });

            choices = UIKit.Rect(root, "Choices", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            choices.pivot = new Vector2(0.5f, 0);
            choices.anchoredPosition = new Vector2(0, 360);
            choices.sizeDelta = new Vector2(1200, 0);

            BuildNameBox(root);
            canvas.gameObject.SetActive(false);
        }

        public bool Has(string scene) => story["scenes"]?[scene] != null;

        /// <summary>The text of a scene's i-th line (for a notice rather than the strip), filled in; null if there is none.</summary>
        public string Line(string scene, int i)
        {
            var lines = (story["scenes"]?[scene]?["lines"] as JArray)?.Where(l => l["choice"] == null).ToList();
            return lines != null && i < lines.Count ? Pick(lines[i]) : null;
        }

        /// <summary>A short line from the story's barks (by guest type and bucket, else "any"), filled in; null if none.</summary>
        public string Bark(string type, string bucket, System.Random rng)
        {
            var list = story["barks"]?[type]?[bucket] as JArray ?? story["barks"]?["any"]?[bucket] as JArray;
            if (list == null || list.Count == 0) return null;
            return Pick(list[rng.Next(list.Count)]);
        }

        /// <summary>A guest's word on a dish new to them (novel_reactions: tomato, chili_first, cola …).</summary>
        public string Reaction(string kind, string reaction, System.Random rng)
        {
            var node = story["novel_reactions"]?[kind];
            var list = (reaction == null ? node : node?[reaction]) as JArray;
            if (list == null || list.Count == 0) return null;
            return Pick(list[rng.Next(list.Count)]);
        }

        string Pick(JToken line) => fill((string)line[Loc.English ? "en" : "zh"] ?? (string)line["zh"] ?? "");

        string Speaker(string who)
        {
            if (string.IsNullOrEmpty(who)) return null;
            var s = story["speakers"]?[who];
            return s == null ? who : (string)s[Loc.English ? "en" : "zh"] ?? (string)s["zh"];
        }

        /// <summary>
        /// Plays a scene: line by line, each held until tapped; a choice waits for a button and goes on with that option's
        /// own lines. Each chosen option's effect (and the option itself, as "review:…" when it carries the scripted review
        /// line) is handed to onEffect as it is chosen. The game's clock is stopped for the length of it.
        /// </summary>
        public IEnumerator Play(string scene, Action<string, JObject> onEffect = null, JArray extra = null)
        {
            var lines = story["scenes"]?[scene]?["lines"] as JArray;
            if (extra != null) lines = new JArray((lines ?? new JArray()).Concat(extra));
            if (lines == null) yield break;
            while (Busy) yield return null;
            Busy = true;
            Scene = scene;
            skipping = false;
            GameSession.Pause();
            canvas.gameObject.SetActive(true);
            yield return RunLines(lines, onEffect);
            canvas.gameObject.SetActive(false);
            GameSession.Resume();
            Busy = false;
        }

        IEnumerator RunLines(JArray lines, Action<string, JObject> onEffect)
        {
            foreach (var item in lines)
            {
                if (item["choice"] is JArray options)
                {
                    skipping = false;   // a choice is always asked
                    yield return Choose(options);
                    var option = options.FirstOrDefault(o => (string)o["id"] == picked) as JObject;
                    if (option == null) continue;
                    var effect = (string)option["effect"];
                    if (!string.IsNullOrEmpty(effect)) onEffect?.Invoke(effect, option);
                    if (option["then"] is JArray then) yield return RunLines(then, onEffect);
                    continue;
                }
                if (skipping) continue;
                Show((string)item["who"], Pick(item));
                advance = false;
                yield return null;   // the tap that opened it doesn't count
                while (!advance) yield return null;
            }
        }

        void Show(string who, string text)
        {
            var name = Speaker(who);
            nameTab.gameObject.SetActive(name != null);
            nameText.text = name ?? "";
            lineText.text = text;
            lineText.color = name == null ? Narration : UIKit.Ink;
            lineText.fontStyle = name == null ? FontStyle.Italic : FontStyle.Normal;
            moreText.gameObject.SetActive(true);
            choices.gameObject.SetActive(false);
            tapArea.enabled = true;
        }

        IEnumerator Choose(JArray options)
        {
            picked = null;
            foreach (Transform c in choices) Destroy(c.gameObject);
            choices.gameObject.SetActive(true);
            moreText.gameObject.SetActive(false);
            tapArea.enabled = false;
            const float h = 104, gap = 18;
            choices.sizeDelta = new Vector2(1200, options.Count * (h + gap));
            for (int k = 0; k < options.Count; k++)
            {
                var o = options[k];
                string id = (string)o["id"];
                var rt = UIKit.Rect(choices, "Option_" + id, new Vector2(0, 1), new Vector2(1, 1));
                rt.pivot = new Vector2(0.5f, 1);
                rt.anchoredPosition = new Vector2(0, -k * (h + gap));
                rt.sizeDelta = new Vector2(0, h);
                UIKit.Button(rt, Pick(o), 34, UIKit.Accent, Color.white, () => picked = id);
            }
            // the line before stays up on the strip as the question
            while (picked == null) yield return null;
            choices.gameObject.SetActive(false);
            tapArea.enabled = true;
        }

        /// <summary>For the demo recording: picks a choice by id as if tapped, or goes on to the next line.</summary>
        public void DemoPick(string id) => picked = id;
        public void DemoNext() => advance = true;
        public bool Choosing => choices != null && choices.gameObject.activeSelf;

        /// <summary>The ids of the options on show.</summary>
        public IEnumerable<string> Options => choices == null ? Enumerable.Empty<string>() :
            choices.Cast<Transform>().Select(t => t.name.Replace("Option_", ""));

        // ------------------------------------------------------------------ the shop's name

        InputField nameInput;
        bool named;

        void BuildNameBox(Transform root)
        {
            nameBox = UIKit.Rect(root, "ShopName", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            nameBox.sizeDelta = new Vector2(980, 460);
            UIKit.Panel(nameBox, UIKit.Paper);
            var title = UIKit.Rect(nameBox, "Title", new Vector2(0, 1), new Vector2(1, 1), new Vector2(40, -130), new Vector2(-40, -30));
            UIKit.Label(title, Loc.T("给你的店起个名字"), 46, UIKit.Ink, TextAnchor.MiddleCenter, FontStyle.Bold).Fit(24);
            var note = UIKit.Rect(nameBox, "Note", new Vector2(0, 1), new Vector2(1, 1), new Vector2(60, -190), new Vector2(-60, -130));
            UIKit.Label(note, Loc.T("店名会写在两边的招牌上，客人也会这样叫它"), 28, UIKit.InkSoft).Fit(18);

            var field = UIKit.Rect(nameBox, "Field", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            field.anchoredPosition = new Vector2(0, -40);
            field.sizeDelta = new Vector2(640, 100);
            var bg = UIKit.Panel(field, Color.white);
            var textRt = UIKit.Rect(field, "Text", Vector2.zero, Vector2.one, new Vector2(24, 8), new Vector2(-24, -8));
            var text = textRt.gameObject.AddComponent<Text>();
            text.font = UIKit.Font;
            text.fontSize = 44;
            text.color = UIKit.Ink;
            text.alignment = TextAnchor.MiddleCenter;
            text.supportRichText = false;
            nameInput = field.gameObject.AddComponent<InputField>();
            nameInput.targetGraphic = bg;
            nameInput.textComponent = text;
            nameInput.characterLimit = 20;   // (an English name runs longer than a Chinese one)
            nameInput.lineType = InputField.LineType.SingleLine;

            var ok = UIKit.Rect(nameBox, "OK", new Vector2(0.5f, 0), new Vector2(0.5f, 0));
            ok.pivot = new Vector2(0.5f, 0);
            ok.anchoredPosition = new Vector2(0, 36);
            ok.sizeDelta = new Vector2(320, 96);
            UIKit.Button(ok, Loc.T("就叫这个"), 40, UIKit.Accent, Color.white, () => named = true);
            nameBox.gameObject.SetActive(false);
        }

        /// <summary>Asks for the shop's name (the suggestion filled in); hands back what was typed, or the suggestion.</summary>
        public IEnumerator AskName(string suggestion, Action<string> done)
        {
            while (Busy) yield return null;
            Busy = true;
            Scene = "name";
            canvas.gameObject.SetActive(true);
            strip.gameObject.SetActive(false);
            choices.gameObject.SetActive(false);
            tapArea.enabled = false;
            nameBox.gameObject.SetActive(true);
            nameInput.text = suggestion;
            named = false;
            while (!named) yield return null;
            string n = nameInput.text.Trim();
            done?.Invoke(string.IsNullOrEmpty(n) ? suggestion : n);
            nameBox.gameObject.SetActive(false);
            strip.gameObject.SetActive(true);
            canvas.gameObject.SetActive(false);
            Busy = false;
        }

        /// <summary>For the demo recording: the name box as if typed into and confirmed.</summary>
        public void DemoName(string n)
        {
            if (nameInput != null) nameInput.text = n;
            named = true;
        }
    }
}
