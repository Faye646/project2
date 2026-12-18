"""《包子时间》预演: the one camera, 60 s without a cut (pure Python + numpy).

Each shot is a piece: keyed moves (smooth Hermite through (time, position, aim, lens) keys) or worked-out moves
(the orbit round the frozen chef, following the bun along its own way, leading the chef to the door); neighbouring
pieces overlap by a short blend, so the move never jumps. cam(t) gives position, aim point, lens (mm), roll,
focus distance and f-stop.
"""
import math

import numpy as np

import bt_anim as A
import bt_timeline as TL


def V(*a):
    return np.array(a, float)


class Keys:
    """Hermite through keys [(t, pos, aim, lens)]: velocity from the neighbours (Catmull-Rom in time)."""

    def __init__(self, keys):
        self.k = [(t, V(*p), V(*a), float(l)) for t, p, a, l in keys]

    def _h(self, t, idx):
        k = self.k
        if t <= k[0][0]:
            return k[0][idx]
        if t >= k[-1][0]:
            return k[-1][idx]
        for i in range(len(k) - 1):
            if k[i][0] <= t <= k[i + 1][0]:
                break
        t0, t1 = k[i][0], k[i + 1][0]
        p0, p1 = k[i][idx], k[i + 1][idx]
        dt = t1 - t0
        m0 = (k[i + 1][idx] - k[i - 1][idx]) / (k[i + 1][0] - k[i - 1][0]) if i > 0 else (p1 - p0) / dt * 0.0
        m1 = (k[i + 2][idx] - k[i][idx]) / (k[i + 2][0] - k[i][0]) if i + 2 < len(k) else (p1 - p0) / dt * 0.0
        if i == 0:
            m0 = (p1 - p0) / dt * 0.5
        if i + 2 >= len(k):
            m1 = (p1 - p0) / dt * 0.5
        s = (t - t0) / dt
        h00, h10, h01, h11 = 2 * s ** 3 - 3 * s ** 2 + 1, s ** 3 - 2 * s ** 2 + s, -2 * s ** 3 + 3 * s ** 2, s ** 3 - s ** 2
        return h00 * p0 + h10 * dt * m0 + h01 * p1 + h11 * dt * m1

    def __call__(self, t):
        return self._h(t, 1), self._h(t, 2), float(self._h(t, 3))


def lagged(fn, t, lag, up, back=0.0, lead=0.05):
    """Follow a moving point along the way it took: behind it by `lag` seconds, `up` above it."""
    p_now = fn(t)
    p_was = fn(t - lag)
    d = p_now - p_was
    d[2] = 0
    n = np.linalg.norm(d)
    d = d / n if n > 1e-6 else np.zeros(3)
    pos = p_was + V(0, 0, up) - d * back
    p_next = fn(t + lead)
    return pos, p_now * 0.6 + p_next * 0.4


def bun_eye(t):
    s = A.bun_state(t)
    return s['pos'] + V(0, 0, 0.07)


def chef_head(t):
    return A.chef_point_at(t, 'face')


# ------------------------------------------------------------------ the shots
# 1  0:00-0:05  黑底缓慢前推，穿过色点，从蓝门帘的缝钻进店
# 2  0:05-0:10  贴桌面高度横移跟拍；厨师冲进厨房时甩过去
SHOT12 = Keys([
    (0.00, (7.80, -1.40, 2.55), (7.85, 5.0, 1.55), 26),
    (2.20, (7.80, 1.65, 2.30), (7.85, 5.5, 1.62), 27),
    (4.30, (7.80, 4.55, 1.95), (7.90, 6.4, 1.72), 28),
    (4.62, (7.82, 5.05, 1.78), (7.05, 6.30, 1.62), 28),
    # 2  0:05-0:10: into the kitchen: through the doorway at the chef at the sink, round to his back (the bun on it)
    (5.00, (6.95, 5.35, 1.74), (5.00, 5.85, 1.48), 28),
    (5.35, (5.85, 4.95, 1.76), (3.90, 5.20, 1.42), 28),
    (5.70, (4.75, 4.32, 1.78), (3.82, 5.22, 1.40), 28),
    (6.00, (4.12, 4.03, 1.80), (3.80, 5.25, 1.40), 28),
    (6.30, (4.02, 3.98, 1.80), (3.95, 5.15, 1.40), 28),
    # he turns and walks out; the camera falls in behind him, the bun riding on his back
    (6.65, (4.05, 4.00, 1.78), (4.60, 5.00, 1.42), 28),
    (7.05, (4.35, 4.18, 1.74), (5.60, 5.05, 1.42), 28),
    (7.45, (5.10, 4.52, 1.68), (6.50, 5.25, 1.42), 28),
    (7.85, (5.95, 4.92, 1.62), (7.50, 5.50, 1.42), 28),
    (8.25, (6.78, 5.36, 1.55), (8.50, 5.62, 1.42), 28),
    (8.65, (7.55, 5.47, 1.48), (9.60, 5.68, 1.40), 28),
    # under the passage's 门帘 (its hem is at 1.41), then up on his right as he stops: the bun springs off his back
    (8.95, (8.20, 5.50, 1.33), (10.10, 5.72, 1.36), 28),
    (9.20, (8.86, 5.46, 1.26), (10.60, 5.85, 1.36), 28),
    (9.48, (9.75, 5.32, 1.38), (11.10, 6.00, 1.45), 28),
    (9.78, (10.80, 5.22, 1.52), (11.35, 6.15, 1.52), 28),
    (10.02, (11.62, 5.18, 1.64), (11.45, 6.30, 1.58), 28),
])

# 3  0:10-0:16  沿包子的抛物线飞，每次落地轻轻一震
SHOT3 = Keys([
    (10.02, (11.62, 5.18, 1.64), (11.45, 6.30, 1.58), 28),          # on his right: the bun springs off his back
    (10.20, (12.30, 5.20, 1.72), (11.85, 6.45, 1.62), 28),          # up a little: its leap stays in
    (TL.T1_LAND, (13.10, 5.28, 1.78), (11.80, 6.55, 1.55), 28),      # the chef on the left, the bun lands right
    (10.85, (13.30, 5.32, 1.80), (11.75, 6.55, 1.58), 28),           # 厨师僵住，头上冒出问号
    (11.40, (13.20, 5.45, 1.72), (11.80, 6.70, 1.45), 28),
    (TL.beat(12), (12.75, 5.85, 1.65), (11.85, 7.00, 1.40), 28),
    (12.42, (12.55, 7.70, 2.00), (11.50, 9.10, 1.40), 28),
    (TL.T2_LAND, (12.15, 9.95, 1.60), (11.40, 9.30, 1.28), 28),
    (13.20, (12.20, 10.00, 1.60), (11.50, 9.20, 1.32), 28),
    (13.62, (13.10, 10.45, 1.95), (14.10, 9.60, 1.42), 28),
    (TL.T3_LAND, (13.75, 10.45, 1.60), (14.40, 9.62, 1.28), 28),
    (14.22, (14.40, 9.70, 1.95), (14.60, 7.60, 1.38), 28),
    (TL.T4_LAND, (15.45, 8.25, 1.62), (14.62, 7.15, 1.28), 28),
    (14.95, (15.50, 8.30, 1.60), (14.2, 7.6, 1.42), 28),
    (TL.beat(17), (15.40, 8.10, 1.62), (14.4, 7.0, 1.30), 28),
])

# 4  0:16-0:21  跟包子飞进厨房，掠过灶台，停在案台边
# 5  0:21-0:25  快速推近厨师，然后定住
SHOT45 = Keys([
    (15.05, (15.40, 8.10, 1.62), (14.5, 7.0, 1.35), 28),
    (15.35, (14.60, 7.10, 1.75), (13.0, 6.2, 1.20), 28),
    (15.64, (13.50, 6.15, 1.45), (11.7, 5.5, 0.60), 28),
    (15.95, (12.20, 5.50, 1.20), (10.0, 5.55, 0.90), 28),
    (16.23, (10.30, 5.52, 1.15), (8.2, 5.6, 0.60), 28),
    (16.55, (8.40, 5.55, 1.15), (6.6, 4.4, 1.20), 28),
    (16.82, (7.35, 5.55, 1.40), (5.9, 3.1, 1.25), 28),
    (17.12, (6.25, 5.00, 1.72), (4.2, 4.7, 1.80), 28),
    (17.41, (3.95, 4.95, 1.70), (2.5, 5.85, 1.42), 28),
    (17.70, (3.10, 4.75, 1.85), (1.5, 5.0, 1.50), 28),
    (18.00, (2.15, 3.90, 1.75), (1.0, 4.4, 1.30), 28),
    (18.30, (2.75, 2.55, 1.65), (3.25, 3.55, 1.45), 30),
    (18.60, (4.20, 1.85, 1.60), (3.35, 3.50, 1.40), 30),
    (20.95, (4.18, 1.88, 1.60), (3.25, 3.55, 1.40), 30),
    (21.55, (4.05, 4.40, 1.66), (2.80, 3.95, 1.28), 26),     # the sack and the bun in front, the chef, the pot, the rack
    (24.30, (4.00, 4.42, 1.64), (2.80, 4.00, 1.25), 26),
    (25.00, (4.00, 4.42, 1.64), (2.75, 4.02, 1.30), 26),
])

ORBIT_C = V(2.62, 4.00, 1.32)        # round the chef in mid-air
ORBIT_P0 = V(4.00, 4.42, 1.64)       # from where shot 5 holds; round anticlockwise, ending south of him
ORBIT_A0 = math.degrees(math.atan2(ORBIT_P0[1] - ORBIT_C[1], ORBIT_P0[0] - ORBIT_C[0]))
ORBIT_R0 = math.hypot(ORBIT_P0[0] - ORBIT_C[0], ORBIT_P0[1] - ORBIT_C[1])
ORBIT_T = (25.0, 29.8)


def orbit(t):
    u = A.smooth((t - ORBIT_T[0]) / (ORBIT_T[1] - ORBIT_T[0]))
    a = math.radians(ORBIT_A0 + 270 * u)
    k = A.smooth(u / 0.35)
    bump = math.exp(-((u - 0.39) / 0.12) ** 2)       # up and out over the rack and the bowls in the air
    r = A.lerp(ORBIT_R0, 1.35, k) - 0.05 * math.sin(math.pi * u) + 0.35 * bump
    z = A.lerp(ORBIT_P0[2], 1.62, k) + 0.20 * math.sin(math.pi * u) - 0.10 * math.sin(2 * math.pi * u) + 0.35 * bump
    pos = ORBIT_C + V(r * math.cos(a), r * math.sin(a), z - ORBIT_C[2])
    aim = ORBIT_C + V(0, 0, 0.05)
    aim0 = V(2.75, 4.02, 1.30)
    return pos, aim0 * (1 - k) + aim * k, A.lerp(26.0, 28.0, k)


# 6 (end)  再一头扎进面粉云 ; 7  0:31-0:39  跟包子在静止的空间里穿行

SHOT7C = Keys([          # on the lid; to the rack, facing the frozen chef; the second press
    (37.52, (2.20, 2.70, 1.90), (0.60, 3.05, 1.45), 30),
    (37.90, (1.50, 2.70, 1.70), (0.70, 3.20, 1.45), 30),
    (38.40, (1.25, 3.95, 1.52), (2.00, 4.80, 1.38), 30),
    (38.75, (1.22, 3.92, 1.50), (2.00, 4.75, 1.36), 30),
    # 8  0:39-0:43  急速拉回厨师身后
    (39.00, (1.40, 3.78, 1.52), (2.10, 4.70, 1.20), 30),
    (39.55, (3.35, 3.05, 1.62), (2.30, 4.55, 0.85), 28),
    (40.30, (3.55, 3.18, 1.60), (2.25, 4.70, 0.90), 28),
    (42.00, (3.62, 3.25, 1.62), (2.20, 4.62, 1.00), 28),
    # up and over to the steamer
    (42.70, (2.60, 3.70, 2.55), (1.10, 3.95, 1.30), 30),
    (43.20, (0.64, 3.96, 3.25), (0.55, 3.95, 1.30), 32),
    # 9  0:43-0:50  从蒸笼正上方慢慢下降，穿过蒸汽
    (45.00, (0.64, 3.96, 2.70), (0.55, 3.95, 1.30), 32),
    (47.50, (0.66, 3.96, 2.00), (0.55, 3.95, 1.30), 32),
    (50.30, (0.60, 3.93, 1.92), (0.50, 3.92, 1.33), 32),
])


def slow_orbit(t):
    """10  0:50-0:53  in the slow motion, a quarter turn round the steamer, from overhead down to the side."""
    u = A.smooth((t - 50.3) / (52.1 - 50.3))
    elev = math.radians(lerpf(80, 32, u))
    azim = math.radians(lerpf(5, 95, u))
    r = lerpf(0.60, 0.95, u)
    b = V(*A.bun_state(t)['pos'])
    k = A.smooth(u / 0.25)
    c = V(0.50, 3.92, 1.33) * (1 - k) + (b + V(0, 0, 0.02)) * k     # from the steamer round onto the bun
    pos = c + V(r * math.cos(elev) * math.cos(azim), r * math.cos(elev) * math.sin(azim), r * math.sin(elev))
    aim = c + V(0.10 * u, 0.0, 0.08 * u)
    return pos, aim, 32.0


def lerpf(a, b, u):
    return a + (b - a) * u


SHOT10B = Keys([
    (52.10, tuple(slow_orbit(52.1)[0]), tuple(slow_orbit(52.1)[1]), 32),
    (52.80, (1.35, 5.00, 1.70), (0.95, 3.95, 1.45), 30),
    (53.05, (1.95, 4.72, 1.72), (1.25, 4.00, 1.50), 30),
])


_WALK = next(m for m in A.CHEF_MOVES if abs(m[0] - 53.0) < 1e-6)     # the walk to the door
_P11 = A.Path(list(_WALK[2]) + [(7.85, 4.70), (7.86, 4.00), (7.86, 3.00), (7.86, 2.00)])
_L11 = A._PATHS[A.CHEF_MOVES.index(_WALK)].length


def lead11(t):
    """11  0:53-0:56  跟着两人退到门口: backing up ahead of them along their own way, round into the door and
    out under the 门帘 (ducking its hem), stopping outside to watch him part it."""
    x, y, yaw, v, s = A.chef_root(t)
    if t >= _WALK[1]:
        s = _L11
    lead = A.lerp(0.9, 1.85, A.smooth((t - 53.0) / 0.6))
    p = _P11.at((s + lead) / _P11.length)
    z = 1.72 - 0.20 * math.exp(-((p[1] - 5.1) / 0.22) ** 2) * (6.9 < p[0] < 8.7)
    face = A.chef_point_at(t, 'face')
    return V(p[0], p[1], z), face + V(0, 0, 0.03), 28.0


SHOT11B = Keys([
    # 12  0:56-1:00  一路后退升高，飞出门、越过店顶
    (55.70, tuple(lead11(55.70)[0]), tuple(lead11(55.70)[1]), 28),
    (56.20, (7.90, 3.25, 1.78), (7.85, 5.00, 1.60), 28),
    (57.20, (9.20, 0.40, 3.90), (8.20, 5.40, 1.40), 30),
    (58.60, (13.50, -4.40, 7.80), (8.40, 5.70, 1.10), 34),
    (60.05, (19.00, -10.0, 12.6), (8.50, 5.90, 0.90), 38),
])


def follow7_(t):
    """7  low along the floor behind it; at its eye level under the stools and table 1 (their stretchers are
    0.12 m off the floor)."""
    x = bun_eye(t - 0.17)[0]
    under = A.smooth((x - 9.9) / 0.6) * (1 - A.smooth((x - 13.0) / 0.5))
    pos, aim = lagged(bun_eye, t, 0.17, 0.14 * (1 - under) + 0.005 * under, back=0.05)
    return pos, aim, 28.0


follow7 = follow7_
_F7 = follow7(34.55)
_F7a = follow7(32.85)
SHOT67 = Keys([          # 扎进面粉云: in over his arm onto the bun on his hand; the bowl; the floor; the sack
    (29.80, tuple(orbit(29.8)[0]), tuple(orbit(29.8)[1]), 28),
    (30.10, (2.00, 3.00, 1.60), (1.98, 4.40, 1.30), 30),
    (30.45, (1.25, 3.85, 1.50), (1.95, 4.55, 1.25), 30),
    (30.80, (1.32, 3.95, 1.40), (2.05, 4.60, 1.25), 30),
    (31.10, (1.48, 4.00, 1.12), (2.22, 4.62, 0.95), 30),
    (31.55, (1.72, 3.92, 0.80), (2.32, 4.45, 0.52), 30),
    (31.80, (2.00, 3.50, 1.55), (2.60, 4.30, 0.95), 30),
    (32.00, (2.70, 4.05, 1.90), (3.00, 4.30, 1.05), 30),
    (32.25, (3.50, 4.95, 1.30), (3.00, 4.30, 1.05), 30),
    (32.40, (3.58, 4.98, 1.25), (3.05, 4.32, 1.02), 30),
    (32.85, tuple(_F7a[0]), tuple(_F7a[1]), 28),
])
SHOT7B = Keys([          # up onto table 4 with it, round the table while it spins, to table 3; after its two leaps
    (34.55, tuple(_F7[0]), tuple(_F7[1]), 28),
    (34.80, (12.95, 6.45, 1.05), (14.2, 7.0, 1.30), 28),
    (35.00, (13.56, 6.39, 1.45), (14.46, 7.02, 1.30), 30),
    (35.25, (14.46, 5.92, 1.50), (14.46, 7.02, 1.30), 30),
    (35.50, (15.41, 6.47, 1.52), (14.40, 7.20, 1.30), 30),
    (35.66, (15.45, 8.20, 1.65), (14.30, 9.10, 1.35), 30),
    (35.82, (15.28, 9.07, 1.55), (14.25, 9.45, 1.30), 30),
    (36.06, (15.28, 9.83, 1.55), (14.25, 9.45, 1.30), 30),
    (36.30, (14.80, 10.40, 1.60), (14.20, 9.45, 1.33), 30),
    (36.55, (13.30, 8.60, 1.90), (10.8, 7.2, 1.60), 28),
    (36.90, (10.40, 6.15, 1.45), (8.3, 5.62, 0.70), 28),
    (37.06, (8.85, 5.62, 1.28), (5.5, 4.6, 1.60), 28),
    (37.25, (7.00, 5.20, 1.75), (3.6, 4.0, 1.85), 28),
    (37.52, (2.20, 2.70, 1.90), (0.60, 3.05, 1.45), 30),
])


PIECES = [   # (t0, t1, function): neighbours overlap; the blend runs over the overlap
    (-1.0, 10.12, SHOT12),
    (9.98, 15.30, SHOT3),
    (15.05, 25.05, SHOT45),
    (24.95, 29.85, orbit),
    (29.75, 32.90, SHOT67),
    (32.80, 34.62, follow7),
    (34.55, 37.60, SHOT7B),
    (37.52, 50.35, SHOT7C),
    (50.25, 52.15, slow_orbit),
    (52.05, 53.10, SHOT10B),
    (53.00, 55.80, lead11),
    (55.70, 61.00, SHOT11B),
]


def _raw(t):
    act = [(t0, t1, fn) for t0, t1, fn in PIECES if t0 <= t <= t1]
    if len(act) == 1:
        return act[0][2](t)
    (a0, a1, fa), (b0, b1, fb) = act[0], act[1]
    u = A.smooth((t - b0) / max(1e-6, a1 - b0))
    pa, aa, la = fa(t)
    pb, ab, lb = fb(t)
    return pa * (1 - u) + pb * u, aa * (1 - u) + ab * u, la * (1 - u) + lb * u


def shake(t):
    """每次落地轻轻一震: a small jolt as the bun lands, in shot 3 (and its first hops in 4)."""
    z = 0.0
    for tl in (TL.T1_LAND, TL.T2_LAND, TL.T3_LAND, TL.T4_LAND, TL.beat(18), TL.beat(19)):
        d = t - tl
        if 0 < d < 0.4:
            z += -0.016 * math.exp(-d / 0.07) * math.cos(2 * math.pi * 11 * d)
    return z


def cam(t):
    """dict(pos, aim, lens, roll, focus, fstop, up)."""
    pos, aim, lens = _raw(t)
    pos = pos + V(0, 0, shake(t))
    d = np.linalg.norm(aim - pos)
    # macro shots (the bun close up) get a shallow focus, the rest a deep one
    fstop = 4.0 if d < 1.2 else 5.6 if d < 3 else 8.0
    # straight down onto the steamer: say which way is up in the picture (the chef at the bottom)
    up = V(0, 0, 1)
    look = aim - pos
    if abs(look[2]) / max(1e-6, np.linalg.norm(look)) > 0.93:
        up = V(-1, 0, 0)
    return dict(pos=pos, aim=aim, lens=lens, roll=0.0, focus=d, fstop=fstop, up=up)


def cam_vel(t, dt=1 / 48):
    return (cam(t + dt)['pos'] - cam(t - dt)['pos']) / (2 * dt)
