"""The market stall (总文档第一部分 06: one stall model, dressed for each vendor) for the 采购 page.

One wooden stall: a counter on four legs with a front skirt, four posts, a cloth awning sloping up to the back with a
fringe along its front, and a blank signboard under it. Dressed eight ways, the goods of each vendor on the counter:
面米铺 (grain: sacks of flour, a bowl of rice), 调料 (seasoning: jars and a heap of salt), 菜贩 (greens: baskets of greens,
radishes), 肉铺 (meat: a chopping block, cuts hung from a bar), 禽蛋铺 (poultry: baskets of eggs, a chicken coop), 鱼行
(fish: tubs of water with fish), 豆腐坊 (tofu: a tray of tofu blocks) and 酱菜干货铺 (dried: jars, baskets of dried
mushrooms, a sack). Each awning has its own colour. Made like the shops (level_kit: rounded parts, the palette's
material names, which Unity maps to its watercolor materials; the goods use the food palette's names) and exported to
Unity/Assets/Resources/FoodModels/SM_Stall_<key>.fbx, where the icon bake picks them up (Resources/Food3D/Stall_<key>.png).
There is no drawing of the stall to follow: its look is a first try. Run:
    blender --background --python WhiteModel/build_stall.py
"""
import math
import os
import random
import sys

import bpy
from mathutils import Matrix

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import level_kit as K  # noqa: E402

OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), 'Unity', 'Assets', 'Resources', 'FoodModels')

W, D, TOP = 1.5, 0.8, 0.8          # the counter: width, depth, height of its top
# (plain colours: the palette's woods, straw and glaze carry painted grain that reads wrong on cloth)
AWNING = {'grain': 'Cushion', 'seasoning': 'Leaf', 'greens': 'Veg', 'meat': 'Chili', 'poultry': 'Flower', 'fish': 'Cloth',
          'tofu': 'Paper', 'dried': 'Stone'}


def stall(p, cloth):
    hx, hy = W / 2, D / 2
    # the counter: its top, a skirt in front, four legs
    p.bx(-hx, hx, -hy, hy, TOP - 0.06, TOP, 'Wood')
    p.bx(-hx + 0.04, hx - 0.04, -hy, -hy + 0.04, 0.22, TOP - 0.06, 'Wood')
    for sx in (-1, 1):
        for sy in (-1, 1):
            p.bx(sx * (hx - 0.09) - 0.035, sx * (hx - 0.09) + 0.035, sy * (hy - 0.08) - 0.035, sy * (hy - 0.08) + 0.035, 0.0, TOP - 0.06, 'Timber')
    p.bx(-hx + 0.1, hx - 0.1, -hy + 0.1, hy - 0.1, 0.16, 0.2, 'Wood')                       # a low shelf between the legs
    # posts: the back ones taller, the awning sloping up to them
    for sx in (-1, 1):
        p.bx(sx * (hx + 0.02) - 0.04, sx * (hx + 0.02) + 0.04, hy - 0.02, hy + 0.06, 0.0, 2.27, 'Timber')
        p.bx(sx * (hx + 0.02) - 0.04, sx * (hx + 0.02) + 0.04, -hy - 0.14, -hy - 0.06, 0.0, 2.02, 'Timber')
    # the awning, high enough for the goods to show under it: a cloth slab from the front posts' tops up to the back's,
    # a fringe along its front edge
    y0, z0, y1, z1 = -hy - 0.18, 2.0, hy + 0.08, 2.26
    L = math.hypot(y1 - y0, z1 - z0)
    tilt = math.atan2(z1 - z0, y1 - y0)
    M = Matrix.Translation((0, (y0 + y1) / 2, (z0 + z1) / 2)) @ Matrix.Rotation(tilt, 4, 'X')
    p.box((0, 0, 0), (W + 0.32, L, 0.035), cloth, M=M)
    p.box((0, 0, -0.035), (W + 0.12, L - 0.1, 0.03), 'Timber', M=M)                       # the frame under it
    n = 7
    for k in range(n):
        x = -(W + 0.32) / 2 + (k + 0.5) * (W + 0.32) / n
        p.box((x, y0 + 0.012, z0 - 0.075), ((W + 0.32) / n - 0.025, 0.02, 0.15), cloth)


def sack(p, x, y, r, h, top='Flour'):
    z = TOP
    p.lathe([(r * 0.82, z), (r, z + h * 0.25), (r, z + h * 0.75), (r * 0.78, z + h), (r * 0.62, z + h)], (x, y, 0), 'Burlap',
            n=12, cap_top=False, rims=[0, 4])
    p.blob((x, y, z + h * 0.97), r * 0.66, top, (1, 1, 0.45))


def jar(p, x, y, r, h, mat='Glaze', lid=True):
    z = TOP
    p.lathe([(r * 0.7, z), (r, z + h * 0.45), (r * 0.9, z + h * 0.85), (r * 0.55, z + h), (r * 0.58, z + h * 1.08)], (x, y, 0),
            mat, n=12, rims=[0, 4])
    if lid:
        p.lathe([(r * 0.62, z + h * 1.06), (r * 0.62, z + h * 1.12), (r * 0.15, z + h * 1.2)], (x, y, 0), 'Wood', n=10,
                cap_bottom=True, cap_top=True)


def tub(p, x, y, r, h, fish=2):
    z = TOP
    p.lathe([(r * 0.88, z), (r, z + h), (r * 0.92, z + h)], (x, y, 0), 'Wood', n=14, cap_top=False, rims=[0, 1])
    for k in range(2):   # the hoops
        zz = z + h * (0.25 + 0.5 * k)
        p.lathe([(r * (0.9 + 0.1 * (zz - z) / h) + 0.01, zz - 0.012), (r * (0.9 + 0.1 * (zz - z) / h) + 0.01, zz + 0.012)],
                (x, y, 0), 'Iron', n=14, cap_bottom=False, cap_top=False, rims=[])
    p.lathe([(r * 0.9, z + h * 0.8), (r * 0.9, z + h * 0.82)], (x, y, 0), 'Water', n=14, cap_bottom=False, cap_top=True, rims=[])
    rnd = random.Random(int(x * 1000))
    for k in range(fish):
        a = rnd.uniform(0, math.pi)
        fx, fy = x + r * 0.35 * math.cos(a + k * 2.2), y + r * 0.3 * math.sin(a + k * 2.2)
        p.blob((fx, fy, z + h * 0.86), r * 0.34, 'FishBack', (1.0, 0.36, 0.3))


def eggs(p, x, y, r):
    K.basket(p, x, y, TOP, r, r * 0.6)
    rnd = random.Random(int(x * 1000 + 7))
    for k in range(9):
        a, d = rnd.uniform(0, 2 * math.pi), rnd.uniform(0, r * 0.6)
        p.blob((x + d * math.cos(a), y + d * math.sin(a), TOP + r * 0.6 + 0.02 + 0.03 * (k % 3)), 0.045, 'EggShell', (0.8, 0.8, 1.0))


def dress(p, key):
    hx = W / 2
    if key == 'grain':
        sack(p, -0.45, 0.05, 0.25, 0.52)
        sack(p, 0.0, 0.14, 0.22, 0.44)
        K.bowl(p, 0.44, -0.08, TOP, 0.25, 'Ceramic', h=0.15)
        p.blob((0.44, -0.08, TOP + 0.13), 0.2, 'Flour', (1, 1, 0.35))
        p.bx(0.25, 0.6, 0.22, 0.36, TOP, TOP + 0.08, 'Wood')                           # a measuring box
    elif key == 'seasoning':
        for (x, y, r, h, m) in ((-0.5, 0.12, 0.16, 0.38, 'Glaze'), (-0.16, 0.16, 0.14, 0.3, 'Ceramic'), (0.16, 0.12, 0.15, 0.34, 'Earthenware'),
                                (0.46, 0.16, 0.12, 0.28, 'Glaze')):
            jar(p, x, y, r, h, m)
        p.blob((-0.2, -0.17, TOP + 0.02), 0.13, 'Paper', (1.2, 1, 0.5))                  # a heap of salt on paper
        K.bowl(p, 0.18, -0.18, TOP, 0.12, 'Ceramic', h=0.07)
    elif key == 'greens':
        K.basket(p, -0.43, 0.08, TOP, 0.27, 0.2, fill='Veg')
        K.basket(p, 0.06, 0.14, TOP, 0.25, 0.18, fill='Greens')
        for k in range(4):                                                              # radishes, their tops on
            x = 0.32 + 0.09 * k
            p.blob((x, -0.12, TOP + 0.05), 0.06, 'Paper', (1, 1, 1.25))
            p.blob((x, -0.12, TOP + 0.13), 0.045, 'Leaf', (0.7, 0.7, 1.3))
        K.basket(p, 0.44, 0.2, TOP, 0.16, 0.12, fill='Leaf')
    elif key == 'meat':
        p.lathe([(0.22, TOP), (0.22, TOP + 0.12)], (-0.25, 0.02, 0), 'Wood', n=14, rims=[0, 1])  # the chopping block
        p.soft_box((-0.25, 0.02, TOP + 0.16), (0.24, 0.16, 0.08), 0.03, 'BellyLean')
        p.bx(-0.36, -0.14, -0.06, 0.1, TOP + 0.195, TOP + 0.215, 'Fat')
        # cuts hung from a bar between the front posts
        p.bx(-hx - 0.02, hx + 0.02, -D / 2 - 0.12, -D / 2 - 0.08, 1.46, 1.5, 'Timber')
        for k, x in enumerate((-0.45, 0.05, 0.45)):
            p.box((x, -D / 2 - 0.1, 1.41), (0.012, 0.012, 0.1), 'Iron')
            p.soft_box((x, -D / 2 - 0.1, 1.24), (0.17, 0.07, 0.26 - 0.03 * k), 0.03, 'BellyLean')
            p.bx(x - 0.085, x + 0.085, -D / 2 - 0.142, -D / 2 - 0.13, 1.3, 1.34, 'Fat')
        p.bx(0.25, 0.55, -0.15, 0.05, TOP, TOP + 0.02, 'Wood')
    elif key == 'poultry':
        eggs(p, -0.42, 0.02, 0.25)
        eggs(p, 0.0, 0.12, 0.21)
        # a coop: a straw dome on a tray
        p.lathe([(0.25, TOP), (0.25, TOP + 0.06)], (0.42, 0.08, 0), 'Wood', n=14, rims=[0, 1])
        p.lathe([(0.24, TOP + 0.06), (0.22, TOP + 0.2), (0.14, TOP + 0.32), (0.04, TOP + 0.36)], (0.42, 0.08, 0), 'Straw',
                n=14, cap_bottom=False, cap_top=True, rims=[0])
    elif key == 'fish':
        tub(p, -0.36, 0.06, 0.32, 0.26, fish=3)
        tub(p, 0.32, 0.1, 0.27, 0.22, fish=2)
        p.bx(0.05, 0.6, -0.36, -0.18, TOP, TOP + 0.02, 'Wood')                            # a board with a fish laid out
        p.blob((0.32, -0.27, TOP + 0.05), 0.09, 'FishBack', (2.2, 0.75, 0.55))
    elif key == 'tofu':
        p.bx(-0.55, 0.25, -0.2, 0.25, TOP, TOP + 0.05, 'Wood')                            # the tray
        for i in range(3):
            for j in range(2):
                p.soft_box((-0.43 + 0.24 * i, -0.08 + 0.22 * j, TOP + 0.1), (0.2, 0.18, 0.1), 0.025, 'Paper')
        K.bowl(p, 0.48, 0.05, TOP, 0.16, 'Ceramic', h=0.1)
    elif key == 'dried':
        jar(p, -0.52, 0.14, 0.13, 0.3, 'Earthenware')
        jar(p, -0.26, 0.18, 0.11, 0.26, 'Earthenware')
        K.basket(p, 0.05, 0.08, TOP, 0.2, 0.14, fill='Timber')                             # dried mushrooms
        sack(p, 0.45, 0.12, 0.17, 0.34, top='Straw')
        for k in range(3):                                                                 # a string of dried peppers
            p.blob((-0.62 + 0.04 * k, -D / 2 - 0.1, 1.45 - 0.08 * k), 0.035, 'Chili', (0.8, 0.8, 1.6))


def build(key):
    K.begin('SM_Stall_' + key, 'stall')
    K.set_floor(-1.0)                       # nothing counts as standing on a floor: every part keeps its bottom
    p = K.Prop('SM_Stall_' + key, 'Stall', (0, 0, 0), rmax=0.025)
    stall(p, AWNING[key])
    dress(p, key)
    ob = p.finish()
    bpy.ops.object.select_all(action='DESELECT')
    ob.select_set(True)
    bpy.context.view_layer.objects.active = ob
    os.makedirs(OUT, exist_ok=True)
    path = os.path.join(OUT, f'SM_Stall_{key}.fbx')
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'}, apply_scale_options='FBX_SCALE_ALL',
                             axis_forward='-Z', axis_up='Y', bake_space_transform=False, use_mesh_modifiers=True,
                             mesh_smooth_type='OFF', add_leaf_bones=False, bake_anim=False)
    tris = sum(len(poly.vertices) - 2 for poly in ob.data.polygons)
    K.log(f'{path}  {tris} tris')


for key in AWNING:
    build(key)
