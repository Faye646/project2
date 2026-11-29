"""White-model (白模) renders of food models for a showcase, framed exactly like the coloured ones Unity renders
(ShowcaseBake writes each camera's framing beside its image), so the two line up pixel for pixel.

    blender -b --factory-startup --python WhiteModel/showcase_clay.py -- <Food dir with SM_*.blend> <dir with Unity's <id>.json> <out dir> <ids> [clay|shadow] [px]

clay   : light grey clay lit by a soft sun from the icon light's side (front left, higher than it), a white sky and an
         unseen table under it (no light from below), on a transparent background
shadow : the model hidden from the camera and only its soft shadow on the ground, in a view 2.5 times as wide about
         the same centre (shadows reach past the model's frame), to lay under both the clay and the coloured renders

Step 2 of 3; showcase_layout.py lays the renders out like a drawing.
"""
import json
import math
import os
import sys

import bpy
from mathutils import Vector

ARGS = sys.argv[sys.argv.index('--') + 1:]
FOOD, UNITY, OUT, IDS = ARGS[:4]
MODE = ARGS[4] if len(ARGS) > 4 else 'clay'
PX = int(ARGS[5]) if len(ARGS) > 5 else 1024
SHADOW_FRAME = 2.5
LOOK = {   # sun direction (towards it), sun strength and softness (°), sky strength
    'clay': ((-0.35, -0.55, 0.76), 3.2, 20, 0.18),
    'shadow': ((-0.25, -0.35, 0.9), 2.0, 40, 1.0),
}[MODE]
os.makedirs(OUT, exist_ok=True)


def setup(key):
    bpy.ops.wm.open_mainfile(filepath=os.path.join(FOOD, f'SM_{key}.blend'))
    scene = bpy.context.scene
    ob = next(o for o in scene.objects if o.type == 'MESH' and o.name.startswith('SM_'))
    for o in list(scene.objects):
        if o != ob:
            bpy.data.objects.remove(o)

    clay = bpy.data.materials.new('Clay')
    clay.use_nodes = True
    bsdf = clay.node_tree.nodes['Principled BSDF']
    bsdf.inputs['Base Color'].default_value = (0.7, 0.7, 0.69, 1)
    bsdf.inputs['Roughness'].default_value = 0.62
    # the inside of an open end (a shred cut off square) seen through it: clay-coloured, not the black of a shut box
    nodes, links = clay.node_tree.nodes, clay.node_tree.links
    geo = nodes.new('ShaderNodeNewGeometry')
    inside = nodes.new('ShaderNodeEmission')
    inside.inputs['Color'].default_value = (0.5, 0.5, 0.49, 1)
    mix = nodes.new('ShaderNodeMixShader')
    links.new(geo.outputs['Backfacing'], mix.inputs['Fac'])
    links.new(bsdf.outputs['BSDF'], mix.inputs[1])
    links.new(inside.outputs['Emission'], mix.inputs[2])
    links.new(mix.outputs['Shader'], nodes['Material Output'].inputs['Surface'])
    # and a face whose normal is turned from the eye (an end cap made inside out) lit as if it faced it
    dot = nodes.new('ShaderNodeVectorMath')
    dot.operation = 'DOT_PRODUCT'
    links.new(geo.outputs['Normal'], dot.inputs[0])
    links.new(geo.outputs['Incoming'], dot.inputs[1])
    sign = nodes.new('ShaderNodeMath')
    sign.operation = 'SIGN'
    links.new(dot.outputs['Value'], sign.inputs[0])
    flip = nodes.new('ShaderNodeVectorMath')
    flip.operation = 'SCALE'
    links.new(geo.outputs['Normal'], flip.inputs[0])
    links.new(sign.outputs['Value'], flip.inputs['Scale'])
    links.new(flip.outputs['Vector'], bsdf.inputs['Normal'])
    for slot in ob.material_slots:
        slot.material = clay
    if not ob.material_slots:
        ob.data.materials.append(clay)
    if MODE == 'shadow':
        ob.visible_camera = False

    j = json.load(open(os.path.join(UNITY, f'{key}.json')))
    cu = j['center']
    centre = Vector((cu[0], cu[2], cu[1]))          # Unity (x, height, z) = Blender (x, y, z)
    el = math.radians(35)
    view = Vector((0, -math.cos(el), math.sin(el)))
    cam = bpy.data.objects.new('Cam', bpy.data.cameras.new('Cam'))
    cam.data.type = 'ORTHO'
    cam.data.ortho_scale = 2 * j['ortho'] * (SHADOW_FRAME if MODE == 'shadow' else 1.0)
    cam.data.clip_start, cam.data.clip_end = 0.01, 10
    cam.location = centre + view * 2
    cam.rotation_euler = (-view).to_track_quat('-Z', 'Y').to_euler()
    scene.collection.objects.link(cam)
    scene.camera = cam

    to_light, energy, angle, sky = LOOK
    sun = bpy.data.objects.new('Sun', bpy.data.lights.new('Sun', 'SUN'))
    sun.data.energy = energy
    sun.data.angle = math.radians(angle)
    sun.rotation_euler = (-Vector(to_light).normalized()).to_track_quat('-Z', 'Y').to_euler()
    scene.collection.objects.link(sun)

    bpy.ops.mesh.primitive_plane_add(size=6, location=(0, 0, 0))
    ground = bpy.context.active_object
    if MODE == 'shadow':
        ground.is_shadow_catcher = True
    else:
        ground.visible_camera = False
        table = bpy.data.materials.new('Table')
        table.use_nodes = True
        table.node_tree.nodes['Principled BSDF'].inputs['Base Color'].default_value = (0.3, 0.3, 0.3, 1)
        ground.data.materials.append(table)

    world = scene.world or bpy.data.worlds.new('World')
    scene.world = world
    world.use_nodes = True
    bg = world.node_tree.nodes['Background']
    bg.inputs['Color'].default_value = (1, 1, 1, 1)
    bg.inputs['Strength'].default_value = sky

    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 256
    scene.cycles.use_denoising = True
    scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = PX
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = 'Standard'
    scene.view_settings.look = 'None'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.render.filepath = os.path.join(OUT, f'{key}.png')
    try:   # the GPU when there is one
        prefs = bpy.context.preferences.addons['cycles'].preferences
        for kind in ('OPTIX', 'CUDA', 'HIP', 'ONEAPI'):
            try:
                prefs.compute_device_type = kind
                prefs.get_devices()
                if any(d.type == kind for d in prefs.devices):
                    for d in prefs.devices:
                        d.use = True
                    scene.cycles.device = 'GPU'
                    break
            except TypeError:
                continue
    except KeyError:
        pass


for key in IDS.split(','):
    setup(key)
    bpy.ops.render.render(write_still=True)
    print(f'[showcase] {MODE} {key}', flush=True)
