using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// A best-fit label's size held to its box (UIKit.Fit adds it). Best fit shrinks the text until it fits its box, but
    /// a box drawn shorter than a line of the smallest size (a box not laid out yet) would leave it blank: such a box is
    /// let out to one line of that size. Otherwise the box stays as drawn and best fit may not go above the size one line
    /// of which fits in it: the words stay on their plaque or pill, never bigger than it (the user, 2026-11-29: "每个文本
    /// 都需要在文字框以内"; the old way let every short box out to a line of the full size, and the words grew past the
    /// plaques they sat on). Looked at again whenever the box changes size (the labels pinned to the 3D kitchen do).
    /// </summary>
    public class LineRoom : MonoBehaviour
    {
        const float Line = 1.45f;   // a line's height in this font, for its size
        Text t;
        RectTransform rt;
        Vector2 min0, max0;
        int full;
        bool ready, busy;

        void Start()
        {
            t = GetComponent<Text>();
            rt = (RectTransform)transform;
            if (t == null) return;
            min0 = rt.offsetMin;
            max0 = rt.offsetMax;
            full = t.resizeTextMaxSize;
            ready = true;
            Apply();
        }

        void OnRectTransformDimensionsChange()
        {
            if (ready && !busy) Apply();
        }

        void Apply()
        {
            busy = true;
            rt.offsetMin = min0;   // the box as drawn
            rt.offsetMax = max0;
            float h = rt.rect.height;
            int fits = Mathf.FloorToInt(h / Line);
            if (fits >= t.resizeTextMinSize)
                t.resizeTextMaxSize = Mathf.Max(t.resizeTextMinSize, Mathf.Min(full, fits));
            else
            {
                t.resizeTextMaxSize = t.resizeTextMinSize;
                float pad = (t.resizeTextMinSize * Line - Mathf.Max(0, h)) / 2f;
                rt.offsetMin = min0 - new Vector2(0, pad);
                rt.offsetMax = max0 + new Vector2(0, pad);
            }
            busy = false;
        }
    }
}
