"""Each food model on its own picture, on white with no text, coloured (ShowcaseBake's render) or with --clay its white
model (showcase_clay.py's clay pass), with its soft shadow (the shadow pass) under it, fitted to a square picture. The
fit is taken from what both versions cover, so an item's white and coloured pictures line up exactly. Named by the
game's data: dishes go to 菜品/<id>_<name>.png, seasonings to 调料/<name>.png, other ingredients to 食材/<name>.png.

    1. Unity -batchmode -quit -projectPath Unity -executeMethod BianHe.EditorTools.ShowcaseBake.Run -ids <ids> -out <work>/unity -size 2048 [-plaintoon]
    2. blender -b --factory-startup --python WhiteModel/showcase_clay.py -- WhiteModel/Food <work>/unity <work>/clay <ids> clay 2048
       blender -b --factory-startup --python WhiteModel/showcase_clay.py -- WhiteModel/Food <work>/unity <work>/shadow <ids> shadow
    3. python WhiteModel/showcase_each.py <work> <ids> <out dir> [--clay] [picture px 2048] [shadow 0.5]

(2026-10-29: the 8 简单菜 D01–D08 with all their ingredients and seasonings, coloured with -plaintoon.)
"""
import json
import os
import sys

import numpy as np
from PIL import Image

ARGS = [a for a in sys.argv[1:] if not a.startswith('--')]
WORK, IDS, OUT = ARGS[0], ARGS[1].split(','), ARGS[2]
PX = int(ARGS[3]) if len(ARGS) > 3 else 2048
SHADOW = float(ARGS[4]) if len(ARGS) > 4 else 0.5
LAYER = 'clay' if '--clay' in sys.argv else 'unity'
SHADOW_FRAME = 2.5          # the shadow pass sees this much more than the model renders (showcase_clay.py)
FILL_W, FILL_H = 0.8, 0.72  # how much of the picture a model may take (room under it for its shadow)

DATA = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'Unity', 'Assets', 'Resources',
                                   'GameData.json'), encoding='utf-8'))
DISHES = {r['id']: r['name'] for r in DATA['recipes']}
INGS = {x['id']: x for x in DATA['ingredients']}


def where(key):
    if key in DISHES:
        return os.path.join('菜品', f'{key}_{DISHES[key]}.png')
    ing = INGS[key]
    return os.path.join('调料' if ing.get('category') == 'seasoning' else '食材', ing['name'] + '.png')


def load(layer, key):
    path = os.path.join(WORK, layer, f'{key}.png')
    return np.asarray(Image.open(path).convert('RGBA')).astype(float) / 255 if os.path.exists(path) else None


def paste_region(x, y, w, h):
    sl = (slice(max(0, y), min(PX, y + h)), slice(max(0, x), min(PX, x + w)))
    return sl, (slice(sl[0].start - y, sl[0].stop - y), slice(sl[1].start - x, sl[1].stop - x))


for key in IDS:
    a = load(LAYER, key)
    frame = a.shape[1]
    cover = np.zeros(a.shape[:2], bool)
    for layer in ('unity', 'clay'):                 # the fit from what both versions cover
        b = load(layer, key)
        if b is not None:
            cover |= b[..., 3] > 0.5
    ys, xs = np.nonzero(cover)
    bw, bh = xs.max() - xs.min() + 1, ys.max() - ys.min() + 1
    k = min(FILL_W * PX / bw, FILL_H * PX / bh)
    mx, my = (xs.min() + xs.max()) / 2, (ys.min() + ys.max()) / 2
    cx, cy = PX / 2, PX * 0.47                      # a little above the middle: the shadow falls under it
    base = np.ones((PX, PX, 3))

    # the shadow, centred on the frame's middle, SHADOW_FRAME times as wide, faded out well before its edge
    sh = np.asarray(Image.open(os.path.join(WORK, 'shadow', f'{key}.png')).convert('RGBA')).astype(float)[..., 3] / 255
    sa = np.clip((sh - 0.025) / 0.975, 0, 1)
    rr = np.hypot(*np.meshgrid(np.linspace(-1, 1, sa.shape[1]), np.linspace(-1, 1, sa.shape[0])))
    sa *= np.clip((0.98 - rr) / 0.25, 0, 1)
    sw = round(frame * k * SHADOW_FRAME)
    sa = np.asarray(Image.fromarray((sa * 255).round().astype('uint8')).resize((sw, sw), Image.LANCZOS)).astype(float) / 255
    fx, fy = cx - (mx - frame / 2) * k, cy - (my - frame / 2) * k
    sl, src = paste_region(round(fx - sw / 2), round(fy - sw / 2), sw, sw)
    base[sl] *= (1 - SHADOW * sa[src])[..., None]

    # the model, resized premultiplied (clean rims), over it
    pm = np.dstack([a[..., :3] * a[..., 3:4], a[..., 3:4]])
    w = round(frame * k)
    pm = np.asarray(Image.fromarray((pm * 255).round().astype('uint8'), 'RGBA').resize((w, w), Image.LANCZOS)).astype(float) / 255
    pm[..., :3] = np.minimum(pm[..., :3], pm[..., 3:4])
    sl, src = paste_region(round(cx - mx * k), round(cy - my * k), w, w)
    base[sl] = pm[src][..., :3] + base[sl] * (1 - pm[src][..., 3:4])

    path = os.path.join(OUT, where(key))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    Image.fromarray((base * 255).round().clip(0, 255).astype('uint8')).save(path)
    print('->', path)
