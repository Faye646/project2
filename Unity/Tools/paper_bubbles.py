"""The argument's speech bubbles as cut paper, after 燕云十六声's 话术 (the user, 2026-11-30: the jagged comic bubbles were
"太尖了，我不满意你看看燕云十六声里面的气泡形状"; there, a card played becomes a flat white sheet cut to an irregular
polygon, blunt corners and straight edges, a short tail at its foot): three bubbles a little different from each other,
the glow round each (the same outline, for a 漏洞 card), a plate for shouts and stickers, a small six-sided tag for badges.
White, to be tinted in the game; a soft shadow under the bubbles and the plate, a thin warm edge, a faint paper grain.
Drawn four times over and taken down, for smooth edges.

    python Unity/Tools/paper_bubbles.py      -> Unity/Assets/Resources/UI/Paper/*.png
"""
import os
import random

from PIL import Image, ImageChops, ImageDraw, ImageFilter

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'Assets', 'Resources', 'UI', 'Paper')
SS = 4
FILL = (255, 252, 245)
EDGE = (128, 100, 74, 170)

# a bubble's outline in its box (0..1, y down), clockwise from its left point: the tail at its foot, out to the lower left
BUBBLE = [(0.015, 0.47), (0.09, 0.09), (0.54, 0.025), (0.95, 0.10), (0.995, 0.53), (0.91, 0.87),
          (0.29, 0.865), (0.115, 1.0), (0.195, 0.845), (0.05, 0.79)]
TAIL = (6, 7, 8)   # (the tail's points: kept as they are)
PLATE = [(0.02, 0.52), (0.10, 0.07), (0.86, 0.02), (0.985, 0.42), (0.92, 0.95), (0.09, 0.91)]
TAG = [(0.50, 0.02), (0.95, 0.24), (0.93, 0.76), (0.52, 0.985), (0.06, 0.79), (0.035, 0.25)]


def jitter(shape, rng, dx, dy, keep=()):
    return [(x, y) if i in keep else (x + rng.uniform(-dx, dx), y + rng.uniform(-dy, dy)) for i, (x, y) in enumerate(shape)]


def grain(size, rng):
    """A faint paper grain: light speckle, blurred into fibres, as a brightness factor about 1."""
    w, h = size
    n = Image.effect_noise((w // 2, h // 2), 40).resize((w, h), Image.BILINEAR).filter(ImageFilter.GaussianBlur(1.2))
    return n


def sheet(size, box, shape, shadow=True, edge=True, seed=0):
    """A sheet of paper cut to `shape` (in the box x0, y0, x1, y1 of a canvas `size`), with its shadow and edge."""
    W, H = size
    x0, y0, x1, y1 = box
    pts = [((x0 + x * (x1 - x0)) * SS, (y0 + y * (y1 - y0)) * SS) for x, y in shape]
    big = (W * SS, H * SS)
    mask = Image.new('L', big, 0)
    ImageDraw.Draw(mask).polygon(pts, fill=255)
    out = Image.new('RGBA', big, (0, 0, 0, 0))
    if shadow:
        sh = Image.new('RGBA', big, (44, 31, 22, 0))
        sm = ImageChops.offset(mask, 5 * SS, 7 * SS).filter(ImageFilter.GaussianBlur(6 * SS))
        sh.putalpha(sm.point(lambda v: v * 0.32))
        out = Image.alpha_composite(out, sh)
    paper = Image.new('RGBA', big, FILL + (255,))
    g = grain(big, random.Random(seed)).point(lambda v: 245 + (v - 128) * 10 // 128)
    paper = ImageChops.multiply(paper, Image.merge('RGBA', (g, g, g, Image.new('L', big, 255))))
    paper.putalpha(mask)
    out = Image.alpha_composite(out, paper)
    if edge:
        d = ImageDraw.Draw(out)
        d.line(pts + [pts[0]], fill=EDGE, width=3 * SS, joint='curve')
    return out.resize(size, Image.LANCZOS), pts


def glow(size, pts):
    """The outline's silhouette, swollen and soft: tinted gold in the game."""
    big = (size[0] * SS, size[1] * SS)
    m = Image.new('L', big, 0)
    ImageDraw.Draw(m).polygon(pts, fill=255)
    m = m.resize(size, Image.LANCZOS).filter(ImageFilter.MaxFilter(13)).filter(ImageFilter.GaussianBlur(4))
    im = Image.new('RGBA', size, (255, 255, 255, 0))
    im.putalpha(m)
    return im


def main():
    os.makedirs(OUT, exist_ok=True)
    size = (1000, 288)                     # (480 × 138 on the screen, its aspect)
    box = (16, 14, 980, 262)               # (the tail reaches below the box: to 262 + 0.135 × 248)
    for k in range(3):
        rng = random.Random(11 + k * 7)
        shape = jitter(BUBBLE, rng, 0.018, 0.045, keep=TAIL)
        im, pts = sheet(size, box, shape, seed=k)
        im.save(os.path.join(OUT, f'bubble_{k}.png'))
        glow(size, pts).save(os.path.join(OUT, f'bubble_glow_{k}.png'))
    im, _ = sheet((820, 250), (18, 18, 790, 222), PLATE, seed=5)
    im.save(os.path.join(OUT, 'plate.png'))
    im, _ = sheet((128, 128), (6, 6, 122, 122), TAG, shadow=False, edge=False, seed=6)
    im.save(os.path.join(OUT, 'tag.png'))
    print('ok ->', os.path.normpath(OUT))


if __name__ == '__main__':
    main()
