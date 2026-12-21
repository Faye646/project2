"""《包子时间》90 秒剧情版: every moving thing's state at film time t (numpy only). Places and rigs come from the first
previz (../BaoTimePreviz: bt_anim, bt_rig); characters are blocking stand-ins."""
import functools
import math
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
OLD = os.path.join(HERE, '..', 'BaoTimePreviz')
for _p in (OLD, HERE):
    if _p not in sys.path:
        sys.path.insert(0, _p)
from bt_anim import *       # noqa: E402,F401,F403  (places, helpers, acts; what differs is redefined below)
from bt_anim import Blobs, CHEF_REST, Path, blend, lerp_angle, profile   # noqa: E402
from bt_rig import chef_point, chef_world, rot  # noqa: E402
import b9_timeline as TL    # noqa: E402  (after the star import, which brings the old TL)

beat = B = TL.beat
DEG = math.pi / 180


def V(*a):
    return np.array(a, float)


def track(t, keys):
    """Smooth steps through (t, v) keys."""
    if t <= keys[0][0]:
        return keys[0][1]
    for (a, x), (b, y) in zip(keys, keys[1:]):
        if t <= b:
            return lerp(x, y, smooth((t - a) / max(1e-6, b - a)))
    return keys[-1][1]


def fwd(yaw, x=0.0, y=0.0):
    c, s = math.cos(yaw * DEG), math.sin(yaw * DEG)
    return V(c * x - s * y, s * x + c * y, 0)


# ------------------------------------------------------------------ places
P_T4 = (13.80, 6.26)
P_BOWLS = (3.75, 4.62)                   # in the lane north of the 案台
P_SLIP = (10.10, 5.62)
P_LAND, LAND_YAW = (10.85, 5.72), 38.0   # where he comes down
SEAT, SEAT_YAW = (12.73, 6.70), 180.0    # the guest's stool (table 1, east)
BUN_IN = V(0.50, 3.95, 1.352)            # in the steamer
HERO0 = V(3.50, 3.36, ANTAI + .004)      # the bowl he is proud of
BUN_BY = V(3.50, 3.15, ANTAI)            # the bun squeezes in beside it
RAG0 = V(3.50, 2.97, ANTAI + .012)       # the rag behind the bun
TOWER_Y = 4.02
TOWER_X0, TOWER_X1 = 5.75, 3.75
NB = 8
BOWL_H = 0.045
CATCH = [beat(45) + 0.085 * k for k in range(NB)]
TOSS = 25.95

CHASE = [(3.0, 4.30), (3.40, 4.50), (3.75, 4.62), (5.0, 4.82), (6.6, 5.40), (8.0, 5.62), (8.9, 5.62), (10.1, 5.62),
         (10.75, 5.66)]
CHASE_T = (37.62, 40.75)
CLEAN = [(11.2, 5.40), (10.4, 5.66), (9.4, 5.62), (8.2, 5.60), (7.0, 5.52), (6.75, 5.40), (7.0, 5.34), (8.2, 5.42),
         (9.4, 5.44), (10.35, 5.42)]
CLEAN_T = (65.95, 68.75)
_chase, _clean = Path(CHASE), Path(CLEAN)

# ================================================================== the chef
OUT = [(2.55, 3.92), (2.52, 4.56), (3.3, 4.88), (4.6, 4.80), (6.6, 5.30), (7.8, 5.60), (8.8, 5.62)]
MOVES = [   # t0, t1, way, speed, yaw at the start, at the end
    (6.75, 10.5, [P_BOARD] + OUT + [(10.2, 5.72), P_T1], 'run', 0, 41),
    (15.75, 16.80, [P_T1, (11.45, 5.50), (12.6, 5.42), (13.4, 5.72), P_T4], 'run', 41, 45),
    (21.9, 23.0, [P_STEAM, (2.2, 4.5), (3.2, 4.88), (4.3, 4.72), (4.95, 4.62)], 'run', 180, -90),
    (38.55, 40.85, [P_BOWLS, (5.0, 4.82), (6.6, 5.40), (8.0, 5.62), (8.9, 5.62), (10.15, 5.62)], 'run', 15, 5),
    (44.4, 46.2, [P_STEAM, (1.9, 3.5), P_BOARD], 'smooth', 180, 0),
    (51.0, 54.85, [P_BOARD] + OUT + [P_SLIP], 'stroll', 0, 8),
]
_MP = [Path(m[2]) for m in MOVES]
RESTS = [   # (from t, place, yaw): where he stands when no move runs (a new row at a cut = a jump)
    (0.0, P_BOARD, 0), (10.5, P_T1, 41), (16.8, P_T4, 45), (20.0, P_STEAM, 180), (23.0, (4.95, 4.62), -90),
    (25.6, P_BOWLS, -90), (29.9, P_BOWLS, 205), (38.2, P_BOWLS, 15), (40.85, (10.15, 5.62), 5),
    (41.5, P_STEAM, 180), (46.2, P_BOARD, 0), (54.85, P_SLIP, 8)]


def tower_x(t):
    return lerp(TOWER_X0, TOWER_X1, profile((t - 21.3) / (25.5 - 21.3), 'run') if t > 21.3 else 0.0)


def tower_lean(t):
    """The tower's lean (deg about y; + leans to +x), growing as it goes."""
    a = track(t, [(20.9, 0), (21.6, 4), (23.5, 13), (25.0, 19), (25.7, 5), (25.95, 2)])
    return a * math.sin(2 * math.pi * 0.85 * (t - 21.0))


def chef_root(t):
    for (t0, t1, pts, kind, ya, yb), path in zip(MOVES, _MP):
        if t0 <= t <= t1:
            u = (t - t0) / (t1 - t0)
            s = profile(u, kind)
            p, tan = path.at(s), path.tangent(s)
            yaw = lerp_angle(ya, math.degrees(math.atan2(tan[1], tan[0])), smooth(u / 0.12))
            yaw = lerp_angle(yaw, yb, smooth((u - 0.85) / 0.15))
            v = (profile(min(1, u + .01), kind) - profile(max(0, u - .01), kind)) / .02 * path.length / (t1 - t0)
            return p[0], p[1], yaw, v, s * path.length
    if 23.0 < t < 25.6:                  # sideways along the 案台 under the tower
        x = tower_x(t - 0.1) + 0.67 * math.sin(tower_lean(t - 0.1) * DEG)
        x = lerp(4.95, x, smooth((t - 23.0) / 0.3))
        x = lerp(x, P_BOWLS[0], smooth((t - 25.2) / 0.4))
        dx = (tower_lean(t) - tower_lean(t - 0.05)) / 0.05 / 25
        return x, 4.62, -90.0, min(2.0, abs(dx) + 0.5), t * 1.6
    k = max(i for i, r in enumerate(RESTS) if t >= r[0])
    (tk, p, yaw) = RESTS[k]
    if k and t - tk < 0.3 and RESTS[k - 1][1] == p:
        yaw = lerp_angle(RESTS[k - 1][2], yaw, smooth((t - tk) / 0.3))
    return p[0], p[1], yaw, 0.0, 0.0


def ik(p, side, target, w=1.0):
    """Turn an arm so its hand reaches a world point (out of reach: straight at it)."""
    if w <= 0:
        return
    j = chef_world(p)['torso']
    sh = (j @ np.array([0.0, 0.175 if side == 'L' else -0.175, 0.42, 1]))[:3]
    v = j[:3, :3].T @ (np.asarray(target, float) - sh)
    a, b = 0.245, 0.235
    d = min(max(np.linalg.norm(v), 0.12), a + b - 0.004)
    v = v / max(1e-6, np.linalg.norm(v)) * d
    e = math.acos(clamp((d * d - a * a - b * b) / (2 * a * b), -1, 1))
    hx, H = b * math.sin(e), a + b * math.cos(e)
    o = math.asin(clamp(v[1] / max(H, 1e-3), -0.999, 0.999))
    # Ry(-f) takes (hx, -H cos o) in the x-z plane to (vx, vz)
    f = math.degrees(math.atan2(v[0], -v[2]) - math.atan2(hx, H * math.cos(o)))
    blend(p, {'arm%s_fwd' % side: wrap_near(f, p['arm%s_fwd' % side]),
              'arm%s_out' % side: math.degrees(o) * (1 if side == 'L' else -1),
              'arm%s_twist' % side: 0.0, 'elbow%s' % side: math.degrees(e)}, w)


SITTING = dict(hip_lean=-6, chest=6, legL_fwd=86, legR_fwd=82, kneeL=6, kneeR=10, legL_out=10, legR_out=10,
               armL_fwd=20, armR_fwd=20, armL_out=14, armR_out=14, elbowL=30, elbowR=30)
AIR = dict(hip_lean=-42, chest=-6, head_pitch=24, legL_fwd=70, legR_fwd=52, kneeL=12, kneeR=34, legL_out=14, legR_out=10,
           armL_fwd=118, armR_fwd=104, armL_out=34, armR_out=40, elbowL=24, elbowR=18, ribbon=50)


def slip(tau):
    """tau s (world) after his foot lands on the print: (xy, hip height above the floor, yaw, pose)."""
    u = clamp(tau / 1.0)
    xy = np.array(P_SLIP) + (np.array(P_LAND) - np.array(P_SLIP)) * smooth(u / 0.9) ** 0.8
    q = dict(CHEF_REST)
    blend(q, dict(legR_fwd=48, hip_lean=-16, armL_fwd=60, armR_fwd=60, elbowL=60, elbowR=60), smooth(tau / 0.14))
    blend(q, AIR, smooth((tau - 0.08) / 0.30))
    if tau < 0.12:
        h = 0.70 - 0.03 * tau / 0.12
    else:
        k = clamp((tau - 0.12) / 0.88)
        h = lerp(0.67, 0.19, k) + 4 * 0.50 * k * (1 - k)
    blend(q, SITTING, smooth((tau - 0.86) / 0.14))
    return xy, h, lerp(8, LAND_YAW, smooth(u / 0.7)), q


def hold_point(t):
    """Where he holds the bun in front of him, sitting (first out from under him, round his side)."""
    up = smooth((t - 78.5) / 0.7)
    a = V(*P_LAND, F + 0.10)
    b = V(*P_LAND, F + 0.60) + fwd(LAND_YAW, 0.37)
    return a * (1 - up) + b * up + fwd(LAND_YAW, 0, -0.34 * math.sin(math.pi * up))


def chef_pose(t):
    p = dict(CHEF_REST)
    w = TL.world(t)
    p['sweat'] = 0.0
    p['blink'] = 0.0
    if w > TL.SLIP:
        tau = w - TL.SLIP
        xy, h, yaw, q = slip(tau)
        blend(p, q, 1.0)
        p['x'], p['y'], p['yaw'] = xy[0], xy[1], yaw
        d = t - TL.IMPACT
        if d > 0:
            h += 0.05 * math.exp(-d / 0.12) * abs(math.sin(2 * math.pi * 3.5 * d))
            lift = window(t, 78.25, 78.75, 0.2)           # lifts himself a little to pull it out
            h += 0.05 * lift
            p['hip_side'] += -10 * lift
            h -= 0.04 * smooth((t - 78.9) / 0.2)
        p['z'] = h - 0.70 + F
        p['sweat'] = 1.0 if t < TL.IMPACT else 0.0
        if d > 0.1:
            _after(p, t)
        return p
    x, y, yaw, v, s = chef_root(t)
    p['x'], p['y'], p['yaw'], p['z'] = x, y, yaw, F

    # ---- 1-2: the bowl: polish, hold it up, set it down, pat it; the rag
    if t < 7.4:
        blend(p, dict(chest=12, head_pitch=22), window(t, -1, 3.2, .3))
        blend(p, dict(chest=-3, head_pitch=-4, head_roll=8), window(t, 3.35, 4.0, .25))
        blend(p, dict(chest=20, head_pitch=24), window(t, 4.4, 6.5, .3))
        blend(p, dict(head_yaw=-18, head_pitch=14), window(t, 6.0, 6.6, .2))
        hb = hero_bowl(t)[0]
        ik(p, 'L', hb + V(-0.07, 0.09, 0.03), window(t, -1, 4.75, .2))
        a = 2 * math.pi * 1.9 * t
        ik(p, 'R', hb + V(0.02 + 0.05 * math.cos(a), -0.03 + 0.05 * math.sin(a), 0.085), window(t, -1, 3.2, .25))
        rag = RAG0 + V(0, 0, .05)
        ik(p, 'R', rag, window(t, 4.35, 4.6, .3))
        pat = abs(math.sin(math.pi * clamp((t - 5.0) / 0.95) * 2))              # 拍拍碗
        ik(p, 'R', HERO0 + V(-0.02, 0, 0.10 + 0.12 * pat), window(t, 5.0, 5.95, .2))
        ik(p, 'R', BUN_BY + V(0, 0, 0.26), window(t, 6.1, 6.25, .18))           # over the bun's head…
        ik(p, 'R', rag, window(t, 6.42, 6.6, .15))                              # …to the rag
    p['rag'] = 1.0 if (t < 4.55 or 6.55 < t < 20.0) else 0.0

    # ---- 4-6: wiping
    blend(p, act_wipe(t, 2.2, 28), window(t, 10.7, 15.3, .2))
    blend(p, dict(head_yaw=-34, head_pitch=-4, chest=4), window(t, 15.42, 15.8, .12))
    if 16.6 < t < 20.0:
        blend(p, dict(chest=26, head_pitch=14), window(t, 16.8, 18.9, .15))
        for k, sp in enumerate(WHACK):
            t0 = beat(29 + k) + 0.22
            a = 2 * math.pi * 5 * t
            ik(p, 'R', V(sp[0] + .03 * math.cos(a), sp[1] + .03 * math.sin(a), TOP + .07), window(t, t0, t0 + .22, .12))
        blend(p, dict(chest=-4, head_pitch=-22, armL_fwd=30, armL_out=30, elbowL=80, armR_fwd=30, armR_out=30,
                      elbowR=80), window(t, beat(33) - 0.1, 21, .12))

    # ---- 7-9: the tower of bowls
    if t >= 20:
        blend(p, dict(chest=10, head_pitch=18, armR_fwd=58 + 8 * math.sin(9 * t), elbowR=50), window(t, 19, 21.5, .15))
    blend(p, act_shock(t, 21.55), window(t, 21.55, 21.9, .08))
    if 22.9 < t < 36.5:
        sway = math.sin(tower_lean(t) * DEG) * 0.5
        tgt = V(tower_x(t) + sway, 4.30, ANTAI + 0.30) if t < 25.9 else V(P_BOWLS[0], 4.27, CATCH_Z)
        wl = window(t, 23.05, 36.4, .2)
        blend(p, dict(chest=8, head_pitch=-6, hip_side=0, head_roll=0.5 * tower_lean(t) if t < 25.9 else 0), wl)
        sp = 0.20 if t < 25.9 else lerp(0.20, 0.085, smooth((t - 25.9) / 0.4))
        bob = 0.0
        for c in CATCH:
            if t > c:
                bob -= 0.035 * math.exp(-(t - c) / .08)
        if t > 29.9:                     # he turns with the stack in his hands
            tgt = V(x, y, CATCH_Z - LOWER * smooth((t - 29.9) / .5)) + fwd(yaw, 0.36)
        side = fwd(yaw, 0, sp)
        ik(p, 'L', tgt + side + V(0, 0, bob), wl)
        ik(p, 'R', tgt - side + V(0, 0, bob), wl)
    blend(p, dict(head_pitch=-28), window(t, 26.0, 26.6, .12))
    blend(p, dict(chest=-6, head_pitch=-10), window(t, 27.4, 28.6, .3))
    if 30.2 < t < 31.7:                  # no no no
        p['head_yaw'] += 34 * math.sin(2 * math.pi * 3.4 * (t - 30.3)) * window(t, 30.4, 31.4, .12)
    blend(p, dict(chest=-12, head_pitch=-10), window(t, 31.5, 31.95, .1))
    for b0 in (33.95, 34.25, 35.15, 35.75, 36.05):
        p['blink'] = max(p['blink'], window(t, b0, b0 + .06, .04))
    # ---- 12-13: shakes it off, grabs, looks between his legs, the chase
    if 36.5 <= t < 38.5:
        sh = window(t, 36.6, 37.05, .08)
        p['hip_twist'] += 16 * sh * math.sin(2 * math.pi * 7 * t)
        p['head_yaw'] += 26 * sh * math.sin(2 * math.pi * 7 * t + 1)
        g = window(t, 37.4, 37.65, .15)
        blend(p, dict(chest=40, head_pitch=-6, z=F - 0.08, kneeL=40, kneeR=40, legL_fwd=24, legR_fwd=24), g)
        ik(p, 'L', V(3.2, 4.24, F + .55), g)
        ik(p, 'R', V(3.2, 4.40, F + .55), g)
        blend(p, dict(chest=58, head_pitch=40, legL_out=16, legR_out=16), window(t, 37.85, 38.15, .12))
    if 40.4 < t < 41.5:
        blend(p, dict(chest=52, z=F - .16, kneeL=62, kneeR=62, legL_fwd=44, legR_fwd=44, head_pitch=-12),
              window(t, 40.75, 41.0, .2, .3))
    if 40.6 < t < 43.3:
        b = bun_hold(t)
        wl = window(t, 40.85, 42.6, .15)
        blend(p, dict(chest=16, head_pitch=24), window(t, 41.5, 44.0, .05))
        ik(p, 'L', b + fwd(yaw, 0, .07) + V(0, 0, .04), wl)
        ik(p, 'R', b - fwd(yaw, 0, .07) + V(0, 0, .04), wl)
    if 42.6 < t < 44.6:                  # 不许动: a finger wagging; the lid on
        ik(p, 'R', V(0.88, 4.08 + .05 * math.sin(2 * math.pi * 3 * t), 1.70), window(t, 42.85, 43.3, .12))
        ik(p, 'L', steamer_lid(t)[0] + V(0.04, .02, .12), window(t, 43.05, 43.85, .15))
    # ---- 15-19: the tray
    if 46.0 < t < 54.9:
        blend(p, dict(chest=12, head_pitch=22), window(t, 46.3, 50.3, .2))
        a = 2 * math.pi * 0.9 * t
        ik(p, 'R', V(3.52 + .05 * math.cos(a), 3.40 + .05 * math.sin(a), ANTAI + .17), window(t, 46.4, 50.1, .3))
        wl = window(t, 50.4, 60, .2)
        tr = tray(t)[0]
        s_ = fwd(yaw, 0, .19)
        blend(p, dict(chest=-4, head_pitch=-4), wl)
        ik(p, 'L', tr + s_ - V(0, 0, .02), wl)
        ik(p, 'R', tr - s_ - V(0, 0, .02), wl)
    # ---- legs (and free arms)
    if v > 0.15:
        arms = 0.0 if (23 < t < 37 or 40.75 < t) else 1.0
        stride = 1.25 if v > 3 else 1.05
        ph = 2 * math.pi * s / stride
        a = clamp(v / 2.6)
        p['legL_fwd'] += 44 * a * math.sin(ph)
        p['legR_fwd'] -= 44 * a * math.sin(ph)
        p['kneeL'] += 58 * a * max(0.0, -math.sin(ph + .6))
        p['kneeR'] += 58 * a * max(0.0, math.sin(ph + .6))
        p['armL_fwd'] -= arms * 38 * a * math.sin(ph)
        p['armR_fwd'] += arms * 38 * a * math.sin(ph)
        p['elbowL'] += arms * 50 * a
        p['elbowR'] += arms * 50 * a
        p['hip_lean'] += arms * 10 * a
        if arms:
            p['z'] += 0.035 * a * abs(math.sin(ph))
        p['ribbon'] = 8 + 34 * a
    p['sweat'] = max(window(t, 22.0, 26.6, .15), window(t, 30.3, 31.6, .1))
    return p


def _after(p, t):
    """Sitting on the floor: the tray, a dazed look round; finds the bun; blows; pats; up on his hair bun."""
    s_ = fwd(LAND_YAW, 0, .19)
    blend(p, dict(chest=30), window(t, 76.1, 77.0, .4, .5))                 # reaches to set the tray on the table
    wl = window(t, TL.IMPACT + .1, 77.0, .08, .3)
    tr = tray(t)[0]
    ik(p, 'L', tr + s_ - V(0, 0, .02), wl)
    ik(p, 'R', tr - s_ - V(0, 0, .02), wl)
    p['head_yaw'] += 46 * window(t, 74.6, 74.9, .15) - 42 * window(t, 75.3, 75.6, .18)
    p['head_pitch'] += 12 * window(t, 75.9, 76.9, .2) - 18 * window(t, 74.6, 75.6, .2)
    blend(p, dict(head_pitch=36, head_yaw=-30, chest=10), window(t, 77.75, 78.7, .25))
    blend(p, dict(head_pitch=14, chest=4), window(t, 79.2, 87, .3))
    p['head_yaw'] += -44 * window(t, 80.0, 80.35, .18) + 30 * window(t, 80.75, 80.95, .18)      # the floor: clean
    blend(p, dict(chest=-7, head_pitch=-2), window(t, 81.45, 81.85, .25, .12))                  # breathes in
    blend(p, dict(chest=13, head_pitch=10), window(t, 82.0, 82.4, .1, .3))                      # blows
    p['head_roll'] += 7 * window(t, 83.2, 84.8, .3)
    blend(p, dict(head_pitch=-8, chest=-4), smooth((t - 85.2) / .5))
    g = fwd(LAND_YAW, 0, 1)
    if t < 82.9:
        hp = hold_point(t)
        k = track(t, [(78.9, .05), (79.3, .13), (82.2, .13), (82.6, .075)])
        lift = 0.0 if t < 82.2 else .03
        ik(p, 'R', hp - g * k + V(0, 0, lift), window(t, 78.2, 100, .25))
        ik(p, 'L', hp + g * k + V(0, 0, lift), window(t, 79.0, 100, .25))
    else:
        b = bun_state(t)['pos']
        ik(p, 'L', b + V(0, 0, -.02) + g * .02, 1.0)
        up = window(t, 85.25, 86.2, .25)
        ik(p, 'R', b - g * .075 + V(0, 0, .03), 1 - smooth((t - 82.9) / .2))
        ik(p, 'R', b + V(0, 0, .13 + .11 * (1 - PAT(t))) - g * .01, window(t, 83.1, 84.7, .2))
        ik(p, 'R', b - g * .085 + V(0, 0, .03), up)
        ik(p, 'L', b + g * .085 + V(0, 0, .03), up)
        blend(p, dict(armL_fwd=14, armR_fwd=14, elbowL=40, elbowR=40, armL_out=18, armR_out=18), smooth((t - 86.4) / .4))


PATS = (83.40, 83.95, 84.50)


def PAT(t):
    """0 hand up … 1 hand on its head."""
    return max(window(t, q - .02, q + .12, .16) for q in PATS)


def chef_point_at(t, name):
    return chef_point(chef_pose(t), name)


def chef_flour(t):
    return track(t, [(TL.BURST + .02, 0), (TL.BURST + .15, 1), (36.6, 1), (37.1, .0)])


# ================================================================== the guest
GUEST_WAY = Path([(7.8, 4.15), (7.82, 5.45), (8.9, 5.6), (10.3, 5.35), (12.0, 5.2), (13.1, 5.65), (13.2, 6.35)])
GUEST_T = (46.9, 51.2)


def guest_pose(t):
    p = dict(CHEF_REST)
    p.update(sweat=0.0, blink=0.0, rag=0.0, knife=0.0)
    w = TL.world(t)
    u = clamp((t - GUEST_T[0]) / (GUEST_T[1] - GUEST_T[0]))
    s = profile(u, 'run')
    xy, tan = GUEST_WAY.at(s), GUEST_WAY.tangent(s)
    yaw = math.degrees(math.atan2(tan[1], tan[0]))
    p['x'], p['y'], p['z'], p['yaw'] = xy[0], xy[1], F, yaw
    if 0 < u < 1:
        ph = 2 * math.pi * s * GUEST_WAY.length / 1.0
        for sd, k in (('L', 1), ('R', -1)):
            p['leg%s_fwd' % sd] += 30 * k * math.sin(ph)
            p['knee%s' % sd] += 42 * max(0, -k * math.sin(ph + .6))
            p['arm%s_fwd' % sd] -= 24 * k * math.sin(ph)
        blend(p, dict(armR_fwd=100, armR_out=20, elbowR=30), window(t, 47.2, 47.7, .2))      # parts the 门帘
    sit = smooth((t - 51.2) / 0.5)
    if sit > 0:
        blend(p, dict(legL_fwd=86, legR_fwd=86, kneeL=84, kneeR=84, chest=3, armL_fwd=34, armR_fwd=34, elbowL=60,
                      elbowR=60), sit)
        p['x'], p['y'] = lerp(xy[0], SEAT[0], sit), lerp(xy[1], SEAT[1], sit)
        p['z'] = F + lerp(0, -0.12, sit)
        p['yaw'] = lerp_angle(yaw, SEAT_YAW, sit)
    sh = window(w, TL.SLIP + .25, TL.SLIP + 1.5, .12, .3)
    blend(p, dict(chest=-9, armL_fwd=110, armR_fwd=110, armL_out=30, armR_out=30, elbowL=70, elbowR=70), sh)
    blend(p, dict(head_yaw=26, head_pitch=14), window(t, 73.4, 78.5, .3))
    c = window(t, 74.1, 77.2, .25)
    if c > 0:                             # 鼓掌
        k = abs(math.sin(math.pi * 3.4 * t))
        m = V(p['x'], p['y'], p['z'] + 1.08) + fwd(p['yaw'], .30)
        g = fwd(p['yaw'], 0, .04 + .11 * k)
        ik(p, 'R', m + g, c)
        ik(p, 'L', m - g, c)
    e = window(t, 79.0, 88, .4)           # eats happily
    if e > 0:
        k = .5 + .5 * math.sin(2 * math.pi * .8 * t)
        ik(p, 'R', V(12.36 + .12 * k, 6.78, TOP + .10 + .26 * k), e)
    return p


# ================================================================== the tray and its four bowls
SLOTS = [(-.10, .085), (.10, .085), (-.10, -.085), (.10, -.085)]
CATCH_Z = ANTAI + 0.16
LOWER = 0.27                             # he lowers the stack as he turns (his face shows over it)
TRAY_HI = V(*P_LAND, F + 1.34) + fwd(LAND_YAW, .44)
TRAY_LAP = V(*P_LAND, F + .56) + fwd(LAND_YAW, .46)
TRAY_TABLE = V(11.68, 6.40, TOP + .012)
TRAY_PREP = V(3.62, 3.45, ANTAI + .008)
HIT_TRAY = 60.55
HIT_BOWL = (61.30, 62.05, 62.80, 63.55)
HOLD = 0.32                              # 定格: at each touch the bun and the thing it hits hold still a moment
GO_TRAY = HIT_TRAY + HOLD
GO_BOWL = tuple(q + HOLD for q in HIT_BOWL)
HITS = (HIT_TRAY,) + HIT_BOWL


def _carry(t):
    x, y, yaw, v, s = chef_root(min(t, TL.SLIP - 1e-4))
    up = smooth((t - 50.5) / 0.45)
    b = V(x, y, F + 1.06 + .012 * math.sin(2 * math.pi * s / .52)) + fwd(yaw, .37)
    return TRAY_PREP * (1 - up) + b * up, yaw


def _toss(tau):
    """The tray tau s after it leaves his hands (world)."""
    p0, yaw = _carry(TL.SLIP)
    p = p0 + fwd(20, .62 * tau) + V(0, 0, 3.0 * tau - 2.9 * tau * tau)
    return p, (28 * smooth(tau / .5), -42 * smooth(tau / .6), yaw + 50 * tau)


def tray(t):
    if t < 50.5:
        return TRAY_PREP.copy(), (0, 0, 0)
    tau = TL.world(t) - TL.SLIP - .16
    if tau <= 0:
        p, yaw = _carry(t)
        return p, (0, 0, yaw)
    if t < GO_TRAY:
        return _toss(tau)
    if t < TL.RESUME + .02:
        p0, e0 = _toss(TL.W_FRZ - TL.SLIP - .16)
        u = smooth((t - GO_TRAY) / .42)
        return p0 * (1 - u) + TRAY_HI * u, tuple(lerp(a, b, u) for a, b in zip(e0, (0, 0, LAND_YAW)))
    tl = TL.IMPACT + .22                      # down into his hands
    u = clamp((t - TL.RESUME) / (tl - TL.RESUME))
    p = TRAY_HI * (1 - u * u) + TRAY_LAP * u * u
    d = t - tl
    wob = 0.0
    if d > 0:
        p = p + V(0, 0, -.05 * math.exp(-d / .14) * math.sin(2 * math.pi * 2.2 * d))
        wob = 4 * math.exp(-d / .35) * math.sin(2 * math.pi * 3 * d)
    k = smooth((t - 76.2) / .8)
    p = p * (1 - k) + TRAY_TABLE * k + V(0, 0, .10 * math.sin(math.pi * k))
    return p, (wob, -wob * .6, lerp(LAND_YAW, 0, k))


BV = [V(-.55, .62, 3.5), V(.75, .85, 3.0), V(-.25, -.45, 2.55), V(1.05, -.25, 3.25)]      # each bowl's own way
BSPIN = np.random.RandomState(3).uniform(-1, 1, (4, 3)) * V(170, 190, 120)


def _on_tray(k, t):
    p, e = tray(t)
    return p + rot(*e) @ V(*SLOTS[k], .012), e


def _bowl_fly(k, tau):
    p0, _ = _on_tray(k, TL.SLIP + .15)
    return p0 + BV[k] * tau * V(.75, .75, 1) - V(0, 0, 2.9 * tau * tau), tuple(BSPIN[k] * tau * 1.1)


def dish(k, t):
    """One of the four bowls of food: (place, euler, how full 0..1)."""
    tau = TL.world(t) - TL.SLIP - .18
    if tau <= 0:
        return (*_on_tray(k, t), 1.0)
    if t < GO_BOWL[k]:
        return (*_bowl_fly(k, tau), 1 - .75 * smooth(tau / .4))
    p1, e1 = _on_tray(k, t)
    if t > GO_BOWL[k] + .5:
        return p1, e1, 1.0
    u = smooth((t - GO_BOWL[k]) / .45)
    p0, e0 = _bowl_fly(k, TL.W_FRZ - TL.SLIP - .18)
    return (p0 * (1 - u) + p1 * u + V(0, 0, .22 * math.sin(math.pi * u)),
            tuple(lerp(wrap_near(a, b), b, u) for a, b in zip(e0, e1)), lerp(.25, 1, u))


# ================================================================== the proud bowl, the tower, the lid
def hero_bowl(t):
    pol = V(3.36, 3.42, ANTAI + .20)
    up = V(3.36, 3.46, ANTAI + .46)
    a = window(t, 3.35, 4.0, .25)
    b = smooth((t - 4.25) / .4)
    if t > 20:
        return V(5.9, 2.86, ANTAI + .004), (0, 0, 0)
    k = (1 - b) * (1 - a)
    return (pol * (1 - a) + up * a) * (1 - b) + HERO0 * b, (-28 * k, 34 * k, 0)


def tower(t):
    """The eight bowls: on the 案台, on the bun's head, flying, in his hands; then out of the way on the 案台."""
    out = []
    for k in range(NB):
        if t >= 36.5:
            out.append((V(5.2, 3.95, ANTAI + .004 + k * BOWL_H), (0, 0, 0)))
            continue
        b = V(tower_x(t), TOWER_Y, ANTAI + .098 * smooth((t - 20.7) / .25) + .05 * window(t, 20.75, 20.85, .1))
        ln = tower_lean(t) * smooth((t - 21) / .4)
        z = k * BOWL_H
        bend = ln * (.4 + .9 * k / NB)
        p = b + V(math.sin(bend * DEG) * z, 0, z * math.cos(bend * DEG) + .004)
        e = (0, bend, 0)
        if t > TOSS:
            c = CATCH[k]
            u = clamp((t - TOSS) / (c - TOSS))
            q = V(P_BOWLS[0], 4.27, CATCH_Z - .02 + k * BOWL_H)
            r = np.random.RandomState(60 + k).uniform(-1, 1, 3)
            hh = .55 + .07 * k
            if u < 1:
                p = p * (1 - u) + q * u + V(.22 * r[0], .10 * r[1], 0) * math.sin(math.pi * u) \
                    + V(0, 0, 4 * hh * u * (1 - u))
                e = tuple(220 * r * math.sin(math.pi * u))
            else:
                s = math.exp(-(t - c) / .5) * 5 * math.sin(2 * math.pi * 2.2 * (t - c))
                p, e = q + V(.004 * k * s, 0, 0), (0, s, 0)
                if t > 29.9:
                    x, y, yaw, _, _ = chef_root(t)
                    g = smooth((t - 29.9) / .3)
                    p = p * (1 - g) + (V(x, y, q[2] - LOWER * smooth((t - 29.9) / .5)) + fwd(yaw, .36)) * g
        out.append((p, e))
    return out


def steamer_lid(t):
    base = V(*STEAMER, STEAMER_TOP)
    aside = V(.80, 4.62, STOVE + .01)
    if t < 43.2:
        return aside, (0, 0, 0)
    u = smooth((t - 43.2) / .5)
    p = aside * (1 - u) + base * u + V(.12 * math.sin(math.pi * u), 0, .28 * math.sin(math.pi * u))
    rx = 0.0
    if t > 44:
        p = p + V(0, 0, .018 * window(t, 46.6, 53.7, .4, .05))      # it lifts the lid a crack
    d = t - 53.80                                                   # 砰: off it flies
    if d > 0:
        k = min(d, .62)
        p = base + V(-.12 * k, .75 * k, 2.6 * k - 4.6 * k * k)
        rx = -300 * k
        if d >= .62:
            p, rx = V(.62, 4.46, STOVE + .05), 0.0
    return p, (rx, 0.0, 0.0)


# ================================================================== the bun
WHACK = [(14.13, 6.60), (14.10, 6.93), (14.34, 6.62), (14.12, 7.12)]
ROLL1 = ((14.86, 7.11), (14.07, 7.11))
ROLL2 = ((14.07, 6.57), (14.86, 6.57))
PRESS_AT = V(9.75, 5.32, 1.42)
UNDER = V(10.83, 5.71, F)
R_BUN = 0.055


def bun_hold(t):
    """Carried by him: from the hall floor up, then into the steamer."""
    if t < 41.5:
        x, y, yaw, _, _ = chef_root(t)
        u = smooth((t - 40.95) / .45)
        return V(10.75, 5.66, F) * (1 - u) + (V(x, y, F + .98) + fwd(yaw, .36)) * u
    u = smooth((t - 41.75) / .6)
    return V(.86, 3.95, 1.62) * (1 - u) + BUN_IN * u + V(0, 0, .06 * math.sin(math.pi * u))


def _hop(t0, t1, p1, h):
    return ('hop', t0, t1, V(*p1), h)


SACK_IN = V(SACK[0], SACK[1], SACK_TOP - .01)
PLAN = [
    ('sit', -1, 4.72, V(3.72, 2.98, ANTAI), V(4.4, 3.6, 1.9)),
    _hop(4.72, 5.0, tuple(BUN_BY), .10),
    ('sit', 5.0, 6.7, BUN_BY, V(4.35, 3.25, 1.6)),
    ('sit', 6.7, 9.2, BUN_BY, V(2.9, 2.85, 1.6)),
    ('sit', 9.2, 9.45, BUN_BY, V(11, 6, 1.2)),
    _hop(9.45, 9.95, (4.3, 4.75, F), .35),
    _hop(9.95, B(17.5), (8.2, 5.6, F), .4),
    _hop(B(17.5), B(18.5), (11.3, 5.45, F), .5),
    _hop(B(18.5), B(19.3), (13.5, 5.8, F), .5),
    _hop(B(19.3), B(20), (*ROLL1[0], TOP), .55),
    ('sit', B(20), B(21), V(*ROLL1[0], TOP), V(11.9, 6.6, 1.5)),
    ('roll', B(21), B(23), [ROLL1[0], ROLL1[1]], TOP),
    _hop(B(23) + .06, B(24), (*ROLL2[0], TOP), .16),
    ('roll', B(24) + .05, B(26), [ROLL2[0], ROLL2[1]], TOP),
    _hop(B(26) + .05, B(26.7), (14.72, 6.85, TOP), .12),
    ('sit', B(26.7), 16.25, V(14.72, 6.85, TOP), V(13.2, 7.9, 1.6)),
    ('sit', 16.25, B(29) - .42, V(14.72, 6.85, TOP), V(14.2, 6.7, 1.2)),
    _hop(B(29) - .42, B(29), (*WHACK[0], TOP), .25),
    _hop(B(30) - .36, B(30), (*WHACK[1], TOP), .22),
    _hop(B(31) - .36, B(31), (*WHACK[2], TOP), .24),
    _hop(B(32) - .36, B(32), (*WHACK[3], TOP), .24),
    ('fnhop', B(33) - .40, B(33), lambda t: chef_point_at(t, 'headtop'), .30),
    ('fn', B(33), 19.999, lambda t: (chef_point_at(t, 'headtop'), chef_root(t)[2])),
    # --- the tower
    ('sit', 20.0, 20.45, V(5.50, TOWER_Y, ANTAI), V(5.75, TOWER_Y, 1.4)),
    _hop(20.45, 20.75, (TOWER_X0, TOWER_Y, ANTAI), .02),
    ('fn', 20.75, TOSS, lambda t: (V(tower_x(t), TOWER_Y, ANTAI), 180 + 14 * math.sin(2 * math.pi * 1.7 * t))),
    _hop(TOSS, TOSS + .45, (TOWER_X1 - .02, TOWER_Y, ANTAI), .16),
    ('sit', TOSS + .45, 27.5, V(TOWER_X1 - .02, TOWER_Y, ANTAI), 'chef'),
    _hop(27.5, 27.85, (3.73, TOWER_Y, ANTAI), .18),
    _hop(27.95, 28.3, (3.73, TOWER_Y, ANTAI), .22),
    _hop(28.4, 28.75, (3.73, TOWER_Y, ANTAI), .18),
    ('sit', 28.75, 29.75, V(3.73, TOWER_Y, ANTAI), 'chef'),
    ('sit', 29.75, 31.25, V(3.73, TOWER_Y, ANTAI), V(3.0, 4.3, 1.0)),
    _hop(31.25, TL.BURST, (SACK[0], SACK[1], SACK_TOP - .10), .42),
    ('hide', TL.BURST, 34.75, V(SACK[0], SACK[1], SACK_TOP - .22)),
    ('rise', 34.75, 35.05, V(SACK[0], SACK[1], SACK_TOP - .22), SACK_IN, V(2.2, 3.4, 1.5)),
    ('sit', 35.05, 36.3, SACK_IN, V(2.2, 3.4, 1.5)),
    ('sit', 36.3, 37.35, SACK_IN, 'chef'),
    _hop(37.35, 37.62, (3.30, 4.46, F), .20),
    ('scuttle', 37.62, CHASE_T[1], None),
    ('sit', CHASE_T[1], 40.95, V(10.75, 5.66, F), V(12, 5.6, .6)),
    ('fn', 40.95, 42.4, lambda t: (bun_hold(t), chef_root(t)[2] + (180 if t > 41.5 else 0))),
    ('sit', 42.4, 44.2, BUN_IN, 'chef'),
    ('sit', 44.2, 53.78, BUN_IN, V(8, 4.4, 1.4)),
    # --- to the rescue
    _hop(53.78, 54.22, (3.3, 4.75, F), .55),
    _hop(54.22, 54.62, (6.2, 5.15, F), .40),
    _hop(54.62, 55.0, (8.3, 5.48, F), .35),
    ('leap', 55.0, 55.42, PRESS_AT),
    ('press', 55.42, 55.95, PRESS_AT),
    _hop(55.95, 56.35, (10.10, 5.28, F), .05),
    ('sit', 56.35, 59.30, V(10.10, 5.28, F), V(10.95, 5.9, 2.2)),
    _hop(59.30, 59.80, (11.58, 6.30, TOP), .50),
    ('sit', 59.80, 60.12, V(11.58, 6.30, TOP), V(10.9, 5.8, 2.0)),
    ('to', 60.12, HIT_TRAY, lambda: tray(60)[0] - V(0, 0, .11), .06),
    ('to', HIT_TRAY, HIT_BOWL[0], lambda: dish(0, 60)[0] - V(0, 0, .10), .16),
    ('to', HIT_BOWL[0], HIT_BOWL[1], lambda: dish(1, 60)[0] - V(0, 0, .10), .22),
    ('to', HIT_BOWL[1], HIT_BOWL[2], lambda: dish(2, 60)[0] - V(0, 0, .10), .22),
    ('to', HIT_BOWL[2], HIT_BOWL[3], lambda: dish(3, 60)[0] - V(0, 0, .10), .22),
    ('to', HIT_BOWL[3], 64.35, lambda: TRAY_HI + V(0, 0, .012), .25),
    ('sit', 64.35, 65.45, TRAY_HI + V(0, 0, .012), V(9.4, 6.2, 1.8)),
    _hop(65.45, 65.90, (*CLEAN[0], F), .10),
    ('roll', CLEAN_T[0], CLEAN_T[1], CLEAN, F),
    ('look', 68.75, 71.65, V(*CLEAN[-1], F)),
    _hop(71.65, 71.95, (10.60, 5.55, F), .07),
    _hop(71.98, 72.25, tuple(UNDER), .05),
    ('sit', 72.25, 78.45, UNDER, V(9.7, 5.25, .7)),
    ('fn', 78.45, 85.2, lambda t: (hold_point(t), LAND_YAW + 180 * smooth((t - 82.25) / .3)
                                 + 130 * smooth((t - 82.8) / .35))),
    ('fn', 85.2, 200, lambda t: _onhead(t)),
]


@functools.lru_cache(maxsize=None)
def _headtop_rest():
    p = dict(CHEF_REST)
    blend(p, SITTING, 1.0)
    blend(p, dict(head_pitch=-8, chest=-4), 1.0)
    p['x'], p['y'], p['yaw'], p['z'] = P_LAND[0], P_LAND[1], LAND_YAW, .15 - .70 + F
    return chef_point(p, 'headtop') - V(0, 0, .012)


def _onhead(t):
    u = smooth((t - 85.2) / .8)
    mid = fwd(LAND_YAW, .10) * math.sin(math.pi * u)
    return hold_point(t) * (1 - u) + _headtop_rest() * u + mid, LAND_YAW + 310 + 38 * u


SPROUT = [(0, 1), (4.6, 1), (5.1, 1.15), (6.0, 1.3), (7.3, 1.3), (7.95, .2), (8.85, .2), (9.05, 1.35), (9.6, 1.1),
          (15.4, 1.1), (15.7, 1.35), (16.3, 1.3), (16.6, .45), (17.1, 1.1), (25.6, 1.1), (26.5, 1.3), (29.6, 1.0),
          (29.95, 1.35), (31.6, 1.1), (34.9, 1.1), (35.1, 1.35), (36.2, 1.3), (40.7, 1.3), (41.2, .9), (42.6, .65),
          (44.7, .60), (46.4, .04), (53.25, .04), (53.42, 1.35), (55.35, 1.25), (55.5, .55), (55.62, .55), (55.8, 1.2),
          (68.7, 1.1), (72.9, .25), (73.3, 0), (82.2, 0), (82.6, .55), (83.2, .6), (83.5, .8), (84.1, 1.05), (84.7, 1.35),
          (200, 1.35)]
GREY = [(CLEAN_T[0], 0), (CLEAN_T[1], 1), (82.2, 1), (82.5, .12), (84.5, 0)]
WILT = [(68.8, 0), (72.9, 1), (82.4, 1), (84.6, 0)]


@functools.lru_cache(maxsize=None)
def _end(i):
    """Where step i leaves the bun."""
    s = PLAN[i]
    if s[0] in ('hop', 'leap', 'press', 'hide', 'look', 'sit'):
        return s[3]
    if s[0] == 'rise':
        return s[4]
    if s[0] == 'roll':
        return V(*s[3][-1], s[4])
    if s[0] == 'to':
        return s[3]()
    if s[0] == 'fnhop':
        return s[3](s[2])
    if s[0] == 'scuttle':
        return V(*CHASE[-1], F)
    return s[3](s[2])[0]


@functools.lru_cache(maxsize=20000)
def _bun(t):
    i = next((k for k, s in enumerate(PLAN) if t <= s[2]), len(PLAN) - 1)
    s = PLAN[i]
    kind, t0, t1 = s[0], s[1], s[2]
    st = dict(pos=V(0, 0, 0), yaw=0.0, sxy=1.0, sz=1.0, tilt=(0.0, 0.0), visible=True, arm=0.0, flat=0.0)
    if t < t0 and i:                         # between two steps: where the last one ended
        st['pos'] = _end(i - 1)
        st['yaw'] = _bun(PLAN[i - 1][2])['yaw']
        return st
    u = clamp((t - t0) / max(1e-6, t1 - t0))
    if kind == 'sit':
        tgt = chef_point_at(t, 'face') if isinstance(s[4], str) else s[4]
        y = yaw_to(s[3], tgt)
        y0 = _bun(PLAN[i - 1][2])['yaw'] if i else y
        st.update(pos=s[3], yaw=lerp_angle(y0, y, smooth((t - t0) / .22)))
    elif kind in ('hop', 'fnhop', 'to', 'leap'):
        p0 = _end(i - 1)
        held = kind == 'to' and t0 in HITS
        if held:                         # still squashed against what it just hit, then off
            u = clamp((t - t0 - HOLD) / max(1e-6, t1 - t0 - HOLD))
        p1 = s[3](t) if kind == 'fnhop' else s[3]() if kind == 'to' else s[3]
        if kind == 'leap':
            p = p0 * (1 - u) + p1 * u + V(0, 0, .25 * math.sin(math.pi * u))
        else:
            p = p0 * (1 - u) + p1 * u + V(0, 0, 4 * s[4] * u * (1 - u))
        d = np.linalg.norm((p1 - p0)[:2])
        sz = 1 + (.22 if d > .25 else .08) * (2 * u - 1) ** 2
        st.update(pos=p, yaw=yaw_to(p0, p1) if d > .10 else _bun(PLAN[i - 1][2])['yaw'], sz=sz, sxy=1 / math.sqrt(sz),
                  tilt=(0, 14 * (1 - 2 * u) if d > .25 else 0))
        if held and t < t0 + HOLD:
            q = 1 - (t - t0) / HOLD
            st.update(sz=1 - .28 * q, sxy=1 + .16 * q, tilt=(0, 0))
    elif kind == 'roll':
        path = _clean if s[3] is CLEAN else Path(s[3])
        k = profile(u, 'run')
        p, tan = path.at(k), path.tangent(k)
        turns = max(1, round(path.length / (2 * math.pi * R_BUN) * (1.0 if path.length < 2 else .55)))
        a = 360 * turns * k
        yaw = math.degrees(math.atan2(tan[1], tan[0]))
        st.update(pos=V(*p, s[4] + R_BUN) - rot(0, 0, yaw) @ rot(0, a, 0) @ V(0, 0, R_BUN), yaw=yaw, tilt=(0, a))
    elif kind == 'scuttle':
        k = .04 + .96 * profile(u, 'run')
        p, tan = _chase.at(k), _chase.tangent(k)
        ph = k * 26
        sq = abs(math.cos(math.pi * ph)) ** 6
        st.update(pos=V(*p, F + .05 * abs(math.sin(math.pi * ph))), yaw=math.degrees(math.atan2(tan[1], tan[0])),
                  tilt=(10 * math.sin(math.pi * ph), 12), sz=1 - .2 * sq, sxy=1 + .1 * sq)
    elif kind == 'hide':
        st.update(pos=s[3], visible=False)
    elif kind == 'rise':
        e = smooth(u)
        st.update(pos=s[3] * (1 - e) + s[4] * e, yaw=yaw_to(s[3], s[5]), sz=1 + .25 * math.sin(math.pi * u))
    elif kind == 'press':
        st.update(pos=s[3] + V(0, 0, -.02 * u), yaw=yaw_to(s[3], V(11.2, 5.3, .8)), arm=window(u, .05, .6, .1, .3))
    elif kind == 'look':
        y = yaw_to(s[3], V(10.85, 5.72, 1.1)) + 118 * window(t, 70.0, 70.4, .15) - 122 * window(t, 70.68, 71.1, .15)
        y += 150 * window(t, 60, 69.3, .2)                    # (out of breath: we see its face, all grey)
        diz = window(t, 68.75, 69.2, .05, .3)
        st.update(pos=s[3], yaw=y + 25 * diz * math.sin(2 * math.pi * 2 * t),
                  tilt=(16 * diz * math.sin(2 * math.pi * 2.3 * t),
                        -20 * window(t, 69.5, 69.85, .15) - 20 * window(t, 71.2, 71.45, .12)))
    else:
        p, yaw = s[3](t)
        st.update(pos=p, yaw=yaw)
    return st


FLAT_SZ, FLAT_SXY = .14, 1.9


def bun_state(t):
    st = dict(_bun(round(t, 5)))
    st['sprout'] = track(t, SPROUT)
    if 68.9 < t < 72.9:                       # the sprout flickers: running out
        f = lerp(2.0, 4.5, (t - 68.9) / 4)
        st['sprout'] += .28 * math.sin(2 * math.pi * f * (t - 68.9))
    st['grey'], st['wilt'] = track(t, GREY), track(t, WILT)

    def squash(k, a):
        st['sz'] *= 1 + a * k
        st['sxy'] *= 1 - .45 * a * k
    k = window(t, 5.5, 7.3, .35, .4)          # waiting for the pat: stretches its head up, quivers
    if k > 0:
        st['tilt'] = (0, -8 * k)
        squash(k, .12 * (1 + .3 * math.sin(2 * math.pi * 6 * t)))
    squash(window(t, 7.75, 8.75, .3), -.16)   # sinks
    squash(window(t, 15.75, 16.2, .15), .14)  # chest out
    squash(window(t, 35.1, 36.2, .12), .12)
    squash(window(t, 45.2, 53.2, .9, .1), -.14)
    squash(window(t, 53.25, 53.7, .08), .18)
    if 20.75 < t < TOSS:                      # under the tower: pressed a little
        st['sz'] *= .88 + .05 * math.sin(2 * math.pi * 3.4 * t)
        st['sxy'] *= 1.06
    for s in PLAN:                            # landing squash, take-off crouch
        if s[0] in ('hop', 'fnhop', 'to'):
            d = t - s[2]
            if 0 < d < .4:
                e = math.exp(-d / .07) * math.cos(2 * math.pi * 5.5 * d)
                st['sz'] *= 1 - .34 * e
                st['sxy'] *= 1 + .19 * e
            d0 = s[1] - t
            if 0 < d0 < .08:
                st['sz'] *= 1 - .18 * (1 - d0 / .08)
                st['sxy'] *= 1 + .1 * (1 - d0 / .08)
    if 72.4 < t < TL.IMPACT:                  # lies down
        k = smooth((t - 72.45) / .25)
        st['sz'] *= lerp(1, .55, k)
        st['sxy'] *= lerp(1, 1.3, k)
    elif TL.IMPACT <= t < 82.2:               # is sat on
        st['sz'], st['sxy'], st['flat'] = FLAT_SZ, FLAT_SXY, 1.0
        if t < 78.45:
            st['pos'] = V(*UNDER[:2], F + .002)
        else:
            flop = 10 * math.sin(2 * math.pi * 1.6 * t) * math.exp(-(t - 79.3) / .5) if t > 79.3 else 0
            st['tilt'] = (flop, track(t, [(78.9, 0), (79.3, -78)]))
    elif 82.2 <= t < 84.9:                    # is blown up again
        u = clamp((t - 82.2) / .42)
        bo = 1 + (u - 1) ** 2 * (3.4 * (u - 1) + 2.4)
        st['sz'], st['sxy'] = lerp(FLAT_SZ, 1, bo), lerp(FLAT_SXY, 1, min(1.15, bo))
        st['flat'] = 1.0 if u < .4 else 0.0
        st['tilt'] = (0, -78 * (1 - smooth(u / .8)))
        pt = PAT(t)
        st['sz'] *= 1 - .20 * pt
        st['sxy'] *= 1 + .09 * pt
    if t > 86.1:
        st['sz'] *= 1 + .08 * abs(math.sin(2 * math.pi * 1.7 * t)) * window(t, 86.2, 87.3, .1)
    return st


def landings():
    """[(t, kind, height)] touchdowns, for the 啵s."""
    return [(s[2], s[0], s[4]) for s in PLAN if s[0] in ('hop', 'fnhop', 'to')]


# ================================================================== flour prints
def _when(path, T, kind, xy):
    """When something walking `path` over T first comes nearest xy."""
    us = np.linspace(0, 1, 400)
    P = np.array([path.at(profile(u, kind)) for u in us])
    return T[0] + (T[1] - T[0]) * us[int(np.argmin(np.linalg.norm(P - np.array(xy), axis=1)))]


@functools.lru_cache(maxsize=None)
def footprints():
    """[(place, size, yaw, t_on, t_off)]"""
    out = []
    us = np.linspace(0, 1, 300)
    ease = np.array([profile(x, 'run') for x in us])
    for (a, b), (ta, tb), off0 in ((ROLL1, (beat(21), beat(23)), 17.9), (ROLL2, (beat(24) + .05, beat(26)), 17.2)):
        for k in range(9):
            f = (k + .5) / 9
            u = us[int(np.argmin(np.abs(ease - f)))]
            x, y = lerp(a[0], b[0], f), lerp(a[1], b[1], f) + (.028 if k % 2 else -.028)
            out.append((V(x, y, TOP + .008), .026, 0, ta + (tb - ta) * u + .05, off0 + .18 * k))
    for k, (x, y) in enumerate(WHACK):
        out.append((V(x, y, TOP + .008), .040, 45, beat(29 + k) + .02, beat(29 + k) + .40 if k < 3 else 25.0))
    n = int(_chase.length / .145)
    for k in range(3, n):
        f = k / n
        p, tan = _chase.at(f), _chase.tangent(f)
        side = V(-tan[1], tan[0]) * (.035 if k % 2 else -.035)
        u = us[int(np.argmin(np.abs(.04 + .96 * ease - f)))]
        on = CHASE_T[0] + (CHASE_T[1] - CHASE_T[0]) * u
        off = _when(_clean, CLEAN_T, 'run', p) if p[0] > 6.7 else 67.3
        out.append((V(p[0] + side[0], p[1] + side[1], F + .016), .034, math.degrees(math.atan2(tan[1], tan[0])),
                    on + .03, off))
    return out


def noren_angles(t):
    a = np.zeros(4)
    d = t - 47.25
    if d > 0:
        e = math.exp(-max(0., d - .4) / .5) * math.cos(2 * math.pi * 1.2 * max(0., d - .4)) * smooth(d / .25)
        a += V(16, 58, 58, 16) * e
    return a


def passage_angles(t):
    a = np.zeros(2)
    for tp, s, amp in ((9.4, 1, 24), (10.6, 1, 10), (40.0, 1, 12), (40.35, 1, 24), (48.6, 1, 24), (55.25, -1, 22)):
        d = (t if t < 55.5 else TL.world(t)) - tp
        if d > 0:
            a += s * amp * math.exp(-d / .5) * math.cos(2 * math.pi * 1.6 * d) * smooth(d / .06) * V(1, .8)
    w = t if t < 55.5 else TL.world(t)           # he barges through with the tray: it swings right up, falls back once we're past
    a += 72 * smooth((w - 53.70) / .28) * (1 - smooth((w - 54.85) / .4)) * V(1, .85)
    return a


def sack_squash(t):
    d = t - TL.BURST
    if 0 < d < 1:
        e = math.exp(-d / .12) * math.cos(2 * math.pi * 6 * d)
        return 1 + .12 * e, 1 - .16 * e
    return 1.0, 1.0


# ================================================================== soft blobs
N_FLOUR = 260
_fl = np.random.RandomState(7)
FD = _fl.normal(size=(N_FLOUR, 3))
FD[:, 2] = np.abs(FD[:, 2]) * 1.4 + .3
FD /= np.linalg.norm(FD, axis=1)[:, None]
FS, FR = _fl.uniform(.8, 3.8, N_FLOUR), _fl.uniform(.05, .16, N_FLOUR)
FP, FDL = _fl.uniform(0, 2 * math.pi, (N_FLOUR, 3)), _fl.uniform(0, .12, N_FLOUR)


def flour(t):
    Bb = Blobs(N_FLOUR)
    tau = t - TL.BURST
    if not (0 < tau < 4.6):
        return Bb
    tt = np.maximum(0, tau - FDL)
    d = FS * (1 - np.exp(-2.4 * tt)) / 2.4
    pos = V(*SACK, SACK_TOP) + FD * d[:, None] + .12 * np.sin(.9 * tt[:, None] + FP) * np.minimum(1, tt[:, None] / .6)
    pos[:, 2] = np.maximum(pos[:, 2] - .07 * tt * tt, F + .05)
    r = FR * (.35 + .65 * (1 - np.exp(-2 * tt)))
    Bb.pos, Bb.scl = pos, np.stack([r, r, r * .85], 1)
    Bb.alpha = np.clip(.62 - .2 * tt, 0, .62) * (tt > 0)
    Bb.col = np.tile([.97, .95, .90], (N_FLOUR, 1))
    return Bb


PUFFS = [   # (t, place, n, size, speed, colour)
    (36.65, lambda: V(*P_BOWLS, F + 1.1), 34, .085, .9, (.97, .95, .9)),
    (53.8, lambda: V(*STEAMER, STEAMER_TOP), 20, .07, .8, (1, 1, 1)),
    (TL.IMPACT, lambda: V(*P_LAND, F + .05), 26, .06, 1.1, (.86, .83, .78)),
    (82.25, lambda: hold_point(82.25), 26, .05, .7, (.80, .77, .72)),
]
N_PUFFS = sum(p[2] for p in PUFFS)


def puffs(t):
    Bb = Blobs(N_PUFFS)
    i = 0
    for k, (t0, at, m, size, sp, col) in enumerate(PUFFS):
        d = t - t0
        if 0 < d < 1.3:
            r = np.random.RandomState(80 + k)
            dr = r.normal(size=(m, 3)) * V(1, 1, .6)
            dr /= np.linalg.norm(dr, axis=1)[:, None]
            s = sp * r.uniform(.4, 1, m) * (1 - math.exp(-3.2 * d)) / 1.6
            Bb.pos[i:i + m] = at() + dr * s[:, None] + V(0, 0, .08 * d)
            rr = size * r.uniform(.6, 1.3, m) * (.4 + .6 * min(1, d / .3))
            Bb.scl[i:i + m] = np.stack([rr] * 3, 1)
            Bb.alpha[i:i + m] = .6 * (1 - d / 1.3)
            Bb.col[i:i + m] = col
        i += m
    return Bb


N_SOUP = 15 * 4
_so = np.random.RandomState(19)
SOUP_V = _so.normal(size=(N_SOUP, 3)) * V(.30, .30, .32) + V(0, 0, .25)
SOUP_R = _so.uniform(.012, .030, N_SOUP)
SOUP_COL = [(.80, .30, .08), (.85, .55, .12), (.30, .48, .10), (.66, .22, .10)]


def soup(t):
    """Drops and morsels thrown out of the four bowls; each bowl's fly back in with it."""
    Bb = Blobs(N_SOUP)
    tau = TL.world(t) - TL.SLIP - .18
    if tau <= 0.03:
        return Bb
    tf = min(tau, TL.W_FRZ - TL.SLIP - .18)
    for k in range(4):
        sl = slice(15 * k, 15 * k + 15)
        p = _bowl_fly(k, tf)[0] + SOUP_V[sl] * (tf / .6) + V(0, 0, .03)
        s = 1.0
        if t > GO_BOWL[k]:
            u = smooth((t - GO_BOWL[k] - .02) / .38)
            p = p * (1 - u) + (dish(k, t)[0] + V(0, 0, .04)) * u
            s = 1 - smooth((u - .85) / .15)
        r = SOUP_R[sl] * s * smooth(tau / .15)
        Bb.pos[sl], Bb.scl[sl] = p, np.stack([r, r, r * 1.15], 1)
        Bb.alpha[sl] = 1.0 * (r > 1e-4)
        Bb.col[sl] = SOUP_COL[k]
    return Bb


if __name__ == '__main__':
    last = lastc = None
    for i in range(TL.NFRAMES):
        t = i / 24
        b, c, g = bun_state(t), chef_pose(t), guest_pose(t)
        assert np.isfinite(b['pos']).all() and all(np.isfinite(v) for v in c.values()), t
        q = V(c['x'], c['y'], c['z'])
        if last is not None and np.linalg.norm(b['pos'] - last) > .45:
            print('JUMP bun %.2f' % t, np.round(last, 2), np.round(b['pos'], 2))
        if lastc is not None and np.linalg.norm(q - lastc) > .30:
            print('JUMP chef %.2f' % t, np.round(lastc, 2), np.round(q, 2))
        last, lastc = b['pos'], q
        if i % 48 == 0:
            print('%5.1f bun %s  chef %.2f %.2f %.2f %.0f' % (t, np.round(b['pos'], 2), c['x'], c['y'], c['z'], c['yaw']))
    print('prints', len(footprints()))
