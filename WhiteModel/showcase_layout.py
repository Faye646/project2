"""Lays food models out the way the user drew them (2026-10-22: 胡饼 猪肉 瓜菜 萝卜 米 / 瓜齑萝卜 菜面 鸡蛋 面粉, a watercolour
sketch on a white canvas, as a screenshot of the drawing app): each model is fitted onto its drawn item's silhouette
(scale and position, for the most overlap), then the white models and the coloured ones are placed with that same fit
on white, a soft shadow under each, at `scale` times the canvas's size in the screenshot. No text on them.

    1. Unity -batchmode -quit -projectPath Unity -executeMethod BianHe.EditorTools.ShowcaseBake.Run -ids D01,pork,gourd,radish,rice,D04,D02,egg,flour -out <work>/unity -size 1024
    2. blender -b --factory-startup --python WhiteModel/showcase_clay.py -- WhiteModel/Food <work>/unity <work>/clay <ids> clay
       blender -b --factory-startup --python WhiteModel/showcase_clay.py -- WhiteModel/Food <work>/unity <work>/shadow <ids> shadow
    3. python WhiteModel/showcase_layout.py <drawing.jpg> <work> <out dir> [scale 2] [shadow 0.5]

Writes white.png (白模), colour.png (上色, the game's own look), and fit_check.png (the drawing, what was taken as each
item in blue, each fitted model's outline in red) with fits.json (scale, place and overlap per item).
"""
import json
import os
import sys

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

DRAWING, WORK, OUT = sys.argv[1:4]
SCALE = float(sys.argv[4]) if len(sys.argv) > 4 else 2.0
SHADOW = float(sys.argv[5]) if len(sys.argv) > 5 else 0.5
SHADOW_FRAME = 2.5                      # the shadow pass sees this much more than the model renders (showcase_clay.py)
CANVAS = (58, 146, 1526, 969)           # the white canvas in the screenshot
# the drawn items, left to right, top row then bottom row: (model id, a rough box round it on the canvas)
ITEMS = [
    ('D01', (27, 184, 277, 359)), ('pork', (302, 159, 552, 359)), ('gourd', (602, 189, 832, 369)),
    ('radish', (877, 159, 1142, 404)), ('rice', (1217, 194, 1442, 419)),
    ('D04', (267, 514, 527, 699)), ('D02', (547, 489, 817, 719)), ('egg', (837, 509, 1097, 704)),
    ('flour', (1204, 469, 1437, 696)),
]

paper = Image.open(DRAWING).convert('RGB').crop(CANVAS)
P = np.asarray(paper).astype(float)
# what is drawn: ink, and paint clearly darker than the paper (not the faint wash round things), closed and filled
raw = (P.mean(axis=2) < 150) | (255 - P.min(axis=2) > 42)
raw = cv2.morphologyEx(raw.astype('uint8'), cv2.MORPH_CLOSE, np.ones((5, 5), 'uint8'), iterations=2)
flood = np.pad(raw, 1)
cv2.floodFill(flood, None, (0, 0), 1)
raw = (raw | (1 - flood[1:-1, 1:-1])).astype(bool)           # holes filled: whatever the outside can't reach
n, lab = cv2.connectedComponents(raw.astype('uint8'))


def drawn_mask(box):
    """Every drawn piece whose middle is in the box (the spilt grains and flour with their sack)."""
    x0, y0, x1, y1 = box
    m = np.zeros(raw.shape, bool)
    for i in range(1, n):
        piece = lab == i
        if piece.sum() < 12:
            continue
        ys, xs = np.nonzero(piece)
        if x0 - 10 <= xs.mean() <= x1 + 10 and y0 - 10 <= ys.mean() <= y1 + 10:
            m |= piece
    return m


def fit(D, alpha):
    """Scale and place (render px → canvas px) that lay the render's silhouette over D best (IoU), by a pattern search
    from the same area and middle."""
    M = alpha > 0.5
    ys, xs = np.nonzero(D)
    dcx, dcy = xs.mean(), ys.mean()
    my, mx = np.nonzero(M)
    mcx, mcy = mx.mean(), my.mean()
    small = Image.fromarray((M * 255).astype('uint8'))

    def iou(s, dx, dy):
        m = np.asarray(small.resize((max(1, round(small.width * s)), max(1, round(small.height * s))), Image.BILINEAR)) > 127
        ox, oy = round(dcx + dx - mcx * s), round(dcy + dy - mcy * s)
        canvas = np.zeros(D.shape, bool)
        x0, y0 = max(0, ox), max(0, oy)
        x1, y1 = min(D.shape[1], ox + m.shape[1]), min(D.shape[0], oy + m.shape[0])
        if x1 <= x0 or y1 <= y0:
            return 0, (s, ox, oy)
        canvas[y0:y1, x0:x1] = m[y0 - oy:y1 - oy, x0 - ox:x1 - ox]
        return (canvas & D).sum() / (canvas | D).sum(), (s, ox, oy)

    s, dx, dy = np.sqrt(D.sum() / M.sum()), 0.0, 0.0
    step_s, step = 0.06, 8.0
    cur = iou(s, dx, dy)
    while step >= 0.25:
        better = False
        for ds, ddx, ddy in [(step_s, 0, 0), (-step_s, 0, 0), (0, step, 0), (0, -step, 0), (0, 0, step), (0, 0, -step)]:
            cand = iou(s * (1 + ds), dx + ddx, dy + ddy)
            if cand[0] > cur[0]:
                cur, s, dx, dy, better = cand, s * (1 + ds), dx + ddx, dy + ddy, True
        if not better:
            step_s, step = step_s / 2, step / 2
    return cur


fits = {}
check = paper.convert('RGBA')
over = Image.new('RGBA', paper.size, (0, 0, 0, 0))
draw = ImageDraw.Draw(over)
for key, box in ITEMS:
    D = drawn_mask(box)
    u = Image.open(os.path.join(WORK, 'unity', f'{key}.png')).convert('RGBA')
    A = np.asarray(u)[..., 3] / 255.0
    score, (s, ox, oy) = fit(D, A)
    fits[key] = {'s': s, 'ox': ox, 'oy': oy, 'iou': score}
    print(f'{key:7s} IoU {score:.3f}  scale {s:.4f}  at ({ox}, {oy})')
    m = Image.fromarray((A > 0.5).astype('uint8') * 255).resize((round(u.width * s), round(u.height * s)), Image.BILINEAR)
    ys, xs = np.nonzero(np.asarray(m.filter(ImageFilter.FIND_EDGES)) > 60)
    for x, y in zip(xs + ox, ys + oy):
        draw.point((int(x), int(y)), fill=(220, 30, 30, 255))
    over.paste((40, 90, 230, 90), mask=Image.fromarray((D * 90).astype('uint8')))
check.alpha_composite(over)
os.makedirs(OUT, exist_ok=True)
check.convert('RGB').save(os.path.join(OUT, 'fit_check.png'))
json.dump(fits, open(os.path.join(OUT, 'fits.json'), 'w'), indent=1)


def place(layer):
    W, H = round(paper.width * SCALE), round(paper.height * SCALE)
    base = np.ones((H, W, 3))

    def paste_at(x, y, size):
        sl = (slice(max(0, y), min(H, y + size[1])), slice(max(0, x), min(W, x + size[0])))
        return sl, (slice(sl[0].start - y, sl[0].stop - y), slice(sl[1].start - x, sl[1].stop - x))

    for key, _ in ITEMS:   # the shadows first, all of them under every model
        f = fits[key]
        k = f['s'] * SCALE
        ks = k * SHADOW_FRAME
        sh = Image.open(os.path.join(WORK, 'shadow', f'{key}.png')).convert('RGBA')
        a = np.clip((np.asarray(sh).astype(float)[..., 3] / 255 - 0.025) / 0.975, 0, 1)   # the catcher's faint noise off
        r = np.hypot(*np.meshgrid(np.linspace(-1, 1, a.shape[1]), np.linspace(-1, 1, a.shape[0])))
        a *= np.clip((0.98 - r) / 0.25, 0, 1)                                              # gone well before its edge
        size = (round(sh.width * ks), round(sh.height * ks))
        sa = np.asarray(Image.fromarray((a * 255).round().astype('uint8')).resize(size, Image.LANCZOS)).astype(float) / 255
        half = sh.width / 2
        sl, src = paste_at(round(f['ox'] * SCALE + half * k - half * ks), round(f['oy'] * SCALE + half * k - half * ks), size)
        base[sl] *= (1 - SHADOW * sa[src])[..., None]
    for key, _ in ITEMS:
        f = fits[key]
        k = f['s'] * SCALE
        im = Image.open(os.path.join(WORK, layer, f'{key}.png')).convert('RGBA')
        a = np.asarray(im).astype(float) / 255
        pm = np.dstack([a[..., :3] * a[..., 3:4], a[..., 3:4]])                          # resized premultiplied: clean rims
        size = (round(im.width * k), round(im.height * k))
        pm = np.asarray(Image.fromarray((pm * 255).round().astype('uint8'), 'RGBA').resize(size, Image.LANCZOS)).astype(float) / 255
        pm[..., :3] = np.minimum(pm[..., :3], pm[..., 3:4])                               # no colour where nothing covers
        sl, src = paste_at(round(f['ox'] * SCALE), round(f['oy'] * SCALE), size)
        base[sl] = pm[src][..., :3] + base[sl] * (1 - pm[src][..., 3:4])
    return Image.fromarray((base * 255).round().clip(0, 255).astype('uint8'))


place('clay').save(os.path.join(OUT, 'white.png'))
place('unity').save(os.path.join(OUT, 'colour.png'))
