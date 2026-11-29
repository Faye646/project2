"""
人物.psd → what a 3D figure is built from (step 0 of the character samples, 2026-11-26).

For one figure of the PSD (its own layers: colour fills and one ink-line layer):
  front.png   the fills with the inner ink lines; the outer ink line is left out (in 3D the outline is drawn where the
              camera sees the edge, and a drawn edge line would smear over the top of the head and the shoulders,
              which the hall camera sees from 30° above), and every colour runs on past its edge (bled) so that the
              sides and a texture's filtering never pick up the paper.
  back.png    a back view made from the front: hair over the whole head, the outer robe across the back, no hands.
  atlas.png   front (left half) and back (right half), 1024², what the model's UVs point into.
  card.png    the drawing as it is (with its outline, on transparent): the 纸片 sample; card_sit.png down to the hips.
  mesh_<s>.npz  the inflated volume: every point of the silhouette as thick as the balls inscribed in the silhouette
              reach there (a tube gets a round cross-section, a blob a ball), times a depth factor s; marching cubes,
              in metres (Blender axes: x right, z up, the feet at z = 0; the drawing faces -y).
  meta.json   scale and the atlas mapping, the joint heights.

PYTHONUTF8=1 python WhiteModel/char_prep.py shusheng
"""
import json
import os
import sys

import cv2
import numpy as np
from PIL import Image
from psd_tools import PSDImage
from scipy import ndimage as ndi
from skimage.measure import marching_cubes

Image.MAX_IMAGE_PIXELS = None
HERE = os.path.dirname(os.path.abspath(__file__))
PSD = os.path.join(os.path.dirname(HERE), "人物.psd")

# one entry per figure: its PSD group (and the sub-group with the layers), its height in metres, which layer is
# which, and the joints as fractions of the figure's height from the top (bun) down (read off the drawing)
FIGS = {
    "shusheng": dict(
        group="书生", sub="新建组", height=1.55,
        lines="图层 20", hair="图层 21", skin="图层 22", outer="图层 23", inner="图层 25", jade="图层 26",
        chin=0.405, hip=0.645, knee=0.815, outer_line=6,
    ),
    # the 小二 (the second group of that name, 第一排第五个): only what the paper puppet needs (char_puppet.py)
    "xiaoer": dict(
        group="小二", nth=1, height=1.5, puppet_only=True,
        lines="图层 29", hair="图层 30", skin="从选区", outer="图层 32",
        chin=0.385, hip=0.64, knee=0.8, outer_line=6,
    ),
    # the other looks of the PSD (2026-11-26), paper puppets only. A layer named twice is picked as "name#k" (the k-th of
    # that name, bottom up); region: the canvas box of the layered figure, where its group also holds a merged copy
    "furen": dict(            # 富贵女性: the layered one is the rose one (the 4th of the first row)
        group="富贵女性", sub="新建组", height=1.5, puppet_only=True,
        lines="图层 2", hair="图层 4#1", skin="图层 4#0", outer="图层 7",
        chin=0.42, hip=0.64, knee=0.8, outer_line=6,
    ),
    "haizi": dict(            # 孩子: the pink one (the 4th of the second row)
        group="孩子", sub="新建组", height=1.12, puppet_only=True,
        lines="图层 35", hair="图层 36", skin="图层 38#1", outer="图层 38#0",
        chin=0.36, hip=0.68, knee=0.84, outer_line=6,
    ),
    "sushi": dict(            # 苏轼
        group="苏轼", height=1.62, puppet_only=True,
        lines="图层 34", hair="从选区", skin="图层 36", outer="图层 38",
        chin=0.41, hip=0.655, knee=0.81, outer_line=6,
    ),
    "suzhe": dict(            # 苏辙: 苏轼's figure in other clothes
        group="苏辙", height=1.6, puppet_only=True,
        lines="图层 34", hair="从选区", skin="图层 36", outer="图层 38",
        chin=0.41, hip=0.655, knee=0.81, outer_line=6,
    ),
    "guniang": dict(          # the girl the PSD calls 小二 too (the first group of that name): a guest, or a stall's owner
        group="小二", nth=0, height=1.45, puppet_only=True,
        lines="图层 51", hair="图层 52", skin="图层 52", outer="图层 53",
        chin=0.4, hip=0.66, knee=0.84, outer_line=6,
    ),
    "guanshi": dict(          # 管事: the blue one is layered, the brown one is a merged copy in the same group
        group="管事", region=(3380, 1130, 4060, 2350), height=1.6, puppet_only=True,
        lines="图层 47", hair="图层 48", skin="图层 48", outer="图层 50#1",
        chin=0.42, hip=0.763, knee=0.886, outer_line=6,
    ),
    "gongren": dict(          # 工人: the blue one is layered (skin, hair and beard in one layer), the green one merged
        group="工人", region=(4940, 0, 5560, 1262), height=1.65, puppet_only=True,
        lines="图层 55", hair="图层 57#2", skin="图层 57#2", outer="图层 57#1",
        chin=0.4, hip=0.697, knee=0.843, outer_line=6,
    ),
    "laofu": dict(            # 老妇: the blue one is layered, the teal and the pink ones are loose merged layers
        group="老妇", height=1.45, puppet_only=True,
        lines="图层 61", hair="图层 63#1", skin="图层 63#1", outer="图层 63#0",
        chin=0.42, hip=0.67, knee=0.84, outer_line=6,
    ),
}
DEPTHS = {"flat": 0.45, "mid": 0.7, "full": 1.0}
WORK = 4          # the volume is built at 1/WORK of the drawing's resolution
ATLAS = 1024


def over(dst, src):
    """Straight-alpha 'over' of float RGBA arrays."""
    a_s, a_d = src[..., 3:4], dst[..., 3:4]
    a = a_s + a_d * (1 - a_s)
    rgb = np.where(a > 1e-6, (src[..., :3] * a_s + dst[..., :3] * a_d * (1 - a_s)) / np.maximum(a, 1e-6), 0)
    return np.concatenate([rgb, a], -1)


def nearest_fill(rgb, solid):
    """Every pixel that is not solid takes the colour of the nearest solid one."""
    idx = ndi.distance_transform_edt(~solid, return_distances=False, return_indices=True)
    return rgb[idx[0], idx[1]]


def inpaint(rgb, hole, radius):
    """The hole filled smoothly from round it (Telea)."""
    img = (np.clip(rgb, 0, 1) * 255).astype(np.uint8)
    return cv2.inpaint(img, hole.astype(np.uint8) * 255, radius, cv2.INPAINT_TELEA).astype(np.float32) / 255


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1)
    return t * t * (3 - 2 * t)


def inflate(mask):
    """Height of the union of the balls inscribed in the silhouette, at each pixel (pixels)."""
    d = ndi.distance_transform_edt(mask)
    r = int(np.ceil(d.max()))
    d2 = np.where(mask, d * d, -1e9)
    pad = r + 1
    p = np.pad(d2, pad, constant_values=-1e9)
    best = np.full(mask.shape, -1e9)
    h, w = mask.shape
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            r2 = dx * dx + dy * dy
            if r2 > r * r:
                continue
            np.maximum(best, p[pad + dy: pad + dy + h, pad + dx: pad + dx + w] - r2, out=best)
    return np.sqrt(np.clip(best, 0, None)) * mask


def main(fid):
    cfg = FIGS[fid]
    out = os.path.join(HERE, "Characters", fid)
    os.makedirs(out, exist_ok=True)

    psd = PSDImage.open(PSD)
    grp = [l for l in psd if l.is_group() and l.name == cfg["group"]][cfg.get("nth", 0)]
    sub = next(l for l in grp if l.is_group() and l.name == cfg["sub"]) if cfg.get("sub") else grp
    layers = [(l.name, np.asarray(l.composite(viewport=psd.viewbox).convert("RGBA"), np.float32) / 255)
              for l in sub if not l.is_group()]                     # bottom → top
    if cfg.get("region"):                                           # only the layered figure (not a merged copy beside it)
        rx0, ry0, rx1, ry1 = cfg["region"]
        keep = np.zeros(layers[0][1].shape[:2], bool)
        keep[ry0:ry1, rx0:rx1] = True
        for _, a in layers:
            a[~keep] = 0
    alpha_all = np.max([a[..., 3] for _, a in layers], 0)
    ys, xs = np.nonzero(alpha_all > 0.03)
    m = 24
    x0, y0, x1, y1 = xs.min() - m, ys.min() - m, xs.max() + 1 + m, ys.max() + 1 + m
    layers = [(n, a[y0:y1, x0:x1]) for n, a in layers]
    H, W = y1 - y0, x1 - x0
    by, seen_n = {}, {}
    for n, a in layers:                                             # same names twice: the upper one wins, or "name#k"
        k = seen_n.get(n, 0)
        seen_n[n] = k + 1
        by[f"{n}#{k}"] = a
        by[n] = a
    print(f"{fid}: crop {W}x{H} at ({x0},{y0}); layers", [n for n, _ in layers])

    empty = np.zeros((H, W, 4), np.float32)
    comp, fills = empty.copy(), empty.copy()
    lines = by[cfg["lines"]]
    for n, a in layers:
        comp = over(comp, a)
        if a is not lines:
            fills = over(fills, a)

    # the silhouette: what the drawing covers, holes filled, specks dropped
    mask = ndi.binary_fill_holes(comp[..., 3] > 0.5)
    lab, nl = ndi.label(mask)
    sizes = ndi.sum(mask, lab, range(1, nl + 1))
    mask = np.isin(lab, [i + 1 for i, s in enumerate(sizes) if s > 400])
    rows = np.nonzero(mask.any(1))[0]
    top, bottom = rows.min(), rows.max()
    metres = cfg["height"] / (bottom - top)                         # metres per drawing pixel
    feet = mask[bottom - int(0.06 * (bottom - top)): bottom + 1]
    cx = float(np.nonzero(feet.any(0))[0].mean())                   # between the feet
    print(f"  figure rows {top}-{bottom}, {metres * 1000:.3f} mm/px, centre x {cx:.1f}")

    # the outer ink line: the line pixels within its width of the edge
    inside = ndi.distance_transform_edt(mask)
    near = (lines[..., 3] > 0.5) & mask & (inside < 25)
    print("  line pixels by distance from the edge:", np.bincount(inside[near].astype(int), minlength=25)[:25].tolist())
    outer_w = cfg.get("outer_line", 9)
    inner_a = lines[..., 3] * smoothstep(outer_w, outer_w + 3, inside)
    holes = mask & (fills[..., 3] < 0.5) & (inside > outer_w + 3)
    print(f"  unpainted inside the outline: {holes.sum()} px ({100 * holes.sum() / mask.sum():.2f}%)")

    # front: the fills as painted on white paper (watercolour layers are see-through), carried on under the left-out
    # outer line and past the edge from the paint just inside it; the inner lines over them
    paper = np.ones(3, np.float32)
    painted = fills[..., :3] * fills[..., 3:4] + paper * (1 - fills[..., 3:4])
    solid = mask & (inside > outer_w + 1)
    base = nearest_fill(painted, solid)
    front = base * (1 - inner_a[..., None]) + lines[..., :3] * inner_a[..., None]

    # back: hair over the head, the outer robe across the back, no hands, no lines
    yy = np.arange(H)[:, None] * np.ones((1, W))
    frac = (yy - top) / (bottom - top)
    none = np.zeros((H, W), np.float32)
    hair, skin, outer, inner = (by[cfg[k]][..., 3] if k in cfg else none for k in ("hair", "skin", "outer", "inner"))
    head = (hair > 0.3) | ((skin > 0.3) & (frac < cfg["chin"])) | ((inner > 0.3) & (frac < 0.12))
    head = ndi.binary_fill_holes(ndi.binary_closing(head, iterations=6)) & mask
    head = ndi.binary_dilation(head, iterations=3) & mask & (frac < cfg["chin"] + 0.06)
    if cfg.get("puppet_only"):
        # a paper figure only: the card, the masks char_puppet.py cuts by, the scale and the joints
        Image.fromarray((head * 255).astype(np.uint8)).save(os.path.join(out, "head_mask.png"))
        Image.fromarray((np.clip(lines[..., 3], 0, 1) * 255).astype(np.uint8)).save(os.path.join(out, "lines_mask.png"))
        Image.fromarray((np.clip(skin, 0, 1) * 255).astype(np.uint8)).save(os.path.join(out, "skin_mask.png"))
        on_paper = comp[..., :3] * comp[..., 3:4] + paper * (1 - comp[..., 3:4])
        card_a = np.maximum(comp[..., 3], ndi.binary_erosion(mask, iterations=2).astype(np.float32))
        seen = card_a > 0.02
        card_rgba = np.concatenate([np.where(seen[..., None], np.where((card_a > comp[..., 3])[..., None], on_paper, comp[..., :3]),
                                             nearest_fill(comp[..., :3], seen)), card_a[..., None]], -1)
        Image.fromarray((np.clip(card_rgba, 0, 1) * 255).astype(np.uint8)).crop((0, 0, W, bottom + 1)).save(os.path.join(out, "card.png"))
        meta = dict(figure=fid, height=cfg["height"], metres_per_px=metres, crop=[int(x0), int(y0), int(W), int(H)],
                    top=int(top), bottom=int(bottom), cx=cx,
                    joints={k: (1 - cfg[k]) * cfg["height"] for k in ("chin", "hip", "knee")})
        json.dump(meta, open(os.path.join(out, "meta.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
        print("  → (paper only)", out)
        return
    hl = by[cfg["hair"]]
    hair_paint = hl[..., :3] * hl[..., 3:4] + paper * (1 - hl[..., 3:4])
    hair_solid = (hair > 0.85) & solid
    ring = (inner > 0.3) & (frac < 0.12)                            # the hair ring on the bun shows from behind too
    hair_src = np.where(hair_solid[..., None], hair_paint, nearest_fill(hair_paint, hair_solid))
    hair_fill = inpaint(hair_src, head & ~hair_solid & ~ring, 25)  # the face and ears grown over by the hair round them
    back = base.copy()
    back[head] = hair_fill[head]
    back[ring] = base[ring]
    # the outer robe across the back: down to its hem, read off each side and carried across the opening
    body = mask & ~head
    robe = (outer > 0.5) & body
    neck = top + cfg["chin"] * (bottom - top)
    # the hem runs from the lowest corner of the left panel to that of the right one, across the opening in front,
    # where the inner robe shows: on the back the outer robe covers it down to there
    xx = np.arange(W)[None, :] * np.ones((H, 1))
    corners = []
    for side in (xx < cx, xx >= cx):
        r = yy[robe & side].max()
        corners.append((xx[robe & side & (yy >= r - 6)].mean(), r))
    (xl, rl), (xr, rr) = sorted(corners)
    hem_all = np.interp(np.arange(W), [xl, xr], [rl, rr])
    under = body & (yy <= hem_all[None, :]) & (yy >= neck) & ~robe
    print(f"  back: head {head.sum()} px, outer robe carried over {under.sum()} px")
    Image.fromarray((head * 255).astype(np.uint8)).save(os.path.join(out, "head_mask.png"))   # char_puppet.py's head
    Image.fromarray((np.clip(lines[..., 3], 0, 1) * 255).astype(np.uint8)).save(os.path.join(out, "lines_mask.png"))   # its ink
    Image.fromarray((np.clip(skin, 0, 1) * 255).astype(np.uint8)).save(os.path.join(out, "skin_mask.png"))   # face and hands
    dbg = np.zeros((H, W, 3), np.uint8)
    dbg[mask] = 60
    dbg[robe] = (200, 200, 200)
    dbg[under] = (255, 80, 80)
    dbg[head] = (80, 80, 255)
    for c in range(W):
        r = int(hem_all[c])
        if 0 <= r < H:
            dbg[r, c] = (255, 255, 0)
    Image.fromarray(dbg).save(os.path.join(out, "debug_back.png"))
    # from the outer robe's own paint (the inner robe is painted over it where they overlap)
    ol = by[cfg["outer"]]
    robe_paint = ol[..., :3] * ol[..., 3:4] + paper * (1 - ol[..., 3:4])
    robe_solid = (outer > 0.5) & (inner < 0.2) & body & solid
    robe_fill = ndi.gaussian_filter(nearest_fill(robe_paint, robe_solid), (14, 14, 0))
    back[under] = robe_fill[under]
    hands = ndi.binary_dilation((skin > 0.3) & body, iterations=4) & body
    back = inpaint(back, hands, 9)
    back = nearest_fill(back, solid)                                 # bled past the edge as the front

    for name, img in (("front", front), ("back", back)):
        a = (mask * 255).astype(np.uint8)
        Image.fromarray(np.dstack([(np.clip(img, 0, 1) * 255).astype(np.uint8), a])).save(os.path.join(out, f"{name}.png"))
    # the card: the drawing as it is; under its transparent pixels the colour of the nearest painted one, so that the
    # texture's smaller mip levels (the zoomed-out view) don't average in black or white
    # Inside the silhouette it is opaque, painted on white paper as the drawing is (the watercolour layers are
    # see-through: on their own the floor would show through the robe)
    on_paper = comp[..., :3] * comp[..., 3:4] + paper * (1 - comp[..., 3:4])
    card_a = np.maximum(comp[..., 3], ndi.binary_erosion(mask, iterations=2).astype(np.float32))
    seen = card_a > 0.02
    card_rgba = np.concatenate([np.where(seen[..., None], np.where((card_a > comp[..., 3])[..., None], on_paper, comp[..., :3]),
                                         nearest_fill(comp[..., :3], seen)), card_a[..., None]], -1)
    card = Image.fromarray((np.clip(card_rgba, 0, 1) * 255).astype(np.uint8))
    card.crop((0, 0, W, bottom + 1)).save(os.path.join(out, "card.png"))
    hip_row = int(top + cfg["hip"] * (bottom - top))
    card.crop((0, 0, W, hip_row)).save(os.path.join(out, "card_sit.png"))

    # the volume, at 1/WORK resolution
    small = np.asarray(Image.fromarray((mask * 255).astype(np.uint8)).resize((W // WORK, H // WORK), Image.BOX)) > 127
    ms = metres * WORK
    h = inflate(small)
    h = ndi.gaussian_filter(h, 0.8) * small
    print(f"  inflated: {small.shape}, deepest {h.max() * ms:.3f} m half-depth")

    # the atlas of each depth: front | back, the figure scaled into each half the same way. The inner lines fade
    # where that depth's surface turns away from the front: projected straight on, a line there would be drawn out
    # into a band round the side (the cuffs into rings)
    f = min((ATLAS // 2) / W, ATLAS / H)
    fw, fh = int(round(W * f)), int(round(H * f))
    ox, oy = (ATLAS // 2 - fw) // 2, (ATLAS - fh) // 2
    h_full = np.asarray(Image.fromarray(h.astype(np.float32)).resize((W // WORK * WORK, H // WORK * WORK), Image.BILINEAR))
    h_full = np.pad(h_full, ((0, H - h_full.shape[0]), (0, W - h_full.shape[1])), mode="edge")
    gy, gx = np.gradient(h_full * WORK)                              # slope of the half-depth, both in drawing pixels
    for key, s in DEPTHS.items():
        facing = 1 / np.sqrt(1 + (s * s) * (gx * gx + gy * gy))
        a = inner_a * smoothstep(0.25, 0.5, facing)
        fr = base * (1 - a[..., None]) + lines[..., :3] * a[..., None]
        atlas = Image.new("RGB", (ATLAS, ATLAS), (128, 128, 128))
        for k, img in enumerate((fr, back)):
            im = Image.fromarray((np.clip(img, 0, 1) * 255).astype(np.uint8)).resize((fw, fh), Image.LANCZOS)
            atlas.paste(im, (k * ATLAS // 2 + ox, oy))
        atlas.save(os.path.join(out, f"atlas_{key}.png"))

    meshes = {}
    for key, s in DEPTHS.items():
        dm = int(np.ceil(s * h.max())) + 2
        dj = np.abs(np.arange(-dm, dm + 1, dtype=np.float32))
        vol = s * h[:, :, None] - dj[None, None, :]
        vol = np.pad(vol, 2, constant_values=-1.0)
        verts, faces, _, _ = marching_cubes(vol, level=0.0)
        r, c, j = verts[:, 0] - 2, verts[:, 1] - 2, verts[:, 2] - 2
        x = (c + 0.5 - cx / WORK) * ms
        y = (j - dm) * ms
        z = ((bottom + 1) / WORK - (r + 0.5)) * ms
        v = np.stack([x, y, z], 1).astype(np.float32)
        zmin = float(v[:, 2].min())
        v[:, 2] -= zmin
        np.savez_compressed(os.path.join(out, f"mesh_{key}.npz"), verts=v, faces=faces.astype(np.int32))
        # back to the drawing: column = cx - 0.5 + x / m, row = bottom + 0.5 - (z + zmin) / m
        meshes[key] = dict(depth=s, verts=len(v), faces=len(faces), zmin=zmin)
        print(f"  mesh {key}: {len(v)} verts, {len(faces)} tris, size {np.ptp(v, 0).round(3).tolist()} m")

    meta = dict(
        figure=fid, height=cfg["height"], metres_per_px=metres, crop=[int(x0), int(y0), int(W), int(H)],
        top=int(top), bottom=int(bottom), cx=cx, atlas=ATLAS, scale=f, offset=[ox, oy],
        joints={k: (1 - cfg[k]) * cfg["height"] for k in ("chin", "hip", "knee")}, meshes=meshes,
    )
    json.dump(meta, open(os.path.join(out, "meta.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print("  →", out)


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else "shusheng")
