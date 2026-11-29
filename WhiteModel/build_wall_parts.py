"""The walls' pieces of 初始·1桌 on their own, for a breakdown of the level (2026-10-29): a plaster panel between two
posts, a window bay of the dining hall (前堂) with its curtain, and a wall lantern on its bracket. They are built with
the same level_kit calls as build_level1.py's hall back wall (wall, curtain, wall_lantern, the same sizes), facing the
same way, so each is exactly what the game draws there; in the level they are merged into the D_Walls mesh.

    blender -b --factory-startup --python WhiteModel/build_wall_parts.py -- <out.fbx>

Objects: Part_PlasterWall, Part_WindowWall, Part_Lantern (ShowcaseBake.Parts renders them in Unity).
"""
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import level_kit as K  # noqa: E402
from level_kit import F, H, Prop, curtain, wall, wall_lantern  # noqa: E402

OUT = os.path.abspath(sys.argv[sys.argv.index('--') + 1])
K.begin('SM_WallParts', 'wallparts', seed=7)

# a plaster panel between two posts (as the hall back wall's 0–1.1 m panel), facing -y into the room like that wall
p = Prop('Part_PlasterWall', 'Parts', (0.55, 0, F), rmax=0.03)
wall(p, 'x', (0, 0), -1, 1.1, [0.0, 1.1], [(0.0, 1.1, 'plaster')])
p.finish()

# a window bay of the dining hall (its 1.1–2.45 m bay): wainscot, lattice and paper, the blue curtain on its rod
p = Prop('Part_WindowWall', 'Parts', (3.675, 0, F), rmax=0.03)
M, s = wall(p, 'x', (3.0, 0), -1, 1.35, [0.0, 1.35], [(0.0, 1.35, 'window')])
curtain(p, M, s, 0.1, 1.25, F + H - 0.45)
p.finish()

# a wall lantern on its bracket, as hung from a post of that wall
p = Prop('Part_Lantern', 'Parts', (6.0, -0.2, F), rmax=0.03)
wall_lantern(p, 6.0, -0.09, (0, -1))
p.finish()

for ob in bpy.data.objects:
    ob.select_set(ob in K.PARTS or ob == K.ROOT or ob in K.GROUPS.values())
bpy.context.view_layer.objects.active = K.ROOT
bpy.ops.export_scene.fbx(filepath=OUT, use_selection=True, object_types={'EMPTY', 'MESH'},
                         apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y', bake_space_transform=False,
                         use_mesh_modifiers=True, mesh_smooth_type='OFF', add_leaf_bones=False, bake_anim=False)
K.log('exported ' + OUT)
