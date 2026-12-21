"""《包子时间》90 秒: the cameras. cam(t, view) -> pos, aim, up, lens, focus, fstop.

view 'film'  the edited film: one piece per shot, straight cuts (TL.SHOTS)
     'bun'   包子视角: from the bun's eyes
     'chef'  玩家视角: from the chef's eyes (black while time is stopped: for him that moment never happened)
     'free'  自由视角: an example way round the shop from above, following the two of them
"""
import math

import numpy as np

import b9_anim as A
import b9_timeline as TL
from bt_camera import Keys

V, F, smooth, window, lerp = A.V, A.F, A.smooth, A.window, A.lerp


def one(t, p, a, l):
    return Keys([(t, p, a, l), (t + 100, p, a, l)])


def drift(t0, t1, p0, p1, a0, a1, l0, l1=None):
    """One slow, even move over the shot."""
    def fn(t):
        u = (t - t0) / (t1 - t0)
        return V(*p0) * (1 - u) + V(*p1) * u, V(*a0) * (1 - u) + V(*a1) * u, lerp(l0, l1 or l0, u)
    return fn


def smoothed(fn, t, span=.5, n=7):
    return sum(fn(t + span * (k / (n - 1) - .5)) for k in range(n)) / n


def bunp(t):
    return A.bun_state(t)['pos']


def s8(t):                                   # alongside the tower
    x = A.tower_x(t)
    return V(x - .15, 1.95, 1.95), V(x + .05, 4.25, 1.62), 30


def s13(t):                                  # low, backing up in front of the bun, the chef behind it
    b = smoothed(bunp, min(t, 40.8), .25)
    x = min(b[0] + 1.35, 11.45)
    k = smooth((t - 40.7) / .5)
    return V(x, 5.36 if x > 6.5 else 4.95, F + .30 + .45 * k), V(b[0] - .2, b[1], F + .38 + .50 * k), 24


def s17(t):                                  # in front of him with the tray
    u = (t - 50.0) / 2.6
    c = A.chef_point_at(t, 'face')
    c = c * .5 + smoothed(lambda q: A.chef_point_at(q, 'face'), t, .4) * .5
    return V(lerp(4.9, 5.6, u), lerp(5.25, 4.95, u), 1.72), V(c[0], c[1], 1.52), 32


ORB_C = V(10.90, 5.80, 1.55)


def s20(t):                                  # no cut: from the floor up and round everything in the air
    u = smooth((t - 55.45) / 4.35)
    a = math.radians(lerp(-18, -152, u))     # out over the railing, the shop behind him
    k = smooth(u / .35)
    z = lerp(F + .55, 2.12, k)
    p = V(ORB_C[0] + lerp(1.75, 1.95, k) * math.cos(a), ORB_C[1] + lerp(1.7, 1.95, k) * math.sin(a), z)
    return p, V(10.65, 5.75, 1.35) * (1 - k) + ORB_C * k, lerp(22, 24, k)


def _travel(t):
    """Which way the bun is going, evened out (no whip at each touch)."""
    d = smoothed(lambda q: bunp(q + .12) - bunp(q - .12), t, .9, 9)
    d = V(d[0], d[1], 0)
    n = np.linalg.norm(d)
    return d / n if n > 1e-3 else None


YAW21 = 120


def s21(t):                                  # 跟着包子: alongside it from table to tray to bowl; at each touch it holds, we drift round
    b = smoothed(bunp, t, .55, 9)                # glide with it, never whip
    orb = sum(smooth((t - h) / (A.HOLD + .3)) for h in A.HITS)   # each 定格 turns us a little round it
    yaw = math.radians(YAW21 + 9 * orb)
    push = sum(A.window(t, h, h + A.HOLD, .08, .2) for h in A.HITS)
    r = 1.15 - .25 * push
    p = b + V(-r * math.cos(yaw), -r * math.sin(yaw), .40 - .06 * push)
    a = b + V(0, 0, -.02)
    k = smooth((t - 64.2) / 1.2)                                  # and back, to see it all put right
    p1, a1 = V(11.70, 3.92, 2.12), V(11.05, 5.85, 2.05)
    return p * (1 - k) + p1 * k, a * (1 - k) + a1 * k, lerp(30 - 4 * push, 32, k)


def s19(t):                                  # on the floor: the prints in front, his foot comes down
    k = smooth((t - 54.80) / .5)
    p0, a0, _ = s20(55.45)
    return V(11.95, 5.22, F + .16) * (1 - k) + p0 * k, V(9.0, 5.62, F + .62) * (1 - k) + a0 * k, 22


def behind(t):                               # 端菜到滑倒: just behind him, walking with him
    def at(q):
        x, y, yaw, v, s = A.chef_root(min(q, 54.82))  # he stops on the prints; so do we
        way = A._MP[-1]
        p = way.at(max(0, s - BACK) / way.length)
        f = way.at(min(way.length, s + 1.2) / way.length)
        d = V(f[0] - p[0], f[1] - p[1], 0); d /= max(1e-6, np.linalg.norm(d))
        n = V(-d[1], d[0], 0)
        return V(p[0], p[1], 1.95) + SIDE * n, V(f[0], f[1], 1.30) + .1 * n
    p, a = at(t)
    p = p * .5 + smoothed(lambda q: at(q)[0], t, .5) * .5
    a = a * .5 + smoothed(lambda q: at(q)[1], t, .5) * .5
    k = smooth((t - 51.5) / .9)                  # first, behind him at the stove as he takes the tray up
    c = A.chef_point_at(t, 'face')
    p = V(1.75, 3.30, 1.95) * (1 - k) + p * k
    a = V(c[0], c[1], 1.25) * (1 - k) + a * k
    up = smooth((t - 54.85) / .4)                # and as he goes over, up with him
    return p, a + V(0, 0, .75 * up), lerp(30, 25, up)


BACK, SIDE = 1.6, .30


def peek_in(t):                              # 从蒸笼缝里看: the guest comes in (nearer than the steamer really is)
    g = A.chef_point(A.guest_pose(t), 'face') * .6 + smoothed(lambda q: A.chef_point(A.guest_pose(q), 'face'), t, .5) * .4
    k = smooth((t - 48.0) / 1.7)
    return V(lerp(5.35, 9.35, k), lerp(5.28, 5.85, k), 1.34), g - V(0, 0, lerp(.42, .25, k)), 30


def peek_out(t):                             # 从蒸笼缝里看: his back, and the prints in front of him
    x, y, yaw, v, s = A.chef_root(t)
    way = A._MP[-1]
    p = way.at((s - .30) / way.length)           # over his shoulder, past his head
    q = way.at((s + 1.35) / way.length)
    d = V(q[0] - p[0], q[1] - p[1], 0)
    n = V(-d[1], d[0], 0) / np.linalg.norm(d)
    return V(p[0], p[1], 2.15) + .40 * n, V(q[0], q[1], F) + .05 * n, 24


def s22(t):                                  # on the floor under him: it rolls off along the trail and comes back grey
    return V(11.85, 5.16, F + .50), V(9.6, 5.56, F + .14 + .10 * smooth((t - 66) / .6)), 25


SHOTS = [   # (end, fn)
    (4.9, drift(0, 4.9, (4.95, 1.85, 1.85), (4.62, 2.12, 1.78), (3.30, 3.30, 1.52), (3.30, 3.30, 1.50), 34)),
    (7.0, drift(4.9, 7.0, (4.15, 2.45, 1.62), (4.05, 2.52, 1.60), (3.42, 3.26, 1.42), (3.45, 3.22, 1.42), 36)),
    (10.0, drift(7.0, 10.0, (2.86, 2.72, 1.50), (3.00, 2.82, 1.46), (3.52, 3.18, 1.37), (3.52, 3.18, 1.37), 40, 44)),
    (15.2, drift(10, 15.2, (15.95, 5.45, 2.00), (15.75, 5.75, 1.90), (13.55, 6.80, 1.35), (13.85, 6.80, 1.32), 28, 31)),
    (17.0, drift(15.2, 17.0, (13.30, 7.95, 1.85), (13.42, 7.85, 1.80), (14.48, 6.85, 1.28), (14.45, 6.82, 1.28), 34)),
    (20.0, Keys([(17.0, (15.65, 7.75, 1.95), (14.08, 6.60, 1.48), 32), (19.1, (15.45, 7.60, 1.92), (14.08, 6.60, 1.50), 33),
                 (19.75, (14.75, 7.20, 1.92), (13.85, 6.30, 1.86), 40), (20.4, (14.72, 7.17, 1.92), (13.85, 6.30, 1.86), 40)])),
    (22.0, drift(20, 22, (4.70, 2.95, 1.58), (4.45, 3.00, 1.58), (5.70, 4.02, 1.50), (5.55, 4.02, 1.52), 36)),
    (26.0, s8),
    (29.5, drift(26, 29.5, (4.05, 1.95, 1.90), (4.00, 2.35, 1.80), (3.78, 4.30, 1.86), (3.76, 4.30, 1.62), 28, 32)),
    (31.2, drift(29.5, 31.2, (4.42, 3.62, 1.74), (4.36, 3.66, 1.72), (3.32, 4.36, 1.36), (3.32, 4.36, 1.36), 24)),
    (36.5, drift(31.2, 36.5, (1.70, 3.05, 1.90), (1.85, 3.18, 1.85), (3.36, 4.46, 1.26), (3.40, 4.48, 1.30), 28, 32)),
    (38.4, drift(36.5, 38.4, (2.45, 5.48, 1.30), (2.60, 5.52, 1.20), (3.48, 4.50, 1.18), (3.62, 4.55, 1.00), 22)),
    (41.5, s13),
    (44.2, drift(41.5, 44.2, (1.42, 5.45, 1.92), (1.36, 5.35, 1.88), (.86, 3.95, 1.58), (.82, 3.95, 1.55), 30, 32)),
    (47.0, one(44, (.712, 3.925, 1.408), (.50, 3.95, 1.394), 17)),
    (50.0, peek_in),
    (55.5, behind),
    (59.8, s20),
    (65.6, s21),
    (68.9, s22),
    (73.0, Keys([(68.9, (9.16, 5.22, F + .42), (10.70, 5.60, F + .36), 24), (71.4, (9.26, 5.22, F + .38), (10.70, 5.60, F + .33), 25),
                 (73.1, (9.62, 5.24, F + .30), (10.80, 5.68, F + .30), 29)])),
    (74.2, drift(73, 74.2, (12.25, 5.08, 1.62), (12.20, 5.10, 1.60), (11.05, 5.85, 1.12), (11.05, 5.85, 1.12), 29)),
    (75.6, drift(74.2, 75.6, (10.45, 5.05, 1.62), (10.50, 5.05, 1.62), (12.30, 6.55, 1.36), (12.30, 6.55, 1.36), 34)),
    (79.3, drift(75.6, 79.3, (12.55, 5.20, 1.66), (12.20, 5.25, 1.58), (11.10, 5.90, 1.14), (11.02, 5.82, 1.10), 28, 33)),
    (81.1, drift(79.3, 81.1, (10.52, 6.00, 1.66), (10.55, 6.00, 1.64), (11.16, 5.93, 1.08), (11.15, 5.93, 1.08), 27)),
    (85.1, drift(81.1, 85.1, (12.05, 5.45, 1.48), (11.98, 5.48, 1.44), (11.02, 5.82, 1.17), (11.02, 5.82, 1.16), 36, 40)),
    (90.1, drift(85.1, 87.5, (12.15, 5.58, 1.48), (12.25, 5.56, 1.48), (10.95, 5.78, 1.22), (10.98, 5.80, 1.24), 36)),
]


def film(t):
    for end, fn in SHOTS:
        if t < end:
            return fn(t)
    return SHOTS[-1][1](t)


# ------------------------------------------------------------------ what the two of them look at
def _c(name):
    return lambda t: A.chef_point_at(t, name)


def _b(t):
    return bunp(t) + V(0, 0, .05)


BUN_LOOK = [   # (from t, what, lens)
    (0, lambda t: A.hero_bowl(t)[0] + V(0, 0, .05), 18), (3.3, _c('face'), 18), (5.0, lambda t: A.HERO0 + V(-.1, -.02, .10), 16),
    (6.0, lambda t: V(3.25, 3.2, 1.75), 16), (6.8, _c('face'), 18), (8.5, lambda t: V(10.5, 5.8, 1.5), 22), (9.5, None, 18),
    (11.8, _c('face'), 22), (12.35, None, 18), (15.3, _c('face'), 20), (16.25, lambda t: V(14.35, 6.85, TOPZ), 18),
    (16.75, _c('face'), 18), (19.5, lambda t: A.fwd(45, 3) + A.chef_point_at(t, 'headtop') - V(0, 0, 1.3), 20),
    (20.0, lambda t: V(5.75, 4.02, 1.50), 18), (20.8, lambda t: V(A.tower_x(t) - 1.2, 4.28, 1.42), 18),
    (22.2, lambda t: A.chef_point_at(t, 'face') * .6 + V(A.tower_x(t) - 1.0, 4.1, 1.35) * .4, 18),
    (25.9, _c('hands'), 16), (27.0, _c('face'), 18), (29.75, lambda t: V(3.0, 4.3, .95), 18),
    (31.79, lambda t: V(3.4, 4.5, 1.4), 18), (35.0, _c('face'), 18), (37.3, lambda t: V(3.75, 4.62, .75), 18), (37.65, None, 18),
    (40.95, _c('face'), 18), (42.4, _c('face'), 18), (43.9, lambda t: V(8, 5.35, 1.35), 20),
    (46.8, lambda t: A.chef_point(A.guest_pose(t), 'face') - V(0, 0, .25), 44), (51.3, _c('hands'), 40),
    (52.6, lambda t: V(9.4, 5.62, .70), 62), (53.75, lambda t: V(10.4, 5.7, 1.2), 22), (55.95, lambda t: V(10.95, 5.85, 1.75), 17),
    (60.5, lambda t: V(11.0, 5.95, 1.9), 18), (64.6, lambda t: V(9.6, 5.9, 1.3), 18), (65.5, None, 20),
    (69.3, lambda t: V(10.80, 5.70, 1.15), 18), (70.0, lambda t: V(9.8, 6.4, .7), 18), (70.65, lambda t: V(11.5, 5.0, .7), 18),
    (71.1, lambda t: V(10.80, 5.70, 1.1), 18), (72.25, lambda t: V(10.84, 5.73, 1.2), 16),
    (78.45, _c('face'), 18), (85.3, lambda t: V(12.7, 6.75, 1.25), 20),
]
TOPZ = A.TOP
CHEF_LOOK = [
    (0, lambda t: A.hero_bowl(t)[0], 24), (6.0, lambda t: A.BUN_BY + V(0, 0, .05), 24), (6.7, None, 22),
    (10.4, lambda t: V(11.75, 6.45, TOPZ), 22), (15.4, lambda t: V(14.5, 6.85, TOPZ), 30), (15.8, None, 22),
    (16.6, _b, 24), (19.1, lambda t: V(14.6, 7.0, 2.35), 22), (20.0, lambda t: V(.55, 3.9, 1.3), 24), (21.5, _b, 26),
    (22.0, None, 22), (22.8, lambda t: V(A.tower_x(t) + .2 * math.sin(A.tower_lean(t) * A.DEG), 4.02, 1.50), 20),
    (25.95, lambda t: V(3.75, 4.12, 2.0), 20), (26.6, lambda t: V(3.75, 4.2, 1.62), 20), (27.5, _b, 22),
    (30.0, lambda t: _b(t) * .5 + V(3.1, 4.3, 1.0) * .5, 22), (31.8, lambda t: V(3.0, 4.28, 1.02), 22),
    (37.8, lambda t: V(3.55, 4.55, .5), 22), (38.5, _b, 22), (42.4, lambda t: A.BUN_IN + V(0, 0, .05), 24), (44.3, None, 22),
    (46.1, lambda t: A.TRAY_PREP, 24), (50.6, None, 22), (54.6, lambda t: V(11.2, 5.75, 1.9), 20), (55.1, lambda t: V(11.1, 5.95, 2.15), 18),
    (73.0, lambda t: A.tray(t)[0], 20), (74.4, lambda t: A.chef_point(A.guest_pose(t), 'face'), 24),
    (75.9, lambda t: A.tray(t)[0], 22), (77.6, lambda t: V(10.95, 5.35, F), 22), (78.7, _b, 24),
    (79.9, lambda t: V(10.5, 5.3, F) if t < 80.5 else V(12.2, 5.35, F), 24), (81.1, _b, 26),
    (85.2, lambda t: V(11.1, 5.9, 1.45), 22), (85.9, lambda t: A.chef_point(A.guest_pose(t), 'face'), 24),
]
CUTS = (20.0, 41.5)                  # the two places where the story itself jumps


def look(table, t, eye, ahead):
    """The aim, gliding from one thing to the next; None = straight ahead."""
    i = max(k for k, r in enumerate(table) if t >= r[0])

    def at(k):
        fn = table[k][1]
        v = (fn(t) - eye) if fn else ahead
        return v / max(1e-6, np.linalg.norm(v)), table[k][2]
    d, l = at(i)
    g = .32
    if i and t - table[i][0] < g and table[i][0] not in CUTS:
        d0, l0 = at(i - 1)
        u = smooth((t - table[i][0]) / g)
        d, l = d0 * (1 - u) + d * u, lerp(l0, l, u)
        if np.linalg.norm(d) < .2:
            d = d + V(0, 0, .3)
    return d / np.linalg.norm(d), l


def bun_eye(t):
    """The bun's eye: between its eyes, a little in front; spins with it when it rolls."""
    s = A.bun_state(t)
    if 47 <= t < 50.6 or 52.6 <= t < 53.3:       # through the crack, the same as the film sees it
        p, a, l = (peek_in if t < 51 else peek_out)(t)
        return p, a - p, V(0, 0, 1), l
    yaw = s['yaw']
    up = V(0, 0, 1)
    rolling = any(p[0] == 'roll' and p[1] < t < p[2] and p[2] < 20 for p in A.PLAN)
    ahead = A.fwd(yaw, 1) + V(0, 0, -.05)
    if rolling:                              # 天旋地转: over and over along the table (a little pulled out of it)
        Ry = A.rot(0, 0, yaw) @ A.rot(0, s['tilt'][1], 0)
        c = s['pos'] + Ry @ V(0, 0, A.R_BUN)
        return c + V(0, 0, .10), Ry @ V(1, 0, 0), Ry @ V(0, 0, 1), 16
    if A.CLEAN_T[0] < t < A.CLEAN_T[1]:
        c = s['pos'] + A.rot(0, 0, yaw) @ A.rot(0, s['tilt'][1], 0) @ V(0, 0, A.R_BUN)
        a = math.sin(2 * math.pi * 1.5 * t) * .16
        return c + V(0, 0, .07), A.fwd(yaw, 1) + V(0, 0, -.12), V(a, a, 1), 17
    z = .075 * max(s['sz'], .5)
    if not s['visible']:
        z += .22 * smooth((t - 34.0) / .6)
    eye = s['pos'] + V(0, 0, z)
    if A.TOSS < t < 85 and A.TL.IMPACT <= t < 82.2:
        eye = s['pos'] + (V(0, 0, .03) if t < 78.45 else A.fwd(A.LAND_YAW, -.03) + V(0, 0, .02))
    k = smooth((t - 83.0) / .3) * (1 - smooth((t - 84.9) / .25))
    if k > 0:                                    # back from his face a little, so the hand comes down on it in the picture
        w = eye - A.chef_point_at(t, 'face')
        eye = eye + k * (.26 * V(w[0], w[1], 0) / math.hypot(w[0], w[1]) + .09 * V(-w[1], w[0], 0) / math.hypot(w[0], w[1]) + V(0, 0, .03))
    d, l = look(BUN_LOOK, t, eye, ahead)
    if k > 0:
        d = d + k * V(0, 0, -.16)
        d = d / np.linalg.norm(d)
    off = .07 if t < 20.7 or t > 26 else .10
    if 42.3 < t < 53.78:
        eye = V(.60, 3.965, 1.40 if t < 46.6 else 1.452)
        if t > 46.6:
            eye = V(.79, 3.99, 1.470)
        off = .02
    if 72.3 < t < 78.45:
        up = A.fwd(A.LAND_YAW, -1)
    return eye + d * off * V(1, 1, .5), d, up, l


def chef_eye(t):
    p = A.chef_pose(t)
    W = A.chef_world(p)['head']
    eye = (W @ np.array([.05, 0, .16, 1]))[:3]
    ahead = W[:3, :3] @ V(1, 0, -.10)
    d, l = look(CHEF_LOOK, t, eye, ahead)
    if t < 38.5 and 36.55 < t < 37.15:       # shaking the flour off
        d = d + V(.25, -.25, 0) * math.sin(2 * math.pi * 7 * t) * window(t, 36.65, 37.0, .08)
    if 30.3 < t < 31.5:
        d = d + .22 * A.fwd(p['yaw'], 0, 1) * math.sin(2 * math.pi * 3.4 * (t - 30.3))
    up = V(0, 0, 1)
    if TL.SLIP < t < TL.PRESS + .4:
        up = V(0, 0, 1) - .6 * A.fwd(38, 1) * smooth((t - TL.SLIP) / .5)
    return eye + d / np.linalg.norm(d) * .115, d, up, l * .85


def free(t):
    """An example of the free view: from above, always round the two of them."""
    def mid(q):
        b, c = bunp(q), A.chef_pose(q)
        c = V(c['x'], c['y'], 1.3)
        k = .5 if np.linalg.norm(b[:2] - c[:2]) < 4 else .0
        return c * (1 - k) + V(b[0], b[1], 1.3) * k
    if t < 20:
        c = smoothed(mid, A.clamp(t, .56, 19.4), 1.1)
    elif t < 41.5:
        c = smoothed(mid, A.clamp(t, 20.6, 40.9), 1.1)
    else:
        c = smoothed(mid, max(t, 42.1), 1.1)
    a = math.radians(-65 + 2.1 * t + 175 * smooth((t - 56) / 16))
    r = 3.5 - .9 * window(t, 44, 46, 1) - .7 * smooth((t - 76) / 3)
    el = math.radians(40 - 6 * window(t, 56, 72, 2))
    return c + r * V(math.cos(el) * math.cos(a), math.cos(el) * math.sin(a), math.sin(el)), c - V(0, 0, .1), 28


def cam(t, view='film'):
    up = V(0, 0, 1)
    if view == 'film':
        pos, aim, lens = film(t)
    elif view == 'free':
        pos, aim, lens = free(t)
    else:
        pos, d, up, lens = (bun_eye if view == 'bun' else chef_eye)(t)
        aim = pos + np.asarray(d) / np.linalg.norm(d) * 1.2
    d = float(np.linalg.norm(aim - pos))
    f = 4.5 if d < 1.0 else 6.3 if d < 3 else 9.0
    return dict(pos=pos, aim=aim, lens=lens, up=up, focus=d, fstop=f if view == 'film' else 16.0)


def cam_vel(t, view='film', dt=1 / 48):
    a, b = cam(max(0.0, t - dt), view)['pos'], cam(t + dt, view)['pos']
    v = (b - a) / (2 * dt)
    return v if np.linalg.norm(v) < 25 else v * 0      # (a cut)


if __name__ == '__main__':
    for view in ('film', 'bun', 'chef', 'free'):
        m = 0
        for i in range(TL.NFRAMES):
            c = cam(i / 24, view)
            assert np.isfinite(c['pos']).all() and np.isfinite(c['aim']).all() and c['lens'] > 5, (view, i / 24)
            m = max(m, np.linalg.norm(cam_vel(i / 24, view)))
        print(view, 'ok', round(m, 1))
