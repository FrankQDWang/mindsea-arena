"""Builds one of the cultivators in people.py: body, head, hair, what they wear, bones, clips and expressions.

Run: blender --background --python-exit-code 1 --python ArtSource/person.py -- <output.fbx> <Name> pictures=<dir> [photos=<dir>] [cache=<dir>] [preview=<dir>] [nopaint]
Needs the MPFB add-on (see docs/art.md), so do not pass --factory-startup. photos is where the skin packs of MakeHuman are unpacked.
Blender space: Z up, the character faces -Y. Units are metres.
"""
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c  # noqa: E402
import people  # noqa: E402
import person_hair  # noqa: E402
import person_head as heads  # noqa: E402
import pilot_body  # noqa: E402
import pilot_clothes as k  # noqa: E402
import pilot_motion  # noqa: E402

args = sys.argv[sys.argv.index("--") + 1:]
OUTPUT, NAME = os.path.abspath(args[0]), args[1]
ME = people.PEOPLE[NAME]
option = {a.split("=")[0]: os.path.abspath(a.split("=")[1]) for a in args if "=" in a}
if "cache" in option:
    k.CACHE = os.path.join(option["cache"], NAME)
    os.makedirs(k.CACHE, exist_ok=True)
for old in list(bpy.data.objects):
    bpy.data.objects.remove(old)
random.seed(5)
rng = random.Random(ME["seed"])
FRONT, UP = k.FRONT, k.UP

data = pilot_body.make_body(ME)
body = k.Body(data)
J = body.joints
WAIST, NECK = body.waist, J["neck_01"][0].z
SHOULDER = J["upperarm_l"][0].z
parts = []      # (object, weights: point, index -> {bone: weight})


def part(obj, weights):
    if "Col" not in obj.data.color_attributes:
        k.paint(obj, [1.0] * len(obj.data.vertices))
    if not obj.data.uv_layers:
        box_uv(obj)
    parts.append((obj, weights))
    return obj


def box_uv(obj):
    """For small solid things: lay the pattern on from the side each face looks to."""
    layer = obj.data.uv_layers.new(name="UV").data
    for poly in obj.data.polygons:
        n = [abs(x) for x in poly.normal]
        a, b = ((1, 2), (0, 2), (0, 1))[n.index(max(n))]
        for i in poly.loop_indices:
            p = obj.data.vertices[obj.data.loops[i].vertex_index].co
            layer[i].uv = (p[a], p[b])


def tree_of(obj):
    points = np.empty(len(obj.data.vertices) * 3, np.float32)
    obj.data.vertices.foreach_get("co", points)
    corners = np.empty(len(obj.data.loops), np.int32)
    obj.data.loops.foreach_get("vertex_index", corners)
    starts = np.empty(len(obj.data.polygons), np.int32)
    obj.data.polygons.foreach_get("loop_start", starts)
    corners = corners.tolist()
    ends = starts.tolist()[1:] + [len(corners)]
    return BVHTree.FromPolygons(points.reshape(-1, 3).tolist(), [corners[a:b] for a, b in zip(starts.tolist(), ends)])


def lerp01(value, lo, hi):
    return min(1.0, max(0.0, (value - lo) / (hi - lo)))


def only(bone):
    return lambda p, i: {bone: 1.0}


def like_body(p, i=None):
    """The weights of the skin nearest to a point."""
    at, _, face, _ = body.tree.find_nearest(p)
    near = body.faces[face]
    total, out = 0, {}
    for j in near:
        w = 1 / ((body.points[j] - at).length + 1e-4)
        total += w
        for bone, x in body.weights[j].items():
            out[bone] = out.get(bone, 0) + x * w
    return {bone: x / total for bone, x in out.items()}


# Skirt bones: eight chains round the hips, three bones each.
CHAINS = 8
SKIRT_Z = (WAIST - 0.03, 0.74, 0.44, 0.10)


def skirt_place(j, level):
    a = FRONT + 2 * math.pi * j / CHAINS
    z = SKIRT_Z[level]
    r = (0.15, 0.22, 0.28, 0.34)[level]
    return Vector((r * math.cos(a), 0.012 + r * 0.9 * math.sin(a), z))


def skirt_weights(p, i=None):
    turn = ((math.atan2(p.y - 0.012, p.x) - FRONT) / (2 * math.pi) * CHAINS) % CHAINS
    j, f = int(turn), turn - int(turn)
    f = f * f * (3 - 2 * f)
    down = lerp01(SKIRT_Z[0] + 0.05 - p.z, 0.0, 0.16)
    level = [0, 0, 0]
    mid = [(a + b) / 2 for a, b in zip(SKIRT_Z, SKIRT_Z[1:])]
    if p.z >= mid[0]:
        level[0] = 1
    elif p.z <= mid[2]:
        level[2] = 1
    else:
        n = 0 if p.z >= mid[1] else 1
        t = (mid[n] - p.z) / (mid[n] - mid[n + 1])
        level[n], level[n + 1] = 1 - t, t
    out = {"hips": 1 - down}
    for chain, share in ((j, 1 - f), ((j + 1) % CHAINS, f)):
        for n in range(3):
            if level[n] * share * down > 0.003:
                out["skirt_%d%s" % (chain, "abc"[n])] = level[n] * share * down
    return out


def share(i, *bones):
    return sum(body.weights[i].get(b, 0) for b in bones)


def loosen(obj, times, keep):
    """Smooths muscles away, the way a layer of cloth bridges hollows."""
    links = [[] for _ in obj.data.vertices]
    for e in obj.data.edges:
        a, b = e.vertices
        links[a].append(b)
        links[b].append(a)
    points = [v.co.copy() for v in obj.data.vertices]
    normals = [v.normal.copy() for v in obj.data.vertices]
    held = [keep(p) for p in points]
    for _ in range(times):
        mean = [sum((points[j] for j in l), Vector()) / len(l) if l else points[i] for i, l in enumerate(links)]
        points = [p if h else p + (m - p) * 0.6 + n * max(0, (p - m).dot(n)) * 0.5 for p, m, h, n in zip(points, mean, held, normals)]
    for v, p in zip(obj.data.vertices, points):
        v.co = p


# Head ----------------------------------------------------------------------
skin = heads.Skin(ME, data)
barber = person_hair.Barber(skin, ME)
ME["scalp"] = person_hair.growth(barber, ME)
if "nopaint" not in args:
    photo = next((os.path.join(d, ME["photo"]) for d, _, files in os.walk(option["photos"]) if ME["photo"] in files), None) if "photos" in option else None
    heads.paint(skin, NAME + "Skin", option["pictures"], photo)
    heads.eye_picture(os.path.join(option["pictures"], NAME + "Eye.jpg"), ME)
HEAD_SKIN = c.material(NAME + "Skin", (0.4, 0.27, 0.2), 0.5)
BODY_SKIN = c.material(NAME + "Body", (0.4, 0.27, 0.2), 0.55)
HAIR = c.material(NAME + "Hair", ME["hair"], 0.5)
HEAD = only("head")
CROWN = barber.crown
HAIR_BONES = [CROWN + Vector((0, 0.05, 0.0)), Vector((0, CROWN.y + 0.17, CROWN.z - 0.24)), Vector((0, CROWN.y + 0.185, CROWN.z - 0.46)), Vector((0, CROWN.y + 0.17, CROWN.z - 0.70))]
CAPE_BONES = {}


def hair_weights(p, i=None):
    if p.y < skin.centre.y + 0.05:
        return {"head": 1}
    t = lerp01(HAIR_BONES[0].z - 0.12 - p.z, 0, 0.14)
    low = lerp01(HAIR_BONES[1].z + 0.05 - p.z, 0, 0.12)
    return {"head": 1 - t, "hair_1": t * (1 - low), "hair_2": t * low}


def make_head():
    for side in "lr":
        part(heads.eye(skin, side, c.material(NAME + "Eye", (0.3, 0.3, 0.3), 0.1)), only("eye_" + side))
    lash = heads.Hair(skin, 3)
    for side in "lr":
        heads.lashes(skin, lash, side)
    part(lash.make("lashes", c.material("Lash", (0.01, 0.008, 0.007), 0.6)), HEAD)
    part(heads.teeth(skin, c.material("Tooth", (0.45, 0.40, 0.30), 0.25), c.material("Gum", (0.25, 0.07, 0.06), 0.3)), HEAD)
    person_hair.STYLES[ME["style"]](barber)
    part(barber.head.make("hair", HAIR), hair_weights)


def band(name, points, normals, half, mat, thickness=0.006, worn=False):
    """A strip like pilot_clothes.band, but with its pattern in metres across as well."""
    obj = k.band(name, points, normals, half, mat, thickness, worn)
    layer = obj.data.uv_layers.active.data
    spots = np.empty(len(layer) * 2, np.float32)
    layer.foreach_get("uv", spots)
    spots[1::2] *= 2 * half
    layer.foreach_set("uv", spots)
    return obj


# Pieces that several of them wear ------------------------------------------
class Coat:
    """A crossed robe: trunk, collar, sleeves, and what hangs from the waist."""

    def __init__(self, mat, wide, low, lift=0.020, grow=0.05):
        self.mat, self.wide, self.low = mat, wide, low
        covers = lambda p, f: WAIST - 0.05 < p.z and all(share(i, "forearm_l", "forearm_r", "hand_l", "hand_r") < 0.1 and share(i, "head") < 0.02 and share(i, "neck") < 0.55 and share(i, "upperarm_l", "upperarm_r") < 0.92 for i in f)
        torso = body.shell("torso", lambda p, i: lift + 0.010 * lerp01(p.z, WAIST + 0.02, WAIST + 0.16) * lerp01(NECK - p.z, 0.02, 0.12), mat,
                           lambda p, f: covers(p, f) and not (p.y < 0 and p.z > low - 0.02 and abs(p.x) < self.opening(p.z)))
        loosen(torso, 14, lambda p: False)
        rim = [WAIST - 0.02 > v.co.z or v.co.z > NECK + 0.005 or (v.co.y < 0 and abs(v.co.x) < self.opening(v.co.z) + 0.03) for v in torso.data.vertices]
        arm_hole = [like_body(v.co) for v in torso.data.vertices]
        k.drape(torso, [1.0 if r or w.get("upperarm_l", 0) + w.get("upperarm_r", 0) > 0.75 else 0.02 for r, w in zip(rim, arm_hole)], 26, bend=0.35, grow=grow, key="torso")
        self.torso = part(torso, like_body)
        self.tree = tree_of(torso)

    def opening(self, z):
        """Half the width of the opening at height z. The wearer's left side crosses over the right."""
        return -0.045 + (self.wide + 0.045) * lerp01(z, self.low, NECK + 0.02) ** 0.9

    def on_chest(self, x, z, lift, back=False):
        way = -1 if back else 1
        hits = [t.ray_cast(Vector((x, -0.6 * way, z)), Vector((0, way, 0))) for t in (self.tree, body.tree)]
        hits = [h for h in hits if h[0]] or [body.tree.find_nearest(Vector((x, -0.1 * way, z)))]
        best = min(hits, key=lambda h: h[0].y * way)
        n = best[1] if best[1].y * way < 0 else -best[1]
        return best[0] + Vector((0, -lift * way, 0)), n

    def collar(self, sign, inset, half, mat, lift, low, thickness=0.007, high=0.040):
        points, normals = [], []
        for i in range(9):          # round the back of the neck
            a = math.radians(90 - 98 * i / 8)
            r = self.wide / 0.066
            p = Vector((0.078 * r * math.cos(a), 0.012 + 0.074 * math.sin(a), NECK + high - 0.5 * high * (i / 8) ** 2))
            points.append(Vector((sign * p.x, p.y, p.z)))
            normals.append(Vector((sign * math.cos(a), math.sin(a), 0.25)).normalized())
        for i in range(1, 25):
            z = NECK + 0.015 + (low - NECK - 0.015) * i / 24
            x = sign * (self.opening(z) - inset)
            p, n = self.on_chest(x, z, lift)
            p.y = min([p.y] + [self.on_chest(x + e, z, lift)[0].y + 0.004 for e in (-half, half)])        # over the folds, not through them
            points.append(p)
            normals.append(n)
        for _ in range(5):
            points = [points[0]] + [(a + 2 * b + d) / 4 for a, b, d in zip(points, points[1:], points[2:])] + [points[-1]]
            normals = [normals[0]] + [(a + 2 * b + d).normalized() for a, b, d in zip(normals, normals[1:], normals[2:])] + [normals[-1]]
        part(band("collar", points, normals, half, mat, thickness, worn=False), like_body)
        # The robe stays under it: whatever stands out there is pressed flat.
        for v in self.torso.data.vertices:
            i = min(range(len(points)), key=lambda i: (points[i] - v.co).length_squared)
            away = v.co - points[i]
            if away.length < half + 0.022:
                over = away.dot(normals[i]) + 0.005
                if over > 0:
                    v.co -= normals[i] * over * (1 - lerp01(away.length, half + 0.004, half + 0.022))

    def skirts(self, inner_mat, inner_low, inner_flare, low, flare, start, sweep, uneven):
        inner = k.skirt(body, "inner", inner_mat, WAIST, inner_low, inner_flare, FRONT + 0.5, 2 * math.pi + 0.55, 0.012, columns=130, rows=34, seed=1, uneven=0.06, key="inner")
        part(inner, skirt_weights)
        k.solid(inner, 0.004, True)
        outer = k.skirt(body, "outer", self.mat, WAIST + 0.012, low, flare, start, sweep, 0.030, columns=150, rows=36, seed=5, uneven=uneven, pleat=0.014, over=tree_of(inner), key="outer")
        part(outer, skirt_weights)
        inner.modifiers.clear()
        for obj in (inner, outer):
            c.modify(obj, "SOLIDIFY", thickness=0.005, offset=1)
        self.outer, self.outer_tree = outer, tree_of(outer)

    def sleeves(self, wide, drop, reach, hem=None, start=-0.055):
        self.arms = []
        # The trunk of the robe ends where the sleeves begin.
        mesh = bmesh.new()
        mesh.from_mesh(self.torso.data)
        gone = []
        for side in "lr":
            shoulder = J["upperarm_" + side][0]
            along = (J["hand_" + side][0] - shoulder).normalized()
            for f in mesh.faces:
                way = f.calc_center_median() - shoulder
                if way.dot(along) > 0.012 and (way - along * way.dot(along)).length < 0.15:
                    gone.append(f)
        bmesh.ops.delete(mesh, geom=list(set(gone)), context="FACES")
        mesh.to_mesh(self.torso.data)
        mesh.free()
        loosen(self.torso, 8, lambda p: abs(p.x) < 0.12)
        for side in "lr":
            arm = k.sleeve(body, side, "sleeve_" + side, self.mat, reach, wide, drop, start=start, key="sleeve_" + side)
            if hem:
                arm.data.materials.append(hem)
                for n, poly in enumerate(arm.data.polygons):
                    if n // 52 >= 30:
                        poly.material_index = 1
            shoulder = J["upperarm_" + side][0]
            along = (J["hand_" + side][0] - shoulder).normalized()
            down = (-UP + along * along.dot(UP)).normalized()
            length = (J["hand_" + side][0] - shoulder).length

            loosen(arm, 12, lambda p: (p - shoulder).dot(along) > 0.17)       # the head of the sleeve comes out of the simulation crumpled

            def weights(p, i, side=side, shoulder=shoulder, along=along, down=down, length=length):
                a, d = (p - shoulder).dot(along), (p - shoulder).dot(down)
                chest = 1 - lerp01(a, -0.06, 0.05)
                fore = lerp01(a, length * 0.42, length * 0.60)
                bag = lerp01(d, 0.055, 0.20) * lerp01(a, 0.16, 0.36)
                tip = bag * lerp01(d, 0.14, 0.30)
                return {"clav_" + side: chest, "upperarm_" + side: (1 - chest) * (1 - fore) * (1 - bag), "forearm_" + side: (1 - chest) * fore * (1 - bag),
                        "sleeve_" + side: (1 - chest) * (bag - tip), "sleeve_" + side + "2": (1 - chest) * tip}

            c.modify(arm, "SOLIDIFY", thickness=0.005, offset=1)
            self.arms.append(part(arm, weights))


def hoop(name, tree, z, half, mat, lift, thickness, wave=0.0, tilt=0.0):
    """A band round the waist, over everything tree holds."""
    points, normals = [], []
    for i in range(73):
        a = FRONT + 2 * math.pi * i / 72
        d = Vector((math.cos(a), math.sin(a), 0))
        at = Vector((0, 0.012, z + tilt * math.cos(a) + wave * math.sin(3 * a + 1)))
        reach = [(body.girth(a, z + dz, 0.0) - Vector((0, 0.012, z + dz))).length + 0.030 for dz in (-0.05, 0, 0.05)]
        for dz in (-half, 0, half):
            hit = tree.ray_cast(at + UP * dz + d * 0.7, -d)[0]
            if hit:
                reach.append(min((hit - at - UP * dz).length, reach[1] + 0.03))
        points.append(at + d * (max(reach) + 0.006 + lift))
        normals.append(d)
    for _ in range(4):
        ring = points[:-1]
        points = [(ring[i - 1] + 2 * ring[i] + ring[(i + 1) % 72]) / 4 for i in range(72)]
        points.append(points[0].copy())
    part(band(name, points, normals, half, mat, thickness), lambda p, i: {"spine": 0.45, "hips": 0.55})
    return points, normals


def ring_at(points, a):
    """The place on a hoop at an angle."""
    i = round((a - FRONT) / (2 * math.pi) * 72) % 72
    return points[i].copy(), Vector((math.cos(a), math.sin(a), 0))


def boots(mat, strap):
    for side in "lr":
        knee, ankle, toe = J["calf_" + side][0], J["foot_" + side][0], J["ball_" + side][1]
        s = (knee - ankle).length / 0.42
        shaft = [(ankle.lerp(knee, t), r * s) for t, r in ((-0.12, 0.052), (0.02, 0.050), (0.14, 0.054), (0.34, 0.062), (0.60, 0.070), (0.74, 0.069), (0.77, 0.064))]
        part(c.loft("shaft", [c.ellipse(q + Vector((0, 0.008, 0)), (r, 0, 0), (0, r * 1.08, 0), 24) for q, r in shaft], mat, False, False), lambda p, i, side=side, z=ankle.z: {"shin_" + side: lerp01(p.z, z - 0.01, z + 0.06), "foot_" + side: 1 - lerp01(p.z, z - 0.01, z + 0.06)})
        for t, r in ((0.12, 0.057), (0.70, 0.073)):
            q = ankle.lerp(knee, t)
            part(band("strap", [q + Vector((math.cos(a) * r * s, 0.008 + math.sin(a) * r * s * 1.08, 0)) for a in (2 * math.pi * n / 24 for n in range(25))], [Vector((math.cos(2 * math.pi * n / 24), math.sin(2 * math.pi * n / 24), 0)) for n in range(25)], 0.013, strap, 0.005), only("shin_" + side))
        ahead = (toe - ankle) * Vector((1, 1, 0))
        ahead.normalize()
        across = Vector((-ahead.y, ahead.x, 0))
        heel = Vector((ankle.x, ankle.y, 0)) - ahead * 0.075 * s
        rows = [(0.0, 0.026, 0.050, 0.052), (0.03, 0.041, 0.056, 0.058), (0.08, 0.046, 0.062, 0.062), (0.14, 0.047, 0.044, 0.044), (0.20, 0.052, 0.034, 0.034), (0.25, 0.048, 0.027, 0.027), (0.285, 0.026, 0.017, 0.022)]
        part(c.loft("boot", [[heel + ahead * d * s + across * w * s * math.cos(a) + UP * max(0.002, (z + h * math.sin(a)) * s) for a in (2 * math.pi * n / 20 for n in range(20))] for d, w, h, z in rows], mat), only("foot_" + side))


class Plates:
    """Lamellar armour (札甲): hundreds of small plates, each a solid thing of its own."""

    def __init__(self):
        self.verts, self.faces, self.uvs, self.shade, self.bones = [], [], [], [], []

    def add(self, at, out, up, w, h, weights, thick=0.0035, dome=0.35):
        out = out.normalized()
        side = up.cross(out).normalized()
        up = out.cross(side)
        out = (out + up * 0.09).normalized()
        shape = [(-0.5, 0.42), (-0.36, 0.5), (0.36, 0.5), (0.5, 0.42), (0.5, -0.34), (0.28, -0.5), (-0.28, -0.5), (-0.5, -0.34)]
        base, n = len(self.verts), len(shape)
        spot, tone = Vector((rng.uniform(0, 3), rng.uniform(0, 3), 0)), rng.uniform(0.62, 1.0)
        at = at + out * rng.uniform(0, 0.0012)
        twist = rng.gauss(0, 0.018)
        for scale, lift in ((1.0, 0.0), (1.0, thick * 0.6), (0.84, thick)):
            for x, y in shape:
                p = at + side * (x * w * scale + y * h * twist) + up * (y * h * (1 - (1 - scale) * w / h)) + out * (lift + dome * thick * (1 - 4 * x * x))
                self.verts.append(p)
                self.uvs.append((spot.x + x * w, spot.y + y * h))
                self.shade.append((tone * (1 if scale < 1 else 0.8), 1 if scale < 1 else 0.0))
                self.bones.append(weights)
        for r in range(2):
            for i in range(n):
                self.faces.append((base + r * n + i, base + (r + 1) * n + i, base + (r + 1) * n + (i + 1) % n, base + r * n + (i + 1) % n))
        self.faces.append(tuple(base + 2 * n + i for i in reversed(range(n))))

    def sheet(self, place, rows, columns, w, h, weigh):
        """place(u, v) gives point and outward normal; rows run from the bottom up, each over the one below."""
        for r in range(rows):
            for q in range(columns):
                u = (q + 0.5) / columns
                got = place(u, (r + 0.5) / rows)
                if got:
                    p, n = got
                    self.add(p + n * 0.0016 * (q % 2), n, UP, w, h, weigh(p, None))

    def make(self, name, mat):
        obj = c.mesh_object(name, self.verts, self.faces, mat, smooth=False)
        c.fix_normals(obj)
        layer = obj.data.uv_layers.new(name="UV").data
        for loop in obj.data.loops:
            layer[loop.index].uv = self.uvs[loop.vertex_index]
        k.paint(obj, [1.0] * len(self.verts))
        obj.data.color_attributes["Col"].data.foreach_set("color", [x for a, b in self.shade for x in (a, b, 0, 1)])
        bones = self.bones
        return part(obj, lambda p, i: bones[i])


def cloak(coat, mat, low, arms, flare=1.0, round_=1.75, key="cape"):
    """A sheet over the shoulders, hanging free behind."""
    top = NECK - 0.008
    cr, cc = 44, 74
    size = SHOULDER / 1.45
    rows, uvs = [], []
    for r in range(cr):
        t = r / (cr - 1)
        row, line = [], []
        for n in range(cc):
            q = 2 * n / (cc - 1) - 1
            a = math.pi / 2 - q * (round_ + 0.10 * t)
            d = Vector((math.cos(a), math.sin(a), 0))
            over = min(1, t / 0.16)
            radius = (0.085 + 0.205 * math.sin(over * math.pi / 2) * (0.72 + 0.28 * abs(math.cos(a)))) * size * arms + 0.13 * flare * max(0, t - 0.16) + 0.014 * math.sin(n * 0.75) * over
            z = top - 0.075 * over ** 2 - (top - low - 0.075) * max(0, t - 0.16) / 0.84
            row.append(Vector((0, 0.022, z)) + d * radius)
            line.append((q * (0.25 + 0.55 * t), top - z + 0.2 * over))
        rows.append(row)
        uvs.append(line)
    cape = k.sheet("cape", rows, uvs, mat, lambda r, n: min((cr - 1 - r) * 0.026, 0.05 + min(n, cc - 1 - n) * 0.02))
    for o, _ in parts:
        if o.name.startswith(("torso", "outer", "sleeve")):
            k.solid(o, 0.007, True)
    k.drape(cape, [1.0 if r < 3 else 0.0 for r in range(cr) for _ in range(cc)], 50, bend=0.8, weight=0.35, key=key)
    for o, _ in parts:
        for mod in [m for m in o.modifiers if m.type == "COLLISION"]:
            o.modifiers.remove(mod)
    c.modify(cape, "SOLIDIFY", thickness=0.008, offset=1)
    part(cape, cape_weights)
    return cape


def cape_weights(p, i=None):
    near = like_body(p)
    free = lerp01(NECK - 0.02 - p.z, 0.0, 0.16) * lerp01(p.y, -0.10, 0.06)
    out = {bone: w * (1 - free) for bone, w in near.items()}
    zs = [b.z for b in CAPE_BONES["cape_m"]]
    mids = [(a + b) / 2 for a, b in zip(zs, zs[1:])]
    level = [0, 0, 0]
    if p.z >= mids[0]:
        level[0] = 1
    elif p.z <= mids[2]:
        level[2] = 1
    else:
        n = 0 if p.z >= mids[1] else 1
        t = (mids[n] - p.z) / (mids[n] - mids[n + 1])
        level[n], level[n + 1] = 1 - t, t
    s = max(-1, min(1, p.x / 0.24))
    for name, w in (("cape_l", max(0, s)), ("cape_m", 1 - abs(s)), ("cape_r", max(0, -s))):
        for n in range(3):
            if w * level[n] * free > 0.003:
                out[name + "_%d" % (n + 1)] = w * level[n] * free
    return out


def hang_cape_bones(low):
    CAPE_BONES.update({name: [Vector((x * s, y, z)) for z, s, y in ((NECK - 0.10, 1, 0.16), (NECK - 0.36, 1.15, 0.22), ((NECK - 0.36 + low) / 2, 1.3, 0.26), (low, 1.4, 0.28))] for name, x in (("cape_l", 0.17), ("cape_m", 0.0), ("cape_r", -0.17))})


stand_faces = [f for f in body.faces if any(share(i, "head") < 0.9 for i in f)]      # without the head, so a new face does not mean new cloth
standing = {i: n for n, i in enumerate(sorted({i for f in stand_faces for i in f}))}
stand = c.mesh_object("stand", [body.points[i] for i in standing], [tuple(standing[i] for i in f) for f in stand_faces], BODY_SKIN)
k.solid(stand)


# Who wears what -------------------------------------------------------------
def dress_lord():
    """Old lamellar with two mirror plates on the chest (明光铠) over a dark red coat, a wolf's fur over the shoulders and a heavy cloak."""
    coat_mat = c.material("LordCoat", (0.095, 0.018, 0.016), 0.8)
    under = c.material("LordUnder", (0.10, 0.085, 0.07), 0.85)
    trim = c.material("LordTrim", (0.03, 0.024, 0.022), 0.7)
    iron = c.material("Iron", (0.10, 0.092, 0.085), 0.42, 0.85)
    bronze = c.material("Bronze", (0.30, 0.19, 0.09), 0.38, 0.9)
    leather = c.material("DarkLeather", (0.045, 0.026, 0.017), 0.55)
    cloak_mat = c.material("LordCloak", (0.030, 0.026, 0.028), 0.9)
    fur = c.material("Fur", (0.085, 0.066, 0.052), 0.8)

    coat = Coat(coat_mat, 0.060, WAIST + 0.20)
    for sign, lift in ((-1, 0.004), (1, 0.012)):
        coat.collar(sign, 0.022, 0.018, under, lift - 0.001, WAIST + 0.26)
        coat.collar(sign, 0.003, 0.026, trim, lift + 0.007, WAIST + 0.16, 0.010)
    # A cloth wound round the neck.
    for ring, (z, wide, half) in enumerate(((NECK - 0.006, 0.104, 0.022), (NECK + 0.008, 0.095, 0.018), (NECK + 0.022, 0.087, 0.017), (NECK + 0.034, 0.080, 0.013))):
        points, normals = [], []
        for i in range(49):
            a = FRONT + 2 * math.pi * i / 48
            d = Vector((math.cos(a), math.sin(a), 0))
            points.append(Vector((d.x * wide * 1.02, 0.004 + d.y * wide * 1.02, z - 0.020 * max(0, -d.y) + 0.004 * math.sin(2 * a + ring * 2))) + d * 0.006 * noise.noise(Vector((4 * math.cos(a), 4 * math.sin(a), ring * 5))) + UP * 0.006 * noise.noise(Vector((3 * math.cos(a), 3 * math.sin(a), ring * 5 + 9))))
            normals.append((d + UP * 0.35).normalized())
        part(band("scarf", points, normals, half, under, 0.010), lambda p, i: {"neck": 0.35, "chest": 0.65})
    coat.skirts(under, 0.20, 0.32, 0.23, 0.42, FRONT + 0.06, 2 * math.pi - 0.02, 0.03)
    coat.sleeves(0.066, 0.055, 0.80, trim)

    # Armour on the trunk.
    plates = Plates()
    axis = Vector((0, 0.012, 0))
    turns, levels = 96, 30
    z0, z1 = WAIST + 0.035, NECK - 0.062
    reach = np.zeros((levels, turns))
    for r in range(levels):
        z = z0 + (z1 - z0) * r / (levels - 1)
        for q in range(turns):
            a = 2 * math.pi * q / turns
            d = Vector((math.cos(a), math.sin(a), 0))
            hit = coat.tree.ray_cast(axis + UP * z + d * 0.5, -d)[0]
            reach[r, q] = (hit - axis - UP * z).length if hit else 0.13
    limit = np.minimum(reach, 0.235)
    for _ in range(10):         # armour spans the hollows
        soft = (np.roll(limit, 1, 1) + np.roll(limit, -1, 1) + 2 * limit) / 4
        soft[1:-1] = (soft[:-2] + soft[2:] + 2 * soft[1:-1]) / 4
        limit = np.maximum(soft, limit * 0.985)

    def shell(a, z, lift):
        r = lerp01(z, z0, z1) * (levels - 1)
        q = (a / (2 * math.pi) * turns) % turns
        i, j = min(int(r), levels - 2), int(q)
        f, g = r - i, q - j
        rad = (limit[i, j] * (1 - g) + limit[i, (j + 1) % turns] * g) * (1 - f) + (limit[i + 1, j] * (1 - g) + limit[i + 1, (j + 1) % turns] * g) * f
        return axis + UP * z + Vector((math.cos(a), math.sin(a), 0)) * (rad + lift)

    def on_shell(a, z, lift):
        p = shell(a, z, lift)
        n = (shell(a + 0.05, z, lift) - shell(a - 0.05, z, lift)).cross(shell(a, z + 0.015, lift) - shell(a, z - 0.015, lift)).normalized()
        return p, n if n.dot(Vector((math.cos(a), math.sin(a), 0))) > 0 else -n

    trunk = lambda p, i: {"spine": 1 - lerp01(p.z, WAIST + 0.08, WAIST + 0.26), "chest": lerp01(p.z, WAIST + 0.08, WAIST + 0.26)}
    pit = SHOULDER - 0.105
    plates.sheet(lambda u, v: on_shell(2 * math.pi * u, z0 + (pit - z0) * v, 0.007), 7, 46, 0.027, 0.050, trunk)
    for middle, wide in ((FRONT, 0.80), (-FRONT, 0.95)):
        plates.sheet(lambda u, v: on_shell(middle + (u - 0.5) * 2 * wide * (1 - 0.25 * v), pit + 0.012 + (z1 - pit - 0.02) * v, 0.009), 5, 16, 0.027, 0.048, trunk)

    # Shoulder guards, five rows over each upper arm.
    for side, sign in (("l", 1), ("r", -1)):
        start = J["upperarm_" + side][0]
        along = (J["lowerarm_" + side][0] - start).normalized()
        top = (UP - along * along.dot(UP)).normalized()
        ahead = along.cross(top)
        guard = Plates()

        def place(u, v, start=start, along=along, top=top, ahead=ahead):
            a = (u - 0.5) * 3.7
            d = top * math.cos(a) + ahead * math.sin(a)
            return start + along * (0.215 - 0.235 * v) + d * (0.092 - 0.012 * v), d

        for r in range(7):
            for q in range(14):
                p, n = place((q + 0.5) / 14, (r + 0.5) / 7)
                t = lerp01((p - start).dot(along), -0.04, 0.05)
                plates.add(p + n * 0.0016 * (q % 2), n, -along, 0.027, 0.048, {"clav_" + side: (1 - t) * 0.6, "upperarm_" + side: 1 - (1 - t) * 0.6})
        rim = [place(i / 20, -0.02) for i in range(21)]
        part(band("guard_rim", [p + n * 0.002 for p, n in rim], [n for _, n in rim], 0.010, leather, 0.005), only("upperarm_" + side))

    # And a skirt of the same in four flaps.
    for middle, wide, low, rows in ((FRONT - 0.62, 0.50, 0.60, 10), (FRONT + 0.62, 0.50, 0.60, 10), (-FRONT - 0.70, 0.62, 0.66, 9), (-FRONT + 0.70, 0.62, 0.66, 9)):
        high = WAIST - 0.010
        def flap(u, v):
            z = low + (high - low) * v
            a = middle + (u - 0.5) * 2 * wide * (0.92 - 0.20 * v)
            d = Vector((math.cos(a), math.sin(a), 0))
            hit = coat.outer_tree.ray_cast(axis + UP * z + d * 0.8, -d)
            floor = 0.19 + 0.10 * (1 - v)
            r = max((hit[0] - axis - UP * z).length if hit[0] else 0, floor)
            return axis + UP * z + d * (r + 0.012), (d - UP * 0.10).normalized()
        plates.sheet(flap, rows, 11, 0.030, 0.056, skirt_weights)
        for v in (-0.02,):
            edge = [flap(i / 14, v) for i in range(15)]
            part(band("flap_rim", [p + n * 0.003 for p, n in edge], [n for _, n in edge], 0.012, leather, 0.005), skirt_weights)
    plates.make("plates", iron)

    # One round plate over the heart (护心镜), dark with age, held by cords.
    p, n = on_shell(FRONT, SHOULDER - 0.098, 0.014)
    n = (n + Vector((0, -0.6, 0.05))).normalized()
    u = UP.cross(n).normalized()
    v = n.cross(u)
    rings = [(0.086, -0.006), (0.088, 0.003), (0.083, 0.008), (0.078, 0.005), (0.071, 0.005), (0.068, 0.008), (0.060, 0.009), (0.040, 0.0135), (0.026, 0.015), (0.024, 0.019), (0.010, 0.022), (0.001, 0.0225)]
    part(c.loft("mirror", [c.ellipse(p + n * h, u * r, v * r, 40) for r, h in rings], bronze), only("chest"))
    for b in range(12):
        q = p + n * 0.0065 + (u * math.cos(b * math.pi / 6) + v * math.sin(b * math.pi / 6)) * 0.0745
        part(c.ellipsoid("rivet", q, (0.0032, 0.0032, 0.0032), bronze, 8, 6), only("chest"))
    for sign in (-1, 1):
        cord = [on_shell(FRONT + sign * a, z, 0.019)[0] for a, z in ((0.34, SHOULDER - 0.055), (0.48, SHOULDER - 0.030), (0.62, SHOULDER - 0.010), (0.72, SHOULDER + 0.01))]
        part(c.tube("cord", cord, [0.0055] * 4, coat_mat, 8), only("chest"))
        cord = [on_shell(FRONT + sign * a, z, 0.018)[0] for a, z in ((0.30, SHOULDER - 0.150), (0.5, SHOULDER - 0.172), (0.8, SHOULDER - 0.19), (1.2, SHOULDER - 0.20), (1.6, SHOULDER - 0.20))]
        part(c.tube("cord", cord, [0.0055] * 5, coat_mat, 8), only("chest"))
    for z in (WAIST + 0.155,):
        ring = [on_shell(2 * math.pi * i / 60, z, 0.016) for i in range(61)]
        part(band("cord", [p for p, _ in ring], [n for _, n in ring], 0.008, coat_mat, 0.006), only("spine"))

    line, _ = hoop("belt", coat.outer_tree, WAIST + 0.018, 0.034, leather, 0.014, 0.008)
    for i in range(12):
        a = FRONT + 0.26 + (2 * math.pi - 0.52) * i / 11
        p, n = ring_at(line, a)
        part(c.loft("stud", [[p + n * (0.007 + h) + Vector((-n.y, n.x, 0)) * x * q + UP * y * q for x, y in ((0.017, 0.02), (-0.017, 0.02), (-0.017, -0.02), (0.017, -0.02))] for q, h in ((1, 0), (1, 0.003), (0.7, 0.006))], bronze, smooth=False), only("hips"))
    p, n = ring_at(line, FRONT)
    part(c.loft("buckle", [c.ellipse(p + n * h, Vector((0.040 * q, 0, 0)), UP * 0.036 * q, 20) for q, h in ((1, 0.004), (1, 0.011), (0.86, 0.015), (0.7, 0.011), (0.35, 0.016), (0.05, 0.018))], bronze), only("hips"))

    for side in "lr":           # bracers
        start, end = J["lowerarm_" + side][0], J["hand_" + side][0]
        along = (end - start).normalized()
        side_way = along.cross(UP).normalized()
        up = side_way.cross(along)
        fore = [(0.10, 0.056), (0.13, 0.058), (0.17, 0.054), (0.225, 0.046), (0.255, 0.043), (0.27, 0.045)]
        size = (end - start).length / 0.27
        part(c.loft("bracer", [c.ellipse(start + along * a * size, side_way * r, up * r, 24) for a, r in fore], leather, False, False), only("forearm_" + side))
        for a, r in ((0.115, 0.059), (0.245, 0.046)):
            part(c.loft("bracer_rim", [c.ellipse(start + along * (a + h) * size, side_way * (r + e), up * (r + e), 24) for h, e in ((-0.007, 0), (-0.006, 0.003), (0.006, 0.003), (0.007, 0))], bronze, False, False), only("forearm_" + side))
    boots(leather, trim)

    low = 0.20
    hang_cape_bones(low)
    cape = cloak(coat, cloak_mat, low, 1.16, 1.25, 1.22)
    cape_tree = tree_of(cape)
    pelt = heads.Hair(skin, 21)     # wolf fur, thick on the shoulders
    for n in range(4200):
        a = math.pi / 2 - (2 * pelt.rng.random() - 1) * 2.62
        d = Vector((math.cos(a), math.sin(a), 0))
        t = pelt.rng.random() ** 0.85 * 1.12 - 0.12
        wide = 0.074 + (0.150 + 0.060 * abs(math.cos(a)) - 0.05 * max(0, -math.sin(a))) * t
        hit = None
        for tree in (cape_tree, coat.tree):
            got = tree.ray_cast(Vector((d.x * wide, 0.022 + d.y * wide * 0.92, NECK + 0.5)), Vector((0, 0, -1)))
            if got[0] and (not hit or got[0].z > hit[0].z):
                hit = got
        if not hit or hit[0].z < SHOULDER - 0.10 - 0.05 * d.y:
            continue
        p, normal = hit[0], hit[1] if hit[1].z > 0 else -hit[1]
        thick = 0.030 * math.sin(math.pi * min(1, 0.25 + 0.75 * t))
        p = p + normal * thick * pelt.rng.random()
        way = (d * 0.75 - UP * (0.25 + 0.5 * t) + Vector((pelt.rng.gauss(0, 0.25), pelt.rng.gauss(0, 0.25), pelt.rng.gauss(0, 0.15)))).normalized()
        size = pelt.rng.uniform(0.045, 0.085)
        points = [p + way * size * q + normal * (0.020 * math.sin(q * 2.2)) - UP * 0.018 * q * q for q in (0, 0.25, 0.5, 0.75, 1)]
        pelt.strip(points, lambda q: 0.0058 * (1 - 0.45 * q), (normal + d * 0.3).normalized(), "lock" if n % 3 else "thin", pelt.rng.uniform(0.35, 1.0) * (0.6 + 0.4 * t))
    obj = pelt.make("fur", fur)
    part(obj, like_body)

    tie = CROWN + Vector((0, 0.034, 0.0))       # a small crown round the knot
    part(c.loft("crown", [c.ellipse(tie + UP * z, (r, 0, 0), (0, r, 0), 28) for z, r in ((-0.010, 0.030), (-0.006, 0.0345), (0.004, 0.0335), (0.006, 0.0355), (0.012, 0.0355), (0.014, 0.0335), (0.024, 0.031))], bronze), HEAD)
    crest = [(0.0, -0.006), (0.017, -0.002), (0.020, 0.018), (0.012, 0.036), (0.0, 0.054), (-0.012, 0.036), (-0.020, 0.018), (-0.017, -0.002)]
    part(c.loft("crest", [[tie + Vector((x * q, -0.034 - lift, 0.018 + (z - 0.018) * q)) for x, z in crest] for q, lift in ((1.0, 0.0), (1.0, 0.003), (0.72, 0.006))], bronze, smooth=False), HEAD)
    part(c.loft("pin", [c.ellipse(tie + Vector((x, 0, 0.010)), (0, r, 0), (0, 0, r), 8) for x, r in ((-0.075, 0.0015), (-0.03, 0.003), (0.062, 0.0035), (0.066, 0.006), (0.076, 0.006), (0.080, 0.002))], bronze), HEAD)
    return lambda p, uv: False


def dress_swordsman():
    """An old hemp robe open to the belt, trousers tied at the calf, straw sandals, a rain cape of straw and a gourd of wine."""
    hemp = c.material("Hemp", (0.115, 0.098, 0.078), 0.92)
    dark = c.material("HempDark", (0.045, 0.040, 0.038), 0.92)
    wraps = c.material("Wraps", (0.17, 0.145, 0.11), 0.92)
    straw = c.material("Straw", (0.22, 0.155, 0.075), 0.8)
    rope = c.material("Rope", (0.17, 0.12, 0.065), 0.9)
    leather = c.material("DarkLeather", (0.045, 0.026, 0.017), 0.55)
    gourd_mat = c.material("Gourd", (0.13, 0.060, 0.022), 0.35)
    iron = c.material("Iron", (0.10, 0.092, 0.085), 0.42, 0.85)

    coat = Coat(hemp, 0.092, WAIST + 0.055, 0.016, 0.045)
    for sign, lift in ((-1, 0.003), (1, 0.009)):
        coat.collar(sign, 0.004, 0.030, dark, lift + 0.007, WAIST + 0.01, 0.009, 0.030)
    coat.skirts(dark, 0.42, 0.30, 0.36, 0.36, FRONT + 0.34, 2 * math.pi - 0.68, 0.10)
    coat.sleeves(0.076, 0.17, 0.74)
    line, _ = hoop("sash", coat.outer_tree, WAIST + 0.024, 0.042, dark, 0.004, 0.010, 0.004)
    hoop("rope", coat.outer_tree, WAIST + 0.032, 0.0075, rope, 0.018, 0.012, 0.003, 0.004)
    hoop("rope", coat.outer_tree, WAIST + 0.010, 0.0075, rope, 0.018, 0.012, 0.004, -0.005)
    k.solid(coat.outer, 0.004, True)
    for a, length, half, seed in ((FRONT + 0.30, 0.46, 0.024, 1), (FRONT + 0.40, 0.36, 0.022, 2)):
        p, n = ring_at(line, a)
        part(k.ribbon(body, "ribbon%d" % seed, p + n * 0.012, (-UP + n * 0.42).normalized(), length, half, dark, n, key="ribbon%d" % seed), skirt_weights)
    coat.outer.modifiers.clear()
    p, n = ring_at(line, FRONT + 0.34)
    part(c.ellipsoid("knot", p + n * 0.012, (0.030, 0.020, 0.026), dark, 14, 10), only("hips"))

    hang, n = ring_at(line, FRONT - 0.95)
    hang += n * 0.016
    part(c.tube("cord", [hang, hang - UP * 0.07 + n * 0.02, hang - UP * 0.13 + n * 0.035], [0.0035] * 3, rope, 6), only("hips"))
    gourd = hang - UP * 0.215 + n * 0.055
    part(c.loft("gourd", [c.ellipse(gourd + UP * z * 1.25, (r * 1.25, 0, 0), (0, r * 1.25, 0), 24) for z, r in ((0.078, 0.005), (0.070, 0.009), (0.060, 0.011), (0.050, 0.020), (0.036, 0.029), (0.022, 0.029), (0.010, 0.020), (0.002, 0.018), (-0.010, 0.030), (-0.030, 0.043), (-0.052, 0.040), (-0.068, 0.020), (-0.072, 0.004))], gourd_mat), lambda p, i: skirt_weights(gourd))
    part(c.loft("gourd_rope", [c.ellipse(gourd + UP * (0.004 + h), (r, 0, 0), (0, r, 0), 20) for h, r in ((-0.008, 0.023), (-0.004, 0.030), (0.004, 0.030), (0.008, 0.023))], rope), lambda p, i: skirt_weights(gourd))

    # The sword at his left hip: worn scabbard, cloth-bound hilt.
    hip, out = ring_at(line, FRONT + 1.35)
    way = Vector((0.10, 0.80, -0.60)).normalized()
    hip += out * 0.036
    flat = way.cross(out).normalized()
    blade = lambda t, w, h: c.ellipse(hip + way * t, flat * w, out * h, 16)
    part(c.loft("scabbard", [blade(t, w, h) for t, w, h in ((-0.10, 0.019, 0.012), (-0.09, 0.021, 0.013), (0.20, 0.020, 0.012), (0.55, 0.018, 0.011), (0.72, 0.016, 0.010), (0.735, 0.006, 0.005))], leather), only("hips"))
    for t in (-0.095, 0.04, 0.16, 0.69):
        part(c.loft("fitting", [blade(t + e, 0.0225 - 0.002 * (t > 0.5), 0.0145) for e in (-0.012, 0.012)], iron), only("hips"))
    part(c.loft("guard", [blade(t, w, h) for t, w, h in ((-0.106, 0.012, 0.010), (-0.108, 0.036, 0.014), (-0.118, 0.040, 0.015), (-0.122, 0.014, 0.011))], iron), only("hips"))
    part(c.loft("hilt", [blade(-0.122 - 0.006 * i, 0.0125 + 0.0016 * (i % 2), 0.0105 + 0.0014 * (i % 2)) for i in range(28)], wraps), only("hips"))
    part(c.loft("pommel", [blade(t, w, h) for t, w, h in ((-0.286, 0.012, 0.010), (-0.292, 0.020, 0.014), (-0.306, 0.019, 0.013), (-0.314, 0.008, 0.006))], iron), only("hips"))

    for side in "lr":           # trousers, calf wraps, sandals
        leg = body.shell("trouser", lambda p, i: 0.012 + 0.030 * math.exp(-((p.z - J["calf_" + side][0].z + 0.03) / 0.13) ** 2) * (1 + 0.9 * noise.noise(Vector((p.x * 30, p.y * 30, p.z * 9)))), dark,
                         lambda p, f: all(share(i, "thigh_" + side, "shin_" + side) > 0.5 for i in f) and J["foot_" + side][0].z + 0.24 < p.z < WAIST - 0.06, cuts=1)
        part(leg, like_body)
        ankle, knee = J["foot_" + side][0], J["calf_" + side][0]
        shin = BVHTree.FromPolygons(body.points, [f for f in body.faces if all(share(i, "shin_" + side, "foot_" + side) > 0.5 for i in f)])
        for way, lift in ((1, 0.004), (-1, 0.007)):        # wound up the calf, and back down over itself
            points, normals = [], []
            for i in range(24 * 8 + 1):
                t = i / (24 * 8)
                b = way * 2 * math.pi * 8 * t + side.count("l")
                q = ankle.lerp(knee, 0.06 + 0.66 * t)
                d = Vector((math.cos(b), math.sin(b), 0))
                hit = shin.ray_cast(q + d * 0.2, -d)[0]
                points.append((hit if hit else q + d * 0.05) + d * (lift + 0.0015 * noise.noise(q * 40 + d * 3)))
                normals.append(d)
            part(band("calf_wrap", points, normals, 0.021 if way > 0 else 0.013, wraps, 0.004), only("shin_" + side))
        ahead = (J["ball_" + side][1] - ankle) * Vector((1, 1, 0))
        ahead.normalize()
        across = Vector((-ahead.y, ahead.x, 0))
        foot = [body.points[i] for i in range(len(body.points)) if body.weights[i].get("foot_" + side, 0) > 0.6 and "body" in body.marks[i]]
        lo, hi = min(p.dot(ahead) for p in foot), max(p.dot(ahead) for p in foot)
        middle = sum(p.dot(across) for p in foot) / len(foot)
        ground = min(p.z for p in foot)
        sole = []
        for t in (0, 0.04, 0.12, 0.3, 0.5, 0.7, 0.85, 0.95, 1.0):
            near = [p.dot(across) for p in foot if abs(p.dot(ahead) - lo - (hi - lo) * t) < 0.02] or [middle]
            half = (max(near) - min(near)) / 2 + 0.006
            m = (max(near) + min(near)) / 2
            at = ahead * (lo - 0.008 + (hi - lo + 0.016) * t) + across * m + UP * (ground - 0.006)
            sole.append(c.ellipse(at, across * half * (0.55 if t in (0, 1.0) else 1), UP * 0.010, 16))
        part(c.loft("sole", sole, straw), only("foot_" + side))
        foot_tree = BVHTree.FromPolygons(body.points, [f for f in body.faces if all(share(i, "foot_" + side, "shin_" + side) > 0.5 for i in f)])
        for t, lean in ((0.56, 0.10), (0.66, -0.10), (0.30, 0.0)):
            points, normals = [], []
            for i in range(13):
                b = math.pi * i / 12
                at = ahead * (lo + (hi - lo) * (t + lean * math.cos(b))) + across * middle + UP * (ground + 0.012)
                d = across * math.cos(b) + UP * math.sin(b)
                hit = foot_tree.ray_cast(at + d * 0.25, -d)
                points.append((hit[0] if hit[0] else at + d * 0.045) + d * 0.004)
                normals.append(d)
            part(c.tube("thong", points, [0.0045] * 13, rope, 6), only("foot_" + side))
        r = 0.045
        part(band("tie", [ankle + Vector((math.cos(a) * r, 0.004 + math.sin(a) * r * 1.15, 0.03 + 0.006 * math.sin(a))) for a in (2 * math.pi * n / 24 for n in range(25))], [Vector((math.cos(2 * math.pi * n / 24), math.sin(2 * math.pi * n / 24), 0)) for n in range(25)], 0.006, rope, 0.005), only("shin_" + side))

    # The rain cape: straw in three layers, hanging from a rope across the shoulders. It leaves the chest open.
    low = 0.52
    hang_cape_bones(low)
    thatch = heads.Hair(skin, 33)
    trees = [coat.tree, coat.outer_tree] + [tree_of(a) for a in coat.arms]
    r2 = thatch.rng
    for layer, (count, high, long, rise) in enumerate(((620, 0.10, 0.62, 0.012), (560, 0.055, 0.46, 0.024), (620, 0.0, 0.30, 0.036))):
        for n in range(count):
            a = math.pi / 2 - (2 * r2.random() - 1) * (1.95 if layer else 1.55)
            d = Vector((math.cos(a), math.sin(a), 0))
            size = long * r2.uniform(0.7, 1.12) * (0.62 + 0.38 * max(0, math.sin(a)))
            points, normals = [], []
            lean = r2.gauss(0, 0.05)
            r0 = 0.095 + high * 0.9
            for i in range(9):
                t = i / 8
                rad = r0 + (0.20 - r0 * 0.5) * math.sin(min(1, t * long / 0.24) * math.pi / 2) * (1 + 0.18 * abs(math.cos(a)))
                turn_ = a + lean * t
                e = Vector((math.cos(turn_), math.sin(turn_), 0))
                z = NECK + 0.010 - high * 0.8 - size * t ** 1.15 + 0.02 * math.sin(min(1, t * 3) * 1.57)
                at = Vector((0, 0.020, z)) + e * rad
                away = rad
                for tree in trees:
                    hit = tree.ray_cast(Vector((0, 0.020, z)) + e * 0.55, -e)[0]
                    if hit and (hit - Vector((0, 0.020, z))).length < 0.36:
                        away = max(away, (hit - Vector((0, 0.020, z))).length + rise + 0.006)
                    over = tree.ray_cast(Vector((at.x, at.y, NECK + 0.4)), Vector((0, 0, -1)))[0] if t < 0.5 else None
                    if over and over.z + rise > at.z and over.z < NECK + 0.05:
                        at.z = over.z + rise
                at = Vector((0, 0.020, at.z)) + e * (away if at.z < SHOULDER - 0.05 else rad)
                points.append(at + Vector((r2.gauss(0, 0.002), r2.gauss(0, 0.002), 0)))
                normals.append((e + UP * (0.8 if t < 0.3 else 0.1)).normalized())
            for _ in range(2):
                points = [points[0]] + [(p + 2 * q + s) / 4 for p, q, s in zip(points, points[1:], points[2:])] + [points[-1]]
            thatch.strip(points, lambda t: 0.0095 * (1 - 0.35 * t), normals, "lock" if n % 2 else "thin", r2.uniform(0.45, 1.0) * (0.7 + 0.15 * layer), 0, 1)
    part(thatch.make("thatch", straw), cape_weights)
    return lambda p, uv: abs(p.x) < 0.10 and p.y < 0.0 and p.z > WAIST + 0.02 or p.z < J["foot_l"][0].z + 0.06


bare = {"lord": dress_lord, "swordsman": dress_swordsman}[ME["style"]]()
bpy.data.objects.remove(stand)

# The skin that shows.
own = [like_body(Vector(p)) for p in skin.P.tolist()]
shows = np.array([w.get("head", 0) + w.get("neck", 0) > 0.35 or w.get("hand_l", 0) + w.get("hand_r", 0) > 0.05 for w in own])
if ME["style"] == "swordsman":
    shows |= np.array([w.get("forearm_l", 0) + w.get("forearm_r", 0) > 0.05 for w in own])
near_neck = (skin.P[:, 2] > NECK - 0.05) & (np.abs(skin.P[:, 0]) < 0.09)
look, used = heads.skin_mesh(skin, lambda m, n: all(shows[i] or near_neck[i] for i in skin.polys[n]) or bare(Vector(m.tolist()), None), HEAD_SKIN, BODY_SKIN)
part(look, lambda p, i: own[used[i]])
make_head()

# Rig -------------------------------------------------------------------------
arm_data = bpy.data.armatures.new("CultivatorRig")
rig = bpy.data.objects.new("CultivatorRig", arm_data)
bpy.context.scene.collection.objects.link(rig)
c.select_only(rig)
bpy.ops.object.mode_set(mode="EDIT")


def bone(name, head_at, tail_at, parent=None):
    b = arm_data.edit_bones.new(name)
    b.head, b.tail = head_at, tail_at
    if parent:
        b.parent = arm_data.edit_bones[parent]


flat = lambda p: Vector((0, p.y * 0.3, p.z))
hips, spine, chest, neck, head = (flat(J[n][0]) for n in ("pelvis", "spine_01", "spine_03", "neck_01", "head"))
bone("root", (0, 0, 0), (0, 0, 0.15))
bone("hips", hips, spine, "root")
bone("spine", spine, chest, "hips")
bone("chest", chest, neck, "spine")
bone("neck", neck, head, "chest")
bone("head", head, head + UP * 0.2, "neck")
for side in "lr":
    bone("eye_" + side, skin.eyes[side][0], skin.eyes[side][0] + Vector((0, -0.05, 0)), "head")
for n in range(3):
    bone("hair_%d" % (n + 1), HAIR_BONES[n], HAIR_BONES[n + 1], "hair_%d" % n if n else "head")
for j in range(CHAINS):
    for n in range(3):
        bone("skirt_%d%s" % (j, "abc"[n]), skirt_place(j, n), skirt_place(j, n + 1), "skirt_%d%s" % (j, "abc"[n - 1]) if n else "hips")
for name, spots in CAPE_BONES.items():
    for n in range(3):
        bone("%s_%d" % (name, n + 1), spots[n], spots[n + 1], "%s_%d" % (name, n) if n else "chest")
for side in "lr":
    bone("clav_" + side, J["clavicle_" + side][0], J["upperarm_" + side][0], "chest")
    shoulder, elbow, wrist = J["upperarm_" + side][0], J["lowerarm_" + side][0], J["hand_" + side][0]
    along = (wrist - shoulder).normalized()
    down = (-UP + along * along.dot(UP)).normalized()
    bone("upperarm_" + side, shoulder, elbow, "clav_" + side)
    bone("forearm_" + side, elbow, wrist, "upperarm_" + side)
    bone("hand_" + side, wrist, wrist + along * 0.12, "forearm_" + side)
    bag = elbow + along * 0.13 + down * 0.05
    bone("sleeve_" + side, bag, bag + down * 0.13, "forearm_" + side)
    bone("sleeve_" + side + "2", bag + down * 0.13, bag + down * 0.27, "sleeve_" + side)
    bone("thigh_" + side, J["thigh_" + side][0], J["calf_" + side][0], "hips")
    bone("shin_" + side, J["calf_" + side][0], J["foot_" + side][0], "thigh_" + side)
    bone("foot_" + side, J["foot_" + side][0], J["ball_" + side][1], "shin_" + side)
bpy.ops.object.mode_set(mode="OBJECT")


def read(things, what, size):
    """All at once: asking a large mesh for one point after the other takes minutes."""
    out = np.empty(len(things) * size, np.float32)
    things.foreach_get(what, out)
    return out.reshape(-1, size)


names = {b.name for b in arm_data.bones}
for obj, weights in parts:
    held = {}       # one call for all points with the same share of a bone; a call for each point takes many minutes
    for index, spot in enumerate(read(obj.data.vertices, "co", 3).tolist()):
        w = sorted(((n, x) for n, x in weights(Vector(spot), index).items() if x > 0.004), key=lambda e: -e[1])[:4]      # Unity keeps four
        total = sum(x for _, x in w)
        for name, x in w:
            assert name in names, name
            held.setdefault((name, round(x / total * 200)), []).append(index)
    for (name, share_), points in held.items():
        if share_:
            (obj.vertex_groups.get(name) or obj.vertex_groups.new(name=name)).add(points, share_ / 200, "REPLACE")

# How much of the sky each point sees, kept in the red channel --------------
fine = {"hair", "lashes", "fur", "thatch"}      # strips shade themselves in their picture; they must not blacken the skin below
free = {"eye_l", "eye_r", "teeth"} | fine
solid_tree = BVHTree.FromPolygons(*(lambda lists: ([p for ps, _ in lists for p in ps], [[i + base for i in f] for (_, fs), base in zip(lists, np.cumsum([0] + [len(ps) for ps, _ in lists]).tolist()) for f in fs]))(
    [(read(o.data.vertices, "co", 3).tolist(), [tuple(p.vertices) for p in o.data.polygons]) for o, _ in parts if o.name.split(".")[0] not in fine]))
for obj, _ in parts:
    mark = obj.data.attributes.new("lit", "FLOAT", "POINT")
    mark.data.foreach_set("value", [1.0 if obj.name.split(".")[0] in free else 0.0] * len(obj.data.vertices))
everything = c.join(NAME, [obj for obj, _ in parts])
everything.data.shade_smooth()
everything.data.set_sharp_from_angle(angle=math.radians(50))
colors = everything.data.color_attributes["Col"].data
rays = [Vector((math.cos(a) * math.sqrt(1 - z * z), math.sin(a) * math.sqrt(1 - z * z), z)) for z, a in (((n + 0.5) / 16, n * 2.39996) for n in range(16))]
painted = read(colors, "color", 4)
lit = read(everything.data.attributes["lit"].data, "value", 1)[:, 0]
for index, (spot, normal) in enumerate(zip(read(everything.data.vertices, "co", 3).tolist(), read(everything.data.vertices, "normal", 3).tolist())):
    if lit[index] > 0.5:
        continue
    n = Vector(normal)
    basis, start = n.to_track_quat("Z", "Y"), Vector(spot) + n * 0.006
    blocked = 0
    for ray in rays:
        hit = solid_tree.ray_cast(start, basis @ ray, 0.22)
        if hit[0]:
            blocked += 1 - hit[3] / 0.22
    painted[index, 0] *= 1 - 0.95 * min(1, blocked / len(rays) * 1.25)
colors.foreach_set("color", painted.ravel())
everything.data.attributes.remove(everything.data.attributes["lit"])

everything.parent = rig
everything.modifiers.new("Armature", "ARMATURE").object = rig
print("triangles", sum(len(p.vertices) - 2 for p in everything.data.polygons), "bones", len(arm_data.bones))


# What the face can do, as shape keys ----------------------------------------
everything.shape_key_add(name="Basis")
rest = np.empty(len(everything.data.vertices) * 3, np.float32)
everything.data.vertices.foreach_get("co", rest)
for name in heads.EXPRESSIONS:
    layer = everything.data.attributes.get("move_" + name)
    go = np.empty(len(rest), np.float32)
    layer.data.foreach_get("vector", go)
    key = everything.shape_key_add(name=name)
    key.data.foreach_set("co", rest + go)
for name in heads.EXPRESSIONS:
    everything.data.attributes.remove(everything.data.attributes["move_" + name])

if "scene" in option:       # for looking at it, see person_preview.py
    bpy.ops.wm.save_as_mainfile(filepath=option["scene"])
actions = pilot_motion.animate(rig, ME["style"] == "swordsman")
rig.animation_data.action = actions["Idle"]
bpy.context.scene.frame_set(1)
if "scene" in option:
    bpy.ops.wm.save_as_mainfile(filepath=option["scene"])
os.makedirs(os.path.dirname(OUTPUT), exist_ok=True)
c.export_fbx(OUTPUT, [rig, everything], animations=True, colors="LINEAR")
