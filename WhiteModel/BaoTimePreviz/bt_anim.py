"""《包子时间》预演: every moving thing's state at film time t, in plain Python (numpy), so the Blender layer only has
to apply it and the burn-ins can reuse it. Characters are blocking stand-ins: where they are, which way they face and
the big body poses — no acting beyond that.

Places (metres, Blender world, from WhiteModel/Shop2/SM_Shop2.blend — the 二级 shop): the kitchen x 0-6.8, y 0-6.3;
the 走廊 x 6.8-8.8, y 5.0-6.3 with the blue 门帘 on its street side (y = 5.0); the hall x 8.8-16.8, y 5.0-11.6; the
floor at z 0.45 everywhere.
"""
import math

import numpy as np

import bt_timeline as TL
from bt_rig import BUN_R, chef_point, chef_frame, chef_world, rot

F = 0.45                      # floor
TOP = 1.23                    # hall table tops
ANTAI = 1.29                  # 案台 top
STOVE = 1.25                  # the range's top
TABLES = {1: (11.95, 6.70), 2: (11.08, 9.30), 3: (14.19, 9.50), 4: (14.46, 6.95)}
LAND = {1: (12.18, 6.86), 2: (11.32, 9.48), 3: (14.42, 9.66), 4: (14.70, 7.10)}    # where the bun lands on each

P_T1 = (11.28, 6.12)          # the chef's corner of table 1 (he wipes it)
P_SINK = (3.78, 5.22)         # at the kitchen's 水池 (K_ShuiChi), facing it (+y): wringing the rag at the start
P_T2 = (11.68, 8.68)
P_T3 = (13.58, 8.88)
P_BOARD = (3.00, 3.45)        # at the 案台's left end, facing +x, chopping
P_LID = (1.25, 3.05)          # in front of the pot (锅, on wok 2)
P_STEAM = (1.25, 3.95)        # in front of the steamer (蒸笼, on wok 3)
BOARD = (3.68, 3.45)          # the chopping board on the 案台
INCENSE = (3.62, 4.00)        # the incense on the 案台: the clock
SACK = (3.00, 4.30)           # the flour sack, on the floor by the chef
SACK_TOP = F + 0.55
RACK = (2.00, 4.95)           # the bowl rack (碗架), 0.7 x 0.3, two shelves
RACK_TOP = F + 0.92
STACK = (2.18, 4.95)          # the bowl stack on its top shelf
COUNTER_TOP = 1.38            # the back counter (K_Counter)
POT = (0.55, 3.05)            # the pot on wok 2 (the wok's rim is at 1.32)
POT_TOP = 1.32                # where its lid sits
LID_R = 0.27
STEAMER = (0.55, 3.95)        # the steamer on wok 3
STEAMER_R = 0.21
STEAMER_TOP = 1.44            # the steamer's rim (its lid sits here)
NOREN = (7.80, 5.00)          # the street door's 门帘 (its middle)
DOORSTEP = (7.85, 4.88)       # where the chef stands at the end
LAND_HIP = (2.40, 4.33)       # where his dive comes down
DIVE_YAW = math.degrees(math.atan2(LAND_HIP[1] - P_BOARD[1], LAND_HIP[0] - P_BOARD[0]))   # 124 deg

W_FRZ = TL.w_freeze()         # 24.15: the world time the freeze holds


# ================================================================== little helpers

def clamp(x, a=0.0, b=1.0):
    return a if x < a else b if x > b else x


def smooth(x):
    x = clamp(x)
    return x * x * (3 - 2 * x)


def smoother(x):
    x = clamp(x)
    return x * x * x * (x * (6 * x - 15) + 10)


def lerp(a, b, u):
    return a + (b - a) * u


def ramp(t, t0, t1):
    """0 before t0, 1 after t1, smooth in between."""
    return smooth((t - t0) / (t1 - t0)) if t1 > t0 else float(t >= t0)


def window(t, t0, t1, fin=0.15, fout=None):
    """1 inside [t0, t1], easing in and out over fin / fout seconds."""
    fout = fin if fout is None else fout
    return min(ramp(t, t0 - fin, t0), 1.0 - ramp(t, t1, t1 + fout))


def v3(p, z=None):
    p = np.asarray(p, float)
    if len(p) == 2:
        return np.array([p[0], p[1], F if z is None else z])
    return p.copy()


def yaw_to(a, b):
    return math.degrees(math.atan2(b[1] - a[1], b[0] - a[0]))


def wrap_near(a, ref):
    """Angle a (deg) moved by whole turns to lie within 180 of ref."""
    while a - ref > 180:
        a -= 360
    while a - ref < -180:
        a += 360
    return a


def lerp_angle(a, b, u):
    b = wrap_near(b, a)
    return a + (b - a) * u


class Path:
    """A smooth (Catmull-Rom) path through points, walked by arc length."""

    def __init__(self, pts, per=24):
        P = [np.array(p, float) for p in pts]
        if len(P) == 1:
            P = [P[0], P[0] + 1e-6]
        E = [2 * P[0] - P[1]] + P + [2 * P[-1] - P[-2]]
        d = []
        for i in range(1, len(E) - 2):
            p0, p1, p2, p3 = E[i - 1], E[i], E[i + 1], E[i + 2]
            for k in range(per):
                u = k / per
                d.append(0.5 * ((2 * p1) + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u
                                + (-p0 + 3 * p1 - 3 * p2 + p3) * u ** 3))
        d.append(P[-1])
        self.d = np.array(d)
        seg = np.linalg.norm(np.diff(self.d, axis=0), axis=1)
        self.s = np.concatenate([[0], np.cumsum(seg)])
        self.length = float(self.s[-1])

    def at(self, u):
        """Point at fraction u (0..1) of the length."""
        L = clamp(u) * self.length
        i = int(np.searchsorted(self.s, L, side='right') - 1)
        i = min(max(i, 0), len(self.d) - 2)
        f = (L - self.s[i]) / max(1e-9, self.s[i + 1] - self.s[i])
        return self.d[i] * (1 - f) + self.d[i + 1] * f

    def tangent(self, u):
        a, b = self.at(u - 0.01), self.at(u + 0.01)
        v = b - a
        n = np.linalg.norm(v)
        return v / n if n > 1e-9 else np.array([1.0, 0, 0][:len(v)])


def profile(u, kind):
    """Fraction of the way walked at fraction u of the time."""
    if kind == 'zip':                 # off like a shot, a short skid at the end
        return 1 - (1 - clamp(u)) ** 2.2 if u < 1 else 1.0
    if kind in ('run', 'stroll'):        # stroll: the same trapezoid, a shorter speed-up (an even walking pace)
        a = 0.18 if kind == 'run' else 0.14
        u = clamp(u)
        # accelerate, cruise, decelerate (trapezoid speed)
        if u < a:
            return (u * u / (2 * a)) / (1 - a)
        if u > 1 - a:
            return 1 - ((1 - u) ** 2 / (2 * a)) / (1 - a)
        return (u - a / 2) / (1 - a)
    return smooth(u)


# ================================================================== the chef: where he is

KITCHEN_IN = [(7.8, 5.60), (6.6, 5.20), (4.6, 4.78), (3.4, 4.80), (2.55, 4.58), (1.9, 3.80)]   # corridor -> range
KITCHEN_OUT = [(2.55, 3.92), (2.52, 4.56), (3.3, 4.86), (4.6, 4.80), (6.6, 5.30), (7.8, 5.60)]  # board -> corridor
CHEF_MOVES = [   # (t0, t1, waypoints, speed profile, yaw at the start, yaw at the end)
    # 0:05-0:10 out of the kitchen with the rag (the bun on his back): the sink, the lane, the corridor, table 1
    (6.00, 10.0, [P_SINK, (4.4, 4.98), (5.6, 5.02), (6.6, 5.30), (7.8, 5.60), (8.8, 5.62), (10.2, 5.75), P_T1],
     'stroll', 90, 41),
    (12.12, 12.66, [P_T1, (10.72, 6.42), (10.62, 7.95), (11.4, 8.12), P_T2], 'run', 41, 135),
    (13.35, 14.20, [P_T2, (12.4, 8.05), (13.1, 8.12), P_T3], 'run', 135, 45),
    (15.10, 17.45, [P_T3, (12.8, 8.0), (10.6, 7.85), (9.9, 6.4), (8.8, 5.62)] + KITCHEN_OUT[::-1] + [P_BOARD],
     'run', 214, 0),
    (43.25, 44.10, [(2.36, 4.45), (1.85, 4.25), P_STEAM], 'walk', -164.6, 180),
    (53.00, 55.20, [P_STEAM, (2.4, 4.62), (3.4, 4.84), (5.0, 4.88), (6.6, 5.30), (7.55, 5.58), (7.85, 5.32)],
     'walk', 180, -90),
    (55.50, 56.20, [(7.85, 5.32), DOORSTEP], 'walk', -90, -90),
]
_PATHS = [Path(m[2]) for m in CHEF_MOVES]

CHEF_HOLD_YAW = [   # (t, yaw) while standing: turns ease over ~0.2 s
    (0.0, 90), (10.0, 41), (12.66, 135), (14.20, 45), (14.42, -62), (14.95, -62),
    (15.05, 214), (17.45, 0),
    (20.45, 0), (21.95, 0), (22.25, 189), (23.40, 189), (23.52, DIVE_YAW),
]


def _hold_yaw(t, keys):
    y = keys[0][1]
    for (ta, ya), (tb, yb) in zip(keys, keys[1:]):
        if t >= tb:
            y = yb
            continue
        if t > ta:
            span = min(0.25, tb - ta)
            u = smooth((t - (tb - span)) / span) if t > tb - span else 0.0
            y = lerp_angle(ya, yb, u)
        break
    return y


def _prof(kind):
    return 'smooth' if kind == 'walk' else kind


def chef_root(t):
    """(x, y, yaw, speed, distance along the current move) of the standing / moving chef at film time t (the dive,
    the floor and getting up are chef_pose's own)."""
    for (t0, t1, pts, kind, yaw_start, yaw_end), path in zip(CHEF_MOVES, _PATHS):
        if t0 <= t <= t1:
            u = (t - t0) / (t1 - t0)
            k = _prof(kind)
            s = profile(u, k)
            p = path.at(s)
            tan = path.tangent(s)
            yaw_move = math.degrees(math.atan2(tan[1], tan[0]))
            # ease the facing in from where he stood and out to where he ends
            yaw = lerp_angle(yaw_start, yaw_move, smooth(u / 0.12))
            yaw = lerp_angle(yaw, yaw_end, smooth((u - 0.85) / 0.15))
            ds = (profile(min(1, u + 0.01), k) - profile(max(0, u - 0.01), k)) / 0.02 * path.length / (t1 - t0)
            return p[0], p[1], yaw, ds, s * path.length
    return (*_pos_at_rest(t), _yaw_at_rest(t), 0.0, 0.0)


def _pos_at_rest(t):
    last = tuple(CHEF_MOVES[0][2][0])
    for (t0, t1, pts, kind, ys, ye), path in zip(CHEF_MOVES, _PATHS):
        if t >= t1:
            last = tuple(pts[-1])
        elif t < t0:
            break
    return last


def _yaw_at_rest(t):
    if t < 23.6:
        return _hold_yaw(t, CHEF_HOLD_YAW)
    if t < 53.0:
        return 180.0
    return -90.0


# ================================================================== the chef: how he stands

CHEF_REST = dict(x=0.0, y=0.0, z=0.0, yaw=0.0, hip_side=0.0, hip_lean=0.0, hip_twist=0.0, chest=0.0,
                 head_roll=0.0, head_pitch=0.0, head_yaw=0.0,
                 armL_fwd=6.0, armL_out=9.0, armL_twist=0.0, elbowL=14.0,
                 armR_fwd=6.0, armR_out=9.0, armR_twist=0.0, elbowR=14.0,
                 legL_fwd=0.0, legL_out=3.0, kneeL=0.0, legR_fwd=0.0, legR_out=3.0, kneeR=0.0,
                 ribbon=8.0, rag=0.0, knife=0.0)


def blend(p, q, w):
    """Move pose p toward the values in q by weight w (in place)."""
    if w <= 0:
        return p
    for k, v in q.items():
        if k in ('yaw', 'head_yaw'):
            p[k] = lerp_angle(p[k], v, w)
        else:
            p[k] = lerp(p[k], v, w)
    return p


def act_wring(t):
    """Wringing the rag out over the sink: both hands in front, twisting against each other."""
    a = 2 * math.pi * 1.7 * t
    return dict(chest=20, head_pitch=26, armL_fwd=50, armR_fwd=50, armL_out=-4, armR_out=-4, elbowL=74, elbowR=74,
                armL_twist=38 * math.sin(a), armR_twist=-38 * math.sin(a), hip_twist=3 * math.sin(a))


def act_wipe(t, f=2.6, lean=26):
    a = 2 * math.pi * f * t
    return dict(chest=lean, head_pitch=22, armR_fwd=58 + 16 * math.sin(a), armR_out=18 + 16 * math.cos(a),
                elbowR=48 + 14 * math.sin(a + 1.0), armL_fwd=40, armL_out=14, elbowL=30, hip_twist=6 * math.sin(a))


CHOPS = [17.70, 18.29, TL.beat(23.5), TL.beat(24.5), TL.beat(25.5)]   # knife strikes


def knife_lift(t):
    """1 with the knife raised, 0 at each strike."""
    v = 1.0
    for c in CHOPS:
        d = t - c
        if -0.09 < d <= 0:
            v = min(v, 1 + d / 0.09)          # down fast
        elif 0 < d < 0.24:
            v = min(v, smooth(d / 0.24))      # up again
    return v


def act_chop(t):
    k = knife_lift(t)
    return dict(chest=16, head_pitch=26, armR_fwd=40 + 22 * k, armR_out=12, elbowR=55 + 55 * k,
                armL_fwd=36, armL_out=6, elbowL=62, knife=1.0)


def act_press_lid():
    return dict(chest=34, head_pitch=24, armR_fwd=70, armR_out=10, elbowR=12, armL_fwd=70, armL_out=10, elbowL=12)


def act_shock(t, t0):
    j = 4 * math.exp(-(t - t0) / 0.08) * math.sin(2 * math.pi * 14 * (t - t0)) if t > t0 else 0
    return dict(chest=-9 + j, head_pitch=-12, armR_fwd=28, armR_out=34, elbowR=78, armL_fwd=28, armL_out=34,
                elbowL=78, hip_side=j * 0.5)


def act_slump():
    return dict(chest=24, head_pitch=34, armR_fwd=3, armR_out=3, elbowR=6, armL_fwd=3, armL_out=3, elbowL=6)


def act_flail(t):
    a = 2 * math.pi * 3.2 * t
    return dict(chest=-6 + 5 * math.sin(2 * a), head_yaw=18 * math.sin(1.3 * a), head_pitch=-4,
                armL_fwd=105 + 35 * math.sin(a), armR_fwd=105 + 35 * math.sin(a + math.pi), armL_out=18,
                armR_out=18, elbowL=85, elbowR=85)


def act_alarm():
    return dict(chest=-8, head_pitch=-8, armL_out=42, armL_fwd=34, elbowL=95, armR_out=42, armR_fwd=34, elbowR=95)


def act_crouch():
    return dict(z=-0.10, chest=34, kneeL=58, kneeR=58, legL_fwd=34, legR_fwd=34, armL_fwd=-34, armR_fwd=-34,
                elbowL=20, elbowR=20, head_pitch=-20)


def dive(tau):
    """The dive, tau seconds after take-off (world time): its hip's way, height and the body's pitch."""
    T = 0.77
    u = clamp(tau / T)
    d = np.array([LAND_HIP[0] - P_BOARD[0], LAND_HIP[1] - P_BOARD[1]])
    xy = np.array(P_BOARD) + d * u
    # hip height above the floor: 0.60 (crouched) up to ~0.95, down to 0.17 lying
    h = lerp(0.60, 0.17, u) + 4 * 0.48 * u * (1 - u)
    lean = lerp(32, 90, smooth(u / 0.35))
    pose = dict(hip_lean=lean, chest=0, head_pitch=-62 * smooth(u / 0.3), armL_fwd=lerp(40, 168, smooth(u / 0.25)),
                armR_fwd=lerp(40, 168, smooth(u / 0.25)), armL_out=10, armR_out=10, elbowL=8, elbowR=8,
                legL_fwd=lerp(30, -12, smooth(u / 0.3)), legR_fwd=lerp(30, -20, smooth(u / 0.3)), kneeL=lerp(50, 25, u),
                kneeR=lerp(50, 35, u), ribbon=lerp(10, 58, smooth(u / 0.3)))
    return xy, h, pose


def lying(t):
    """Belly-down on the floor after the dive (t: film seconds since it landed)."""
    xy = np.array(LAND_HIP)
    bounce = 0.04 * math.exp(-t / 0.05) * abs(math.sin(2 * math.pi * 6 * t))
    return xy, 0.17 + bounce, dict(hip_lean=90, head_pitch=-40, armL_fwd=165, armR_fwd=165, armL_out=14, armR_out=14,
                                   elbowL=10, elbowR=10, legL_fwd=-6, legR_fwd=-8, kneeL=14, kneeR=18, ribbon=20)


SIT = dict(hip_lean=-8, chest=10, legL_fwd=84, legR_fwd=80, kneeL=22, kneeR=30, legL_out=10, legR_out=10,
           armL_fwd=-28, armR_fwd=-28, armL_out=22, armR_out=22, elbowL=6, elbowR=6, ribbon=10)


def chef_pose(t):
    """The chef's full pose dict at film time t; its root z is in the world (the floor is at F)."""
    p = _chef_pose(t)
    p['z'] += F
    return p


def _chef_pose(t):
    p = dict(CHEF_REST)
    w = TL.world(t)
    # --- the dive and the floor (world time keeps him in the air while time is frozen)
    if 23.68 <= w < 24.47 and t < 39.6:
        xy, h, q = dive(w - 23.70)
        blend(p, q, 1.0)
        p['x'], p['y'], p['yaw'] = xy[0], xy[1], DIVE_YAW
        p['z'] = h - 0.70
        p['sweat'] = 1.0
        p['rag'] = p['knife'] = 0.0
        return p
    if 39.4 <= t < 43.25:
        if t < 40.3:
            xy, h, q = lying(max(0.0, t - TL.FALL))
            blend(p, q, 1.0)
            p['x'], p['y'], p['yaw'], p['z'] = xy[0], xy[1], DIVE_YAW, h - 0.70
            p['sweat'] = 0.0
            return p
        # push up and sit back, look round, scratch the head, stand up
        xy_l, h_l, q_l = lying(1.0)
        u = smooth((t - 40.30) / 0.6)
        q = dict(CHEF_REST)
        blend(q, q_l, 1.0)
        blend(q, SIT, u)
        blend(p, q, 1.0)
        sit_xy = (2.36, 4.45)
        p['x'] = lerp(xy_l[0], sit_xy[0], u)
        p['y'] = lerp(xy_l[1], sit_xy[1], u)
        p['z'] = lerp(h_l - 0.70, 0.13 - 0.70, u)
        p['yaw'] = DIVE_YAW
        # looking: up at the rack, left (the 案台), right (the pot), at the hall
        hy = 0.0
        hp = -26 * window(t, 40.75, 41.25, 0.15)
        hy += 55 * window(t, 41.35, 41.70, 0.15) - 60 * window(t, 41.85, 42.20, 0.15)
        p['head_yaw'], p['head_pitch'] = hy, hp
        if t > 42.25:
            blend(p, dict(armR_fwd=150, armR_out=34, elbowR=118, head_roll=10), window(t, 42.35, 42.65, 0.12))
        # stand up 42.75 - 43.25
        u2 = smooth((t - 42.75) / 0.5)
        if u2 > 0:
            r = dict(CHEF_REST)
            r.update(x=p['x'], y=p['y'], yaw=p['yaw'])
            q2 = {k: p[k] for k in CHEF_REST}
            blend(q2, r, u2)
            q2['z'] = lerp(p['z'], 0.0, u2)
            q2['yaw'] = lerp_angle(DIVE_YAW, yaw_to((2.36, 4.45), STEAMER), smooth((t - 42.95) / 0.3))
            p.update(q2)
            p['head_yaw'] = lerp(p['head_yaw'], 20, window(t, 43.0, 43.25, 0.1))
        p['sweat'] = 0.0
        return p

    # --- standing, walking, running
    x, y, yaw, v, s = chef_root(t)
    p['x'], p['y'], p['yaw'] = x, y, yaw

    # wringing the rag out at the sink (the opening), then wiping the footprints on tables 1 and 2
    blend(p, act_wring(t), window(t, -1.0, 5.95, 0.18))
    blend(p, act_wipe(t, 4.0, 30), window(t, 10.95, 11.50, 0.12))
    blend(p, act_wipe(t, 4.4, 30), window(t, 12.72, 13.30, 0.12))
    # chopping at the board
    blend(p, act_chop(t), window(t, 17.48, 20.30, 0.12))
    # the bun lands on the clean table: he freezes, "?"
    blend(p, act_shock(t, TL.T1_LAND), window(t, TL.T1_LAND + 0.03, 10.88, 0.06))
    # raises the rag at table 3: too late; slumps
    blend(p, dict(armR_fwd=80, armR_out=20, elbowR=40, chest=18), window(t, 14.22, 14.40, 0.06))
    blend(p, act_slump(), window(t, 14.62, 14.98, 0.1))
    # the flour: coughing, flailing; the pot boils over; the rack is going
    blend(p, act_flail(t), window(t, 20.42, 21.95, 0.12))
    blend(p, dict(chest=-4, armL_out=30, armR_out=30, armL_fwd=40, armR_fwd=40, elbowL=70, elbowR=70),
          window(t, 22.05, 23.35, 0.15))
    blend(p, act_alarm(), window(t, 23.42, 23.55, 0.04))
    blend(p, act_crouch(), window(t, 23.56, 23.72, 0.05))

    # --- the steamer: lift the lid, squint, pick one, another; the pop; laugh; scoop it up
    if 44.0 <= t < 53.2:
        blend(p, dict(armR_fwd=88, armR_out=22, elbowR=30, chest=16), window(t, 44.18, 44.85, 0.15))
        blend(p, dict(chest=30, head_pitch=34), window(t, 45.0, 50.25, 0.3))
        for t0 in (46.35, 47.95):
            blend(p, dict(armL_fwd=72, armL_out=8, elbowL=40), window(t, t0, t0 + 0.25, 0.15))
            blend(p, dict(armL_fwd=72, armL_out=12, elbowL=118, chest=8, head_pitch=6), window(t, t0 + 0.32, t0 + 0.85, 0.15))
            blend(p, dict(head_yaw=14), window(t, t0 + 0.55, t0 + 0.8, 0.08))
            blend(p, dict(head_yaw=-14), window(t, t0 + 0.7, t0 + 0.85, 0.05))
        blend(p, dict(chest=36, head_pitch=40), window(t, 49.3, 50.25, 0.25))       # 眯着眼凑近
        # the pop: startled, in slow motion
        blend(p, dict(chest=-14, head_pitch=-6, armL_out=30, armR_out=30, armL_fwd=40, armR_fwd=40, elbowL=80,
                      elbowR=80), window(t, 50.45, 51.95, 0.5, 0.35))
        # laughing
        lt = t - 52.0
        blend(p, dict(chest=-10 + 4 * math.sin(2 * math.pi * 5 * lt), head_pitch=-24 + 5 * math.sin(2 * math.pi * 5 * lt),
                      armL_fwd=30, armR_fwd=30, armL_out=14, armR_out=14, elbowL=95, elbowR=95), window(t, 52.0, 52.55, 0.1))
        # scoop it up, hold it
        blend(p, dict(chest=24, armL_fwd=56, armR_fwd=56, armL_out=4, armR_out=4, elbowL=58, elbowR=58,
                      head_pitch=24), window(t, 52.62, 52.95, 0.1))
    if 52.9 <= t < 56.5:
        blend(p, dict(armL_fwd=46, armR_fwd=46, armL_out=2, armR_out=2, elbowL=88, elbowR=88, head_pitch=14),
              window(t, 52.95, 53.75, 0.12))
        # up onto the hair bun
        blend(p, dict(armL_fwd=165, armR_fwd=165, armL_out=26, armR_out=26, elbowL=104, elbowR=104, head_pitch=-6),
              window(t, 53.9, 54.35, 0.18))
        # parting the 门帘
        blend(p, dict(armR_fwd=112, armR_out=40, elbowR=22, head_pitch=-6), window(t, 55.18, 55.70, 0.12))
    if t >= 56.0:
        blend(p, dict(armL_out=48, armR_out=48, armL_fwd=26, armR_fwd=26, elbowL=22, elbowR=22, chest=-5,
                      head_pitch=-10), ramp(t, 56.1, 56.6))

    # --- legs and arms while moving
    if v > 0.15:
        stroll = 5.95 < t < 10.05           # the walk out of the kitchen: longer steps, a calmer swing
        stride = 1.25 if v > 3 else (1.35 if stroll else 0.95)
        ph = 2 * math.pi * s / stride
        a = clamp(v / 3.0) * (0.8 if stroll else 1.0)
        zip_ = clamp((v - 5.0) / 4.0)
        p['legL_fwd'] += 46 * a * math.sin(ph)
        p['legR_fwd'] -= 46 * a * math.sin(ph)
        p['kneeL'] += 60 * a * max(0.0, -math.sin(ph + 0.6))
        p['kneeR'] += 60 * a * max(0.0, math.sin(ph + 0.6))
        carry = window(t, 52.9, 55.2, 0.1)
        p['armL_fwd'] += (1 - carry) * -38 * a * math.sin(ph)
        p['armR_fwd'] += (1 - carry) * 38 * a * math.sin(ph)
        p['elbowL'] += (1 - carry) * 55 * a
        p['elbowR'] += (1 - carry) * 55 * a
        p['hip_lean'] += 10 * a + 18 * zip_
        p['z'] += 0.035 * a * abs(math.sin(ph))
        if zip_ > 0:     # a cartoon dash: arms flung back
            blend(p, dict(armL_fwd=-55, armR_fwd=-55, armL_out=14, armR_out=14, elbowL=20, elbowR=20), 0.8 * zip_)
        p['ribbon'] = 8 + 40 * a
    # the rag is in his right hand from the sink until he gives up at table 3
    p['rag'] = 1.0 if t < 15.1 else 0.0
    p['knife'] = 1.0 if 17.46 < t < 20.33 else 0.0
    p['sweat'] = window(t, 23.2, 23.7, 0.1)
    return p


def chef_point_at(t, name):
    return chef_point(chef_pose(t), name)


# ================================================================== the bun

class Hop:
    def __init__(self, t0, t1, p1, h=None, spin=0.0, face=None):
        self.t0, self.t1, self.p1, self.h, self.spin, self.face = t0, t1, p1, h, spin, face


# Everything the bun does, in order. 'p' positions are its bottom's middle (x, y, z). Attach names are chef points.
BUN_PLAN = [
    ('ride', 0.0, 10.00, 'back'),                             # stuck to his back from the sink to the hall
    ('hop', 10.00, TL.T1_LAND, (*LAND[1], TOP), 0.55),        # 蹦出来: off his back as he stops at table 1
    ('hop', TL.T1_LAND + 0.05, TL.T1_LAND + 0.22, (LAND[1][0] + 0.07, LAND[1][1] - 0.04, TOP), 0.05),
    ('hop', TL.T1_LAND + 0.26, TL.T1_LAND + 0.40, (LAND[1][0] + 0.12, LAND[1][1] + 0.05, TOP), 0.035),
    ('sit', TL.T1_LAND + 0.40, TL.beat(12), 'chef'),
    ('hop', TL.beat(12), TL.T2_LAND, (*LAND[2], TOP), 0.55),
    ('hop', TL.T2_LAND + 0.05, TL.T2_LAND + 0.20, (LAND[2][0] - 0.07, LAND[2][1] + 0.05, TOP), 0.05),
    ('sit', TL.T2_LAND + 0.20, 13.36, 'chef'),
    ('hop', 13.36, TL.T3_LAND, (*LAND[3], TOP), 0.50),
    ('hop', TL.T3_LAND + 0.04, TL.T3_LAND + 0.16, (LAND[3][0] + 0.06, LAND[3][1] - 0.05, TOP), 0.04),
    ('hop', 14.02, TL.T4_LAND, (*LAND[4], TOP), 0.45),
    ('hop', TL.T4_LAND + 0.04, TL.T4_LAND + 0.16, (LAND[4][0] - 0.05, LAND[4][1] - 0.06, TOP), 0.04),
    ('sit', TL.T4_LAND + 0.16, TL.beat(17), 'chef'),
    # after him to the kitchen: the hall floor, the corridor, the 案台's far end, over his head to the counter,
    # along the range (掠过灶台), back to the board
    ('hop', TL.beat(17), TL.beat(18), (11.90, 5.50, F), 0.55),
    ('hop', TL.beat(18), TL.beat(19), (8.20, 5.60, F), 0.50),
    ('hop', TL.beat(19), TL.beat(20), (6.00, 3.00, ANTAI), 0.50),
    ('hop', TL.beat(20), TL.beat(21), (2.45, 5.94, COUNTER_TOP), 0.60),
    ('hop', TL.beat(21), TL.beat(22), (0.98, 4.42, STOVE), 0.45),
    ('hop', TL.beat(22), TL.beat(23), (BOARD[0] + 0.02, BOARD[1] + 0.02, ANTAI + 0.04), 0.62),
    # 切—跳—切—跳
    ('hop', TL.beat(23.5) - 0.02, TL.beat(24), (BOARD[0] + 0.30, BOARD[1] + 0.26, ANTAI), 0.16),
    ('hop', TL.beat(24) + 0.10, TL.beat(24.5) - 0.06, (BOARD[0] + 0.04, BOARD[1] + 0.02, ANTAI + 0.04), 0.10),
    ('hop', TL.beat(24.5) - 0.02, TL.beat(25), (BOARD[0] + 0.26, BOARD[1] - 0.28, ANTAI), 0.18),
    ('hop', TL.beat(25) + 0.10, TL.beat(25.5) - 0.06, (BOARD[0] + 0.03, BOARD[1] - 0.02, ANTAI + 0.04), 0.10),
    ('hop', TL.beat(25.5) - 0.02, TL.BURST, (SACK[0], SACK[1], SACK_TOP - 0.10), 0.42),    # 一屁股坐进面粉袋
    ('hide', TL.BURST + 0.02, 23.48, (SACK[0], SACK[1], SACK_TOP - 0.16)),
    ('peek', 23.48, 23.74, (SACK[0], SACK[1], SACK_TOP - 0.02)),   # out of the flour
    ('press', 23.74, 24.26, (SACK[0], SACK[1], SACK_TOP - 0.02)),  # 按芽 (24.0): time stops
    ('sit', 24.26, 25.40, 'cam'),
    # the frozen world: up onto the frozen chef, along him, to his hands
    ('hop', 25.40, 25.95, 'chef_back'),
    ('ride', 25.95, 28.55, 'chef_back'),
    ('hop', 28.55, 29.05, 'chef_handL'),
    ('ride', 29.05, 30.70, 'chef_handL'),
    ('hop', 30.70, 31.02, 'bowl'),                              # 顶一下半空的碗
    ('hop', 31.06, 31.50, (2.30, 4.45, F), 0.18),
    ('hop', 31.70, 32.10, (SACK[0] - 0.02, SACK[1] - 0.02, SACK_TOP + 0.01), 0.35),
    ('press', 32.10, 32.40, (SACK[0] - 0.02, SACK[1] - 0.02, SACK_TOP + 0.01)),   # 拍一下面粉袋
    # 跳回大堂: low along the floor, the corridor, under stool 1-4 and table 1, round to table 4
    ('hop', 32.45, 32.70, (3.45, 4.66, F), 0.18),             # off the sack
    ('skim', 32.70, 34.62, [(3.45, 4.66, F), (5.0, 4.80, F), (6.6, 5.40, F),
                            (8.0, 5.62, F), (8.9, 5.64, F), (10.1, 6.15, F), (10.7, 6.70, F), (11.17, 6.70, F),
                            (11.95, 6.70, F), (12.73, 6.70, F), (13.2, 6.82, F)]),
    ('hop', 34.62, 35.00, (14.46, 7.02, TOP), 0.42),           # over the stool onto table 4
    ('spin', 35.00, 35.50, (14.46, 7.02, TOP), 2.0),
    ('hop', 35.50, 35.82, (14.25, 9.45, TOP), 0.40),
    ('spin', 35.82, 36.30, (14.25, 9.45, TOP), 2.0),
    # back to the kitchen in two leaps, onto the pot's lid
    ('hop', 36.30, 36.90, (8.30, 5.62, F), 0.95),
    ('hop', 36.90, 37.52, 'lid', 1.15),
    ('press', 37.52, 37.92, 'lid'),                             # 跳上锅盖把它按回去
    ('hop', 37.92, 38.42, (RACK[0] - 0.20, RACK[1], RACK_TOP), 0.40),   # 回到厨师面前
    ('press', 38.42, 38.78, (RACK[0] - 0.20, RACK[1], RACK_TOP)),       # 再按一下芽 (38.6)
    ('hop', 38.78, 39.15, (STEAMER[0], STEAMER[1], STEAMER_TOP + 0.08), 0.35),
    ('hide', 39.15, 44.10, 'steamer'),
    ('steamer', 44.10, 50.30, 'steamer'),                       # one of six, its sprout pressed flat
    ('pop', 50.30, 52.62, 'steamer'),
    ('carry', 52.62, 53.90, 'hands'),
    ('lift', 53.90, 54.35, 'headtop'),
    ('carry', 54.35, 60.10, 'headtop'),
]

STEAMER_RING = 0.125        # six buns in a ring in the steamer
BUN_SLOT = 2                # the bun hides in slot 2 (of 0..5)


def steamer_slot(k):
    a = math.radians(90 + 60 * k)
    return np.array([STEAMER[0] + STEAMER_RING * math.cos(a), STEAMER[1] + STEAMER_RING * math.sin(a),
                     STEAMER_TOP - 0.09])


def _bowl_target():
    # the lowest falling bowl at the freeze (the bun headbutts it)
    tr = bowls_state(30.95)[0]
    return np.array(tr[0]) - np.array([0, 0, 0.11])


def _resolve(target, t):
    """A plan target (a point, a chef point name, 'lid', 'steamer', 'bowl') as a world point at time t."""
    if isinstance(target, str):
        if target in ('back', 'headtop', 'hands', 'handL', 'handR'):
            return chef_point_at(t, target)
        if target == 'chef_back':
            return chef_point(chef_pose(t), 'back') + np.array([0, 0, 0.11])
        if target == 'chef_handL':
            return chef_point(chef_pose(t), 'handL') + np.array([0, 0, 0.05])
        if target == 'lid':
            return np.array(pot_lid(t)[0]) + np.array([0, 0, 0.035])
        if target == 'steamer':
            return steamer_slot(BUN_SLOT)
        if target == 'bowl':
            return _bowl_target()
        raise KeyError(target)
    return v3(target)


def bun_state(t):
    """dict: pos (bottom middle), yaw, sxy, sz, tilt (x, y deg), sprout (0 flat .. 1 .. 1.35 popped), arm (0..1 the
    right nub up at the sprout), visible, flour (0..1 dusted white)."""
    st = dict(pos=v3(SACK), yaw=0.0, sxy=1.0, sz=1.0, tilt=(0.0, 0.0), sprout=1.0, arm=0.0, visible=True,
              flour=1.0 if t > TL.BURST else 0.6)
    t_real = t
    for i, step in enumerate(BUN_PLAN):
        kind, t0, t1 = step[0], step[1], step[2]
        if t_real > t1 and i < len(BUN_PLAN) - 1:
            continue
        # between steps: hold where the next one starts
        t = max(t_real, t0)
        if kind == 'hide':
            p = _resolve(step[3], t)
            st.update(pos=p, visible=False)
        elif kind == 'peek':
            p = v3(step[3])
            u = smooth((t - t0) / 0.18)
            st.update(pos=p + np.array([0, 0, -0.10 * (1 - u)]), yaw=yaw_to(p, chef_root(t)[:2]))
        elif kind in ('ride', 'carry'):
            p = _resolve(step[3], t)
            if step[3] == 'back':
                p = p + np.array([0, 0, -0.06])
            pose = chef_pose(t)
            st.update(pos=p, yaw=pose['yaw'] + (180 if step[3] in ('back', 'chef_back') else 0))
            if step[3] == 'headtop':
                st['yaw'] = pose['yaw']
            if step[3] == 'chef_back':     # walking along the frozen chef: look round
                st['yaw'] = pose['yaw'] + 140 * math.sin(2 * math.pi * 0.35 * (t - t0))
        elif kind == 'lift':
            pa, pb = _resolve('hands', t), _resolve('headtop', t)
            u = smooth((t - t0) / (t1 - t0))
            st.update(pos=pa * (1 - u) + pb * u + np.array([0, 0, 0.12 * math.sin(math.pi * u)]),
                      yaw=chef_pose(t)['yaw'])
        elif kind == 'sit':
            p = _bun_end(i - 1)
            tgt = step[3]
            if tgt == 'chef':
                face = chef_point_at(t, 'face')
            else:
                face = chef_point_at(t, 'face')
            st.update(pos=p, yaw=yaw_to(p, face))
        elif kind == 'press':
            p = _resolve(step[3], t)
            u = (t - t0) / (t1 - t0)
            st.update(pos=p, arm=window(u, 0.15, 0.75, 0.15))
            if step[3] == 'lid':
                st['sz'] = 1 - 0.25 * window(u, 0.2, 0.6, 0.15)
                st['sxy'] = 1 + 0.15 * window(u, 0.2, 0.6, 0.15)
            press = window(u, 0.48, 0.62, 0.06)
            st['sprout'] = 1 - 0.45 * press
            st['yaw'] = yaw_to(p, chef_point_at(t, 'face')) if t > 30 else st['yaw']
        elif kind == 'hop':
            p0 = _bun_end(i - 1)
            p1 = _resolve(step[3], t1)
            h = step[4] if len(step) > 4 else None
            u = clamp((t - t0) / (t1 - t0))
            dist = np.linalg.norm((p1 - p0)[:2])
            if h is None:
                h = 0.15 + 0.25 * dist
            base = p0 * (1 - u) + p1 * u
            p = base + np.array([0, 0, 4 * h * u * (1 - u)])
            st.update(pos=p, yaw=yaw_to(p0, p1) if dist > 0.02 else st['yaw'])
            # stretched in the air, round at the top
            e = abs(2 * u - 1) ** 2
            st['sz'] = 1 + 0.20 * e
            st['sxy'] = 1 / math.sqrt(st['sz'])
            st['tilt'] = (0.0, 12 * (1 - 2 * u))
        elif kind == 'skim':
            path = Path(step[3])
            u = clamp((t - t0) / (t1 - t0))
            s = profile(u, 'run')
            p = path.at(s)
            hop_n = 14                     # a low scuttle: it has to fit under the stools' stretchers (0.12 m)
            ph = s * hop_n
            p = p + np.array([0, 0, 0.028 * abs(math.sin(math.pi * ph))])
            tan = path.tangent(s)
            st.update(pos=p, yaw=math.degrees(math.atan2(tan[1], tan[0])), tilt=(0.0, 16.0))
            sq = abs(math.cos(math.pi * ph)) ** 8
            st['sz'] = 1 - 0.18 * sq
            st['sxy'] = 1 + 0.10 * sq
        elif kind == 'spin':
            p = v3(step[3])
            u = clamp((t - t0) / (t1 - t0))
            st.update(pos=p + np.array([0, 0, 0.02 * math.sin(math.pi * u)]), yaw=360 * step[4] * smooth(u),
                      tilt=(8 * math.sin(2 * math.pi * 3 * u), 8 * math.cos(2 * math.pi * 3 * u)))
        elif kind == 'steamer':
            p = steamer_slot(BUN_SLOT)
            st.update(pos=p, yaw=yaw_to(p, (P_STEAM[0], P_STEAM[1])), sprout=0.0)
        elif kind == 'pop':
            p = steamer_slot(BUN_SLOT)
            # slow motion: the sprout springs open, the bun bobs up; then the giggles at normal speed
            u = clamp((t - 50.30) / 1.55)
            st.update(pos=p + np.array([0, 0, 0.05 * math.sin(math.pi * u) + 0.03 * window(t, 52.0, 52.55, 0.05)
                                         * abs(math.sin(2 * math.pi * 7 * (t - 52.0)))]),
                      yaw=yaw_to(p, (P_STEAM[0], P_STEAM[1])), sprout=lerp(0.0, 1.35, smoother(u / 0.6)) -
                      0.35 * ramp(t, 51.6, 52.3))
            st['sz'] = 1 + 0.15 * math.sin(math.pi * clamp(u / 0.5))
        break
    t = t_real
    if 7.50 < t < 8.05:            # 偷笑: a little giggling jiggle on his back
        g = math.sin(math.pi * (t - 7.50) / 0.55) * math.sin(2 * math.pi * 11 * (t - 7.50))
        st['sz'] *= 1 + 0.06 * g
        st['sxy'] *= 1 - 0.03 * g
    # landing squash on every hop's touchdown
    for step in BUN_PLAN:
        if step[0] == 'hop':
            tl = step[2]
            d = t - tl
            if 0 < d < 0.4:
                e = math.exp(-d / 0.07) * math.cos(2 * math.pi * 5.5 * d)
                st['sz'] *= 1 - 0.36 * e
                st['sxy'] *= 1 + 0.2 * e
            d0 = step[1] - t      # anticipation before the take-off
            if 0 < d0 < 0.08:
                st['sz'] *= 1 - 0.18 * (1 - d0 / 0.08)
                st['sxy'] *= 1 + 0.10 * (1 - d0 / 0.08)
    return st


_END_CACHE = {}


def _bun_end(i):
    """Where step i of the plan leaves the bun."""
    if i in _END_CACHE:
        return _END_CACHE[i]
    step = BUN_PLAN[i]
    kind, t0, t1 = step[0], step[1], step[2]
    if kind in ('hop', 'hide', 'peek', 'press', 'ride', 'carry', 'lift', 'spin', 'steamer', 'pop'):
        tgt = step[3]
        if kind == 'peek':
            p = v3(tgt)
        elif kind == 'spin':
            p = v3(tgt)
        elif kind in ('ride', 'carry'):
            p = _resolve(tgt, t1)
            if tgt == 'back':
                p = p + np.array([0, 0, -0.06])
        elif kind in ('steamer', 'pop'):
            p = steamer_slot(BUN_SLOT)
        else:
            p = _resolve(tgt, t1)
    elif kind == 'sit':
        p = _bun_end(i - 1)
    elif kind == 'skim':
        p = v3(step[3][-1])
    else:
        p = v3(SACK)
    _END_CACHE[i] = p
    return p


def bun_landings():
    """Film times of the bun's touchdowns (for the 啵 sounds)."""
    return [s[2] for s in BUN_PLAN if s[0] == 'hop']


# ================================================================== props

def pot_lid(t):
    """(location, euler deg) of the pot's lid."""
    w = TL.world(t)
    base = np.array([POT[0], POT[1], POT_TOP])
    z, rx, ry = 0.0, 0.0, 0.0
    # 21.6-24.15: it boils over: the lid rides up on the foam, rattling; back down when the bun stamps on it
    b = ramp(w, 21.6, 23.0)
    if t > 37.52:
        b *= 1 - smooth((t - 37.55) / 0.22)
    if b > 0:
        z += b * (0.05 + 0.012 * abs(math.sin(2 * math.pi * 11 * w)))
        rx += b * (11 + 3 * math.sin(2 * math.pi * 11 * w))
        ry += b * 4 * math.sin(2 * math.pi * 7 * w)
    return base + np.array([0, 0, z]), (rx, ry, 0.0)


def steamer_lid(t):
    """(location, euler deg) of the steamer's lid: hopping as the bun slips in, a twitch at its 嘀, lifted off and
    set aside on the range."""
    base = np.array([STEAMER[0], STEAMER[1], STEAMER_TOP])
    z, rx = 0.0, 0.0
    z += 0.05 * window(t, 39.0, 39.18, 0.08)
    rx += 14 * window(t, 39.0, 39.18, 0.08)
    z += 0.008 * window(t, 42.98, 43.08, 0.03) * abs(math.sin(2 * math.pi * 14 * t))
    if t < 44.2:
        return base + np.array([0, 0, z]), (rx, 0.0, 0.0)
    # lifted in his right hand, then set down beside the range's next wok
    hand = chef_point_at(min(t, 44.7), 'handR') + np.array([-0.06, 0, -0.04])
    aside = np.array([0.80, 4.62, STOVE + 0.01])
    u = smooth((t - 44.2) / 0.3)
    p = base * (1 - u) + hand * u
    if t > 44.7:
        u2 = smooth((t - 44.7) / 0.35)
        p = hand * (1 - u2) + aside * u2
    return p, (lerp(0, -28, smooth((t - 44.2) / 0.3)) * (1 - ramp(t, 44.7, 45.05)), 0.0, 0.0)


def steamer_buns(t):
    """Locations of the five ordinary buns (slots other than BUN_SLOT); two are picked up and put back."""
    out = []
    picks = {4: 46.35, 0: 47.95}
    for k in range(6):
        if k == BUN_SLOT:
            continue
        p = steamer_slot(k)
        if k in picks:
            t0 = picks[k]
            u_up = smooth((t - (t0 + 0.2)) / 0.25)
            u_dn = smooth((t - (t0 + 0.85)) / 0.25)
            if 0 < u_up and u_dn < 1:
                hand = chef_point_at(min(max(t, t0 + 0.2), t0 + 0.85), 'handL') + np.array([0.0, 0.0, -0.02])
                p = p * (1 - u_up * (1 - u_dn)) + hand * (u_up * (1 - u_dn))
        out.append(p)
    return out


def incense_length(t):
    """The incense stick's length (m): it burns in the world's time, so it stands still while time is frozen."""
    L0 = 0.22
    w_out = TL.world(TL.INCENSE_OUT)
    return L0 * clamp(1 - TL.world(t) / w_out) ** 1.5


# --- the bowls: a stack of eight on the rack's top shelf; it topples at 23.55 (world time), the bowls fly;
#     time stops with them in the air; the bun knocks them back up onto the rack (31.0-31.8, film time)
NB = 8
BOWL_H = 0.045           # one bowl's step in the stack
TOPPLE = 23.55
SEPARATE = 23.75


def _bowl_fly(k, tau):
    """Bowl k, tau seconds after the topple began (world time): (location, euler deg)."""
    rng = np.random.RandomState(40 + k)
    base = np.array([STACK[0], STACK[1], RACK_TOP + 0.005 + k * BOWL_H])
    pivot = np.array([STACK[0], STACK[1] - 0.07, RACK_TOP])
    if tau <= 0:
        return base, (0.0, 0.0, 0.0)
    ts = SEPARATE - TOPPLE
    # the stack tips forward (toward -y) about its front edge
    ang = 26 * smooth(min(tau, ts) / ts)
    R = rot(-ang, 0, 0)
    p_tilt = pivot + R @ (base - pivot)
    if tau <= ts:
        return p_tilt, (-ang, 0.0, 0.0)
    d = tau - ts
    v0 = np.array([0.15 + 0.25 * rng.uniform(-1, 1), -0.55 - 0.08 * k + 0.1 * rng.uniform(-1, 1),
                   1.1 + 0.12 * k + 0.15 * rng.uniform(-1, 1)])
    p = p_tilt + v0 * d + np.array([0, 0, -4.9 * d * d])
    spin = rng.uniform(-1, 1, 3) * np.array([380, 260, 300])
    eul = (-ang + spin[0] * d, spin[1] * d, spin[2] * d)
    if p[2] < F + 0.03:
        p[2] = F + 0.03
    return p, eul


def bowls_state(t):
    """[(location, euler deg)] for the eight bowls."""
    w = TL.world(t)
    tau = w - TOPPLE
    if 31.0 <= t:
        # rewinding: from the frozen moment back to the stack, then still
        tau_f = W_FRZ - TOPPLE
        u = smooth((t - 31.02) / 0.78)
        tau = tau_f * (1 - u)
        if t >= 31.8:
            tau = -1
    return [_bowl_fly(k, tau) for k in range(NB)]


def rack_wobble(t):
    """The rack's tilt (deg about x): it shakes from the flour blast and as the stack goes."""
    w = TL.world(t)
    a = 0.0
    if w > TL.BURST:
        d = w - TL.BURST
        a += 2.5 * math.exp(-d / 0.25) * math.sin(2 * math.pi * 7 * d)
    if w > 23.2 and t < 31.0:
        d = w - 23.2
        a += 3.5 * math.exp(-d / 0.4) * math.sin(2 * math.pi * 9 * d)
    return a


def sack_squash(t):
    """The sack's (xy, z) scale: it puffs at the 噗."""
    w = TL.world(t)
    d = w - TL.BURST
    if 0 < d < 1.0 and t < 31.0:
        e = math.exp(-d / 0.12) * math.cos(2 * math.pi * 6 * d)
        return 1 + 0.12 * e, 1 - 0.16 * e
    return 1.0, 1.0


# --- footprints of flour on the tables (一串小圆脚印): appear where the bun touches down, gone when wiped/polished
def footprints():
    """[(table, (x, y), t_on, t_off)]"""
    out = []
    wipe = {1: 11.25, 2: 13.05, 3: 36.10, 4: 35.30}
    for tbl, (x, y) in LAND.items():
        ton = {1: TL.T1_LAND, 2: TL.T2_LAND, 3: TL.T3_LAND, 4: TL.T4_LAND}[tbl]
        pts = [(x - 0.03, y + 0.025), (x + 0.03, y - 0.025), (x + 0.05, y - 0.07), (x + 0.11, y - 0.04),
               (x + 0.12, y + 0.02), (x + 0.17, y + 0.06)]
        if tbl in (2, 4):
            pts = [(x - 0.03, y + 0.025), (x + 0.03, y - 0.025), (x - 0.05, y + 0.07), (x - 0.10, y + 0.04)]
        for k, pt in enumerate(pts):
            out.append((tbl, pt, ton + 0.02 + 0.12 * (k // 2), wipe[tbl] + 0.05 * k))
    return out


# --- the 门帘 strips swinging (deg about their rod; + swings them in, toward +y)
def noren_angles(t):
    """Four strips of the street door's 门帘 (x 6.95-8.65)."""
    a = [0.0] * 4
    # the camera slips through the middle gap (4.6 s): the two middle strips swing in, settle
    d = t - 4.36
    if d > 0:
        open_ = smooth(d / 0.22)
        e = math.exp(-max(0.0, d - 0.3) / 0.55) * math.cos(2 * math.pi * 1.4 * max(0.0, d - 0.3))
        a[1] += 58 * open_ * e
        a[2] += 58 * open_ * e
        a[0] += 14 * open_ * e
        a[3] += 14 * open_ * e
    # the chef parts them (55.25) and steps out: they swing out (toward -y)
    d = t - 55.25
    if d > 0:
        e = math.exp(-max(0, d - 0.45) / 0.5) * math.cos(2 * math.pi * 1.2 * max(0, d - 0.45))
        s = smooth(d / 0.25)
        a[1] += -55 * s * e
        a[2] += -40 * s * e
        a[0] += -15 * s * e
        a[3] += -12 * s * e
    return a


def passage_angles(t):
    """Two strips of the 门帘 on the hall's passage door: they flap when someone goes through (toward +x: +)."""
    a = [0.0, 0.0]
    for tp, sgn, amp in ((8.58, 1, 26), (9.22, 1, 10), (15.95, -1, 35), (TL.beat(18) + 0.45, -1, 15),
                         (36.62, -1, 18), (53.0 + 99, 1, 0)):
        d = t - tp
        if d > 0:
            e = math.exp(-d / 0.5) * math.cos(2 * math.pi * 1.6 * d) * smooth(d / 0.06)
            a[0] += sgn * amp * e
            a[1] += sgn * amp * 0.8 * e
    return a


# ================================================================== soft blobs: flour, foam, steam

def _rng(seed):
    return np.random.RandomState(seed)


class Blobs:
    """A set of soft balls, each: pos (3), scale (3), alpha, colour (3)."""

    def __init__(self, n):
        self.pos = np.zeros((n, 3))
        self.scl = np.zeros((n, 3))
        self.alpha = np.zeros(n)
        self.col = np.ones((n, 3))


N_FLOUR = 170
_fl = _rng(7)
FL_DIR = _fl.normal(size=(N_FLOUR, 3))
FL_DIR[:, 2] = np.abs(FL_DIR[:, 2]) * 1.6 + 0.35
FL_DIR /= np.linalg.norm(FL_DIR, axis=1)[:, None]
FL_SPD = _fl.uniform(0.8, 3.2, N_FLOUR)
FL_R = _fl.uniform(0.035, 0.12, N_FLOUR)
FL_PH = _fl.uniform(0, 2 * math.pi, (N_FLOUR, 3))
FL_DELAY = _fl.uniform(0, 0.12, N_FLOUR)


def flour(t):
    """The cloud from the sack (噗 at TL.BURST): out, slowed by the air, drifting; held while time is frozen; sucked
    back into the sack when the bun pats it (32.2-32.9)."""
    B = Blobs(N_FLOUR)
    w = TL.world(t)
    tau = w - TL.BURST
    if t >= 32.2:
        tau_f = W_FRZ - TL.BURST
        u = smooth((t - 32.22) / 0.68)
        tau = tau_f * (1 - u) ** 1.4
        if t > 32.9:
            return B
    if tau <= 0:
        return B
    k = 2.4
    tt = np.maximum(0.0, tau - FL_DELAY)
    dist = FL_SPD * (1 - np.exp(-k * tt)) / k
    src = np.array([SACK[0], SACK[1], SACK_TOP + 0.02])
    pos = src + FL_DIR * dist[:, None]
    # drift and a slow sink
    drift = 0.12 * np.sin(0.9 * tt[:, None] + FL_PH) * np.minimum(1.0, tt[:, None] / 0.6)
    pos = pos + drift
    pos[:, 2] -= 0.05 * tt
    pos[:, 2] = np.maximum(pos[:, 2], F + 0.05)
    # the bun shoulders its way out of the cloud to press (23.3 on): blobs near it are pushed off
    clear = smooth((min(w, W_FRZ) - 23.25) / 0.3)
    if clear > 0:
        c = np.array([SACK[0], SACK[1], SACK_TOP + 0.08])
        d = pos - c
        n = np.linalg.norm(d, axis=1) + 1e-6
        rr = 0.5 * clear
        pos = np.where((n < rr)[:, None], c + d / n[:, None] * rr, pos)
    r = FL_R * (0.35 + 0.65 * (1 - np.exp(-2.0 * tt))) * (1 + 0.25 * np.minimum(tt, 3) / 3)
    B.pos = pos
    B.scl = np.stack([r, r, r * 0.85], 1)
    B.alpha = np.clip(0.5 - 0.12 * tt, 0.15, 0.5) * (tt > 0)
    B.col = np.tile([0.97, 0.95, 0.90], (N_FLOUR, 1))
    if t >= 32.2:
        B.alpha *= 1 - smooth((t - 32.75) / 0.15)
    return B


N_FOAM = 70
_fo = _rng(11)
FO_ANG = _fo.uniform(0, 2 * math.pi, N_FOAM)
FO_DEL = _fo.uniform(0, 1.6, N_FOAM)
FO_R = _fo.uniform(0.03, 0.06, N_FOAM)


def foam(t):
    """White foam welling out from under the lid and down the pot's sides (溢锅), from 21.6 (world); held; back
    into the pot as the bun stamps on the lid (37.55-37.95)."""
    B = Blobs(N_FOAM)
    w = TL.world(t)
    tau = w - 21.6
    if t > 37.55:
        tau_f = W_FRZ - 21.6
        tau = tau_f * (1 - smooth((t - 37.55) / 0.4))
    if tau <= 0:
        return B
    tt = np.maximum(0, tau - FO_DEL)
    out = np.minimum(1, tt / 0.6)                   # over the rim
    down = np.maximum(0, tt - 0.5) * 0.09           # and down the side
    rr = 0.20 + 0.06 * out
    B.pos = np.stack([POT[0] + rr * np.cos(FO_ANG), POT[1] + rr * np.sin(FO_ANG),
                      POT_TOP + 0.02 - 0.03 * out - np.minimum(down, 0.12)], 1)
    r = FO_R * np.minimum(1, tt / 0.35)
    B.scl = np.stack([r, r, r * 0.8], 1)
    B.alpha = 0.9 * (tt > 0)
    B.col = np.tile([0.98, 0.97, 0.94], (N_FOAM, 1))
    return B


N_STEAM = 190
_st = _rng(23)
ST_BORN = np.concatenate([_st.uniform(0, 0.35, 50), _st.uniform(0.3, 8.5, N_STEAM - 50)])
ST_OFF = _st.normal(size=(N_STEAM, 2)) * 0.07
ST_VZ = _st.uniform(0.35, 0.8, N_STEAM)
ST_R = _st.uniform(0.045, 0.11, N_STEAM)
ST_PH = _st.uniform(0, 2 * math.pi, (N_STEAM, 2))
STEAM_W0 = None


def steam(t):
    """Steam from the steamer once its lid is off (44.3 film): a big billow, then a steady rise; slow in the slow
    motion (world time)."""
    B = Blobs(N_STEAM)
    w0 = TL.world(44.3)
    w = TL.world(t)
    age = w - w0 - ST_BORN
    big = ST_BORN < 0.35
    life = np.where(big, 1.7, 2.2)
    live = (age > 0) & (age < life)
    if not live.any():
        return B
    a = np.where(live, age, 0)
    vz = np.where(big, ST_VZ * 1.25, ST_VZ)
    z = STEAMER_TOP + 0.02 + vz * a - 0.06 * a * a
    sway = 0.10 * np.sin(1.7 * a[:, None] + ST_PH) * np.minimum(1, a[:, None])
    spread = (1 + 1.6 * a[:, None]) * ST_OFF * np.where(big, 2.0, 1.0)[:, None]
    B.pos = np.stack([STEAMER[0] + spread[:, 0] + sway[:, 0], STEAMER[1] + spread[:, 1] + sway[:, 1], z], 1)
    r = ST_R * (0.45 + 0.6 * a) * np.where(big, 1.2, 1.0)
    B.scl = np.stack([r, r, r], 1)
    fade = np.clip(1 - a / life, 0, 1) * np.clip(a / 0.15, 0, 1)
    B.alpha = np.where(live, 0.3 * fade, 0.0)
    B.col = np.tile([1.0, 1.0, 1.0], (N_STEAM, 1))
    return B


N_PUFF = 36
_pf = _rng(31)
PF_BORN = _pf.uniform(0, 1, N_PUFF)
PF_ANG = _pf.uniform(0, 2 * math.pi, N_PUFF)


def pot_puffs(t):
    """Little puffs from under the lid while it boils over (21.6-24.15)."""
    B = Blobs(N_PUFF)
    w = TL.world(t)
    pos, scl, al = [], [], []
    for (a0, a1, rate) in ((21.6, 24.15, 2.0),):
        if not (a0 < w < a1 + 1.4):
            continue
        if t > 37.55 and a0 > 20:
            continue
        period = 1.0 / rate
        for k in range(N_PUFF // 2):
            born = a0 + (k + PF_BORN[k]) * period * 0.25
            if born > a1:
                continue
            age = w - born
            if not (0 < age < 1.3):
                continue
            ang = PF_ANG[k]
            p = (POT[0] + 0.22 * math.cos(ang), POT[1] + 0.22 * math.sin(ang), POT_TOP + 0.05 + 0.45 * age)
            r = 0.04 + 0.08 * age
            pos.append(p)
            scl.append((r, r, r))
            al.append(0.5 * (1 - age / 1.3))
    n = len(pos)
    if n:
        B.pos[:n] = pos
        B.scl[:n] = scl
        B.alpha[:n] = al
    return B


def cam_push(B, cam_pos, cam_vel, radius=0.55):
    """Blobs the camera passes through are pushed aside and drawn out into streaks along its way (穿过色点)."""
    if not len(B.alpha):
        return B
    d = B.pos - cam_pos
    dist = np.linalg.norm(d, axis=1)
    near = dist < radius
    if not near.any():
        return B
    sp = np.linalg.norm(cam_vel)
    k = np.clip(1 - dist / radius, 0, 1) ** 1.5
    dirn = d / np.maximum(dist, 1e-6)[:, None]
    B.pos = B.pos + dirn * (0.35 * radius * k)[:, None]
    stretch = 1 + np.clip(sp / 2.0, 0, 3) * 2.2 * k
    B.scl = B.scl * np.stack([1 / np.sqrt(stretch)] * 2 + [stretch], 1)   # z is turned along the camera's way
    B.stretch_dir = cam_vel / sp if sp > 1e-6 else np.array([0, 0, 1.0])
    B.stretched = k > 0.02
    return B
