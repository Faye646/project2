"""《包子时间》三维预演: the Blender layer.

  blender -b -P bt_blender.py -- build            the scene (二级 shop + stand-ins + props), every move baked as keys,
                                                  saved as BaoTimePreviz.blend (scrub it in Blender)
  blender -b BaoTimePreviz.blend -P bt_blender.py -- check        clipping report: camera / chef / bun vs the set
  blender -b BaoTimePreviz.blend -P bt_blender.py -- render [--frames a-b] [--every n] [--res WxH] [--times t,t]
                                                  EEVEE frames into frames/ (or stills/ for --times)
  blender -b BaoTimePreviz.blend -P bt_blender.py -- anchors      2D anchors per frame (for the burn-ins) -> anchors.json

Motion comes from bt_anim / bt_camera (pure Python). The splat look (4DGS) of the opening, the freeze and the end is a
point cloud instanced with ellipsoids whose positions and alphas are written every frame; the solid world dissolves
in and out through one shared shader group (BT_Dissolve) whose values are keyed.
"""
import json
import math
import os
import sys
import time

import numpy as np

import bpy
import bmesh
from bpy_extras import anim_utils
from bpy_extras.object_utils import world_to_camera_view
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
if HERE not in sys.path:
    sys.path.insert(0, HERE)
import bt_anim as A          # noqa: E402
import bt_camera as C        # noqa: E402
import bt_rig as R           # noqa: E402
import bt_timeline as TL     # noqa: E402

SHOP = r'E:/project2/WhiteModel/Shop2/SM_Shop2.blend'
PAL = json.load(open(r'E:/project2/WhiteModel/Shop2/palette.json', encoding='utf-8'))['toon']
BLEND = os.path.join(HERE, 'BaoTimePreviz.blend')
CACHE = os.path.join(HERE, 'cache')
FPS = TL.FPS
SHOP_C = (8.4, 5.8)          # the shop's middle (for the end's dissolve)


# ================================================================== colours and materials

def lin(h):
    h = h.lstrip('#')
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c)


def shade_of(h, k=0.70):
    r, g, b = lin(h)
    return (r * k * 0.96, g * k * 0.94, b * k * 1.02)


COLS = {   # stand-ins and new props: lit colour (sRGB hex)
    'ch_hair': '#3d3236', 'ch_ribbon': '#c0503a', 'ch_shirt': '#b35f48', 'ch_collar': '#f0d4ac', 'ch_apron': '#efcfa8',
    'ch_skin': '#efb88e', 'ch_pants': '#5b4a45', 'ch_shoe': '#2e2626', 'ch_eye': '#231c1c', 'ch_cheek': '#f2a89a',
    'bun_body': '#f8e8d2', 'bun_knot': '#ecd5b6', 'bun_cheek': '#f2a89a', 'bun_sprout': '#8fb24f', 'bun_eye': '#2b2222',
    'bamboo': '#d9b97a', 'lidwood': '#a8743f', 'burlap': '#c9ad7f', 'flour': '#f7f3ea', 'bowl': '#f1ede4',
    'board': '#c99a5e', 'greens': '#7fa64a', 'incense': '#8b4a3a', 'footprint': '#fffdf6', 'ground': '#cbb894',
    'rag': '#d8e2ea', 'blade': '#9aa3a8', 'plainbun': '#f6e3cc', 'plainknot': '#ecd5b6',
}


def sock(node, name, kind, out=False):
    """A Mix node's socket by type: kind 'Float' / 'Vector' / 'Color'."""
    for s in (node.outputs if out else node.inputs):
        if s.identifier == '%s_%s' % (name, kind):
            return s
    return (node.outputs if out else node.inputs)[name]


def dissolve_group():
    """BT_Dissolve: alpha of the solid world. 'solid' (0..1) eats it in noise blotches (opening, freeze); 'edgeR' and
    'groundR' (m) cut it off beyond that distance from the shop's middle (the end: the diorama, edges to dots)."""
    ng = bpy.data.node_groups.get('BT_Dissolve')
    if ng:
        return ng
    ng = bpy.data.node_groups.new('BT_Dissolve', 'ShaderNodeTree')
    ng.interface.new_socket(name='Ground', in_out='INPUT', socket_type='NodeSocketFloat')
    ng.interface.new_socket(name='Alpha', in_out='OUTPUT', socket_type='NodeSocketFloat')
    N, L = ng.nodes, ng.links
    gi, go = N.new('NodeGroupInput'), N.new('NodeGroupOutput')
    geo = N.new('ShaderNodeNewGeometry')
    noise = N.new('ShaderNodeTexNoise')
    noise.inputs['Scale'].default_value = 2.2
    noise.inputs['Detail'].default_value = 3.0
    L.new(geo.outputs['Position'], noise.inputs['Vector'])
    rng = N.new('ShaderNodeMapRange')            # noise 0.3..0.7 -> 0..1
    rng.inputs['From Min'].default_value, rng.inputs['From Max'].default_value = 0.30, 0.70
    L.new(noise.outputs['Fac'], rng.inputs['Value'])
    for nm, v in (('solid', 1.0), ('edgeR', 1000.0), ('groundR', 1000.0)):
        n = N.new('ShaderNodeValue')
        n.name = n.label = nm
        n.outputs[0].default_value = v
    s102 = N.new('ShaderNodeMath')
    s102.operation = 'MULTIPLY'
    s102.inputs[1].default_value = 1.02
    L.new(N['solid'].outputs[0], s102.inputs[0])
    lt = N.new('ShaderNodeMath')
    lt.operation = 'LESS_THAN'
    L.new(rng.outputs['Result'], lt.inputs[0])
    L.new(s102.outputs[0], lt.inputs[1])
    # distance from the shop's middle (xy), roughened by the noise
    sep = N.new('ShaderNodeSeparateXYZ')
    L.new(geo.outputs['Position'], sep.inputs[0])
    dx = N.new('ShaderNodeMath')
    dx.operation = 'SUBTRACT'
    dx.inputs[1].default_value = SHOP_C[0]
    L.new(sep.outputs['X'], dx.inputs[0])
    dy = N.new('ShaderNodeMath')
    dy.operation = 'SUBTRACT'
    dy.inputs[1].default_value = SHOP_C[1]
    L.new(sep.outputs['Y'], dy.inputs[0])
    hyp = N.new('ShaderNodeVectorMath')
    hyp.operation = 'LENGTH'
    comb = N.new('ShaderNodeCombineXYZ')
    L.new(dx.outputs[0], comb.inputs['X'])
    L.new(dy.outputs[0], comb.inputs['Y'])
    L.new(comb.outputs[0], hyp.inputs[0])
    rough = N.new('ShaderNodeMath')
    rough.operation = 'MULTIPLY_ADD'
    rough.inputs[1].default_value = 2.5
    L.new(rng.outputs['Result'], rough.inputs[0])
    L.new(hyp.outputs['Value'], rough.inputs[2])
    pickR = N.new('ShaderNodeMix')
    pickR.data_type = 'FLOAT'
    L.new(gi.outputs['Ground'], sock(pickR, 'Factor', 'Float'))
    L.new(N['edgeR'].outputs[0], sock(pickR, 'A', 'Float'))
    L.new(N['groundR'].outputs[0], sock(pickR, 'B', 'Float'))
    lt2 = N.new('ShaderNodeMath')
    lt2.operation = 'LESS_THAN'
    L.new(rough.outputs[0], lt2.inputs[0])
    L.new(sock(pickR, 'Result', 'Float', out=True), lt2.inputs[1])
    mul = N.new('ShaderNodeMath')
    mul.operation = 'MULTIPLY'
    L.new(lt.outputs[0], mul.inputs[0])
    L.new(lt2.outputs[0], mul.inputs[1])
    L.new(mul.outputs[0], go.inputs['Alpha'])
    return ng


def toon_material(name, lit, shade=None, emission=0.0, ground=False, dissolve=True, mat=None):
    """Two-tone toon (the game's palette: lit and shade) from the real lighting (Shader to RGB), so the sun's shadows
    and the lights still read; alpha from BT_Dissolve."""
    m = mat or bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    nt = m.node_tree
    nt.nodes.clear()
    N, L = nt.nodes, nt.links
    out = N.new('ShaderNodeOutputMaterial')
    dif = N.new('ShaderNodeBsdfDiffuse')
    dif.inputs['Color'].default_value = (1, 1, 1, 1)
    s2r = N.new('ShaderNodeShaderToRGB')
    L.new(dif.outputs[0], s2r.inputs[0])
    bw = N.new('ShaderNodeRGBToBW')
    L.new(s2r.outputs['Color'], bw.inputs[0])
    f = N.new('ShaderNodeMapRange')
    f.interpolation_type = 'SMOOTHSTEP'
    f.inputs['From Min'].default_value, f.inputs['From Max'].default_value = 0.75, 1.25
    L.new(bw.outputs[0], f.inputs['Value'])
    mix = N.new('ShaderNodeMix')
    mix.data_type = 'RGBA'
    sock(mix, 'A', 'Color').default_value = (*(shade or shade_of('#808080')), 1)
    sock(mix, 'B', 'Color').default_value = (*lit, 1)
    L.new(f.outputs['Result'], sock(mix, 'Factor', 'Float'))
    # strong light (the street outside) brightens past "lit"
    boost = N.new('ShaderNodeMapRange')
    boost.inputs['From Min'].default_value, boost.inputs['From Max'].default_value = 4.6, 11.0
    boost.inputs['To Min'].default_value, boost.inputs['To Max'].default_value = 1.0, 1.9
    L.new(bw.outputs[0], boost.inputs['Value'])
    mulc = N.new('ShaderNodeVectorMath')
    mulc.operation = 'SCALE'
    L.new(sock(mix, 'Result', 'Color', out=True), mulc.inputs[0])
    L.new(boost.outputs['Result'], mulc.inputs['Scale'])
    em = N.new('ShaderNodeEmission')
    L.new(mulc.outputs[0], em.inputs['Color'])
    em.inputs['Strength'].default_value = 1.0
    shader = em.outputs[0]
    if emission > 0:
        add = N.new('ShaderNodeAddShader')
        e2 = N.new('ShaderNodeEmission')
        e2.inputs['Color'].default_value = (*lit, 1)
        e2.inputs['Strength'].default_value = emission
        L.new(em.outputs[0], add.inputs[0])
        L.new(e2.outputs[0], add.inputs[1])
        shader = add.outputs[0]
    if dissolve:
        g = N.new('ShaderNodeGroup')
        g.node_tree = dissolve_group()
        g.inputs['Ground'].default_value = 1.0 if ground else 0.0
        tr = N.new('ShaderNodeBsdfTransparent')
        mx = N.new('ShaderNodeMixShader')
        L.new(g.outputs['Alpha'], mx.inputs['Fac'])
        L.new(tr.outputs[0], mx.inputs[1])
        L.new(shader, mx.inputs[2])
        shader = mx.outputs[0]
        try:
            m.surface_render_method = 'DITHERED'
        except Exception:
            pass
        try:
            m.use_transparent_shadow = True
        except Exception:
            pass
    L.new(shader, out.inputs['Surface'])
    m.diffuse_color = (*lit, 1)
    return m


MATS = {}


def mat(key, **kw):
    if key not in MATS:
        h = COLS[key]
        if key.startswith('bun_') or key == 'footprint':
            kw.setdefault('dissolve', False)      # the bun stays solid; so do the flour prints it leaves
        MATS[key] = toon_material('BT_' + key, lin(h), shade_of(h, 0.72), **kw)
    return MATS[key]


def outline_material():
    m = bpy.data.materials.get('BT_outline')
    if m:
        return m
    m = bpy.data.materials.new('BT_outline')
    try:
        m.use_nodes = True
    except Exception:
        pass
    nt = m.node_tree
    nt.nodes.clear()
    out = nt.nodes.new('ShaderNodeOutputMaterial')
    em = nt.nodes.new('ShaderNodeEmission')
    em.inputs['Color'].default_value = (0.13, 0.09, 0.08, 1)
    nt.links.new(em.outputs[0], out.inputs['Surface'])
    m.use_backface_culling = True
    try:
        m.use_backface_culling_shadow = True
    except Exception:
        pass
    return m


# ================================================================== little mesh makers

COL_MAIN = None


def link(ob, col=None):
    (col or COL_MAIN).objects.link(ob)
    return ob


def mesh_obj(name, bm, material, parent=None, smooth=True, col=None):
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    if smooth:
        me.shade_smooth()
    for m in (material if isinstance(material, (list, tuple)) else [material]):
        me.materials.append(m)
    ob = bpy.data.objects.new(name, me)
    link(ob, col)
    if parent is not None:
        ob.parent = parent
    return ob


def ellipsoid(name, c, r, material, parent=None, seg=(20, 12)):
    bm = bmesh.new()
    M = Matrix.Translation(Vector(c)) @ Matrix.Diagonal((*(r if isinstance(r, (tuple, list)) else (r, r, r)), 1))
    bmesh.ops.create_uvsphere(bm, u_segments=seg[0], v_segments=seg[1], radius=1.0, matrix=M)
    return mesh_obj(name, bm, material, parent)


def capsule(name, r, z0, z1, material, parent=None, seg=16, rx=None):
    """Along local z from z0 to z1 (z1 < z0 for limbs hanging down)."""
    bm = bmesh.new()
    lo, hi = min(z0, z1), max(z0, z1)
    rings = []
    nv = 6
    prof = []
    for k in range(nv + 1):
        a = -math.pi / 2 + (math.pi / 2) * k / nv
        prof.append((r * math.cos(a), lo + r + r * math.sin(a)))
    for k in range(nv + 1):
        a = (math.pi / 2) * k / nv
        prof.append((r * math.cos(a), hi - r + r * math.sin(a)))
    sx = (rx or r) / r
    for rad, z in prof:
        rings.append([bm.verts.new((sx * rad * math.cos(2 * math.pi * i / seg), rad * math.sin(2 * math.pi * i / seg), z))
                      for i in range(seg)])
    for ra, rb in zip(rings, rings[1:]):
        for i in range(seg):
            bm.faces.new((ra[i], ra[(i + 1) % seg], rb[(i + 1) % seg], rb[i]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return mesh_obj(name, bm, material, parent)


def lathe(name, prof, material, parent=None, n=32, cap_top=True, cap_bottom=True, c=(0, 0, 0)):
    bm = bmesh.new()
    rings = []
    for rad, z in prof:
        rings.append([bm.verts.new((c[0] + rad * math.cos(2 * math.pi * i / n), c[1] + rad * math.sin(2 * math.pi * i / n),
                                    c[2] + z)) for i in range(n)])
    for ra, rb in zip(rings, rings[1:]):
        for i in range(n):
            bm.faces.new((ra[i], ra[(i + 1) % n], rb[(i + 1) % n], rb[i]))
    if cap_bottom and prof[0][0] > 1e-6:
        bm.faces.new(list(reversed(rings[0])))
    if cap_top and prof[-1][0] > 1e-6:
        bm.faces.new(rings[-1])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return mesh_obj(name, bm, material, parent)


def rbox(name, lo, hi, r, material, parent=None):
    bm = bmesh.new()
    c = [(a + b) / 2 for a, b in zip(lo, hi)]
    s = [(b - a) for a, b in zip(lo, hi)]
    bmesh.ops.create_cube(bm, size=1.0, matrix=Matrix.Translation(Vector(c)) @ Matrix.Diagonal((*s, 1)))
    if r > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=min(r, 0.49 * min(s)), offset_type='OFFSET', segments=3,
                        profile=0.5, affect='EDGES', clamp_overlap=True)
    return mesh_obj(name, bm, material, parent)


def empty(name, parent=None, loc=(0, 0, 0)):
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.05
    link(e)
    e.parent = parent
    e.location = loc
    return e


def add_outline(ob, thick=0.0035):
    m = outline_material()
    ob.data.materials.append(m)
    md = ob.modifiers.new('Outline', 'SOLIDIFY')
    md.thickness = thick
    md.offset = 1.0
    md.use_flip_normals = True
    md.material_offset = len(ob.data.materials) - 1
    md.use_rim = False


# ================================================================== the set

def load_shop():
    with bpy.data.libraries.load(SHOP, link=False) as (src, dst):
        dst.objects = [n for n in src.objects if n != 'Camera' and not n.startswith('Spot_')]
    col = bpy.data.collections.new('Shop')
    bpy.context.scene.collection.children.link(col)
    for ob in dst.objects:
        if ob is not None:
            col.objects.link(ob)
    bpy.context.view_layer.update()          # parents' transforms into matrix_world before anything reads it
    for m in bpy.data.materials:
        if m.name.startswith('M_') and m.name[2:] in PAL:
            p = PAL[m.name[2:]]
            toon_material(m.name, lin(p['lit']), lin(p['shade']), emission=p.get('emission', 0.0) * 1.5, mat=m)
    return col


def split_islands(ob, mat_name, keep):
    """Take the faces of material mat_name whose islands pass keep(bbox) out of ob into objects of their own,
    each with its origin at the middle of its top edge. Returns [(object, (xmin, xmax, ymin, ymax, zmin, zmax))]."""
    me = ob.data
    mats = [m.name for m in me.materials]
    ci = mats.index(mat_name)
    bm = bmesh.new()
    bm.from_mesh(me)
    bm.faces.ensure_lookup_table()
    W = ob.matrix_world
    seen, islands = set(), []
    for f in bm.faces:
        if f.material_index != ci or f.index in seen:
            continue
        stack, isl = [f], []
        seen.add(f.index)
        while stack:
            g = stack.pop()
            isl.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h.material_index == ci and h.index not in seen:
                        seen.add(h.index)
                        stack.append(h)
        islands.append(isl)
    out, kill = [], []
    for k, isl in enumerate(islands):
        vs = [W @ v.co for f in isl for v in f.verts]
        bb = (min(v.x for v in vs), max(v.x for v in vs), min(v.y for v in vs), max(v.y for v in vs),
              min(v.z for v in vs), max(v.z for v in vs))
        if not keep(bb):
            continue
        pivot = Vector(((bb[0] + bb[1]) / 2, (bb[2] + bb[3]) / 2, bb[5]))
        nb = bmesh.new()
        vmap = {}
        for f in isl:
            for v in f.verts:
                if v not in vmap:
                    vmap[v] = nb.verts.new((W @ v.co) - pivot)
            nb.faces.new([vmap[v] for v in f.verts])
        strip = mesh_obj('%s_strip%d' % (ob.name, len(out)), nb, me.materials[ci], smooth=False)
        strip.location = pivot
        out.append((strip, bb))
        kill.extend(isl)
    bmesh.ops.delete(bm, geom=list(set(kill)), context='FACES')
    bm.to_mesh(me)
    bm.free()
    return out


def build_set():
    """The new props: pot lid, steamer, plain buns, flour sack, bowl rack and its stack, board, incense, footprints,
    the ground; the curtains split out of the walls."""
    P = {}
    # --- the street door's 门帘 (4 strips) and the passage's (2 strips)
    P['noren'] = [s for s, bb in sorted(split_islands(bpy.data.objects['C_Walls'], 'M_Cloth', lambda bb: True),
                                        key=lambda sb: sb[1][0])]
    P['passage'] = [s for s, bb in sorted(split_islands(bpy.data.objects['D_Walls'], 'M_Cloth',
                                                        lambda bb: 8.85 < bb[0] < 8.95 and bb[3] < 6.3),
                                          key=lambda sb: sb[1][2])]
    # --- pot lid on wok 2
    P['lid'] = lathe('BT_PotLid', [(0, 0.075), (0.03, 0.074), (0.035, 0.06), (0.07, 0.052), (0.2, 0.032),
                                   (A.LID_R, 0.008), (A.LID_R, 0.0), (A.LID_R - 0.02, 0.0)], mat('lidwood'), n=40)
    ellipsoid('BT_PotLidKnob', (0, 0, 0.078), (0.035, 0.035, 0.02), mat('lidwood'), P['lid'])
    # --- steamer on wok 3
    st = empty('BT_Steamer', loc=(*A.STEAMER, 0.0))
    z0 = 1.22
    lathe('BT_SteamerBody', [(A.STEAMER_R - 0.014, A.STEAMER_TOP), (A.STEAMER_R - 0.014, z0 + 0.01),
                             (A.STEAMER_R, z0), (A.STEAMER_R, A.STEAMER_TOP)], mat('bamboo'), st, n=40,
          cap_top=False, cap_bottom=False)
    for zb in (z0 + 0.04, A.STEAMER_TOP - 0.03):
        lathe('BT_SteamerBand', [(A.STEAMER_R + 0.004, zb - 0.012), (A.STEAMER_R + 0.004, zb + 0.012)],
              mat('lidwood'), st, n=40, cap_top=False, cap_bottom=False)
    lathe('BT_SteamerFloor', [(A.STEAMER_R - 0.012, 0.0), (A.STEAMER_R - 0.012, 0.012)], mat('bamboo'), st,
          n=40, c=(0, 0, A.STEAMER_TOP - 0.10))
    P['steamer_lid'] = lathe('BT_SteamerLid', [(0, 0.085), (0.06, 0.082), (0.15, 0.06), (A.STEAMER_R + 0.008, 0.02),
                                               (A.STEAMER_R + 0.008, 0.0), (A.STEAMER_R - 0.01, 0.0)],
                             mat('bamboo'), n=40)
    # --- the bun (the system) and five plain ones
    P['bun'] = build_bun()
    P['plain'] = [build_plain_bun('BT_PlainBun%d' % k) for k in range(5)]
    # --- flour sack
    P['sack'] = lathe('BT_Sack', [(0.15, 0.0), (0.2, 0.03), (0.225, 0.14), (0.225, 0.32), (0.205, 0.46),
                                  (0.19, 0.50), (0.205, 0.525), (0.205, 0.55), (0.18, 0.555), (0.172, 0.53)],
                      mat('burlap'), n=28, cap_top=False)
    P['sack'].location = (*A.SACK, A.F)
    lathe('BT_SackFlour', [(0.172, 0.0), (0.12, 0.012), (0.0, 0.02)], mat('flour'), P['sack'], n=28,
          c=(0, 0, 0.50), cap_bottom=False)
    # --- bowl rack (碗架) and its stack of eight bowls
    rk = empty('BT_Rack', loc=(A.RACK[0], A.RACK[1] - 0.15, A.F))     # pivot: its front feet
    hx, hy = 0.35, 0.15
    for sx in (-1, 1):
        for sy in (-1, 1):
            rbox('BT_RackLeg', (sx * (hx - 0.03) - 0.02, 0.15 + sy * (hy - 0.02) - 0.02, 0.0),
                 (sx * (hx - 0.03) + 0.02, 0.15 + sy * (hy - 0.02) + 0.02, A.RACK_TOP - A.F), 0.008,
                 bpy.data.materials['M_Wood'], rk)
    for zt in (0.44, A.RACK_TOP - A.F):
        rbox('BT_RackShelf', (-hx, 0.0, zt - 0.03), (hx, 0.30, zt), 0.01, bpy.data.materials['M_Wood'], rk)
    P['rack'] = rk
    P['bowls'] = [lathe('BT_Bowl%d' % k, [(0.0, 0.0), (0.04, 0.0), (0.045, 0.006), (0.08, 0.03), (0.1, 0.058),
                                          (0.094, 0.06), (0.075, 0.034), (0.04, 0.012), (0.0, 0.012)],
                        mat('bowl'), n=32, cap_top=False, cap_bottom=False) for k in range(A.NB)]
    # --- chopping board and greens, incense
    lathe('BT_Board', [(0.17, 0.0), (0.17, 0.045)], mat('board'), n=36, c=(*A.BOARD, A.ANTAI - 0.005))
    for k, (dx, dy) in enumerate(((0.10, -0.06), (0.12, 0.02), (0.07, 0.06), (0.13, -0.02), (0.09, 0.0))):
        ellipsoid('BT_Greens', (A.BOARD[0] + dx, A.BOARD[1] + dy, A.ANTAI + 0.05), (0.018, 0.012, 0.008),
                  mat('greens'))
    lathe('BT_IncenseCup', [(0.03, 0.0), (0.05, 0.035), (0.046, 0.04), (0.03, 0.01)], mat('bowl'), n=24,
          c=(*A.INCENSE, A.ANTAI), cap_top=False)
    lathe('BT_IncenseSand', [(0.044, 0.0), (0.0, 0.004)], mat('burlap'), n=24, c=(*A.INCENSE, A.ANTAI + 0.032),
          cap_bottom=False)
    P['incense'] = capsule('BT_Incense', 0.0035, 0.0, 0.22, mat('incense'), seg=8)
    P['incense'].location = (*A.INCENSE, A.ANTAI + 0.034)
    em = bpy.data.materials.new('BT_ember')
    toon_material('BT_ember', lin('#ff8a3a'), lin('#ff6a20'), emission=6.0, mat=em)
    P['ember'] = ellipsoid('BT_Ember', (0, 0, 0), 0.006, em, seg=(10, 6))
    # --- footprints (flour)
    P['prints'] = []
    for k, (tbl, (x, y), ton, toff) in enumerate(A.footprints()):
        fp = ellipsoid('BT_Print%d' % k, (0, 0, 0), (0.014, 0.011, 0.002), mat('footprint'), seg=(12, 6))
        fp.location = (x, y, A.TOP + 0.007)
        P['prints'].append((fp, ton, toff))
    # --- ground (the street, a plain earth plane that the end dissolves away)
    bm = bmesh.new()
    bmesh.ops.create_grid(bm, x_segments=1, y_segments=1, size=70.0)
    g = mesh_obj('BT_Ground', bm, toon_material('BT_ground', lin(COLS['ground']), shade_of(COLS['ground'], 0.78),
                                                ground=True), smooth=False)
    g.location = (SHOP_C[0], SHOP_C[1], -0.004)
    return P


# ================================================================== the stand-ins

def build_chef():
    J = {}
    for name, (parent, off) in R.CHEF_JOINTS.items():
        J[name] = empty('CH_' + name, J.get(parent), off)
    m = mat
    # hips and legs
    rbox('CH_Pelvis', (-0.11, -0.155, -0.11), (0.11, 0.155, 0.06), 0.06, m('ch_pants'), J['hip'])
    for s in 'LR':
        capsule('CH_Thigh' + s, 0.066, 0.02, -0.36, m('ch_pants'), J['leg' + s])
        capsule('CH_Shin' + s, 0.056, 0.02, -0.29, m('ch_pants'), J['shin' + s])
        rbox('CH_Shoe' + s, (-0.06, -0.05, -0.35), (0.12, 0.05, -0.265), 0.035, m('ch_shoe'), J['shin' + s])
    # torso: shirt, apron, collar
    capsule('CH_Body', 0.165, -0.06, 0.47, m('ch_shirt'), J['torso'], seg=20, rx=0.125)
    rbox('CH_Apron', (0.095, -0.135, -0.20), (0.142, 0.135, 0.33), 0.02, m('ch_apron'), J['torso'])
    lathe('CH_Collar', [(0.075, 0.43), (0.085, 0.45), (0.07, 0.49), (0.06, 0.48)], m('ch_collar'), J['torso'], n=20)
    # head, hair, bun, ribbon, face
    head = J['head']
    ellipsoid('CH_Head', (0.0, 0.0, 0.15), (0.14, 0.135, 0.145), m('ch_skin'), head)
    hair = ellipsoid('CH_Hair', (0.0, 0.0, 0.0), (0.15, 0.148, 0.14), m('ch_hair'), head)
    hair.location = (-0.03, 0.0, 0.18)
    hair.rotation_euler = (0.0, math.radians(-22), 0.0)     # the fringe sits high, the back comes down
    ellipsoid('CH_HairBun', (-0.015, 0.0, 0.27), (0.066, 0.066, 0.06), m('ch_hair'), head)
    lathe('CH_Ribbon', [(0.07, 0.0), (0.072, 0.012), (0.066, 0.024)], m('ch_ribbon'), head, n=20,
          c=(-0.015, 0.0, 0.215), cap_top=False, cap_bottom=False)
    rib = empty('CH_RibbonTails', head, (-0.075, 0.0, 0.23))
    for s in (-1, 1):
        ob = ellipsoid('CH_RibbonTail', (-0.05, s * 0.02, -0.01), (0.055, 0.016, 0.006), m('ch_ribbon'), rib)
        ob.rotation_euler = (0, 0, math.radians(s * 12))
    for s in (-1, 1):
        ellipsoid('CH_Eye', (0.126, s * 0.048, 0.16), (0.012, 0.016, 0.02), m('ch_eye'), head, seg=(10, 8))
        ellipsoid('CH_Cheek', (0.121, s * 0.08, 0.112), (0.008, 0.026, 0.016), m('ch_cheek'), head, seg=(10, 6))
    ellipsoid('CH_Nose', (0.142, 0.0, 0.13), (0.016, 0.014, 0.014), m('ch_skin'), head, seg=(10, 6))
    # arms
    for s in 'LR':
        capsule('CH_Upper' + s, 0.05, 0.03, -0.26, m('ch_shirt'), J['arm' + s])
        capsule('CH_Fore' + s, 0.045, 0.02, -0.20, m('ch_shirt'), J['fore' + s])
        lathe('CH_Cuff' + s, [(0.049, -0.21), (0.05, -0.19)], m('ch_collar'), J['fore' + s], n=16,
              cap_top=False, cap_bottom=False)
        ellipsoid('CH_Hand' + s, (0.0, 0.0, -0.237), (0.045, 0.04, 0.048), m('ch_skin'), J['fore' + s])
    rag = rbox('CH_Rag', (-0.02, -0.065, -0.33), (0.075, 0.065, -0.24), 0.01, m('rag'), J['foreR'])
    knife = empty('CH_Knife', J['foreR'], (0.0, 0.0, -0.24))
    rbox('CH_Blade', (0.0, -0.004, -0.17), (0.085, 0.004, -0.02), 0.004, m('blade'), knife)
    rbox('CH_Handle', (0.01, -0.012, -0.02), (0.035, 0.012, 0.06), 0.008, bpy.data.materials['M_Wood'], knife)
    J['rag'], J['knife'], J['ribbon'] = rag, knife, rib
    return J


def build_bun():
    root = empty('BUN_root')
    body = lathe('BUN_Body', [(0.0, 0.0), (0.05, 0.002), (0.063, 0.014), (0.066, 0.034), (0.06, 0.06),
                              (0.046, 0.083), (0.022, 0.097), (0.0, 0.101)], mat('bun_body'), root, n=36)
    add_outline(body)
    ellipsoid('BUN_Knot', (0, 0, 0.099), (0.014, 0.014, 0.008), mat('bun_knot'), root, seg=(12, 6))
    sp = empty('BUN_Sprout', root, (0.0, 0.0, 0.104))
    capsule('BUN_Stem', 0.0035, -0.004, 0.014, mat('bun_sprout'), sp, seg=8)
    leaves = []
    for s in (-1, 1):
        piv = empty('BUN_LeafPivot', sp, (0.0, 0.0, 0.012))
        ellipsoid('BUN_Leaf', (0.0, s * 0.018, 0.0), (0.008, 0.019, 0.003), mat('bun_sprout'), piv, seg=(12, 6))
        leaves.append((piv, s))
    for s in (-1, 1):
        ellipsoid('BUN_Eye', (0.058, s * 0.02, 0.052), (0.004, 0.0062, 0.0085), mat('bun_eye'), root, seg=(10, 6))
        ellipsoid('BUN_Cheek', (0.056, s * 0.037, 0.037), (0.004, 0.012, 0.0075), mat('bun_cheek'), root,
                  seg=(10, 6))
        ellipsoid('BUN_Foot', (0.022, s * 0.027, 0.004), (0.017, 0.014, 0.008), mat('bun_body'), root, seg=(10, 6))
    ellipsoid('BUN_ArmL', (0.006, 0.065, 0.036), 0.013, mat('bun_body'), root, seg=(10, 6))
    arm_r = empty('BUN_ArmRPivot', root, (0.006, -0.065, 0.036))
    ellipsoid('BUN_ArmR', (0, 0, 0), 0.013, mat('bun_body'), arm_r, seg=(10, 6))
    return dict(root=root, sprout=sp, leaves=leaves, arm=arm_r)


def build_plain_bun(name):
    root = empty(name)
    lathe(name + '_Body', [(0.0, 0.0), (0.05, 0.002), (0.063, 0.014), (0.066, 0.034), (0.06, 0.06),
                           (0.046, 0.083), (0.022, 0.097), (0.0, 0.101)], mat('plainbun'), root, n=36)
    ellipsoid(name + '_Knot', (0, 0, 0.099), (0.014, 0.014, 0.008), mat('plainknot'), root, seg=(12, 6))
    return root


# ================================================================== keys

def _fc(idb, path, index=None):
    if index is None:
        idb.keyframe_insert(path, frame=0)
    else:
        idb.keyframe_insert(path, index=index, frame=0)
    owner = idb.id_data
    full = path if idb == owner else idb.path_from_id(path)
    ad = owner.animation_data
    cb = anim_utils.action_get_channelbag_for_slot(ad.action, ad.action_slot)
    fc = cb.fcurves.find(full, index=index or 0)
    assert fc is not None, (owner, full, index)
    return fc


def _fill(fc, frames, vals):
    kp = fc.keyframe_points
    kp.clear()
    kp.add(len(frames))
    co = np.empty(2 * len(frames))
    co[0::2] = frames
    co[1::2] = vals
    kp.foreach_set('co', co)
    kp.foreach_set('interpolation', np.ones(len(frames), dtype=np.int32))   # LINEAR
    fc.update()


def bake(idb, path, values, index=None, frames=None):
    """Key idb.path at every frame. values: n (a single float property) or n x k (a vector / colour)."""
    values = np.asarray(values, float)
    frames = np.arange(len(values), dtype=float) if frames is None else np.asarray(frames, float)
    if values.ndim == 1:
        _fill(_fc(idb, path, None if index in (None, -1) else index), frames, values)
    else:
        for j in range(values.shape[1]):
            _fill(_fc(idb, path, j), frames, values[:, j])


def cam_euler(pos, aim, up, prev=None):
    f = Vector(aim) - Vector(pos)
    f.normalize()
    zc = -f
    xc = Vector(up).cross(zc)
    if xc.length < 1e-6:
        xc = Vector((1, 0, 0))
    xc.normalize()
    yc = zc.cross(xc)
    M = Matrix((xc, yc, zc)).transposed()
    return M.to_euler('XYZ', prev) if prev is not None else M.to_euler('XYZ')


def bake_all(J, P, cam):
    n = TL.NFRAMES + 2                      # one past the end for the motion blur
    ts = [f / FPS for f in range(n)]
    t0 = time.time()
    # --- chef
    poses = [A.chef_pose(t) for t in ts]
    locs = {k: [] for k in R.CHEF_JOINTS}
    for p in poses:
        L = R.chef_locals(p)
        for k in R.CHEF_JOINTS:
            locs[k].append(L[k])
    for k, seq in locs.items():
        bake(J[k], 'location', [s[0] for s in seq])
        bake(J[k], 'rotation_euler', [[math.radians(a) for a in s[1]] for s in seq])
    bake(J['rag'], 'scale', [[p['rag'] + 1e-4] * 3 for p in poses])
    bake(J['knife'], 'scale', [[p['knife'] + 1e-4] * 3 for p in poses])
    bake(J['ribbon'], 'rotation_euler', [[0.0, math.radians(-p['ribbon']), 0.0] for p in poses])
    print('chef baked', round(time.time() - t0, 1))
    # --- bun
    st = [A.bun_state(t) for t in ts]
    bun = P['bun']
    bake(bun['root'], 'location', [s['pos'] for s in st])
    bake(bun['root'], 'rotation_euler', [[math.radians(s['tilt'][0]), math.radians(s['tilt'][1]),
                                          math.radians(s['yaw'])] for s in st])
    bake(bun['root'], 'scale', [[s['sxy'], s['sxy'], s['sz']] if s['visible'] else [1e-4] * 3 for s in st])
    sp = [s['sprout'] for s in st]
    bake(bun['sprout'], 'scale', [[1 + 0.25 * max(0, v - 1) / 0.35, 1 + 0.25 * max(0, v - 1) / 0.35,
                                   1 + 0.9 * max(0, v - 1) / 0.35] for v in sp])
    for piv, sgn in bun['leaves']:
        ang = [math.radians(A.lerp(-78, 32, A.clamp(v)) + 25 * max(0, v - 1) / 0.35) for v in sp]
        bake(piv, 'rotation_euler', [[sgn * a, 0.0, 0.0] for a in ang])
    arm0, arm1 = np.array([0.006, -0.065, 0.036]), np.array([0.018, -0.03, 0.112])
    bake(bun['arm'], 'location', [arm0 * (1 - s['arm']) + arm1 * s['arm'] for s in st])
    print('bun baked', round(time.time() - t0, 1))
    # --- props
    lid = [A.pot_lid(t) for t in ts]
    bake(P['lid'], 'location', [l[0] for l in lid])
    bake(P['lid'], 'rotation_euler', [[math.radians(a) for a in l[1]] for l in lid])
    sl = [A.steamer_lid(t) for t in ts]
    bake(P['steamer_lid'], 'location', [l[0] for l in sl])
    bake(P['steamer_lid'], 'rotation_euler', [[math.radians(a) for a in l[1]] for l in sl])
    sb = [A.steamer_buns(t) for t in ts]
    for k, ob in enumerate(P['plain']):
        bake(ob, 'location', [b[k] for b in sb])
        a = math.radians(90 + 60 * [i for i in range(6) if i != A.BUN_SLOT][k])
        ob.rotation_euler = (0, 0, a + math.pi)
    bw = [A.bowls_state(t) for t in ts]
    for k, ob in enumerate(P['bowls']):
        bake(ob, 'location', [b[k][0] for b in bw])
        bake(ob, 'rotation_euler', [[math.radians(a) for a in b[k][1]] for b in bw])
    bake(P['rack'], 'rotation_euler', [[math.radians(-A.rack_wobble(t)), 0, 0] for t in ts])
    bake(P['sack'], 'scale', [[A.sack_squash(t)[0]] * 2 + [A.sack_squash(t)[1]] for t in ts])
    inc = [A.incense_length(t) for t in ts]
    bake(P['incense'], 'scale', [[1, 1, max(1e-3, L / 0.22)] for L in inc])
    base = np.array([*A.INCENSE, A.ANTAI + 0.034])
    bake(P['ember'], 'location', [base + [0, 0, L + 0.002] for L in inc])
    bake(P['ember'], 'scale', [[1.0 if L > 0.004 else 1e-4] * 3 for L in inc])
    for fp, ton, toff in P['prints']:
        sc = []
        for t in ts:
            u = A.clamp((t - ton) / 0.06) * (1 - A.clamp((t - toff) / 0.08))
            sc.append([u + 1e-4] * 3)
        bake(fp, 'scale', sc)
    na = [A.noren_angles(t) for t in ts]
    for k, ob in enumerate(P['noren']):
        bake(ob, 'rotation_euler', [[math.radians(a[k]), 0, 0] for a in na])
    pa = [A.passage_angles(t) for t in ts]
    for k, ob in enumerate(P['passage']):
        bake(ob, 'rotation_euler', [[0, math.radians(-a[k]), 0] for a in pa])
    print('props baked', round(time.time() - t0, 1))
    # --- camera
    cs = [C.cam(t) for t in ts]
    eul, prev = [], None
    for c in cs:
        e = cam_euler(c['pos'], c['aim'], c['up'], prev)
        prev = e
        eul.append(tuple(e))
    bake(cam, 'location', [c['pos'] for c in cs])
    bake(cam, 'rotation_euler', eul)
    bake(cam.data, 'lens', [c['lens'] for c in cs], index=-1)
    bake(cam.data.dof, 'focus_distance', [c['focus'] for c in cs], index=-1)
    bake(cam.data.dof, 'aperture_fstop', [c['fstop'] for c in cs], index=-1)
    print('camera baked', round(time.time() - t0, 1))
    # --- the world: solid / splats, the end's dissolve, sky, exposure
    ng = dissolve_group()
    solid = []
    for t in ts:
        if t < 3.6:
            v = 0.0
        elif t < 4.6:
            v = A.smooth((t - 3.6) / 1.0)
        elif t < 24.3:
            v = 1.0
        elif t < 24.9:
            v = 1 - A.smooth((t - 24.3) / 0.6)
        elif t < 38.95:
            v = 0.0
        elif t < 39.3:
            v = A.smooth((t - 38.95) / 0.35)
        else:
            v = 1.0
        solid.append(v)
    bake(ng.nodes['solid'].outputs[0], 'default_value', solid, index=-1)
    bake(ng.nodes['edgeR'].outputs[0], 'default_value', [end_edge_r(t) for t in ts], index=-1)
    bake(ng.nodes['groundR'].outputs[0], 'default_value', [end_ground_r(t) for t in ts], index=-1)
    sc = bpy.context.scene
    bg = sc.world.node_tree.nodes['Background']
    bake(bg.inputs['Color'], 'default_value', [sky(t) for t in ts])
    bake(bg.inputs['Strength'], 'default_value', [1.0 for t in ts], index=-1)
    bake(sc.view_settings, 'exposure', [exposure(t) for t in ts], index=-1)
    flood = bpy.data.objects['BT_Flood']
    bake(flood.data, 'energy', [flood_energy(t) for t in ts], index=-1)
    print('world baked', round(time.time() - t0, 1))


def end_edge_r(t):
    """The end: the shop dissolves from its edges inward (m from its middle)."""
    if t < 57.6:
        return 1000.0
    u = A.smooth((t - 57.6) / 2.2)
    return A.lerp(13.0, 4.2, u)


def end_ground_r(t):
    if t < 56.3:
        return 1000.0
    u = A.smooth((t - 56.3) / 1.5)
    return A.lerp(70.0, 9.5, u) if t < 57.8 else A.lerp(9.5, 0.0, A.smooth((t - 57.8) / 0.6))


SKY = lin('#d6dde0')
PAPER = lin('#efe6d6')


def sky(t):
    if t < 3.6:
        c = (0.0, 0.0, 0.0)
    elif t < 4.6:
        u = A.smooth((t - 3.6) / 1.0)
        c = tuple(s * u for s in SKY)
    elif t < 56.4:
        c = SKY
    else:
        u = A.smooth((t - 56.4) / 1.4)
        c = tuple(a + (b - a) * u for a, b in zip(SKY, PAPER))
    return (*c, 1.0)


def exposure(t):
    e = 0.0
    e += 0.9 * A.window(t, 55.45, 55.6, 0.25, 0.9)        # the 门帘 parts: light floods in
    return e


def flood_energy(t):
    return 2600.0 * A.ramp(t, 55.22, 55.55) * (1 - 0.6 * A.ramp(t, 56.2, 57.2))


# ================================================================== splats (4DGS look) and soft blobs

def splat_tree(material):
    name = 'BT_SplatGN_' + material.name
    ng = bpy.data.node_groups.get(name)
    if ng:
        return ng
    ng = bpy.data.node_groups.new(name, 'GeometryNodeTree')
    ng.interface.new_socket(name='Geometry', in_out='INPUT', socket_type='NodeSocketGeometry')
    ng.interface.new_socket(name='Geometry', in_out='OUTPUT', socket_type='NodeSocketGeometry')
    N, L = ng.nodes, ng.links
    gi, go = N.new('NodeGroupInput'), N.new('NodeGroupOutput')
    ico = N.new('GeometryNodeMeshIcoSphere')
    ico.inputs['Radius'].default_value = 1.0
    ico.inputs['Subdivisions'].default_value = 2
    smooth = N.new('GeometryNodeSetShadeSmooth')
    m2p = N.new('GeometryNodeMeshToPoints')
    L.new(gi.outputs['Geometry'], m2p.inputs['Mesh'])
    iop = N.new('GeometryNodeInstanceOnPoints')
    L.new(m2p.outputs['Points'], iop.inputs['Points'])
    for nm, sock in (('rot', 'Rotation'), ('scl', 'Scale')):
        a = N.new('GeometryNodeInputNamedAttribute')
        a.data_type = 'FLOAT_VECTOR'
        a.inputs['Name'].default_value = nm
        L.new(a.outputs['Attribute'], iop.inputs[sock])
    L.new(ico.outputs['Mesh'], smooth.inputs['Geometry'])
    sm = N.new('GeometryNodeSetMaterial')
    sm.inputs['Material'].default_value = material
    L.new(smooth.outputs['Geometry'], sm.inputs['Geometry'])
    L.new(sm.outputs['Geometry'], iop.inputs['Instance'])
    L.new(iop.outputs['Instances'], go.inputs['Geometry'])
    return ng


def splat_material(name, lit=True, cam_fade=(0.06, 0.35)):
    """Watercolour splat: its colour, soft at the rim (Layer Weight), faded near the lens; alpha from the point."""
    m = bpy.data.materials.new(name)
    try:
        m.use_nodes = True
    except Exception:
        pass
    nt = m.node_tree
    nt.nodes.clear()
    N, L = nt.nodes, nt.links
    out = N.new('ShaderNodeOutputMaterial')
    col = N.new('ShaderNodeAttribute')
    col.attribute_type = 'INSTANCER'
    col.attribute_name = 'col'
    al = N.new('ShaderNodeAttribute')
    al.attribute_type = 'INSTANCER'
    al.attribute_name = 'alpha'
    lw = N.new('ShaderNodeLayerWeight')
    lw.inputs['Blend'].default_value = 0.5
    soft = N.new('ShaderNodeMapRange')
    soft.interpolation_type = 'SMOOTHSTEP'
    soft.inputs['From Min'].default_value, soft.inputs['From Max'].default_value = 0.35, 0.92
    soft.inputs['To Min'].default_value, soft.inputs['To Max'].default_value = 1.0, 0.0
    L.new(lw.outputs['Facing'], soft.inputs['Value'])
    cd = N.new('ShaderNodeCameraData')
    near = N.new('ShaderNodeMapRange')
    near.inputs['From Min'].default_value, near.inputs['From Max'].default_value = cam_fade
    L.new(cd.outputs['View Distance'], near.inputs['Value'])
    m1 = N.new('ShaderNodeMath')
    m1.operation = 'MULTIPLY'
    L.new(al.outputs['Fac'], m1.inputs[0])
    L.new(soft.outputs['Result'], m1.inputs[1])
    m2 = N.new('ShaderNodeMath')
    m2.operation = 'MULTIPLY'
    L.new(m1.outputs[0], m2.inputs[0])
    L.new(near.outputs['Result'], m2.inputs[1])
    if lit:
        sh = N.new('ShaderNodeEmission')
        L.new(col.outputs['Color'], sh.inputs['Color'])
        str_ = N.new('ShaderNodeValue')
        str_.name = str_.label = 'glow'
        str_.outputs[0].default_value = 1.0
        L.new(str_.outputs[0], sh.inputs['Strength'])
    else:
        sh = N.new('ShaderNodeBsdfDiffuse')
        L.new(col.outputs['Color'], sh.inputs['Color'])
    tr = N.new('ShaderNodeBsdfTransparent')
    mx = N.new('ShaderNodeMixShader')
    L.new(m2.outputs[0], mx.inputs['Fac'])
    L.new(tr.outputs[0], mx.inputs[1])
    L.new(sh.outputs[0], mx.inputs[2])
    L.new(mx.outputs[0], out.inputs['Surface'])
    try:
        m.surface_render_method = 'DITHERED'
    except Exception:
        pass
    return m


def point_obj(name, n, material, parent=None):
    me = bpy.data.meshes.new(name)
    me.vertices.add(n)
    for nm, typ in (('col', 'FLOAT_COLOR'), ('alpha', 'FLOAT'), ('rot', 'FLOAT_VECTOR'), ('scl', 'FLOAT_VECTOR')):
        me.attributes.new(nm, typ, 'POINT')
    ob = bpy.data.objects.new(name, me)
    link(ob)
    if parent is not None:
        ob.parent = parent
    me.materials.append(material)
    md = ob.modifiers.new('Splat', 'NODES')
    md.node_group = splat_tree(material)
    ob.visible_shadow = False
    return ob


def write_points(ob, pos, col, alpha, rot, scl):
    me = ob.data
    n = len(me.vertices)
    m = len(pos)
    P = np.zeros((n, 3), np.float32)
    Cc = np.ones((n, 4), np.float32)
    Al = np.zeros(n, np.float32)
    Ro = np.zeros((n, 3), np.float32)
    Sc = np.zeros((n, 3), np.float32)
    P[:m], Cc[:m, :3], Al[:m], Ro[:m], Sc[:m] = pos, col, alpha, rot, scl
    Sc[Al < 0.003] = 0.0
    me.vertices.foreach_set('co', P.ravel())
    me.attributes['col'].data.foreach_set('color', Cc.ravel())
    me.attributes['alpha'].data.foreach_set('value', Al)
    me.attributes['rot'].data.foreach_set('vector', Ro.ravel())
    me.attributes['scl'].data.foreach_set('vector', Sc.ravel())
    me.update()


def sample_surface(objs, n_total, rng, depsgraph, sun_dir, world=True):
    """Area-weighted points on the objects' evaluated triangles: position, colour (lit/shade by the sun), normal."""
    tris, cols, objs_used = [], [], []
    for ob in objs:
        ev = ob.evaluated_get(depsgraph)
        me = ev.to_mesh()
        me.calc_loop_triangles()
        nt = len(me.loop_triangles)
        if nt == 0:
            ev.to_mesh_clear()
            continue
        v = np.empty(len(me.vertices) * 3)
        me.vertices.foreach_get('co', v)
        v = v.reshape(-1, 3)
        Mw = np.array(ob.matrix_world if world else Matrix.Identity(4))
        v = v @ Mw[:3, :3].T + Mw[:3, 3]
        idx = np.empty(nt * 3, np.int32)
        me.loop_triangles.foreach_get('vertices', idx)
        mi = np.empty(nt, np.int32)
        me.loop_triangles.foreach_get('material_index', mi)
        tri = v[idx.reshape(-1, 3)]
        mats = [m for m in ob.data.materials] if ob.data else []
        lit = np.array([splat_col(m)[0] for m in mats] or [(0.8, 0.8, 0.8)])
        sh = np.array([splat_col(m)[1] for m in mats] or [(0.5, 0.5, 0.5)])
        mi = np.clip(mi, 0, len(lit) - 1)
        keep = np.array([not (m and m.name == 'BT_outline') for m in mats] or [True])[mi]
        tris.append(tri[keep])
        cols.append(np.stack([lit[mi], sh[mi]], 1)[keep])
        ev.to_mesh_clear()
    T = np.concatenate(tris)
    Cl = np.concatenate(cols)
    e1, e2 = T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]
    cr = np.cross(e1, e2)
    area = 0.5 * np.linalg.norm(cr, axis=1)
    nrm = cr / np.maximum(2 * area, 1e-12)[:, None]
    p = area / area.sum()
    pick = rng.choice(len(T), size=n_total, p=p)
    u, v = rng.random(n_total), rng.random(n_total)
    flip = u + v > 1
    u[flip], v[flip] = 1 - u[flip], 1 - v[flip]
    pos = T[pick, 0] + e1[pick] * u[:, None] + e2[pick] * v[:, None]
    nn = nrm[pick]
    lam = np.clip(np.abs(nn @ (-np.asarray(sun_dir))), 0, 1)
    lam = np.where(nn[:, 2] > 0.6, 0.85, lam)                 # floors and tops read as lit
    k = np.clip((lam - 0.25) / 0.4, 0, 1)[:, None]
    col = Cl[pick, 1] * (1 - k) + Cl[pick, 0] * k
    col = col * rng.uniform(0.9, 1.08, (n_total, 1)) * rng.uniform(0.96, 1.04, (n_total, 3))
    return pos, np.clip(col, 0, 1), nn


def splat_col(m):
    if m is None:
        return (0.8, 0.8, 0.8), (0.5, 0.5, 0.5)
    key = m.name[2:] if m.name.startswith('M_') else m.name[3:] if m.name.startswith('BT_') else m.name
    if key in PAL:
        return lin(PAL[key]['lit']), lin(PAL[key]['shade'])
    if key in COLS:
        return lin(COLS[key]), shade_of(COLS[key], 0.72)
    return tuple(m.diffuse_color[:3]), tuple(0.7 * c for c in m.diffuse_color[:3])


def euler_from_mats(M):
    """Blender Euler XYZ (R = Rz Ry Rx) of rotation matrices (n x 3 x 3)."""
    b = -np.arcsin(np.clip(M[:, 2, 0], -1, 1))
    a = np.arctan2(M[:, 2, 1], M[:, 2, 2])
    c = np.arctan2(M[:, 1, 0], M[:, 0, 0])
    return np.stack([a, b, c], 1)


def frame_on(nn, spin):
    """Rotation matrices taking +Z onto each normal, spun by `spin` about it."""
    n = nn / np.maximum(np.linalg.norm(nn, axis=1), 1e-9)[:, None]
    ref = np.where(np.abs(n[:, 2:3]) < 0.9, np.array([[0, 0, 1.0]]), np.array([[1.0, 0, 0]]))
    x = np.cross(ref, n)
    x /= np.maximum(np.linalg.norm(x, axis=1), 1e-9)[:, None]
    y = np.cross(n, x)
    cs, sn = np.cos(spin)[:, None], np.sin(spin)[:, None]
    x2, y2 = x * cs + y * sn, -x * sn + y * cs
    return np.stack([x2, y2, n], 2)          # columns


def normal_euler(nn, rng):
    spin = rng.uniform(0, 2 * np.pi, len(nn))
    return euler_from_mats(frame_on(nn, spin)), spin


class Splats:
    """All the splat clouds and the soft blobs, rewritten every frame."""

    def __init__(self):
        os.makedirs(CACHE, exist_ok=True)
        self.mat_world = bpy.data.materials.get('BT_splat') or splat_material('BT_splat', cam_fade=(0.15, 0.8))
        self.mat_blob = bpy.data.materials.get('BT_blob') or splat_material('BT_blob', lit=False, cam_fade=(0.25, 1.0))
        self.ob = bpy.data.objects.get('BT_Splats')
        self.chef_ob = bpy.data.objects.get('BT_SplatsChef')
        self.blob_ob = bpy.data.objects.get('BT_Blobs')
        self.child = [o for o in bpy.data.objects if o.name.startswith('BT_SplatsOn_')]
        self.data = None

    def build(self, J, P, n_world=120000):
        rng = np.random.default_rng(5)
        dg = bpy.context.evaluated_depsgraph_get()
        sun_dir = np.array(SUN_DIR)
        moving = set(P['bowls']) | {P['lid']}
        skip = {'BT_Ground'}
        static = [o for o in bpy.data.objects if o.type == 'MESH' and o.name not in skip
                  and not o.name.startswith(('CH_', 'BUN_', 'BT_Splat', 'BT_Blob', 'BT_PlainBun', 'BT_Print',
                                             'BT_Ember'))
                  and o not in moving]
        static += [o for o in bpy.data.objects if o.name.startswith('BT_PlainBun') and o.type == 'MESH']
        bpy.context.scene.frame_set(int(25 * FPS))      # the frozen moment: props where the freeze holds them
        dg = bpy.context.evaluated_depsgraph_get()
        pos, col, nn = sample_surface(static, n_world, rng, dg, sun_dir)
        rot, spin = normal_euler(nn, rng)
        r = rng.uniform(0.026, 0.046, n_world)
        an = rng.uniform(0.7, 1.35, n_world)
        scl = np.stack([r * an, r / an, r * 0.28], 1)
        # the opening: every point flies in from somewhere in the dark
        off = rng.normal(size=(n_world, 3))
        off /= np.linalg.norm(off, axis=1)[:, None]
        off *= rng.uniform(0.8, 4.0, n_world)[:, None]
        # points nearer the street door arrive first (the push reveals the shop as it goes)
        d_door = np.linalg.norm(pos[:, :2] - np.array([7.8, 4.0]), axis=1)
        arrive = np.clip(0.6 + 0.22 * d_door + rng.uniform(-0.5, 0.5, n_world), 0.5, 3.4)
        delay = rng.uniform(0, 1, n_world)
        # the end: release in order of distance from the shop's middle
        dist_c = np.linalg.norm(pos[:, :2] - np.array(SHOP_C), axis=1) + rng.uniform(-1.2, 1.2, n_world)
        self.data = dict(pos=pos, col=col, rot=rot, scl=scl, off=off, arrive=arrive, delay=delay, dist_c=dist_c)
        np.savez(os.path.join(CACHE, 'splats_world.npz'), **self.data)
        self.ob = point_obj('BT_Splats', n_world, self.mat_world)
        # --- the chef: one cloud in the opening pose, one at the freeze
        chef_parts = [o for o in bpy.data.objects if o.name.startswith('CH_') and o.type == 'MESH'
                      and o.name not in ('CH_Rag',) and 'Blade' not in o.name and 'Handle' not in o.name]
        clouds = {}
        for tag, t in (('open', 2.0), ('freeze', 30.0)):
            bpy.context.scene.frame_set(int(t * FPS))
            dg = bpy.context.evaluated_depsgraph_get()
            p_, c_, n_ = sample_surface(chef_parts, 3500, rng, dg, sun_dir)
            ro_, _ = normal_euler(n_, rng)
            rr = rng.uniform(0.022, 0.034, len(p_))
            clouds[tag] = dict(pos=p_, col=c_, rot=ro_, scl=np.stack([rr * 1.1, rr / 1.1, rr * 0.35], 1),
                               delay=rng.uniform(0, 1, len(p_)), off=rng.normal(size=(len(p_), 3)) * 1.5)
        self.chef = clouds
        np.savez(os.path.join(CACHE, 'splats_chef.npz'), **{k + '_' + kk: vv for k, d in clouds.items()
                                                             for kk, vv in d.items()})
        self.chef_ob = point_obj('BT_SplatsChef', 3500, self.mat_world)
        # --- the moving props carry their own clouds (sampled in their own space)
        self.child = []
        for ob in list(P['bowls']) + [P['lid']]:
            dg = bpy.context.evaluated_depsgraph_get()
            nloc = 260 if ob in P['bowls'] else 520
            p_, c_, n_ = sample_surface([ob], nloc, rng, dg, sun_dir, world=False)
            ro_, _ = normal_euler(n_, rng)
            rr = rng.uniform(0.016, 0.026, nloc)
            ch = point_obj('BT_SplatsOn_' + ob.name, nloc, self.mat_world, parent=ob)
            write_points(ch, p_, c_, np.ones(nloc), ro_, np.stack([rr, rr, rr * 0.35], 1))
            ch['delay'] = 0.0
            np.save(os.path.join(CACHE, ch.name + '.npy'), rng.uniform(0, 1, nloc))
            self.child.append(ch)
        n_blob = A.N_FLOUR + A.N_FOAM + A.N_STEAM + A.N_PUFF
        self.blob_ob = point_obj('BT_Blobs', n_blob, self.mat_blob)
        self.blob_ob.visible_shadow = False

    def load(self):
        d = np.load(os.path.join(CACHE, 'splats_world.npz'))
        self.data = {k: d[k] for k in d.files}
        c = np.load(os.path.join(CACHE, 'splats_chef.npz'))
        self.chef = {}
        for k in c.files:
            tag, kk = k.split('_', 1)
            self.chef.setdefault(tag, {})[kk] = c[k]

    # ---------------------------------------------------------- per frame
    def update(self, t):
        cam = C.cam(t)
        cpos = cam['pos']
        cvel = C.cam_vel(t)
        self._world(t, cpos, cvel)
        self._chef(t, cpos, cvel)
        self._children(t)
        self._blobs(t, cpos, cvel)

    def _vis(self, t):
        """How much of the splat world shows (0..1) and which phase."""
        if t < 4.6:
            return 'open'
        if 24.3 <= t <= 39.3:
            return 'freeze'
        if t >= 56.3:
            return 'end'
        return None

    def _push(self, pos, scl, rot, cpos, cvel, radius=0.7):
        d = pos - cpos
        dist = np.linalg.norm(d, axis=1)
        near = dist < radius
        if not near.any():
            return pos, scl, rot
        sp = np.linalg.norm(cvel)
        k = np.clip(1 - dist[near] / radius, 0, 1) ** 1.5
        dn = d[near] / np.maximum(dist[near], 1e-6)[:, None]
        if sp > 1e-6:
            vdir = cvel / sp
            dn = dn - (dn @ vdir)[:, None] * vdir[None, :]       # aside, not ahead
            dn /= np.maximum(np.linalg.norm(dn, axis=1), 1e-6)[:, None]
        pos = pos.copy()
        pos[near] += dn * (0.45 * radius * k)[:, None]
        if sp > 0.3:
            st = 1 + np.clip(sp / 2.0, 0, 3.0) * 1.7 * k
            scl = scl.copy()
            rot = rot.copy()
            # stretched along the camera's way: point the splat's z along the velocity
            rot[near] = euler_from_mats(frame_on(np.tile(vdir, (int(near.sum()), 1)),
                                                 np.zeros(int(near.sum()))))
            base = scl[near].mean(1)
            scl[near] = np.stack([base / np.sqrt(st), base / np.sqrt(st), base * st * 1.6], 1)
        return pos, scl, rot

    def _world(self, t, cpos, cvel):
        ob, d = self.ob, self.data
        ph = self._vis(t)
        if ph is None:
            ob.hide_render = True
            return
        ob.hide_render = False
        pos, scl, rot = d['pos'], d['scl'], d['rot']
        n = len(pos)
        alpha = np.ones(n)
        if ph == 'open':
            # fly in (arrive), then give way to the solid shop (3.6-4.6)
            u = np.clip((t - (d['arrive'] - 1.3)) / 1.3, 0, 1)
            u = u * u * (3 - 2 * u)
            pos = pos + d['off'] * (1 - u)[:, None]
            alpha = np.clip((t - (d['arrive'] - 1.3)) / 0.6, 0, 1)
            g = np.clip((t - 3.6 - 0.8 * d['delay']) / 0.25, 0, 1)
            alpha = alpha * (1 - g)
            self.mat_world.node_tree.nodes['glow'].outputs[0].default_value = 1.6 - 0.6 * A.ramp(t, 2.5, 4.0)
        elif ph == 'freeze':
            a_in = np.clip((t - 24.3 - 0.5 * d['delay']) / 0.12, 0, 1)
            a_out = 1 - np.clip((t - 38.95 - 0.3 * d['delay']) / 0.08, 0, 1)
            alpha = a_in * a_out
            self.mat_world.node_tree.nodes['glow'].outputs[0].default_value = 1.0
        else:
            # the end: released from the edges inward; rising like steam, fading
            R_ = end_edge_r(t)
            if R_ > 999:
                ob.hide_render = True
                return
            rel = np.clip((d['dist_c'] - R_) / 1.5, 0, None)          # how long ago it was released (m of R)
            on = rel > 0
            age = rel / 3.0                                            # ~s
            pos = pos.copy()
            pos[on, 2] += 2.2 * age[on] ** 1.3
            pos[on, 0] += 0.4 * np.sin(3 * age[on] + d['delay'][on] * 6)
            alpha = np.where(on, np.clip(1 - age / 1.6, 0, 1), 0.0)
            self.mat_world.node_tree.nodes['glow'].outputs[0].default_value = 1.15
        pos, scl, rot = self._push(pos, scl, rot, cpos, cvel)
        write_points(ob, pos, d['col'], alpha, rot, scl)

    def _chef(self, t, cpos, cvel):
        ob = self.chef_ob
        if t < 4.6:
            c = self.chef['open']
            u = np.clip((t - 1.0 - 1.5 * c['delay']) / 1.0, 0, 1)
            pos = c['pos'] + c['off'] * (1 - u * u * (3 - 2 * u))[:, None]
            alpha = np.clip((t - 1.0 - 1.5 * c['delay']) / 0.5, 0, 1) * (1 - np.clip((t - 3.6 - 0.8 * c['delay'])
                                                                                       / 0.25, 0, 1))
        elif 24.3 <= t <= 39.3:
            c = self.chef['freeze']
            pos = c['pos']
            alpha = np.clip((t - 24.3 - 0.5 * c['delay']) / 0.12, 0, 1) * \
                (1 - np.clip((t - 38.95 - 0.3 * c['delay']) / 0.08, 0, 1))
        else:
            ob.hide_render = True
            return
        ob.hide_render = False
        pos, scl, rot = self._push(pos, c['scl'], c['rot'], cpos, cvel, radius=0.45)
        write_points(ob, pos, c['col'], alpha, rot, scl)

    def _children(self, t):
        for ch in self.child:
            if 24.3 <= t <= 39.3:
                ch.hide_render = False
                dl = np.load(os.path.join(CACHE, ch.name + '.npy'))
                a = np.clip((t - 24.3 - 0.5 * dl) / 0.12, 0, 1) * (1 - np.clip((t - 38.95 - 0.3 * dl) / 0.08, 0, 1))
                ch.data.attributes['alpha'].data.foreach_set('value', a.astype(np.float32))
                ch.data.update()
            else:
                ch.hide_render = True

    def _blobs(self, t, cpos, cvel):
        parts = [A.flour(t), A.foam(t), A.steam(t), A.pot_puffs(t)]
        pos = np.concatenate([b.pos for b in parts])
        scl = np.concatenate([b.scl for b in parts])
        al = np.concatenate([b.alpha for b in parts])
        col = np.concatenate([b.col for b in parts])
        ob = self.blob_ob
        if al.max() <= 0.003:
            ob.hide_render = True
            return
        ob.hide_render = False
        rot = np.zeros_like(pos)
        pos, scl, rot = self._push(pos, scl, rot, cpos, cvel, radius=0.6)
        write_points(ob, pos, col, al, rot, scl)


# ================================================================== scene, lights, camera

SUN_DIR = None


def setup_scene(res=(1920, 1080), samples=16):
    global SUN_DIR
    sc = bpy.context.scene
    sc.render.engine = 'BLENDER_EEVEE'
    sc.render.fps = FPS
    sc.frame_start, sc.frame_end = 0, TL.NFRAMES - 1
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.render.resolution_percentage = 100
    sc.render.film_transparent = False
    sc.eevee.taa_render_samples = samples
    for attr, v in (('use_shadows', True), ('shadow_ray_count', 2), ('shadow_step_count', 6),
                    ('use_gtao', True), ('gtao_distance', 0.6)):
        try:
            setattr(sc.eevee, attr, v)
        except Exception:
            pass
    sc.render.use_motion_blur = True
    sc.render.motion_blur_shutter = 0.5
    try:
        sc.eevee.motion_blur_steps = 1
    except Exception:
        pass
    sc.view_settings.view_transform = 'Standard'
    sc.view_settings.look = 'None'
    sc.render.image_settings.file_format = 'PNG'
    sc.render.image_settings.color_mode = 'RGB'
    w = bpy.data.worlds.new('BT_World')
    sc.world = w
    try:
        w.use_nodes = True
    except Exception:
        pass
    nt = w.node_tree
    bg = nt.nodes.get('Background')
    if bg is None:
        nt.nodes.clear()
        bg = nt.nodes.new('ShaderNodeBackground')
        bg.name = 'Background'
        wo = nt.nodes.new('ShaderNodeOutputWorld')
        nt.links.new(bg.outputs[0], wo.inputs['Surface'])
    bg.inputs['Color'].default_value = (*SKY, 1)
    bg.inputs['Strength'].default_value = 1.0
    # the sun: morning, from the street side and the left, warm
    sd = bpy.data.lights.new('BT_Sun', 'SUN')
    sd.energy = 3.2
    sd.angle = math.radians(2.5)
    sd.color = (1.0, 0.9, 0.76)
    sun = bpy.data.objects.new('BT_Sun', sd)
    sc.collection.objects.link(sun)
    d = Vector((-0.50, 0.66, -0.58)).normalized()      # from the street side and the right: the range is lit
    SUN_DIR = tuple(d)
    sun.rotation_euler = d.to_track_quat('-Z', 'Y').to_euler()
    # the street's light, for when the 门帘 parts
    fd = bpy.data.lights.new('BT_Flood', 'SPOT')
    fd.energy = 0.0
    fd.spot_size = math.radians(70)
    fd.spot_blend = 0.6
    fd.color = (1.0, 0.86, 0.62)
    try:
        fd.shadow_soft_size = 0.6
    except Exception:
        pass
    fl = bpy.data.objects.new('BT_Flood', fd)
    sc.collection.objects.link(fl)
    fl.location = (7.85, 2.9, 2.6)
    fl.rotation_euler = (Vector((7.8, 6.0, 1.2)) - fl.location).to_track_quat('-Z', 'Y').to_euler()
    # camera
    cd = bpy.data.cameras.new('BT_Cam')
    cd.sensor_width = 36
    cd.clip_start = 0.02
    cd.clip_end = 200
    cd.dof.use_dof = True
    cam = bpy.data.objects.new('BT_Cam', cd)
    sc.collection.objects.link(cam)
    sc.camera = cam
    return cam


def build():
    global COL_MAIN
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cam = setup_scene()
    load_shop()
    COL_MAIN = bpy.data.collections.new('Previz')
    bpy.context.scene.collection.children.link(COL_MAIN)
    P = build_set()
    J = build_chef()
    bake_all(J, P, cam)
    S = Splats()
    S.build(J, P)
    bpy.context.scene.frame_set(0)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND, compress=True)
    print('saved', BLEND)


# ================================================================== check, render, anchors

def static_bvh():
    from mathutils.bvhtree import BVHTree
    dg = bpy.context.evaluated_depsgraph_get()
    verts, polys = [], []
    names = []
    for ob in bpy.data.objects:
        if ob.type != 'MESH' or ob.name.startswith(('CH_', 'BUN_', 'BT_Splat', 'BT_Blob', 'BT_Ground', 'BT_Print',
                                                    'BT_PlainBun', 'BT_Ember', 'BT_Bowl', 'BT_PotLid',
                                                    'BT_SteamerLid', 'BT_Incense')):
            continue
        if 'Floor' in ob.name or 'Plinth' in ob.name or 'Path' in ob.name or '_strip' in ob.name:
            continue
        ev = ob.evaluated_get(dg)
        me = ev.to_mesh()
        Mw = ob.matrix_world
        base = len(verts)
        verts.extend([Mw @ v.co for v in me.vertices])
        for p in me.polygons:
            polys.append([base + i for i in p.vertices])
            names.append(ob.name)
        ev.to_mesh_clear()
    return BVHTree.FromPolygons(verts, polys), names


def check():
    bvh, names = static_bvh()
    report = []

    def near(p):
        hit = bvh.find_nearest(Vector(p))
        return (hit[3], names[hit[2]]) if hit[0] is not None else (9.0, '')

    last = {}
    for f in range(TL.NFRAMES):
        t = f / FPS
        c = C.cam(t)
        d, nm = near(c['pos'])
        if d < 0.09:
            report.append((t, 'camera', round(d, 3), nm))
        pose = A.chef_pose(t)
        if not (23.6 < t < 43.3):
            for hz in (0.55, 0.95, 1.35):
                p = (pose['x'], pose['y'], A.F + hz)
                d, nm = near(p)
                if d < 0.15:
                    report.append((t, 'chef@%.2f' % hz, round(d, 3), nm))
        b = A.bun_state(t)
        if b['visible']:
            p = b['pos'] + np.array([0, 0, 0.05])
            d, nm = near(p)
            if d < 0.035:
                report.append((t, 'bun', round(d, 3), nm))
    # fold runs of frames into spans
    spans = []
    for t, who, d, nm in report:
        key = (who, nm)
        if spans and spans[-1][2] == key and t - spans[-1][1] < 0.1:
            spans[-1][1] = t
            spans[-1][3] = min(spans[-1][3], d)
        else:
            spans.append([t, t, key, d])
    for t0, t1, (who, nm), d in spans:
        print('CLIP %6.2f-%6.2f  %-10s %-22s min %.3f' % (t0, t1, who, nm, d))
    print('spans', len(spans))


def render(frames=None, every=1, res=None, times=None, samples=None, outdir=None):
    sc = bpy.context.scene
    if res:
        sc.render.resolution_x, sc.render.resolution_y = res
    S = Splats()
    S.load()
    if times:
        todo = [(round(t * FPS), t) for t in times]
        outdir = outdir or os.path.join(HERE, 'stills')
    else:
        a, b = frames or (0, TL.NFRAMES - 1)
        todo = [(f, f / FPS) for f in range(a, b + 1, every)]
        outdir = outdir or os.path.join(HERE, 'frames')
    os.makedirs(outdir, exist_ok=True)
    t_start = time.time()
    for i, (f, t) in enumerate(todo):
        sc.frame_set(f)
        S.update(f / FPS)
        dense = (t < 4.7) or (24.2 < t < 39.4) or (t > 56.2) or (20.3 < t < 33.0) or (44.2 < t < 53)
        sc.eevee.taa_render_samples = samples or (32 if dense else 16)
        name = ('t%05.2f' % t).replace('.', '_') + '.png' if times else 'f%04d.png' % f
        path = os.path.join(outdir, name)
        if not times and os.path.exists(path) and os.path.getsize(path) > 0:
            continue                                   # resume: keep frames already rendered
        sc.render.filepath = path
        bpy.ops.render.render(write_still=True)
        if i % 10 == 0 or times:
            el = time.time() - t_start
            print('RENDERED %s (%d/%d) %.1fs, eta %.0fs' % (name, i + 1, len(todo), el,
                                                            el / (i + 1) * (len(todo) - i - 1)), flush=True)


def anchors():
    sc = bpy.context.scene
    cam = sc.camera
    out = []
    for f in range(TL.NFRAMES):
        t = f / FPS
        sc.frame_set(f)
        pose = A.chef_pose(t)
        b = A.bun_state(t)
        pts = {
            'chef_over': R.chef_point(pose, 'over'),
            'chef_face': R.chef_point(pose, 'face'),
            'chef_head': R.chef_point(pose, 'headtop'),
            'chef_hip': np.array([pose['x'], pose['y'], pose['z'] + 0.7]),
            'bun': b['pos'] + np.array([0, 0, 0.06]),
            'bun_top': b['pos'] + np.array([0, 0, 0.16]),
            'steamer': np.array([A.STEAMER[0], A.STEAMER[1], A.STEAMER_TOP + 0.1]),
            'pot': np.array([A.POT[0], A.POT[1], A.POT_TOP + 0.1]),
            't1': np.array([A.TABLES[1][0] - 0.2, A.TABLES[1][1] - 0.1, A.TOP + 0.01]),
            't3': np.array([A.LAND[3][0], A.LAND[3][1], A.TOP + 0.02]),
            't4': np.array([A.LAND[4][0], A.LAND[4][1], A.TOP + 0.02]),
            'door': np.array([7.85, 5.05, 1.9]),
        }
        rec = {'f': f, 't': round(t, 4), 'bun_visible': bool(b['visible'])}
        for k, p in pts.items():
            v = world_to_camera_view(sc, cam, Vector(p))
            rec[k] = [round(v.x, 4), round(1 - v.y, 4), round(v.z, 3)]
        out.append(rec)
    with open(os.path.join(HERE, 'anchors.json'), 'w', encoding='utf-8') as fh:
        json.dump(out, fh)
    print('anchors', len(out))


def main():
    argv = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
    cmd = argv[0] if argv else 'build'

    def opt(name, conv=str, default=None):
        if name in argv:
            return conv(argv[argv.index(name) + 1])
        return default
    if cmd == 'build':
        build()
    elif cmd == 'check':
        check()
    elif cmd == 'render':
        fr = opt('--frames', lambda s: tuple(int(x) for x in s.split('-')))
        res = opt('--res', lambda s: tuple(int(x) for x in s.lower().split('x')))
        times = opt('--times', lambda s: [float(x) for x in s.split(',')])
        render(fr, opt('--every', int, 1), res, times, opt('--samples', int), opt('--out'))
    elif cmd == 'anchors':
        anchors()


if __name__ == '__main__':
    main()
