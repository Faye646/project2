"""《包子时间》可选视角版 (real Gaussian splats): turn the previz scene into 3D Gaussians for the web player.

  blender -b BaoTime90b.blend -P b9_gs_export.py

Every mesh becomes Gaussians sampled on its surface (area-weighted, one flat disc per sample, lying on the surface).
The shop does not move: its Gaussians are in world space and carry their own colour, with the sun's shadows baked in.
Whatever moves (people's parts, bowls, tray, the bun, the 门帘) keeps its Gaussians in its own space and gets one
matrix a frame; its toon light is worked out in the player. Flour, steam and soup are already soft balls: they are
written frame by frame as Gaussians. Writes gs/scene.npz and gs/meta.json; b9_gs_pack.py makes the player's data.
"""
import json
import math
import os
import sys
import time

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [HERE, os.path.join(HERE, '..', 'BaoTimePreviz')]
import bpy                      # noqa: E402
from mathutils import Vector    # noqa: E402
from mathutils.bvhtree import BVHTree   # noqa: E402
import bt_blender as B          # noqa: E402
import bt_rig as R              # noqa: E402
import b9_anim as A             # noqa: E402
import b9_camera as C           # noqa: E402
import b9_timeline as TL        # noqa: E402

OUT = os.path.join(HERE, 'gs')
FPS = TL.FPS
NF = round(TL.TITLE * FPS) + 1                # the end card is drawn by the player
VIEWS = ('film', 'bun', 'chef', 'free')
SKIP = ('BT_Splats', 'BT_Blobs', 'BT_BlobSoup')
FINE = ('CH_', 'GU_', 'BUN_', 'BT_Hero')      # people and the bun: small Gaussians, faces must read
FZ = (55.65, 56.35, 73.0, 73.35)
DH, DI = .029, .041                           # spacing of the shop's Gaussians: the hall, the rest inside


def mixcols(m):
    """(lit, shade) linear colours of a toon material as the render uses them, or the splat palette's."""
    try:
        n = next(n for n in m.node_tree.nodes if n.bl_idname == 'ShaderNodeMix' and n.data_type == 'RGBA')
        a, b = B.sock(n, 'A', 'Color'), B.sock(n, 'B', 'Color')
        return np.array(b.default_value[:3]), np.array(a.default_value[:3])
    except Exception:
        lit, sh = B.splat_col(m)
        return np.array(lit), np.array(sh)


def tris_of(ob, dg, world):
    ev = ob.evaluated_get(dg)
    me = ev.to_mesh()
    me.calc_loop_triangles()
    nt = len(me.loop_triangles)
    if nt == 0:
        ev.to_mesh_clear()
        return None
    v = np.empty(len(me.vertices) * 3)
    me.vertices.foreach_get('co', v)
    v = v.reshape(-1, 3)
    if world:
        Mw = np.array(ob.matrix_world)
        v = v @ Mw[:3, :3].T + Mw[:3, 3]
    idx = np.empty(nt * 3, np.int32)
    me.loop_triangles.foreach_get('vertices', idx)
    mi = np.empty(nt, np.int32)
    me.loop_triangles.foreach_get('material_index', mi)
    ev.to_mesh_clear()
    return v[idx.reshape(-1, 3)], mi


def frame_of(nn, rng):
    """Rotation matrices whose z is the normal, spun at random about it."""
    a = np.where(np.abs(nn[:, 2:3]) < .9, np.array([[0, 0, 1.]]), np.array([[1., 0, 0]]))
    t1 = np.cross(a, nn)
    t1 /= np.linalg.norm(t1, axis=1, keepdims=True)
    t2 = np.cross(nn, t1)
    ph = rng.uniform(0, 2 * np.pi, (len(nn), 1))
    u, w = t1 * np.cos(ph) + t2 * np.sin(ph), -t1 * np.sin(ph) + t2 * np.cos(ph)
    return np.stack([u, w, nn], 2)              # columns


def quat_of(Rm):
    """(w, x, y, z) of rotation matrices (n x 3 x 3)."""
    from mathutils import Matrix
    q = np.array([tuple(Matrix(r.tolist()).to_quaternion()) for r in Rm])
    return q / np.linalg.norm(q, axis=1, keepdims=True)


def sample(T, mi, mats, density, rng, nmin=90):
    """Gaussians on triangles T (n x 3 x 3), material by mi; density per m² (an array per triangle, or one number)."""
    e1, e2 = T[:, 1] - T[:, 0], T[:, 2] - T[:, 0]
    cr = np.cross(e1, e2)
    area = .5 * np.linalg.norm(cr, axis=1)
    ok = area > 1e-10
    dens = (np.asarray(density, float) if np.ndim(density) else np.full(len(area), float(density)))[ok]
    T, mi, e1, e2, cr, area = T[ok], mi[ok], e1[ok], e2[ok], cr[ok], area[ok]
    nrm = cr / (2 * area[:, None])
    out = []
    for g in np.unique(mi):                     # each material at least nmin: eyes and cheeks are tiny
        s = mi == g
        if mats[g] is not None and mats[g].name == 'BT_outline':
            continue
        want = area[s] * dens[s]
        n = int(max(nmin, round(want.sum())))
        boost = n / max(want.sum(), 1e-9)
        p = want / want.sum()
        pick = rng.choice(np.flatnonzero(s), n, p=p)
        u, v = rng.random(n), rng.random(n)
        fl = u + v > 1
        u[fl], v[fl] = 1 - u[fl], 1 - v[fl]
        pos = T[pick, 0] + e1[pick] * u[:, None] + e2[pick] * v[:, None]
        sp = 1 / np.sqrt(dens[pick] * boost)    # spacing between neighbours
        out.append((pos, nrm[pick], np.full(n, g), sp))
    if not out:
        return None
    return [np.concatenate(k) for k in zip(*out)]


def cull_hidden(G, obs, dyn, M, dg):
    """Drop what is inside another part fixed to it (skin under the hair, shirt under the apron): in a mesh it is hidden,
    but as splats it would speckle through."""
    names = [obs[i].name for i in dyn]
    fr = np.arange(0, M.shape[0], 12)
    groups = {}
    for j, nm in enumerate(names):
        for pre in FINE:
            if nm.startswith(pre):
                groups.setdefault(pre, []).append(j)
    drop = np.zeros(len(G['pos']), bool)
    for pre, js in groups.items():
        W = {j: M[:, dyn[j]].astype(np.float64) for j in js}
        bvh = {}
        for j in js:
            r = tris_of(obs[dyn[j]], dg, world=False)
            if r is not None:
                T = r[0]
                bvh[j] = BVHTree.FromPolygons([tuple(v) for v in T.reshape(-1, 3)], [(3 * k, 3 * k + 1, 3 * k + 2) for k in range(len(T))])
        for i in js:
            sel = np.flatnonzero(G['obj'] == js.index(i) * 0 + dyn.index(dyn[i]) + 1)
            if not len(sel):
                continue
            for j in js:
                if j == i or j not in bvh:
                    continue
                Ri = np.linalg.inv(W[j][fr]) @ W[i][fr]          # i in j's space, over the film
                if np.abs(Ri - Ri[:1]).max() > 1e-4 or abs(np.linalg.det(W[j][0][:3, :3])) < 1e-9:
                    continue                                    # not fixed to each other
                A = Ri[0]
                P = G['pos'][sel] @ A[:3, :3].T + A[:3, 3]
                for k, p in zip(sel, P):
                    if drop[k]:
                        continue
                    loc, n, _, dist = bvh[j].find_nearest(Vector(p), .05)
                    if loc is not None and (Vector(p) - loc).dot(n) < -.0004:
                        drop[k] = True
    print('hidden inside other parts', int(drop.sum()), flush=True)
    return {k: v[~drop] for k, v in G.items()}


def main():
    t0 = time.time()
    os.makedirs(OUT, exist_ok=True)
    sc = bpy.context.scene
    rng = np.random.default_rng(11)
    sc.frame_set(0)
    obs = [o for o in sc.objects if o.type == 'MESH' and not o.hide_render and not o.name.startswith(SKIP)]
    sun = next(o for o in sc.objects if o.type == 'LIGHT' and o.data.type == 'SUN')
    sun_dir = np.array(sun.matrix_world.to_3x3() @ Vector((0, 0, -1)))
    print('view transform', sc.view_settings.view_transform, sc.view_settings.look, 'exposure', sc.view_settings.exposure,
          'gamma', sc.view_settings.gamma, flush=True)
    wc = sc.world.node_tree.nodes.get('Background') if sc.world and sc.world.use_nodes else None
    sky = list(wc.inputs[0].default_value[:3]) if wc else [.7, .75, .78]

    # --- who moves: matrices over the film
    M = np.zeros((NF, len(obs), 4, 4), np.float32)
    allmats = []
    for o in obs:
        for s in o.material_slots:
            if s.material and s.material not in allmats:
                allmats.append(s.material)
    mcol = np.zeros((NF, len(allmats), 2, 3), np.float32)
    for f in range(NF):
        sc.frame_set(f)
        for i, o in enumerate(obs):
            M[f, i] = np.array(o.matrix_world)
        for j, m in enumerate(allmats):
            lit, sh = mixcols(m)
            mcol[f, j] = lit, sh
        if f % 400 == 0:
            print('frame', f, round(time.time() - t0, 1), flush=True)
    hide_pre = {'bun': ('BUN_',), 'chef': ('CH_Head', 'CH_Hair', 'CH_Eye', 'CH_Cheek', 'CH_Nose', 'CH_Collar', 'CH_Ribbon')}
    views_hide = {'CH_UpperR', 'CH_ForeR', 'CH_CuffR', 'D_Walls_strip0', 'D_Walls_strip1'}
    moving = np.abs(M - M[:1]).reshape(NF, len(obs), -1).max(axis=(0, 2)) > 1e-5
    dyn = [i for i, o in enumerate(obs) if moving[i] or o.name.startswith(tuple(p for v in hide_pre.values() for p in v))
           or o.name in views_hide]
    dyn_set = set(dyn)
    print('objects', len(obs), 'moving', len(dyn), flush=True)

    # --- sample
    sc.frame_set(0)
    dg = bpy.context.evaluated_depsgraph_get()
    G = dict(pos=[], nrm=[], mat=[], sp=[], obj=[])
    static_T = []
    STAT = []
    for i, o in enumerate(obs):
        d = i in dyn_set
        r = tris_of(o, dg, world=not d)
        if r is None:
            continue
        T, mi = r
        mats = [s.material for s in o.material_slots] or [None]
        mi = np.clip(mi, 0, len(mats) - 1)
        gm = np.array([allmats.index(m) if m in allmats else 0 for m in mats])
        if d:
            fine = o.name.startswith(FINE)
            dens = 1 / .0075 ** 2 if fine else 1 / .011 ** 2
            s = sample(T, mi, mats, dens, rng, nmin=140 if fine else 60)
        else:
            keep = np.array([not (m and m.name == 'BT_outline') for m in mats])[mi]
            static_T.append(T[keep])
            c = T.mean(1)
            inside = (c[:, 0] > -.5) & (c[:, 0] < 17.3) & (c[:, 1] > -.5) & (c[:, 1] < 12.1)
            hall = np.linalg.norm(c[:, :2] - np.array([10.8, 6.2]), axis=1) < 4.6
            dens = np.where(hall, 1 / DH ** 2, np.where(inside, 1 / DI ** 2, 1 / .16 ** 2))
            if o.name == 'BT_Ground':                # mostly under the floors, or far off
                far = np.linalg.norm(c[:, :2] - np.array([9.0, 6.0]), axis=1)
                dens = np.where(inside, 1 / .10 ** 2, np.where(far < 16, 1 / .14 ** 2, 1 / .40 ** 2))
            elif 'Plinth' in o.name:                 # the stone base: only its edge shows
                dens = np.full(len(c), 1 / .065 ** 2)
            s = sample(T, mi, mats, dens, rng, nmin=40)
        if s is None:
            continue
        pos, nn, g, sp = s
        G['pos'].append(pos)
        G['nrm'].append(nn)
        G['mat'].append(gm[g])
        G['sp'].append(sp)
        G['obj'].append(np.full(len(pos), dyn.index(i) + 1 if d else 0))
        if not d:
            STAT.append((len(pos), o.name))
    G = {k: np.concatenate(v) for k, v in G.items()}
    G = cull_hidden(G, obs, dyn, M, dg)
    cnt = np.bincount(G['obj'], minlength=1)
    per = {}
    for i, o in enumerate(obs):
        if i not in dyn_set:
            per[o.name] = 0
    print('static by object', sorted(STAT, reverse=True)[:12], flush=True)
    n = len(G['pos'])
    print('gaussians', n, 'static', int((G['obj'] == 0).sum()), round(time.time() - t0, 1), flush=True)

    # --- discs: flat, lying on the surface
    Rm = frame_of(G['nrm'], rng)
    q = quat_of(Rm)
    sig = np.stack([.57 * G['sp'], .57 * G['sp'], np.maximum(.07 * G['sp'], .0008)], 1)
    an = rng.uniform(.8, 1.25, n)                # a little uneven, like paint
    sig[:, 0] *= an
    sig[:, 1] /= an

    # --- the shop's own colour: toon light from the sun, its shadows baked in
    st = G['obj'] == 0
    TT = np.concatenate(static_T)
    verts = TT.reshape(-1, 3)
    bvh = BVHTree.FromPolygons([tuple(v) for v in verts], [(3 * k, 3 * k + 1, 3 * k + 2) for k in range(len(TT))], epsilon=0.0)
    lit = mcol[0, G['mat'], 0]
    sh = mcol[0, G['mat'], 1]
    nn = G['nrm']
    lam = np.clip(np.abs(nn @ -sun_dir), 0, 1)
    lam = np.where(nn[:, 2] > .6, .85, lam)
    k = np.clip((lam - .25) / .4, 0, 1)
    to_sun = Vector(-sun_dir)
    shadow = np.zeros(n, bool)
    for j in np.flatnonzero(st):
        p = G['pos'][j]
        side = 1.0 if nn[j] @ -sun_dir >= 0 else -1.0
        o = Vector(p + nn[j] * .012 * side + -sun_dir * .004)
        hit = bvh.ray_cast(o, to_sun, 60.0)
        shadow[j] = hit[0] is not None
    k = np.where(shadow, 0, k)
    col = sh * (1 - k[:, None]) + lit * k[:, None]
    col *= rng.uniform(.96, 1.04, (n, 1))
    print('shadows', int(shadow[st].sum()), 'of', int(st.sum()), round(time.time() - t0, 1), flush=True)

    # --- frame by frame: flour, steam, soup; the eyes; the cameras
    bl = []
    for f in range(NF):
        t = f / FPS
        parts = [A.flour(t), A.puffs(t), A.soup(t)]
        rows = []
        for kind, b in enumerate(parts):
            al = np.asarray(b.alpha)
            s = al > .003
            if s.any():
                scl = np.asarray(b.scl)[s]
                scl = scl if scl.ndim == 2 else np.repeat(scl[:, None], 3, 1)
                rows.append(np.concatenate([np.asarray(b.pos)[s], scl, al[s, None], np.asarray(b.col)[s],
                                            np.full((int(s.sum()), 1), kind)], 1))
        bl.append(np.concatenate(rows) if rows else np.zeros((0, 11)))
    boff = np.cumsum([0] + [len(b) for b in bl])
    blobs = np.concatenate(bl).astype(np.float32)
    cams = np.zeros((len(VIEWS), NF, 10), np.float32)
    anch = np.zeros((NF, 3, 3), np.float32)
    for f in range(NF):
        t = f / FPS
        for v, view in enumerate(VIEWS):
            c = C.cam(t, view)
            cams[v, f] = [*c['pos'], *c['aim'], *c['up'], c['lens']]
        b = A.bun_state(t)
        anch[f] = [R.chef_point(A.chef_pose(t), 'headtop'), b['pos'] + np.array([0, 0, .06 + .10 * b['sz']]),
                   R.chef_point(A.guest_pose(t), 'headtop')]
    # who is hidden from which eye, when
    hide = []
    names = [obs[i].name for i in dyn]
    for v, pre in hide_pre.items():
        for j, nm in enumerate(names):
            if nm.startswith(pre):
                hide.append([j + 1, v, 0.0, 999.0])
    for nm in ('CH_UpperR', 'CH_ForeR', 'CH_CuffR'):
        if nm in names:
            hide += [[names.index(nm) + 1, 'bun', 5.5, 6.9], [names.index(nm) + 1, 'bun', 83.0, 85.05]]
    run = None
    for f in range(NF):
        t = f / FPS
        c = cams[0, f, :3]
        on = 50 < t < 55.5 and 7.6 < c[0] < 9.35 and 4.9 < c[1] < 6.4
        if on and run is None:
            run = t
        if not on and run is not None:
            for nm in ('D_Walls_strip0', 'D_Walls_strip1'):
                if nm in names:
                    hide.append([names.index(nm) + 1, 'film', run, t])
            run = None
    fz = np.array([A.window(f / FPS, FZ[1], FZ[2], FZ[1] - FZ[0], FZ[3] - FZ[2]) for f in range(NF)], np.float32)
    # ground under each of them, for a soft shadow: chef, guest, bun
    roots = {'chef': next((o for o in obs if o.name == 'CH_Hip'), None), 'guest': next((o for o in obs if o.name == 'GU_Hip'), None)}
    print('roots', {k: (v.name if v else None) for k, v in roots.items()}, flush=True)

    Md = M[:, dyn, :3, :].astype(np.float32)
    np.savez_compressed(os.path.join(OUT, 'scene.npz'), pos=G['pos'].astype(np.float32), obj=G['obj'].astype(np.uint16),
                        quat=q.astype(np.float32), sig=sig.astype(np.float32), mat=G['mat'].astype(np.uint16),
                        nrm=G['nrm'].astype(np.float32), col=col.astype(np.float32), M=Md, mcol=mcol, blobs=blobs,
                        boff=boff.astype(np.int64), cams=cams, anch=anch, fz=fz)
    json.dump(dict(names=names, mats=[m.name for m in allmats], sun=sun_dir.tolist(), sky=sky, fps=FPS, nf=NF,
                   views=VIEWS, hide=hide, view_transform=sc.view_settings.view_transform,
                   look=sc.view_settings.look, clip={'film': .02, 'bun': .012, 'chef': .012, 'free': .012},
                   sensor=36, title=TL.TITLE, impact=TL.IMPACT, freeze=FZ),
              open(os.path.join(OUT, 'meta.json'), 'w'), ensure_ascii=False)
    print('done', round(time.time() - t0, 1), flush=True)


main()
