using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// A window's title on its cloud tab, kept on one line inside the tab's dome (the user, 2026-11-29: "每个文本都需要在
    /// 文字框以内"). The dome is narrow at the top, so a title on two lines put its first line out over the edge; now a
    /// long title (the English) draws the tab bigger, up to MaxK times, its foot kept on the frame where it was, and past
    /// that the words get smaller. Looked at again whenever the title changes (the contest's result, the tour's spots).
    /// </summary>
    public class TabTitle : MonoBehaviour
    {
        const float MaxK = 1.6f;
        const float Side = 34, Top = 16, Bottom = 96;   // the words' room on the dome, in the tab picture's pixels

        Text t;
        RectTransform slot, tab;
        Vector2 baseSize, basePos;
        int max;
        string shown;

        void Awake()
        {
            t = GetComponent<Text>();
            slot = (RectTransform)transform.parent;
            tab = slot.parent as RectTransform;
            baseSize = tab.sizeDelta;
            basePos = tab.anchoredPosition;
            max = t.resizeTextForBestFit && t.resizeTextMaxSize > 0 ? t.resizeTextMaxSize : t.fontSize;
            t.resizeTextForBestFit = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;   // one line, sized to fit below
            t.verticalOverflow = VerticalWrapMode.Overflow;
        }

        void LateUpdate()
        {
            if (t.text == shown) return;
            shown = t.text;
            if (shown.IndexOf('\n') >= 0) t.text = shown = shown.Replace("\n", " ");
            t.fontSize = max;
            float wide = UIKit.Width(t, shown);
            float room = baseSize.x - 2 * Side;
            float k = Mathf.Clamp(wide / room, 1, MaxK);
            // the tab k times its size, hanging from its top edge with its foot where it was
            float foot = basePos.y - baseSize.y;
            tab.sizeDelta = baseSize * k;
            tab.anchoredPosition = new Vector2(basePos.x, foot + tab.sizeDelta.y);
            slot.offsetMin = new Vector2(Side, -Bottom) * k;
            slot.offsetMax = new Vector2(-Side, -Top) * k;
            // smaller words past that (and never taller than the room)
            float fit = Mathf.Min(1, room * k / Mathf.Max(1, wide), (Bottom - Top) * k / (max * 1.25f));
            t.fontSize = Mathf.Max(14, Mathf.FloorToInt(max * fit));
        }
    }
}
