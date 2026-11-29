using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace BianHe.Core
{
    /// <summary>
    /// The game's two languages (the user's ask, 2026-11-26: a language switch, English the main version). The code is
    /// written with the Chinese text; every piece of it the player sees goes through T (a fixed text) or F (a text with
    /// numbers or names in it, written as a string.Format pattern), which give the English from the table
    /// (Resources/Loc/en.json) when the game is in English. Names from the design data (dishes, ingredients, stages, kinds
    /// of guest) come from the same file by their ids. A text missing from the table shows in Chinese and is noted in
    /// Missing, so nothing is ever blank.
    /// </summary>
    public static class Loc
    {
        public enum Language { English, Chinese }

        public static Language Current = Language.English;
        public static bool English => Current == Language.English;

        static readonly Dictionary<string, string> text = new();
        static readonly Dictionary<string, string> names = new();
        static readonly Dictionary<string, (string shortName, string fullName)> stages = new();

        /// <summary>Texts asked for in English that the table does not have (for checking the table).</summary>
        public static readonly HashSet<string> Missing = new();

        /// <summary>The table: {"text": {Chinese: English}, "names": {id: English}, "stages": {id: [short, full]}}.</summary>
        public static void Load(string json)
        {
            text.Clear();
            names.Clear();
            stages.Clear();
            if (string.IsNullOrEmpty(json)) return;
            var root = JObject.Parse(json);
            if (root["text"] is JObject t)
                foreach (var p in t) text[p.Key] = (string)p.Value;
            if (root["names"] is JObject n)
                foreach (var p in n) names[p.Key] = (string)p.Value;
            if (root["stages"] is JObject s)
                foreach (var p in s) stages[p.Key] = ((string)p.Value[0], (string)p.Value[1]);
        }

        /// <summary>A fixed text in the current language.</summary>
        public static string T(string zh)
        {
            if (!English || string.IsNullOrEmpty(zh)) return zh;
            if (text.TryGetValue(zh, out var en)) return en;
            Missing.Add(zh);
            return zh;
        }

        /// <summary>A text with things filled in: zh is a string.Format pattern ({0}, {1:0.0} …).</summary>
        public static string F(string zh, params object[] args) => string.Format(T(zh), args);

        /// <summary>A name from the design data (a dish, an ingredient, a kind of guest) by its id.</summary>
        public static string Name(string id, string zh)
        {
            if (!English || id == null) return zh;
            if (names.TryGetValue(id, out var en)) return en;
            Missing.Add(id);
            return zh;
        }

        /// <summary>A stage's name: its short form (一级① / Level 1-1) or the whole (一级① 初出茅庐 / Level 1-1 · Humble
        /// Beginnings).</summary>
        public static string Stage(string id, string zh, bool full = false)
        {
            if (!English || id == null || !stages.TryGetValue(id, out var en))
                return zh == null ? "" : full ? zh : zh.Split(' ')[0];
            return full ? en.fullName : en.shortName;
        }

        /// <summary>Things listed: 、between them in Chinese, a comma in English.</summary>
        public static string List(IEnumerable<string> items) => string.Join(English ? ", " : "、", items);

        /// <summary>A price cut of d (0.1 = 10% off): 九折 in Chinese, "10% off" in English.</summary>
        public static string Discount(double d)
        {
            int k = (int)Math.Round((1 - d) * 100);
            if (English) return $"{100 - k}% off";
            string[] digits = { "零", "一", "二", "三", "四", "五", "六", "七", "八", "九" };
            return k % 10 == 0 ? digits[k / 10] + "折" : digits[k / 10] + digits[k % 10] + "折";
        }

        /// <summary>A chance p (0…1) in tenths: 七成能成 in Chinese, "70% chance" in English.</summary>
        public static string Chance(double p)
        {
            int k = (int)Math.Round(p * 10);
            if (English) return $"{k * 10}% chance";
            string[] digits = { "零", "一", "二", "三", "四", "五", "六", "七", "八", "九", "十" };
            return digits[k] + "成能成";
        }

        /// <summary>Every Chinese text the table has (for checking a font has all its characters).</summary>
        public static IEnumerable<string> AllEnglish => text.Values.Concat(names.Values).Concat(stages.Values.SelectMany(v => new[] { v.shortName, v.fullName }));
    }
}
