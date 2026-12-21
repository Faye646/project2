"""《包子时间》90 秒剧情版: the one timeline (pure Python). 3D (b9_blender), sound and burn-ins (b9_post) read it.

The bun is the lead: it wants one pat on the head. Three helps go wrong, then it stops time ONCE to save the chef.
"""
FPS = 24
DUR = 90.0
NFRAMES = int(DUR * FPS)          # 2160
BEAT = 37.648 / 64                # kitchen.ogg, 102 bpm
BEAT_PHASE = 0.025
MUSIC_START = 0.0


def beat(k):
    return BEAT_PHASE + k * BEAT


BURST = beat(54)                  # 31.79  噗
SLIP = 54.85                      # his foot lands on the print (world time = film time up to here)
PRESS = 55.50                     # 叮: time stops (once)
RESUME = 73.0
FREEZE_IN = (55.50, 55.80)
FREEZE_OUT = (73.0, 73.2)
TITLE = 87.5
CLANG = 89.0

# number, start, end, camera, what happens
SHOTS = [
    (1, 0.0, 4.9, '案台侧面，慢推', '开张第一天。厨师擦亮一只碗，包子在旁边看'),
    (2, 4.9, 7.0, '近景', '厨师拍拍碗。包子凑过头去等着，那只手却拿走了抹布'),
    (3, 7.0, 10.0, '包子特写，慢推', '芽垂下来；看见厨师在忙，芽一下立起：我也要帮忙！'),
    (4, 10.0, 15.2, '大堂，前景包子、后景厨师', '帮忙一：学厨师擦桌子，用身体在桌上滚'),
    (5, 15.2, 17.0, '桌面近景', '很得意，回头一看：一整排面粉脚印'),
    (6, 17.0, 20.0, '正对厨师，慢慢推近', '他擦一个，它又印一个，最后干脆跳到他头上'),
    (7, 20.0, 22.0, '案台低机位', '帮忙二：钻到八只碗底下，顶起来就走'),
    (8, 22.0, 26.0, '跟着碗塔横移', '碗塔左摇右晃，厨师左扑右扑'),
    (9, 26.0, 29.5, '中景，向上', '包子高兴得一弹，碗全飞起来；厨师一只只接住'),
    (10, 29.5, 31.2, '从包子背后看面粉袋', '帮忙三：它盯上了面粉袋，厨师拼命摇头'),
    (11, 31.2, 36.5, '对着面粉袋和厨师，不动', '噗！全屋变白；粉散开，厨师成了雪人，只剩两只眼睛在眨'),
    (12, 36.5, 38.4, '低一点的中景', '厨师伸手去抓，包子从他两腿中间溜走'),
    (13, 38.4, 41.5, '贴地，在包子前面倒退', '它以为在玩，一路跑一路印脚印；被抓住'),
    (14, 41.5, 44.2, '灶台侧面', '被放进空蒸笼，盖上盖子'),
    (15, 44.2, 47.0, '蒸笼里面，不动', '很黑，只有一条光。芽慢慢垂下去'),
    (16, 47.0, 50.0, '从蒸笼缝里看出去', '第一位客人掀开门帘，走进来坐下'),
    (17, 50.0, 52.6, '从厨师背后跟着走', '厨师端着满满一托盘菜，高高兴兴往外走'),
    (18, 52.6, 53.95, '还是背后，接着走', '他前面的地上，是它留下的脚印'),
    (19, 53.95, 55.5, '还是背后，他一脚踩上去', '踩中，滑倒；人、托盘、四碗菜全飞起来'),
    (20, 55.5, 59.8, '不切镜头，绕着半空的厨师转', '包子按下芽，时间停住'),
    (21, 59.8, 65.6, '跟着包子走，碰一下定格一下', '会弹：在碗间穿梭，把托盘顶平、四碗菜弹回去'),
    (22, 65.6, 68.9, '贴地，从厨师身下看出去，不动', '会黏：把地上的面粉滚干净，自己滚成灰包子'),
    (23, 68.9, 73.0, '贴地，几乎不动', '芽开始闪。厨师还在半空，没有垫子；它自己躺了下去'),
    (24, 73.0, 77.5, '中景，切一下客人', '噗叽。托盘稳稳落进手里；客人鼓掌，厨师一脸茫然'),
    (25, 77.5, 87.5, '近景，慢推', '他揭下一张包子饼，吹鼓；拍拍它的头，放到发髻上'),
    (26, 87.5, 90.0, '片名', '画面外：嘀嘀！……哐当'),
]
MOVEMENTS = [('想被夸', 0.0, 10.0), ('帮倒忙：擦桌 · 搬碗 · 面粉', 10.0, 36.5), ('被关起来', 36.5, 47.0),
             ('出事', 47.0, 55.5), ('包子时间（唯一的高潮）', 55.5, 73.0), ('被夸了', 73.0, 87.5), ('片名', 87.5, 90.0)]
SPEEDS = [('正常', 0.0, 55.5), ('时间停住', 55.5, 73.0), ('正常', 73.0, 90.0)]


def _s(x):
    x = min(1.0, max(0.0, x))
    return x * x * (3 - 2 * x)


def speed(t):
    a, b = FREEZE_IN
    c, d = FREEZE_OUT
    if t <= a or t >= d:
        return 1.0
    if t < b:
        return 1 - _s((t - a) / (b - a))
    return 0.0 if t <= c else _s((t - c) / (d - c))


_W = None
_DT = 1 / 960


def world(t):
    global _W
    if _W is None:
        n = int((DUR + 1) / _DT) + 2
        _W = [0.0] * n
        for i in range(1, n):
            _W[i] = _W[i - 1] + 0.5 * (speed((i - 1) * _DT) + speed(i * _DT)) * _DT
    i = max(0.0, t) / _DT
    k = min(int(i), len(_W) - 2)
    return _W[k] * (1 - i + k) + _W[k + 1] * (i - k)


W_FRZ = world(60.0)


def film_after(w):
    """The film time (after the freeze) at which the world's time is w."""
    t = RESUME
    while world(t) < w:
        t += _DT
    return t


IMPACT = film_after(SLIP + 1.0)   # 噗叽


def _at(L, t):
    for s in L:
        if s[-4 if len(s) == 5 else 1] <= t < s[-3 if len(s) == 5 else 2]:
            return s
    return L[-1]


def shot_at(t):
    return _at(SHOTS, t)


def movement_at(t):
    return _at(MOVEMENTS, t)


def speed_label(t):
    return _at(SPEEDS, t)[0]


if __name__ == '__main__':
    print('freeze world', W_FRZ, 'impact', IMPACT, 'burst', BURST)
    for k in range(16, 56):
        print(k, round(beat(k), 2), end='  ')
