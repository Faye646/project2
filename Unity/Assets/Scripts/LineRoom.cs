using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// Keeps a best-fit label's box at least one line of its full size tall (UIKit.Fit adds it). Best fit shrinks the text
    /// until it fits its box, and many boxes are drawn shorter than a line (a pill under an ingredient, a plaque, a line
    /// of small print) and the text used to run over them: in such a box best fit would shrink even a short text, or
    /// leave it blank. With the room of one line the text keeps its size unless it is too wide (the English, longer than
    /// the Chinese the boxes were made for).
    /// </summary>
    public class LineRoom : MonoBehaviour
    {
        void Start()
        {
            var t = GetComponent<Text>();
            var rt = (RectTransform)transform;
            if (t == null) return;
            float need = t.resizeTextMaxSize * 1.45f, h = rt.rect.height;
            if (h >= need) return;
            float pad = (need - h) / 2f;
            rt.offsetMin -= new Vector2(0, pad);
            rt.offsetMax += new Vector2(0, pad);
        }
    }
}
