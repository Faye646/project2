using UnityEngine;
using UnityEngine.UI;

namespace BianHe
{
    /// <summary>
    /// Draws a UIKit.Panel with the UI kit: the piece for its colour's role (UIKit.RoleOf) and its size, the cream
    /// plaque for a short wide box and the square slot for a tall one, the yellow and the green long plaques for the
    /// actions; its ends drawn smaller when the box is smaller than the art's ends. The code that made the panel goes on
    /// setting its colour as before (a selected tab, a locked table, a button that cannot be pressed): each new colour is
    /// drawn as the kit's piece for it. Too small a box, or a colour with no role, keeps the greybox look.
    /// </summary>
    public class KitSkin : MonoBehaviour
    {
        /// <summary>A kit sprite asked for by name (the window frame, the banded plaque), instead of one by colour and size.</summary>
        public string Variant;

        /// <summary>The ends drawn this much bigger than the art's own (a big button, a sign), as room allows.</summary>
        public float Grow = 1f;

        /// <summary>A button's words (UIKit.Button): kept between the piece's curled ends, so a long English word shrinks to
        /// fit there rather than running over them.</summary>
        public RectTransform Words;

        Image img;
        Color raw, applied = new Color(-1, 0, 0, 0);
        bool seen;
        Text words;
        Color wordsBefore;
        bool darkened;

        void Awake() => Restyle();

        /// <summary>The colour the panel was made in, the first time it is drawn (Restyle can come before Awake when the
        /// panel is built on a hidden page).</summary>
        void See()
        {
            if (seen) return;
            img = GetComponent<Image>();
            raw = img.color;
            seen = true;
        }

        void OnRectTransformDimensionsChange()
        {
            if (img) Restyle();
        }

        void LateUpdate()
        {
            if (img && img.color != applied)
            {
                raw = img.color;   // set by the code that owns the panel: drawn anew
                Restyle();
            }
        }

        public void Restyle()
        {
            See();
            var role = UIKit.RoleOf(raw);
            var r = ((RectTransform)transform).rect;
            Sprite s = null;
            if (Variant != null) s = UIKit.Kit(Variant);
            else if (role != UIKit.Skin.None && r.height >= 28 && r.width >= 28) s = UIKit.Kit(Pick(role, r.width, r.height));
            if (s == null)
            {
                img.sprite = UIKit.Rounded;
                img.type = Image.Type.Sliced;
                img.pixelsPerUnitMultiplier = 1;
                applied = img.color = raw;
                Inset(12, 12);
                return;
            }
            img.sprite = s;
            img.type = Image.Type.Sliced;
            var b = s.border;
            // the ends drawn smaller when they would take more than half a short box's width (the words go between them)
            float across = Variant == "frame" ? 0.94f : 0.5f;
            img.pixelsPerUnitMultiplier = Mathf.Max(1f / Mathf.Max(0.1f, Grow), (b.x + b.z) / Mathf.Max(1f, r.width * across), (b.y + b.w) / Mathf.Max(1f, r.height * 0.94f));
            applied = img.color = Variant != null && role != UIKit.Skin.Cream && role != UIKit.Skin.Grey
                ? new Color(1, 1, 1, raw.a) : UIKit.TintFor(role == UIKit.Skin.None ? UIKit.Skin.Cream : role, raw);
            // the curls take most of each end
            float m = img.pixelsPerUnitMultiplier;
            Inset(Mathf.Max(12, b.x / m * 0.8f), Mathf.Max(12, b.z / m * 0.8f));
            Readable(Variant == null ? role : UIKit.Skin.None);
        }

        /// <summary>Light words go dark while the piece is the kit's main colour (a button turned from green to it at run
        /// time, as 出锅 to 装盘), and back again after.</summary>
        void Readable(UIKit.Skin role)
        {
            if (Words == null) return;
            if (words == null) words = Words.GetComponent<Text>();
            if (words == null) return;
            if (role == UIKit.Skin.Yellow)
            {
                if (!darkened && words.color.grayscale > 0.6f)
                {
                    wordsBefore = words.color;
                    words.color = UIKit.Ink;
                    darkened = true;
                }
            }
            else if (darkened)
            {
                if (words.color == UIKit.Ink) words.color = wordsBefore;   // (unless its owner has given it a colour since)
                darkened = false;
            }
        }

        void Inset(float left, float right)
        {
            if (Words == null) return;
            Words.offsetMin = new Vector2(left, Words.offsetMin.y);
            Words.offsetMax = new Vector2(-right, Words.offsetMax.y);
        }

        static string Pick(UIKit.Skin role, float w, float h) => role switch
        {
            UIKit.Skin.Yellow => h <= 150 && w >= h * 1.3f ? "bar_yellow" : "slot_gold",
            UIKit.Skin.Green => h <= 150 && w >= h * 1.3f ? "bar_green" : "slot_green",
            UIKit.Skin.Blue => h <= 150 && w >= h * 1.3f ? "bar_green" : "slot_gold",
            _ => h <= 124 && w >= h * 1.3f ? "plaque" : "slot_cream",
        };
    }
}
