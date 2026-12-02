"""
Cuts the UI kit sheet (the user's art: one picture of every frame, plaque, button and icon on white paper,
2026-11-28) into the sprites the game draws its interface with: Unity/Assets/Resources/UI/Kit/<name>.png, and
kit.json with each sprite's 9-slice borders (in its pixels) and, for the window's decorations, where they sit.

    python ui_kit.py <sheet.jpg> [--out DIR] [--preview preview.png]

How a piece comes off the paper: the white connected to the crop's edge is the paper; what is 2 px or more inside
the art is opaque; the pixels between are unmixed from white against the nearest opaque colour (so a soft edge keeps
its softness without a white fringe), and take that colour.

The big window frame (the panel with the cloud title tab, the clouds, the tassel and the hills) cannot stretch as
it is: its decorations would stretch with it. Here it is taken apart: a clean frame made of its plain corners and
edges (where a cloud or the tassel covers one side, the other side mirrored), and the decorations cut with the frame
under them, to be laid back on at their own size wherever the frame is drawn (UIKit.Window). The other plaques and
slots stretch as 9-slices; the buttons, icons and ornaments are drawn whole.
"""
import argparse
import json
import os

import cv2
import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "Assets", "Resources", "UI", "Kit"))

# where each piece is on the sheet (x0, y0, x1, y1), found with connected components and checked by eye
PIECES = {
    # 9-slice plaques and bars: (box, (left, bottom, right, top) borders)
    "plaque": ((1176, 270, 1394, 346), (46, 22, 46, 22)),            # cream, gold rim, notched ends: buttons, tags
    "plaque_band": ((1142, 174, 1430, 263), (56, 28, 56, 28)),       # cream inside a green band: bars, the HUD plates
    "bar_yellow": ((653, 871, 1057, 955), (64, 26, 64, 26)),         # the long yellow plaque: the main action
    "bar_green": ((654, 959, 1056, 1042), (64, 26, 64, 26)),         # the long green plaque: the other actions
    "slot_cream": ((24, 680, 109, 768), (26, 26, 26, 26)),           # square slots, notched corners: panels, cards
    "slot_green": ((116, 680, 197, 768), (26, 26, 26, 26)),
    "slot_gold": ((203, 680, 288, 768), (26, 26, 26, 26)),
    "slot_greenrim": ((296, 680, 377, 768), (26, 26, 26, 26)),
    # whole pieces
    "quat_cream": ((1143, 356, 1212, 424), None),
    "quat_mint": ((1213, 356, 1283, 424), None),
    "quat_green": ((1285, 354, 1356, 425), None),
    "quat_yellow": ((1359, 356, 1431, 425), None),
    "round_mint": ((1137, 448, 1230, 543), None),
    "round_green": ((1234, 448, 1329, 543), None),
    "round_yellow": ((1332, 449, 1425, 541), None),
    "arrow_left": ((1086, 568, 1167, 649), None),
    "arrow_right": ((1167, 568, 1248, 649), None),
    "arrow_up": ((1248, 568, 1329, 649), None),
    "arrow_down": ((1335, 570, 1416, 649), None),
    "icon_close": ((1087, 664, 1157, 736), None),
    "icon_ok": ((1158, 664, 1228, 736), None),
    "icon_gear": ((1229, 664, 1299, 736), None),
    "icon_help": ((1298, 664, 1362, 734), None),
    "icon_alert": ((1365, 664, 1431, 733), None),
    "clouds": ((869, 616, 1057, 704), None),
    "ribbon": ((1103, 778, 1178, 914), None),
    "tag": ((1207, 759, 1302, 1040), None),
    "pouch": ((1311, 815, 1437, 954), None),
    "roof_banners": ((18, 523, 425, 672), None),
    "card": ((15, 8, 380, 505), None),
    "bubble": ((420, 419, 1105, 617), None),
}

# the progress bar: its track and fill are made from the one bar on the sheet (fill green on the left)
BAR = (456, 636, 857, 686)


def sheet(path):
    return np.array(Image.open(path).convert("RGB")).astype(np.float32)


def cutout(rgb, papers=((255, 255, 255),), tol=22):
    """RGBA from a crop of the art on paper (see the module's notes). `papers`: the grounds to take away, white
    paper and, for a decoration lifted off a frame, the frame's cream inside; what is close to one of them and
    connected to the crop's edge through such pixels is ground."""
    h, w = rgb.shape[:2]
    pc = np.array(papers, np.float32)
    dists = np.stack([np.abs(rgb - p).max(axis=2) for p in pc])        # how far each pixel is from each ground
    which = dists.argmin(axis=0)
    diff = dists.min(axis=0)
    # the JPEG's ringing leaves specks of "art" in the paper next to the lines: small pieces on their own are paper
    art = (diff > tol).astype(np.uint8)
    n, lab, st, _ = cv2.connectedComponentsWithStats(art, connectivity=8)
    big = max((st[i, 4] for i in range(1, n)), default=0)
    specks = np.isin(lab, [i for i in range(1, n) if st[i, 4] < max(40, 0.002 * big)])
    near = ((diff <= tol) | specks).astype(np.uint8)
    n, lab = cv2.connectedComponents(near, connectivity=4)
    edge = set(np.unique(np.concatenate([lab[0], lab[-1], lab[:, 0], lab[:, -1]]))) - {0}
    bg = np.isin(lab, list(edge)) & (near > 0)
    dist = cv2.distanceTransform((~bg).astype(np.uint8), cv2.DIST_L2, 3)
    core = (~bg) & (dist > 2.0)
    # the ground's own distance from the art: only its first pixel or two can be the art's soft edge
    dist_bg = cv2.distanceTransform(bg.astype(np.uint8), cv2.DIST_L2, 3)
    if not core.any():
        core = ~bg
    # the nearest opaque colour, and the nearest ground's colour, for every pixel (labels number the zero pixels in
    # row-major order)
    _, labels = cv2.distanceTransformWithLabels((~core).astype(np.uint8), cv2.DIST_L2, 3, labelType=cv2.DIST_LABEL_PIXEL)
    zy, zx = np.nonzero(core)
    idx = np.clip(labels - 1, 0, len(zy) - 1)
    F = rgb[zy[idx], zx[idx]]
    if bg.any():
        _, gl = cv2.distanceTransformWithLabels((~bg).astype(np.uint8), cv2.DIST_L2, 3, labelType=cv2.DIST_LABEL_PIXEL)
        gy, gx = np.nonzero(bg)
        gi = np.clip(gl - 1, 0, len(gy) - 1)
        Pp = pc[which[gy[gi], gx[gi]]]
    else:
        Pp = np.broadcast_to(pc[0], rgb.shape)
    num = ((rgb - Pp) * (F - Pp)).sum(axis=2)
    den = ((F - Pp) ** 2).sum(axis=2) + 1e-3
    a = np.clip(num / den, 0, 1)
    a = np.where(core, 1.0, a)
    a = np.where(bg & ((diff < 7) | (dist_bg > 1.6)), 0.0, a)
    col = np.where(core[..., None], rgb, F)
    out = np.dstack([np.clip(col, 0, 255), a * 255]).astype(np.uint8)
    return out


def feather(rgba, side, n=12, rows=None, cols=None):
    """Fade a cut piece out towards one of its sides ('l', 'r', 't', 'b') over n pixels, only in the given rows (for
    'l'/'r') or columns (for 't'/'b'): where it lies on the frame's band, so it blends into the frame under it."""
    h, w = rgba.shape[:2]
    ramp = np.clip(np.arange(n, dtype=np.float32) / n, 0, 1)
    a = rgba[..., 3].astype(np.float32)
    r0, r1 = rows if rows else (0, h)
    c0, c1 = cols if cols else (0, w)
    if side == "l":
        a[r0:r1, :n] *= ramp[None, :]
    elif side == "r":
        a[r0:r1, w - n:] *= ramp[::-1][None, :]
    elif side == "t":
        a[:n, c0:c1] *= ramp[:, None]
    else:
        a[h - n:, c0:c1] *= ramp[::-1][:, None]
    rgba[..., 3] = a.astype(np.uint8)
    return rgba


def trim(rgba, pad=1):
    ys, xs = np.nonzero(rgba[..., 3] > 4)
    if len(ys) == 0:
        return rgba
    y0, y1 = max(0, ys.min() - pad), min(rgba.shape[0], ys.max() + 1 + pad)
    x0, x1 = max(0, xs.min() - pad), min(rgba.shape[1], xs.max() + 1 + pad)
    return rgba[y0:y1, x0:x1]


def frame_parts(S):
    """The big window frame taken apart. Its outer edges are measured on the sheet; returns the clean 9-slice frame and
    the decorations, each with where it sits relative to the frame's outer top-left corner (dx, dy) or its right/
    bottom edges."""
    P0 = S[0:420, 385:1135]                    # the panel and its surroundings, in panel coordinates (x + 385)
    art = (255 - P0.min(axis=2)) > 30
    rows = np.nonzero(art[:, 945 - 385])[0]    # x = 945 on the sheet: the top band between the tab and the right cloud
    col = np.nonzero(art[250])[0]               # y = 250: the left and right bands
    top, bottom = rows.min(), np.nonzero(art[:, 800 - 385])[0].max()
    left, right = col.min(), col.max()
    # the paint's grain a little calmer, so that the stretched parts and the decorations laid on them match
    P = P0.astype(np.uint8)
    for _ in range(2):
        P = cv2.bilateralFilter(P, 7, 18, 6)
    P = P.astype(np.float32)
    cream = np.median(P[150:280, 200:600].reshape(-1, 3), axis=0)
    # the band's thickness: from the top edge down to where the cream begins (at x = 945)
    colm = P[top:top + 60, 945 - 385]
    band = int(next(i for i in range(8, 60) if np.abs(colm[i] - cream).max() < 16))
    C = 72                                      # the corners' size (the notched step and the knob)
    F = P[top:bottom + 1, left:right + 1]
    fh, fw = F.shape[:2]
    tl = F[:C, :C]
    br = F[fh - C:, fw - C:].copy()
    # (the tassel's tip reaches into this corner's first rows, in the cream left of the inner line: cream there)
    tip = br[:10, :40]
    tip[np.abs(tip - cream).max(axis=2) > 14] = cream
    tr = tl[:, ::-1]
    bl = br[:, ::-1]
    xs = 945 - 385 - left                       # a clean column of the top band (between the tab and the right cloud)
    topm = F[:C, xs:xs + 8]
    botm = F[fh - C:, 800 - 385 - left:800 - 385 - left + 8]
    ys = 215 - top                              # a clean row of the left band (under the corner, above the hills)
    leftm = F[ys:ys + 8, :C]
    rightm = leftm[:, ::-1]
    mid = F[ys:ys + 8, 700 - 385 - left:700 - 385 - left + 8]
    clean = np.vstack([
        np.hstack([tl, topm, tr]),
        np.hstack([leftm, mid, rightm]),
        np.hstack([bl, botm, br]),
    ])
    # the cream inside as one even tone: the paper's stains, stretched along the edges, would draw streaks
    flat = np.abs(clean - cream).max(axis=2) < 24
    clean[flat] = cream
    # The decorations. Each is cut with the frame's band under it, and no further into the frame: the clouds and the
    # title tab down to the band's inner edge; the tassel and the hills lifted off the frame's cream as off paper.
    # Where a piece lies on the band, its ends fade out, so it blends into the band of the frame it is laid on.
    def piece(x0, y0, x1, y1, papers, fades):
        return P[y0:y1, x0:x1], (x0 - left, y0 - top), papers, fades
    white = ((255, 255, 255),)
    both = ((255, 255, 255), tuple(cream))
    b = band + 2
    yb = top - 18                                # the band's first row in a crop that starts at y = 18
    deco = {
        "frame_tab": piece(638 - 385, 0, 917 - 385, top + b, white, [("l", (top, top + b), None), ("r", (top, top + b), None)]),
        "frame_cloud_l": piece(470 - 385, 18, 640 - 385, top + b, white, [("l", (yb, yb + b), None), ("r", (yb, yb + b), None)]),
        "frame_cloud_r": piece(965 - 385, 18, right + 1, top + b, white, [("l", (yb, yb + b), None)]),
        "frame_tassel": piece(1018 - 385, top + b - 4, right + 1, 352, both,
                              [("t", None, (right + 1 - (1018 - 385) - b, right + 1 - (1018 - 385))),
                               ("b", None, (right + 1 - (1018 - 385) - b, right + 1 - (1018 - 385)))]),
        "frame_hills": piece(left, 280, 668 - 385, bottom + 1, both,
                             [("r", (bottom + 1 - 280 - b, bottom + 1 - 280), None), ("t", None, (0, b))]),
    }
    meta = {"size": [int(fw), int(fh)], "corner": C, "band": band}
    return clean, deco, meta


def bar_parts(S):
    x0, y0, x1, y1 = BAR
    B = S[y0:y1, x0:x1]
    h, w = B.shape[:2]
    art = (255 - B.min(axis=2)) > 30
    # the green fill: its rows and columns (green: G well above R and B)
    g = (B[..., 1] - B[..., 0] > 18) & (B[..., 1] - B[..., 2] > 30)
    gy, gx = np.nonzero(g)
    fx0, fx1, fy0, fy1 = gx.min(), gx.max(), gy.min(), gy.max()
    # track: the cream right part (past the fill's end, which runs a little over the middle) and its mirror
    rightp = B[:, max(fx1 + 9, w // 2):]
    track = np.hstack([rightp[:, ::-1], rightp])
    # fill: the green's rounded left end and its mirror
    end = min(24, (fx1 - fx0) // 3)
    fl = B[max(0, fy0 - 2):fy1 + 3, max(0, fx0 - 2):fx0 + end]
    fm = B[max(0, fy0 - 2):fy1 + 3, fx0 + end:fx0 + end + 8]
    fill = np.hstack([fl, fm, fl[:, ::-1]])
    return track, fill, end + 2


def lotus(S):
    """The lotus crown of the plaque with one (#2): above that plaque's top rim."""
    x0, y0, x1, y1 = 1206, 12, 1360, 75      # (its foot a few pixels into the rim it sits on)
    return S[y0:y1, x0:x1]


# The kit's bright yellow (the main buttons, the round and quatrefoil ones, the square gold slot, the windows' title
# tab) is drawn in a quieter colour (the user, 2026-11-29: "黄色底色过于亮眼"; they chose 米金, a paler gold of the same
# hue, over ochre, apricot, bean red, 秋香 and camel). --accent none keeps the sheet's yellow. Compared on the game's own
# shots in WhiteModel/StyleTest/按钮颜色_对比.
ACCENT = (236, 214, 158)
ACCENT_PIECES = ("bar_yellow", "slot_gold", "round_yellow", "quat_yellow", "frame_tab")


def _rgb_to_hsv(a):
    r, g, b = a[..., 0], a[..., 1], a[..., 2]
    mx, mn = a.max(-1), a.min(-1)
    d = mx - mn
    m = d > 1e-6
    safe = np.where(m, d, 1)
    rc, gc, bc = (mx - r) / safe, (mx - g) / safe, (mx - b) / safe
    h = np.where(r == mx, bc - gc, np.where(g == mx, 2 + rc - bc, 4 + gc - rc))
    h = np.where(m, (h / 6) % 1, 0)
    s = np.where(mx > 1e-6, d / np.where(mx > 1e-6, mx, 1), 0)
    return np.stack([h, s, mx], -1)


def _hsv_to_rgb(a):
    h, s, v = a[..., 0] * 6, a[..., 1], a[..., 2]
    i = np.floor(h).astype(int) % 6
    f = h - np.floor(h)
    p, q, t = v * (1 - s), v * (1 - s * f), v * (1 - s * (1 - f))
    return np.stack([np.choose(i, [v, q, p, p, t, v]), np.choose(i, [t, v, v, q, p, p]), np.choose(i, [p, p, t, v, v, q])], -1)


def accent(rgba, target):
    """The piece's yellows (its fill and darker gold rim) moved to `target`, each pixel keeping how much lighter or darker
    and how much more or less saturated it was than the fill; its brown lines, its alpha and all else as they were."""
    a = rgba[..., :3].astype(np.float32) / 255
    hsv = _rgb_to_hsv(a)
    h, s, v = hsv[..., 0] * 360, hsv[..., 1], hsv[..., 2]
    w = np.clip(1 - np.abs(h - 49) / 13, 0, 1) * np.clip((s - 0.38) / 0.18, 0, 1) * np.clip((v - 0.58) / 0.18, 0, 1)
    t = _rgb_to_hsv(np.array(target, np.float32)[None, None] / 255)[0, 0]
    new = np.stack([np.full_like(h, t[0]), np.clip(t[1] * s / 0.70, 0, 1), np.clip(t[2] * v / 0.96, 0, 1)], -1)
    out = a * (1 - w[..., None]) + _hsv_to_rgb(new) * w[..., None]
    res = rgba.copy()
    res[..., :3] = (np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8)
    return res


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("sheet")
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--preview", default=None)
    ap.add_argument("--accent", default="#ecd69e", help="the colour the kit's yellow becomes (#rrggbb), or none")
    a = ap.parse_args()
    os.makedirs(a.out, exist_ok=True)
    S = sheet(a.sheet)
    kit = {"_note": "Made by Unity/Tools/ui_kit.py from the UI kit sheet. border: left, bottom, right, top in the sprite's "
                    "pixels (9-slice); the window's decorations: their offset from the frame's outer top-left (dx, dy), "
                    "anchored to the side named in 'at'.", "sprites": {}}
    made = {}

    tint = None if a.accent.lower() == "none" else tuple(int(a.accent.lstrip("#")[k:k + 2], 16) for k in (0, 2, 4))

    def save(name, rgba, border=None, extra=None):
        if tint and name in ACCENT_PIECES:
            rgba = accent(rgba, tint)
        Image.fromarray(rgba).save(os.path.join(a.out, name + ".png"))
        e = {"size": [int(rgba.shape[1]), int(rgba.shape[0])]}
        if border:
            e["border"] = [int(v) for v in border]
        if extra:
            e.update(extra)
        kit["sprites"][name] = e
        made[name] = rgba

    for name, (box, border) in PIECES.items():
        x0, y0, x1, y1 = box
        pad = 3
        crop = S[max(0, y0 - pad):y1 + pad, max(0, x0 - pad):x1 + pad]
        rgba = cutout(crop)
        # the padding is only context for the edges: nothing outside the box (a neighbour touching it) is kept
        px0, py0 = x0 - max(0, x0 - pad), y0 - max(0, y0 - pad)
        keep = np.zeros(rgba.shape[:2], bool)
        keep[py0:py0 + (y1 - y0), px0:px0 + (x1 - x0)] = True
        rgba[~keep, 3] = 0
        if border is None:
            rgba = trim(rgba)
        else:
            rgba = trim(rgba, pad=0)
        save(name, rgba, border)

    clean, deco, meta = frame_parts(S)
    rgba = cutout(np.pad(clean, ((4, 4), (4, 4), (0, 0)), constant_values=255))
    rgba = rgba[4:-4, 4:-4]
    C = meta["corner"]
    save("frame", rgba, (C, C, C, C), {"source_size": meta["size"]})
    fw, fh = meta["size"]
    for name, (crop, (dx, dy), papers, fades) in deco.items():
        rgba = cutout(np.pad(crop, ((4, 4), (4, 4), (0, 0)), constant_values=255), papers)[4:-4, 4:-4]
        for side, rows, cols in fades:
            rgba = feather(rgba, side, 12, rows, cols)
        h, w = rgba.shape[:2]
        at = {"frame_tab": "top", "frame_cloud_l": "topleft", "frame_cloud_r": "topright",
              "frame_tassel": "topright", "frame_hills": "bottomleft"}[name]
        # offsets: from the frame's outer edge on that side (x from the left or right edge, y from the top or bottom)
        if at in ("topright",):
            off = [int(dx + w - fw), int(dy)]                 # its right edge's x from the frame's right edge, its top from the frame's top
        elif at == "bottomleft":
            off = [int(dx), int(dy + h - fh)]                 # its left from the frame's left, its bottom from the frame's bottom
        elif at == "top":
            off = [int(dx + w / 2 - fw / 2), int(dy)]        # its centre's x from the frame's centre, its top from the frame's top
        else:
            off = [int(dx), int(dy)]
        save(name, rgba, None, {"at": at, "offset": off})
    track, fill, end = bar_parts(S)
    save("bar_track", cutout(np.pad(track, ((4, 4), (4, 4), (0, 0)), constant_values=255))[4:-4, 4:-4],
         (track.shape[1] // 2 - 4, 0, track.shape[1] // 2 - 4, 0))
    save("bar_fill", cutout(np.pad(fill, ((4, 4), (4, 4), (0, 0)), constant_values=255))[4:-4, 4:-4], (end, 0, end, 0))
    save("lotus", trim(cutout(np.pad(lotus(S), ((4, 4), (4, 4), (0, 0)), constant_values=255))))
    json.dump(kit, open(os.path.join(a.out, "kit.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)

    if a.preview:
        # every piece on a dark and a light ground, to see the edges
        names = list(made)
        cols, cell = 6, 300
        rows = (len(names) + cols - 1) // cols
        sheet_im = Image.new("RGB", (cols * cell, rows * cell), (60, 64, 70))
        from PIL import ImageDraw
        d = ImageDraw.Draw(sheet_im)
        for i, n in enumerate(names):
            im = Image.fromarray(made[n])
            im.thumbnail((cell - 20, cell - 40))
            cx, cy = (i % cols) * cell, (i // cols) * cell
            if (i // cols) % 2:
                d.rectangle([cx, cy, cx + cell, cy + cell], fill=(196, 170, 120))
            sheet_im.paste(im, (cx + 10, cy + 28), im)
            d.text((cx + 8, cy + 6), n, fill=(255, 255, 255))
        sheet_im.save(a.preview)
    print(len(made), "sprites ->", a.out)


if __name__ == "__main__":
    main()
