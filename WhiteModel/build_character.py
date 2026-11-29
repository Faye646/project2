"""
A character's 3D figure from WhiteModel/Characters/<id>/ (char_prep.py): the inflated volume at each depth,
smoothed (no voxel steps) and thinned to a game budget, shaded smooth; UVs taking the front of the atlas on what faces
the front (-y, as the drawing) and its back on what faces away; posed by bending it at the hip and the knee like a
skinned figure (each vertex turned about the joint by as much as it lies below it, blended over a few centimetres):
stand, walk (leaning into the step), sit (thighs forward, shins down, set so its seat is at the origin).

The samples (2026-11-26) export every depth and pose as its own static mesh, SM_Char_<id>.fbx in Unity's
Assets/Art/Models/Characters (the outline normals are baked on import there); --render writes Workbench views of
them into Characters/<id>/preview.png to check shapes and UVs.

E:\\blender.exe -b --factory-startup --python WhiteModel/build_character.py -- shusheng --render
"""
import json
import math
import os
import sys

import bmesh
import bpy
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
FID = argv[0] if argv and not argv[0].startswith("--") else "shusheng"
RENDER = "--render" in argv
TRIS = 9000
SRC = os.path.join(HERE, "Characters", FID)
UNITY = os.path.join(os.path.dirname(HERE), "Unity", "Assets", "Art", "Models", "Characters")
meta = json.load(open(os.path.join(SRC, "meta.json"), encoding="utf-8"))
M = meta["metres_per_px"]
J = meta["joints"]


def clear():
    for ob in list(bpy.data.objects):
        bpy.data.objects.remove(ob, do_unlink=True)
    for me in list(bpy.data.meshes):
        bpy.data.meshes.remove(me)


def material(depth):
    mat = bpy.data.materials.get(f"M_Char_{FID}_{depth}") or bpy.data.materials.new(f"M_Char_{FID}_{depth}")
    mat.use_nodes = True
    nt = mat.node_tree
    for n in list(nt.nodes):
        if n.type == "TEX_IMAGE":
            nt.nodes.remove(n)
    tex = nt.nodes.new("ShaderNodeTexImage")
    tex.image = bpy.data.images.load(os.path.join(SRC, f"atlas_{depth}.png"), check_existing=True)
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    nt.nodes.active = tex
    return mat


def load(depth):
    """The marching-cubes volume as a smooth mesh of about TRIS triangles."""
    d = np.load(os.path.join(SRC, f"mesh_{depth}.npz"))
    me = bpy.data.meshes.new(f"{FID}_{depth}")
    me.from_pydata(d["verts"].tolist(), [], d["faces"].tolist())
    me.validate()
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    for _ in range(4):   # the voxel steps away, the volume kept
        bmesh.ops.smooth_laplacian_vert(bm, verts=bm.verts, lambda_factor=0.6, lambda_border=0.0,
                                        use_x=True, use_y=True, use_z=True, preserve_volume=True)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(me.name, me)
    bpy.context.scene.collection.objects.link(ob)
    dec = ob.modifiers.new("dec", "DECIMATE")
    dec.ratio = min(1.0, TRIS / len(me.polygons))
    dg = bpy.context.evaluated_depsgraph_get()
    new = bpy.data.meshes.new_from_object(ob.evaluated_get(dg))
    ob.modifiers.clear()
    old, ob.data = ob.data, new
    bpy.data.meshes.remove(old)
    new.name = f"{FID}_{depth}"
    new.shade_smooth()
    uvs(new, meta["meshes"][depth]["zmin"])
    new.materials.append(material(depth))
    return ob


def uvs(me, zmin):
    """Front faces into the left half of the atlas, back faces into the right, both straight on (along y)."""
    n = len(me.loops)
    co = np.zeros(len(me.vertices) * 3)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    lv = np.zeros(n, int)
    me.loops.foreach_get("vertex_index", lv)
    pn = np.zeros(len(me.polygons) * 3)
    me.polygons.foreach_get("normal", pn)
    pn = pn.reshape(-1, 3)
    ls = np.zeros(len(me.polygons), int)
    lt = np.zeros(len(me.polygons), int)
    me.polygons.foreach_get("loop_start", ls)
    me.polygons.foreach_get("loop_total", lt)
    back = np.zeros(n, bool)
    for p in range(len(ls)):
        back[ls[p]: ls[p] + lt[p]] = pn[p, 1] > 0
    x, z = co[lv, 0], co[lv, 2]
    col = meta["cx"] - 0.5 + x / M
    row = meta["bottom"] + 0.5 - (z + zmin) / M
    A, f, (ox, oy) = meta["atlas"], meta["scale"], meta["offset"]
    u = (np.where(back, A // 2, 0) + ox + (col + 0.5) * f) / A
    v = 1 - (oy + (row + 0.5) * f) / A
    uv = me.uv_layers.new(name="UVMap")
    uv.data.foreach_set("uv", np.stack([u, v], 1).ravel())


def bend(co, rest_z, pivot_z, angle, blend):
    """Each point turned about the x-axis line through (y 0, z pivot) by angle × how far below the joint it lies
    (0 above pivot + blend, all of it below pivot - blend, smooth between): a joint's skinning."""
    t = np.clip((pivot_z + blend - rest_z) / (2 * blend), 0, 1)
    t = t * t * (3 - 2 * t)
    a = angle * t
    c, s = np.cos(a), np.sin(a)
    y, z = co[:, 1], co[:, 2] - pivot_z
    out = co.copy()
    out[:, 1] = y * c - z * s
    out[:, 2] = y * s + z * c + pivot_z
    return out


def posed(ob, pose):
    """A copy of the figure in a pose, its origin where it stands (or sits)."""
    me = ob.data.copy()
    me.name = f"{ob.name}_{pose}"
    co = np.zeros(len(me.vertices) * 3)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    rest = co[:, 2].copy()
    if pose == "walk":
        co = bend(co, -rest, 0.0, math.radians(7), 1e-3)    # all of it leans forward about the feet
        co[:, 2] += 0.025                                    # mid-step: a little off the ground
    elif pose == "sit":
        co = bend(co, rest, J["knee"], math.radians(85), 0.05)    # shins back (in the thigh's frame) …
        co = bend(co, rest, J["hip"], math.radians(-85), 0.07)    # … then thighs forward: shins hang down
        thigh = (rest > J["knee"]) & (rest < J["hip"] - 0.03)
        co[:, 2] -= co[thigh, 2].min()                       # the seat at z = 0, under the hip
    me.vertices.foreach_set("co", co.ravel())
    me.update()
    o = bpy.data.objects.new(me.name, me)
    bpy.context.scene.collection.objects.link(o)
    return o


def render_previews(objs):
    """Workbench, textured: each pose from the front, the side and the hall camera's angle."""
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.world = scene.world or bpy.data.worlds.new("w")
    sh = scene.display.shading
    sh.light, sh.color_type = "STUDIO", "TEXTURE"
    scene.world.color = (0.93, 0.92, 0.9)
    scene.render.resolution_x, scene.render.resolution_y = 420, 560
    scene.render.film_transparent = False
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.data.type = "ORTHO"
    cam.data.ortho_scale = 1.9
    shots = []
    views = {"正面": (0, 0), "侧面": (90, 0), "游戏视角": (45, 30), "背面": (180, 0)}
    for o in objs:
        for k in objs:
            k.hide_render = k is not o
        for name, (yaw, pitch) in views.items():
            a, e = math.radians(yaw), math.radians(pitch)
            d = (math.sin(a) * math.cos(e), -math.cos(a) * math.cos(e), math.sin(e))
            target = (0, 0, 0.72)
            cam.location = (target[0] + d[0] * 6, target[1] + d[1] * 6, target[2] + d[2] * 6)
            cam.rotation_euler = (math.radians(90 - pitch), 0, a)
            path = os.path.join(SRC, f"pv_{o.name}_{yaw}.png")
            scene.render.filepath = path
            bpy.ops.render.render(write_still=True)
            shots.append((o.name, name, path))
    json.dump(shots, open(os.path.join(SRC, "preview_list.json"), "w", encoding="utf-8"), ensure_ascii=False)


def main():
    clear()
    out = []
    for depth in ("flat", "mid", "full"):
        rest = load(depth)
        for pose in ("stand", "walk", "sit"):
            out.append(posed(rest, pose))
        bpy.data.objects.remove(rest, do_unlink=True)
    for o in out:
        tris = sum(len(p.vertices) - 2 for p in o.data.polygons)
        print(f"[char] {o.name}: {tris} tris, size {[round(v, 3) for v in o.dimensions]}")
    os.makedirs(UNITY, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    for o in out:
        o.select_set(True)
    bpy.context.view_layer.objects.active = out[0]
    path = os.path.join(UNITY, f"SM_Char_{FID}.fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"MESH"},
                             apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
                             bake_space_transform=False, use_mesh_modifiers=True, mesh_smooth_type="OFF",
                             add_leaf_bones=False, bake_anim=False, path_mode="STRIP")
    print("[char] →", path)
    if RENDER:
        render_previews(out)


main()
