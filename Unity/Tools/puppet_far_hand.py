"""The far arm of a paper figure made from its near arm (the user, 2026-12-01, of the seated worker eating, whose far hand,
cut from the drawing where the trousers hid half of it, came with a strip of the trousers on it: "手和衣服有粘连"; then
"手太细了 … 两只手臂，和没有遮挡那只一样粗 … 把那只在外面的手完整抠出来，作为第二个图层，放在身下，然后那只手可以弯").

For each look given (default: the workers), from the drawing's own pieces (the originals stay in git):
  hand_l     the near hand, cleaned: the skin and the line round it only (a strip of trousers beside it dropped)
  arm_r      the far upper arm: the near arm, cleaned (the vest's edge down its side dropped), mirrored about the line
             between the shoulders, shoulder to elbow, its end rounded; behind the body as the far arm was
  fore_r     its forearm, elbow to cuff, its top end rounded with a line round it (the joint's round edge when it bends)
  hand_r     the clean near hand, mirrored, at the far wrist
puppet.json gets the new pieces' boxes, pivots and orders (hand 6, upper arm 7, forearm 8: under the body's front, 10;
while eating the forearm and hand come over everything, the head too, so the hand may cover the mouth: order_front
46 and 45; the user: "也可以遮住嘴，小臂是在最上一层").
    python Unity/Tools/puppet_far_hand.py [look ...] [--preview out.png]
"""
import json
import os
import re
import sys
import uuid

import numpy as np
from PIL import Image

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'Assets', 'Resources', 'Characters')
argv = sys.argv[1:]
PREVIEW = None
if '--preview' in argv:
    i = argv.index('--preview')
    PREVIEW = argv[i + 1]
    del argv[i:i + 2]
LOOKS = argv or ['gongren', 'gongren_green', 'gongren_butcher']
LINE = np.array([38, 30, 30, 255])


def rgba(path):
    return np.array(Image.open(path).convert('RGBA')).astype(np.int32)


def skin_mask(a):
    r, g, b, al = a[..., 0], a[..., 1], a[..., 2], a[..., 3]
    return (al > 128) & (r > 165) & (g > 125) & (b > 95) & (r - b > 56) & (r - g < 70) & (r - g > 8)


def dark_mask(a):
    return (a[..., 3] > 128) & (a[..., :3].max(axis=2) < 110)


def grow(m, n):
    out = m.copy()
    for _ in range(n):
        g = out.copy()
        g[1:, :] |= out[:-1, :]
        g[:-1, :] |= out[1:, :]
        g[:, 1:] |= out[:, :-1]
        g[:, :-1] |= out[:, 1:]
        out = g
    return out


def clean(a, cuff_rows=True):
    """The skin, the line round it, and (an arm) its cuff: whatever else the cut took with it dropped."""
    skin = skin_mask(a)
    op = a[..., 3] > 0
    keep = skin | (dark_mask(a) & grow(skin, 9)) | (op & grow(skin, 2))
    if cuff_rows:
        rows = np.nonzero(skin.any(axis=1))[0]
        cuff_top = rows.max() + 1
        keep[cuff_top:] |= op[cuff_top:]
    out = a.copy()
    out[..., 3] = np.where(keep, out[..., 3], 0)
    return out


def do(look):
    d = os.path.join(ROOT, look)
    jp = os.path.join(d, 'puppet.json')
    J = json.load(open(jp, encoding='utf-8'))
    P = J['pieces']
    if 'fore_r' in P:
        print(look, 'already done')
        return None
    al, hl = rgba(os.path.join(d, 'arm_l.png')), rgba(os.path.join(d, 'hand_l.png'))
    (alx, aly, alw, alh), (hlx, hly, hlw, hlh) = P['arm_l']['box'], P['hand_l']['box']
    near_sh, near_wr = np.array(P['arm_l']['pivot'], float), np.array(P['hand_l']['pivot'], float)
    far_sh = np.array(P['arm_r']['pivot'], float)
    # the mirror: about the line halfway between the shoulders, and down to the far shoulder's height
    axis2 = near_sh[0] + far_sh[0]                    # x' = axis2 - x
    dy = far_sh[1] - near_sh[1]

    hand_clean = clean(hl, cuff_rows=False)
    arm = clean(al)[:, ::-1].copy()                   # the near arm, clean, mirrored
    hand = hand_clean[:, ::-1].copy()
    ax0, ay0 = axis2 - (alx + alw), aly + dy          # its box in the figure
    hx0, hy0 = axis2 - (hlx + hlw), hly + dy
    shoulder = np.array([axis2 - near_sh[0], near_sh[1] + dy])
    wrist = np.array([axis2 - near_wr[0], near_wr[1] + dy])

    # the elbow: halfway from the shoulder to the cuff, in the middle of the arm there
    skin = skin_mask(arm)
    cuff_top = np.nonzero(skin.any(axis=1))[0].max() + 1
    ey = int(round((shoulder[1] - ay0 + cuff_top) / 2))
    xs = np.nonzero(skin[ey])[0]
    darks = np.nonzero(dark_mask(arm)[ey])[0]
    lo = darks[darks < xs.min()]
    hi = darks[darks > xs.max()]
    x0 = lo.min() if len(lo) else xs.min()
    x1 = hi.max() if len(hi) else xs.max()
    ex = (x0 + x1) / 2
    r = (x1 - x0) / 2 + 1
    H, W = arm.shape[:2]
    yy, xx = np.mgrid[0:H, 0:W]
    dist2 = (xx - ex) ** 2 + (yy - ey) ** 2
    disk = dist2 <= r * r

    upper = arm.copy()
    upper[..., 3] = np.where((yy <= ey) | disk, upper[..., 3], 0)
    fore = arm.copy()
    fore[..., 3] = np.where((yy >= ey) | disk, fore[..., 3], 0)
    ring = disk & (dist2 >= (r - 5) ** 2) & (yy < ey) & (fore[..., 3] > 0)
    fore[ring] = LINE

    def save(a, name):
        Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA').save(os.path.join(d, name))

    save(hand_clean, 'hand_l.png')
    save(upper, 'arm_r.png')
    save(fore, 'fore_r.png')
    save(hand, 'hand_r.png')
    elbow = [float(ax0 + ex), float(ay0 + ey)]
    P['arm_r'] = {**P['arm_r'], 'box': [float(ax0), float(ay0), W, H], 'pivot': [float(shoulder[0]), float(shoulder[1])], 'order': 7}
    P['fore_r'] = {'box': [float(ax0), float(ay0), W, H], 'pivot': elbow, 'order': 8, 'order_front': 46}
    P['hand_r'] = {**P['hand_r'], 'box': [float(hx0), float(hy0), hlw, hlh], 'pivot': [float(wrist[0]), float(wrist[1])], 'order': 6,
                   'order_front': 45}   # (eating: the forearm and hand in front of the body, "前半截小臂部分在吃饭的时候可以在身前")
    for k in ('arm_r', 'hand_r'):
        P[k].pop('order_seated', None)
    J['pieces'] = P
    open(jp, 'w', encoding='utf-8').write(json.dumps(J, ensure_ascii=False, indent=1))
    meta = os.path.join(d, 'arm_r.png.meta')
    if os.path.exists(meta) and not os.path.exists(os.path.join(d, 'fore_r.png.meta')):
        txt = re.sub(r'guid: [0-9a-f]{32}', 'guid: ' + uuid.uuid4().hex, open(meta, encoding='utf-8').read(), count=1)
        open(os.path.join(d, 'fore_r.png.meta'), 'w', encoding='utf-8').write(txt)
    print(look, f'shoulder {shoulder.tolist()}, elbow {elbow}, joint r {r:.1f}, wrist {wrist.tolist()}')
    return hand_clean, upper, fore, hand


rows = []
for look in LOOKS:
    res = do(look)
    if res:
        rows.append(res)
if PREVIEW and rows:
    tiles = []
    for row in rows:
        for a in row:
            im = Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), 'RGBA')
            bg = Image.new('RGBA', im.size, (255, 0, 255, 255))
            bg.alpha_composite(im)
            sc = 2 if im.height < 120 else 1
            tiles.append(bg.convert('RGB').resize((im.width * sc, im.height * sc), Image.NEAREST))
    n = 4
    W = max(sum(t.width + 10 for t in tiles[i:i + n]) for i in range(0, len(tiles), n))
    Hs = [max(t.height for t in tiles[i:i + n]) for i in range(0, len(tiles), n)]
    sheet = Image.new('RGB', (W, sum(Hs) + 10 * len(Hs)), 'white')
    y = 0
    for i in range(0, len(tiles), n):
        x = 0
        for t in tiles[i:i + n]:
            sheet.paste(t, (x, y))
            x += t.width + 10
        y += Hs[i // n] + 10
    sheet.save(PREVIEW)
    print('preview', PREVIEW)
