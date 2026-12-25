"""Everything above the collar: skin with wrinkles and pores, eyes, lashes, teeth, brows, hair and beard, and what the face can do.

The skin is the MakeHuman mesh (CC0), made finer once. Large folds are cut into the mesh, small ones go into a normal map.
Pictures written for a person: <Name>Skin (colour), <Name>SkinNormal, <Name>SkinMask (red = roughness, green = hollows).
Every moving part carries one attribute per expression (EXPRESSIONS): how far each vertex goes. person.py makes shape keys of them.
"""
import math
import random

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree

import common as c
import pilot_body
import pilot_clothes as k
from pilot_face import noise as noise3, step

UP = Vector((0, 0, 1))
# Where the head lies in the texture coordinates of MakeHuman; it gets a picture of its own.
CROP = (0.636, 0.140, 0.996, 0.822)
A = "expression/units/asian/"
EXPRESSIONS = {
    "blink": {A + "eye-left-closure": 1.0, A + "eye-right-closure": 1.0},
    "glare": {A + "eyebrows-left-down": 0.9, A + "eyebrows-right-down": 0.9, A + "eye-left-opened-up": 0.45, A + "eye-right-opened-up": 0.45, A + "nose-left-dilatation": 0.6, A + "nose-right-dilatation": 0.6, A + "mouth-compression": 0.5},
    "strain": {A + "eyebrows-left-down": 1.0, A + "eyebrows-right-down": 1.0, A + "eye-left-slit": 0.45, A + "eye-right-slit": 0.45, A + "nose-left-elevation": 0.9, A + "nose-right-elevation": 0.9, A + "mouth-upward-retraction": 0.9, A + "mouth-retraction": 0.6, A + "mouth-open": 0.28, A + "neck-platysma": 0.8},
    "pain": {A + "eyebrows-left-inner-up": 0.9, A + "eyebrows-right-inner-up": 0.9, A + "eye-left-closure": 0.75, A + "eye-right-closure": 0.55, A + "mouth-open": 0.55, A + "mouth-depression-retraction": 0.7},
    "grin": {A + "mouth-corner-puller": 0.9, A + "mouth-upward-retraction": 0.45, A + "mouth-open": 0.12, A + "eye-left-slit": 0.3, A + "eye-right-slit": 0.3},
}


def smooth(x, a, b):
    t = min(1.0, max(0.0, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


class Skin:
    """The finer mesh, its landmarks and its folds."""

    def __init__(self, person, data):
        self.person, self.data = person, data
        cage = np.array(data["points"], np.float32)
        marks = data["marks"]
        balls = [np.array([p for p, m in zip(cage, marks) if "helper-%s-eye" % side in m]).mean(0) for side in "lr"]
        ex, ez = abs(balls[0][0] - balls[1][0]) / 2, (balls[0][2] + balls[1][2]) / 2
        out, up = np.abs(cage[:, 0]) - ex, cage[:, 2] - ez
        near = np.exp(-(out / 0.026) ** 2 - (up / 0.017) ** 2) * (cage[:, 1] < balls[0][1] + 0.01)
        near[[i for i, m in enumerate(marks) if "helper-l-eye" in m or "helper-r-eye" in m]] = 0
        cage[:, 2] += person.get("slant", 0) * out * near         # the outer corners of the eyes, higher than the sliders allow
        data["points"] = [Vector(p) for p in cage.tolist()]
        self.faces = [f for f in data["faces"] if all("body" in marks[i] for i in f)]
        uvs = {f: uv for f, uv in zip(data["faces"], data["uvs"])}
        mesh = bpy.data.meshes.new("cage")
        mesh.from_pydata([tuple(p) for p in cage], [], self.faces)
        layer = mesh.uv_layers.new(name="UV").data
        n = 0
        for f in self.faces:
            for uv in uvs[f]:
                layer[n].uv = uv
                n += 1
        obj = bpy.data.objects.new("cage", mesh)
        bpy.context.scene.collection.objects.link(obj)
        mod = obj.modifiers.new("finer", "SUBSURF")
        mod.levels = mod.render_levels = 1

        def finer(points, whole=False):
            mesh.vertices.foreach_set("co", points.astype(np.float32).ravel())
            mesh.update()
            shown = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
            out = shown.to_mesh(preserve_all_data_layers=True, depsgraph=bpy.context.evaluated_depsgraph_get())
            co = np.empty(len(out.vertices) * 3, np.float32)
            out.vertices.foreach_get("co", co)
            co = co.reshape(-1, 3)
            if not whole:
                shown.to_mesh_clear()
                return co
            polys = [tuple(p.vertices) for p in out.polygons]
            uv = np.empty(len(out.loops) * 2, np.float32)
            out.uv_layers[0].data.foreach_get("uv", uv)
            shown.to_mesh_clear()
            return co, polys, uv.reshape(-1, 4, 2)

        self.P, self.polys, self.uv = finer(cage, True)
        self.quads = np.array(self.polys)
        self.moves = {}
        for name, parts in EXPRESSIONS.items():
            delta = sum(pilot_body.target_delta(t, len(cage)) * w for t, w in parts.items())
            self.moves[name] = finer(cage + delta) - self.P
        bpy.data.objects.remove(obj)
        self.cage = cage
        self.landmarks()
        self.normals()
        self.fold()
        self.normals()
        self.tree = BVHTree.FromPolygons([Vector(p) for p in self.P.tolist()], self.polys)
        self.near = KDTree(len(self.P))
        for i, p in enumerate(self.P.tolist()):
            self.near.insert(p, i)
        self.near.balance()

    def marked(self, name):
        return self.cage[[i for i, m in enumerate(self.data["marks"]) if name in m]]

    def landmarks(self):
        self.eyes = {}
        for side in "lr":
            ball = self.marked("helper-%s-eye" % side)
            middle = ball.mean(0)
            self.eyes[side] = (Vector(middle.tolist()), float(np.linalg.norm(ball - middle, axis=1).max()) * 0.985)
        lips = self.marked("lips")
        self.ez = (self.eyes["l"][0].z + self.eyes["r"][0].z) / 2
        self.ex = (self.eyes["l"][0].x - self.eyes["r"][0].x) / 2
        self.mouth = Vector(lips.mean(0).tolist())
        self.mx = float(np.abs(lips[:, 0]).max())
        head = np.array([i for i, w in enumerate(self.data["weights"]) if w.get("head", 0) > 0.8 and "body" in self.data["marks"][i]])
        H = self.cage[head]
        self.top = float(H[:, 2].max())
        middle = H[np.abs(H[:, 0]) < 0.006]
        front = middle[(middle[:, 2] > self.mouth.z + 0.012) & (middle[:, 2] < self.ez)]
        self.nose = Vector(front[front[:, 1].argmin()].tolist())
        low = middle[(middle[:, 2] < self.mouth.z) & (middle[:, 1] < self.mouth.y + 0.03)]
        self.chin = float(low[:, 2].min())
        self.centre = Vector((0, float((H[:, 1].min() + H[:, 1].max()) / 2), self.ez + 0.02))
        self.s = (self.ez - self.chin) / 0.112        # the size of this face against a common one
        self.neck = self.data["joints"]["neck_01"][0].z

    def normals(self):
        P, Q = self.P, self.quads
        face = np.cross(P[Q[:, 2]] - P[Q[:, 0]], P[Q[:, 3]] - P[Q[:, 1]])
        N = np.zeros_like(P)
        for j in range(4):
            np.add.at(N, Q[:, j], face)
        self.N = N / (np.linalg.norm(N, axis=1, keepdims=True) + 1e-12)

    # Folds -----------------------------------------------------------------
    def folds(self):
        """All folds of this face as (points, half width, depth), points in (x, z) seen from the front, metres."""
        rng = random.Random(self.person["seed"])
        old, s, ez, ex, mz, mx = self.person["old"], self.s, self.ez, self.ex, self.mouth.z, self.mx
        out = []

        def add(points, half, depth):
            out.append(([(x * 1.0, z) for x, z in points], half * s, depth * s))

        for side in (1, -1):
            j = lambda q: q * (1 + rng.uniform(-0.12, 0.12))
            wing = 0.0165 * s
            # From the wing of the nose past the corner of the mouth.
            add([(side * wing, self.nose.z + 0.006 * s), (side * j(wing + 0.008 * s), self.nose.z - 0.004 * s), (side * j(mx + 0.007 * s), mz + 0.012 * s), (side * j(mx + 0.011 * s), mz - 0.004 * s), (side * j(mx + 0.009 * s), mz - 0.018 * s)], 0.0022, 0.0016 * (0.25 + 0.9 * old))
            add([(side * (mx + 0.001), mz - 0.001), (side * j(mx + 0.005 * s), mz - 0.012 * s), (side * j(mx + 0.003 * s), mz - 0.026 * s)], 0.0018, 0.0013 * old)
            for n in range(int(2 + 3 * old)):        # under the eye
                q = 0.0105 + 0.0040 * n
                add([(side * (ex + t * s), ez - (q + 0.0045 * math.cos(t * 80) + 0.0015 * n * t / 0.016) * s) for t in (-0.017, -0.010, -0.002, 0.007, 0.015 + 0.002 * n)], 0.0010 + 0.0003 * n, 0.0009 * old * rng.uniform(0.6, 1.1))
            for n in range(int(6 * old)):           # crow's feet
                a = (n - 2.2) * 0.30 + rng.uniform(-0.08, 0.08)
                reach = rng.uniform(0.014, 0.030)
                add([(side * (ex + (0.0195 + t * reach * math.cos(a)) * s), ez + (0.001 + t * reach * math.sin(a) - 0.004 * t * t) * s) for t in (0, 0.33, 0.66, 1)], 0.0008, 0.0008 * old * rng.uniform(0.6, 1.1))
            for n in range(int(4 * old)):           # hollows of the cheek
                x = ex + (0.012 + 0.0065 * n) * s
                add([(side * x, ez - 0.034 * s - 0.003 * n), (side * (x + 0.003), ez - 0.050 * s), (side * (x + 0.001), ez - 0.068 * s - 0.002 * n)], 0.0014, 0.0008 * old * rng.uniform(0.4, 1.0))
            add([(side * j(0.0055 * s), ez + 0.004 * s), (side * j(0.0072 * s), ez + 0.014 * s), (side * j(0.0062 * s), ez + rng.uniform(0.024, 0.032) * s)], 0.0014, 0.0014 * (0.35 * self.person["stern"] + 0.8 * old) * rng.uniform(0.7, 1.2))        # between the brows
            for n in range(1 + round(old)):          # the lid
                add([(side * (ex + t * s), ez + (0.0088 + 0.0035 * n - 40 * t * t * (0.5 if t < 0 else 0.8)) * s) for t in (-0.014, -0.007, 0, 0.007, 0.014, 0.018)], 0.0009, 0.0007 * (0.8 if n == 0 else old))
        for n in range(int(6 * old + 0.5)):          # forehead
            z = ez + (0.040 + 0.0082 * n) * s
            for _ in range(2):          # each in two pieces that do not quite meet
                a, b = sorted((rng.uniform(-0.050, 0.050), rng.uniform(-0.050, 0.050)))
                if b - a < 0.03:
                    a, b = -0.046, 0.044
                shift = rng.uniform(-0.0022, 0.0022)
                add([(x * s, z + (0.0030 * math.cos(x * 40) + 0.0012 * math.sin(x * 210 + n * 2) + shift) * s) for x in (a + (b - a) * t / 9 for t in range(10))], 0.0016, 0.0009 * old * rng.uniform(0.35, 1.15))
        for n in range(int(9 * old)):           # upper lip
            x = rng.uniform(-mx * 0.9, mx * 0.9)
            add([(x, mz + 0.006 * s), (x * 1.04, mz + 0.012 * s), (x * 1.10, mz + 0.018 * s)], 0.0006, 0.0005 * old)
        add([(-0.013 * s, mz - 0.0165 * s), (0, mz - 0.0135 * s), (0.013 * s, mz - 0.0165 * s)], 0.0024, 0.0014)
        for n in range(int(4 * old)):           # across the throat
            z = self.chin - (0.022 + 0.017 * n) * s
            add([(x, z - 3.0 * x * x + rng.uniform(-0.001, 0.001)) for x in (-0.045, -0.022, 0, 0.022, 0.045)], 0.0016, 0.0009 * old)
        return out

    def depth(self, P, fine):
        """Height of the skin over the plain mesh. Wide forms go into the mesh, narrow ones into the picture."""
        x, y, z = P[..., 0], P[..., 1], P[..., 2]
        front = step(-(y - self.centre.y), 0.012, 0.045)
        out = np.zeros(x.shape, np.float32)
        wobble = (noise3(P, 0.012, 3) - 0.5) * 0.0016, (noise3(P, 0.012, 7) - 0.5) * 0.0016
        for points, half, deep in self.folds():
            xs, zs = [p[0] for p in points], [p[1] for p in points]
            near = (x > min(xs) - 0.012) & (x < max(xs) + 0.012) & (z > min(zs) - 0.012) & (z < max(zs) + 0.012)
            if not near.any():
                continue
            a, b = x[near] + wobble[0][near], z[near] + wobble[1][near]
            d, along = np.full(a.shape, 9.0, np.float32), np.zeros(a.shape, np.float32)
            for n in range(len(points) - 1):
                (x0, z0), (x1, z1) = points[n], points[n + 1]
                dx, dz = x1 - x0, z1 - z0
                t = np.clip(((a - x0) * dx + (b - z0) * dz) / (dx * dx + dz * dz + 1e-12), 0, 1)
                e = np.hypot(a - x0 - dx * t, b - z0 - dz * t)
                closer = e < d
                d, along = np.where(closer, e, d), np.where(closer, (n + t) / (len(points) - 1), along)
            taper = np.sin(np.pi * np.clip(along, 0.03, 0.97)) ** 0.7
            w = half * (0.55 + 0.45 * taper) * (1.0 if fine else 2.2)
            groove = -np.exp(-(d / w) ** 2) + 0.42 * np.exp(-((d - 2.1 * w) / (1.1 * w)) ** 2)
            out[near] += groove * taper * deep * (1.0 if fine else 0.8) * front[near]
        if not fine:
            out += self.forms(P, front)
        return out

    def forms(self, P, front):
        """Bone, sinew and hollow, by the person's own numbers."""
        x, y, z = P[..., 0], P[..., 1], P[..., 2]
        ax, s, gaunt = np.abs(x), self.s, self.person["gaunt"]
        spot = lambda px, pz, sx, sz: np.exp(-((ax - px * s) / (sx * s)) ** 2 - ((z - pz) / (sz * s)) ** 2) * front
        out = -0.0032 * gaunt * spot(0.044, self.mouth.z + 0.014 * s, 0.013, 0.021)         # cheeks
        out -= 0.0030 * gaunt * np.exp(-((ax - 0.066 * s) / 0.012) ** 2 - ((z - self.ez - 0.026 * s) / 0.018) ** 2)         # temples
        out += 0.0016 * gaunt * spot(0.050, self.ez - 0.018 * s, 0.014, 0.007)
        out -= 0.0018 * gaunt * spot(self.ex / s - 0.004, self.ez + 0.0125 * s, 0.012, 0.0055)
        out += 0.0012 * self.person["old"] * spot(self.ex / s, self.ez - 0.0125 * s, 0.012, 0.0045)
        # The throat: two cords from behind the jaw to the breastbone, the apple between them.
        base, throat = self.neck - 0.015, self.chin - 0.004
        t = np.clip((throat - z) / max(throat - base, 1e-3), 0, 1.25)
        within = step(throat - z, 0.0, 0.03) * (1 - step(t, 1.05, 1.25)) * step(-(y - self.centre.y), -0.035, 0.01)
        cord = 0.050 * (1 - t) + 0.013 * t
        out += (0.0042 * gaunt * np.exp(-((ax - cord) / 0.0065) ** 2) - 0.0030 * gaunt * np.exp(-((ax - cord * 0.55) / 0.010) ** 2)) * within
        if self.person["macro"]["gender"] > 0.5:
            out += 0.0050 * (0.5 + 0.5 * gaunt) * np.exp(-(ax / 0.009) ** 2 - ((t - 0.42) / 0.16) ** 2) * within
        # Collar bones, breastbone and ribs under thin skin.
        chest = self.neck - 0.045
        bone = chest + 0.030 * step(ax, 0.02, 0.15)
        ahead = step(-self.N[..., 1] if self.N.shape == P.shape else -(y - self.centre.y), 0.05, 0.4)
        out += 0.0060 * gaunt * np.exp(-((z - bone) / 0.0075) ** 2) * step(ax, 0.008, 0.03) * (1 - step(ax, 0.13, 0.17)) * ahead
        out -= 0.0060 * gaunt * np.exp(-((z - bone - 0.021) / 0.012) ** 2) * step(ax, 0.03, 0.06) * (1 - step(ax, 0.11, 0.15)) * ahead
        rib = np.sin((z + 0.55 * ax * (ax > 0.02) - chest) / 0.0305 * 2 * np.pi)
        ribs = step(chest - 0.035 - z, 0, 0.03) * (1 - step(chest - z, 0.24, 0.30)) * step(ax, 0.012, 0.035) * (1 - step(ax, 0.12, 0.16))
        out += 0.0030 * gaunt * rib * ribs * ahead
        out -= 0.0030 * gaunt * np.exp(-(ax / 0.008) ** 2) * step(chest - z, 0, 0.02) * (1 - step(chest - z, 0.20, 0.30)) * ahead
        return out

    def fold(self):
        lift = self.depth(self.P, False)
        self.P = self.P + self.N * lift[:, None]

    # Pictures --------------------------------------------------------------
    def in_head_picture(self):
        u0, v0, u1, v1 = CROP
        return ((self.uv[..., 0] > u0) & (self.uv[..., 0] < u1) & (self.uv[..., 1] > v0) & (self.uv[..., 1] < v1)).all(1)

    def picture(self, which, size):
        """The point of the skin, its normal and its hollow behind every pixel."""
        u0, v0, u1, v1 = CROP
        place = np.zeros((size, size, 3), np.float32)
        facing = np.zeros((size, size, 3), np.float32)
        filled = np.zeros((size, size), bool)
        for q, uv in zip(self.quads[which], self.uv[which]):
            at = np.empty((4, 2))
            at[:, 0], at[:, 1] = (uv[:, 0] - u0) / (u1 - u0) * size - 0.5, (uv[:, 1] - v0) / (v1 - v0) * size - 0.5
            for tri in ((0, 1, 2), (0, 2, 3)):
                a, b, d = at[list(tri)]
                det = (b[0] - a[0]) * (d[1] - a[1]) - (d[0] - a[0]) * (b[1] - a[1])
                if abs(det) < 1e-9:
                    continue
                lo, hi = np.floor(np.minimum(np.minimum(a, b), d)).astype(int), np.ceil(np.maximum(np.maximum(a, b), d)).astype(int)
                lo, hi = np.maximum(lo, 0), np.minimum(hi, size - 1)
                gx, gy = np.meshgrid(np.arange(lo[0], hi[0] + 1), np.arange(lo[1], hi[1] + 1))
                s = ((gx - a[0]) * (d[1] - a[1]) - (d[0] - a[0]) * (gy - a[1])) / det
                t = ((b[0] - a[0]) * (gy - a[1]) - (gx - a[0]) * (b[1] - a[1])) / det
                inside = (s > -0.02) & (t > -0.02) & (s + t < 1.02)
                if not inside.any():
                    continue
                s, t, gx, gy = s[inside][:, None], t[inside][:, None], gx[inside], gy[inside]
                i, j, l = q[list(tri)]
                place[gy, gx] = self.P[i] * (1 - s - t) + self.P[j] * s + self.P[l] * t
                facing[gy, gx] = self.N[i] * (1 - s - t) + self.N[j] * s + self.N[l] * t
                filled[gy, gx] = True
        for _ in range(12):         # carry the edges outwards, so no seam shows
            grown = filled.copy()
            for axis, by in ((0, 1), (0, -1), (1, 1), (1, -1)):
                other = np.roll(filled, by, axis) & ~grown
                place[other], facing[other] = np.roll(place, by, axis)[other], np.roll(facing, by, axis)[other]
                grown |= other
            filled = grown
        return place, facing, filled


def blur(a, times):
    for _ in range(times):
        a = (a + np.roll(a, 1, 0) + np.roll(a, -1, 0) + np.roll(a, 1, 1) + np.roll(a, -1, 1)) / 5
    return a


def cells(P, size, seed):
    """Distance to the nearest of scattered points, for pores."""
    q = P / size + seed * 7.7
    base = np.floor(q)
    best = np.full(P.shape[:-1], 9.0, np.float32)
    for dx in (-1, 0, 1):
        for dy in (-1, 0, 1):
            for dz in (-1, 0, 1):
                cell = base + (dx, dy, dz)
                i = cell.astype(np.int64)
                h = i[..., 0] * 374761393 + i[..., 1] * 668265263 + i[..., 2] * 1274126177
                h = (h ^ (h >> 13)) * 1103515245
                spot = np.stack([(h >> 3) & 1023, (h >> 11) & 1023, (h >> 19) & 1023], -1) / 1023.0
                best = np.minimum(best, np.linalg.norm(cell + spot - q, axis=-1))
    return best


def paint(skin, name, folder, photo=None, size=2048):
    """Writes the pictures of the head. photo is a skin picture laid out like MakeHuman's; without it the colour is painted."""
    person = skin.person
    rng = np.random.default_rng(person["seed"])
    P, N, filled = skin.picture(skin.in_head_picture(), size)
    x, y, z = P[..., 0], P[..., 1], P[..., 2]
    ax, s, old, gaunt = np.abs(x), skin.s, person["old"], person["gaunt"]
    front = step(-(y - skin.centre.y), 0.0, 0.05)
    spot = lambda px, pz, sx, sz: np.exp(-((ax - px * s) / (sx * s)) ** 2 - ((z - pz) / (sz * s)) ** 2) * front

    folds = skin.depth(P, True)
    pores = cells(P, 0.0011, 1)
    coarse = np.clip(0.35 + spot(0, skin.nose.z, 0.02, 0.018) + 0.8 * spot(0.026, skin.nose.z + 0.006, 0.016, 0.018) + 0.4 * spot(0, skin.ez + 0.05, 0.05, 0.03), 0, 1.3)
    height = folds.copy()
    height -= 0.000085 * coarse * (1 - step(pores, 0.10, 0.42))
    height += 0.00010 * (0.5 + old) * (noise3(P * (1, 1, 2.2), 0.0016, 5) - 0.5) + 0.00013 * old * (noise3(P, 0.0042, 6) - 0.5)
    # Old skin is crossed by fine lines.
    lines = np.abs(noise3(P * (1.0, 1.0, 3.0), 0.0040, 11) - 0.5) + np.abs(noise3(P * (2.6, 1.0, 1.0), 0.0040, 12) - 0.5)
    height -= 0.00006 * old * (1 - step(lines, 0.02, 0.16))

    # Colour ---------------------------------------------------------------
    tone = np.array(person["skin"], np.float32)
    if photo is not None:
        color = photograph(photo, size) * np.array(person.get("tint", (1, 1, 1)))
    else:
        broad, middle, small = noise3(P, 0.030, 1), noise3(P, 0.009, 2), noise3(P, 0.0028, 3)
        color = np.ones(P.shape, np.float32) * tone
        color *= (0.80 + 0.26 * broad + 0.16 * middle)[..., None] * (0.93 + 0.14 * small)[..., None]
        red = 0.55 * spot(0.036, skin.ez - 0.034 * s, 0.022, 0.020) + 0.8 * spot(0, skin.nose.z, 0.014, 0.014) + 0.35 * spot(0, skin.chin + 0.018, 0.02, 0.012) + 0.6 * step(ax, 0.070 * s, 0.082 * s) * (z < skin.ez + 0.03) + 0.35 * (noise3(P, 0.016, 4) - 0.35)
        color *= 1 - np.clip(red, 0, 1)[..., None] * np.array((-0.05, 0.30, 0.36))
        color *= 1 + 0.10 * spot(0, skin.ez + 0.055 * s, 0.05, 0.03)[..., None] * np.array((1, 0.9, 0.5))
        # Broken veins on nose and cheeks.
        vein = np.abs(noise3(P, 0.0052, 21) - 0.5) + 0.5 * np.abs(noise3(P, 0.0021, 22) - 0.5)
        color *= 1 - (0.5 * old + 0.1) * (np.clip(red, 0, 1) * (1 - step(vein, 0.01, 0.06)))[..., None] * np.array((0.05, 0.45, 0.40))
        socket = np.exp(-((ax - skin.ex) / (0.020 * s)) ** 2 - ((z - skin.ez) / (0.014 * s)) ** 2) * front
        color *= 1 - (0.30 + 0.35 * gaunt) * socket[..., None] * np.array((0.55, 0.85, 0.80))
        color *= 1 - 0.25 * gaunt * spot(0.046, skin.mouth.z + 0.014 * s, 0.016, 0.024)[..., None] * np.array((0.8, 0.9, 0.9))
        lipz = np.where(z > skin.mouth.z, (z - skin.mouth.z) / (0.0075 * s), (skin.mouth.z - z) / (0.0085 * s))
        lips = (1 - step((ax / (skin.mx * 0.97)) ** 2.2 + lipz ** 2, 0.45, 1.15)) * front
        color = color * (1 - 0.62 * lips[..., None]) + 0.62 * lips[..., None] * np.array(person.get("lips", (0.30, 0.145, 0.12))) * (0.8 + 0.4 * small)[..., None]
    for _ in range(int(110 * old)):         # spots of age, on the crown most of all
        p = skin.P[rng.integers(len(skin.P))]
        if p[2] < skin.chin:
            continue
        r = rng.uniform(0.0008, 0.0034) * (1.5 if p[2] > skin.ez + 0.04 else 1)
        d = np.linalg.norm((P - p) * (1, 1, rng.uniform(0.7, 1.3)), axis=-1) + (noise3(P, 0.003, 31) - 0.5) * r * 0.9 if r > 0.002 else np.linalg.norm(P - p, axis=-1)
        color *= 1 - (rng.uniform(0.18, 0.45) * (1 - step(d, r * 0.55, r * 1.1)))[..., None] * np.array((0.75, 0.9, 1.0))
    hollow = np.clip((blur(folds, 14) - folds) / 0.0006, 0, 1)
    color *= 1 - 0.55 * hollow[..., None] * np.array((0.75, 0.95, 1.0))
    seam = np.exp(-((z - skin.mouth.z) / (0.0014 * s)) ** 2) * (1 - step(ax, skin.mx * 0.85, skin.mx * 1.02)) * front
    color *= 1 - 0.55 * seam[..., None]
    if photo is not None:       # the photograph has a line of teeth there
        seam = np.clip(1.6 * np.exp(-((z - skin.mouth.z) / (0.0030 * s)) ** 2), 0, 1) * (1 - step(ax, skin.mx * 0.85, skin.mx * 1.05)) * front
        color = color * (1 - 0.92 * seam[..., None]) + 0.92 * seam[..., None] * np.array((0.085, 0.030, 0.024))
    grime = step(noise3(P, 0.020, 41) * 0.6 + noise3(P, 0.006, 42) * 0.4, 0.52, 0.78) * person["dirt"]
    color = color * (1 - 0.45 * grime[..., None]) + 0.45 * grime[..., None] * np.array((0.10, 0.075, 0.055))
    # Short hair in the skin: shaved scalp, stubble.
    growth = person["scalp"](skin, P, N) if "scalp" in person else np.zeros(x.shape)
    chin = (step(z, skin.chin - 0.03, skin.chin + 0.01) * (1 - step(z, skin.mouth.z + 0.002, skin.mouth.z + 0.022)) * step(-(y - skin.centre.y), 0.005, 0.03)) * (1 if person["macro"]["gender"] > 0.5 else 0)
    dots = 1 - step(cells(P, 0.00095, 9), 0.18, 0.42)
    stubble = np.clip(growth + chin * person["stubble"], 0, 1)
    cover = np.maximum(stubble * (0.30 + 0.55 * dots), growth * (0.72 + 0.2 * dots) * person.get("scalp_density", 1))
    hair = np.array(person["hair"])
    color = color * (1 - cover[..., None]) + cover[..., None] * (hair * 0.75 + tone * 0.10)
    height += stubble * dots * 0.00005

    rough = 0.52 - 0.13 * coarse + 0.12 * (noise3(P, 0.007, 51) - 0.5) + 0.10 * old * (noise3(P, 0.018, 52) - 0.4) + 0.12 * stubble + 0.15 * grime + 0.10 * hollow

    # Slopes in metres per metre, so the shader needs no scale.
    du, dv = np.roll(P, -1, 1) - np.roll(P, 1, 1), np.roll(P, -1, 0) - np.roll(P, 1, 0)
    lu, lv = np.linalg.norm(du, axis=-1), np.linalg.norm(dv, axis=-1)
    good = (lu > 1e-6) & (lv > 1e-6) & (lu < 0.004) & (lv < 0.004)
    sx = np.where(good, (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / np.maximum(lu, 1e-6), 0)
    sy = np.where(good, (np.roll(height, -1, 0) - np.roll(height, 1, 0)) / np.maximum(lv, 1e-6), 0)
    normal = np.stack([-np.clip(sx, -2, 2), -np.clip(sy, -2, 2), np.ones_like(sx)], -1)
    normal /= np.linalg.norm(normal, axis=-1, keepdims=True)

    base = folder + "/" + name
    save(base + ".jpg", np.where(filled[..., None], color, tone), True)
    save(base + "Normal.png", normal * 0.5 + 0.5)
    save(base + "Mask.jpg", np.stack([np.clip(rough, 0, 1), 1 - 0.75 * hollow, 0 * rough], -1))


def photograph(path, size):
    image = bpy.data.images.load(path)
    w, h = image.size
    pixels = np.empty(w * h * image.channels, np.float32)
    image.pixels.foreach_get(pixels)
    pixels = pixels.reshape(h, w, image.channels)[..., :3]
    u0, v0, u1, v1 = CROP
    gx, gy = np.meshgrid((u0 + (np.arange(size) + 0.5) / size * (u1 - u0)) * w - 0.5, (v0 + (np.arange(size) + 0.5) / size * (v1 - v0)) * h - 0.5)
    ix, iy = np.clip(gx.astype(int), 0, w - 2), np.clip(gy.astype(int), 0, h - 2)
    fx, fy = (gx - ix)[..., None], (gy - iy)[..., None]
    out = (pixels[iy, ix] * (1 - fx) + pixels[iy, ix + 1] * fx) * (1 - fy) + (pixels[iy + 1, ix] * (1 - fx) + pixels[iy + 1, ix + 1] * fx) * fy
    bpy.data.images.remove(image)
    return np.where(out <= 0.04045, out / 12.92, ((out + 0.055) / 1.055) ** 2.4)


def save(path, pixels, linear=False):
    pixels = np.clip(pixels, 0, 1)
    if linear:
        pixels = np.where(pixels <= 0.0031308, pixels * 12.92, 1.055 * np.clip(pixels, 1e-6, 1) ** (1 / 2.4) - 0.055)
    h, w = pixels.shape[:2]
    image = bpy.data.images.new("painted", w, h, alpha=pixels.shape[2] == 4)
    if pixels.shape[2] == 3:
        pixels = np.concatenate([pixels, np.ones((h, w, 1))], 2)
    image.pixels.foreach_set(pixels.astype(np.float32).ravel())
    image.filepath_raw = path
    image.file_format = "PNG" if path.endswith("png") else "JPEG"
    image.save(quality=93)
    bpy.data.images.remove(image)


# Parts ---------------------------------------------------------------------
def moves(obj, deltas):
    """deltas: expression -> array of how far every vertex goes."""
    for name, d in deltas.items():
        layer = obj.data.attributes.new("move_" + name, "FLOAT_VECTOR", "POINT")
        layer.data.foreach_set("vector", np.asarray(d, np.float32).ravel())


def skin_mesh(skin, keep, head_mat, body_mat):
    """The skin where keep(points, face) says it shows."""
    inside = skin.in_head_picture()
    middles = skin.P[skin.quads].mean(1)
    faces = [n for n in range(len(skin.polys)) if keep(middles[n], n)]
    used = np.unique(skin.quads[faces])
    index = np.full(len(skin.P), -1)
    index[used] = np.arange(len(used))
    obj = c.mesh_object("skin", skin.P[used].tolist(), [tuple(index[skin.quads[n]].tolist()) for n in faces], head_mat)
    obj.data.materials.append(body_mat)
    layer = obj.data.uv_layers.new(name="UV").data
    u0, v0, u1, v1 = CROP
    for poly, n in zip(obj.data.polygons, faces):
        poly.material_index = 0 if inside[n] else 1
        for loop, (u, v) in zip(poly.loop_indices, skin.uv[n].tolist()):
            layer[loop].uv = ((u - u0) / (u1 - u0), (v - v0) / (v1 - v0)) if inside[n] else (u, v)
    k.paint(obj, [1.0] * len(used))
    moves(obj, {name: d[used] for name, d in skin.moves.items()})
    return obj, used


def eye(skin, side, mat):
    centre, radius = skin.eyes[side]
    rows, turns = 26, 32
    verts, uvs = [], []
    for r in range(rows + 1):
        t = r / rows
        a = math.pi * t ** 1.35         # finer in front
        bulge = 1 + 0.055 * (1 - smooth(math.degrees(a), 15, 27))
        for n in range(turns):
            b = 2 * math.pi * n / turns
            d = Vector((math.sin(a) * math.cos(b), -math.cos(a), math.sin(a) * math.sin(b)))
            verts.append(centre + d * radius * bulge)
            uvs.append((0.5 + 0.5 * a / math.pi * 1.6 * math.cos(b), 0.5 + 0.5 * a / math.pi * 1.6 * math.sin(b)))
    faces = [(r * turns + n, (r + 1) * turns + n, (r + 1) * turns + (n + 1) % turns, r * turns + (n + 1) % turns) for r in range(rows) for n in range(turns)]
    faces = [tuple(reversed(f)) for f in faces]
    obj = c.mesh_object("eye_" + side, verts, faces, mat)
    layer = obj.data.uv_layers.new(name="UV").data
    for loop in obj.data.loops:
        layer[loop.index].uv = uvs[loop.vertex_index]
    k.paint(obj, [1.0] * len(obj.data.vertices))
    for v in obj.data.vertices:         # the lids throw a shadow on it
        q = (v.co - centre) / radius
        obj.data.color_attributes["Col"].data[v.index].color = (0.35 + 0.65 * smooth(0.62 - q.z, 0.0, 0.32) * smooth(0.80 - abs(q.x), 0, 0.25), 1, 0, 1)
    return obj


GAZE = 7 / 180 * 1.6         # the ball sits a little high between the lids: the iris is painted this much lower


def eye_picture(path, person, size=512):
    rng = np.random.default_rng(person["seed"] + 1)
    g = (np.arange(size) + 0.5) / size * 2 - 1
    x, y = np.meshgrid(g, g)
    y = y + GAZE
    r = np.hypot(x, y) / 1.6 * 180 * 1.32        # degrees from the middle of the pupil; the ball of the mesh is larger than a real one, the iris must not be
    a = np.arctan2(y, x)
    Q = np.stack([x, y, np.zeros_like(x)], -1)
    white = np.ones(x.shape + (3,)) * np.array((0.50, 0.45, 0.39)) * (0.9 + 0.2 * noise3(Q, 0.25, 1))[..., None]
    vein = np.abs(noise3(np.stack([np.cos(a) * 6, np.sin(a) * 6, r / 60], -1), 0.9, 3) - 0.5 + 0.25 * (noise3(Q, 0.05, 4) - 0.5))
    white *= 1 - (0.55 * (1 - step(vein, 0.01, 0.05)) * step(r, 34, 60))[..., None] * np.array((0.15, 0.75, 0.75))
    white *= 1 - (0.35 * step(r, 45, 80))[..., None] * np.array((0.2, 0.8, 0.8))
    fibre = noise3(np.stack([np.cos(a) * 22, np.sin(a) * 22, r / 40], -1), 1.0, 5) * 0.6 + noise3(np.stack([np.cos(a) * 60, np.sin(a) * 60, r / 30], -1), 1.0, 6) * 0.4
    colour = np.array(person["eyes"])
    iris = colour * (0.45 + 1.25 * fibre)[..., None] * (0.75 + 0.9 * np.exp(-((r - 14) / 5) ** 2))[..., None]
    ring = np.exp(-((r - 27) / 3.2) ** 2)
    iris *= 1 - 0.85 * ring[..., None]
    out = white * step(r, 25.5, 30)[..., None] + iris * (1 - step(r, 25.5, 30))[..., None]
    out = out * step(r, 8.6, 10.2)[..., None] + 0.004
    save(path, out, True)


def lashes(skin, hair, side):
    """Single lashes along the edges of the lids, from where MakeHuman's lash strips begin."""
    centre, radius = skin.eyes[side]
    rng = random.Random(5)
    for row in "12":
        ids = [i for i, m in enumerate(skin.data["marks"]) if "helper-%s-eyelashes-%s" % (side, row) in m]
        points = [Vector(skin.cage[i].tolist()) for i in ids]
        if not points:
            continue
        reach = sorted((p - centre).length for p in points)
        edge = sorted((p for p in points if (p - centre).length < reach[len(reach) // 2]), key=lambda p: p.x)
        up = 1 if sum(p.z for p in points) / len(points) > centre.z - radius * 0.12 else -1
        count, long = (90, 0.0085) if up > 0 else (42, 0.0042)
        for _ in range(count):
            t = rng.random() * (len(edge) - 1)
            i = min(int(t), len(edge) - 2)
            p = edge[i].lerp(edge[i + 1], t - i)
            aside = (p.x - centre.x) / radius
            out = Vector((aside * 0.9 + rng.gauss(0, 0.12), -1, up * 0.25)).normalized()
            size = long * skin.s * rng.uniform(0.65, 1.1) * (1 + 0.25 * aside * (1 if side == "l" else -1))
            path = [p + out * size * q * (1 - 0.25 * q) + UP * up * size * 0.55 * q * q for q in (0, 0.3, 0.6, 0.85, 1.0)]
            hair.strip(path, 0.0011 * skin.s, Vector((0, -0.3, up)), "wisp", rng.uniform(0.5, 1.0), 0.05, 0.95, p)


def lash_strips(skin, side, mat):
    """The lash strips MakeHuman provides, in the texture of single hairs."""
    marks, data = "helper-%s-eyelashes-" % side, skin.data
    faces = [f for f in data["faces"] if any(all(marks + n in data["marks"][i] for i in f) for n in "12")]
    used = sorted({i for f in faces for i in f})
    index = {i: n for n, i in enumerate(used)}
    obj = c.mesh_object("lashes", [data["points"][i] for i in used], [tuple(index[i] for i in f) for f in faces], mat)
    centre, radius = skin.eyes[side]
    layer = obj.data.uv_layers.new(name="UV").data
    for loop in obj.data.loops:
        p = obj.data.vertices[loop.vertex_index].co
        out = ((p - centre).length - radius) / 0.009
        layer[loop.index].uv = ((p.x - centre.x) / 0.012 * 0.25 % 1, 0.45 - 0.42 * min(1, max(0, out)))
    k.paint(obj, [1.0] * len(used))
    count = len(skin.cage)
    moves(obj, {name: sum(pilot_body.target_delta(t, count) * w for t, w in parts.items())[used] for name, parts in EXPRESSIONS.items()})
    return obj


def teeth(skin, mat, gum):
    """Two rows, uneven, some worn down."""
    rng = random.Random(skin.person["seed"] + 3)
    parts = []
    s, middle = skin.s, skin.mouth
    lost = skin.person.get("lost_teeth", ())
    for row, sign in (("upper", 1), ("lower", -1)):
        arch, deep = 0.0245 * s, 0.036 * s
        x = 0.0
        at = []
        for n, w in enumerate((8.4, 6.6, 7.6, 7.0, 6.8, 9.5) if sign > 0 else (5.4, 5.9, 6.8, 7.0, 7.0, 10)):
            at.append((n, x + w / 2000 * s, w / 1000 * s))
            x += w / 1000 * s
        for side in (1, -1):
            for n, along, w in at:
                if (row[0], side * (n + 1)) in lost:
                    continue
                a = along / 0.030 / s
                p = Vector((side * arch * math.sin(min(a, 1.5)), middle.y + 0.0185 * s + deep * (1 - math.cos(min(a, 1.45))), middle.z + (0.0052 if sign > 0 else -0.0092) * s + 0.0008))
                out = Vector((side * math.sin(a * 0.9), -math.cos(a * 0.9), 0))
                aside = Vector((-out.y, out.x, 0))
                tall = (0.0098 if n < 3 else 0.0080) * s * rng.uniform(0.86, 1.05)
                twist = rng.uniform(-0.18, 0.18)
                rings = []
                for t, q, thick in ((0, 0.72, 0.0034), (0.35, 0.95, 0.0036), (0.8, 1.0, 0.0028), (1.0, 0.86, 0.0014)):
                    mid = p + UP * (-sign * tall * (t - 0.5)) + aside * twist * 0.002 * t
                    rings.append([mid + (aside + out * twist) * (w * 0.49 * q * math.cos(b)) + out * (thick * s * math.sin(b)) for b in (2 * math.pi * i / 10 for i in range(10))])
                parts.append(c.loft("tooth", rings, mat))
        parts.append(c.loft("gum", [[Vector((arch * 1.02 * math.sin(a), middle.y + 0.0190 * s + deep * (1 - math.cos(a)), middle.z + sign * 0.0100 * s)) + Vector((math.sin(a), -math.cos(a), 0)) * 0.0042 * s * math.cos(b) + UP * 0.0050 * s * math.sin(b) for b in (2 * math.pi * i / 8 for i in range(8))] for a in (-1.4 + 2.8 * m / 16 for m in range(17))], gum))
    obj = c.join("teeth", parts)
    k.paint(obj, [1.0] * len(obj.data.vertices))
    for v in obj.data.vertices:
        obj.data.color_attributes["Col"].data[v.index].color = (0.45 * smooth(middle.y + 0.034 * s - v.co.y, 0, 0.024 * s), 1, 0, 1)
    # The lower row goes with the jaw.
    low = skin.cage[[i for i, m in enumerate(skin.data["marks"]) if "helper-lower-teeth" in m]]
    count = len(skin.cage)
    ids = [i for i, m in enumerate(skin.data["marks"]) if "helper-lower-teeth" in m]
    deltas = {}
    for name, targets in EXPRESSIONS.items():
        d = sum(pilot_body.target_delta(t, count) * w for t, w in targets.items())[ids].mean(0)
        deltas[name] = [d if v.co.z < middle.z + 0.0008 else (0, 0, 0) for v in obj.data.vertices]
    moves(obj, deltas)
    return obj


# Hair ----------------------------------------------------------------------
KINDS = {"lock": (0, 1, 2), "thin": (3, 4, 5), "wisp": (6, 7)}       # columns of the picture Hairs.png


def hairs_picture(path, wide=1024, high=1024):
    """Eight columns of single hairs, roots at the top: three full locks, three thin ones, two of a few stray hairs."""
    rng = np.random.default_rng(3)
    alpha, shade = np.zeros((high, wide), np.float32), np.full((high, wide), 0.5, np.float32)
    column = wide // 8
    t = np.linspace(0, 1, high)
    for n in range(8):
        count, close = ((95, 0.62), (80, 0.5), (105, 0.72), (38, 0.35), (30, 0.2), (24, 0.5), (9, 0.1), (6, 0.0))[n]
        for h in range(count):
            root = rng.uniform(-0.44, 0.44)
            tip = root * (1 - close) + rng.normal(0, 0.05)
            ends = rng.uniform(0.62, 0.985) if rng.random() < 0.8 else rng.uniform(0.35, 0.7)
            wave = rng.uniform(0.004, 0.022) * np.sin(t * rng.uniform(4, 11) + rng.uniform(0, 6)) * t
            at = (n + 0.5 + root + (tip - root) * t ** 1.5 + wave) * column
            half = rng.uniform(0.55, 1.05)
            tone = rng.uniform(0.25, 1.0)
            begin = rng.uniform(0, 0.085)       # roots do not stand in a row
            for row in range(int(begin * high), int(ends * high)):
                w = half * min(1, (ends - t[row]) / 0.12 + 0.25)
                lo, hi = int(max(n * column + 1, at[row] - 2)), int(min((n + 1) * column - 2, at[row] + 3))
                cols = np.arange(lo, hi + 1)
                a = np.clip(w + 0.5 - np.abs(cols + 0.5 - at[row]), 0, 1)
                shade[row, cols] = shade[row, cols] * (1 - a) + tone * a
                alpha[row, cols] = np.maximum(alpha[row, cols], a)
    for _ in range(6):          # colour under the clear parts too, for the smaller sizes of the picture
        shade = np.where(alpha > 0.02, shade, blur(shade, 1))
    save(path, np.stack([shade, shade, shade, alpha], -1)[::-1])


class Hair:
    """Collects narrow strips of hair, each a few millimetres wide, and makes one object of them."""

    def __init__(self, skin, seed):
        self.skin, self.rng = skin, random.Random(seed)
        self.verts, self.faces, self.uvs, self.tone, self.roots = [], [], [], [], []

    def strip(self, points, half, normal, kind="lock", shade=1.0, begin=0.0, end=1.0, root=None):
        column = self.rng.choice(KINDS[kind])
        flip = self.rng.random() < 0.5
        start, last = len(self.verts), len(points) - 1
        for i, q in enumerate(points):
            ahead = (points[min(i + 1, last)] - points[max(i - 1, 0)]).normalized()
            out = normal[i] if isinstance(normal, list) else normal
            side = ahead.cross(out)
            side = side.normalized() if side.length > 1e-4 else Vector((1, 0, 0))
            w = half(i / last) if callable(half) else half
            v = 1 - (begin + (end - begin) * i / last)
            for e, u in ((-1, 0.02), (1, 0.98)):
                self.verts.append(q + side * w * e)
                self.uvs.append(((column + (1 - u if flip else u)) / 8, v))
                self.tone.append(shade)
                self.roots.append(root or points[0])
        for i in range(last):
            a = start + i * 2
            self.faces.append((a, a + 1, a + 3, a + 2))

    def make(self, name, mat):
        obj = c.mesh_object(name, self.verts, self.faces, mat)
        layer = obj.data.uv_layers.new(name="UV").data
        for loop in obj.data.loops:
            layer[loop.index].uv = self.uvs[loop.vertex_index]
        k.paint(obj, [1.0] * len(self.verts))
        obj.data.color_attributes["Col"].data.foreach_set("color", [x for s in self.tone for x in (s, 1, 0, 1)])
        known = {}
        ids = []
        for q in self.roots:
            key = tuple(q)
            if key not in known:
                known[key] = self.skin.near.find(q)[1]
            ids.append(known[key])
        moves(obj, {name: d[ids] for name, d in self.skin.moves.items()})
        return obj

    def on_skin(self, q, lift=0.0):
        """The point of the head in the direction of q, and the way out from there."""
        middle = self.skin.centre
        d = (q - middle).normalized()
        hit = self.skin.tree.ray_cast(middle + d * 0.4, -d)
        return (hit[0] if hit[0] else q) + d * lift, d

    def roots_where(self, density, count, low=None):
        """Scattered points of the skin, where density(point, normal) is high."""
        skin, rng, out, tries = self.skin, self.rng, [], 0
        head = getattr(skin, "head_quads", None)
        if head is None:
            middles = skin.P[skin.quads].mean(1)
            head = skin.head_quads = np.nonzero((middles[:, 2] > skin.chin - 0.05) & skin.in_head_picture())[0]
            area = np.linalg.norm(np.cross(skin.P[skin.quads[head, 2]] - skin.P[skin.quads[head, 0]], skin.P[skin.quads[head, 3]] - skin.P[skin.quads[head, 1]]), axis=1)
            skin.head_share = np.cumsum(area) / area.sum()
        while len(out) < count and tries < count * 400:
            tries += 1
            f = head[int(np.searchsorted(skin.head_share, rng.random()))]
            a, b = rng.random(), rng.random()
            q = skin.quads[f]
            p = (skin.P[q[0]] * (1 - a) + skin.P[q[1]] * a) * (1 - b) + (skin.P[q[3]] * (1 - a) + skin.P[q[2]] * a) * b
            n = skin.N[q].mean(0)
            p, n = Vector(p.tolist()), Vector(n.tolist()).normalized()
            if rng.random() < density(p, n):
                out.append((p, n))
        return out
