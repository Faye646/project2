"""《包子时间》90 秒 · 后期. Sprites, fonts and the sound synths come from the first previz (bt_post.py).

  python b9_post.py audio
  python b9_post.py stills film 5.5,9.2,…        post_stills/
  python b9_post.py video film|review|bun|chef|free|switch [--proxy]
  python b9_post.py board
"""
import json
import math
import os
import subprocess
import sys
import wave

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, '..', 'BaoTimePreviz')]
import b9_timeline as TL   # noqa: E402
import b9_anim as A        # noqa: E402
import b9_camera as C      # noqa: E402
import bt_post as P        # noqa: E402
P.TL, P.A, P.C = TL, A, C
from bt_post import (W, H, SR, F_EN, F_ZH, F_UI, F_UIB, F_SYM, INK, CREAM, FFMPEG, OUT_DIR, anchor, back_out, band_noise, beeps,  # noqa: E402
                     clamp, click, clip, drone, env, font, giggle, glyph_sprite, paste, puff, reverb, smooth, sparkle_sprite,
                     squeak, sweat_sprite, tvec, twinkle, whirr, whoosh, world_px)

FPS, N = TL.FPS, TL.NFRAMES
PROXY = False
LIFT = 0                                         # captions move up when the view buttons are on screen
PAPER = (241, 232, 214)
_c = {}


def base(view, f):
    """The rendered frame at 1920x1080."""
    d = os.path.join(HERE, 'proxy' if PROXY else 'full', view)
    g = min(f, round(TL.TITLE * FPS) - 1)
    if PROXY:
        g = g // 3 * 3
    n = 'f%04d.png' % g
    if not PROXY:                                # frames rendered again after a change come first
        d = next((q for q in (os.path.join(HERE, k, view) for k in ('fix6', 'fix5', 'fix4', 'fix3', 'fix2', 'fix')) if os.path.exists(os.path.join(q, n))), d)
    im = Image.open(os.path.join(d, n)).convert('RGB')
    return im if im.size == (W, H) else im.resize((W, H), Image.BICUBIC)


# ======================================================================== masks
def _grid():
    if 'g' not in _c:
        _c['g'] = np.mgrid[0:H:4, 0:W:4].astype(np.float32)
    return _c['g']


def mul(img, m):
    m = Image.fromarray((np.clip(m, 0, 1) * 255).astype(np.uint8)).resize((W, H), Image.BILINEAR)
    return Image.composite(img, Image.new('RGB', (W, H), (14, 9, 6)), m)


def slit(img, t, open_=1.0):
    """Seen through the crack under the steamer's lid."""
    y, x = _grid()
    c = H * (.5 + .05 * ((x / W - .5) * 2) ** 2)
    h = H * .29 * open_ * np.sqrt(np.clip(1 - (np.abs(x / W - .5) / .60) ** 2, 0, 1))
    return mul(img, np.clip((h - np.abs(y - c)) / 26 + .5, 0, 1))


def dark_inside(img, t, crack, cy=.47):
    """Inside the steamer: dark, one line of light across the face."""
    y, x = _grid()
    band = np.exp(-((y / H - cy - .03 * ((x / W - .5) * 2) ** 2) / (.035 + .12 * crack)) ** 2)
    v = 1 - .55 * np.clip(np.hypot((x / W - .5) * 1.5, y / H - .5) * 1.6, 0, 1)
    return mul(img, (.20 + .10 * crack) * v + (.62 + .3 * crack) * band)


def white(img, k):
    return Image.blend(img, Image.new('RGB', (W, H), (250, 247, 240)), clamp(k)) if k > .003 else img


# ======================================================================== comic symbols
SYMS = [   # (glyph, t0, t1, anchor, size m, dx, dy)
    ('…', 7.95, 8.80, 'bun_top', .07, 0, -.55), ('!', 9.05, 9.85, 'bun_top', .09, .75, -.35), ('!', 15.45, 16.1, 'chef_head', .22, .1, -.7),
    ('!', 22.15, 22.9, 'chef_head', .24, .55, -.6), ('!', 29.95, 30.6, 'bun_top', .10, 0, -.65), ('!', 30.35, 31.1, 'chef_head', .22, -.9, .1),
    ('…', 34.75, 36.4, 'chef_head', .22, 1.15, .15), ('?', 37.95, 38.4, 'chef_head', .20, .9, -.2), ('!', 53.42, 53.95, 'bun_top', .09, .9, -.1, 'bun'),
    ('?', 77.95, 78.9, 'chef_head', .18, .1, -.7), ('…', 80.1, 81.0, 'chef_head', .12, -.6, -.3),
]
HEARTS = [(84.55, 'bun_top', -1), (84.85, 'bun_top', 1), (85.15, 'bun_top', -1), (86.2, 'bun_top', 1), (86.5, 'bun_top', -1), (86.8, 'bun_top', 1)]


def symbols(lay, f, t):
    for g, t0, t1, an, sm, dx, dy, *only in SYMS:
        if only:                                 # drawn in another view's eyes only
            continue
        if t0 <= t < t1:
            p = anchor(f, an)
            if p:
                h = world_px(t, sm, p[2], 46, 210)
                pop = back_out((t - t0) / .18)
                paste(lay, glyph_sprite(g, F_UIB if g == '…' else F_EN), p[0] + dx * h, p[1] + dy * h,
                      h * pop * (.45 if g == '…' else 1), env(t, t0, t1, .05, .12))
    if 75.7 <= t < 77.3:                         # a dazed string of ?s
        p = anchor(f, 'chef_head')
        if p:
            h = world_px(t, .16, p[2], 40, 130)
            for i, ox in enumerate((-.6, 0, .6)):
                u = t - 75.75 - .18 * i
                if u > 0:
                    paste(lay, glyph_sprite('?', F_EN), p[0] + ox * h, p[1] - (.7 + .15 * abs(ox)) * h + .07 * h * math.sin(9 * u),
                          h * back_out(u / .18), env(t, t - u, 77.3, .05, .2), -12 * ox)
    sw = A.chef_pose(t)['sweat']
    if sw > .02:
        p = anchor(f, 'chef_head')
        if p:
            h = world_px(t, .13, p[2], 28, 120)
            paste(lay, sweat_sprite(), p[0] + .9 * h, p[1] + .5 * h, h, sw)
    for h in A.HITS:                             # 定格: a little burst where it touches
        p = anchor(f, 'bun_top')
        u = (t - h) / (A.HOLD + .1)
        if p and 0 <= u < 1:
            paste(lay, sparkle_sprite(), p[0], p[1] + 30, 150 * math.sin(math.pi * min(1, u * 1.6)), 1 - u, 30 * u)
    for i, t0 in enumerate((64.75, 64.95, 65.15)):  # ta-da, on the tray
        p = anchor(f, 'bun_top')
        u = (t - t0) / .5
        if p and 0 < u < 1:
            s = math.sin(math.pi * u)
            paste(lay, sparkle_sprite(), p[0] + (-1.2, 1.3, .2)[i] * 60, p[1] + (10, -20, -70)[i], 90 * s, 1, 40 * u)
    if 68.95 < t < 72.95:                        # the sprout runs out: a glow that blinks faster
        p = anchor(f, 'bun_top')
        if p:
            k = A.lerp(2.0, 4.5, (t - 68.9) / 4)
            s = max(0, math.sin(2 * math.pi * k * (t - 68.9))) * A.lerp(1, .35, (t - 68.9) / 4)
            paste(lay, sparkle_sprite(), p[0], p[1], 130 * s, .9 * s, 0, keep_in=False)
    for t0, an, side in HEARTS:
        u = (t - t0) / 1.0
        p = anchor(f, an)
        if p and 0 <= u < 1:
            h = 54
            paste(lay, glyph_sprite('\u2665', F_SYM, fill=(214, 84, 72)), p[0] + side * (.5 + .8 * u) * h, p[1] - (.4 + 1.6 * u) * h,
                  h * back_out(u / .25), env(u, 0, 1, .1, .35), -10 * side)


P.PROMPTS = [('System: Time Paused', '（系统：时间暂停）', 55.60, 57.70), ('System: Running Out…', '（系统：快撑不住了）', 69.10, 70.50),
             ('System: Time Resumed', '（时间继续）', 73.02, 74.15)]


def prompts(lay, t):
    for en, zh, t0, t1 in P.PROMPTS:             # low in the frame, over the empty floor: the action stays clear
        if t0 <= t < t1:
            im, _ = P.prompt_image(en, zh, False)
            s = .25 + .75 * back_out((t - t0) / .3)
            x, y = {55.60: (.5, H - 150), 69.10: (.24, H - 150)}.get(t0, (.24, 165))
            paste(lay, im, W * x, y - (LIFT if y > H / 2 else 0), im.height * s, env(t, t0, t1, .06, .3))


def text(lay, en, zh, x, y, a, size=58, anchor_='ls', col=(250, 242, 224)):
    d = ImageDraw.Draw(lay)
    fe, fz = font(F_EN, size), font(F_ZH, int(size * .68))
    w = fe.getlength(en) + 14 + fz.getlength(zh)
    if anchor_ == 'ms':
        x -= w / 2
    for dx, c in ((3, (30, 20, 14, int(170 * a))), (0, (*col, int(255 * a)))):
        d.text((x + dx, y + dx), en, font=fe, fill=c, anchor='ls')
        d.text((x + dx + fe.getlength(en) + 14, y + dx), zh, font=fz, fill=c, anchor='ls')


def load_anchors():
    if P._ANCH is None:
        P._ANCH = json.load(open(os.path.join(HERE, 'anchors.json')))


# ======================================================================== the end card
def end_card(t):
    key = 'title'
    if key not in _c:
        m = P.title_mask()
        _c[key] = m.crop(m.getbbox())
    m = _c[key]
    im = Image.new('RGB', (W, H), PAPER)
    d = TL.CLANG
    sh = 0.0
    if t > d:
        sh = 26 * math.exp(-(t - d) / .16) * math.sin(2 * math.pi * 13 * (t - d))
    s = smooth((t - TL.TITLE) / .35)
    dr = ImageDraw.Draw(im, 'RGBA')
    for k in range(9):                           # its prints trot across under the title, and off
        t0 = 88.0 + .1 * k
        if t > t0:
            x, y = 520 + 160 * k, 742 + (18 if k % 2 else -18)
            dr.ellipse((x - 25, y - 14, x + 25, y + 14), fill=(255, 253, 247, 255), outline=(214, 200, 176, 255), width=2)
    x0, y0 = int((W - m.width) / 2), int(H * .42 - m.height / 2 + sh)
    im.paste(Image.new('RGB', m.size, INK), (x0, y0), m.point(lambda v: int(v * s)))
    if t > d:                                    # 哐当: a puff of flour from the edge
        r = np.random.default_rng(3)
        u = t - d
        lay = Image.new('RGBA', (W, H), (0, 0, 0, 0))
        ld = ImageDraw.Draw(lay)
        for _ in range(60):
            a, v, q = r.uniform(2.2, 4.2), r.uniform(150, 900), r.uniform(20, 75)
            e = (1 - math.exp(-5 * u)) * v
            x, y = W + 30 + e * math.cos(a), 760 + .7 * e * math.sin(a)
            ld.ellipse((x - q, y - q, x + q, y + q), fill=(255, 254, 250, int(235 * clamp(1.5 - 1.1 * u))))
        im.paste(lay, (0, 0), lay.filter(ImageFilter.GaussianBlur(5)))
    return im


# ======================================================================== one frame of each view
def frame(view, f, img=None):
    t = f / FPS
    if t >= TL.TITLE:
        return end_card(t)
    if view == 'chef' and 55.85 < t < 73.0:
        return blank_chef(t)
    img = img or base(view, f)
    if view in ('film', 'bun', 'chef'):
        k = A.window(t, TL.BURST + .12, 32.35 if view == 'film' else 33.0, .12, 1.3)
        if view == 'bun':
            k = max(k, A.window(t, TL.BURST, 34.2, .05, .5))
        img = white(img, k)
    if view == 'film':
        if 44.2 <= t < 47:
            img = dark_inside(img, t, .0)
    if (view in ('film', 'bun') and 47 <= t < 50) or (view == 'bun' and 52.6 <= t < 53.3):
        img = slit(img, t, min(1, .35 + (t - 47) * 1.2) if t < 50 else 1)
    elif view == 'bun':
        if 43.70 <= t < 47:
            y, x = _grid()
            img = mul(img, np.full(x.shape, A.lerp(1, .12, smooth((t - 43.65) / .15))))
        elif 50 <= t < 53.8:
            img = mul(img, np.full(_grid()[0].shape, .14))
        elif TL.IMPACT <= t < 78.5:
            img = mul(img, np.full(_grid()[0].shape, .10 + .9 * smooth((t - 78.15) / .35)))
    if view == 'chef':
        b = 0.0
        for q in (33.95, 34.25, 35.15, 35.75, 73.05):
            b = max(b, A.window(t, q, q + .06, .05))
        b = max(b, smooth((t - 55.70) / .15) if t < 60 else 0)
        if b > .01:
            img = slit(img, t, 3.6 * (1 - b) + .001)
    lay = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    if view == 'film':
        symbols(lay, f, t)
        prompts(lay, t)
        a = env(t, .4, 4.2, .4, .5)
        if a:
            text(lay, 'Opening Day', '（开张第一天）', 96, H - 110 - LIFT, a, 72)
    elif view == 'bun':
        prompts(lay, t)
        a = env(t, 44.4, 46.8, .4, .4)
        if a:
            text(lay, '…', '', W / 2, H * .52, a, 120, 'ms')
    if lay.getbbox():
        img = img.convert('RGBA')
        img.alpha_composite(lay)
        img = img.convert('RGB')
    return img


def blank_chef(t):
    im = Image.new('RGB', (W, H), (14, 9, 6))
    lay = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    a = env(t, 56.1, 72.9, .5, .3)
    if a:
        text(lay, 'Time has stopped for him.', '（对他来说，时间停住了）', W / 2, H * .45, a, 64, 'ms')
        text(lay, 'Switch to the bun to see what really happened.', '（切到包子视角，看看发生了什么）', W / 2, H * .55, a * .8, 44, 'ms',
             (226, 196, 140))
    im.paste(lay, (0, 0), lay)
    return im


# ======================================================================== the review version
def review(img, f):
    t = f / FPS
    lay = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    s, mv = TL.shot_at(t), TL.movement_at(t)
    rows = [('镜头 %d / %d    %.1f–%.1f 秒    %s' % (s[0], len(TL.SHOTS), s[1], s[2], mv[0]), font(F_UIB, 28), (255, 255, 255)),
            ('机位：' + s[3], font(F_UI, 24), (255, 226, 160)), ('剧情：' + s[4], font(F_UI, 24), (232, 232, 232)),
            ('%05.2f 秒 · 第 %d 帧 · 时间%s' % (t, f, '停住' if 55.5 <= t < 73 else '正常'), font(F_UI, 21), (180, 210, 255))]
    w = max(r[1].getlength(r[0]) for r in rows)
    d.rounded_rectangle((18, 18, 54 + w, 190), 14, fill=(16, 16, 18, 175))
    for i, (x, ft, c) in enumerate(rows):
        d.text((36, 30 + 38 * i), x, font=ft, fill=c)
    x0, x1, y = 60, W - 60, H - 92
    X = lambda q: x0 + (x1 - x0) * q / TL.DUR
    d.rounded_rectangle((x0 - 18, y - 14, x1 + 18, H - 10), 12, fill=(16, 16, 18, 180))
    for n, a, b in TL.MOVEMENTS:
        on = a <= t < b
        peak = a == 55.5
        d.rounded_rectangle((X(a) + 1, y, X(b) - 1, y + 34), 6, fill=(226, 110, 70, 255) if peak and on else (214, 168, 92, 255) if on else
                            (112, 62, 48, 255) if peak else (62, 62, 66, 255))
        if X(b) - X(a) > 70:
            d.text(((X(a) + X(b)) / 2, y + 17), n, font=font(F_UIB if on else F_UI, 19), fill=(28, 20, 12) if on else (225, 225, 225), anchor='mm')
    for q in TL.SHOTS:
        on = q[1] <= t < q[2]
        d.rectangle((X(q[1]) + 1, y + 38, X(q[2]) - 1, y + 62), fill=(236, 220, 186, 255) if on else (44, 44, 48, 255))
        d.text(((X(q[1]) + X(q[2])) / 2, y + 50), str(q[0]), font=font(F_UI, 15), fill=(20, 20, 20) if on else (200, 200, 200), anchor='mm')
    d.line((X(t), y - 8, X(t), y + 68), fill=(255, 70, 60, 255), width=3)
    img = img.convert('RGBA')
    img.alpha_composite(lay)
    return img.convert('RGB')


# ======================================================================== the version whose view you choose
BTN = [('film', 'Film', '影片视角'), ('bun', 'Bun', '包子视角'), ('chef', 'Player', '玩家视角'), ('free', 'Free', '自由视角')]
PLAN = [(0, 'film'), (4.3, 'bun'), (9.6, 'film'), (12.1, 'bun'), (16.6, 'chef'), (20.0, 'film'), (22.4, 'chef'), (27.5, 'film'), (31.0, 'chef'),
        (36.6, 'bun'), (41.6, 'film'), (44.6, 'bun'), (50.2, 'free'), (54.1, 'chef'), (58.6, 'free'), (59.9, 'film'), (63.0, 'bun'), (65.4, 'film'),
        (69.2, 'bun'), (73.1, 'chef'), (75.8, 'free'), (79.2, 'bun'), (85.2, 'film')]
TR = .45
BW, BH, GAP = 250, 84, 18
BX0, BY = (W - 4 * BW - 3 * GAP) / 2, H - 128


def btn_xy(v):
    i = [b[0] for b in BTN].index(v)
    return BX0 + i * (BW + GAP) + BW / 2, BY + BH / 2


def ui(img, t, cur):
    lay = Image.new('RGBA', (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(lay)
    d.rounded_rectangle((BX0 - 20, BY - 16, W - BX0 + 20, BY + BH + 16), 60, fill=(44, 30, 22, 150))
    for v, en, zh in BTN:
        x, y = btn_xy(v)
        on = v == cur
        d.rounded_rectangle((x - BW / 2, y - BH / 2, x + BW / 2, y + BH / 2), 42, fill=(250, 238, 212, 255) if on else (92, 70, 54, 215),
                            outline=(226, 160, 80, 255) if on else (150, 120, 92, 255), width=4 if on else 2)
        c = (74, 48, 32, 255) if on else (240, 226, 200, 255)
        d.text((x, y - 13), en, font=font(F_EN, 38), fill=c, anchor='mm')
        d.text((x, y + 22), zh, font=font(F_ZH, 25), fill=c, anchor='mm')
    d.rectangle((BX0, BY + BH + 24, BX0 + (W - 2 * BX0) * t / TL.DUR, BY + BH + 29), fill=(250, 210, 130, 255))
    nxt = next((p for p in PLAN if p[0] > t - .25), None)        # the pointer: there just before each switch
    if nxt and nxt[0] - t < 1.1:
        x, y = btn_xy(nxt[1])
        u = smooth(1 - (nxt[0] - t - .12) / .8)
        px, py = W * .62 + (x + 40 - W * .62) * u, H * .72 + (y + 14 - H * .72) * u
        a = int(255 * smooth((1.1 - nxt[0] + t) / .2))
        c = t - nxt[0]
        if 0 <= c < .25:
            r = 20 + 170 * c
            d.ellipse((px - r, py - r, px + r, py + r), outline=(255, 255, 255, int(230 * (1 - c / .25))), width=5)
        pts = [(0, 0), (0, 44), (11, 34), (19, 52), (28, 48), (20, 31), (34, 31)]
        d.polygon([(px + i, py + j) for i, j in pts], fill=(255, 255, 255, a), outline=(30, 20, 14, a))
    img = img.convert('RGBA')
    img.alpha_composite(lay)
    return img.convert('RGB')


def dab_mix(a, b, u):
    """a breaks into paint dabs, the dabs gather into b (the way every switch looks)."""
    if 'dab' not in _c:
        r = np.random.default_rng(8)
        gx, gy = np.meshgrid(np.arange(0, 60), np.arange(0, 34))
        n = gx.size
        _c['dab'] = ((gx.ravel() + r.uniform(0, 1, n)) * 33, (gy.ravel() + r.uniform(0, 1, n)) * 33, r.uniform(0, 1, n), r.uniform(.6, 1.5, n))
    X, Y, dl, an = _c['dab']
    src = a if u < .5 else b
    out = src.filter(ImageFilter.GaussianBlur(14 * math.sin(math.pi * u)))
    small = np.asarray(src.resize((W // 8, H // 8)))
    k = math.sin(math.pi * u)
    d = ImageDraw.Draw(out)
    for x, y, q, e in zip(X, Y, dl, an):
        r = 34 * clamp(k * 1.7 - .7 * q)
        if r > 1:
            x2 = x + 70 * (u - .5) * (q - .5)
            c = small[min(int(y) // 8, H // 8 - 1), min(int(x) // 8, W // 8 - 1)]
            d.ellipse((x2 - r * e, y - r / e * .8, x2 + r * e, y + r / e * .8), fill=tuple(int(i) for i in c))
    return out


def switch(f):
    global LIFT
    LIFT = 140
    t = f / FPS
    i = max(k for k, p in enumerate(PLAN) if t >= p[0])
    cur = PLAN[i][1]
    if i and t - PLAN[i][0] < TR and t < TL.TITLE:
        img = dab_mix(frame(PLAN[i - 1][1], f), frame(cur, f), (t - PLAN[i][0]) / TR)
    else:
        img = frame(cur, f)
    return img if t >= TL.TITLE else ui(img, t, cur)


# ======================================================================== sound
def audio():
    D = TL.DUR
    world, bun = P.Bus(D + .5), P.Bus(D + .5)       # the world is cut while time is stopped; the bun is not
    k0 = [(0, 0, 1, 0), (.02, 0, 1, .42), (6.0, None, 1, .42), (7.2, None, 1, .24), (9.0, None, 1, .30), (9.8, None, 1, .58), (20, None, 1, .62),
          (26, None, 1.10, .70), (27.2, None, 1.0, .50), (31.2, None, 1.0, .55), (31.79, None, 1.0, 0), (36.5, None, 1, 0), (37.3, None, 1.16, .0),
          (37.6, None, 1.16, .66), (40.7, None, 1.16, .66), (41.1, None, 1, 0), (49.8, None, 1, 0), (50.6, None, 1, .42), (54.6, None, 1.0, .5),
          (54.9, None, 1.2, .6), (55.5, None, 1.2, .6), (55.52, None, 1, 0)]
    m = P.music_track('kitchen', k0)
    world.buf += m[:len(world.buf)]
    k1 = [(0, 0, 1, 0), (75.4, 0, 1, 0), (75.5, 0, .9, 0), (77.0, None, .9, .22), (82.2, None, .9, .20), (82.7, None, 1, .42), (84.4, None, 1, .62),
          (87.3, None, 1, .70), (88.6, None, 1, .5), (88.95, None, 1, 0)]
    th = P.music_track('theme', k1)
    bun.buf += th[:len(bun.buf)]
    bun.add(reverb(clip('chime'), 1.6, .3), .25, .7)
    # 1-3
    for i, q in enumerate(np.arange(.25, 3.1, .263)):
        world.add(squeak(40 + i), q, .55)
    bun.add(twinkle(1), 3.4, .8)
    world.add(clip('clink'), 4.62, .5)
    for q in (5.24, 5.72):
        world.add(clip('pa'), q, .5, rate=1.2)
    beeps(bun, 5.98, 1.6, [(0, .05, 1, True), (.08, .06, 1.1, True)], .7)
    world.add(whoosh(.25, 400, 2500, seed=5, vol=.15), 6.5)
    beeps(bun, 7.85, 1.6, [(0, .10, .85, False), (.16, .14, .65, False)], .6)
    beeps(bun, 9.05, 1.6, [(0, .05, 1, True), (.07, .08, 1.15, True)], .9)
    # every touchdown
    for t1, kind, h in A.landings():
        if abs(t1 - TL.BURST) < .01:
            continue
        g = .95 if h > .2 else .55
        q = clip('pop')
        fz = 55.5 < t1 < 73
        (bun if fz else world).add(reverb(q * .9, .9, .3) if fz else q, t1 - .01, g, rate=1 if h > .2 else 1.2)
    # 4-6
    for a, b in ((B(21), B(23)), (B(24) + .05, B(26))):
        world.add(whirr(b - a), a, 1.4)
    beeps(bun, 15.5, 1.6, giggle(4, .08, 1), .7)
    beeps(bun, 16.5, 1.6, [(0, .05, 1, True), (.1, .12, .8, False)], .6)
    beeps(world, 15.45, 1.12, [(0, .05, 1, False), (.07, .09, 1, True)], .9)
    for k in range(4):
        for j in range(3):
            world.add(squeak(90 + 3 * k + j), B(29 + k) + .22 + .08 * j, .9)
    beeps(bun, B(33) + .1, 1.6, giggle(5, .07, 3), .6)
    # 7-9
    world.add(clip('clink'), 20.76, .8)
    q = 21.4
    r = np.random.default_rng(2)
    while q < 25.7:                                # the tower rattles, more and more
        world.add(clip('clink'), q, .12 + .07 * (q - 21.4), rate=r.uniform(1.05, 1.35), pan=.3 - .15 * (q - 21.4))
        q += .34 - .05 * (q - 21.4)
    for q in (21.6, 23.2, 24.3, 25.2):
        beeps(world, q, 1.12, giggle(4, .065, int(q)), .7)
    world.add(whoosh(.5, 400, 4000, seed=6, vol=.3), 25.95)
    for i, q in enumerate(A.CATCH):
        world.add(clip('clink'), q, .75, rate=1 + .06 * i)
    beeps(world, 27.35, 1.12, [(0, .16, .8, False), (.2, .2, .65, False)], .7)
    beeps(bun, 27.6, 1.6, giggle(9, .12, 9), .6)
    # 10-11
    beeps(bun, 29.95, 1.6, [(0, .05, 1, True), (.07, .08, 1.15, True)], .9)
    beeps(world, 30.35, 1.12, giggle(9, .1, 4), .85)
    world.add(puff(), TL.BURST, 1.5)
    world.add(clip('dong'), TL.BURST, .5)
    for q in (33.97, 34.27, 35.17, 35.77):         # blink, blink
        world.add(clip('button'), q, .30, rate=1.5)
    bun.add(clip('pop'), 35.02, .7, rate=1.15)
    beeps(bun, 35.15, 1.6, [(0, .05, 1, True), (.08, .05, 1.1, True), (.16, .12, 1.25, True)], .9)      # 嗒哒！
    # 12-14
    world.add(puff(), 36.62, .5, rate=1.3)
    beeps(world, 36.7, 1.12, giggle(4, .07, 6), .6)
    for i, q in enumerate(np.arange(37.66, 40.7, .118)):
        world.add(clip('button'), q, .33, rate=1.35 + .25 * (i % 2))
    beeps(bun, 38.5, 1.6, giggle(12, .16, 7), .55)
    world.add(whoosh(.3, 400, 2500, seed=9, vol=.3), 40.75)
    world.add(clip('pop'), 42.36, .5, rate=.9)
    beeps(world, 42.85, 1.12, [(0, .08, .9, False), (.16, .08, .9, False), (.32, .08, .9, False)], .7)
    world.add(clip('pa'), 43.72, .9, rate=.8)
    # 15-19
    beeps(bun, 45.6, 1.6, [(0, .20, .72, False), (.34, .26, .55, False)], .45)
    bun.add(reverb(clip('chime'), 1.8, .35), 47.25, .8)
    for i in range(9):
        world.add(clip('button'), 47.3 + .27 * i, .16, rate=.7)
    world.add(clip('clink'), 50.65, .5)
    beeps(world, 51.2, 1.12, [(.0, .08, 1, True), (.18, .08, 1.12, True), (.36, .14, 1.25, True)], .55)
    for q in np.arange(51.2, 54.8, .31):
        world.add(clip('button'), q, .22, rate=.75)
    beeps(bun, 53.42, 1.6, [(0, .05, 1, True), (.07, .10, 1.3, True)], 1.0)
    world.add(clip('pa'), 53.8, .8)
    world.add(whoosh(.5, 300, 4000, seed=3, vol=.3), 53.8)
    world.add(squeak(7), 54.87, 1.6, rate=.7)
    world.add(whoosh(.5, 200, 3500, seed=8, vol=.45), 54.95)
    beeps(world, 54.95, 1.12, giggle(6, .06, 8), .9)
    for i in range(4):
        world.add(clip('clink'), 55.02 + .09 * i, .6, rate=r.uniform(.9, 1.2))
    world.add(whoosh(.3, 300, 6000, rev=True, seed=9, vol=.5), 55.2)
    # ---- time stopped
    bun.add(reverb(clip('ding'), 2.2, .45), TL.PRESS, 1.5)
    bun.add(drone(17.6), 55.55, 1.0)
    for i, q in enumerate(A.HITS):
        bun.add(reverb(clip('clink'), .8, .4), q + A.HOLD + .42, .5, rate=1 + .08 * i)
        bun.add(whoosh(.4, 300, 2500, rev=True, seed=20 + i, vol=.25), q + A.HOLD)
        bun.add(reverb(clip('ding'), .4, .2), q, .35, rate=1.4 + .1 * i)          # 定格
    bun.add(twinkle(5), 64.75, 1.2)
    beeps(bun, 64.8, 1.6, giggle(3, .08, 2), .6)
    bun.add(whirr(1.4), 65.95, 1.5)
    bun.add(whirr(1.4), 67.35, 1.5)
    q = 68.95                                      # the sprout: blinks, faster and weaker
    while q < 72.8:
        k = (q - 68.95) / 3.9
        bun.add(reverb(clip('ding'), .5, .25), q, .5 * (1 - .55 * k), rate=1.25 - .2 * k)
        q += .52 - .29 * k
    for q, p_ in ((70.05, -.4), (70.7, .4)):
        beeps(bun, q, 1.6, [(0, .05, 1, False), (.08, .08, 1, True)], .6, p_)
    beeps(bun, 72.35, 1.6, [(0, .08, .9, False)], .6)
    # ---- and runs again
    world.add(whoosh(.35, 200, 3000, seed=14, vol=.4), 73.0)
    bun.add(clip('dong'), TL.IMPACT, .8)
    bun.add(clip('pop'), TL.IMPACT, 1.2, rate=.45)                       # 噗叽
    beeps(bun, TL.IMPACT + .02, 1.6, [(0, .14, .6, False)], .8)
    for i in range(4):
        bun.add(clip('clink'), TL.IMPACT + .24 + .035 * i, .5, rate=1 + .07 * i)
    q = 74.2
    while q < 77.2:
        n = band_noise(.05, 900, 5000, int(q * 100)) * np.exp(-tvec(.05) / .012)
        bun.add(n, q, .34 * env(q, 74.1, 77.4, .3, .6), pan=.25)
        q += 1 / 6.8 * 2
    for i in range(3):
        beeps(bun, 75.78 + .2 * i, 1.12, [(0, .05, 1, False), (.07, .08, 1, True)], .5, -.3 + .3 * i)
    bun.add(clip('clink'), 77.0, .5)
    beeps(bun, 78.0, 1.12, [(0, .06, 1, False), (.09, .12, 1, True)], .7)
    bun.add(squeak(3), 78.85, 1.4, rate=.6)                              # peeled off
    beeps(bun, 80.2, 1.12, [(0, .12, .85, False)], .5)
    bun.add(whoosh(.35, 500, 3000, rev=True, seed=31, vol=.22), 81.5)
    bun.add(whoosh(.45, 300, 2500, seed=32, vol=.4), 82.0)
    bun.add(reverb(clip('pop'), .9, .25), 82.42, 1.2, rate=.85)          # 啵
    for q in A.PATS:
        bun.add(clip('pa'), q + .02, .35, rate=.8)
        beeps(bun, q + .10, 1.6, [(0, .06, 1, True), (.07, .08, 1.15 + .1 * (q - 83.4), True)], .75)
    bun.add(clip('pop'), 86.0, .8, rate=1.15)
    beeps(bun, 86.2, 1.6, giggle(7, .08, 12), .7)
    for k in range(9):
        bun.add(clip('button'), 88.0 + .1 * k, .4, rate=1.4 + .2 * (k % 2), pan=-.6 + .15 * k)
    beeps(bun, 88.62, 1.6, [(0, .05, 1, True), (.08, .10, 1.2, True)], .9, .7)                    # 嘀嘀！
    for i in range(6):
        bun.add(clip('clink'), TL.CLANG + .05 * i, .9, rate=r.uniform(.7, 1.1), pan=.7)           # 哐当
    bun.add(clip('dong'), TL.CLANG, 1.0, pan=.5)
    n = len(world.buf)
    tn = np.arange(n) / SR
    g = np.interp(tn, [0, 55.48, 55.5, 73.0, 73.02, D + 1], [1, 1, 0, 0, 1, 1])
    mix = (world.buf * g[:, None] + bun.buf)[:int(D * SR)]
    mix[-int(.25 * SR):] *= np.linspace(1, 0, int(.25 * SR))[:, None]
    mix = np.tanh(mix / np.percentile(np.abs(mix), 99.95)) * .92
    with wave.open(os.path.join(HERE, 'mix.wav'), 'wb') as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes((np.clip(mix, -1, 1) * 32767).astype('<i2').tobytes())
    rms = [float(np.sqrt((mix[int(a * SR):int(b * SR)] ** 2).mean())) for a, b in ((0, 10), (10, 31), (44, 47), (56, 72), (73, 87))]
    print('mix ok; rms by part', [round(20 * math.log10(q + 1e-9), 1) for q in rms])


B = TL.beat
NAMES = {'film': '包子时间_90秒剧情版_三维预演.mp4', 'review': '包子时间_90秒剧情版_审片版.mp4', 'switch': '包子时间_可选视角_切换演示.mp4',
         'bun': 'view_bun.mp4', 'chef': 'view_player.mp4', 'free': 'view_free.mp4', 'web': 'view_film.mp4'}
WEB = os.path.join(OUT_DIR, '包子时间_可选视角')


def video(kind, part=None):
    """part (i, n): one piece of the film, for encoding in parallel; joined by `join`."""
    small = kind in ('bun', 'chef', 'free', 'web')
    w, h = (1280, 720) if small else (W, H)
    i, n = part or (0, 1)
    a, b = N * i // n, N * (i + 1) // n
    out = os.path.join(HERE, 'parts', '%s_%d.mp4' % (kind, i))
    os.makedirs(os.path.dirname(out), exist_ok=True)
    p = subprocess.Popen([FFMPEG, '-y', '-v', 'error', '-f', 'rawvideo', '-pix_fmt', 'rgb24', '-s', '%dx%d' % (w, h), '-r', str(FPS), '-i', '-',
                          '-c:v', 'libx264', '-preset', 'medium', '-crf', '21' if small else '19', '-g', '12' if small else '48',
                          '-pix_fmt', 'yuv420p', out], stdin=subprocess.PIPE)
    for f in range(a, b):
        im = review(frame('film', f), f) if kind == 'review' else switch(f) if kind == 'switch' else frame('film' if kind == 'web' else kind, f)
        p.stdin.write((im.resize((w, h), Image.LANCZOS) if small else im).tobytes())
    p.stdin.close()
    assert p.wait() == 0
    print('part', kind, i, b - a, flush=True)


def join(kind, n):
    small = kind in ('bun', 'chef', 'free', 'web')
    lst = os.path.join(HERE, 'parts', kind + '.txt')
    open(lst, 'w').write(''.join("file '%s_%d.mp4'\n" % (kind, i) for i in range(n)))
    od = WEB if small else OUT_DIR
    os.makedirs(od, exist_ok=True)
    out = os.path.join(od, NAMES[kind])
    au = ['-i', os.path.join(HERE, 'mix.wav')] if kind not in ('bun', 'chef', 'free') else []
    subprocess.run([FFMPEG, '-y', '-v', 'error', '-f', 'concat', '-safe', '0', '-i', lst, *au, '-c:v', 'copy', '-c:a', 'aac', '-b:a', '192k',
                    '-movflags', '+faststart', out], check=True)
    print('wrote', out, round(os.path.getsize(out) / 1e6, 1), 'MB')


BOARD = [3.8, 5.6, 8.3, 13.0, 16.0, 19.7, 21.5, 24.6, 26.4, 30.5, 35.3, 37.9, 39.3, 42.5, 45.8, 48.0, 51.8, 53.2, 55.1, 58.0, 63.4, 66.4, 72.8, 76.0,
         84.2, 89.4]


def board():
    tw, th, cap, cols = 620, 349, 74, 5
    rows = -(-len(BOARD) // cols)
    s = Image.new('RGB', (tw * cols + 40, (th + cap) * rows + 100), (24, 22, 22))
    d = ImageDraw.Draw(s)
    d.text((24, 24), '《包子时间》90 秒剧情版 · 分镜总览', font=font(F_UIB, 36), fill=(250, 240, 220))
    for i, (q, t) in enumerate(zip(TL.SHOTS, BOARD)):
        x, y = 24 + i % cols * tw, 88 + i // cols * (th + cap)
        s.paste(frame('film', round(t * FPS)).resize((tw - 10, th - 6), Image.LANCZOS), (x, y))
        d.text((x, y + th), '%d   %.1f–%.1f 秒' % q[:3], font=font(F_UIB, 20), fill=(255, 214, 140))
        tx = q[4]
        while font(F_UI, 17).getlength(tx) > tw - 14:
            tx = tx[:-2] + '…' if not tx.endswith('…') else tx[:-2] + '…'
        d.text((x, y + th + 29), tx, font=font(F_UI, 17), fill=(230, 226, 216))
    s.save(os.path.join(OUT_DIR, '包子时间_90秒剧情版_分镜总览.png'))
    print('board ok')


if __name__ == '__main__':
    PROXY = '--proxy' in sys.argv
    av = [a for a in sys.argv[1:] if a != '--proxy']
    if av[0] != 'audio':
        load_anchors()
    if av[0] == 'stills':
        os.makedirs(os.path.join(HERE, 'ps2'), exist_ok=True)
        for q in av[2].split(','):
            f = round(float(q) * FPS)
            im = switch(f) if av[1] == 'switch' else review(frame('film', f), f) if av[1] == 'review' else frame(av[1], f)
            im.resize((960, 540)).save(os.path.join(HERE, 'ps2', '%s_%05.2f.png' % (av[1], float(q))))
    elif av[0] == 'video':
        video(av[1], tuple(int(x) for x in av[2].split('/')) if len(av) > 2 else None)
    elif av[0] == 'join':
        join(av[1], int(av[2]))
    else:
        globals()[av[0]]()
