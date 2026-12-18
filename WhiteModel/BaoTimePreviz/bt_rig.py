"""The two stand-ins' rigs, in plain Python (numpy): the joint layout the Blender layer builds, and forward kinematics
for anything that has to sit on or follow a body part (the bun on the chef's back, in his hands, on his hair bun; the
burn-in symbols over a head).

Chef: a ~1.5 m kid; the root is the floor point between the feet and faces +X (yaw turns it about Z).
Bun: ~13 cm across; its root is the middle of its bottom.
Rotations are Euler XYZ in degrees, as Blender applies them (R = Rz · Ry · Rx).
"""
import math

import numpy as np

# ------------------------------------------------------------------ chef joints: parent, offset in the parent
CHEF_JOINTS = {
    'root':  (None, (0.0, 0.0, 0.0)),
    'hip':   ('root', (0.0, 0.0, 0.70)),
    'torso': ('hip', (0.0, 0.0, 0.0)),
    'head':  ('torso', (0.0, 0.0, 0.50)),
    'armL':  ('torso', (0.0, 0.175, 0.42)),
    'foreL': ('armL', (0.0, 0.0, -0.245)),
    'armR':  ('torso', (0.0, -0.175, 0.42)),
    'foreR': ('armR', (0.0, 0.0, -0.245)),
    'legL':  ('hip', (0.0, 0.085, 0.0)),
    'shinL': ('legL', (0.0, 0.0, -0.35)),
    'legR':  ('hip', (0.0, -0.085, 0.0)),
    'shinR': ('legR', (0.0, 0.0, -0.35)),
}
# points carried by a joint (attachments and anchors)
CHEF_POINTS = {
    'back':     ('torso', (-0.16, 0.0, 0.30)),    # where the bun clings, riding on his back
    'headtop':  ('head', (-0.015, 0.0, 0.335)),   # the top of the hair bun (发髻)
    'face':     ('head', (0.12, 0.0, 0.13)),
    'over':     ('head', (0.0, 0.0, 0.52)),       # over the head: where the 漫符 go
    'handL':    ('foreL', (0.0, 0.0, -0.235)),
    'handR':    ('foreR', (0.0, 0.0, -0.235)),
    'hands':    ('torso', (0.30, 0.0, 0.22)),     # held in both hands in front of the chest
}

BUN_R = 0.066          # the bun's radius (13 cm across)
BUN_H = 0.10           # its height without the sprout


def rot(rx, ry, rz):
    """3x3 rotation for Euler XYZ in degrees (Blender's order)."""
    a, b, c = (math.radians(v) for v in (rx, ry, rz))
    ca, sa, cb, sb, cc, sc = math.cos(a), math.sin(a), math.cos(b), math.sin(b), math.cos(c), math.sin(c)
    Rx = np.array([[1, 0, 0], [0, ca, -sa], [0, sa, ca]])
    Ry = np.array([[cb, 0, sb], [0, 1, 0], [-sb, 0, cb]])
    Rz = np.array([[cc, -sc, 0], [sc, cc, 0], [0, 0, 1]])
    return Rz @ Ry @ Rx


def mat(loc, r):
    M = np.eye(4)
    M[:3, :3] = r
    M[:3, 3] = loc
    return M


def chef_locals(p):
    """The local (location, euler) of every joint from a pose dict (see bt_anim.CHEF_REST)."""
    L = {}
    L['root'] = ((p['x'], p['y'], p['z']), (0.0, 0.0, p['yaw']))
    L['hip'] = (CHEF_JOINTS['hip'][1], (p['hip_side'], p['hip_lean'], p['hip_twist']))
    L['torso'] = ((0.0, 0.0, 0.0), (0.0, p['chest'], 0.0))
    L['head'] = (CHEF_JOINTS['head'][1], (p['head_roll'], p['head_pitch'], p['head_yaw']))
    # arms hang along -Z; 'fwd' swings the hand forward (+X), 'out' lifts it sideways
    L['armL'] = (CHEF_JOINTS['armL'][1], (p['armL_out'], -p['armL_fwd'], p['armL_twist']))
    L['foreL'] = (CHEF_JOINTS['foreL'][1], (0.0, -p['elbowL'], 0.0))
    L['armR'] = (CHEF_JOINTS['armR'][1], (-p['armR_out'], -p['armR_fwd'], -p['armR_twist']))
    L['foreR'] = (CHEF_JOINTS['foreR'][1], (0.0, -p['elbowR'], 0.0))
    L['legL'] = (CHEF_JOINTS['legL'][1], (p['legL_out'], -p['legL_fwd'], 0.0))
    L['shinL'] = (CHEF_JOINTS['shinL'][1], (0.0, p['kneeL'], 0.0))
    L['legR'] = (CHEF_JOINTS['legR'][1], (-p['legR_out'], -p['legR_fwd'], 0.0))
    L['shinR'] = (CHEF_JOINTS['shinR'][1], (0.0, p['kneeR'], 0.0))
    return L


def chef_world(p):
    """World 4x4 of every joint."""
    L = chef_locals(p)
    W = {}
    for name, (parent, _) in CHEF_JOINTS.items():
        loc, eul = L[name]
        M = mat(loc, rot(*eul))
        W[name] = M if parent is None else W[parent] @ M
    return W


def chef_point(p, name, W=None):
    W = W or chef_world(p)
    j, off = CHEF_POINTS[name]
    return (W[j] @ np.array([*off, 1.0]))[:3]


def chef_frame(p, name, W=None):
    """A carried point's world 4x4 (its joint's rotation)."""
    W = W or chef_world(p)
    j, off = CHEF_POINTS[name]
    return W[j] @ mat(off, np.eye(3))
