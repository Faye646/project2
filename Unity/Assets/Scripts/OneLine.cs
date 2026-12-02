using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// A button's words kept on one line (UIKit.Button adds it; UIKit.Between for other labels on plaques): drawn as big as
    /// fits the width, down to Least (72%) of their size. Best fit alone would rather wrap a short English label onto two
    /// lines at a bigger size ("Hire a waiter · 60 / wen"). Too long even so: two lines, broken at the label's " · " when it
    /// has one, else wherever best fit breaks it. A label with lines of its own keeps each of them whole the same way.
    /// </summary>
    public class OneLine : MonoBehaviour
    {
        /// <summary>The least share of its size the words may be drawn at on one line before they go onto two.</summary>
        public float Least = 0.72f;

        const string Dot = " · ";

        Text t;
        int max;
        string shown;
        Vector2 fittedSize;

        void Awake()
        {
            t = GetComponent<Text>();
            max = t.resizeTextMaxSize > 0 ? t.resizeTextMaxSize : t.fontSize;
        }

        void LateUpdate()
        {
            if (t == null) return;
            var size = t.rectTransform.rect.size;
            if (t.text == shown && size == fittedSize) return;   // as last fitted
            fittedSize = size;
            string text = t.text;
            if (string.IsNullOrEmpty(text) || size.x <= 1)
            {
                Wrap(text);
                return;
            }
            t.fontSize = max;
            float w = 0;   // (lines of its own: each kept whole, the widest fitted)
            foreach (var line in text.Split('\n')) w = Mathf.Max(w, UIKit.Width(t, line));
            int fs = w <= size.x ? max : Mathf.FloorToInt(max * size.x / w);
            float h = UIKit.Height(t, text, fs);   // (and its lines all in the box's height: two lines of a big size may not be)
            if (h > size.y && h > 0) fs = Mathf.FloorToInt(fs * size.y / h);
            if (fs >= Mathf.CeilToInt(max * Least))
            {
                t.resizeTextForBestFit = false;
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.fontSize = fs;
                shown = text;
                return;
            }
            int dot = text.IndexOf('\n') < 0 ? text.IndexOf(Dot, System.StringComparison.Ordinal) : -1;
            Wrap(dot > 0 ? text.Substring(0, dot).TrimEnd() + "\n" + text.Substring(dot + Dot.Length).TrimStart() : text);
        }

        void Wrap(string text)
        {
            t.fontSize = max;
            t.resizeTextForBestFit = true;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.text = text;
            shown = text;
        }
    }
}
