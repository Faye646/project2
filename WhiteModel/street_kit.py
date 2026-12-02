"""Parts for 汴河两岸's streets (the market street, build_market_street.py): buildings and their furniture modelled the
way the shop is (level_kit: rounded boxes, lathed and swept parts, one Prop per object), in our 三渲二 proportions.

Everything here is drawn in a part's own coordinates and goes through the Prop's offset (`p.off`) and, where given, a
matrix M, as level_kit's own boxes, lathes and blobs do; the Prop's `turn` then turns the whole about its pivot.

A shop in its own frame: its front along x from 0 to W at y = 0, facing -y (the street); its back at y = D; its floor (a
stone platform) at z = FLOOR.
"""
import math
import random

import bmesh
from mathutils import Matrix, Vector

import level_kit as K

FLOOR = 0.15                      # a shop's floor: the top of its stone platform
UP = Vector((0, 0, 1))

# the colours, for the flat-coloured preview and the game's materials to come (lit, shade; sRGB)
PALETTE = {
    'Roof':       ('#8c8a88', '#64625f'),
    'RoofDark':   ('#6c6967', '#4b4846'),
    'Timber':     ('#b47b47', '#85552d'),
    'Wood':       ('#d29a5c', '#a87240'),
    'Lattice':    ('#c99560', '#99673b'),
    'Plaster':    ('#f2dfb2', '#d9c191'),
    'Stone':      ('#cfc8bd', '#a9a196'),
    'StoneShade': ('#958c80', '#776f64'),   # stone in a passage's shade (under the gate)
    'Dice':       ('#f6efe1', '#ddd2bd'),   # the haggling die: cream-white bone
    'Pip':        ('#3b2b22', '#2a1d16'),
    'PipRed':     ('#c8402e', '#a33224'),   # (the 1 and the 4 in red, as Chinese dice have them)
    'StoneFloor': ('#d9d2c6', '#b6ada0'),
    'Paving':     ('#c9c4bc', '#a5a097'),
    'Ground':     ('#efe3cc', '#d9caae'),
    'Water':      ('#8cc2d8', '#6399b4'),
    'WellWater':  ('#4f7f86', '#3a6268'),
    'RiverBed':   ('#dcc597', '#bfa676'),   # golden sand, seen through the water
    'Pebble':     ('#e2dccf', '#bdb4a5'),
    'PebbleDark': ('#a9a196', '#857d72'),
    'PebbleWarm': ('#d8b98f', '#b2946a'),
    'ClothRed':   ('#e98d86', '#c4655f'),
    'ClothGreen': ('#a9c98a', '#7fa262'),
    'ClothBlue':  ('#7c96c8', '#5872a6'),
    'ClothCream': ('#f6ead0', '#ddcba7'),
    'ClothPink':  ('#f2a9b2', '#d27f8b'),
    'ClothOrange': ('#f3b267', '#d38a3d'),
    'Banner':     ('#f6e6c4', '#dcc79d'),
    'Emblem':     ('#c9705e', '#a44f3f'),
    'Lantern':    ('#f7cf76', '#e5a94a'),
    'LanternRed': ('#e8714f', '#c25034'),
    'Meat':       ('#e07a72', '#b9574f'),
    'Fat':        ('#f6ddd2', '#dfbdb0'),
    'Veg':        ('#8fbb5f', '#62903c'),
    'Carrot':     ('#f0913c', '#cc6b20'),
    'Radish':     ('#f5f1e6', '#d8d1c0'),
    'Eggplant':   ('#7b4f9e', '#58337a'),
    'Mushroom':   ('#c99a6a', '#9f7248'),
    'Potato':     ('#d8b27a', '#b08754'),
    'Melon':      ('#a4cf73', '#78a84d'),
    'Pumpkin':    ('#e6a84a', '#c2832b'),
    'Gourd':      ('#f2d27a', '#d4ad4f'),
    'Chili':      ('#d9573b', '#a8392a'),
    'Garlic':     ('#f1ebdd', '#d3c9b3'),
    'Grain':      ('#f2e6c8', '#d6c59e'),
    'Spice':      ('#c9773f', '#a15527'),
    'Porcelain':  ('#eef1f4', '#bcc9d4'),
    'Glaze':      ('#5e80b4', '#46639a'),
    'JarDark':    ('#6b4a3a', '#4b3125'),
    'JarCloth':   ('#d85a44', '#b03f2c'),
    'Bottle':     ('#a7c59a', '#7e9f71'),
    'Basket':     ('#d8b06a', '#ae8746'),
    'Straw':      ('#dcc07a', '#b89a55'),
    'Iron':       ('#55504b', '#35312e'),
    'Bun':        ('#f7efe0', '#ddd0b8'),
    'Egg':        ('#f3e4cc', '#d6c2a2'),
    'GateRed':    ('#c4553f', '#9a3b29'),
    'Boat':       ('#9a6a42', '#734a2a'),
    'Matting':    ('#c9a46a', '#a27e48'),
}
VIEW = Vector((math.sin(math.radians(45)) * math.cos(math.radians(30)), -math.cos(math.radians(45)) * math.cos(math.radians(30)),
               math.sin(math.radians(30))))   # towards the game's camera, in the street's own (unturned) frame


def register():
    for k, v in PALETTE.items():
        K.PALETTE[k] = v


def smooth(e0, e1, x):
    t = min(1.0, max(0.0, (x - e0) / (e1 - e0)))
    return t * t * (3 - 2 * t)


def _T(p, M=None):
    return p.off @ (M or Matrix())


# ---------------------------------------------------------------- primitives

def sweep(p, pts, radii, mat, n=8, caps=True, M=None):
    """A tube along the points (radii at each), its rings carried along without twisting."""
    T = _T(p, M)
    pts = [T @ Vector(q) for q in pts]
    tmp = bmesh.new()
    rings, u_prev = [], None
    for i, (pt, r) in enumerate(zip(pts, radii)):
        a, b = pts[max(i - 1, 0)], pts[min(i + 1, len(pts) - 1)]
        t = (b - a)
        t = t.normalized() if t.length > 1e-9 else Vector((0, 0, 1))
        if u_prev is None:
            ref = Vector((0, 0, 1)) if abs(t.z) < 0.9 else Vector((1, 0, 0))
            u = t.cross(ref).normalized()
        else:
            u = u_prev - t * u_prev.dot(t)
            u = u.normalized() if u.length > 1e-9 else t.orthogonal().normalized()
        v = t.cross(u)
        u_prev = u
        rings.append([tmp.verts.new(pt + r * (math.cos(2 * math.pi * k / n) * u + math.sin(2 * math.pi * k / n) * v))
                      for k in range(n)])
    for ra, rb in zip(rings, rings[1:]):
        for k in range(n):
            tmp.faces.new((ra[k], ra[(k + 1) % n], rb[(k + 1) % n], rb[k]))
    if caps:
        tmp.faces.new(list(reversed(rings[0])))
        tmp.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)
    p._commit(tmp, mat)


def prism(p, poly, axis, a0, a1, mat, M=None, edge_mat=None):
    """A polygon drawn out along an axis: `poly` in the plane across it (axis 'x': (y, z) pairs; 'y': (x, z) pairs),
    from a0 to a1 along it; concave outlines (an arch's) are triangulated. edge_mat(k): the material of the side face from
    poly[k] to poly[k + 1], or None to leave it out (open: an arch's barrel hollowed); by default `mat`. Every face is
    turned outward from the outline itself, so an open prism needs no guessing at what is inside."""
    T = _T(p, M)
    R = T.to_3x3()
    n = len(poly)
    area = sum(u0 * w1 - u1 * w0 for (u0, w0), (u1, w1) in zip(poly, poly[1:] + poly[:1]))
    ccw = area > 0

    def P(a, u, w):
        return T @ (Vector((a, u, w)) if axis == 'x' else Vector((u, a, w)))

    def D(nu, nw, na):
        d = Vector((na, nu, nw)) if axis == 'x' else Vector((nu, na, nw))
        return (R @ d).normalized()

    groups = {}

    def face(m, pts, want):
        bm = groups.setdefault(m, bmesh.new())
        f = bm.faces.new([bm.verts.new(q) for q in pts])
        f.normal_update()
        if f.normal.dot(want) < 0:
            f.normal_flip()
        return bm, f

    for a, sgn in ((a0, -1), (a1, 1)):   # the two ends
        bm, f = face(mat, [P(a, u, w) for u, w in poly], D(0, 0, sgn))
        bmesh.ops.triangulate(bm, faces=[f])
    for k in range(n):                    # the sides, round the outline
        m = edge_mat(k) if edge_mat else mat
        if m is None:
            continue
        (u0, w0), (u1, w1) = poly[k], poly[(k + 1) % n]
        du, dw = u1 - u0, w1 - w0
        nu, nw = (dw, -du) if ccw else (-dw, du)
        face(m, [P(a0, u0, w0), P(a0, u1, w1), P(a1, u1, w1), P(a1, u0, w0)], D(nu, nw, 0))
    for m, bm in groups.items():
        p._commit(bm, m)


def disc(p, c, r, normal, mat, thick=0.35, segs=(8, 4), M=None):
    """A small flattened sphere facing `normal` (a petal, a leaf, a scallop of an awning's hem)."""
    n = Vector(normal).normalized()
    Rm = n.to_track_quat('Z', 'Y').to_matrix().to_4x4()
    Mx = _T(p, M) @ Matrix.Translation(Vector(c)) @ Rm @ Matrix.Diagonal((r, r, r * thick, 1))
    tmp = bmesh.new()
    bmesh.ops.create_uvsphere(tmp, u_segments=segs[0], v_segments=segs[1], radius=1.0, matrix=Mx)
    p._commit(tmp, mat)


def ball(p, c, r, mat, squash=(1, 1, 1), segs=(8, 5), M=None):
    Mx = _T(p, M) @ Matrix.Translation(Vector(c)) @ Matrix.Diagonal((r * squash[0], r * squash[1], r * squash[2], 1))
    tmp = bmesh.new()
    bmesh.ops.create_uvsphere(tmp, u_segments=segs[0], v_segments=segs[1], radius=1.0, matrix=Mx)
    p._commit(tmp, mat)


def beam(p, a, b, w, mat, M=None):
    """A square timber from a to b, w across."""
    sweep(p, [a, b], [w * 0.7071, w * 0.7071], mat, n=4, M=M)


def stone_courses(p, a0, a1, face, out, z0, z1, rows=2, length=0.62, seed=0, axis='x', toward=-1):
    """A wall's stone base in courses: rounded blocks along the face (axis 'x': the face at y = face, running along x;
    'y': at x = face, along y), standing `out` proud of it toward `toward` (−1 or +1), staggered course by course."""
    r_ = random.Random(seed)
    h = (z1 - z0) / rows
    for row in range(rows):
        a = a0
        b = min(a1, a + length * (0.5 if row % 2 else 1.0))
        while a < a1 - 0.05:
            zz0, zz1 = z0 + row * h + 0.012, z0 + (row + 1) * h - 0.012
            f0, f1 = sorted((face + toward * out, face - toward * 0.16))
            if axis == 'x':
                p.bx(a + 0.012, b - 0.012, f0, f1, zz0, zz1, 'Stone', r=0.035)
            else:
                p.bx(f0, f1, a + 0.012, b - 0.012, zz0, zz1, 'Stone', r=0.035)
            a = b
            b = min(a1, a + length * r_.uniform(0.8, 1.2))
            if a1 - b < 0.25:
                b = a1


def lattice(p, x0, x1, z0, z1, y, frame=0.06, dx=0.2, dz=0.24, bar=0.028, depth=0.035, mat='Lattice', M=None):
    """A lattice panel facing -y: its frame and a grid of bars, its face at y."""
    for args in ((x0, x1, z0, z0 + frame), (x0, x1, z1 - frame, z1), (x0, x0 + frame, z0, z1), (x1 - frame, x1, z0, z1)):
        p.bx(args[0], args[1], y, y + depth + 0.01, args[2], args[3], mat, r=0.008, M=M)
    ix0, ix1, iz0, iz1 = x0 + frame, x1 - frame, z0 + frame, z1 - frame
    nx, nz = max(1, round((ix1 - ix0) / dx)), max(1, round((iz1 - iz0) / dz))
    for i in range(1, nx):
        x = ix0 + (ix1 - ix0) * i / nx
        p.bx(x - bar / 2, x + bar / 2, y + 0.006, y + depth, iz0, iz1, mat, r=0, M=M)
    for j in range(1, nz):
        z = iz0 + (iz1 - iz0) * j / nz
        p.bx(ix0, ix1, y + 0.006, y + depth, z - bar / 2, z + bar / 2, mat, r=0, M=M)


def lantern(p, x, y, z_top, mat='Lantern', r=0.2, h=0.46, cord=0.1):
    """A round paper lantern hanging from z_top: its cord, its two caps, the paper, a tassel."""
    zc = z_top - cord
    sweep(p, [(x, y, z_top), (x, y, zc)], [0.01, 0.01], 'Iron', n=5)
    zb = zc - h
    k = r / 0.2
    p.lathe([(0.0, 0.0), (0.1 * k, 0.0), (0.17 * k, h * 0.12), (r, h * 0.4), (r, h * 0.6), (0.17 * k, h * 0.88), (0.1 * k, h),
             (0.0, h)], (x, y, zb), mat, n=14, r=0.0)
    for zz in (zb - 0.03, zc - 0.03):
        p.lathe([(0.0, 0.0), (0.11 * k, 0.0), (0.11 * k, 0.055), (0.0, 0.055)], (x, y, zz), 'Timber', n=12, r=0.0)
    sweep(p, [(x, y, zb - 0.03), (x, y, zb - 0.24)], [0.022, 0.04], 'LanternRed', n=6)


# ---------------------------------------------------------------- the roof

class CurvedRoof:
    """A gable roof (悬山) as the user's shop sheets draw it: two tiled slopes whose eaves sweep up and out at the
    corners (翼角), round cover tiles in rows down each slope with their round ends at the eave, a thick ridge with a
    square block at each end, the verge ridges down the gables curling up at the eave corners, the barge boards under
    them, and rafter ends under the front eave. Ridge along x over the walls from x0 to x1; the front wall at yf (the
    roof's underside rests on the front purlin's top at `rest` there), the back at yb."""

    def __init__(self, x0, x1, yf, yb, rest, pitch=28.0, ov_f=0.62, ov_b=0.5, ov_g=(0.42, 0.42), slab=0.13, lift=0.32,
                 corner=1.5, ext=0.2, row=0.33, tile=0.3, r_tile=0.07, ridge_h=0.24, ends=(True, True), back_tiles=True):
        self.__dict__.update({k: v for k, v in locals().items() if k != 'self'})
        self.th = math.radians(pitch)
        tn = math.tan(self.th)
        self.gx0, self.gx1 = x0 - ov_g[0], x1 + ov_g[1]
        self.yr = (yf + yb) / 2
        self.yef, self.yeb = yf - ov_f, yb + ov_b
        self.ze = rest - ov_f * tn + slab                  # the front eave's edge (its top)
        self.zr = self.ze + (self.yr - self.yef) * tn       # the ridge line (the slopes' top)
        self.zeb = self.zr - (self.yeb - self.yr) * tn

    def e(self, x):
        """0 along the middle, rising to 1 at the gable ends: how far into a corner's sweep x is."""
        xm, half = (self.gx0 + self.gx1) / 2, (self.gx1 - self.gx0) / 2
        c = min(self.corner, half * 0.6)
        return max(0.0, (abs(x - xm) - (half - c)) / c)

    def point(self, x, t, front=True):
        """The slope's top at x, t of the way from its eave (0) to the ridge (1)."""
        e = self.e(x) ** 2
        k = (1 - t) ** 2
        if front:
            return Vector((x, self.yef + t * (self.yr - self.yef) - self.ext * e * k, self.ze + t * (self.zr - self.ze) + self.lift * e * k))
        return Vector((x, self.yeb - t * (self.yeb - self.yr) + self.ext * e * k, self.zeb + t * (self.zr - self.zeb) + self.lift * e * k))

    def under(self, y):
        """The underside's height over y between the walls (where the corners do not lift it)."""
        tn = math.tan(self.th)
        top = self.ze + (y - self.yef) * tn if y <= self.yr else self.zeb + (self.yeb - y) * tn
        return top - self.slab

    def build(self, p):
        T = _T(p)
        xs, x = [], self.gx0
        while x < self.gx1 - 1e-6:
            xs.append(x)
            x += 0.22
        xs.append(self.gx1)
        ts = [0.0, 0.04, 0.1, 0.18, 0.28, 0.4, 0.55, 0.7, 0.85, 1.0]
        for front in (True, False):
            tmp = bmesh.new()
            top = [[tmp.verts.new(T @ self.point(x, t, front)) for x in xs] for t in ts]
            bot = [[tmp.verts.new(T @ (self.point(x, t, front) - Vector((0, 0, self.slab)))) for x in xs] for t in ts]
            nt, nx = len(ts), len(xs)
            for j in range(nt - 1):
                for i in range(nx - 1):
                    tmp.faces.new((top[j][i], top[j][i + 1], top[j + 1][i + 1], top[j + 1][i]))
                    tmp.faces.new((bot[j][i], bot[j + 1][i], bot[j + 1][i + 1], bot[j][i + 1]))
            for i in range(nx - 1):   # the eave's edge and the ridge's
                tmp.faces.new((top[0][i], bot[0][i], bot[0][i + 1], top[0][i + 1]))
                tmp.faces.new((top[-1][i], top[-1][i + 1], bot[-1][i + 1], bot[-1][i]))
            for j in range(nt - 1):   # the gables' edges
                tmp.faces.new((top[j][0], top[j + 1][0], bot[j + 1][0], bot[j][0]))
                tmp.faces.new((top[j][-1], bot[j][-1], bot[j + 1][-1], top[j + 1][-1]))
            bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)
            p._commit(tmp, 'Roof')
            if front or self.back_tiles:
                self.tiles(p, front)
            self.verges(p, front)
        # the ridge, its end blocks
        p.bx(self.gx0 + 0.06, self.gx1 - 0.06, self.yr - 0.15, self.yr + 0.15, self.zr - 0.08, self.zr + self.ridge_h, 'RoofDark', r=0.05)
        p.bx(self.gx0 + 0.02, self.gx1 - 0.02, self.yr - 0.11, self.yr + 0.11, self.zr + self.ridge_h - 0.02, self.zr + self.ridge_h + 0.06,
             'RoofDark', r=0.03)
        for end, gx in ((0, self.gx0 + 0.06), (1, self.gx1 - 0.06)):
            if self.ends[end]:
                a, b = (gx, gx + 0.34) if end == 0 else (gx - 0.34, gx)
                p.bx(a, b, self.yr - 0.19, self.yr + 0.19, self.zr - 0.06, self.zr + self.ridge_h + 0.16, 'RoofDark', r=0.07)
                p.bx(a + 0.04, b - 0.04, self.yr - 0.15, self.yr + 0.15, self.zr + self.ridge_h + 0.16, self.zr + self.ridge_h + 0.22,
                     'RoofDark', r=0.03)
        # rafter ends under the front eave
        x = self.x0 + 0.1
        while x < self.x1 - 0.05:
            y = self.yf - 0.32
            z = self.under(y) - 0.02
            p.bx(x - 0.045, x + 0.045, y - 0.05, self.yf + 0.02, z - 0.09, z, 'Timber', r=0.012)
            x += 0.3

    def tiles(self, p, front):
        """The round cover tiles (筒瓦) in rows down the slope, a little swelling where each tile overlaps the next, and
        each row's round end (瓦当) at the eave."""
        n = max(2, round((self.gx1 - self.gx0 - 0.5) / self.row))
        for i in range(n + 1):
            x = self.gx0 + 0.25 + (self.gx1 - self.gx0 - 0.5) * i / n
            steps = 16 if front else 8
            pts, rad = [], []
            length = 0.0
            prev = None
            for k in range(steps + 1):
                t = k / steps * 0.97
                q = self.point(x, t, front)
                if prev is not None:
                    length += (q - prev).length
                prev = q
                nrm = Vector((0, -math.sin(self.th) if front else math.sin(self.th), math.cos(self.th)))
                pts.append(q + nrm * self.r_tile * 0.55)
                frac = (length % self.tile) / self.tile
                rad.append(self.r_tile * (1.0 + 0.13 * smooth(0.72, 0.98, frac)) if front else self.r_tile)
            sweep(p, pts, rad, 'Roof', n=6 if front else 5)
            d = (pts[0] - pts[1]).normalized()
            disc(p, pts[0] + d * 0.012, self.r_tile * 1.12, d, 'RoofDark', thick=0.32, segs=(10, 4))

    def verges(self, p, front):
        """The verge ridge down each gable edge, curling up at the eave corner; the barge board under the edge."""
        for side, x in ((-1, self.gx0 + 0.1), (1, self.gx1 - 0.1)):
            pts = [self.point(x, t, front) + UP * 0.08 for t in (1.0, 0.8, 0.6, 0.4, 0.25, 0.12, 0.05, 0.0)]
            d = (pts[-1] - pts[-2]).normalized()
            out = Vector((side, 0, 0))
            end = pts[-1]
            pts += [end + d * 0.09 + out * 0.03 + UP * 0.03, end + d * 0.15 + out * 0.07 + UP * 0.12,
                    end + d * 0.13 + out * 0.09 + UP * 0.23, end + d * 0.06 + out * 0.08 + UP * 0.27]
            rad = [0.085] * 8 + [0.075, 0.065, 0.05, 0.035]
            sweep(p, pts, rad, 'RoofDark', n=8)
            xb = (self.gx0 + 0.035) if side < 0 else (self.gx1 - 0.035)
            board = [self.point(xb, t, front) - UP * (self.slab + 0.07) for t in (0.0, 0.15, 0.35, 0.6, 0.85, 1.0)]
            sweep(p, board, [0.07] * len(board), 'Timber', n=6)


# ---------------------------------------------------------------- cloth

def awning(p, x0, x1, z_top, reach=0.85, drop=0.42, mat='ClothRed', hem_mat=None, scallops=True, y0=0.0, stays=True):
    """A cloth awning out from a front beam: the cloth sloping from (y0, z_top) down and out `reach`, sagging a little,
    its hem scalloped (or straight with folds), a rod along the hem and two stays back to the posts."""
    hem_mat = hem_mat or mat
    segs = 4
    rows = []
    for k in range(segs + 1):
        f = k / segs
        y = y0 - reach * f
        z = z_top - drop * f - 0.06 * math.sin(math.pi * f)   # (sagging between the beam and the rod)
        rows.append((y, z))
    T = _T(p)
    tmp = bmesh.new()
    top = [[tmp.verts.new(T @ Vector((x, y, z))) for x in (x0, x1)] for y, z in rows]
    bot = [[tmp.verts.new(T @ Vector((x, y, z - 0.03))) for x in (x0, x1)] for y, z in rows]
    for j in range(segs):
        tmp.faces.new((top[j][0], top[j][1], top[j + 1][1], top[j + 1][0]))
        tmp.faces.new((bot[j][0], bot[j + 1][0], bot[j + 1][1], bot[j][1]))
        tmp.faces.new((top[j][0], top[j + 1][0], bot[j + 1][0], bot[j][0]))
        tmp.faces.new((top[j][1], bot[j][1], bot[j + 1][1], top[j + 1][1]))
    tmp.faces.new((top[0][0], bot[0][0], bot[0][1], top[0][1]))
    tmp.faces.new((top[-1][0], top[-1][1], bot[-1][1], bot[-1][0]))
    bmesh.ops.recalc_face_normals(tmp, faces=tmp.faces)
    p._commit(tmp, mat)
    yh, zh = rows[-1]
    n = max(2, round((x1 - x0) / 0.3))
    for i in range(n):
        cx = x0 + (x1 - x0) * (i + 0.5) / n
        if scallops:
            disc(p, (cx, yh - 0.012, zh - 0.07), (x1 - x0) / n * 0.55, (0, -1, 0.25), hem_mat, thick=0.16, segs=(10, 5))
        else:
            p.bx(cx - (x1 - x0) / n * 0.46, cx + (x1 - x0) / n * 0.46, yh - 0.03, yh, zh - 0.17, zh, hem_mat, r=0.012)
    sweep(p, [(x0 - 0.04, yh, zh), (x1 + 0.04, yh, zh)], [0.022, 0.022], 'Timber', n=6)
    for x in ((x0 + 0.02, x1 - 0.02) if stays else ()):
        sweep(p, [(x, yh, zh), (x, y0 - 0.02, z_top - drop - 0.35)], [0.016, 0.016], 'Timber', n=5)


def banner(p, x0, x1, z0, z1, y=-0.06, emblem=None, mat='Banner'):
    """The shop's sign: a cloth hung from a rod across the middle bay, tassels along its foot, its emblem in relief in
    a ring (pig, cabbage, jar)."""
    sweep(p, [(x0 - 0.12, y + 0.02, z1 + 0.04), (x1 + 0.12, y + 0.02, z1 + 0.04)], [0.03, 0.03], 'Timber', n=8)
    for x in (x0 - 0.12, x1 + 0.12):
        ball(p, (x, y + 0.02, z1 + 0.04), 0.045, 'Timber', segs=(8, 5))
    p.bx(x0, x1, y - 0.03, y, z0, z1, mat, r=0.012)
    n = 6
    for i in range(n):
        x = x0 + 0.08 + (x1 - x0 - 0.16) * i / (n - 1)
        sweep(p, [(x, y - 0.015, z0), (x, y - 0.015, z0 - 0.12)], [0.014, 0.028], 'Emblem', n=6)
    cx, cz = (x0 + x1) / 2, (z0 + z1) / 2
    R = min(x1 - x0, z1 - z0) * 0.36
    ring = []
    for k in range(25):
        a = 2 * math.pi * k / 24
        ring.append((cx + R * math.cos(a), y - 0.034, cz + R * math.sin(a)))
    sweep(p, ring, [0.016] * len(ring), 'Emblem', n=6, caps=False)
    fy = y - 0.04
    if emblem == 'pig':
        ball(p, (cx, fy, cz - 0.01), R * 0.55, 'Emblem', squash=(1.0, 0.12, 0.62))
        ball(p, (cx - R * 0.55, fy, cz + 0.04), R * 0.27, 'Emblem', squash=(1.0, 0.12, 0.9))
        ball(p, (cx - R * 0.8, fy, cz + 0.02), R * 0.1, 'Emblem', squash=(1.0, 0.15, 0.9))
        disc(p, (cx - R * 0.48, fy, cz + R * 0.3), R * 0.1, (0, -1, 0), 'Emblem', thick=0.3)
        for dx in (-0.32, -0.12, 0.18, 0.36):
            p.bx(cx + dx * R - 0.025, cx + dx * R + 0.025, fy - 0.006, fy + 0.012, cz - R * 0.55, cz - R * 0.25, 'Emblem', r=0.008)
        sweep(p, [(cx + R * 0.52, fy, cz + 0.02), (cx + R * 0.64, fy, cz + 0.09), (cx + R * 0.58, fy, cz + 0.14)], [0.014] * 3, 'Emblem', n=5)
    elif emblem == 'cabbage':
        for a in (-55, -28, 0, 28, 55):
            r_ = math.radians(a)
            c = (cx + math.sin(r_) * R * 0.42, fy, cz + math.cos(r_) * R * 0.38 - R * 0.05)
            disc(p, c, R * 0.33, (0, -1, 0), 'Emblem', thick=0.12, segs=(10, 4))
        p.bx(cx - R * 0.12, cx + R * 0.12, fy - 0.008, fy + 0.01, cz - R * 0.7, cz - R * 0.05, 'Emblem', r=0.01)
    elif emblem == 'jar':
        prof = [(-0.3, -0.62), (0.3, -0.62), (0.52, -0.1), (0.45, 0.32), (0.22, 0.48), (0.24, 0.62), (-0.24, 0.62), (-0.22, 0.48),
                (-0.45, 0.32), (-0.52, -0.1)]
        prism(p, [(cx + u * R, cz + w * R) for u, w in prof], 'y', fy - 0.006, fy + 0.012, 'Emblem')


# ---------------------------------------------------------------- the shop's things

def table(p, x0, x1, y0, y1, h=0.78, z0=FLOOR, mat='Wood', top=0.07):
    p.bx(x0, x1, y0, y1, z0 + h - top, z0 + h, mat, r=0.022)
    legs = ((x0 + 0.08, y0 + 0.08), (x1 - 0.08, y0 + 0.08), (x1 - 0.08, y1 - 0.08), (x0 + 0.08, y1 - 0.08))
    for x, y in legs:
        p.bx(x - 0.045, x + 0.045, y - 0.045, y + 0.045, z0, z0 + h - top, mat, r=0.014)
    p.bx(x0 + 0.1, x1 - 0.1, (y0 + y1) / 2 - 0.025, (y0 + y1) / 2 + 0.025, z0 + 0.16, z0 + 0.22, mat, r=0.01)


def bench(p, x0, x1, y0, y1, h=0.42, z0=FLOOR, mat='Wood'):
    table(p, x0, x1, y0, y1, h, z0, mat, top=0.06)


def stool(p, x, y, z0=FLOOR, w=0.34, h=0.42):
    table(p, x - w / 2, x + w / 2, y - w / 2, y + w / 2, h, z0, 'Wood', top=0.05)


def counter(p, x0, x1, y0, y1, h=0.82, z0=FLOOR, panels=3, mat='Wood'):
    """A shop counter: a closed body, a thick top, panels on its street side."""
    p.bx(x0 + 0.04, x1 - 0.04, y0 + 0.04, y1 - 0.04, z0, z0 + h - 0.07, mat, r=0.02)
    p.bx(x0 - 0.02, x1 + 0.02, y0 - 0.03, y1 + 0.02, z0 + h - 0.07, z0 + h, mat, r=0.025)
    w = (x1 - x0 - 0.12) / panels
    for i in range(panels):
        a = x0 + 0.06 + i * w
        p.bx(a + 0.03, a + w - 0.03, y0 + 0.01, y0 + 0.05, z0 + 0.1, z0 + h - 0.17, mat, r=0.012)


def barrel(p, x, y, z0=FLOOR, r=0.27, h=0.6, cover=False):
    """A wooden barrel, two iron hoops; a cloth tied over its top."""
    p.lathe([(0.0, 0.0), (r * 0.86, 0.0), (r, h * 0.5), (r * 0.88, h), (0.0, h)], (x, y, z0), 'Wood', n=16, r=0.0)
    for zz in (0.18, 0.82):
        rr = r * (0.93 + 0.07 * math.sin(math.pi * zz))
        p.lathe([(rr + 0.004, h * zz - 0.025), (rr + 0.016, h * zz - 0.025), (rr + 0.016, h * zz + 0.025), (rr + 0.004, h * zz + 0.025)],
                (x, y, z0), 'Iron', n=16, r=0.0, cap_bottom=False, cap_top=False, rims=[])
    if cover:
        ball(p, (x, y, z0 + h), r * 0.95, 'ClothCream', squash=(1.0, 1.0, 0.22), segs=(14, 6))
        p.lathe([(r * 0.92, -0.16), (r * 0.95, -0.02), (r * 0.9, 0.02)], (x, y, z0 + h), 'ClothCream', n=16, r=0.0,
                cap_bottom=False, cap_top=False, rims=[])


def jar(p, x, y, z0=FLOOR, r=0.22, h=0.5, lid='cloth', mat='JarDark'):
    """A big glazed jar; its mouth tied over with red cloth, or capped."""
    p.lathe([(0.0, 0.0), (r * 0.62, 0.0), (r, h * 0.45), (r * 0.82, h * 0.82), (r * 0.5, h * 0.92), (r * 0.52, h), (0.0, h)],
            (x, y, z0), mat, n=16, r=0.0)
    if lid == 'cloth':
        ball(p, (x, y, z0 + h + 0.01), r * 0.62, 'JarCloth', squash=(1.0, 1.0, 0.35), segs=(12, 5))
        p.lathe([(r * 0.62, -0.1), (r * 0.66, 0.0), (r * 0.6, 0.03)], (x, y, z0 + h), 'JarCloth', n=12, r=0.0, cap_bottom=False,
                cap_top=False, rims=[])
    elif lid == 'cap':
        p.lathe([(0.0, 0.0), (r * 0.6, 0.0), (r * 0.6, 0.04), (r * 0.2, 0.08), (r * 0.2, 0.12), (0.0, 0.12)], (x, y, z0 + h), 'Wood', n=12, r=0.0)


def porcelain(p, x, y, z0, r=0.1, h=0.22, kind='vase'):
    """A small porcelain jar or vase (blue-and-white), a band of blue glaze round it."""
    if kind == 'vase':
        prof = [(0.0, 0.0), (r * 0.6, 0.0), (r, h * 0.4), (r * 0.8, h * 0.78), (r * 0.42, h * 0.88), (r * 0.48, h), (0.0, h)]
    else:
        prof = [(0.0, 0.0), (r * 0.8, 0.0), (r, h * 0.5), (r * 0.9, h * 0.85), (r * 0.6, h), (0.0, h)]
    p.lathe(prof, (x, y, z0), 'Porcelain', n=14, r=0.0)
    p.lathe([(r * 1.01, h * 0.32), (r * 1.03, h * 0.55)], (x, y, z0), 'Glaze', n=14, r=0.0, cap_bottom=False, cap_top=False, rims=[])
    if kind == 'jar':
        p.lathe([(0.0, 0.0), (r * 0.64, 0.0), (r * 0.64, 0.03), (0.0, 0.06)], (x, y, z0 + h), 'Porcelain', n=12, r=0.0)


def bottle(p, x, y, z0, r=0.05, h=0.24, mat='Bottle'):
    p.lathe([(0.0, 0.0), (r, 0.0), (r, h * 0.62), (r * 0.42, h * 0.8), (r * 0.36, h), (0.0, h)], (x, y, z0), mat, n=10, r=0.0)
    p.lathe([(0.0, 0.0), (r * 0.42, 0.0), (r * 0.42, 0.035), (0.0, 0.035)], (x, y, z0 + h), 'Wood', n=8, r=0.0)


def basket(p, x, y, z0=FLOOR, r=0.25, h=0.2, fill=None, fill_r=0.065, handle=False):
    """A round woven basket, heaped with what it holds."""
    p.lathe([(0.0, 0.0), (r * 0.78, 0.0), (r, h), (r * 0.93, h + 0.01), (r * 0.8, h * 0.2), (0.0, h * 0.2)], (x, y, z0), 'Basket', n=16, r=0.0)
    p.lathe([(r * 1.0, h - 0.02), (r * 1.04, h + 0.01), (r * 0.96, h + 0.025)], (x, y, z0), 'Basket', n=16, r=0.0,
            cap_bottom=False, cap_top=False, rims=[])
    if fill:
        heap_round(p, x, y, z0 + h * 0.75, r * 0.82, fill, fill_r)
    if handle:
        pts = [(x - r * 0.9, y, z0 + h), (x - r * 0.6, y, z0 + h + r * 0.7), (x, y, z0 + h + r * 0.95), (x + r * 0.6, y, z0 + h + r * 0.7),
               (x + r * 0.9, y, z0 + h)]
        sweep(p, pts, [0.018] * 5, 'Basket', n=6)


def heap_round(p, x, y, z, r, kind, s):
    """Produce heaped in a round basket: a ring and a middle, a few on top."""
    items = [(0.0, 0.0, 0.03)]
    ring = max(5, int(2 * math.pi * r * 0.7 / (2 * s)))
    for k in range(ring):
        a = 2 * math.pi * k / ring
        items.append((math.cos(a) * r * 0.62, math.sin(a) * r * 0.62, 0.0))
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.5
        items.append((math.cos(a) * r * 0.28, math.sin(a) * r * 0.28, s * 0.9))
    for dx, dy, dz in items:
        produce(p, kind, x + dx, y + dy, z + dz, s)


def produce(p, kind, x, y, z, s=0.07, turn=0.0):
    """One piece of produce or meat, its foot at z: what the shops' crates, baskets and counters hold."""
    c, sn = math.cos(turn), math.sin(turn)
    if kind == 'carrot':
        a = Vector((c, sn, 0)) * s * 2.6
        sweep(p, [(x - a.x / 2, y - a.y / 2, z + s * 0.5), (x, y, z + s * 0.55), (x + a.x / 2, y + a.y / 2, z + s * 0.45)],
              [s * 0.55, s * 0.45, s * 0.08], 'Carrot', n=7)
        disc(p, (x - a.x * 0.6, y - a.y * 0.6, z + s * 0.6), s * 0.5, (-c, -sn, 0.8), 'Veg', thick=0.25, segs=(6, 3))
    elif kind == 'greens':   # bok choy, leeks: a fan of leaves on a white stem
        p.lathe([(0.0, 0.0), (s * 0.45, 0.0), (s * 0.55, s * 1.2), (s * 0.3, s * 1.6), (0.0, s * 1.6)], (x, y, z), 'Radish', n=8, r=0.0)
        for k in range(4):
            a = 2 * math.pi * k / 4 + turn
            disc(p, (x + math.cos(a) * s * 0.35, y + math.sin(a) * s * 0.35, z + s * 2.3), s * 0.9, (math.cos(a) * 0.6, math.sin(a) * 0.6, 1.0),
                 'Veg', thick=0.18, segs=(7, 3))
    elif kind == 'leek':
        sweep(p, [(x, y, z), (x, y, z + s * 3.2)], [s * 0.38, s * 0.34], 'Radish', n=7)
        for k in range(3):
            a = 2 * math.pi * k / 3 + turn
            sweep(p, [(x, y, z + s * 3.0), (x + math.cos(a) * s * 0.6, y + math.sin(a) * s * 0.6, z + s * 4.6)], [s * 0.3, s * 0.12], 'Veg', n=6)
    elif kind == 'radish':
        ball(p, (x, y, z + s * 0.8), s * 0.85, 'Radish', squash=(1, 1, 1.05), segs=(9, 5))
        sweep(p, [(x, y, z + s * 1.6), (x, y, z + s * 0.1 - s * 0.6)], [s * 0.2, s * 0.04], 'Radish', n=5)
        for k in range(3):
            a = 2 * math.pi * k / 3 + turn
            disc(p, (x + math.cos(a) * s * 0.4, y + math.sin(a) * s * 0.4, z + s * 2.2), s * 0.6, (math.cos(a), math.sin(a), 1.2), 'Veg',
                 thick=0.2, segs=(6, 3))
    elif kind == 'cabbage':
        ball(p, (x, y, z + s * 0.95), s * 1.0, 'Melon', squash=(1, 1, 0.92), segs=(10, 6))
        for k in range(4):
            a = 2 * math.pi * k / 4 + turn
            disc(p, (x + math.cos(a) * s * 0.75, y + math.sin(a) * s * 0.75, z + s * 0.95), s * 0.75, (math.cos(a), math.sin(a), 0.5), 'Veg',
                 thick=0.2, segs=(7, 3))
    elif kind == 'napa':
        ball(p, (x, y, z + s * 1.4), s * 0.75, 'Melon', squash=(1, 1, 1.9), segs=(10, 6))
    elif kind == 'eggplant':
        a = Vector((c, sn, 0)) * s * 1.4
        sweep(p, [(x - a.x, y - a.y, z + s * 0.45), (x, y, z + s * 0.6), (x + a.x, y + a.y, z + s * 0.5)], [s * 0.35, s * 0.6, s * 0.5],
              'Eggplant', n=8)
        disc(p, (x - a.x * 1.05, y - a.y * 1.05, z + s * 0.5), s * 0.35, (-c, -sn, 0), 'Veg', thick=0.4, segs=(6, 3))
    elif kind == 'mushroom':
        p.lathe([(0.0, 0.0), (s * 0.3, 0.0), (s * 0.28, s * 0.7), (0.0, s * 0.7)], (x, y, z), 'Radish', n=8, r=0.0)
        p.lathe([(0.0, s * 0.6), (s * 0.85, s * 0.62), (s * 0.7, s * 1.0), (0.0, s * 1.15)], (x, y, z), 'Mushroom', n=10, r=0.0)
    elif kind == 'potato':
        ball(p, (x, y, z + s * 0.6), s * 0.8, 'Potato', squash=(1.2, 0.95, 0.75), segs=(8, 5))
    elif kind == 'melon':
        ball(p, (x, y, z + s), s, 'Melon', segs=(10, 6))
    elif kind == 'pumpkin':
        ball(p, (x, y, z + s * 0.75), s, 'Pumpkin', squash=(1, 1, 0.75), segs=(12, 6))
        sweep(p, [(x, y, z + s * 1.45), (x + s * 0.12, y, z + s * 1.75)], [s * 0.12, s * 0.08], 'Veg', n=5)
    elif kind == 'pepper':
        ball(p, (x, y, z + s * 0.6), s * 0.65, 'Veg', squash=(1, 1, 1.2), segs=(8, 5))
    elif kind == 'egg':
        ball(p, (x, y, z + s * 0.55), s * 0.5, 'Egg', squash=(1, 1, 1.25), segs=(8, 5))
    elif kind == 'bun':
        ball(p, (x, y, z), s * 0.8, 'Bun', squash=(1, 1, 0.75), segs=(10, 5))
    elif kind == 'orange':
        ball(p, (x, y, z + s), s, 'Pumpkin', segs=(9, 6))
    elif kind == 'chili':
        a = Vector((c, sn, 0)) * s * 1.2
        sweep(p, [(x - a.x, y - a.y, z + s * 0.3), (x + a.x, y + a.y, z + s * 0.25)], [s * 0.3, s * 0.05], 'Chili', n=6)
    elif kind == 'meatchunk':
        ball(p, (x, y, z + s * 0.6), s * 0.9, 'Meat', squash=(1.2, 0.9, 0.7), segs=(8, 5))
    elif kind == 'slab':   # a slab of pork: lean with a cap of fat
        w, d, h = s * 3.2, s * 2.2, s * 1.0
        p.bx(x - w / 2, x + w / 2, y - d / 2, y + d / 2, z, z + h * 0.7, 'Meat', r=s * 0.25)
        p.bx(x - w / 2 + 0.01, x + w / 2 - 0.01, y - d / 2 + 0.01, y + d / 2 - 0.01, z + h * 0.62, z + h, 'Fat', r=s * 0.22)


def crate(p, x0, x1, y0, y1, z0=FLOOR, h=0.3, fill=None, s=0.07, tilt=0.0):
    """A slatted wooden crate heaped with produce (tilted toward the street on a display)."""
    M = None
    if tilt:
        M = Matrix.Translation(((x0 + x1) / 2, y0, z0)) @ Matrix.Rotation(-math.radians(tilt), 4, 'X') @ \
            Matrix.Translation((-(x0 + x1) / 2, -y0, -z0))
    p.bx(x0 + 0.03, x1 - 0.03, y0 + 0.03, y1 - 0.03, z0, z0 + 0.05, 'Wood', r=0.01, M=M)
    for k in range(2):
        z = z0 + 0.04 + k * (h - 0.06) / 2
        for args in ((x0, x1, y0, y0 + 0.03), (x0, x1, y1 - 0.03, y1), (x0, x0 + 0.03, y0, y1), (x1 - 0.03, x1, y0, y1)):
            p.bx(args[0], args[1], args[2], args[3], z, z + (h - 0.06) / 2 - 0.02, 'Wood', r=0.008, M=M)
    for x, y in ((x0 + 0.02, y0 + 0.02), (x1 - 0.02, y0 + 0.02), (x1 - 0.02, y1 - 0.02), (x0 + 0.02, y1 - 0.02)):
        p.bx(x - 0.025, x + 0.025, y - 0.025, y + 0.025, z0, z0 + h, 'Wood', r=0.008, M=M)
    if fill:
        heap_box(p, x0 + 0.05, x1 - 0.05, y0 + 0.05, y1 - 0.05, z0 + h * 0.55, fill, s, M)


def heap_box(p, x0, x1, y0, y1, z, kind, s, M=None):
    """Produce laid in rows in a crate or on a counter (and a second layer between them)."""
    step = s * (2.0 if kind in ('carrot', 'eggplant', 'chili') else 1.8)
    nx, ny = max(1, int((x1 - x0) / step)), max(1, int((y1 - y0) / step))
    long = kind in ('carrot', 'eggplant', 'chili')
    if long:
        nx = max(1, int((x1 - x0) / (s * 3.0)))
    for i in range(nx):
        for j in range(ny):
            x = x0 + (i + 0.5) * (x1 - x0) / nx
            y = y0 + (j + 0.5) * (y1 - y0) / ny
            q = (M @ Vector((x, y, z))) if M else Vector((x, y, z))
            produce(p, kind, q.x, q.y, q.z, s, turn=0.0 if long else 0.4 * ((i + j) % 3))
            if not long and i < nx - 1 and j < ny - 1 and kind not in ('greens', 'leek', 'radish', 'napa'):
                x2, y2 = x + (x1 - x0) / nx / 2, y + (y1 - y0) / ny / 2
                q = (M @ Vector((x2, y2, z + s * 0.9))) if M else Vector((x2, y2, z + s * 0.9))
                produce(p, kind, q.x, q.y, q.z, s)


def shelf(p, x0, x1, y0, y1, z0=FLOOR, h=1.6, tiers=3, items=None):
    """Open shelves against a wall: an upright at each corner, the boards; on board k what `items(k)` lists, set out
    evenly along the longer side: each item a function (p, x, y, z) putting one thing with its foot at z."""
    for x in (x0 + 0.04, x1 - 0.04):
        for y in (y0 + 0.04, y1 - 0.04):
            p.bx(x - 0.04, x + 0.04, y - 0.04, y + 0.04, z0, z0 + h, 'Wood', r=0.012)
    along_x = (x1 - x0) >= (y1 - y0)
    for k in range(tiers):
        z = z0 + 0.22 + k * (h - 0.3) / max(1, tiers - 1) if tiers > 1 else z0 + h * 0.5
        p.bx(x0, x1, y0, y1, z - 0.04, z, 'Wood', r=0.012)
        things = items(k) if items else []
        for i, fn in enumerate(things):
            f = (i + 0.5) / len(things)
            if along_x:
                fn(p, x0 + 0.08 + (x1 - x0 - 0.16) * f, (y0 + y1) / 2, z)
            else:
                fn(p, (x0 + x1) / 2, y0 + 0.08 + (y1 - y0 - 0.16) * f, z)


def rail(p, x0, x1, y, z, hooks=5, mat='Timber'):
    """A pole along x with hooks; returns where things hang."""
    sweep(p, [(x0, y, z), (x1, y, z)], [0.03, 0.03], mat, n=8)
    spots = []
    for i in range(hooks):
        x = x0 + 0.12 + (x1 - x0 - 0.24) * (i / max(1, hooks - 1))
        sweep(p, [(x, y, z), (x, y, z - 0.08), (x + 0.03, y, z - 0.13)], [0.008] * 3, 'Iron', n=4)
        spots.append((x, y, z - 0.13))
    return spots


def hang_meat(p, x, y, z, kind='ham', s=1.0):
    """Meat hung on a hook: a leg of pork (fat over lean), or a sausage."""
    if kind == 'ham':
        sweep(p, [(x, y, z), (x, y, z - 0.05)], [0.02, 0.03], 'Fat', n=6)
        p.lathe([(0.0, 0.0), (0.06 * s, 0.03), (0.13 * s, 0.17 * s), (0.11 * s, 0.32 * s), (0.04 * s, 0.4 * s), (0.0, 0.42 * s)],
                (x, y, z - 0.47 * s), 'Meat', n=10, r=0.0)
        ball(p, (x, y - 0.03, z - 0.24 * s), 0.1 * s, 'Fat', squash=(1.0, 0.6, 1.4), segs=(8, 5))
    else:
        sweep(p, [(x, y, z), (x, y, z - 0.12 * s), (x + 0.02, y, z - 0.32 * s), (x, y, z - 0.42 * s)], [0.035 * s, 0.045 * s, 0.045 * s, 0.03 * s],
              'Meat', n=8)


def stump(p, x, y, z0=FLOOR, r=0.34, h=0.72):
    """The chopping block: a thick round of a tree on three short legs, a cleaver bitten into its top."""
    for k in range(3):
        a = 2 * math.pi * k / 3 + 0.5
        sweep(p, [(x + math.cos(a) * r * 0.55, y + math.sin(a) * r * 0.55, z0 + 0.32), (x + math.cos(a) * r * 0.9, y + math.sin(a) * r * 0.9, z0)],
              [0.04, 0.04], 'Wood', n=6)
    p.lathe([(0.0, 0.3), (r, 0.3), (r * 1.02, h * 0.95), (r * 0.98, h), (0.0, h)], (x, y, z0), 'Wood', n=18, r=0.0)
    p.lathe([(r * 0.99, h * 0.55), (r * 1.04, h * 0.6), (r * 0.99, h * 0.65)], (x, y, z0), 'Iron', n=18, r=0.0, cap_bottom=False, cap_top=False,
            rims=[])
    cleaver(p, x + 0.04, y - 0.02, z0 + h, 0.5)


def cleaver(p, x, y, z, ang=0.0):
    M = Matrix.Translation((x, y, z)) @ Matrix.Rotation(ang, 4, 'Z') @ Matrix.Rotation(math.radians(-20), 4, 'Y')
    p.box((0.0, 0.0, 0.06), (0.22, 0.012, 0.13), 'Iron', M=M, r=0.004)
    p.box((0.17, 0.0, 0.11), (0.14, 0.03, 0.035), 'Wood', M=M, r=0.01)


def spice_tray(p, x0, x1, y0, y1, z0=FLOOR, h=0.84, n=6, kinds=None):
    """The seasoning shop's counter: a long box of n compartments, each heaped with a spice, a scoop in one."""
    counter(p, x0, x1, y0, y1, h - 0.06, z0, panels=n // 2)
    w = (x1 - x0 - 0.08) / n
    top = z0 + h - 0.06
    kinds = kinds or ['Chili', 'Grain', 'Spice', 'Chili', 'Spice', 'Grain']
    for i in range(n):
        a = x0 + 0.04 + i * w
        for args in ((a, a + 0.025), (a + w - 0.025, a + w)):
            p.bx(args[0], args[1], y0 + 0.02, y1 - 0.02, top, top + 0.1, 'Wood', r=0.006)
        p.bx(a, a + w, y0 + 0.02, y0 + 0.045, top, top + 0.1, 'Wood', r=0.006)
        p.bx(a, a + w, y1 - 0.045, y1 - 0.02, top, top + 0.1, 'Wood', r=0.006)
        ball(p, (a + w / 2, (y0 + y1) / 2, top + 0.06), min(w, y1 - y0) * 0.42, kinds[i % len(kinds)], squash=(1.0, 1.0, 0.35), segs=(10, 5))
    a = x0 + 0.04 + w * 2.5
    sweep(p, [(a, (y0 + y1) / 2, top + 0.12), (a + 0.05, (y0 + y1) / 2 + 0.06, top + 0.3)], [0.012, 0.012], 'Wood', n=5)
    p.lathe([(0.0, 0.0), (0.05, 0.0), (0.055, 0.04), (0.0, 0.04)], (a, (y0 + y1) / 2, top + 0.09), 'Wood', n=10, r=0.0)


def mortar(p, x, y, z0):
    p.lathe([(0.0, 0.0), (0.1, 0.0), (0.13, 0.1), (0.11, 0.12), (0.0, 0.06)], (x, y, z0), 'Stone', n=14, r=0.0)
    sweep(p, [(x - 0.02, y, z0 + 0.05), (x + 0.05, y + 0.02, z0 + 0.27)], [0.025, 0.02], 'Stone', n=6)


def gourd(p, x, y, z_top):
    sweep(p, [(x, y, z_top), (x, y, z_top - 0.1)], [0.006, 0.006], 'Straw', n=4)
    ball(p, (x, y, z_top - 0.16), 0.055, 'Gourd', segs=(8, 5))
    ball(p, (x, y, z_top - 0.3), 0.085, 'Gourd', squash=(1, 1, 1.05), segs=(9, 5))


def string_of(p, x, y, z_top, n=8, kind='chili', length=0.9):
    """A string of chilies, garlic bulbs or herbs hung from the beam."""
    sweep(p, [(x, y, z_top), (x, y, z_top - length)], [0.008, 0.008], 'Straw', n=4)
    for i in range(n):
        z = z_top - 0.08 - (length - 0.1) * i / max(1, n - 1)
        for k in range(3 if kind == 'chili' else 2):
            a = 2 * math.pi * k / (3 if kind == 'chili' else 2) + i * 0.9
            if kind == 'chili':
                sweep(p, [(x, y, z), (x + math.cos(a) * 0.05, y + math.sin(a) * 0.05, z - 0.13)], [0.024, 0.006], 'Chili', n=5)
            elif kind == 'garlic':
                ball(p, (x + math.cos(a) * 0.035, y + math.sin(a) * 0.035, z - 0.03), 0.045, 'Garlic', squash=(1, 1, 0.85), segs=(8, 5))
            else:
                disc(p, (x + math.cos(a) * 0.04, y + math.sin(a) * 0.04, z - 0.05), 0.06, (math.cos(a), math.sin(a), -0.4), 'Veg', thick=0.25, segs=(6, 3))


def sack(p, x, y, z0=FLOOR, r=0.2, h=0.5, mat='Grain', open_top=True):
    """A filled cloth sack, its mouth rolled down to show the grain, or tied."""
    p.lathe([(0.0, 0.0), (r * 0.9, 0.0), (r, h * 0.35), (r * 0.92, h * 0.8), (r * 0.82, h), (0.0, h)], (x, y, z0), 'ClothCream', n=14, r=0.0)
    if open_top:
        p.lathe([(r * 0.8, h - 0.02), (r * 0.92, h + 0.02), (r * 0.86, h + 0.06), (r * 0.74, h + 0.04)], (x, y, z0), 'ClothCream', n=14, r=0.0,
                cap_bottom=False, cap_top=False, rims=[])
        ball(p, (x, y, z0 + h + 0.02), r * 0.76, mat, squash=(1, 1, 0.35), segs=(12, 5))
    else:
        sweep(p, [(x, y, z0 + h - 0.02), (x, y, z0 + h + 0.12), (x + 0.03, y, z0 + h + 0.2)], [r * 0.3, r * 0.18, r * 0.3], 'ClothCream', n=8)


def steamer(p, x, y, z0, r=0.22, n=3):
    """A stack of bamboo steamers, a lid on top."""
    for k in range(n):
        z = z0 + k * 0.1
        p.lathe([(r * 0.98, 0.0), (r, 0.0), (r, 0.095), (r * 0.98, 0.095)], (x, y, z), 'Basket', n=16, r=0.0, cap_bottom=True, cap_top=False, rims=[])
    p.lathe([(0.0, 0.0), (r, 0.0), (r * 0.9, 0.06), (r * 0.3, 0.12), (0.0, 0.13)], (x, y, z0 + n * 0.1), 'Basket', n=16, r=0.0)


def straw_bundle(p, x, y, z0=FLOOR, h=0.9):
    p.lathe([(0.0, 0.0), (0.16, 0.0), (0.09, h * 0.45), (0.1, h * 0.55), (0.2, h), (0.0, h)], (x, y, z0), 'Straw', n=14, r=0.0)
    p.lathe([(0.095, h * 0.46), (0.11, h * 0.5), (0.095, h * 0.54)], (x, y, z0), 'Wood', n=12, r=0.0, cap_bottom=False, cap_top=False, rims=[])


def lamp_post(p, x, y, z0=0.0, h=3.3, flag=True, arm=(1, 0)):
    """A street lamp as the reference street has them: a timber post on a stone foot, a crossbar near its top, two
    lanterns one over the other hanging from the bar, a red cloth flag."""
    p.bx(x - 0.17, x + 0.17, y - 0.17, y + 0.17, z0, z0 + 0.22, 'Stone', r=0.04)
    p.bx(x - 0.07, x + 0.07, y - 0.07, y + 0.07, z0 + 0.22, z0 + h, 'Timber', r=0.025)
    ax, ay = arm
    sweep(p, [(x - ax * 0.12, y - ay * 0.12, z0 + h - 0.25), (x + ax * 0.75, y + ay * 0.75, z0 + h - 0.25)], [0.035, 0.035], 'Timber', n=8)
    beam(p, (x, y, z0 + h - 0.6), (x + ax * 0.4, y + ay * 0.4, z0 + h - 0.27), 0.05, 'Timber')
    lx, ly = x + ax * 0.62, y + ay * 0.62
    lantern(p, lx, ly, z0 + h - 0.28, r=0.17, h=0.36, cord=0.06)
    lantern(p, lx, ly, z0 + h - 0.92, r=0.17, h=0.36, cord=0.08)
    sweep(p, [(lx, ly, z0 + h - 0.78), (lx, ly, z0 + h - 0.85)], [0.006, 0.006], 'Iron', n=4)
    if flag:
        fx, fy = x - ax * 0.05 - ay * 0.1, y - ay * 0.05 + ax * 0.1
        p.bx(min(fx, fx - ay * 0.32) - 0.01, max(fx, fx - ay * 0.32) + 0.01, min(fy, fy + ax * 0.32) - 0.01, max(fy, fy + ax * 0.32) + 0.01,
             z0 + h - 1.55, z0 + h - 0.45, 'LanternRed', r=0.008)


def planter(p, x, y, z0=0.0, r=0.62):
    """Where a tree will stand (the user draws the trees): a ring of stone round a bed of earth."""
    p.lathe([(r * 0.8, 0.0), (r, 0.0), (r, 0.22), (r * 0.8, 0.22)], (x, y, z0), 'Stone', n=20, r=0.0, cap_bottom=False, cap_top=True, rims=[])
    p.lathe([(0.0, 0.0), (r * 0.8, 0.0), (r * 0.8, 0.16), (0.0, 0.17)], (x, y, z0), 'Ground', n=20, r=0.0)
