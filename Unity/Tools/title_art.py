"""The game's name as art lettering for the start screen (the user's ask, 2026-11-29: no frame, an art font): the
text in a given font, filled cream at the top to warm gold at the foot, a dark brown outline, a soft shadow; baked
to a transparent PNG that GameFlow.BuildStartScreen shows (Resources/UI/Screens/title_en.png, title_zh.png).

    python Unity/Tools/title_art.py <font.ttf> "Along the Bian River" Unity/Assets/Resources/UI/Screens/title_en.png
    python Unity/Tools/title_art.py <font.ttf> 汴河两岸 Unity/Assets/Resources/UI/Screens/title_zh.png --width 1300

The fonts are not in the repository: the start screen uses Pacifico (English) and ZCOOL KuaiLe (Chinese), both SIL
Open Font License, from github.com/google/fonts (ofl/pacifico, ofl/zcoolkuaile). --weight sets a variable font's
weight; --outline the outline's share of the letter size (thin scripts want less).
"""
import argparse
from PIL import Image, ImageDraw, ImageFilter, ImageFont

INK = (74, 46, 28)                               # the outline: the dark brown of the UI's words
TOP, BOTTOM = (255, 251, 240), (255, 214, 128)   # the fill: cream at the top to warm gold at the foot


def load(path, weight, size):
    f = ImageFont.truetype(path, size)
    if weight is not None:
        vals = []
        for a in f.get_variation_axes():
            name = str(a.get("name", b"")).lower()
            vals.append(max(a["minimum"], min(a["maximum"], weight)) if "weight" in name or "wght" in name else a.get("default", 100))
        f.set_variation_by_axes(vals)
    return f


def title(text, path, weight=None, outline=0.06, width=1100, height=240, ss=2):
    """The lettering baked at `width` × `height` at most, transparent, cropped to what is drawn (shadow included)."""
    probe = load(path, weight, 200)
    l, t, r, b = probe.getbbox(text)
    size = int(200 * min(width / (r - l), height / (b - t))) * ss
    f = load(path, weight, size)
    l, t, r, b = f.getbbox(text)
    ow = max(2, int(size * outline))
    pad = ow * 3 + int(size * 0.1)
    cw, ch = r - l + 2 * pad, b - t + 2 * pad
    org = (pad - l, pad - t)

    def mask(stroke):
        m = Image.new("L", (cw, ch), 0)
        ImageDraw.Draw(m).text(org, text, font=f, fill=255, stroke_width=stroke, stroke_fill=255)
        return m

    fill, out = mask(0), mask(ow)
    grad = Image.new("RGBA", (cw, ch))
    gd = ImageDraw.Draw(grad)
    for y in range(ch):
        u = min(1, max(0, (y - pad) / max(1, b - t)))
        gd.line([(0, y), (cw, y)], fill=tuple(int(TOP[i] + (BOTTOM[i] - TOP[i]) * u) for i in range(3)) + (255,))
    img = Image.new("RGBA", (cw, ch), (0, 0, 0, 0))
    sh = Image.new("RGBA", (cw, ch), (40, 24, 12, 0))
    sh.putalpha(out.point(lambda v: int(v * 0.5)))
    sh = sh.filter(ImageFilter.GaussianBlur(ow * 0.9))
    img.alpha_composite(sh, (0, int(ow * 0.8)))
    ink = Image.new("RGBA", (cw, ch), INK + (0,))
    ink.putalpha(out)
    img.alpha_composite(ink)
    grad.putalpha(fill)
    img.alpha_composite(grad)
    img = img.resize((cw // ss, ch // ss), Image.LANCZOS)
    return img.crop(img.getbbox())


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("font")
    ap.add_argument("text")
    ap.add_argument("out")
    ap.add_argument("--width", type=int, default=1980, help="pixels at most (the game draws it about 1100 wide)")
    ap.add_argument("--height", type=int, default=430)
    ap.add_argument("--weight", type=int)
    ap.add_argument("--outline", type=float, default=0.06)
    a = ap.parse_args()
    img = title(a.text, a.font, a.weight, a.outline, a.width, a.height)
    img.save(a.out)
    print(a.out, img.size)


if __name__ == "__main__":
    main()
