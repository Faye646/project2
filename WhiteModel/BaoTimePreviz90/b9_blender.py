"""《包子时间》90 秒剧情版三维预演: the Blender layer. Builders, toon materials and splats come from the first previz
(../BaoTimePreviz/bt_blender.py).

  blender -b -P b9_blender.py -- build
  blender -b BaoTime90.blend -P b9_blender.py -- render --view film|bun|chef|free [--times a,b] [--frames a-b] [--res WxH]
  blender -b BaoTime90.blend -P b9_blender.py -- check | anchors
"""
import json
import math
import os
import sys
import time

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
OLD = os.path.join(HERE, '..', 'BaoTimePreviz')
sys.path[:0] = [HERE, OLD]
import bpy                  # noqa: E402
import bmesh                # noqa: E402
from bpy_extras.object_utils import world_to_camera_view   # noqa: E402
from mathutils import Matrix, Vector   # noqa: E402
import bt_blender as B      # noqa: E402
import bt_rig as R          # noqa: E402
import b9_anim as A         # noqa: E402
import b9_camera as C       # noqa: E402
import b9_timeline as TL    # noqa: E402

BLEND = os.path.join(HERE, 'BaoTime90.blend')
CACHE = os.path.join(HERE, 'cache')
FPS = TL.FPS
VIEWS = ('film', 'bun', 'chef', 'free')
CH_KEYS = ('ch_hair', 'ch_ribbon', 'ch_shirt', 'ch_collar', 'ch_apron', 'ch_skin', 'ch_pants', 'ch_shoe', 'ch_eye', 'ch_cheek')
GUEST = {'ch_hair': '#d9d6d0', 'ch_ribbon': '#5b7f9c', 'ch_shirt': '#5f8b8f', 'ch_collar': '#f0e6d2', 'ch_apron': '#4f7579',
         'ch_skin': '#ecba92', 'ch_pants': '#6a5f58', 'ch_shoe': '#3a3030', 'ch_eye': '#231c1c', 'ch_cheek': '#ef9f90'}
SOUPS = ('#d1622c', '#e0a045', '#7f9d3e', '#b5462c')


def solid_mat(key, hexcol=None):
    """A toon material that stays solid when the world turns to splats."""
    h = hexcol or B.COLS[key]
    return B.toon_material('B9_' + key, B.lin(h), B.shade_of(h, .72), dissolve=False)


def color_mix(m):
    n = next(n for n in m.node_tree.nodes if n.bl_idname == 'ShaderNodeMix' and n.data_type == 'RGBA')
    return B.sock(n, 'A', 'Color'), B.sock(n, 'B', 'Color')


def key_tint(m, toward, amount):
    """Key a toon material from its own colours toward another by amount[frame]."""
    a, b = color_mix(m)
    c0, c1 = np.array(a.default_value[:3]), np.array(b.default_value[:3])
    t0, t1 = np.array(B.shade_of(toward, .80)), np.array(B.lin(toward))
    for s, x, y in ((a, c0, t0), (b, c1, t1)):
        B.bake(s, 'default_value', [[*(x * (1 - k) + y * k), 1.0] for k in amount])


def person(tag, cols):
    for k in CH_KEYS:
        B.MATS[k] = solid_mat(tag + k[2:], cols[k])
    B.MATS['rag'] = solid_mat(tag + '_rag', B.COLS['rag'])
    B.MATS['blade'] = solid_mat(tag + '_blade', B.COLS['blade'])
    old = set(bpy.data.objects)
    J = B.build_chef()
    new = [o for o in bpy.data.objects if o not in old]
    J['eyes'] = [o for o in new if o.name.startswith('CH_Eye')]
    for o in new:
        o.name = tag + '_' + o.name[3:]
    return J


def build_props():
    P = {}
    sb = lambda o, m, keep: [s for s, bb in sorted(B.split_islands(bpy.data.objects[o], m, keep), key=lambda q: q[1][0] + q[1][2])]
    P['noren'] = sb('C_Walls', 'M_Cloth', lambda bb: True)
    P['passage'] = sb('D_Walls', 'M_Cloth', lambda bb: 8.85 < bb[0] < 8.95 and bb[3] < 6.3)
    # clear the 案台's north side for the bun (the basket and the jars; keep the dumplings' mat)
    me = bpy.data.objects['K_AnTai'].data
    W = bpy.data.objects['K_AnTai'].matrix_world
    bm = bmesh.new()
    bm.from_mesh(me)
    seen = set()
    for v0 in list(bm.verts):
        if v0 in seen:
            continue
        isl, todo = [], [v0]
        seen.add(v0)
        while todo:
            v = todo.pop()
            isl.append(v)
            for e in v.link_edges:
                o = e.other_vert(v)
                if o not in seen:
                    seen.add(o)
                    todo.append(o)
        co = [W @ v.co for v in isl]
        cy, wd = sum(c.y for c in co) / len(co), max(c.x for c in co) - min(c.x for c in co)
        if cy > 3.6 and wd < .6 and min(c.z for c in co) > 1.25:
            bmesh.ops.delete(bm, geom=isl, context='VERTS')
    bm.to_mesh(me)
    bm.free()
    m = B.mat
    # pot lid (on its wok), steamer, its lid
    B.lathe('BT_PotLid', [(0, .075), (.03, .074), (.035, .06), (.07, .052), (.2, .032), (A.LID_R, .008), (A.LID_R, 0),
                          (A.LID_R - .02, 0)], m('lidwood'), n=40, c=(*A.POT, A.POT_TOP))
    st = B.empty('BT_Steamer', loc=(*A.STEAMER, 0))
    z0, r = 1.22, A.STEAMER_R
    B.lathe('BT_SteamerBody', [(r - .014, A.STEAMER_TOP), (r - .014, z0 + .01), (r, z0), (r, A.STEAMER_TOP)], m('bamboo'), st, n=40,
            cap_top=False, cap_bottom=False)
    for zb in (z0 + .04, A.STEAMER_TOP - .03):
        B.lathe('BT_SteamerBand', [(r + .004, zb - .012), (r + .004, zb + .012)], m('lidwood'), st, n=40, cap_top=False, cap_bottom=False)
    B.lathe('BT_SteamerFloor', [(r - .012, 0), (r - .012, .012)], m('bamboo'), st, n=40, c=(0, 0, A.STEAMER_TOP - .10))
    P['steamer_lid'] = B.lathe('BT_SteamerLid', [(0, .095), (.06, .092), (.15, .07), (r + .008, .02), (r + .008, 0), (r - .01, 0),
                                                 (r - .012, .016), (.14, .062), (.05, .084), (0, .086)], m('bamboo'), n=40)
    # sack, rack
    P['sack'] = B.lathe('BT_Sack', [(.15, 0), (.2, .03), (.225, .14), (.225, .32), (.205, .46), (.19, .50), (.205, .525), (.205, .55),
                                    (.18, .555), (.172, .53)], m('burlap'), n=28, cap_top=False)
    P['sack'].location = (*A.SACK, A.F)
    B.lathe('BT_SackFlour', [(.172, 0), (.12, .012), (0, .02)], m('flour'), P['sack'], n=28, c=(0, 0, .50), cap_bottom=False)
    rk = B.empty('BT_Rack', loc=(A.RACK[0], A.RACK[1] - .15, A.F))
    wood = bpy.data.materials['M_Wood']
    for sx in (-1, 1):
        for sy in (-1, 1):
            B.rbox('BT_RackLeg', (sx * .32 - .02, .15 + sy * .13 - .02, 0), (sx * .32 + .02, .15 + sy * .13 + .02, .92), .008, wood, rk)
    for zt in (.44, .92):
        B.rbox('BT_RackShelf', (-.35, 0, zt - .03), (.35, .30, zt), .01, wood, rk)
    # bowls: the proud one, the tower, the four dishes on the tray
    bowlm = solid_mat('bowl')
    prof = [(0, 0), (.04, 0), (.045, .006), (.08, .03), (.1, .058), (.094, .06), (.075, .034), (.04, .012), (0, .012)]

    def bowl(n, k=1.0):
        return B.lathe(n, [(a * k, b * k) for a, b in prof], bowlm, n=32, cap_top=False, cap_bottom=False)
    P['hero'] = bowl('BT_Hero')
    P['tower'] = [bowl('BT_Bowl%d' % k) for k in range(A.NB)]
    P['dish'], P['food'] = [], []
    for k in range(4):
        d = bowl('BT_Dish%d' % k, .92)
        sm = solid_mat('soup%d' % k, SOUPS[k])
        fd = B.empty('BT_Food%d' % k, d, (0, 0, .034))
        B.lathe('BT_FoodTop', [(.072, 0), (.05, .008), (0, .013)], sm, fd, n=24, cap_bottom=False)
        gm = B.MATS.get('b9g') or B.MATS.setdefault('b9g', solid_mat('greens'))
        rs = np.random.RandomState(k)
        for j in range(5):
            a, q = rs.uniform(0, 6.28), rs.uniform(.01, .05)
            B.ellipsoid('BT_FoodBit', (q * math.cos(a), q * math.sin(a), .012), (.014, .010, .007), gm if j % 2 else bowlm, fd, seg=(10, 6))
        P['dish'].append(d)
        P['food'].append(fd)
    tm = solid_mat('lidwood')
    P['tray'] = B.rbox('BT_Tray', (-.21, -.19, 0), (.21, .19, .012), .004, tm)
    for lo, hi in (((-.21, -.19, 0), (.21, -.175, .035)), ((-.21, .175, 0), (.21, .19, .035)), ((-.21, -.19, 0), (-.195, .19, .035)),
                   ((.195, -.19, 0), (.21, .19, .035))):
        B.rbox('BT_TrayRim', lo, hi, .004, tm, P['tray'])
    P['ragT'] = B.rbox('BT_RagT', (-.06, -.05, -.008), (.06, .05, .012), .008, solid_mat('rag'))
    P['ragT'].location = A.RAG0
    # flour prints
    P['prints'] = []
    for k, (p, s, yaw, on, off) in enumerate(A.footprints()):
        fp = B.ellipsoid('BT_Print%d' % k, (0, 0, 0), (s, s * .78, .0025), m('footprint'), seg=(14, 6))
        fp.location, fp.rotation_euler = p, (0, 0, math.radians(yaw))
        P['prints'].append((fp, on, off))
    # the ground
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=70.0)
    g = B.mesh_obj('BT_Ground', bm, B.toon_material('BT_ground', B.lin(B.COLS['ground']), B.shade_of(B.COLS['ground'], .78),
                                                    dissolve=False), smooth=False)
    g.location = (8.4, 5.8, -.004)
    return P


def build_bun():
    bun = B.build_bun()
    eyes = B.empty('BUN_FlatEyes', bun['root'], (0, 0, .103))
    for s in (-1, 1):                              # ×  × when it has been sat on (on its top)
        for a in (-45, 45):
            o = B.ellipsoid('BUN_FlatEye', (0, 0, 0), (.0095, .0022, .006), B.mat('bun_eye'), eyes, seg=(10, 6))
            o.location = (-.028, s * .021, 0)
            o.rotation_euler = (0, 0, math.radians(a))
    B.ellipsoid('BUN_FlatMouth', (-.044, 0, 0), (.003, .008, .006), B.mat('bun_eye'), eyes, seg=(10, 6))
    bun['flat'] = eyes
    return bun


def bake_person(J, poses):
    locs = {k: [] for k in R.CHEF_JOINTS}
    for p in poses:
        L = R.chef_locals(p)
        for k in locs:
            locs[k].append(L[k])
    for k, seq in locs.items():
        B.bake(J[k], 'location', [s[0] for s in seq])
        B.bake(J[k], 'rotation_euler', [[math.radians(a) for a in s[1]] for s in seq])
    B.bake(J['rag'], 'scale', [[p['rag'] + 1e-4] * 3 for p in poses])
    J['knife'].scale = (1e-4,) * 3
    B.bake(J['ribbon'], 'rotation_euler', [[0, math.radians(-p['ribbon']), 0] for p in poses])


def bake_all(J, G, P, cams):
    n = TL.NFRAMES + 2
    ts = [f / FPS for f in range(n)]
    t0 = time.time()
    rad = math.radians
    poses = [A.chef_pose(t) for t in ts]
    bake_person(J, poses)
    for e in J['eyes']:
        c = sum((Vector(v.co) for v in e.data.vertices), Vector()) / len(e.data.vertices)
        for v in e.data.vertices:
            v.co -= c
        e.location = c
        B.bake(e, 'scale', [[1, 1, max(.08, 1 - p['blink'])] for p in poses])
    bake_person(G, [A.guest_pose(t) for t in ts])
    B.bake(G['root'], 'scale', [[1.0 if t > 46.4 else 1e-4] * 3 for t in ts])
    fl = [A.chef_flour(t) for t in ts]
    for k in CH_KEYS:
        if k not in ('ch_eye',):
            key_tint(bpy.data.materials['B9_CH' + k[2:]], '#f4f0e6', [.93 * v for v in fl])
    # --- the bun
    st = [A.bun_state(t) for t in ts]
    b = P['bun']
    B.bake(b['root'], 'location', [s['pos'] for s in st])
    B.bake(b['root'], 'rotation_euler', [[rad(s['tilt'][0]), rad(s['tilt'][1]), rad(s['yaw'])] for s in st])
    B.bake(b['root'], 'scale', [[s['sxy'], s['sxy'], s['sz']] if s['visible'] else [1e-4] * 3 for s in st])
    B.bake(b['flat'], 'scale', [[.95, .95, 1] if s['flat'] else [1e-4] * 3 for s in st])
    sp = [s['sprout'] for s in st]
    # (the sprout keeps its own size when the bun is squashed flat)
    B.bake(b['sprout'], 'scale', [[(1 + .7 * max(0, v - 1)) / s['sxy'], (1 + .7 * max(0, v - 1)) / s['sxy'],
                                   (1 + 2.2 * max(0, v - 1)) / max(s['sz'], .35)] for v, s in zip(sp, st)])
    for piv, sgn in b['leaves']:
        B.bake(piv, 'rotation_euler', [[sgn * rad(A.lerp(-78, 32, A.clamp(v)) + 70 * max(0, v - 1)), 0, 0] for v in sp])
    a0, a1 = np.array([.006, -.065, .036]), np.array([.018, -.03, .112])
    B.bake(b['arm'], 'location', [a0 * (1 - s['arm']) + a1 * s['arm'] for s in st])
    key_tint(bpy.data.materials['BT_bun_body'], '#a39a8d', [s['grey'] for s in st])
    key_tint(bpy.data.materials['BT_bun_knot'], '#968d80', [s['grey'] for s in st])
    key_tint(bpy.data.materials['BT_bun_sprout'], '#a8803e', [.85 * s['wilt'] for s in st])

    # --- props
    def put(ob, seq, scale=None):
        B.bake(ob, 'location', [s[0] for s in seq])
        B.bake(ob, 'rotation_euler', [[rad(a) for a in s[1]] for s in seq])
    put(P['hero'], [A.hero_bowl(t) for t in ts])
    tw = [A.tower(t) for t in ts]
    for k, ob in enumerate(P['tower']):
        put(ob, [x[k] for x in tw])
    put(P['tray'], [A.tray(t) for t in ts])
    for k, ob in enumerate(P['dish']):
        d = [A.dish(k, t) for t in ts]
        put(ob, d)
        B.bake(P['food'][k], 'scale', [[max(.02, x[2])] * 3 for x in d])
    for ob in [P['tray']] + P['dish']:                     # not there until he cooks
        B.bake(ob, 'scale', [[1.0 if t > 44.2 else 1e-4] * 3 for t in ts])
    B.bake(P['ragT'], 'scale', [[1.0 if 4.55 <= t <= 6.55 else 1e-4] * 3 for t in ts])
    put(P['steamer_lid'], [A.steamer_lid(t) for t in ts])
    B.bake(P['sack'], 'scale', [[A.sack_squash(t)[0]] * 2 + [A.sack_squash(t)[1]] for t in ts])
    for fp, on, off in P['prints']:
        B.bake(fp, 'scale', [[A.clamp((t - on) / .06) * (1 - A.clamp((t - off) / .08)) + 1e-4] * 3 for t in ts])
    na = [A.noren_angles(t) for t in ts]
    for k, ob in enumerate(P['noren']):
        B.bake(ob, 'rotation_euler', [[rad(a[k]), 0, 0] for a in na])
    pa = [A.passage_angles(t) for t in ts]
    for k, ob in enumerate(P['passage']):
        B.bake(ob, 'rotation_euler', [[0, rad(-a[k]), 0] for a in pa])
    print('moves baked', round(time.time() - t0, 1), flush=True)
    # --- cameras (a cut must not blur: the key one frame before a cut is held by rendering without blur there)
    for view, cam in cams.items():
        cs = [C.cam(t, view) for t in ts]
        eul, prev = [], None
        for c in cs:
            prev = B.cam_euler(c['pos'], c['aim'], c['up'], prev)
            eul.append(tuple(prev))
        B.bake(cam, 'location', [c['pos'] for c in cs])
        B.bake(cam, 'rotation_euler', eul)
        B.bake(cam.data, 'lens', [c['lens'] for c in cs], index=-1)
        B.bake(cam.data.dof, 'focus_distance', [c['focus'] for c in cs], index=-1)
        B.bake(cam.data.dof, 'aperture_fstop', [c['fstop'] for c in cs], index=-1)
    ng = B.dissolve_group()
    B.bake(ng.nodes['solid'].outputs[0], 'default_value', [solid(t) for t in ts], index=-1)
    print('cameras baked', round(time.time() - t0, 1), flush=True)


FZ = (55.65, 56.35, 73.0, 73.35)          # the world turns to splats, and back


def solid(t):
    return 1 - (1 - KEEP) * A.window(t, FZ[1], FZ[2], FZ[1] - FZ[0], FZ[3] - FZ[2])


KEEP = 0.5                                # (half of the solid world stays under the dabs: no holes)


class Splats(B.Splats):
    """The shop as a cloud of paint dabs while time is stopped. The people, the tray and the dishes stay solid, so the
    story stays readable; only the world round them turns to dabs."""

    def build(self, n_world=200000):
        rng = np.random.default_rng(5)
        bpy.context.scene.frame_set(int(60 * FPS))
        dg = bpy.context.evaluated_depsgraph_get()
        static = [o for o in bpy.data.objects if o.type == 'MESH' and o.visible_get() and o.name != 'BT_Ground' and 'Plinth' not in o.name and not o.name.startswith(
            ('CH_', 'GU_', 'BUN_', 'BT_Splat', 'BT_Blob', 'BT_Print', 'BT_Dish', 'BT_Food', 'BT_Tray', 'BT_RagT', 'BT_Hero', 'BT_Bowl'))]
        pos, col, nn = B.sample_surface(static, n_world * 4, rng, dg, np.array(B.SUN_DIR))
        # thick where the story is (the hall, the corridor), thin elsewhere
        d = np.linalg.norm(pos[:, :2] - np.array([10.8, 6.2]), axis=1)
        w = np.where(d < 4.2, 1.0, np.where(pos[:, 0] > 6.5, .45, .06))
        pick = rng.choice(len(pos), n_world, replace=False, p=w / w.sum())
        pos, col, nn = pos[pick], col[pick], nn[pick]
        # the pale gaps between the hall's planks would read as flour: wood all over
        fl = (pos[:, 0] > 8.85) & (pos[:, 2] < A.F + .03) & (col[:, 2] > .22)
        wood = np.median(col[(pos[:, 0] > 8.85) & (pos[:, 2] < A.F + .03)], 0)
        col[fl] = wood * rng.uniform(.9, 1.05, (int(fl.sum()), 1))
        rot, _ = B.normal_euler(nn, rng)
        r = rng.uniform(.024, .044, n_world) * np.where(d[pick] < 4.2, 1.0, 1.5)
        an = rng.uniform(.65, 1.5, n_world)
        self.data = dict(pos=pos, col=col, rot=rot, scl=np.stack([r * an, r / an, r * .22], 1), delay=rng.uniform(0, 1, n_world),
                         ph=rng.uniform(0, 6.28, n_world))
        os.makedirs(CACHE, exist_ok=True)
        np.savez(os.path.join(CACHE, 'world.npz'), **self.data)
        self.ob = B.point_obj('BT_Splats', n_world, self.mat_world)
        self.ob.visible_shadow = False                        # (and few faces: three times as fast, looks the same)
        for n in self.ob.modifiers[0].node_group.nodes:
            if n.bl_idname == 'GeometryNodeMeshIcoSphere':
                n.inputs['Subdivisions'].default_value = 1
        self.blob_ob = B.point_obj('BT_Blobs', A.N_FLOUR + A.N_PUFFS + A.N_SOUP, self.mat_blob)
        solidm = B.splat_material('BT_soupblob', lit=True, cam_fade=(.05, .2))
        self.soup_ob = B.point_obj('BT_BlobSoup', A.N_SOUP, solidm)

    def load(self):
        d = np.load(os.path.join(CACHE, 'world.npz'))
        self.data = {k: d[k] for k in d.files}
        self.soup_ob = bpy.data.objects['BT_BlobSoup']

    def update(self, t, view='film'):
        c = C.cam(t, view)
        vel = C.cam_vel(t, view)
        d, ob = self.data, self.ob
        on = FZ[0] - .02 < t < FZ[3] + .1
        ob.hide_render = not on
        if on:
            a = np.clip((t - FZ[0] - .45 * d['delay']) / .15, 0, 1) * (1 - np.clip((t - FZ[2] - .25 * d['delay']) / .1, 0, 1))
            breathe = .006 * np.sin(1.3 * t + d['ph'])            # the paint is alive, time is not
            pos = d['pos'] + np.stack([breathe, breathe, breathe * .6], 1)
            pos, scl, rot = self._push(pos, d['scl'], d['rot'], c['pos'], vel, radius=.45)
            B.write_points(ob, pos, d['col'], a, rot, scl)
        parts = [A.flour(t), A.puffs(t)]
        pos, scl, al, col = (np.concatenate([getattr(b, k) for b in parts]) for k in ('pos', 'scl', 'alpha', 'col'))
        self.blob_ob.hide_render = bool(al.max() <= .003)
        if al.max() > .003:
            pos, scl, rot = self._push(pos, scl, np.zeros_like(pos), c['pos'], vel, radius=.5)
            B.write_points(self.blob_ob, pos, col, al, rot, scl)
        s = A.soup(t)
        self.soup_ob.hide_render = bool(s.alpha.max() <= .003)
        if s.alpha.max() > .003:
            B.write_points(self.soup_ob, s.pos, s.col, s.alpha, np.zeros_like(s.pos), s.scl)


def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cam = B.setup_scene()
    sc = bpy.context.scene
    sc.frame_end = TL.NFRAMES - 1
    bpy.data.objects['BT_Flood'].data.energy = 0
    cams = {'film': cam}
    for v in VIEWS[1:]:
        cd = cam.data.copy()
        cd.clip_start = .012
        cams[v] = bpy.data.objects.new('BT_Cam_' + v, cd)
        sc.collection.objects.link(cams[v])
    B.load_shop()
    B.COL_MAIN = bpy.data.collections.new('Previz90')
    sc.collection.children.link(B.COL_MAIN)
    P = build_props()
    J = person('CH', {k: B.COLS[k] for k in CH_KEYS})
    G = person('GU', GUEST)
    beard = solid_mat('GU_beard', '#e9e6e0')
    B.ellipsoid('GU_Beard', (.115, 0, .045), (.045, .07, .075), beard, G['head'])
    P['bun'] = build_bun()
    bake_all(J, G, P, cams)
    S = Splats()
    S.build()
    sc.frame_set(0)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND, compress=True)
    print('saved', BLEND, flush=True)


def hidden_for(view, t):
    """What an eye-view must not see: its own head / itself."""
    if view == 'bun':
        return 'BUN_'
    if view == 'chef':
        return ('CH_Head', 'CH_Hair', 'CH_Eye', 'CH_Cheek', 'CH_Nose', 'CH_Collar', 'CH_Ribbon')
    return None


def render(view, frames=None, times=None, res=None, every=1, tag='frames'):
    sc = bpy.context.scene
    sc.camera = bpy.data.objects['BT_Cam' + ('' if view == 'film' else '_' + view)]
    if res:
        sc.render.resolution_x, sc.render.resolution_y = res
    if view != 'film':
        sc.camera.data.dof.use_dof = False
    pre = hidden_for(view, 0)
    if pre:
        for o in bpy.data.objects:
            if o.name.startswith(pre):
                o.hide_render = True
    sc.eevee.shadow_resolution_scale = .5                          # shadows were two thirds of the time
    S = Splats()
    S.load()
    cuts = {math.ceil(s[0] * FPS - 1e-6) for s in C.SHOTS} if view == 'film' else {
        math.ceil(c * FPS - 1e-6) for c in C.CUTS + ((47, 50.6, 52.6, 53.3) if view == 'bun' else ())}
    out = os.path.join(HERE, 'stills' if times else tag, view)
    os.makedirs(out, exist_ok=True)
    todo = [round(t * FPS) for t in times] if times else range(*(frames or (0, round(TL.TITLE * FPS) + 1)), every)
    t0, done = time.time(), 0
    for f in todo:
        t = f / FPS
        path = os.path.join(out, ('t%05.2f' % t).replace('.', '_') + '.png' if times else 'f%04d.png' % f)
        if not times and os.path.exists(path) and os.path.getsize(path) > 0:
            continue
        if view == 'chef' and not times and 56.0 < t < 72.95:        # his eyes are shut: nothing to render
            continue
        sc.frame_set(f)
        S.update(t, view)
        if view == 'bun':                        # so close that the sleeve would hide the hand on its head (and his face)
            for n in ('CH_UpperR', 'CH_ForeR', 'CH_CuffR'):
                bpy.data.objects[n].hide_render = 5.5 < t < 6.9 or 83.0 < t < 85.05
        if view == 'film':                       # we go through the passage door just after him: don't show its 门帘 from inside
            c = C.cam(t, 'film')['pos']
            for n in ('D_Walls_strip0', 'D_Walls_strip1'):
                bpy.data.objects[n].hide_render = bool(50 < t < 55.5 and 7.6 < c[0] < 9.35 and 4.9 < c[1] < 6.4)
        sc.render.use_motion_blur = not ({f, f + 1} & cuts)
        dense = FZ[0] < t < FZ[3] + .2 or 31.7 < t < 37.9
        sc.eevee.taa_render_samples = 18 if dense else 14
        sc.render.filepath = path
        bpy.ops.render.render(write_still=True)
        done += 1
        if times or done % 24 == 0:
            print('RENDERED %s %s  %.2f s/frame' % (view, os.path.basename(path), (time.time() - t0) / done), flush=True)


def check():
    """Cameras, the chef and the bun against the set."""
    bvh, names = B.static_bvh()
    bad = []

    def near(p):
        h = bvh.find_nearest(Vector(p))
        return h[3], names[h[2]]
    for f in range(round(TL.TITLE * FPS)):
        t = f / FPS
        for v in VIEWS:
            d, nm = near(C.cam(t, v)['pos'])
            if d < (.07 if v == 'film' else .03):
                bad.append((t, 'cam ' + v, d, nm))
        p = A.chef_pose(t)
        if not 54.8 < t:
            for z in (.55, .95, 1.35):
                d, nm = near((p['x'], p['y'], A.F + z))
                if d < .15:
                    bad.append((t, 'chef', d, nm))
        g = A.guest_pose(t)
        if 46.9 < t < 51.1:
            d, nm = near((g['x'], g['y'], A.F + .8))
            if d < .15:
                bad.append((t, 'guest', d, nm))
    sp = []
    for t, w, d, nm in bad:
        for s in sp:
            if s[2] == (w, nm) and t - s[1] < .1:
                s[1], s[3] = t, min(s[3], d)
                break
        else:
            sp.append([t, t, (w, nm), d])
    for a, b, (w, nm), d in sp:
        print('CLIP %6.2f-%6.2f %-9s %-20s %.3f' % (a, b, w, nm, d))


def anchors():
    sc = bpy.context.scene
    sc.render.resolution_x, sc.render.resolution_y = 1920, 1080
    out = []
    cam = bpy.data.objects['BT_Cam']
    sc.camera = cam
    for f in range(round(TL.TITLE * FPS) + 1):
        t = f / FPS
        sc.frame_set(f)
        b = A.bun_state(t)
        rec = {'t': t}
        for k, p in {'chef_head': R.chef_point(A.chef_pose(t), 'headtop'), 'bun_top': b['pos'] + np.array([0, 0, .06 + .10 * b['sz']]),
                     'guest': R.chef_point(A.guest_pose(t), 'headtop')}.items():
            v = world_to_camera_view(sc, cam, Vector(p))
            rec[k] = [round(v.x, 4), round(1 - v.y, 4), round(v.z, 3)]
        out.append(rec)
    json.dump(out, open(os.path.join(HERE, 'anchors.json'), 'w'))
    print('anchors', len(out))


def main():
    av = sys.argv[sys.argv.index('--') + 1:]

    def opt(n, conv, d=None):
        return conv(av[av.index(n) + 1]) if n in av else d
    if av[0] == 'build':
        build()
    elif av[0] == 'render':
        render(opt('--view', str, 'film'), opt('--frames', lambda s: tuple(int(x) for x in s.split('-'))),
               opt('--times', lambda s: [float(x) for x in s.split(',')]), opt('--res', lambda s: tuple(int(x) for x in s.split('x'))),
               opt('--every', int, 1), opt('--tag', str, 'frames'))
    else:
        globals()[av[0]]()


if __name__ == '__main__':
    main()
