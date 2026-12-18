"""《包子时间》三维预演: the one timeline everything keys on (pure Python, no Blender).

The script (包子时间_一分钟动画剧本.pdf / its Claude Doc): 60 s, one take, 12 shots in 6 movements, time frozen
24.0-39.0 s and a 0.2x slow motion at 50.3-52.4 s. The 3D layer (bt_blender.py) and the sound and burn-ins
(bt_post.py) both read their times from here, so a note like "shot 3 is too long" is one edit here.
"""
import math

FPS = 24
DUR = 60.0
NFRAMES = int(DUR * FPS)            # 1440 frames, 0 … 1439

# ------------------------------------------------------------------ the music's beat
# Unity/Assets/Resources/Audio/Music/kitchen.ogg: 16 bars of 4 beats in 37.648 s, its beats 25 ms in.
BEAT = 37.648 / 64                  # 0.588 s (102 bpm)
BEAT_PHASE = 0.025
MUSIC_START = 10.35 - BEAT_PHASE - 9 * BEAT     # the kitchen music comes in so that beat 9 is the bun's first 啵


def beat(k):
    """Film time of the kitchen music's k-th beat."""
    return MUSIC_START + BEAT_PHASE + k * BEAT


# ------------------------------------------------------------------ the shots (the script's shot table)
# (number, start, end, camera, what happens) — the burn-in shows the camera line.
SHOTS = [
    (1, 0.0, 5.0, '黑底缓慢前推，穿过色点，从蓝门帘的缝钻进店', '色点长成清晨的饭馆'),
    (2, 5.0, 10.0, '转进厨房，绕到厨师身后，跟着他走进大堂', '水池边拧抹布，包子贴在他背上一起出来，蹦向一号桌'),
    (3, 10.0, 16.0, '沿包子的抛物线飞，每次落地轻轻一震', '啵—擦、啵—擦，三四号桌没擦到'),
    (4, 16.0, 21.0, '跟包子飞进厨房，掠过灶台，停在案台边', '切—跳—切—跳，一屁股坐进面粉袋'),
    (5, 21.0, 25.0, '快速推近厨师，然后定住', '乱到顶：面粉、溢锅、碗倒；包子按芽'),
    (6, 25.0, 31.0, '子弹时间：绕半空的厨师转 270°，扎进面粉云', '时间停了，世界变成色点'),
    (7, 31.0, 39.0, '跟包子在静止的空间里穿行：贴地、绕桌、钻凳子', '碗和面粉倒回去，擦亮三四号桌，按回锅盖'),
    (8, 39.0, 43.0, '急速拉回厨师身后，恢复正常速度', '扑空摔倒，一切都好好的，包子不见了'),
    (9, 43.0, 50.0, '从蒸笼正上方慢慢下降，穿过蒸汽', '掀开蒸笼，六个包子，拿一个不是，又一个不是'),
    (10, 50.0, 53.0, '变速：0.2 倍速，绕蒸笼转 90°，再回正常', '芽弹起来，两人都笑了'),
    (11, 53.0, 56.0, '跟着两人退到门口', '香烧完，两个包子叠在一起，掀开门帘'),
    (12, 56.0, 60.0, '一路后退升高，飞出门、越过店顶', '饭馆缩成立体模型，色点聚成片名'),
]

# the pacing diagram: 6 movements, and how fast time runs
MOVEMENTS = [('开场', 0.0, 5.0), ('两头跑', 5.0, 21.0), ('乱到顶', 21.0, 25.0), ('包子时间', 25.0, 39.0),
             ('找包子', 39.0, 53.0), ('开张', 53.0, 60.0)]

FREEZE_IN = (24.0, 24.3)            # the bun presses its sprout: time slows to a stop
FREEZE_OUT = (39.0, 39.25)          # it presses again: time runs again
SLOW = (50.3, 50.45, 51.95, 52.4)   # down to 0.2x, held, back up to 1x
SLOW_RATE = 0.2

SPEEDS = [('正常 1×', 0.0, 24.0), ('定格 0×', 24.0, 39.0), ('正常 1×', 39.0, 50.3), ('慢放 0.2×', 50.3, 52.4),
          ('正常 1×', 52.4, 60.0)]


def _smooth(x):
    x = min(1.0, max(0.0, x))
    return x * x * (3 - 2 * x)


def speed(t):
    """How fast the world's time runs at film time t (1 normal, 0 frozen)."""
    a, b = FREEZE_IN
    c, d = FREEZE_OUT
    if t <= a:
        v = 1.0
    elif t < b:
        v = 1.0 - _smooth((t - a) / (b - a))
    elif t <= c:
        v = 0.0
    elif t < d:
        v = _smooth((t - c) / (d - c))
    else:
        v = 1.0
    s0, s1, s2, s3 = SLOW
    if s0 < t < s3:
        if t < s1:
            k = _smooth((t - s0) / (s1 - s0))
        elif t <= s2:
            k = 1.0
        else:
            k = 1.0 - _smooth((t - s2) / (s3 - s2))
        v *= 1.0 - k * (1.0 - SLOW_RATE)
    return v


_W = None
_DT = 1.0 / 960


def world(t):
    """World time at film time t: stops during the freeze, crawls in the slow motion."""
    global _W
    if _W is None:
        n = int(DUR / _DT) + 2
        _W = [0.0] * n
        for i in range(1, n):
            _W[i] = _W[i - 1] + 0.5 * (speed((i - 1) * _DT) + speed(i * _DT)) * _DT
    i = max(0.0, t) / _DT
    k = min(int(i), len(_W) - 2)
    f = i - k
    return _W[k] * (1 - f) + _W[k + 1] * f


W_FREEZE = None


def w_freeze():
    """The world time the freeze holds."""
    return world(FREEZE_IN[1] + 0.01)


def shot_at(t):
    for s in SHOTS:
        if s[1] <= t < s[2]:
            return s
    return SHOTS[-1]


def movement_at(t):
    for m in MOVEMENTS:
        if m[1] <= t < m[2]:
            return m
    return MOVEMENTS[-1]


def speed_label(t):
    for s in SPEEDS:
        if s[1] <= t < s[2]:
            return s[0]
    return SPEEDS[-1][0]


# ------------------------------------------------------------------ the story beats (film seconds)
# The 3D layer builds its motion from these; the sound mix places its effects on them.

T1_LAND = beat(9)       # 10.35  the bun's first 啵, on table 1 (off the chef's back)
T2_LAND = beat(13)      # 12.70
T3_LAND = beat(15)      # 13.88
T4_LAND = beat(16)      # 14.47
BURST = beat(26)        # 20.35  噗: the bun sits in the flour sack
PRESS1 = 24.0           # 叮: time stops
PRESS2 = 38.6           # 叮: the bun presses again
FALL = 39.45            # 咚: the chef lands on the floor
GONG = 55.5             # 锵: the door is open
INCENSE_OUT = 53.4      # the incense has burnt down (film time)

if __name__ == '__main__':
    for k in range(8, 27):
        print(k, round(beat(k), 3))
    for t in (23.9, 24.1, 24.3, 30, 39.0, 39.2, 40, 50.3, 51, 52.4, 53, 60):
        print(t, round(world(t), 3))
