"""The onlookers behind the argument (the user, 2026-12-01: "我在给你画个看戏的人群立绘，你到时候替换后面的npc小人";
"看热闹的psd版本…你先用上给我看看效果"; then "灰色小人剪影有些糊成一团，你看如果描边会不会好一些"): 看热闹.psd in the
project's root (not in git), a row of grey silhouettes in three layers, each the same row of people a shade apart and
shifted along (the back one darkest). Each layer is cut to what is drawn on it (with room round it for a line) and saved
with where it sat on the canvas, so that HaggleScreen can stand them up again as drawn, layer over layer (and bob each
one on its own). The 背景 (white) layer is left out.

Each layer with a paper-white edge round it, as a cut-out has (the user chose it over none and over an ink line,
2026-12-01: "米白描边的不错"), in three greys to set side by side (the user: "灰色…有点浅"): as drawn, a little darker,
darker still. The game shows crowd_N.png (the look chosen, DEFAULT) and, for the comparison run (-crowdshots),
crowd_N_<look>.png.

    python -P Unity/Tools/crowd.py [看热闹.psd] [--all]   -> Unity/Assets/Resources/UI/Crowd/crowd_*.png and crowd.json
    (--all: each look as crowd_N_<look>.png beside the chosen one, for -crowdshots)
"""
import json
import os
import sys

import numpy as np
from PIL import Image
from psd_tools import PSDImage
from scipy import ndimage

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
OUT = os.path.join(HERE, '..', 'Assets', 'Resources', 'UI', 'Crowd')
PAD = 12                      # room round each layer for its line (px, at the drawing's own size)
EXT = 110                     # the bottom let down further (the flat-cut grey carried on), behind the text box, so a
                              # person jumping never shows the bottom edge
LOOKS = {                     # the line (colour, width in px at the drawing's size: about 0.6 of that on the screen)
    'paper': ((248, 241, 226), 7.0, 1.0),       # and how dark the grey: as drawn,
    'paper_d1': ((248, 241, 226), 7.0, 0.78),   # a little darker (the user: "灰色…有点浅"),
    'paper_d2': ((248, 241, 226), 7.0, 0.62),   # darker still
}
DEFAULT = 'paper_d2'           # (the user chose it, 2026-12-01: "3不错，用3吧")


def outlined(im, look):
    """The layer with a line round what is drawn on it (anti-aliased, outside the shape)."""
    colour, width, shade = LOOKS[look]
    a = np.asarray(im, dtype=np.float32) / 255.0
    rgb, alpha = a[..., :3] * shade, a[..., 3]
    d = ndimage.distance_transform_edt(alpha < 0.5)          # how far each pixel outside is from the shape
    line = np.clip(width + 0.5 - d, 0.0, 1.0)                 # a band `width` wide, its outer edge softened
    col = np.array(colour, dtype=np.float32) / 255.0
    out_a = alpha + line * (1 - alpha)
    out_rgb = (rgb * alpha[..., None] + col * (line * (1 - alpha))[..., None]) / np.maximum(out_a, 1e-6)[..., None]
    return Image.fromarray((np.dstack([out_rgb, out_a]) * 255 + 0.5).clip(0, 255).astype(np.uint8), 'RGBA')


def people(alpha):
    """Where the row parts between one person and the next: the dips of its top edge between their heads (its lowest
    points, 60 px or more under the heads either side), so that each can be stood up and moved on their own."""
    H, W = alpha.shape
    on = alpha > 128
    top = np.array([np.argmax(on[:, x]) if on[:, x].any() else H for x in range(W)], dtype=float)
    sm = np.convolve(top, np.ones(25) / 25, 'same')
    cuts = [x for x in range(40, W - 40)
            if sm[x] == sm[max(0, x - 40):x + 40].max() and sm[x] - sm[max(0, x - 120):x + 120].min() > 60]
    out = []
    for x in cuts:   # (one cut to a dip)
        if not out or x - out[-1] > 60:
            out.append(int(x))
    return out


def main(path):
    psd = PSDImage.open(path)
    os.makedirs(OUT, exist_ok=True)
    for f in os.listdir(OUT):
        if f.startswith('crowd_') and f.endswith('.png'):
            os.remove(os.path.join(OUT, f))
    layers = []
    k = 0
    for layer in psd:   # bottom to top
        if layer.name == '背景' or layer.is_group() or not layer.visible:
            continue
        im = layer.topil().convert('RGBA')
        a = np.asarray(im)[..., 3]
        ys, xs = np.where(a > 0)
        if len(xs) == 0:
            continue
        # where the layer's own picture sits on the canvas, and what of it is drawn (with room round it)
        ox, oy = (layer.left, layer.top) if im.size != psd.size else (0, 0)
        x0, y0, x1, y1 = int(xs.min()) - PAD, int(ys.min()) - PAD, int(xs.max()) + 1 + PAD, int(ys.max()) + 1 + PAD
        cut = Image.new('RGBA', (x1 - x0, y1 - y0 + EXT), (0, 0, 0, 0))
        cut.paste(im.crop((max(0, x0), max(0, y0), min(im.width, x1), min(im.height, y1))), (max(0, -x0), max(0, -y0)))
        # the bottom carried on down: the drawing's lowest full row of grey (not its soft last edge, which only half
        # covers: carried down it showed as a pale band whenever someone jumped), repeated to the foot of the picture
        c = np.asarray(cut).copy()
        cover = (c[..., 3] > 250).sum(axis=1)
        low = int(np.where(cover > 0)[0].max())
        full = cover[max(0, low - 40):low + 1].max()
        src = max(y for y in range(max(0, low - 40), low + 1) if cover[y] >= 0.97 * full)
        c[src + 1:] = c[src]
        cut = Image.fromarray(c, 'RGBA')
        cuts = people(np.asarray(cut)[..., 3])
        name = f'crowd_{k}'
        outlined(cut, DEFAULT).save(os.path.join(OUT, name + '.png'))
        if ALL:   # (the other looks too, for the side-by-side run -crowdshots)
            for look in LOOKS:
                outlined(cut, look).save(os.path.join(OUT, f'{name}_{look}.png'))
        layers.append({'name': name, 'x': ox + x0, 'y': oy + y0, 'w': x1 - x0, 'h': y1 - y0 + EXT, 'cuts': cuts})
        print(f'{name}: {layer.name} at ({ox + x0}, {oy + y0}) {x1 - x0}x{y1 - y0 + EXT}, people cut at {cuts}')
        k += 1
    with open(os.path.join(OUT, 'crowd.json'), 'w', encoding='utf-8') as f:
        json.dump({'width': psd.width, 'height': psd.height, 'look': DEFAULT, 'ext': EXT, 'layers': layers}, f, ensure_ascii=False, indent=1)
    print('->', os.path.abspath(OUT))


ALL = '--all' in sys.argv

if __name__ == '__main__':
    args = [a for a in sys.argv[1:] if a != '--all']
    main(args[0] if args else os.path.join(REPO, '看热闹.psd'))
