"""
A figure's recoloured copies (the user drew most looks four times in different colours; only one of each set is
layered, the others merged into one layer, same shape at another place on the canvas): each copy's card, cut by the
layered one's masks, so char_puppet.py makes its pieces with the same cuts and joints.

Writes WhiteModel/Characters/<id>_<name>/ (card.png, plus the layered figure's meta.json and masks).

PYTHONUTF8=1 python WhiteModel/char_recolor.py shusheng
"""
import json
import os
import shutil
import sys

import numpy as np
from PIL import Image
from psd_tools import PSDImage
from scipy import ndimage as ndi

Image.MAX_IMAGE_PIXELS = None
HERE = os.path.dirname(os.path.abspath(__file__))
PSD = os.path.join(os.path.dirname(HERE), "人物.psd")

# per figure: its PSD group, and each copy's name and offset (x, y) from the layered one on the canvas (found by
# matching the silhouettes: they overlap exactly). A copy is in the group's own merged layer, unless it names another:
# ("top", "name#k"), the k-th layer of that name at the top of the PSD. The offsets are where to start looking: the
# best overlap within a few pixels of it is taken
COPIES = {
    "shusheng": dict(group="书生", copies={"brown": (-685, -7), "green": (670, -10), "purple": (1341, -11)}),
    "furen": dict(group="富贵女性", copies={"purple": (-2000, -16), "cyan": (-1320, -16), "green": (-632, -8)}),
    "haizi": dict(group="孩子", copies={"purple": (-2008, 48), "cyan": (-1304, 32), "green": (-632, 32)}),
    "guanshi": dict(group="管事", copies={"brown": (696, 8)}),
    "gongren": dict(group="工人", copies={"green": (728, 8), "butcher": ((8, 1112), ("top", "肉脯老板#0"))}),
    "laofu": dict(group="老妇", copies={"teal": ((744, -1176), ("top", "图层 63#0")),
                                        "pink": ((744, 8), ("top", "图层 63#1"))}),
}


def nearest_fill(rgb, solid):
    idx = ndi.distance_transform_edt(~solid, return_distances=False, return_indices=True)
    return rgb[idx[0], idx[1]]


def main(fid):
    cfg = COPIES[fid]
    src = os.path.join(HERE, "Characters", fid)
    meta = json.load(open(os.path.join(src, "meta.json"), encoding="utf-8"))
    x0, y0, W, H = meta["crop"]
    ref = np.asarray(Image.open(os.path.join(src, "card.png")))[..., 3] > 128
    psd = PSDImage.open(PSD)
    grp = next(l for l in psd if l.is_group() and l.name == cfg["group"])
    layers = {}

    def layer(src):
        if src not in layers:
            if src is None:
                lay = [l for l in grp if not l.is_group()][0]
            else:
                name, k = src[1].split("#")
                lay = [l for l in psd if not l.is_group() and l.name == name][int(k)]
            layers[src] = np.asarray(lay.composite(viewport=psd.viewbox).convert("RGBA"), np.float32) / 255
        return layers[src]

    for name, spec in cfg["copies"].items():
        (dx0, dy0), lsrc = (spec, None) if isinstance(spec[0], int) else spec
        full = layer(lsrc)
        best = None
        for dy in range(dy0 - 12, dy0 + 13, 2):
            for dx in range(dx0 - 12, dx0 + 13, 2):
                a = full[y0 + dy:y0 + dy + H, x0 + dx:x0 + dx + W][: ref.shape[0], :, 3][::4, ::4] > 0.5
                r = ref[::4, ::4][: a.shape[0], : a.shape[1]]
                if a.shape != r.shape:
                    continue
                iou = (a & r).sum() / max((a | r).sum(), 1)
                if best is None or iou > best[0]:
                    best = (iou, dx, dy)
        _, bx, by = best
        for dy in range(by - 2, by + 3):                            # then to the pixel
            for dx in range(bx - 2, bx + 3):
                a = full[y0 + dy:y0 + dy + H, x0 + dx:x0 + dx + W][: ref.shape[0], :, 3] > 0.5
                iou = (a & ref).sum() / max((a | ref).sum(), 1)
                if iou > best[0] or (dx, dy) == (bx, by):
                    best = max(best, (iou, dx, dy))
        _, dx, dy = best
        comp = full[y0 + dy:y0 + dy + H, x0 + dx:x0 + dx + W][: ref.shape[0]]
        mask = ndi.binary_fill_holes(comp[..., 3] > 0.5)
        iou = (mask & ref).sum() / max((mask | ref).sum(), 1)
        # as char_prep.py's card: opaque inside the silhouette, painted on white paper; colours run on under the clear
        on_paper = comp[..., :3] * comp[..., 3:4] + (1 - comp[..., 3:4])
        card_a = np.maximum(comp[..., 3], ndi.binary_erosion(mask, iterations=2).astype(np.float32))
        seen = card_a > 0.02
        rgba = np.concatenate([np.where(seen[..., None], np.where((card_a > comp[..., 3])[..., None], on_paper, comp[..., :3]),
                                        nearest_fill(comp[..., :3], seen)), card_a[..., None]], -1)
        out = os.path.join(HERE, "Characters", f"{fid}_{name}")
        os.makedirs(out, exist_ok=True)
        Image.fromarray((np.clip(rgba, 0, 1) * 255).astype(np.uint8)).save(os.path.join(out, "card.png"))
        for f in ("meta.json", "head_mask.png", "lines_mask.png", "skin_mask.png"):
            shutil.copy(os.path.join(src, f), os.path.join(out, f))
        print(f"  {fid}_{name}: offset ({dx}, {dy}), silhouette overlap with the layered one {iou:.3f}")


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "shusheng")
