"""汴河两岸 · the market street (买菜的街), a white model (the user, 2026-11-30: "买菜的地图参考江南百景图，玩家会走过去买菜。
你先出个map属于那里的白模型，要一组 … 是要一个街道，但是你把他们都我们这个游戏风格化"). After her pictures: the street
(ChatGPT 图像 01_43_37: shops along a paved street, a canal with a boat and an arched bridge, lamp posts, a city gate) and
the three shops' sheets, each front, side and plan (01_43_47-2 肉铺, -3 菜铺, -4 调料铺), modelled the way the shop is
(level_kit, street_kit: rounded, chunky, the roofs' corners swept up), for the game's camera (from the lower right, 30°
down): the shops along the street's upper side face it and the camera, the canal runs along its lower side.

The street runs along y (on screen from the lower left to the upper right): the player comes over the bridge from the
far bank (Spot_Start), walks up the street past the grain stall, the 菜铺, the 肉铺, the egg stall by the boat landing and
the 调料铺 to the little square under the city gate; each shop's counter has its spot (Spot_Shop_*) where the haggling
happens. Where trees will stand (the user draws them) there is a ring of stone (Spot_Tree_*). No plants or flowers: the
user supplies those.

    blender -b --factory-startup --python build_market_street.py -- [<out_dir>] [--no-render]

Writes <out_dir>/SM_MarketStreet.blend/.fbx, palette.json, and renders/: overview (clay and flat colour), the walk
up the street at eye height, the whole map from above, and each shop front, side, plan and close (shop_<name>_*.png).
"""
import math
import os
import sys

import bmesh
import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import level_kit as K  # noqa: E402
import street_kit as S  # noqa: E402

ARGS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(next((a for a in ARGS if not a.startswith('--')), os.path.join(HERE, 'MarketStreet')))
RENDER = '--no-render' not in ARGS

S.register()
K.begin('SM_MarketStreet', 'market')
K.set_floor(-10.0)   # (nothing stands on the shop's floor height here: every box keeps its bottom)
F = S.FLOOR

STREET_X0, STREET_X1 = 0.0, 6.4        # the street, across
Y0, Y1 = -19.0, 30.0                   # along it, to the gate
CANAL_X0, CANAL_X1 = 6.65, 12.65       # the canal's walls
WATER = -1.0                           # its water
BED = -2.05                            # the footings of its walls, the bridge and the gate (below the bed)
BED_EDGE, BED_MID = -1.28, -1.92       # the bed: shallow by the walls, deep in the middle (clear water shows it)
BANK_X1 = 16.4                         # the far bank's walkway
GATE_Y0, GATE_Y1 = 30.0, 33.5
SHOPS = {}                             # name: (pivot, W, D) for the renders
TREES = []


# ---------------------------------------------------------------- the shops (after the user's three sheets)

def post(fr, x, y, h, w=0.2):
    fr.bx(x - 0.17, x + 0.17, y - 0.17, y + 0.17, F, F + 0.12, 'Stone', r=0.04)
    fr.bx(x - w / 2, x + w / 2, y - w / 2, y + w / 2, F + 0.12, h, 'Timber', r=0.03)


def shop_shell(name, P, W, D, bays, H=2.8, front_lattice=False, grp='MK_Shops'):
    """A shop's stone platform and floor, its timber frame (posts, beams, the purlins the roof rests on), its back wall
    and its gables (stone below, plaster in a timber grid above, a lattice window in the one the camera sees), the
    lantern arms at its front corners. Returns the frame and the roof (built into its own object)."""
    fr = K.Prop(name + '_Frame', grp, (0, 0, 0), off=P, turn=90)
    roof = S.CurvedRoof(0.0, W, 0.0, D, rest=H, pitch=23.0, ov_f=0.62, ov_b=0.5, ov_g=(0.42, 0.42), ridge_h=0.2)   # (as low as the sheets draw it)
    # the platform, an apron beside it for what stands outside, a step down to the street, the floor's flagstones
    fr.bx(-0.25, W + 0.25, -0.4, D + 0.2, 0.0, F - 0.02, 'Stone', r=0.03)
    fr.bx(-1.05, -0.25, 0.4, D - 0.2, 0.0, 0.1, 'Stone', r=0.025)
    fr.bx(0.35, W - 0.35, -0.82, -0.4, 0.0, 0.075, 'Stone', r=0.02)
    j = 0
    v = 0.0
    while v < D - 0.05:
        dv = min(0.48, D - v)
        u = -0.2 - (0.31 if j % 2 else 0.0)
        while u < W:
            a, b = max(u, -0.2), min(u + 0.62, W + 0.2)
            if b - a > 0.15:
                fr.bx(a + 0.012, b - 0.012, v - 0.35 + 0.012 if j == 0 else v + 0.012, v + dv - 0.012, F - 0.03, F, 'StoneFloor', r=0.012)
            u += 0.62
        v += dv
        j += 1
    # posts: the front's at the bays, the back's, the gables' middles
    xs = [0.1] + [sum(bays[:k]) for k in range(1, len(bays))] + [W - 0.1]
    for x in xs:
        post(fr, x, 0.1, H)
        post(fr, x, D - 0.1, H)
    for x in (0.1, W - 0.1):
        post(fr, x, D / 2, H)
    # beams: across the front (额枋) and its purlin, with their ends out past the corners; the back's; the gables' tie beams
    fr.bx(0.0, W, 0.02, 0.18, H - 0.44, H - 0.22, 'Timber', r=0.025)
    fr.bx(-0.3, W + 0.3, -0.04, 0.24, H - 0.22, H, 'Timber', r=0.03)
    fr.bx(0.0, W, D - 0.18, D - 0.02, H - 0.44, H - 0.22, 'Timber', r=0.025)
    fr.bx(-0.3, W + 0.3, D - 0.24, D + 0.04, H - 0.22, H, 'Timber', r=0.03)
    for x in (0.1, W - 0.1):
        fr.bx(x - 0.09, x + 0.09, 0.0, D, H - 0.44, H - 0.22, 'Timber', r=0.025)
    # the back wall: stone, then plaster up to the beam
    fr.bx(0.2, W - 0.2, D - 0.16, D - 0.04, F, 0.95, 'Stone', r=0.02)
    fr.bx(0.2, W - 0.2, D - 0.15, D - 0.05, 0.95, H - 0.44, 'Plaster', r=0.015)
    # the gables
    under = roof.under
    tri = [(0.0, H - 0.22), (D, H - 0.22), (D, under(D) + 0.03), (roof.yr, under(roof.yr) + 0.03), (0.0, under(0.0) + 0.03)]
    for side, (a0, a1) in ((0, (0.04, 0.16)), (1, (W - 0.16, W - 0.04))):
        fr.bx(a0, a1, 0.2, D - 0.2, F, 0.95, 'Stone', r=0.02)
        fr.bx(a0 + 0.01, a1 - 0.01, 0.2, D - 0.2, 0.95, H - 0.44, 'Plaster', r=0.015)
        S.prism(fr, tri, 'x', a0 + 0.01, a1 - 0.01, 'Plaster')
    # the left gable (the camera's side): stone courses, its timber grid proud of the plaster, a lattice window, the gable
    # truss (king post, collar)
    S.stone_courses(fr, 0.2, D - 0.2, 0.04, 0.04, F, 0.95, rows=2, length=0.55, seed=len(name), axis='y', toward=-1)
    fr.bx(-0.02, 0.07, 0.1, D - 0.1, 0.95, 1.05, 'Timber', r=0.015)
    fr.bx(-0.02, 0.07, 0.1, D - 0.1, 1.9, 2.0, 'Timber', r=0.015)
    for v in (D * 0.3, D * 0.7):
        fr.bx(-0.02, 0.07, v - 0.06, v + 0.06, 1.05, H - 0.44, 'Timber', r=0.015)
    vc, ww = (D * 0.7 + D - 0.1) / 2, min(0.8, D * 0.3 - 0.35)   # (between the back stud and the back post)
    M = Matrix.Translation((0.03, vc, 0.0)) @ Matrix.Rotation(-math.pi / 2, 4, 'Z')
    S.lattice(fr, -ww / 2, ww / 2, 1.12, 1.84, -0.03, M=M, dx=0.16, dz=0.18)
    fr.bx(-0.02, 0.07, D * 0.42, D * 0.58, H - 0.22, under(roof.yr), 'Timber', r=0.015)   # (the king post, up the gable)
    zc = H + (under(roof.yr) - H) * 0.45
    tn = math.tan(roof.th)
    va, vb = (zc - H) / tn, D - (zc - H) / tn
    fr.bx(-0.02, 0.07, va + 0.06, vb - 0.06, zc, zc + 0.1, 'Timber', r=0.015)
    # lantern arms out from the front corners, a brace under each
    for sx, x in ((-1, 0.1), (1, W - 0.1)):
        S.beam(fr, (x, 0.1, H - 0.62), (x + sx * 0.85, 0.1, H - 0.62), 0.09, 'Timber')
        S.beam(fr, (x, 0.1, H - 1.02), (x + sx * 0.45, 0.1, H - 0.64), 0.06, 'Timber')
    # lattice panels in the outer bays' outer ends, a board wall under each
    if front_lattice:
        for a, b in ((0.2, 0.82), (W - 0.82, W - 0.2)):
            fr.bx(a, b, 0.02, 0.14, F, 1.05, 'Wood', r=0.015)
            S.lattice(fr, a, b, 1.05, H - 0.46, 0.04, dx=0.16, dz=0.22)
    rp = K.Prop(name + '_Roof', grp, (0, 0, 0), off=P, turn=90)
    roof.build(rp)
    rp.finish()
    SHOPS[name] = (P, W, D)
    return fr, roof


def shop_front(name, P, W, bays, H, cloth, hem, emblem, scallops, grp='MK_Shops', left_awning=True, right_awning=True):
    """The front: the awnings over the outer bays, the banner with the shop's emblem over the middle one, the lanterns
    on the corner arms."""
    cl = K.Prop(name + '_Cloth', grp, (0, 0, 0), off=P, turn=90)
    a, b = bays[0], bays[0] + bays[1]
    if left_awning:
        S.awning(cl, 0.2, a - 0.1, H - 0.46, reach=0.78, drop=0.6, mat=cloth, hem_mat=hem, scallops=scallops)
    if right_awning:
        S.awning(cl, b + 0.1, W - 0.2, H - 0.46, reach=0.78, drop=0.6, mat=cloth, hem_mat=hem, scallops=scallops)
    S.banner(cl, a + 0.16, b - 0.16, H - 0.98, H - 0.12, y=-0.07, emblem=emblem)   # (its foot as high as the awnings' hems)
    for x in (-0.65, W + 0.65):
        S.lantern(cl, x, 0.1, H - 0.67, r=0.21, h=0.46)
    cl.finish()


def butcher(P):
    """肉铺 (01_43_47-2): red awnings, the pig on its banner; the counter with slabs of pork under a rail of hams on the
    left, the chopping block with its cleaver and a small table on the right, sausages hung there, baskets of meat; the
    back shelf of jars, a tub; barrels and a straw bundle outside by its gable."""
    W, D, bays, H = 6.0, 4.0, (2.1, 1.8, 2.1), 2.8
    fr, roof = shop_shell('Butcher', P, W, D, bays, H, front_lattice=True)
    fr.finish()
    shop_front('Butcher', P, W, bays, H, 'ClothRed', 'ClothRed', 'pig', scallops=False)
    g = K.Prop('Butcher_Goods', 'MK_Shops', (0, 0, 0), off=P, turn=90)
    S.counter(g, 0.9, 2.05, 0.42, 1.0, h=0.8)
    top = F + 0.8
    for u, v in ((1.1, 0.62), (1.5, 0.78), (1.88, 0.6), (1.3, 0.85)):
        S.produce(g, 'slab', u, v, top, 0.07)
    for u in (0.45, 1.95):   # (the rail hangs from the beam on two rods, right behind the awning, as the sheet has it)
        S.sweep(g, [(u, 0.85, H - 0.44), (u, 0.85, F + 2.05)], [0.012, 0.012], 'Iron', n=5)
    for x, y, z in S.rail(g, 0.35, 2.05, 0.85, F + 2.05, hooks=6):
        S.hang_meat(g, x, y, z, 'ham', 1.25)
    S.stump(g, 4.35, 1.15)
    S.table(g, 4.98, 5.8, 0.55, 1.12, h=0.72)
    g.bx(5.1, 5.65, 0.65, 1.0, F + 0.72, F + 0.76, 'Wood', r=0.01)
    S.produce(g, 'slab', 5.38, 0.83, F + 0.76, 0.075)
    for u in (4.25, 5.85):
        S.sweep(g, [(u, 1.3, H - 0.44), (u, 1.3, F + 2.05)], [0.012, 0.012], 'Iron', n=5)
    for x, y, z in S.rail(g, 4.15, 5.9, 1.3, F + 2.05, hooks=3):
        S.hang_meat(g, x, y, z, 'ham', 1.05)
    S.basket(g, 4.5, 0.4, r=0.22, h=0.2, fill='meatchunk', fill_r=0.06)
    S.basket(g, 5.45, 0.3, r=0.2, h=0.18, fill='meatchunk', fill_r=0.055)
    S.basket(g, 0.45, 0.45, r=0.2, h=0.18, fill='cabbage', fill_r=0.06)

    def jars(k):
        if k == 0:
            return [lambda p, x, y, z: S.jar(p, x, y, z, r=0.2, h=0.4)] * 3
        if k == 1:
            return [lambda p, x, y, z: S.basket(p, x, y, z, r=0.17, h=0.12, fill='egg', fill_r=0.04),
                    lambda p, x, y, z: p.bx(x - 0.16, x + 0.16, y - 0.12, y + 0.12, z, z + 0.2, 'Wood', r=0.02),
                    lambda p, x, y, z: S.jar(p, x, y, z, r=0.13, h=0.26, lid='cap')]
        return [lambda p, x, y, z: S.porcelain(p, x, y, z, r=0.09, h=0.18, kind='jar')] * 4
    S.shelf(g, 1.7, 3.9, D - 0.6, D - 0.2, h=1.75, tiers=3, items=jars)
    S.barrel(g, 5.25, 3.3, r=0.36, h=0.55)
    S.bench(g, 0.6, 1.4, 3.0, 3.35)
    S.sweep(g, [(0.3, 1.9, F + 2.0), (0.3, 3.3, F + 2.0)], [0.03, 0.03], 'Timber', n=8)
    for v in (2.2, 2.65, 3.1):
        S.hang_meat(g, 0.3, v, F + 1.9, 'ham', 0.8)
    S.barrel(g, -0.6, 1.25, z0=0.1, r=0.27, h=0.6, cover=True)
    S.barrel(g, -0.6, 2.0, z0=0.1, r=0.25, h=0.55)
    S.straw_bundle(g, -0.55, 2.9, z0=0.1)
    g.finish()
    K.marker('Spot_Shop_Butcher', (P[0] + 1.3, P[1] + 1.5, 0.05), 'MK_Spots')


def greengrocer(P):
    """菜铺 (01_43_47-3): green awnings, the cabbage on its banner; on the left a two-tier display of crates (carrots,
    leeks, bok choy, radishes; cabbages and napa behind) with a bench before it, on the right crates of eggplants,
    mushrooms and potatoes and a big basket of melons, melons and pumpkins along the right wall, the back shelves of
    baskets and the work table, gourds hanging from the front beam; baskets outside by its gable."""
    W, D, bays, H = 6.0, 4.0, (2.1, 1.8, 2.1), 2.8
    fr, roof = shop_shell('Greengrocer', P, W, D, bays, H, front_lattice=False)
    fr.finish()
    shop_front('Greengrocer', P, W, bays, H, 'ClothGreen', 'ClothGreen', 'cabbage', scallops=True)
    g = K.Prop('Greengrocer_Goods', 'MK_Shops', (0, 0, 0), off=P, turn=90)
    g.bx(0.2, 2.9, 0.65, 1.55, F, F + 0.42, 'Wood', r=0.02)
    for (a, b), kind, s in (((0.24, 0.9), 'carrot', 0.06), ((0.9, 1.58), 'leek', 0.055), ((1.58, 2.24), 'greens', 0.07),
                            ((2.24, 2.86), 'radish', 0.075)):
        S.crate(g, a, b, 0.7, 1.5, z0=F + 0.42, h=0.26, fill=kind, s=s, tilt=16)
    g.bx(0.2, 2.1, 1.6, 2.3, F, F + 0.72, 'Wood', r=0.02)
    S.crate(g, 0.24, 1.14, 1.64, 2.26, z0=F + 0.72, h=0.26, fill='cabbage', s=0.11)
    S.crate(g, 1.16, 2.06, 1.64, 2.26, z0=F + 0.72, h=0.26, fill='napa', s=0.1)
    S.bench(g, 1.0, 2.5, 0.22, 0.52)
    S.basket(g, 0.42, 0.35, r=0.17, h=0.15, fill='pepper', fill_r=0.045)
    g.bx(0.2, 0.85, 2.45, 3.2, F, F + 0.45, 'Wood', r=0.02)
    S.crate(g, 0.22, 0.83, 2.48, 3.17, z0=F + 0.45, h=0.24, fill='greens', s=0.075)
    S.crate(g, 0.22, 0.8, 3.3, 3.85, z0=F, h=0.4)

    def baskets(k):
        kinds = (['melon', 'greens'], ['pumpkin', 'potato'], ['egg', 'mushroom'])[k % 3]
        return [lambda p, x, y, z, kd=kd: S.basket(p, x, y, z, r=0.2, h=0.14, fill=kd, fill_r=0.05 if kd in ('egg', 'mushroom', 'potato') else 0.07)
                for kd in kinds]
    S.shelf(g, 1.0, 2.3, D - 0.52, D - 0.15, h=1.5, tiers=3, items=baskets)
    S.shelf(g, 2.5, 3.8, D - 0.52, D - 0.15, h=1.5, tiers=3, items=baskets)
    S.barrel(g, 4.75, 3.55, r=0.24, h=0.55)
    S.basket(g, 5.5, 3.5, r=0.36, h=0.3)
    S.basket(g, 2.2, 3.05, r=0.22, h=0.25, fill='egg', fill_r=0.04)
    S.table(g, 2.6, 4.5, 2.55, 3.15, h=0.78)
    g.bx(2.85, 3.5, 2.7, 3.0, F + 0.78, F + 0.82, 'Wood', r=0.012)
    S.basket(g, 4.0, 2.85, z0=F + 0.78, r=0.16, h=0.1)
    g.bx(5.3, 5.9, 1.5, 2.85, F, F + 0.38, 'Wood', r=0.02)
    S.crate(g, 5.32, 5.88, 2.2, 2.82, z0=F + 0.38, h=0.26, fill='melon', s=0.1)
    S.crate(g, 5.32, 5.88, 1.53, 2.15, z0=F + 0.38, h=0.26, fill='pumpkin', s=0.1)
    g.bx(3.35, 5.15, 0.95, 1.65, F, F + 0.48, 'Wood', r=0.02)
    for (a, b), kind, s in (((3.38, 3.98), 'eggplant', 0.06), ((3.98, 4.58), 'mushroom', 0.06), ((4.58, 5.12), 'potato', 0.07)):
        S.crate(g, a, b, 1.0, 1.6, z0=F + 0.48, h=0.24, fill=kind, s=s, tilt=14)
    S.crate(g, 3.7, 4.45, 0.3, 0.85, h=0.26, fill='potato', s=0.07)
    S.basket(g, 5.35, 0.55, r=0.36, h=0.26, fill='melon', fill_r=0.11)
    for u in (0.55, 0.95, 1.35, 4.65, 5.05, 5.45):
        S.gourd(g, u, 0.1, H - 0.44)
    S.basket(g, -0.6, 1.0, z0=0.1, r=0.3, h=0.24, fill='melon', fill_r=0.1)
    S.crate(g, -0.9, -0.3, 1.55, 2.15, z0=0.1, h=0.26, fill='mushroom', s=0.06)
    S.bench(g, -0.95, -0.35, 2.5, 3.45, z0=0.1)
    g.finish()
    K.marker('Spot_Shop_Greengrocer', (P[0] + 1.3, P[1] + 1.6, 0.05), 'MK_Spots')


def seasoning(P):
    """调料铺 (01_43_48-4): blue awnings with cream valances, the jar on its banner; the long spice counter of six
    heaps, a basket of chilies and a blue-and-white jar on a barrel on the left, shelves of small jars along the left
    wall and of bottles along the right, the back shelf with its three big red-tied jars, a mortar on a table, a box of
    salt and two big wine jars on the right; strings of chilies and garlic at the left post, herbs from the beam; outside,
    the tall lantern pole with its red flag and a bench."""
    W, D, bays, H = 6.4, 4.0, (2.2, 2.0, 2.2), 2.8
    fr, roof = shop_shell('Seasoning', P, W, D, bays, H, front_lattice=False)
    fr.finish()
    shop_front('Seasoning', P, W, bays, H, 'ClothBlue', 'ClothCream', 'jar', scallops=True)
    g = K.Prop('Seasoning_Goods', 'MK_Shops', (0, 0, 0), off=P, turn=90)
    S.spice_tray(g, 1.75, 4.15, 0.45, 1.0, h=0.86, n=6)
    S.barrel(g, 0.55, 0.6, r=0.24, h=0.5)
    S.porcelain(g, 0.55, 0.6, F + 0.5, r=0.17, h=0.38, kind='vase')
    S.basket(g, 1.25, 0.42, r=0.3, h=0.22, fill='chili', fill_r=0.06)

    def small_jars(k):
        return [lambda p, x, y, z, k=k, i=i: S.porcelain(p, x, y, z, r=0.085, h=0.17 + 0.03 * ((i + k) % 2), kind='jar' if (i + k) % 2 else 'vase')
                for i in range(4)]
    S.shelf(g, 0.2, 0.6, 1.25, 3.6, h=1.75, tiers=3, items=small_jars)

    def bottles(k):
        return [lambda p, x, y, z, i=i: S.bottle(p, x, y, z, r=0.05, h=0.22 + 0.04 * (i % 2)) if i % 3 else
                p.bx(x - 0.1, x + 0.1, y - 0.08, y + 0.08, z, z + 0.14, 'Porcelain', r=0.015) for i in range(6)]
    S.shelf(g, W - 0.6, W - 0.2, 1.25, 3.6, h=1.75, tiers=3, items=bottles)

    def back(k):
        if k == 1:
            return [lambda p, x, y, z: S.jar(p, x, y, z, r=0.2, h=0.38)] * 3
        return [lambda p, x, y, z: S.jar(p, x, y, z, r=0.11, h=0.22, lid='cap', mat='Glaze')] * 5
    S.shelf(g, 1.6, 4.6, D - 0.55, D - 0.18, h=1.9, tiers=3, items=back)
    S.table(g, 3.0, 3.8, 2.3, 2.8, h=0.75)
    S.mortar(g, 3.25, 2.55, F + 0.75)
    S.jar(g, 3.6, 2.5, F + 0.75, r=0.08, h=0.16, lid='cap', mat='Pumpkin')
    S.barrel(g, 1.05, 3.1, r=0.25, h=0.5)
    g.lathe([(0.0, 0.0), (0.21, 0.0), (0.18, 0.06), (0.0, 0.08)], (1.05, 3.1, F + 0.5), 'Grain', n=12, r=0.0)
    g.bx(4.45, 5.05, 0.42, 0.95, F, F + 0.45, 'Wood', r=0.02)
    S.ball(g, (4.75, 0.68, F + 0.45), 0.22, 'Grain', squash=(1.2, 1.0, 0.35))
    S.stool(g, 4.75, 1.3)
    S.jar(g, 5.5, 0.62, r=0.3, h=0.62)
    S.jar(g, 5.95, 1.3, r=0.27, h=0.56)
    for u, kind in ((0.28, 'chili'), (0.45, 'chili'), (0.7, 'garlic')):
        S.string_of(g, u, 0.05, H - 0.46, n=9, kind=kind, length=1.15)
    for u in (3.95, 4.15):
        S.string_of(g, u, 0.45, H - 0.46, n=4, kind='herb', length=0.6)
    S.lamp_post(g, -0.75, -0.25, z0=0.0, h=3.4, arm=(-1, 0))
    S.bench(g, -1.0, -0.4, 0.55, 1.35, z0=0.1)
    S.basket(g, -0.7, 0.95, z0=0.52, r=0.18, h=0.14, fill='garlic', fill_r=0.045)
    g.finish()
    K.marker('Spot_Shop_Seasoning', (P[0] + 1.3, P[1] + 2.9, 0.05), 'MK_Spots')


# ---------------------------------------------------------------- the street's other buildings

def house(name, P, W, D=4.4, turn=90, door='planks', seed=0):
    """A two-storey house of the street (the reference's, kept plain): stone platform and base, the ground floor's
    plank doors and a lattice window, the upper floor's gallery on brackets with its railing and lattice windows, plaster
    gables in a timber grid, the swept-up roof."""
    g = 'MK_Houses'
    fr = K.Prop(name + '_Frame', g, (0, 0, 0), off=P, turn=turn)
    H1, F2, H2 = 2.55, 2.72, 4.75
    fr.bx(-0.2, W + 0.2, -0.35, D + 0.1, 0.0, F - 0.02, 'Stone', r=0.03)
    fr.bx(-0.2, W + 0.2, -0.36, D + 0.1, F - 0.03, F, 'StoneFloor', r=0.015)
    for x in (0.1, W / 2, W - 0.1):
        post(fr, x, 0.1, H2)
        post(fr, x, D - 0.1, H2)
    for bay, (a, b) in enumerate(((0.2, W / 2 - 0.1), (W / 2 + 0.1, W - 0.2))):
        if (bay + seed) % 2 == 0:   # plank doors
            n = max(2, round((b - a) / 0.22))
            for i in range(n):
                x0 = a + (b - a) * i / n
                fr.bx(x0 + 0.008, x0 + (b - a) / n - 0.008, 0.06, 0.14, F, H1 - 0.05, 'Wood', r=0.012)
            fr.bx(a, b, 0.04, 0.16, H1 - 0.6, H1 - 0.5, 'Timber', r=0.012)
        else:   # a low wall and a lattice window over it
            fr.bx(a, b, 0.05, 0.16, F, 1.05, 'Wood', r=0.015)
            S.lattice(fr, a, b, 1.05, H1 - 0.15, 0.06, dx=0.18, dz=0.22)
    fr.bx(-0.05, W + 0.05, 0.0, 0.2, H1, F2, 'Timber', r=0.025)                   # the floor beam
    fr.bx(-0.1, W + 0.1, -0.45, 0.2, F2 - 0.06, F2, 'Wood', r=0.02)               # the gallery's floor
    for x in (0.25, W / 2, W - 0.25):
        S.beam(fr, (x, 0.1, H1 - 0.45), (x, -0.4, F2 - 0.08), 0.09, 'Timber')     # its brackets
    for x in [0.0 + i * (W / 8) for i in range(9)]:
        fr.bx(x - 0.03, x + 0.03, -0.43, -0.37, F2, F2 + 0.72, 'Timber', r=0.01)
    fr.bx(-0.1, W + 0.1, -0.44, -0.36, F2 + 0.68, F2 + 0.76, 'Timber', r=0.012)
    fr.bx(-0.1, W + 0.1, -0.43, -0.37, F2 + 0.18, F2 + 0.24, 'Timber', r=0.01)
    fr.bx(0.2, W - 0.2, 0.06, 0.16, F2, F2 + 0.7, 'Plaster', r=0.015)
    S.lattice(fr, 0.2, W - 0.2, F2 + 0.7, H2 - 0.42, 0.06, dx=0.2, dz=0.22)
    fr.bx(0.0, W, 0.02, 0.18, H2 - 0.42, H2 - 0.22, 'Timber', r=0.025)
    fr.bx(-0.3, W + 0.3, -0.04, 0.24, H2 - 0.22, H2, 'Timber', r=0.03)
    fr.bx(0.2, W - 0.2, D - 0.16, D - 0.04, F, H2 - 0.42, 'Plaster', r=0.015)
    fr.bx(-0.3, W + 0.3, D - 0.24, D + 0.04, H2 - 0.22, H2, 'Timber', r=0.03)
    roof = S.CurvedRoof(0.0, W, 0.0, D, rest=H2, pitch=27.0, ov_f=0.75, ov_b=0.5, ov_g=(0.4, 0.4), back_tiles=False)
    under = roof.under
    tri = [(0.0, H2 - 0.22), (D, H2 - 0.22), (D, under(D) + 0.03), (roof.yr, under(roof.yr) + 0.03), (0.0, under(0.0) + 0.03)]
    for a0, a1 in ((0.04, 0.16), (W - 0.16, W - 0.04)):
        fr.bx(a0, a1, 0.2, D - 0.2, F, 0.95, 'Stone', r=0.02)
        fr.bx(a0 + 0.01, a1 - 0.01, 0.2, D - 0.2, 0.95, H2 - 0.42, 'Plaster', r=0.015)
        fr.bx(a0 - 0.05, a0 + 0.03, 0.1, D - 0.1, H1, F2, 'Timber', r=0.015)
        S.prism(fr, tri, 'x', a0 + 0.01, a1 - 0.01, 'Plaster')
    fr.bx(-0.02, 0.07, D * 0.42, D * 0.58, H2 - 0.22, under(roof.yr), 'Timber', r=0.015)
    fr.finish()
    rp = K.Prop(name + '_Roof', g, (0, 0, 0), off=P, turn=turn)
    roof.build(rp)
    rp.finish()


def stall(name, P, W, D, cloth, goods, turn=0):
    """A street stall: four posts, a cloth roof sloping to the front with a scalloped hem, a table across its front and
    what it sells (goods(p, W, D))."""
    p = K.Prop(name, 'MK_Stalls', (0, 0, 0), off=P, turn=turn)
    for x, y, h in ((0.08, 0.08, 2.04), (W - 0.08, 0.08, 2.04), (0.08, D - 0.08, 2.36), (W - 0.08, D - 0.08, 2.36)):
        p.bx(x - 0.13, x + 0.13, y - 0.13, y + 0.13, 0.0, 0.1, 'Stone', r=0.03)
        p.bx(x - 0.05, x + 0.05, y - 0.05, y + 0.05, 0.1, h, 'Timber', r=0.015)
    S.awning(p, -0.12, W + 0.12, 2.48, reach=D + 0.32, drop=0.42, mat=cloth, scallops=True, y0=D + 0.05, stays=False)
    goods(p, W, D)
    p.finish()


def bun_goods(p, W, D):
    S.table(p, 0.15, W - 0.15, 0.2, 0.85, h=0.78, z0=0.0)
    for x in (0.55, 1.25):
        S.steamer(p, x, 0.52, 0.78, r=0.24, n=3)
    S.basket(p, W - 0.55, 0.52, z0=0.78, r=0.24, h=0.12, fill='bun', fill_r=0.07)
    S.bench(p, 0.3, W - 0.3, D - 0.45, D - 0.15, z0=0.0)
    S.jar(p, W - 0.35, D - 0.3, 0.0, r=0.18, h=0.36, lid='cap', mat='Porcelain')


def egg_goods(p, W, D):
    S.table(p, 0.15, W - 0.15, 0.2, 0.85, h=0.75, z0=0.0)
    for i, kind in enumerate(('egg', 'potato', 'egg')):
        S.basket(p, 0.5 + i * (W - 1.0) / 2, 0.52, z0=0.75, r=0.22, h=0.12, fill=kind, fill_r=0.045 if kind == 'egg' else 0.06)
    S.basket(p, 0.45, -0.25, z0=0.0, r=0.28, h=0.22, fill='potato', fill_r=0.07)
    S.crate(p, W - 0.85, W - 0.25, -0.55, -0.05, z0=0.0, h=0.28, fill='egg', s=0.045)
    S.stool(p, W / 2, D - 0.35, z0=0.0)


def grain_goods(p, W, D):
    """面米铺, as a stall: sacks of flour, rice and beans with their mouths rolled down, a measuring box, a steelyard."""
    p.bx(0.1, W - 0.1, 0.15, D - 0.15, 0.0, 0.3, 'Wood', r=0.02)
    for i, (mat, r) in enumerate((('Grain', 0.22), ('Bun', 0.22), ('Potato', 0.2), ('Grain', 0.22))):
        S.sack(p, 0.4 + i * (W - 0.8) / 3, 0.6, z0=0.3, r=r, h=0.5, mat=mat)
    for i in range(2):
        S.sack(p, 0.6 + i * 1.0, D - 0.45, z0=0.3, r=0.24, h=0.6, open_top=False)
    p.bx(W - 0.75, W - 0.35, -0.35, 0.05, 0.0, 0.26, 'Wood', r=0.02)
    S.ball(p, (W - 0.55, -0.15, 0.26), 0.16, 'Grain', squash=(1.1, 1.1, 0.4))
    S.sweep(p, [(W - 0.25, 0.1, 2.0), (W - 0.25, 0.1, 1.5)], [0.008, 0.008], 'Iron', n=4)
    S.sweep(p, [(W - 0.55, 0.1, 1.5), (W + 0.05, 0.1, 1.5)], [0.015, 0.015], 'Wood', n=5)
    p.lathe([(0.0, 0.0), (0.12, 0.0), (0.12, 0.03), (0.0, 0.03)], (W - 0.5, 0.1, 1.2), 'Iron', n=12, r=0.0)
    S.sweep(p, [(W - 0.5, 0.1, 1.5), (W - 0.5, 0.1, 1.23)], [0.006, 0.006], 'Iron', n=4)


# ---------------------------------------------------------------- the street, the canal, the bridge, the gate

def ground_and_paving():
    """The ground under the map (beside the canal, cut for it), the street's flagstones in running bond, the square's
    and the far bank's, the canal's bed and water."""
    gp = K.Prop('MK_Ground', 'MK_Street', (0, 0, 0))
    gp.bx(-34.0, CANAL_X0, -44.0, 56.0, -0.08, -0.01, 'Ground', r=0)
    gp.bx(CANAL_X1, 36.0, -44.0, 56.0, -0.08, -0.01, 'Ground', r=0)
    gp.finish()
    riverbed()
    wp = K.Prop('MK_Water', 'MK_Street', (0, 0, 0))   # (one surface: the water's colour is the bed's, seen through it)
    tmp = bmesh.new()
    vs = [tmp.verts.new(Vector(v)) for v in ((CANAL_X0 - 0.12, -44.0, WATER), (CANAL_X1 + 0.12, -44.0, WATER),
                                            (CANAL_X1 + 0.12, GATE_Y1, WATER), (CANAL_X0 - 0.12, GATE_Y1, WATER))]
    tmp.faces.new(vs)
    wp._commit(tmp, 'Water')
    wp.finish()


def bed_z(x, y):
    u = min(1.0, max(0.0, (x - CANAL_X0) / (CANAL_X1 - CANAL_X0)))
    z = BED_EDGE + (BED_MID - BED_EDGE) * math.sin(math.pi * u) ** 0.8
    return z + 0.035 * math.sin(x * 2.3 + y * 0.9) * math.sin(y * 1.7 - x * 0.6)


def riverbed():
    """The canal's bed, a trough of sand from wall to wall (into them a little), and pebbles and flat stones strewn on it,
    more of them by the walls; all seen through the water."""
    import random as _r
    rb = K.Prop('MK_RiverBed', 'MK_Canal', (0, 0, 0))
    xs = [CANAL_X0 - 0.15] + [CANAL_X0 + (CANAL_X1 - CANAL_X0) * k / 12 for k in range(13)] + [CANAL_X1 + 0.15]
    ys = [-44.0 + 1.0 * k for k in range(82)]
    tmp = bmesh.new()
    grid = [[tmp.verts.new(Vector((x, y, bed_z(x, y) if CANAL_X0 <= x <= CANAL_X1 else BED_EDGE))) for x in xs] for y in ys]
    for j in range(len(ys) - 1):
        for i in range(len(xs) - 1):
            tmp.faces.new((grid[j][i], grid[j][i + 1], grid[j + 1][i + 1], grid[j + 1][i]))
    rb._commit(tmp, 'RiverBed')
    rng = _r.Random(19)
    for k in range(520):
        y = rng.uniform(-40.0, GATE_Y0 + 3.0)
        edge = rng.random() < 0.55
        if edge:   # (most by the walls, where the water is clearest)
            side = rng.random() < 0.5
            x = (CANAL_X0 + rng.uniform(0.05, 1.3)) if side else (CANAL_X1 - rng.uniform(0.05, 1.3))
        else:
            x = rng.uniform(CANAL_X0 + 0.3, CANAL_X1 - 0.3)
        r = rng.uniform(0.035, 0.11) if rng.random() < 0.85 else rng.uniform(0.13, 0.24)
        mat = rng.choice(('Pebble', 'Pebble', 'PebbleDark', 'PebbleWarm'))
        z = bed_z(x, y)
        S.ball(rb, (x, y, z + r * 0.18), r, mat, squash=(1.0, rng.uniform(0.65, 1.0), rng.uniform(0.32, 0.55)), segs=(10, 6))
    rb.finish()
    pv = K.Prop('MK_Paving', 'MK_Street', (0, 0, 0))

    def lay(x0, x1, y0, y1, along_x=True, L=1.1, Wd=0.55):
        j, y = 0, y0
        while y < y1 - 0.05:
            dy = min(Wd, y1 - y)
            x = x0 - (L / 2 if j % 2 else 0.0)
            while x < x1:
                a, b = max(x, x0), min(x + L, x1)
                if b - a > 0.12:
                    pv.bx(a + 0.02, b - 0.02, y + 0.02, y + dy - 0.02, -0.03, 0.0, 'Paving', r=0.015)
                x += L
            y += dy
            j += 1
    lay(STREET_X0, STREET_X1 + 0.25, -40.0, GATE_Y0)
    lay(-12.5, STREET_X0, 21.6, GATE_Y0)
    lay(CANAL_X1, BANK_X1, -40.0, GATE_Y0, L=0.9, Wd=0.5)
    pv.bx(STREET_X0 - 0.12, STREET_X0, -40.0, 21.6, -0.03, 0.02, 'Stone', r=0.01)   # (the kerb along the shops)
    pv.finish()


def embankment():
    """The canal's stone walls in courses, their coping, the balustrade along the street's side (open for the bridge and
    the landing's steps), low posts along the far bank's edge."""
    e = K.Prop('MK_Embankment', 'MK_Canal', (0, 0, 0))
    yA, yB = -40.0, GATE_Y0
    S.stone_courses(e, yA, yB, CANAL_X0, 0.03, BED, -0.03, rows=5, length=1.0, seed=3, axis='y', toward=1)
    e.bx(CANAL_X0 - 0.4, CANAL_X0 - 0.14, yA, yB, BED, -0.03, 'Stone', r=0)
    e.bx(CANAL_X0 - 0.3, CANAL_X0 + 0.1, yA, yB, -0.03, 0.1, 'Stone', r=0.02)
    S.stone_courses(e, yA, yB, CANAL_X1, 0.03, BED, -0.03, rows=5, length=1.0, seed=5, axis='y', toward=-1)
    e.bx(CANAL_X1 + 0.14, CANAL_X1 + 0.4, yA, yB, BED, -0.03, 'Stone', r=0)
    e.bx(CANAL_X1 - 0.1, CANAL_X1 + 0.3, yA, yB, -0.03, 0.1, 'Stone', r=0.02)
    gaps = ((-14.35, -11.05), (8.6, 10.6))
    y = yA + 0.4
    while y < yB - 0.2:
        if not any(a - 0.3 < y < b + 0.3 for a, b in gaps):
            e.bx(CANAL_X0 - 0.26, CANAL_X0 - 0.02, y - 0.12, y + 0.12, 0.1, 0.92, 'Stone', r=0.03)
            e.bx(CANAL_X0 - 0.28, CANAL_X0, y - 0.14, y + 0.14, 0.92, 1.0, 'Stone', r=0.03)
            y2 = y + 1.8
            if y2 < yB - 0.2 and not any(a - 0.3 < y2 < b + 0.3 for a, b in gaps) and not any(y < a < y2 for a, b in gaps):
                e.bx(CANAL_X0 - 0.22, CANAL_X0 - 0.06, y + 0.12, y2 - 0.12, 0.72, 0.84, 'Stone', r=0.025)
                e.bx(CANAL_X0 - 0.2, CANAL_X0 - 0.08, y + 0.12, y2 - 0.12, 0.1, 0.62, 'Stone', r=0.02)
        y += 1.8
    y = yA + 0.6
    while y < yB:
        if not (-14.6 < y < -10.8):
            e.bx(CANAL_X1 + 0.02, CANAL_X1 + 0.22, y - 0.1, y + 0.1, 0.1, 0.45, 'Stone', r=0.03)
        y += 2.4
    e.finish()


def landing_and_boat():
    """The landing (河埠头): steps down along the wall to a stone platform at the water, a mooring post; the boat beside
    it with its arched matting canopy, baskets of greens at its bow, an oar at its stern."""
    l = K.Prop('MK_Landing', 'MK_Canal', (0, 0, 0))
    n, y = 8, 8.75
    for k in range(n):
        z = -0.11 * (k + 1)
        l.bx(CANAL_X0, CANAL_X0 + 1.05, y + 0.4 * k, y + 0.4 * (k + 1), BED, z, 'Stone', r=0.02)
    l.bx(CANAL_X0, CANAL_X0 + 1.4, y + 0.4 * n, y + 0.4 * n + 1.6, BED, WATER + 0.12, 'Stone', r=0.03)
    l.lathe([(0.0, 0.0), (0.1, 0.0), (0.1, 0.65), (0.07, 0.72), (0.0, 0.72)], (CANAL_X0 + 1.2, y + 0.4 * n + 1.4, WATER + 0.12), 'Stone', n=10)
    l.finish()
    # the boat
    b = K.Prop('MK_Boat', 'MK_Canal', (0, 0, 0))
    x0, y0, L, B = CANAL_X0 + 2.25, 10.6, 5.2, 1.5
    import bmesh
    T = b.off
    tmp = bmesh.new()
    rings = []
    N = 14
    for i in range(N + 1):
        t = i / N
        w = B / 2 * (math.sin(math.pi * t) ** 0.55) + 0.06
        top = WATER + 0.34 + 0.3 * (2 * t - 1) ** 4
        keel = WATER - 0.28 * (math.sin(math.pi * t) ** 0.5) - 0.02
        pts = []
        for k in range(9):
            a = math.pi * k / 8
            pts.append(Vector((x0 - w * math.cos(a), y0 + L * t, keel + (top - keel) * (1 - math.sin(a)) ** 0.7 if k not in (0, 8) else top)))
        rings.append([tmp.verts.new(T @ q) for q in pts])
    for ra, rb in zip(rings, rings[1:]):
        for k in range(8):
            tmp.faces.new((ra[k], ra[k + 1], rb[k + 1], rb[k]))
    for i in range(N):
        tmp.faces.new((rings[i][8], rings[i][0], rings[i + 1][0], rings[i + 1][8]))
    tmp.faces.new([v for v in rings[0]])
    tmp.faces.new([v for v in reversed(rings[-1])])
    bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)
    b._commit(tmp, 'Boat')
    # the canopy over its middle: an arch of matting
    cy0, cy1 = y0 + 1.7, y0 + 3.3
    R = B / 2 * 0.92
    zc = WATER + 0.42
    arc = [(x0 + R * math.cos(math.pi * k / 10), zc + R * 0.9 * math.sin(math.pi * k / 10)) for k in range(11)]
    inner = [(x0 + (R - 0.05) * math.cos(math.pi * k / 10), zc + (R - 0.05) * 0.9 * math.sin(math.pi * k / 10)) for k in range(11)]
    S.prism(b, arc + list(reversed(inner)), 'y', cy0, cy1, 'Matting')
    for yy in (cy0 + 0.05, (cy0 + cy1) / 2, cy1 - 0.05):
        S.sweep(b, [(x, yy, z + 0.02) for x, z in arc], [0.025] * len(arc), 'Wood', n=5)
    for i, kind in enumerate(('cabbage', 'greens', 'melon')):
        S.basket(b, x0 + (-0.3 + 0.3 * (i % 2)), y0 + 0.75 + 0.42 * i, z0=WATER + 0.3, r=0.22, h=0.18, fill=kind, fill_r=0.07)
    S.sweep(b, [(x0 + 0.2, y0 + L - 0.3, WATER + 0.6), (x0 + 0.35, y0 + L + 1.2, WATER - 0.05)], [0.03, 0.03], 'Wood', n=6)
    S.ball(b, (x0 + 0.37, y0 + L + 1.3, WATER - 0.06), 0.12, 'Wood', squash=(0.4, 1.5, 0.15))
    b.finish()


def bridge():
    """The arched bridge over the canal (拱桥), in wood (the user, 2026-11-30: 桥的材质换成木头; the 虹桥 of 清明上河图 over
    the 汴河 is a timber arch): its side a timber band over a low arch ringed with curved beams, plank steps up and down
    its deck, open railings each side (a top rail, a middle one, a kerb along the deck's edge) on capped posts."""
    br = K.Prop('MK_Bridge', 'MK_Canal', (0, 0, 0))
    xa, xb = STREET_X1 - 0.9, CANAL_X1 + 1.3
    xc, half = (xa + xb) / 2, (xb - xa) / 2
    rise = 1.3
    ya, yb = -14.05, -11.35

    def deck(x):
        u = (x - xc) / half
        return rise * max(0.0, 1 - u * u) ** 0.75
    xs = [xa + (xb - xa) * i / 40 for i in range(41)]
    top = [(x, deck(x)) for x in xs]
    a0, a1 = CANAL_X0 + 0.45, CANAL_X1 - 0.45
    ac, ah = (a0 + a1) / 2, (a1 - a0) / 2
    arch = [(ac + ah * math.cos(math.pi * k / 20), WATER - 0.05 + (rise - 0.42 - (WATER - 0.05)) * math.sin(math.pi * k / 20)) for k in range(21)]
    poly = top + [(xb, BED), (a1, BED)] + arch + [(a0, BED), (xa, BED)]
    vault = range(len(top) + 2, len(top) + len(arch) + 1)   # (the barrel: the side faces between the arch's points)
    S.prism(br, poly, 'y', ya, yb, 'Timber', edge_mat=lambda k: None if k in vault else ('Wood' if k < len(top) - 1 else 'Timber'))
    for k in range(len(arch) - 1):   # the arch's ring of voussoirs, standing out a little on the camera's side
        (x1, z1), (x2, z2) = arch[k], arch[k + 1]
        d = Vector((x2 - x1, 0, z2 - z1))
        n = Vector(((x1 + x2) / 2 - ac, 0, (z1 + z2) / 2 - (WATER - 0.05))).normalized()
        c = Vector(((x1 + x2) / 2, ya - 0.03, (z1 + z2) / 2)) + n * 0.17
        M = Matrix.Translation(c) @ Matrix.Rotation(-math.atan2(d.z, d.x), 4, 'Y')
        br.box((0, 0, 0), (d.length - 0.03, 0.1, 0.34), 'Timber', M=M, r=0.02)
    x = xa
    while x < xb - 0.2:   # steps up and down the deck
        xm = x + 0.19
        z = deck(xm)
        br.bx(x + 0.01, x + 0.37, ya + 0.22, yb - 0.22, z - 0.05, z + 0.04, 'Wood', r=0.015)
        x += 0.38
    for yy in (ya, yb - 0.2):   # the railings: along the deck's curve a top rail, a middle one, a kerb; capped posts
        y0 = yy + 0.1
        S.sweep(br, [(x, y0, deck(x) + 0.66) for x in xs], [0.045] * len(xs), 'Timber', n=8)
        S.sweep(br, [(x, y0, deck(x) + 0.34) for x in xs], [0.03] * len(xs), 'Timber', n=6)
        S.sweep(br, [(x, y0, deck(x) + 0.03) for x in xs], [0.06] * len(xs), 'Timber', n=6)
        for k in range(0, 41, 4):
            x = xs[k]
            z = deck(x)
            br.bx(x - 0.06, x + 0.06, y0 - 0.06, y0 + 0.06, z - 0.02, z + 0.74, 'Timber', r=0.015)
            br.bx(x - 0.085, x + 0.085, y0 - 0.085, y0 + 0.085, z + 0.74, z + 0.8, 'Wood', r=0.02)
    br.finish()


def gate():
    """The city gate at the street's end (城门): its wall in courses with an arched gateway over the street and a lower
    water gate over the canal, battlements along its top, and the gate tower on it (城楼): a gallery of posts round a
    walled hall, lattice along its front, the big swept-up roof."""
    gw = K.Prop('MK_Gate', 'MK_Gate', (0, 0, 0))
    x0, x1, top = -14.0, 17.0, 5.6
    sa, sb, sspring, srise = STREET_X0 + 0.7, STREET_X1 - 0.6, 2.7, 1.55
    wa, wb, wspring, wrise = CANAL_X0 + 0.25, CANAL_X1 - 0.25, 0.0, 1.35
    sarch = [((sa + sb) / 2 - (sb - sa) / 2 * math.cos(math.pi * k / 16), sspring + srise * math.sin(math.pi * k / 16)) for k in range(17)]
    warch = [((wa + wb) / 2 - (wb - wa) / 2 * math.cos(math.pi * k / 16), wspring + wrise * math.sin(math.pi * k / 16)) for k in range(17)]
    poly = ([(x0, 0.0), (sa, 0.0)] + sarch + [(sb, 0.0), (CANAL_X0, 0.0), (CANAL_X0, BED), (wa, BED)] + warch +
            [(wb, BED), (CANAL_X1, BED), (CANAL_X1, 0.0), (x1, 0.0), (x1, top), (x0, top)])
    ns = len(sarch)
    tunnels = set(range(1, ns + 2)) | set(range(ns + 5, 2 * ns + 6))   # (the street's passage, the water gate's)
    S.prism(gw, poly, 'y', GATE_Y0 + 0.06, GATE_Y1, 'Stone', edge_mat=lambda k: 'StoneShade' if k in tunnels else 'Stone')
    # its face in courses of big blocks (not over the openings)
    z, row = 0.0, 0
    while z < top - 0.1:
        h = min(0.62, top - z)
        x = x0 - (0.7 if row % 2 else 0.0)
        while x < x1:
            a, b = max(x, x0), min(x + 1.4, x1)
            mid, zm = (a + b) / 2, z + h / 2
            hole = (sa - 0.1 < mid < sb + 0.1 and zm < sspring + srise + 0.1) or (wa - 0.1 < mid < wb + 0.1 and zm < wspring + wrise + 0.1) or \
                   (CANAL_X0 < mid < CANAL_X1 and zm < 0.0)
            if b - a > 0.2 and not hole:
                gw.bx(a + 0.02, b - 0.02, GATE_Y0, GATE_Y0 + 0.08, z + 0.02, z + h - 0.02, 'Stone', r=0.03)
            x += 1.4
        z += h
        row += 1
    for ar, (acx, acz) in ((sarch, ((sa + sb) / 2, sspring)), (warch, ((wa + wb) / 2, wspring))):   # the arches' rings
        for k in range(len(ar) - 1):
            (xa_, za), (xb_, zb) = ar[k], ar[k + 1]
            d = Vector((xb_ - xa_, 0, zb - za))
            n = Vector(((xa_ + xb_) / 2 - acx, 0, (za + zb) / 2 - acz)).normalized()
            c = Vector(((xa_ + xb_) / 2, GATE_Y0 - 0.02, (za + zb) / 2)) + n * 0.22
            M = Matrix.Translation(c) @ Matrix.Rotation(-math.atan2(d.z, d.x), 4, 'Y')
            gw.box((0, 0, 0), (d.length - 0.03, 0.14, 0.44), 'Stone', M=M, r=0.025)
    gw.bx(x0 - 0.1, x1 + 0.1, GATE_Y0 - 0.06, GATE_Y1 + 0.06, top, top + 0.16, 'Stone', r=0.03)
    x = x0 + 0.3
    while x < x1 - 0.3:   # battlements along the front
        if not (-1.6 < x < 8.0):
            gw.bx(x - 0.32, x + 0.32, GATE_Y0 - 0.04, GATE_Y0 + 0.36, top + 0.16, top + 0.72, 'Stone', r=0.04)
        x += 1.1
    gw.finish()
    # the gate tower
    tw = K.Prop('MK_GateTower', 'MK_Gate', (0, 0, 0))
    tx0, tx1, ty0, ty1 = -1.2, 7.6, GATE_Y0 + 0.4, GATE_Y1 - 0.3
    base = top + 0.16
    tw.bx(tx0 - 0.3, tx1 + 0.3, ty0 - 0.3, ty1 + 0.2, base, base + 0.35, 'Stone', r=0.04)
    fl = base + 0.35
    Ht = fl + 2.9
    xs = [tx0 + (tx1 - tx0) * i / 4 for i in range(5)]
    for x in xs:
        for y in (ty0 + 0.15, ty1 - 0.15):
            tw.bx(x - 0.18, x + 0.18, y - 0.18, y + 0.18, fl, fl + 0.12, 'Stone', r=0.04)
            tw.bx(x - 0.13, x + 0.13, y - 0.13, y + 0.13, fl + 0.12, Ht, 'GateRed', r=0.035)
    tw.bx(tx0 + 0.7, tx1 - 0.7, ty0 + 0.9, ty1 - 0.25, fl, Ht - 0.4, 'Plaster', r=0.02)   # the hall's walls inside the gallery
    for i in range(4):
        a, b = xs[i] + 0.15, xs[i + 1] - 0.15
        S.lattice(tw, a, b, fl + 1.0, Ht - 0.5, ty0 + 0.88, mat='GateRed', dx=0.22, dz=0.24)
        tw.bx(a, b, ty0 + 0.88, ty0 + 0.98, fl, fl + 1.0, 'GateRed', r=0.015)
    tw.bx(tx0 - 0.1, tx1 + 0.1, ty0 + 0.04, ty0 + 0.26, Ht - 0.45, Ht - 0.2, 'GateRed', r=0.03)
    tw.bx(tx0 - 0.1, tx1 + 0.1, ty1 - 0.26, ty1 - 0.04, Ht - 0.45, Ht - 0.2, 'GateRed', r=0.03)
    tw.bx(tx0 - 0.35, tx1 + 0.35, ty0 - 0.05, ty1 + 0.05, Ht - 0.2, Ht, 'Timber', r=0.03)
    x = tx0
    while x < tx1 + 0.01:   # the gallery's railing
        tw.bx(x - 0.05, x + 0.05, ty0 - 0.05, ty0 + 0.05, fl, fl + 0.85, 'GateRed', r=0.015)
        x += 0.55
    tw.bx(tx0, tx1, ty0 - 0.06, ty0 + 0.06, fl + 0.8, fl + 0.9, 'GateRed', r=0.02)
    tw.bx(tx0, tx1, ty0 - 0.05, ty0 + 0.05, fl + 0.3, fl + 0.36, 'GateRed', r=0.015)
    tw.finish()
    rf = K.Prop('MK_GateTower_Roof', 'MK_Gate', (0, 0, 0))
    roof = S.CurvedRoof(tx0, tx1, ty0, ty1, rest=Ht, pitch=30.0, ov_f=0.95, ov_b=0.8, ov_g=(0.8, 0.8), slab=0.16, lift=0.5, corner=2.2, ext=0.35,
                        row=0.38, r_tile=0.08, ridge_h=0.32)
    roof.build(rf)
    rf.finish()


def street_things():
    """Lamps along the street, benches, the planters where trees will stand, the well in the square."""
    t = K.Prop('MK_StreetThings', 'MK_Street', (0, 0, 0))
    for y in (-16.8, -7.6, 1.6, 12.4, 20.5):
        S.lamp_post(t, STREET_X1 - 0.55, y, h=3.3, arm=(-1, 0))
    S.lamp_post(t, -1.6, 24.0, h=3.3, arm=(1, 0))
    for x, y in ((14.6, -9.2), (14.6, -1.5), (14.6, 7.0), (14.6, 16.0), (14.6, 24.5), (-2.2, -2.9), (-2.0, 27.2), (-10.3, 23.4),
                 (4.9, 27.6), (-1.2, -18.7)):
        S.planter(t, x, y, r=0.62)
        TREES.append((x, y))
    for x, y in ((15.6, -4.5), (15.6, 11.5), (15.6, 20.0)):
        t.bx(x - 0.25, x + 0.25, y - 0.8, y + 0.8, 0.35, 0.47, 'Stone', r=0.03)
        for yy in (y - 0.6, y + 0.6):
            t.bx(x - 0.18, x + 0.18, yy - 0.1, yy + 0.1, 0.0, 0.35, 'Stone', r=0.03)
    wx, wy = -5.0, 27.6   # the well
    t.lathe([(0.48, 0.0), (0.6, 0.0), (0.62, 0.55), (0.5, 0.6), (0.48, 0.55)], (wx, wy, 0.0), 'Stone', n=20, cap_bottom=False, cap_top=True)
    t.lathe([(0.0, 0.0), (0.5, 0.0), (0.5, 0.02), (0.0, 0.02)], (wx, wy, 0.35), 'WellWater', n=20, r=0.0)
    for sx in (-1, 1):
        t.bx(wx + sx * 0.72 - 0.06, wx + sx * 0.72 + 0.06, wy - 0.06, wy + 0.06, 0.0, 1.9, 'Timber', r=0.02)
    S.sweep(t, [(wx - 0.85, wy, 1.75), (wx + 0.85, wy, 1.75)], [0.05, 0.05], 'Timber', n=8)
    t.lathe([(0.0, -0.08), (0.12, -0.08), (0.12, 0.08), (0.0, 0.08)], (wx, wy, 1.75), 'Wood', n=12, r=0.0,
            M=Matrix.Rotation(math.pi / 2, 4, 'Y'))
    S.sweep(t, [(wx, wy, 1.68), (wx, wy, 1.05)], [0.008, 0.008], 'Straw', n=4)
    t.lathe([(0.0, 0.0), (0.12, 0.0), (0.14, 0.22), (0.0, 0.22)], (wx, wy, 0.83), 'Wood', n=12, r=0.0)
    t.finish()
    for i, (x, y) in enumerate(TREES):
        K.marker(f'Spot_Tree_{i + 1}', (x, y, 0.17), 'MK_Spots')


# ---------------------------------------------------------------- the map

ground_and_paving()
embankment()
landing_and_boat()
bridge()
FRONT = STREET_X0 - 0.42           # the shops' fronts, along the street's upper side
house('HouseA', (FRONT, -17.4), 5.2, seed=0)
greengrocer((FRONT, -10.4))
butcher((FRONT, -1.5))
house('HouseB', (FRONT, 5.4), 3.6, seed=1)
seasoning((FRONT, 9.9))
house('HouseC', (FRONT, 17.3), 4.6, seed=0)
house('HouseD', (-12.6, 25.6), 5.0, D=4.0, turn=0, seed=1)
stall('Stall_Grain', (STREET_X1 - 2.75, -5.35), 2.5, 1.5, 'ClothCream', grain_goods)
stall('Stall_Eggs', (STREET_X1 - 2.55, 3.3), 2.3, 1.4, 'ClothOrange', egg_goods)
stall('Stall_Buns', (-6.6, 22.4), 2.6, 1.5, 'ClothPink', bun_goods)
street_things()
gate()
for i, (y, w) in enumerate(((-37.0, 5.0), (-31.6, 5.0), (-26.0, 5.2), (-20.6, 5.0), (-15.2, 5.2), (-9.6, 5.4), (-3.8, 5.4), (2.0, 5.2),
                            (7.6, 5.2), (13.2, 5.4), (18.8, 2.4))):
    house(f'BackRow{i}', (-5.6, y), w, D=4.2, seed=i % 2)   # (behind the shops: their roofs over the shops' roofs)
for i, (y, w) in enumerate(((-38.6, 5.2), (-33.0, 5.0), (-27.6, 5.2), (-22.2, 2.6))):
    house(f'SouthHouse{i}', (FRONT, y), w, seed=(i + 1) % 2)   # (the street on south past the bridge)
for i, x in enumerate((-12.0, -6.0, 0.0, 9.0, 15.0)):
    house(f'OverWall{i}', (x, 36.5), 5.4, D=4.2, turn=0, seed=i % 2)   # (roofs over the wall, beyond the gate)
fw = K.Prop('MK_BankWall', 'MK_Street', (0, 0, 0))
fw.bx(BANK_X1 + 0.6, BANK_X1 + 0.9, -40.0, GATE_Y0, 0.0, 1.5, 'Plaster', r=0.03)
fw.bx(BANK_X1 + 0.5, BANK_X1 + 1.0, -40.0, GATE_Y0, 1.5, 1.68, 'RoofDark', r=0.04)
y = -40.0
while y < GATE_Y0:
    fw.bx(BANK_X1 + 0.55, BANK_X1 + 0.95, y - 0.12, y + 0.12, 0.0, 0.3, 'Stone', r=0.03)
    y += 2.0
fw.finish()
K.marker('Spot_Start', (BANK_X1 - 0.8, -12.7, 0.05), 'MK_Spots')
K.marker('Spot_Stall_Grain', (STREET_X1 - 1.5, -6.6, 0.05), 'MK_Spots')
K.marker('Spot_Stall_Eggs', (STREET_X1 - 1.4, 2.0, 0.05), 'MK_Spots')
K.marker('Spot_Stall_Buns', (-5.3, 21.2, 0.05), 'MK_Spots')

import json
with open(os.path.join(HERE, 'Level1', 'wc_materials.json'), encoding='utf-8') as fh:
    SHOP_WC = json.load(fh)
TEX = {'RiverBed': ('plaster', 0.7, 1.05, 1.0), 'Roof': ('brick', 2.0, 0.35, 0.95), 'RoofDark': ('brick', 2.2, 0.3, 0.85), 'Lattice': ('post', 1.3, 1.05, 1.0),
       'StoneFloor': ('brick', 1.6, 0.55, 1.25), 'Paving': ('brick', 1.0, 0.5, 1.2), 'Ground': ('plaster', 0.3, 0.75, 1.04),
       'Basket': ('basket', 5.0, 1.0, 1.0), 'Matting': ('basket', 3.0, 1.0, 1.0), 'Boat': ('post', 1.2, 1.05, 0.98),
       'GateRed': ('post', 1.0, 1.15, 1.0), 'Porcelain': ('bluewhite', 6.0, 1.0, 1.0)}
OUTLINE = {'Lattice': 0.9, 'Emblem': 0.8, 'Iron': 1.0, 'Meat': 1.2, 'Fat': 1.2, 'Veg': 1.0, 'Carrot': 1.0, 'Radish': 1.0, 'Eggplant': 1.0,
           'Mushroom': 1.0, 'Potato': 1.0, 'Melon': 1.2, 'Pumpkin': 1.2, 'Gourd': 1.0, 'Chili': 0.9, 'Garlic': 0.9, 'Grain': 1.0,
           'Spice': 1.0, 'Egg': 0.9, 'Bun': 1.0, 'Bottle': 1.0, 'Water': 0.0, 'RiverBed': 0.0, 'Pebble': 0.8, 'PebbleDark': 0.8,
           'PebbleWarm': 0.8, 'WellWater': 0.0, 'StoneShade': 1.2, 'Dice': 1.3, 'Pip': 0.0, 'PipRed': 0.0}
DAPPLED = {'Paving', 'Ground', 'Plaster', 'StoneFloor'}
table = {}
for key, mat in K.MATS.items():
    if key in SHOP_WC and key not in ('Water',):
        e = dict(SHOP_WC[key])   # (the restaurant's own: the same timber, plaster, stone)
    else:
        lit, shade = K.PALETTE[key]
        t = TEX.get(key)
        e = {'lit': lit, 'shade': shade, 'tex': t[0] if t else None, 'scale': t[1] if t else 1.0, 'sat': t[2] if t else 1.1,
             'val': t[3] if t else 1.02, 'dappled': key in DAPPLED, 'emissive': False}
    e['outline'] = OUTLINE.get(key, 1.6)
    if key == 'Water':
        e['water'] = True   # (Unity: the clear water shader, BianHe/Water)
    table['MK_' + key] = e
    mat.name = 'M_MK_' + key
os.makedirs(OUT, exist_ok=True)
with open(os.path.join(OUT, 'market_materials.json'), 'w', encoding='utf-8') as fh:
    json.dump({'materials': table}, fh, indent=1, ensure_ascii=False)
K.finish_level(OUT, render_all=False)
if not RENDER:
    sys.exit(0)


# ---------------------------------------------------------------- renders: clay (白模), flat colour; the views

scene = bpy.context.scene
REN = os.path.join(OUT, 'renders')
os.makedirs(REN, exist_ok=True)
FIG = []
cam = bpy.data.objects.new('ViewCam', bpy.data.cameras.new('ViewCam'))
scene.collection.objects.link(cam)
scene.camera = cam
scene.render.engine = 'BLENDER_WORKBENCH'
sh = scene.display.shading
sh.light = 'STUDIO'
sh.show_cavity = True
sh.cavity_type = 'BOTH'
sh.show_object_outline = True
sh.object_outline_color = (0.16, 0.13, 0.11)
sh.show_specular_highlight = False
sh.show_shadows = True
sh.shadow_intensity = 0.28
scene.display.light_direction = (0.35, -0.45, 0.82)
scene.display.shadow_focus = 0.4
scene.display.render_aa = '16'
scene.render.film_transparent = True
scene.view_settings.view_transform = 'Standard'
CLAYC = (0.94, 0.93, 0.91)


def srgb(h):
    c = [int(h[i:i + 2], 16) / 255 for i in (1, 3, 5)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def clay():
    sh.light = 'STUDIO'
    sh.color_type = 'SINGLE'
    sh.single_color = CLAYC


def colour():
    sh.light = 'FLAT'   # (the colours as they are, the form from the cavity, the outlines and the shadows: near our 三渲二)
    sh.color_type = 'MATERIAL'
    for key, mat in K.MATS.items():
        lit = K.PALETTE.get(key, ('#cccccc', '#aaaaaa'))[0]
        mat.diffuse_color = (*srgb(lit), 1.0)


def ortho(location, look, up, scale, res=(1600, 1000)):
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = scale
    cam.data.clip_start, cam.data.clip_end = 0.1, 200
    cam.location = location
    d = (Vector(look) - Vector(location)).normalized()
    z = -d
    x = Vector(up).cross(z).normalized()
    y = z.cross(x)
    cam.rotation_euler = Matrix((x, y, z)).transposed().to_euler()
    scene.render.resolution_x, scene.render.resolution_y = res


def persp(location, look, lens=24, res=(1600, 1000)):
    cam.data.type = 'PERSP'
    cam.data.lens = lens
    cam.data.sensor_width = 36
    cam.data.clip_start, cam.data.clip_end = 0.1, 300
    cam.location = location
    d = (Vector(look) - Vector(location)).normalized()
    z = -d
    x = Vector((0, 0, 1)).cross(z).normalized()
    y = z.cross(x)
    cam.rotation_euler = Matrix((x, y, z)).transposed().to_euler()
    scene.render.resolution_x, scene.render.resolution_y = res


def shoot(name):
    scene.render.filepath = os.path.join(REN, name)
    bpy.ops.render.render(write_still=True)
    K.log('rendered renders/' + name)


def hide(pred, on=True):
    for ob in scene.objects:
        if ob.type == 'MESH' and pred(ob):
            ob.hide_render = on


def iso(center, scale, res=(2000, 1250)):
    v = S.VIEW
    ortho(Vector(center) + v * 60, center, (0, 0, 1), scale, res)


# the whole street from the game's angle
center = Vector((2.6, 6.5, 2.4))
clay()
iso(center, 53.0, (2400, 1600))
shoot('overview.png')
colour()
shoot('overview_colour.png')
clay()
# from above
ortho((2.0, 6.0, 80.0), (2.0, 6.0, 0.0), (0, 1, 0), 58.0, (1500, 1800))
shoot('plan.png')
# the walk up the street at eye height (the reference's walking view)
persp((3.4, -21.5, 1.6), (1.6, 8.0, 1.9), lens=22, res=(1200, 1600))
shoot('walk.png')
colour()
shoot('walk_colour.png')
clay()
# each shop: front, its gable (the camera's side), plan (its roof off), and close from the game's angle
def alone(name):
    hide(lambda ob: not (ob.name.startswith(name + '_') or ob.name in ('MK_Ground', 'MK_Paving')))


for name, (P, W, D) in SHOPS.items():
    px, py = P
    mid_y = py + W / 2
    alone(name)
    front_c = Vector((px, mid_y, 2.2))
    ortho(front_c + Vector((30, 0, 0)), front_c, (0, 0, 1), W + 2.4)
    shoot(f'shop_{name}_front.png')
    side_c = Vector((px - D / 2 - 0.2, py, 2.2))
    ortho(side_c + Vector((0, -30, 0)), side_c, (0, 0, 1), D + 3.4)
    shoot(f'shop_{name}_side.png')
    hide(lambda ob: ob.name.endswith('_Roof'))
    plan_c = Vector((px - D / 2 + 0.1, mid_y, 0.0))
    ortho(plan_c + Vector((0, 0, 40)), plan_c, (-1, 0, 0), W + 2.6, (1500, 1150))
    shoot(f'shop_{name}_plan.png')
    hide(lambda ob: True, False)
    for f in FIG:
        f.hide_render = False
    iso(Vector((px - D / 2, mid_y, 1.6)), W + 5.0, (1600, 1150))
    shoot(f'shop_{name}_iso.png')
    colour()
    shoot(f'shop_{name}_iso_colour.png')
    clay()
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(REN, 'market_views.blend'))
K.log('done')
