"""《包子时间》三维预演 · 后期: the in-film text, comic symbols, title from dots, the review burn-ins, the sound
mix and the encode. System Python (numpy, PIL) + the imageio ffmpeg; reads frames/ from bt_blender.py, and its
times from bt_timeline / bt_anim / bt_camera, so a retimed beat moves its sound and its symbol with it.

    python bt_post.py audio                 mix.wav
    python bt_post.py stills 10.5,24.2,...  post_stills/  (clean and review side by side)
    python bt_post.py video                 展示视频/包子时间_三维预演.mp4 and _审片版.mp4
"""
import json
import math
import os
import subprocess
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import bt_timeline as TL   # noqa: E402
import bt_anim as A        # noqa: E402
import bt_camera as C      # noqa: E402

ROOT = os.path.abspath(os.path.join(HERE, '..', '..'))
RES = os.path.join(ROOT, 'Unity', 'Assets', 'Resources')
FFMPEG = (r'C:\Users\asus\AppData\Roaming\Python\Python313\site-packages\imageio_ffmpeg\binaries'
          r'\ffmpeg-win-x86_64-v7.1.exe')
FRAMES = os.path.join(HERE, 'frames')
OUT_DIR = os.path.join(ROOT, '展示视频')
W, H = 1920, 1080
FPS = TL.FPS
SR = 48000

F_EN = os.path.join(RES, 'Fonts', 'CaveatBrush-Regular.ttf')
F_ZH = os.path.join(RES, 'Fonts', 'BianHeBrush-Regular.ttf')
F_UI = r'C:\Windows\Fonts\msyh.ttc'
F_UIB = r'C:\Windows\Fonts\msyhbd.ttc'
F_SYM = r'C:\Windows\Fonts\seguisym.ttf'

INK = (58, 40, 34)
CREAM = (255, 246, 228)

_FONTS = {}


def font(path, size):
    k = (path, int(size))
    if k not in _FONTS:
        _FONTS[k] = ImageFont.truetype(path, int(size))
    return _FONTS[k]


def clamp(x, a=0.0, b=1.0):
    return a if x < a else b if x > b else x


def smooth(x):
    x = clamp(x)
    return x * x * (3 - 2 * x)


def smooth_np(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


def back_out(x, s=2.2):
    """0 → overshoot → 1."""
    x = clamp(x) - 1
    return 1 + x * x * ((s + 1) * x + s)


def env(t, t0, t1, fin=0.15, fout=0.2):
    """0 before t0, up over fin, held, down over fout to 0 at t1."""
    if t <= t0 or t >= t1:
        return 0.0
    return smooth((t - t0) / max(fin, 1e-6)) * smooth((t1 - t) / max(fout, 1e-6))


# ======================================================================== where things are on screen
_ANCH = None


def anchors():
    global _ANCH
    if _ANCH is None:
        with open(os.path.join(HERE, 'anchors.json'), encoding='utf-8') as fh:
            _ANCH = json.load(fh)
    return _ANCH


def anchor(f, name, margin=0.12):
    """(x px, y px, depth m) of a tracked point, or None when it is behind the camera or well off the frame."""
    a = anchors()[min(max(f, 0), len(anchors()) - 1)]
    u, v, d = a[name]
    if d <= 0.15 or not (-margin < u < 1 + margin and -margin < v < 1 + margin):
        return None
    return u * W, v * H, d


def focal_px(t):
    return C.cam(t)['lens'] / 36.0 * W


def world_px(t, size_m, depth, lo=36, hi=230):
    return clamp(size_m * focal_px(t) / max(depth, 0.2), lo, hi)


# ======================================================================== sprites
_SPR = {}


def glyph_sprite(ch, path, size=220, fill=INK, stroke=CREAM, sw=14):
    k = ('g', ch, path)
    if k in _SPR:
        return _SPR[k]
    f = font(path, size)
    l, t, r, b = f.getbbox(ch, stroke_width=sw)
    im = Image.new('RGBA', (r - l + 24, b - t + 24), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.text((12 - l, 12 - t), ch, font=f, fill=fill + (255,), stroke_width=sw, stroke_fill=stroke + (255,))
    _SPR[k] = im
    return im


def sweat_sprite():
    if 'sweat' in _SPR:
        return _SPR['sweat']
    S = 4
    w, h = 120 * S, 170 * S
    im = Image.new('RGBA', (w, h), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)

    def drop(cx, cy, r, tip):
        pts = []
        for i in range(64):
            a = math.pi * 2 * i / 64
            x, y = math.sin(a), -math.cos(a)                    # 0 at the top
            k = (1 + y) / 2                                     # 0 at the tip, 1 at the bottom
            rr = r * (0.18 + 0.82 * k ** 0.6)
            pts.append((cx + x * rr, cy + (y * r if y > 0 else y * tip)))
        return pts
    d.polygon(drop(w / 2, h * 0.66, 50 * S, 88 * S), fill=CREAM + (255,))
    d.polygon(drop(w / 2, h * 0.66, 43 * S, 79 * S), fill=(46, 58, 70, 255))
    d.polygon(drop(w / 2, h * 0.66, 37 * S, 72 * S), fill=(176, 220, 244, 255))
    d.ellipse((w / 2 - 20 * S, h * 0.62 - 10 * S, w / 2 - 6 * S, h * 0.62 + 12 * S), fill=(255, 255, 255, 230))
    im = im.resize((w // S, h // S), Image.LANCZOS)
    _SPR['sweat'] = im
    return im


def sparkle_sprite():
    if 'spark' in _SPR:
        return _SPR['spark']
    S = 4
    n = 160 * S
    im = Image.new('RGBA', (n, n), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    c = n / 2

    def star(R, r):
        pts = []
        for i in range(8):
            a = math.pi / 4 * i - math.pi / 2
            rad = R if i % 2 == 0 else r
            pts.append((c + rad * math.cos(a), c + rad * math.sin(a)))
        return pts
    glow = Image.new('RGBA', (n, n), (255, 244, 190, 0))       # same colour under the clear part: no dark rim
    ImageDraw.Draw(glow).ellipse((c - 34 * S, c - 34 * S, c + 34 * S, c + 34 * S), fill=(255, 244, 190, 150))
    glow = glow.filter(ImageFilter.GaussianBlur(14 * S))
    im.alpha_composite(glow)
    d.polygon(star(76 * S, 15 * S), fill=(255, 250, 225, 255))
    d.polygon(star(58 * S, 9 * S), fill=(255, 232, 140, 255))
    im = im.resize((n // S, n // S), Image.LANCZOS)
    _SPR['spark'] = im
    return im


def bubble_sprite():
    if 'bubble' in _SPR:
        return _SPR['bubble']
    im = Image.open(os.path.join(RES, 'UI', 'Kit', 'bubble.png')).convert('RGBA')
    a = np.asarray(im)[:, :, 3]
    ys, xs = np.nonzero(a[:, :im.width // 2] > 128)        # the tail is on the left (a leaf hangs on the right)
    yb = ys.max()
    tip = (float(xs[ys >= yb - 2].mean()), float(yb))       # the tail's tip
    _SPR['bubble'] = (im, tip)
    return _SPR['bubble']


def paste(layer, im, cx, cy, h_px, alpha=1.0, rot=0.0, keep_in=True):
    """Put a sprite centred at (cx, cy), h_px tall (kept inside the frame)."""
    if alpha <= 0.01 or h_px < 2:
        return
    s = h_px / im.height
    if keep_in:
        hw, hh = im.width * s / 2 + 10, h_px / 2 + 10
        cx, cy = clamp(cx, hw, W - hw), clamp(cy, hh, H - hh)
    sp = im.resize((max(1, int(im.width * s)), max(1, int(im.height * s))), Image.LANCZOS)
    if rot:
        sp = sp.rotate(rot, resample=Image.BICUBIC, expand=True)
    if alpha < 1:
        a = sp.getchannel('A').point(lambda v: int(v * alpha))
        sp.putalpha(a)
    layer.alpha_composite(sp, (int(cx - sp.width / 2), int(cy - sp.height / 2)))


# ======================================================================== the comic symbols (漫符)
SYMBOLS = [
    # (kind, t0, t1, anchor, size m, dx, dy)  dx, dy in symbol heights from the anchor
    ('?', 10.45, 11.30, 'chef_head', 0.28, 0.10, -0.80),        # 包子从他背上蹦到桌上，厨师僵住
    ('?', 46.55, 47.30, 'chef_head', 0.22, 0.45, -0.70, (0.15, 0.70)),     # 不是 (seen from above: by his hand)
    ('?', 48.15, 48.95, 'chef_head', 0.22, 0.45, -0.70, (0.17, 0.66)),     # 还不是
]
QMARKS = [(40.00, -0.55), (40.30, 0.0), (40.60, 0.55)]          # 头上一串问号 39.9-42.9
SPARKS = [(35.40, 't4'), (36.22, 't3')]                         # 擦得发亮
NOTES = [(51.25, 'bun_top', -1), (51.55, 'bun_top', 1), (51.85, 'bun_top', -1), (52.15, 'bun_top', 1),
         (52.30, 'chef_head', 1), (52.62, 'chef_head', -1), (52.95, 'chef_head', 1), (53.25, 'chef_head', -1)]


def draw_symbols(layer, f, t):
    for ev in SYMBOLS:
        kind, t0, t1, an, sm, dx, dy = ev[:7]
        if not (t0 <= t < t1):
            continue
        p = anchor(f, an)
        if p is None:
            if len(ev) < 8:
                continue
            h = 120.0                                       # his head is out of the picture: by the edge
            x, y = ev[7][0] * W - dx * h, ev[7][1] * H - dy * h
        else:
            x, y, d = p
            h = world_px(t, sm, d)
        pop = back_out((t - t0) / 0.18)
        a = env(t, t0, t1, 0.05, 0.15)
        wob = 6 * math.sin(2 * math.pi * 2.2 * (t - t0)) * (1 - smooth((t - t0) / 0.6))
        sx, sy = x + dx * h, y + dy * h
        if sy - h / 2 < 12:                                   # no room above the head: beside it
            sx, sy = x + (0.95 if x < W * 0.8 else -0.95) * h, max(sy, h / 2 + 12)
        paste(layer, glyph_sprite(kind, F_EN), sx, sy, h * pop, a, wob)
    # a string of question marks while he looks round
    if 39.9 <= t < 42.95:
        p = anchor(f, 'chef_head')
        if p:
            x, y, d = p
            h = world_px(t, 0.2, d, 30, 150)
            for t0, ox in QMARKS:
                if t < t0:
                    continue
                pop = back_out((t - t0) / 0.18)
                a = env(t, t0, 42.95, 0.05, 0.25)
                bob = 0.08 * h * math.sin(2 * math.pi * 1.6 * (t - t0) + ox * 3)
                paste(layer, glyph_sprite('?', F_EN), x + ox * h, y - (0.85 + 0.18 * abs(ox)) * h + bob, h * pop, a,
                      -14 * ox)
    # the sweat drop while he flails and flies (frozen with him)
    sw = A.chef_pose(t)['sweat']
    if sw > 0.02 and t < 39.4:
        p = anchor(f, 'chef_head')
        if p:
            x, y, d = p
            h = world_px(t, 0.16, d, 26, 150)
            paste(layer, sweat_sprite(), x + 0.75 * h, y - 0.15 * h, h * (0.6 + 0.4 * sw), sw)
    # sparkles on the tables
    for t0, an in SPARKS:
        if not (t0 <= t < t0 + 0.75):
            continue
        p = anchor(f, an)
        if p is None:
            continue
        x, y, d = p
        h = world_px(t, 0.22, d, 30, 180)
        for i, (ox, oy, k) in enumerate([(-0.9, -0.1, 1.0), (0.75, -0.45, 0.75), (0.15, 0.35, 0.6)]):
            u = (t - t0 - 0.08 * i) / 0.5
            if 0 < u < 1:
                s = math.sin(math.pi * u)
                paste(layer, sparkle_sprite(), x + ox * h, y + oy * h, h * k * s * 1.4, min(1, 1.6 * s), 40 * u)
    # notes while they laugh
    for t0, an, side in NOTES:
        u = (t - t0) / 1.05
        if not (0 <= u < 1):
            continue
        p = anchor(f, an) or anchor(f, 'bun_top') or anchor(f, 'chef_head')
        if p is None:
            continue
        x, y, d = p
        h = world_px(t, 0.14, d, 30, 120)
        x += side * (0.5 + 0.9 * u) * h + 0.25 * h * math.sin(2 * math.pi * 1.3 * u)
        y -= (0.6 + 2.2 * u) * h
        paste(layer, glyph_sprite('\u266a', F_SYM), x, y, h * back_out(u / 0.25), env(u, 0, 1, 0.1, 0.35),
              -12 * side)


# ======================================================================== dot trails on the whip pans
TRAILS = []        # (t0, t1, strength): none since the opening became a walk (the dashes and whip pans are gone)


def cam_flow(t):
    """The camera's velocity in its own frame: (right, up, forward) m/s."""
    c = C.cam(t)
    v = np.asarray(C.cam_vel(t))
    fw = np.asarray(c['aim']) - np.asarray(c['pos'])
    fw /= np.linalg.norm(fw) + 1e-9
    rt = np.cross(fw, [0, 0, 1.0])
    rt /= np.linalg.norm(rt) + 1e-9
    up = np.cross(rt, fw)
    return float(v @ rt), float(v @ up), float(v @ fw)


def draw_trails(layer, frame_rgb, t):
    """画面拖出一串色点残影: dabs of the picture smeared along the way it is flowing."""
    k = 0.0
    for t0, t1, g in TRAILS:
        k = max(k, g * env(t, t0, t1, 0.12, 0.2))
    if k <= 0.02:
        return
    vr, vu, vf = cam_flow(t)
    sp = math.sqrt(vr * vr + vu * vu + vf * vf)
    k *= clamp((sp - 2.0) / 6.0)
    if k <= 0.02:
        return
    fpx = focal_px(t)
    rng = np.random.default_rng(int(t * FPS) * 7 + 1)
    n = int(70 + 230 * k)
    xs = rng.uniform(0, W, n)
    ys = rng.uniform(0.04 * H, 0.96 * H, n)
    arr = np.asarray(frame_rgb)
    cols = arr[ys.astype(int).clip(0, H - 1), xs.astype(int).clip(0, W - 1)]
    Z = 2.6
    d = ImageDraw.Draw(layer)
    for x, y, c in zip(xs, ys, cols):
        fx = (-vr * fpx + (x - W / 2) * vf) / Z
        fy = (vu * fpx + (y - H / 2) * vf) / Z
        m = math.hypot(fx, fy) + 1e-6
        L = clamp(m * 0.08, 60, 340) * k * rng.uniform(0.6, 1.2)
        ux, uy = fx / m, fy / m
        rad = rng.uniform(7, 17)
        for j in range(7):
            u = j / 7
            cx, cy = x - ux * L * u, y - uy * L * u
            rr = rad * (1 - 0.6 * u)
            a = int(225 * k * (1 - u) ** 1.1)
            d.ellipse((cx - rr, cy - rr, cx + rr, cy + rr), fill=(int(c[0]), int(c[1]), int(c[2]), a))


# ======================================================================== the system prompts and the in-film text
PROMPTS = [('System: Time Paused', '（系统：时间暂停）', 24.0, 27.0),
           ('System: Time Resumed', '（时间继续）', 39.0, 41.0)]


def prompt_image(en, zh, flip):
    """The kit's speech bubble with the system's words; flip puts its tail on the right."""
    k = ('prompt', en, flip)
    if k in _SPR:
        return _SPR[k]
    bub, tip = bubble_sprite()
    s = 1.12
    im = bub.resize((int(bub.width * s), int(bub.height * s)), Image.LANCZOS)
    tip = (tip[0] * s, tip[1] * s)
    if flip:
        im = im.transpose(Image.FLIP_LEFT_RIGHT)
        tip = (im.width - tip[0], tip[1])
    d = ImageDraw.Draw(im)
    cx, w_max = im.width * (0.53 if flip else 0.47), im.width * 0.56
    for size in range(64, 30, -2):
        fe = font(F_EN, size)
        if fe.getlength(en) <= w_max:
            break
    fz = font(F_ZH, int(size * 0.62))
    d.text((cx, im.height * 0.40), en, font=fe, fill=(74, 52, 38, 255), anchor='mm')
    d.text((cx, im.height * 0.70), zh, font=fz, fill=(110, 78, 52, 255), anchor='mm')
    _SPR[k] = (im, tip)
    return _SPR[k]


def prompt_anchor(f, t0):
    """Where the bubble comes from: the bun's head, followed for 0.45 s and then left there like a window."""
    f_lock = min(f, int(round((t0 + 0.45) * FPS)))
    for g in range(f_lock, int(t0 * FPS) - 12, -1):
        p = anchor(g, 'bun_top', margin=0.02)
        if p is not None:
            return p[0], p[1]
    return W * 0.5, H * 0.45


def draw_prompts(layer, f, t):
    for en, zh, t0, t1 in PROMPTS:
        if not (t0 - 0.01 <= t < t1):
            continue
        bx, by = prompt_anchor(f, t0)
        flip = bx > W * 0.55
        im, tip = prompt_image(en, zh, flip)
        u = (t - t0) / 0.32
        s = 0.25 + 0.75 * back_out(u)
        a = env(t, t0, t1, 0.06, 0.35)
        sw, sh = max(1, int(im.width * s)), max(1, int(im.height * s))
        spr = im.resize((sw, sh), Image.LANCZOS)
        if a < 1:
            spr.putalpha(spr.getchannel('A').point(lambda v: int(v * a)))
        x0 = bx + (-12 if flip else 12) - tip[0] * s
        y0 = by - 26 - tip[1] * s
        x0 = clamp(x0, 20, W - sw - 20)
        y0 = clamp(y0, 20, H - sh - 180)
        layer.alpha_composite(spr, (int(x0), int(y0)))


def draw_opening_text(layer, t):
    a = env(t, 1.0, 4.0, 0.5, 0.5)
    if a <= 0:
        return
    d = ImageDraw.Draw(layer)
    fe, fz = font(F_EN, 58), font(F_ZH, 40)
    x, y = 96, H - 196
    col = (246, 236, 214, int(255 * a))
    sh = (20, 14, 10, int(150 * a))
    w_en = fe.getlength('Before Opening')
    for dx, dy, c in [(3, 3, sh), (0, 0, col)]:
        d.text((x + dx, y + dy), 'Before Opening', font=fe, fill=c, anchor='ls')
        d.text((x + w_en + 14 + dx, y + dy), '（开张前）', font=fz, fill=c, anchor='ls')


# ======================================================================== the title, gathered from rising dots
TITLE_T = (56.9, 58.55, 59.0)          # the first dots rise, the words fill in, the dots are gone


def title_mask():
    if 'title' in _SPR:
        return _SPR['title']
    im = Image.new('L', (W, H), 0)
    d = ImageDraw.Draw(im)
    f1, f1z = font(F_EN, 178), font(F_ZH, 138)
    f2, f2z = font(F_EN, 70), font(F_ZH, 56)
    l1a, l1b = 'BAO TIME', '包子时间'
    w1 = f1.getlength(l1a) + 46 + f1z.getlength(l1b)
    x = (W - w1) / 2
    y1 = 212
    d.text((x, y1), l1a, font=f1, fill=255, anchor='ls')
    d.text((x + f1.getlength(l1a) + 46, y1), l1b, font=f1z, fill=255, anchor='ls')
    l2a, l2b = 'Along the Bian River', '汴河两岸'
    w2 = f2.getlength(l2a) + 28 + f2z.getlength(l2b)
    x = (W - w2) / 2
    y2 = 308
    d.text((x, y2), l2a, font=f2, fill=255, anchor='ls')
    d.text((x + f2.getlength(l2a) + 28, y2), l2b, font=f2z, fill=255, anchor='ls')
    _SPR['title'] = im
    return im


_DOTS = None


def title_dots(frame_at_start):
    global _DOTS
    if _DOTS is not None:
        return _DOTS
    m = np.asarray(title_mask())
    ys, xs = np.nonzero(m > 140)
    rng = np.random.default_rng(5)
    n = 2600
    i = rng.choice(len(xs), n, replace=False)
    tx, ty = xs[i].astype(float), ys[i].astype(float)
    # from the edges of the picture and its lower half, where the shop dissolves
    side = rng.uniform(0, 1, n)
    sx = np.where(side < 0.35, rng.uniform(0, 0.18, n), np.where(side < 0.7, rng.uniform(0.82, 1.0, n),
                                                                 rng.uniform(0.1, 0.9, n))) * W
    sy = np.where(side < 0.7, rng.uniform(0.35, 1.0, n), rng.uniform(0.82, 1.02, n)) * H
    arr = np.asarray(frame_at_start)
    col = arr[sy.astype(int).clip(0, H - 1), sx.astype(int).clip(0, W - 1)].astype(float)
    t0 = TITLE_T[0] + rng.uniform(0, 0.75, n)
    dur = rng.uniform(1.0, 1.45, n)
    ph = rng.uniform(0, 2 * math.pi, n)
    r0 = rng.uniform(4.5, 8.5, n)
    _DOTS = dict(tx=tx, ty=ty, sx=sx, sy=sy, col=col, t0=t0, dur=dur, ph=ph, r0=r0)
    return _DOTS


def draw_title(layer, t, frame_rgb):
    if t < TITLE_T[0]:
        return
    D = _DOTS if _DOTS is not None else title_dots(frame_rgb)
    u = np.clip((t - D['t0']) / D['dur'], 0, 1)
    live = (t >= D['t0'])
    e = 1 - (1 - u) ** 3
    x = D['sx'] + (D['tx'] - D['sx']) * e + 46 * np.sin(2 * math.pi * 0.9 * u + D['ph']) * (1 - u)
    y = D['sy'] + (D['ty'] - D['sy']) * e - 70 * np.sin(math.pi * u)
    k = np.clip((u - 0.55) / 0.45, 0, 1)[:, None]
    col = D['col'] * (1 - k) + np.array(INK, float) * k
    r = D['r0'] * (1 - u) + 3.1 * u
    fade = 1 - smooth((t - TITLE_T[1] - 0.25) / 0.45)
    a = np.clip(u / 0.08, 0, 1) * 0.9 * fade
    d = ImageDraw.Draw(layer)
    for j in np.nonzero(live & (a > 0.02))[0]:
        c = col[j]
        d.ellipse((x[j] - r[j], y[j] - r[j], x[j] + r[j], y[j] + r[j]),
                  fill=(int(c[0]), int(c[1]), int(c[2]), int(255 * a[j])))
    # the words fill in under the dots
    s = smooth((t - TITLE_T[1]) / 0.45)
    if s > 0:
        m = title_mask().point(lambda v: int(v * s))
        ink = Image.new('RGBA', (W, H), INK + (0,))
        ink.putalpha(m)
        layer.alpha_composite(ink)


# ======================================================================== the review burn-ins (审片版)
MAP = dict(x0=-0.6, x1=17.4, y0=-0.8, y1=12.2, s=22.0, px=W - 18 - 396, py=18)
MAP_W = int((MAP['x1'] - MAP['x0']) * MAP['s'])
MAP_H = int((MAP['y1'] - MAP['y0']) * MAP['s'])

BOXES = [   # (x0, x1, y0, y1, fill) the shop's plan
    (0.0, 6.65, 0.0, 6.2, (78, 70, 62)), (6.65, 8.8, 5.02, 6.2, (78, 70, 62)), (8.8, 16.9, 4.89, 11.7, (84, 74, 60)),
    (0.09, 1.04, 1.23, 6.07, (128, 128, 124)), (3.4, 6.2, 2.75, 4.15, (176, 128, 72)),
    (1.72, 3.18, 5.70, 6.19, (150, 110, 66)), (4.38, 5.87, 5.71, 6.19, (150, 110, 66)),
    (6.05, 6.69, 5.65, 6.19, (150, 110, 66)), (3.3, 4.25, 5.66, 6.18, (120, 140, 150)),
    (3.22, 5.88, 0.17, 0.69, (150, 110, 66)), (5.89, 6.61, 0.89, 1.61, (150, 110, 66)),
    (0.13, 0.97, 0.13, 0.97, (110, 128, 140)), (1.06, 1.64, 0.28, 1.08, (130, 96, 60)),
    (12.37, 15.13, 11.03, 11.49, (150, 110, 66)),
]
TABLES = {1: (11.95, 6.7), 2: (11.08, 9.3), 3: (14.19, 9.5), 4: (14.46, 6.95)}


def m2p(x, y):
    return MAP['px'] + (x - MAP['x0']) * MAP['s'], MAP['py'] + (MAP['y1'] - y) * MAP['s']


_STATIC = {}


def review_static():
    if 'rev' in _STATIC:
        return _STATIC['rev']
    lay = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    # the minimap's panel and the plan
    d.rounded_rectangle((MAP['px'] - 10, MAP['py'] - 8, MAP['px'] + MAP_W + 10, MAP['py'] + MAP_H + 30), 14,
                        fill=(16, 16, 18, 165))
    for x0, x1, y0, y1, c in BOXES:
        a, b = m2p(x0, y1)
        e, g = m2p(x1, y0)
        d.rectangle((a, b, e, g), fill=c + (235,))
    for k, (cx, cy) in TABLES.items():
        a, b = m2p(cx - 0.5, cy + 0.5)
        e, g = m2p(cx + 0.5, cy - 0.5)
        d.rectangle((a, b, e, g), fill=(186, 136, 78, 255))
        d.text(((a + e) / 2, (b + g) / 2), str(k), font=font(F_UIB, 15), fill=(40, 30, 20, 255), anchor='mm')
        for ox, oy in [(0.78, 0), (-0.78, 0), (0, 0.78), (0, -0.78)]:
            a, b = m2p(cx + ox - 0.17, cy + oy + 0.17)
            e, g = m2p(cx + ox + 0.17, cy + oy - 0.17)
            d.rectangle((a, b, e, g), fill=(150, 110, 66, 255))
    for y in (2.15, 3.05, 3.95, 4.85, 5.7):                 # the woks
        a, b = m2p(0.55 - 0.27, y + 0.27)
        e, g = m2p(0.55 + 0.27, y - 0.27)
        d.ellipse((a, b, e, g), outline=(40, 40, 40, 255), width=2)
    for (x, y), c in [(A.SACK, (236, 230, 214)), (A.RACK, (150, 110, 66)), (A.INCENSE, (230, 120, 60))]:
        a, b = m2p(x - 0.2, y + 0.2)
        e, g = m2p(x + 0.2, y - 0.2)
        d.ellipse((a, b, e, g), fill=c + (255,))
    d.line([m2p(6.95, 5.1), m2p(8.65, 5.1)], fill=(80, 140, 220, 255), width=5)       # 门帘
    d.line([m2p(8.9, 5.1), m2p(8.9, 6.2)], fill=(80, 140, 220, 255), width=4)
    fl = font(F_UI, 15)
    for txt, (x, y) in [('厨房', (3.3, 1.6)), ('大堂', (12.8, 8.1)), ('门', (7.8, 4.45)), ('街', (12.5, 2.2))]:
        d.text(m2p(x, y), txt, font=fl, fill=(235, 225, 205, 230), anchor='mm')
    d.text((MAP['px'], MAP['py'] + MAP_H + 4), '俯视图 · 黄色=镜头视野  红=厨师  白=包子', font=font(F_UI, 15),
           fill=(220, 220, 220, 230))
    # the pacing bar
    bx0, bx1, by0 = 70, W - 70, H - 132
    d.rounded_rectangle((bx0 - 20, by0 - 34, bx1 + 20, H - 10), 14, fill=(16, 16, 18, 170))
    _STATIC['rev'] = lay
    _STATIC['bar'] = (bx0, bx1, by0)
    return lay


def tx_(t):
    bx0, bx1, _ = _STATIC['bar']
    return bx0 + (bx1 - bx0) * t / TL.DUR


SPEED_COL = {'正常': (110, 110, 116), '定格': (70, 120, 210), '慢放': (220, 120, 70)}
SPEED_TXT = {'正常': (215, 215, 220), '定格': (150, 190, 255), '慢放': (255, 176, 120)}
BEATS = [(TL.T1_LAND, '啵'), (TL.T2_LAND, '啵'), (TL.T3_LAND, '啵'), (TL.T4_LAND, '啵'), (TL.BURST, '噗'),
         (TL.PRESS1, '叮'), (TL.PRESS2, '叮'), (TL.FALL, '咚'), (TL.GONG, '锵')]


def draw_review(layer, f, t):
    layer.alpha_composite(review_static())
    d = ImageDraw.Draw(layer)
    bx0, bx1, by0 = _STATIC['bar']
    fs, fm, fb = font(F_UI, 17), font(F_UI, 20), font(F_UIB, 20)
    # beats
    for bt, lab in BEATS:
        x = tx_(bt)
        d.line([(x, by0 - 8), (x, by0 - 1)], fill=(255, 210, 120, 255), width=2)
        d.text((x, by0 - 10), lab, font=fs, fill=(255, 214, 140, 255), anchor='ms')
    # movements
    for name, a, b in TL.MOVEMENTS:
        on = a <= t < b or (b == TL.DUR and t >= a)
        d.rounded_rectangle((tx_(a) + 2, by0, tx_(b) - 2, by0 + 32), 6,
                            fill=(214, 168, 92, 255) if on else (60, 60, 64, 255))
        d.text(((tx_(a) + tx_(b)) / 2, by0 + 16), name, font=fb if on else fm,
               fill=(30, 22, 14, 255) if on else (220, 220, 220, 255), anchor='mm')
    # shots
    y = by0 + 38
    for s in TL.SHOTS:
        on = s[1] <= t < s[2] or (s[0] == 12 and t >= s[1])
        d.rectangle((tx_(s[1]) + 1, y, tx_(s[2]) - 1, y + 22), fill=(236, 220, 186, 255) if on else (44, 44, 48, 255))
        d.text(((tx_(s[1]) + tx_(s[2])) / 2, y + 11), str(s[0]), font=fs,
               fill=(20, 20, 20, 255) if on else (200, 200, 200, 255), anchor='mm')
    # how fast time runs
    y = by0 + 66
    for lab, a, b in TL.SPEEDS:
        key = lab[:2]
        on = a <= t < b or (b == TL.DUR and t >= a)
        c = SPEED_COL.get(key, (110, 110, 116))
        d.rectangle((tx_(a) + 1, y, tx_(b) - 1, y + 22), fill=c + (255 if on else 120,))
        w_box = tx_(b) - tx_(a)
        txt = lab if w_box > 110 else lab.split()[-1]
        d.text(((tx_(a) + tx_(b)) / 2, y + 11), txt, font=fs, fill=(250, 250, 250, 255), anchor='mm')
    # the playhead
    x = tx_(t)
    d.line([(x, by0 - 26), (x, y + 26)], fill=(255, 70, 60, 255), width=3)
    # the shot card, top left
    s = TL.shot_at(t)
    mv = TL.movement_at(t)
    c = C.cam(t)
    sp = TL.speed_label(t)
    lines = [('镜头 %d / 12   %s–%s   · %s' % (s[0], _mmss(s[1]), _mmss(s[2]), mv[0]), font(F_UIB, 30), (255, 255, 255)),
             ('机位：' + s[3], font(F_UI, 25), (255, 226, 160)),
             ('画面：' + s[4], font(F_UI, 23), (224, 224, 224)),
             ('%d:%05.2f  ·  第 %d 帧  ·  焦距 %d mm  ·  时间 %s' % (int(t // 60), t % 60, f, round(c['lens']), sp),
              font(F_UI, 22), SPEED_TXT.get(sp[:2], (215, 215, 220)))]
    wmax = max(ft.getlength(txt) for txt, ft, _ in lines)
    d.rounded_rectangle((18, 18, 18 + wmax + 36, 18 + 26 + 40 * len(lines)), 14, fill=(16, 16, 18, 165))
    yy = 32
    for txt, ft, col in lines:
        d.text((36, yy), txt, font=ft, fill=col + (255,))
        yy += 40
    # the minimap: the camera's last two seconds, its view, the two characters
    pts = [m2p(*C.cam(max(0, t - k * 0.1))['pos'][:2]) for k in range(20, -1, -1)]
    d.line(pts, fill=(255, 220, 90, 150), width=2)
    pos, aim, lens = np.asarray(c['pos']), np.asarray(c['aim']), c['lens']
    yaw = math.atan2(aim[1] - pos[1], aim[0] - pos[0])
    hf = math.atan(18.0 / lens)
    L = 2.2
    tri = [m2p(pos[0], pos[1]), m2p(pos[0] + L * math.cos(yaw + hf), pos[1] + L * math.sin(yaw + hf)),
           m2p(pos[0] + L * math.cos(yaw - hf), pos[1] + L * math.sin(yaw - hf))]
    inside = MAP['x0'] < pos[0] < MAP['x1'] and MAP['y0'] < pos[1] < MAP['y1']
    if inside:
        d.polygon(tri, fill=(255, 220, 90, 90), outline=(255, 220, 90, 230))
        cx, cy = tri[0]
        d.ellipse((cx - 5, cy - 5, cx + 5, cy + 5), fill=(255, 220, 90, 255))
    else:
        cx = clamp(m2p(*pos[:2])[0], MAP['px'] + 8, MAP['px'] + MAP_W - 8)
        cy = clamp(m2p(*pos[:2])[1], MAP['py'] + 8, MAP['py'] + MAP_H - 8)
        d.ellipse((cx - 7, cy - 7, cx + 7, cy + 7), fill=(255, 220, 90, 255))
        d.text((cx - 10, cy), '镜头 ↘ %.0fm 高' % pos[2], font=fs, fill=(255, 220, 90, 255), anchor='rm')
    p = A.chef_pose(t)
    cx, cy = m2p(p['x'], p['y'])
    d.ellipse((cx - 7, cy - 7, cx + 7, cy + 7), fill=(212, 80, 58, 255), outline=(255, 255, 255, 255))
    yw = math.radians(p['yaw'])
    d.line([(cx, cy), (cx + 13 * math.cos(yw), cy - 13 * math.sin(yw))], fill=(255, 255, 255, 255), width=2)
    b = A.bun_state(t)
    if b['visible']:
        bx, by = m2p(b['pos'][0], b['pos'][1])
        d.ellipse((bx - 5, by - 5, bx + 5, by + 5), fill=(250, 240, 222, 255), outline=(120, 170, 70, 255), width=2)


def _mmss(t):
    return '%d:%02d' % (int(t // 60), int(round(t % 60)))


# ======================================================================== one frame
def frame_path(f):
    return os.path.join(FRAMES, 'f%04d.png' % f)


def compose(f, base=None):
    """(clean, review) RGB images of frame f."""
    t = f / FPS
    img = base if base is not None else Image.open(frame_path(f)).convert('RGB')
    lay = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    draw_trails(lay, img, t)
    draw_symbols(lay, f, t)
    draw_opening_text(lay, t)
    draw_prompts(lay, f, t)
    if t >= TITLE_T[0]:
        if _DOTS is None:
            title_dots(img)
        draw_title(lay, t, img)
    clean = img.convert('RGBA')
    clean.alpha_composite(lay)
    rev = clean.copy()
    rl = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    draw_review(rl, f, t)
    rev.alpha_composite(rl)
    return clean.convert('RGB'), rev.convert('RGB')


# ======================================================================== sound
def load_audio(path):
    r = subprocess.run([FFMPEG, '-v', 'error', '-i', path, '-f', 'f32le', '-ac', '2', '-ar', str(SR), '-'],
                       capture_output=True, check=True)
    return np.frombuffer(r.stdout, np.float32).reshape(-1, 2).astype(np.float64)


_CLIPS = {}


def clip(name):
    if name not in _CLIPS:
        sub = 'Music' if name in ('kitchen', 'theme', 'haggle') else 'Sfx'
        ext = '.ogg' if sub == 'Music' else '.wav'
        _CLIPS[name] = load_audio(os.path.join(RES, 'Audio', sub, name + ext))
    return _CLIPS[name]


def resample(x, rate):
    if abs(rate - 1) < 1e-4:
        return x
    n = int(len(x) / rate)
    src = np.arange(n) * rate
    i = np.minimum(src.astype(int), len(x) - 2)
    fr = (src - i)[:, None]
    return x[i] * (1 - fr) + x[i + 1] * fr


def mono(x):
    return np.stack([x, x], 1) if x.ndim == 1 else x


class Bus:
    def __init__(self, dur=TL.DUR + 0.5):
        self.buf = np.zeros((int(dur * SR), 2))

    def add(self, x, t, gain=1.0, pan=0.0, rate=1.0):
        x = mono(x)
        if rate != 1.0:
            x = resample(x, rate)
        i0 = int(round(t * SR))
        if i0 < 0:
            x, i0 = x[-i0:], 0
        n = min(len(x), len(self.buf) - i0)
        if n <= 0:
            return
        a = math.cos((pan + 1) * math.pi / 4) * math.sqrt(2)
        b = math.sin((pan + 1) * math.pi / 4) * math.sqrt(2)
        self.buf[i0:i0 + n, 0] += x[:n, 0] * gain * a
        self.buf[i0:i0 + n, 1] += x[:n, 1] * gain * b


RNG = np.random.default_rng(11)


def tvec(dur):
    return np.arange(int(dur * SR)) / SR


def band_noise(dur, lo, hi, seed=None):
    rng = np.random.default_rng(seed) if seed is not None else RNG
    n = int(dur * SR)
    X = np.fft.rfft(rng.standard_normal(n))
    fr = np.fft.rfftfreq(n, 1 / SR)
    m = (1 / (1 + (lo / np.maximum(fr, 1)) ** 4)) * (1 / (1 + (fr / hi) ** 4))
    y = np.fft.irfft(X * m, n)
    return y / (np.abs(y).max() + 1e-9)


def lowpass(x, hi):
    x = mono(x)
    n = len(x)
    X = np.fft.rfft(x, axis=0)
    fr = np.fft.rfftfreq(n, 1 / SR)
    m = 1 / (1 + (fr / hi) ** 4)
    return np.fft.irfft(X * m[:, None], n, axis=0)


def adsr(n, a, r, shape=2.0):
    t = np.arange(n) / SR
    e = np.minimum(1, t / max(a, 1e-4)) * np.exp(-np.maximum(0, t - a) / max(r, 1e-4) * shape)
    return e


def beep(pitch, dur=0.05, rise=False, vol=1.0):
    """Voice.cs: 50 ms, 900→780 Hz × pitch, 0.7 sin + 0.3 square."""
    t = tvec(dur)
    f0, f1 = (780, 1010) if rise else (900, 780)
    f = (f0 + (f1 - f0) * t / dur) * pitch
    ph = 2 * np.pi * np.cumsum(f) / SR
    s = np.sin(ph)
    y = 0.7 * s + 0.3 * np.sign(s)
    k = int(0.004 * SR)
    e = np.ones_like(t)
    e[:k] = np.linspace(0, 1, k)
    e[-k:] = np.linspace(1, 0, k)
    return y * e * 0.22 * vol


def beeps(bus, t, pitch, pattern, vol=1.0, pan=0.0):
    """pattern: list of (offset s, dur s, pitch mult, rise)."""
    for off, dur, pm, rise in pattern:
        bus.add(beep(pitch * pm, dur, rise, vol), t + off, pan=pan)


def giggle(n, step=0.075, seed=0):
    r = np.random.default_rng(seed)
    return [(i * step + r.uniform(-0.008, 0.008), 0.045, 1.0 + 0.12 * math.sin(i * 1.9) + r.uniform(-0.04, 0.04),
             False) for i in range(n)]


def squeak(seed):
    """擦桌的吱吱: a short rubbed chirp."""
    r = np.random.default_rng(seed)
    dur = r.uniform(0.07, 0.11)
    t = tvec(dur)
    f = r.uniform(1700, 2300) + 600 * np.sin(np.pi * t / dur) + 90 * np.sin(2 * np.pi * 38 * t)
    ph = 2 * np.pi * np.cumsum(f) / SR
    y = 0.5 * np.sin(ph) + 0.25 * np.sin(2 * ph) + 0.15 * band_noise(dur, 1500, 5000, int(r.integers(1e6)))
    return y * np.sin(np.pi * t / dur) ** 1.5 * 0.16


def click(seed, f=2300):
    """锅盖的哒: a lid knocking on the pot."""
    r = np.random.default_rng(seed)
    dur = 0.06
    t = tvec(dur)
    ff = f * r.uniform(0.85, 1.15)
    y = np.sin(2 * np.pi * ff * t) * np.exp(-t / 0.012) + 0.6 * np.sin(2 * np.pi * ff * 1.47 * t) * np.exp(-t / 0.008)
    y += 0.5 * band_noise(dur, 1500, 8000, int(r.integers(1e6))) * np.exp(-t / 0.004)
    return y * 0.22


def drip(seed):
    """拧抹布的滴水声: one drop into the sink, a short falling plink."""
    r = np.random.default_rng(seed)
    dur = 0.12
    t = tvec(dur)
    f0 = r.uniform(1100, 1500)
    f = f0 * (1 - 0.45 * t / dur)
    y = np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t / 0.03)
    y += 0.3 * band_noise(dur, 2000, 7000, int(r.integers(1e6))) * np.exp(-t / 0.006)
    return y * 0.2


def puff():
    """面粉的噗."""
    dur = 0.7
    t = tvec(dur)
    y = band_noise(dur, 80, 1400, 3) * adsr(len(t), 0.012, 0.22)
    y += 0.8 * np.sin(2 * np.pi * (95 - 40 * t / dur) * t) * np.exp(-t / 0.09)
    return y * 0.55


def whoosh(dur, lo=300, hi=3000, rev=False, seed=1, vol=0.3):
    """嗖 (rev: it swells then stops) / 呼 / the camera's swish."""
    t = tvec(dur)
    a = band_noise(dur, lo, hi * 0.45, seed)
    b = band_noise(dur, lo * 2.2, hi, seed + 7)
    u = t / dur
    k = u if rev else 1 - u
    y = a * (1 - k) + b * k
    e = (u ** 2.2) * (1 - smooth_np((u - 0.92) / 0.08)) if rev else np.sin(np.pi * np.minimum(1, u * 1.25)) ** 2 * (1 - u) ** 0.6
    return y * e * vol


def twinkle(seed=0):
    r = np.random.default_rng(seed)
    dur = 0.7
    t = tvec(dur)
    y = np.zeros_like(t)
    for i, f in enumerate([2640, 3300, 3960, 4950]):
        d = i * 0.055 + r.uniform(0, 0.01)
        tt = np.maximum(0, t - d)
        y += np.sin(2 * np.pi * f * tt) * np.exp(-tt / 0.12) * (t >= d)
    return y * 0.06


def whirr(dur):
    t = tvec(dur)
    y = band_noise(dur, 400, 1600, 21) * (0.6 + 0.4 * np.sin(2 * np.pi * 14 * t))
    return y * np.sin(np.pi * t / dur) ** 0.7 * 0.14


def drone(dur):
    t = tvec(dur)
    y = (0.5 * np.sin(2 * np.pi * 55 * t) + 0.35 * np.sin(2 * np.pi * 82.6 * t + 0.4)
         + 0.25 * np.sin(2 * np.pi * 110.3 * t) + 0.12 * np.sin(2 * np.pi * 164.8 * t))
    y *= 0.75 + 0.25 * np.sin(2 * np.pi * 0.23 * t)
    y += 0.25 * band_noise(dur, 60, 400, 31)
    e = np.minimum(1, t / 0.5) * np.minimum(1, (dur - t) / 0.25)
    return y * e * 0.06


def reverb(x, sec=1.4, wet=0.35, seed=4):
    x = mono(x)
    n = int(sec * SR)
    r = np.random.default_rng(seed)
    t = np.arange(n) / SR
    ir = r.standard_normal((n, 2)) * np.exp(-t / (sec / 5.5))[:, None]
    ir[0] = 0
    ir /= np.sqrt((ir ** 2).sum(0))
    m = len(x) + n
    y = np.fft.irfft(np.fft.rfft(np.vstack([x, np.zeros((n, 2))]), axis=0) * np.fft.rfft(np.vstack(
        [ir, np.zeros((len(x), 2))]), axis=0), m, axis=0)
    out = np.vstack([x, np.zeros((n, 2))])
    return out * (1 - wet) + y * wet * 1.6


def music_track(name, starts):
    """Play a music clip by a list of (t_film, t_music, rate, gain) keys: piecewise, linear in between."""
    src = clip(name)
    L = len(src) / SR
    n = int((TL.DUR + 0.5) * SR)
    tt = np.arange(n) / SR
    ks = np.array([k[0] for k in starts])
    rate = np.interp(tt, ks, [k[2] for k in starts])
    gain = np.interp(tt, ks, [k[3] for k in starts])
    # position: integrate the rate from each key's own start point
    pos = np.zeros(n)
    for j, (t0, m0, r0, g0) in enumerate(starts):
        t1 = starts[j + 1][0] if j + 1 < len(starts) else TL.DUR + 1
        i0, i1 = int(t0 * SR), min(n, int(t1 * SR))
        if i1 <= i0:
            continue
        seg = np.cumsum(rate[i0:i1]) / SR
        pos[i0:i1] = m0 + seg - seg[0] if m0 is not None else pos[i0 - 1] + seg - seg[0] + rate[i0] / SR
    pos = np.mod(pos, L)
    i = (pos * SR).astype(int).clip(0, len(src) - 2)
    fr = (pos * SR - i)[:, None]
    y = src[i] * (1 - fr) + src[i + 1] * fr
    return y * gain[:, None]


def build_audio():
    world = Bus()       # the world's sound: muted while time is frozen
    bun = Bus()         # the bun, the system, the drone: heard in the freeze too
    MS = TL.MUSIC_START

    # ---------------------------------------------------------- music
    # kitchen: in at shot 2; 越来越急 16-24 (faster and a little higher); cut at 叮
    k_pos16 = 16.0 - MS
    acc = 16.0 + 8.0 * 1.11        # (rate 1 → 1.22 averages 1.11)
    keys = [(0.0, 0.0, 1.0, 0.0), (MS - 0.01, 0.0, 1.0, 0.0), (MS, 0.0, 1.0, 0.62), (16.0, None, 1.0, 0.62),
            (24.0, None, 1.22, 0.78), (24.02, None, 1.22, 0.0)]
    kitchen_a = music_track('kitchen', keys)
    stop_at = k_pos16 + 8.0 * 1.11
    del acc
    # back where it stopped at 39.0, gone after 咚 (然后一静), creeping back from 43, slowed in the slow motion,
    # full at the door, out under the gong
    keys2 = [(0.0, stop_at, 1.0, 0.0), (38.99, stop_at, 1.0, 0.0), (39.0, stop_at, 1.0, 0.75), (39.5, None, 1.0, 0.75),
             (39.85, None, 1.0, 0.0), (43.0, None, 1.0, 0.0), (46.0, None, 1.0, 0.2), (50.3, None, 1.0, 0.34),
             (50.5, None, 0.72, 0.22), (51.95, None, 0.72, 0.22), (52.4, None, 1.0, 0.42), (53.0, None, 1.0, 0.5),
             (55.4, None, 1.0, 0.82), (55.75, None, 1.0, 0.0)]
    kitchen_b = music_track('kitchen', keys2)
    mask = np.zeros(len(kitchen_b))
    mask[int(38.99 * SR):] = 1
    world.buf[:len(kitchen_a)] += kitchen_a[:len(world.buf)]
    bun.buf[:len(kitchen_b)] += (kitchen_b * mask[:, None])[:len(bun.buf)]
    # the street: 早市人声渐起 (heard from outside, muffled), then the market theme full when the door opens
    street = lowpass(clip('theme')[int(9.0 * SR):int(15.5 * SR)], 900)
    e = np.interp(tvec(6.5), [0, 1.0, 4.4, 5.2, 6.5], [0.0, 0.18, 0.5, 0.28, 0.0])
    world.add(street * e[:, None], 0.0, 0.9)
    theme = clip('theme')[:int(5.0 * SR)]
    e = np.interp(tvec(5.0), [0, 0.04, 3.1, 4.3, 5.0], [0.0, 1.0, 1.0, 0.0, 0.0])
    bun.add(theme * e[:, None], TL.GONG - 0.02, 0.95)

    # ---------------------------------------------------------- shot 1-2
    bun.add(reverb(clip('chime'), 1.6, 0.3), 4.50, 0.9, pan=0.1)                   # 一声风铃 at the 门帘
    world.add(whoosh(0.55, 400, 3500, seed=2, vol=0.22), 4.30)
    for i, tt in enumerate([4.98, 5.24, 5.41, 5.63, 5.80]):                         # 拧抹布的滴水声
        world.add(drip(i), tt, 0.95, pan=-0.25)
    for c in A.CHOPS:
        world.add(clip('chop'), c, 0.95)
    beeps(bun, 7.55, 1.6, giggle(2, 0.07, 11), 0.42)                               # 包子在他背上偷偷嘀嘀笑
    # ---------------------------------------------------------- shot 3-4: every 啵 on the beat
    for s in A.BUN_PLAN:
        kind, t0, t1 = s[0], s[1], s[2]
        if kind != 'hop':
            continue
        big = s[4] if len(s) > 4 else 0.3
        g = 0.95 if big > 0.2 else 0.45
        bus = bun if 24.0 < t1 < 39.2 else world
        r = 1.0 if big > 0.2 else 1.25
        if abs(t1 - TL.BURST) < 0.01:
            world.add(puff(), t1, 1.0)                                              # 噗
            continue
        if 24.0 < t1 < 39.2:
            bus.add(reverb(clip('pop') * 0.9, 0.9, 0.3), t1 - 0.01, g * 0.85, rate=r)
        else:
            bus.add(clip('pop'), t1 - 0.01, g, rate=r)
    for t0, t1, f in [(10.95, 11.50, 4.0), (12.72, 13.30, 4.4)]:                    # 啵—擦
        for i, tt in enumerate(np.arange(t0 + 0.02, t1, 1 / (2 * f))):
            world.add(squeak(100 + i + int(t0)), tt, 0.85)
    beeps(world, 10.50, 1.12, [(0, 0.05, 1.0, False), (0.08, 0.09, 1.0, True)], 0.9)            # 嘀？
    beeps(bun, 10.62, 1.6, giggle(3, 0.07, 1), 0.55)
    beeps(bun, 12.93, 1.6, giggle(2, 0.07, 2), 0.5)
    beeps(bun, 14.08, 1.6, giggle(2, 0.07, 3), 0.5)
    beeps(world, 14.66, 1.12, [(0, 0.08, 1.0, False), (0.11, 0.12, 0.82, False)], 0.8)          # slump
    for tt in (15.06, 16.23, 17.41):
        world.add(whoosh(0.45, 500, 4000, seed=int(tt), vol=0.15), tt)
    # ---------------------------------------------------------- shot 5: 乱到顶
    sz = clip('sizzle')
    world.add(np.tile(sz, (2, 1))[:int(2.5 * SR)] * np.interp(tvec(2.5), [0, 0.6, 2.5], [0, 1, 1])[:, None],
              21.55, 0.8, pan=-0.3)
    w = 21.6
    while w < 24.0:
        a = clamp((w - 21.6) / 1.4)
        world.add(click(int(w * 997), 1900), w, 0.25 + 0.5 * a, pan=-0.35)
        w += 1 / 22.0 + RNG.uniform(-0.006, 0.006)
    for i, tt in enumerate([21.05, 21.6, 22.3, 22.95]):
        beeps(world, tt, 1.12, giggle(4, 0.065, 10 + i), 0.75)                     # alarmed 嘀嘀嘀
    for i in range(5):
        world.add(clip('clink'), A.TOPPLE + 0.06 * i + RNG.uniform(0, 0.03), 0.55, pan=-0.2 + 0.1 * i,
                  rate=RNG.uniform(0.9, 1.15))
    world.add(whoosh(0.6, 200, 2500, seed=8, vol=0.35), 23.45)                     # he dives
    beeps(bun, 23.52, 1.6, [(0, 0.04, 1.0, False)], 0.7)
    world.add(whoosh(0.32, 300, 6000, rev=True, seed=9, vol=0.5), 23.68)           # the air goes out
    bun.add(reverb(clip('ding'), 2.2, 0.45), TL.PRESS1, 1.5)                       # 叮
    bun.add(drone(15.1), 24.05, 1.0)                                               # 只剩一个很低的持续音
    # ---------------------------------------------------------- the freeze: the bun's sounds
    bun.add(whoosh(0.8, 300, 2500, rev=True, seed=12, vol=0.4), 31.02)            # 碗倒着飞回 嗖
    for i in range(4):
        bun.add(reverb(clip('clink'), 0.8, 0.4), 31.62 + 0.05 * i, 0.3, rate=1.2)
    bun.add(whoosh(0.7, 200, 2000, rev=True, seed=13, vol=0.45), 32.22)           # 面粉倒吸回袋 嗖
    t = 32.75
    while t < 34.6:                                                                 # scuttling along the floor
        bun.add(clip('button'), t, 0.25, rate=RNG.uniform(1.3, 1.7))
        t += (34.62 - 32.7) / 14
    for t0, t1 in [(35.0, 35.5), (35.82, 36.3)]:
        bun.add(whirr(t1 - t0), t0, 1.0)
        bun.add(twinkle(int(t0)), t1 - 0.1, 1.2)
    bun.add(clip('pa'), 37.6, 0.6)                                                  # 按回锅盖
    beeps(bun, 35.55, 1.6, giggle(2, 0.07, 4), 0.5)
    bun.add(reverb(clip('ding'), 2.0, 0.45), TL.PRESS2, 1.4)                       # 叮
    # ---------------------------------------------------------- shot 8: 声音猛地回来；咚；然后一静
    world.add(whoosh(0.5, 200, 3000, seed=14, vol=0.4), 39.0)
    world.add(clip('dong'), TL.FALL, 1.1)
    world.add(clip('clink'), TL.FALL + 0.08, 0.25, rate=0.8)
    for i, tt in enumerate([40.02, 40.32, 40.62]):
        beeps(bun, tt, 1.12, [(0, 0.05, 1.0, False), (0.07, 0.08, 1.0, True)], 0.55, pan=-0.3 + 0.3 * i)
    beeps(bun, 42.4, 1.12, [(0, 0.06, 1.0, False), (0.09, 0.1, 0.85, False)], 0.5)
    # ---------------------------------------------------------- shot 9: 蒸笼
    beeps(bun, 43.30, 1.6, [(0, 0.045, 1.0, False)], 0.32)                         # 很轻的嘀
    bun.add(whoosh(1.1, 150, 1500, seed=15, vol=0.55), 44.12)                     # 掀盖 呼
    bun.add(np.tile(clip('sizzle'), (3, 1))[:int(6 * SR)] * np.interp(tvec(6), [0, 1, 5, 6], [0, 1, 1, 0])[:, None],
            44.3, 0.25)
    for tt in (46.35, 47.95):
        bun.add(clip('button'), tt, 0.4, rate=0.8)
        beeps(bun, tt + 0.28, 1.12, [(0, 0.05, 1.0, False), (0.08, 0.1, 1.0, True)], 0.7)    # 嘀？
    # ---------------------------------------------------------- shot 10: 啵, 一串很快的嘀嘀笑声
    bun.add(reverb(clip('pop'), 1.2, 0.4), 50.30, 1.0, rate=0.62)
    bun.add(whoosh(1.4, 100, 900, seed=16, vol=0.35), 50.3)
    beeps(bun, 51.55, 1.6, giggle(9, 0.078, 5), 0.8)
    beeps(bun, 52.30, 1.12, giggle(7, 0.1, 6), 0.75)
    beeps(bun, 52.55, 1.6, giggle(6, 0.07, 7), 0.6)
    # ---------------------------------------------------------- shot 11-12
    bun.add(twinkle(9), 53.4, 0.6)                                                  # the incense is out
    bun.add(clip('pop'), 54.33, 0.8, rate=1.15)                                     # on his hair bun
    beeps(bun, 54.45, 1.6, giggle(3, 0.07, 8), 0.6)
    bun.add(whoosh(0.6, 300, 3000, seed=17, vol=0.3), 55.15)                       # 门帘
    bun.add(reverb(clip('gong'), 3.0, 0.5), TL.GONG, 1.4)                          # 锵——
    bun.add(reverb(clip('chime'), 2.0, 0.35), 58.95, 1.0, pan=0.2)                 # 最后一声风铃

    # ---------------------------------------------------------- the camera's air
    n = len(world.buf)
    tt = np.arange(0, TL.DUR, 0.02)
    sp = np.array([np.linalg.norm(C.cam_vel(x)) if hasattr(C, 'cam_vel') else 0 for x in tt])
    k = np.clip((sp - 3.0) / 9.0, 0, 1) * 0.16
    air = band_noise(TL.DUR + 0.5, 250, 2500, 41)
    e = np.interp(np.arange(n) / SR, tt, k)
    air = air[:n] * e
    fz = (np.arange(n) / SR > 24.0) & (np.arange(n) / SR < 39.0)
    world.buf[:, 0] += air * ~fz
    world.buf[:, 1] += air * ~fz
    bun.buf[:, 0] += air * fz * 0.6
    bun.buf[:, 1] += air * fz * 0.6

    # ---------------------------------------------------------- time stops: the world is cut, then comes back
    g = np.ones(n)
    tn = np.arange(n) / SR
    g[(tn >= 24.0) & (tn < 39.0)] = 0
    ramp_i = int(0.02 * SR)
    i0, i1 = int(24.0 * SR), int(39.0 * SR)
    g[i0 - ramp_i:i0] = np.linspace(1, 0, ramp_i)
    mix = world.buf * g[:, None] + bun.buf
    mix = mix[:int(TL.DUR * SR)]
    # gentle master: limiter, normalise
    ref = np.percentile(np.abs(mix), 99.97)
    mix = np.tanh(mix / ref * 1.0) * 0.92
    out = os.path.join(HERE, 'mix.wav')
    pcm = (np.clip(mix, -1, 1) * 32767).astype('<i2')
    import wave
    with wave.open(out, 'wb') as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())
    print('mix', out, '%.1f s' % (len(mix) / SR))
    return out


# ======================================================================== encode
def encode(clean_path, review_path, audio, a=0, b=TL.NFRAMES - 1):
    def proc(path):
        return subprocess.Popen([FFMPEG, '-y', '-v', 'error', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', '%dx%d' % (W, H),
                                 '-r', str(FPS), '-i', '-', '-ss', '%.4f' % (a / FPS), '-i', audio,
                                 '-c:v', 'libx264', '-preset', 'medium',
                                 '-crf', '20', '-pix_fmt', 'yuv420p', '-c:a', 'aac', '-b:a', '192k', '-shortest',
                                 '-movflags', '+faststart', path], stdin=subprocess.PIPE)
    pc, pr = proc(clean_path), proc(review_path)
    for f in range(a, b + 1):
        clean, rev = compose(f)
        pc.stdin.write(clean.tobytes())
        pr.stdin.write(rev.tobytes())
        if f % 120 == 0:
            print('frame', f, flush=True)
    for p in (pc, pr):
        p.stdin.close()
        p.wait()
    print('wrote', clean_path, review_path)


BOARD_T = [3.2, 5.9, 10.7, 19.5, 23.95, 27.4, 35.45, 40.6, 47.2, 51.4, 54.3, 59.4]


def board(path):
    """分镜总览: one frame of each of the 12 shots, with its camera note."""
    tw, th, cap = 640, 360, 84
    sheet = Image.new('RGB', (tw * 4 + 50, (th + cap) * 3 + 110), (24, 22, 22))
    d = ImageDraw.Draw(sheet)
    d.text((25, 22), '《包子时间》三维预演 · 分镜总览（每个镜头取一帧）', font=font(F_UIB, 34), fill=(250, 240, 220))
    d.text((tw * 4 + 25, 34), '60 秒 · 一镜到底 · 24fps', font=font(F_UI, 22), fill=(200, 190, 170), anchor='ra')
    for i, (s, t) in enumerate(zip(TL.SHOTS, BOARD_T)):
        f = int(round(t * FPS))
        clean, _ = compose(f)
        x = 25 + (i % 4) * tw
        y = 90 + (i // 4) * (th + cap)
        sheet.paste(clean.resize((tw - 10, th - 6), Image.LANCZOS), (x, y))
        d.text((x, y + th + 2), '%d  %s–%s  · %.1fs' % (s[0], _mmss(s[1]), _mmss(s[2]), t), font=font(F_UIB, 22),
               fill=(255, 214, 140))
        d.text((x, y + th + 32), s[3], font=font(F_UI, 18), fill=(235, 230, 220))
        d.text((x, y + th + 56), s[4], font=font(F_UI, 16), fill=(180, 175, 165))
    sheet.save(path)
    print('board', path)


def main():
    cmd = sys.argv[1] if len(sys.argv) > 1 else 'video'
    if cmd == 'board':
        title_dots(Image.open(frame_path(int(TITLE_T[0] * FPS))).convert('RGB'))
        board(os.path.join(OUT_DIR, '包子时间_三维预演_分镜总览.png'))
    elif cmd == 'audio':
        build_audio()
    elif cmd == 'stills':
        times = [float(x) for x in sys.argv[2].split(',')]
        od = os.path.join(HERE, 'post_stills')
        os.makedirs(od, exist_ok=True)
        if any(t >= TITLE_T[0] for t in times):
            title_dots(Image.open(frame_path(int(TITLE_T[0] * FPS))).convert('RGB'))
        for t in times:
            f = int(round(t * FPS))
            clean, rev = compose(f)
            sheet = Image.new('RGB', (W, H * 2))
            sheet.paste(clean, (0, 0))
            sheet.paste(rev, (0, H))
            sheet.resize((W // 2, H)).save(os.path.join(od, ('p%05.2f' % t).replace('.', '_') + '.png'))
            print('still', t)
    elif cmd == 'test':                       # python bt_post.py test a b: a short cut of both versions
        a, b = int(sys.argv[2]), int(sys.argv[3])
        sd = os.environ.get('BT_TEST_DIR', HERE)
        encode(os.path.join(sd, 'test_clean.mp4'), os.path.join(sd, 'test_review.mp4'), os.path.join(HERE, 'mix.wav'), a, b)
    elif cmd == 'video':
        audio = os.path.join(HERE, 'mix.wav')
        if not os.path.exists(audio):
            build_audio()
        os.makedirs(OUT_DIR, exist_ok=True)
        title_dots(Image.open(frame_path(int(TITLE_T[0] * FPS))).convert('RGB'))
        encode(os.path.join(OUT_DIR, '包子时间_三维预演.mp4'), os.path.join(OUT_DIR, '包子时间_三维预演_审片版.mp4'), audio)


if __name__ == '__main__':
    main()
