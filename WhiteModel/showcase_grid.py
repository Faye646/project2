"""Lays food models out in a grid on white, no text: their white models (白模) in the upper half and the same models
coloured in the lower half, each in the same place in its half, a soft shadow under each. Each model is fitted to its
cell (so a flat plate and a deep bowl come out about as wide), the white and the coloured one with the same fit.

    1. Unity -batchmode -quit -projectPath Unity -executeMethod BianHe.EditorTools.ShowcaseBake.Run -ids <ids> -out <work>/unity -size 1024 [-plaintoon]
    2. blender -b --factory-startup --python WhiteModel/showcase_clay.py -- WhiteModel/Food <work>/unity <work>/clay <ids> clay
       blender -b --factory-startup --python WhiteModel/showcase_clay.py -- WhiteModel/Food <work>/unity <work>/shadow <ids> shadow
    3. python WhiteModel/showcase_grid.py <work> <ids> <out.png> [columns 4] [shadow 0.5]

<ids> are comma-separated; a '|' between them starts a new row (rows shorter than the columns stand in the middle).

(2026-10-29: the 8 简单菜 D01–D08, coloured with -plaintoon as in the editor recording; then all their ingredients and
seasonings in one picture, a row per kind.)
"""
import os
import sys

import numpy as np
from PIL import Image

WORK, OUT = sys.argv[1], sys.argv[3]
COLS = int(sys.argv[4]) if len(sys.argv) > 4 else 4
SHADOW = float(sys.argv[5]) if len(sys.argv) > 5 else 0.5
SHADOW_FRAME = 2.5                       # the shadow pass sees this much more than the model renders (showcase_clay.py)
CELL_W, CELL_H = 720, 560                # one model's room
MARGIN, GAP = 140, 220                   # round the picture, and between the white half and the coloured one
FILL_W, FILL_H = 0.84, 0.78              # how much of its cell a model may take

# the rows: as given between '|', each cut to the columns
ROWS = []
for part in sys.argv[2].split('|'):
    ids = [k for k in part.split(',') if k]
    ROWS += [ids[i:i + COLS] for i in range(0, len(ids), COLS)]
IDS = [k for row in ROWS for k in row]
rows = len(ROWS)
W = MARGIN * 2 + COLS * CELL_W
HALF = rows * CELL_H
H = MARGIN * 2 + HALF * 2 + GAP
base = np.ones((H, W, 3))


def load(layer, key):
    a = np.asarray(Image.open(os.path.join(WORK, layer, f'{key}.png')).convert('RGBA')).astype(float) / 255
    return a


def fit(key):
    """Scale and the render pixel to put at the cell's middle: from what the white and the coloured renders cover."""
    cover = (load('unity', key)[..., 3] > 0.5) | (load('clay', key)[..., 3] > 0.5)
    ys, xs = np.nonzero(cover)
    bw, bh = xs.max() - xs.min() + 1, ys.max() - ys.min() + 1
    k = min(FILL_W * CELL_W / bw, FILL_H * CELL_H / bh)
    return k, ((xs.min() + xs.max()) / 2, (ys.min() + ys.max()) / 2)


def paste_region(x, y, w, h):
    sl = (slice(max(0, y), min(H, y + h)), slice(max(0, x), min(W, x + w)))
    return sl, (slice(sl[0].start - y, sl[0].stop - y), slice(sl[1].start - x, sl[1].stop - x))


fits = {key: fit(key) for key in IDS}
cells = []   # (key, layer, cell middle x, y)
for half, layer in enumerate(('clay', 'unity')):
    for r, row in enumerate(ROWS):
        x0 = MARGIN + (COLS - len(row)) * CELL_W / 2          # a short row in the middle
        for c, key in enumerate(row):
            cells.append((key, layer, x0 + (c + 0.5) * CELL_W, MARGIN + half * (HALF + GAP) + (r + 0.5) * CELL_H))

for key, layer, cx, cy in cells:   # the shadows first, all of them under every model
    k, (mx, my) = fits[key]
    sh = np.asarray(Image.open(os.path.join(WORK, 'shadow', f'{key}.png')).convert('RGBA')).astype(float)[..., 3] / 255
    a = np.clip((sh - 0.025) / 0.975, 0, 1)                                             # the catcher's faint noise off
    rr = np.hypot(*np.meshgrid(np.linspace(-1, 1, a.shape[1]), np.linspace(-1, 1, a.shape[0])))
    a *= np.clip((0.98 - rr) / 0.25, 0, 1)                                              # gone well before its edge
    # the shadow pass is centred on the same point as the model's frame, SHADOW_FRAME times as wide
    frame = load('unity', key).shape[1]
    sw = round(frame * k * SHADOW_FRAME)
    sa = np.asarray(Image.fromarray((a * 255).round().astype('uint8')).resize((sw, sw), Image.LANCZOS)).astype(float) / 255
    fx, fy = cx - (mx - frame / 2) * k, cy - (my - frame / 2) * k                    # the frame's middle on the picture
    sl, src = paste_region(round(fx - sw / 2), round(fy - sw / 2), sw, sw)
    base[sl] *= (1 - SHADOW * sa[src])[..., None]

for key, layer, cx, cy in cells:
    k, (mx, my) = fits[key]
    a = load(layer, key)
    pm = np.dstack([a[..., :3] * a[..., 3:4], a[..., 3:4]])                          # resized premultiplied: clean rims
    w = round(a.shape[1] * k)
    pm = np.asarray(Image.fromarray((pm * 255).round().astype('uint8'), 'RGBA').resize((w, w), Image.LANCZOS)).astype(float) / 255
    pm[..., :3] = np.minimum(pm[..., :3], pm[..., 3:4])                               # no colour where nothing covers
    sl, src = paste_region(round(cx - mx * k), round(cy - my * k), w, w)
    base[sl] = pm[src][..., :3] + base[sl] * (1 - pm[src][..., 3:4])

Image.fromarray((base * 255).round().clip(0, 255).astype('uint8')).save(OUT)
print('->', OUT, W, H)
