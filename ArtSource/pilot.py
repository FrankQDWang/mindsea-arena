"""Builds the two pilots (修士): a young wanderer with a sword case on his back, and with "elder" the old master in a torn cape.

Run: blender --background --python-exit-code 1 --python ArtSource/pilot.py -- <output.fbx> [elder] [skin=<dir for the painted face>] [preview=<dir>] [cache=<dir>]
Needs the MPFB add-on (see docs/art.md), so do not pass --factory-startup. The cloth takes a few minutes; with a
cache folder it is only simulated again when a piece has changed its cut.
Blender space: Z up, the character faces -Y. Units are metres.
"""
import math
import os
import random
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector, noise
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c  # noqa: E402
import pilot_body  # noqa: E402
import pilot_clothes as k  # noqa: E402
import pilot_face  # noqa: E402
import pilot_motion  # noqa: E402

args = sys.argv[sys.argv.index("--") + 1:]
OUTPUT = os.path.abspath(args[0])
ELDER = "elder" in args
option = {a.split("=")[0]: a.split("=")[1] for a in args if "=" in a}
if "cache" in option:
    k.CACHE = os.path.join(os.path.abspath(option["cache"]), "elder" if ELDER else "young")
    os.makedirs(k.CACHE, exist_ok=True)
for old in list(bpy.data.objects):
    bpy.data.objects.remove(old)
random.seed(5)
rng = random.Random(8)

ROBE = c.material("Robe", (0.16, 0.03, 0.025) if ELDER else (0.03, 0.06, 0.08), 0.8)
INNER = c.material("RobeInner", (0.26, 0.24, 0.21), 0.85)
TRIM = c.material("Trim", (0.24, 0.20, 0.13), 0.7)
SASH = c.material("ElderSash" if ELDER else "Sash", (0.07, 0.055, 0.05) if ELDER else (0.14, 0.035, 0.03), 0.7)
CAPE = c.material("Cape", (0.06, 0.045, 0.045), 0.9)
LEATHER = c.material("Leather", (0.075, 0.05, 0.035), 0.55)
WOOD = c.material("Wood", (0.05, 0.03, 0.022), 0.45)
TROUSER = c.material("Trouser", (0.03, 0.028, 0.028), 0.9)
SKIN = c.material("Skin", (0.55, 0.38, 0.29), 0.55)
FACE = c.material("ElderFace" if ELDER else "Face", (0.55, 0.38, 0.29), 0.55)
HAIR = c.material("ElderHair" if ELDER else "Hair", (0.42, 0.41, 0.40) if ELDER else (0.022, 0.018, 0.018), 0.5)
FUR = c.material("Fur", (0.10, 0.075, 0.06), 0.8)
GOLD = c.material("Gold", (0.50, 0.36, 0.17), 0.4, 0.9)
EYE = c.material("Eye", (0.02, 0.012, 0.008), 0.15)
IRIS = c.material("Iris", (0.10, 0.05, 0.025), 0.15)
EYE_WHITE = c.material("EyeWhite", (0.55, 0.52, 0.48), 0.3)

FRONT, UP = k.FRONT, k.UP
body = k.Body(pilot_body.make_body(ELDER))
J = body.joints
WAIST = body.waist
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
    return BVHTree.FromPolygons([v.co for v in obj.data.vertices], [tuple(p.vertices) for p in obj.data.polygons])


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


# The skin that shows -------------------------------------------------------
def share(i, *bones):
    return sum(body.weights[i].get(b, 0) for b in bones)


shown = [f for f in body.faces if all(share(i, "head", "neck") > 0.35 or share(i, "hand_l", "hand_r") > 0.05 or body.points[i].z > J["neck_01"][0].z - 0.05 and abs(body.points[i].x) < 0.09 for i in f)]
used = sorted({i for f in shown for i in f})
index = {i: n for n, i in enumerate(used)}
face = c.mesh_object("skin", [body.points[i] for i in used], [tuple(index[i] for i in f) for f in shown], SKIN)
face.data.materials.append(FACE)
of_head = [f for f in shown if all(share(i, "hand_l", "hand_r") < 0.05 for i in f)]
wrap = pilot_face.Wrap([body.points[i] for i in used if body.weights[i].get("head", 0) + body.weights[i].get("neck", 0) > 0.35])
layer = face.data.uv_layers.new(name="UV").data
for poly, f in zip(face.data.polygons, shown):
    corners = [body.points[i] for i in f]
    head = all(share(i, "hand_l", "hand_r") < 0.05 for i in f)
    poly.material_index = 1 if head else 0
    for loop, spot in zip(poly.loop_indices, wrap.uvs(corners) if head else [(p.x, p.z) for p in corners]):
        layer[loop].uv = spot
source = [body.weights[i] for i in used]
part(face, lambda p, i: source[i])

HEAD = only("head")
head_points = [body.points[i] for i in used if body.weights[i].get("head", 0) > 0.8]
CROWN_Z = max(p.z for p in head_points)
eyes = {}
for side, sign in (("l", 1), ("r", -1)):
    ball = [p for p, m in zip(body.points, body.marks) if "helper-%s-eye" % side in m]
    centre = sum(ball, Vector()) / len(ball)
    radius = max((p - centre).length for p in ball) * 0.985
    eyes[side] = (centre, radius)
    eye = c.ellipsoid("eye", (0, 0, 0), (radius, radius, radius), EYE_WHITE, 48, 60, lambda p: Vector((p.x, p.z, p.y)))
    eye.data.materials.append(EYE)
    eye.data.materials.append(IRIS)
    look = Vector((sign * 0.03, -1, -0.02)).normalized()
    for poly in eye.data.polygons:
        off = math.degrees(poly.center.normalized().angle(look))
        poly.material_index = 1 if off < 11 or 25 < off < 28 else 2 if off < 25 else 0       # pupil, a dark ring, and the iris between them
    for v in eye.data.vertices:
        v.co += centre
    # The upper lid and its lashes throw a shadow on the eye.
    k.paint(eye, [1.0] * len(eye.data.vertices))
    for v in eye.data.vertices:
        eye.data.color_attributes["Col"].data[v.index].color = (0.35 + 0.65 * lerp01(centre.z + radius * 0.42 - v.co.z, 0, radius * 0.34), 1, 0, 1)
    part(eye, HEAD)

if "skin" in option:
    pilot_face.paint(body, wrap, of_head, eyes, ELDER, os.path.join(os.path.abspath(option["skin"]), FACE.name))

# Clothes -------------------------------------------------------------------
below = [f for f in body.faces if any(share(i, "head") < 0.9 for i in f)]      # without the head, so a new face does not mean new cloth
standing = {i: n for n, i in enumerate(sorted({i for f in below for i in f}))}
stand = c.mesh_object("stand", [body.points[i] for i in standing], [tuple(standing[i] for i in f) for f in below], SKIN)
k.solid(stand)


def torso_face(p, f):
    return WAIST - 0.05 < p.z and all(share(i, "forearm_l", "forearm_r", "hand_l", "hand_r") < 0.1 and share(i, "head") < 0.02 and share(i, "neck") < 0.55 and share(i, "upperarm_l", "upperarm_r") < 0.92 for i in f)


NECK = J["neck_01"][0].z
V_TOP, V_LOW = 0.066, WAIST + 0.10


def opening(z):
    """Half the width of the robe's opening at height z. The wearer's left side crosses over the right."""
    return -0.045 + (V_TOP + 0.045) * lerp01(z, V_LOW, NECK + 0.02) ** 0.9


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


inner_top = body.shell("inner_top", lambda p, i: 0.007, INNER, lambda p, f: torso_face(p, f) and p.y < 0.03 and p.z > WAIST and abs(p.x) < 0.13)
loosen(inner_top, 6, lambda p: False)
part(inner_top, like_body)

torso = body.shell("torso", lambda p, i: 0.020 + 0.010 * lerp01(p.z, WAIST + 0.02, WAIST + 0.16) * lerp01(NECK - p.z, 0.02, 0.12), ROBE,
                   lambda p, f: torso_face(p, f) and not (p.y < 0 and p.z > V_LOW - 0.02 and abs(p.x) < opening(p.z)))
loosen(torso, 14, lambda p: False)
rim = [WAIST - 0.02 > v.co.z or v.co.z > NECK + 0.005 or (v.co.y < 0 and abs(v.co.x) < opening(v.co.z) + 0.03) for v in torso.data.vertices]
arm_hole = [like_body(v.co) for v in torso.data.vertices]
k.drape(torso, [1.0 if r or w.get("upperarm_l", 0) + w.get("upperarm_r", 0) > 0.75 else 0.02 for r, w in zip(rim, arm_hole)], 26, bend=0.35, grow=0.07, key="torso")
part(torso, like_body)
torso_tree = tree_of(torso)
inner_tree = tree_of(inner_top)


def on_chest(x, z, lift):
    """A point on the clothes in front of the body."""
    hits = [t.ray_cast(Vector((x, -0.6, z)), Vector((0, 1, 0))) for t in (torso_tree, inner_tree, body.tree)]
    best = min((h for h in hits if h[0]), key=lambda h: h[0].y)
    return best[0] + Vector((0, -lift, 0)), best[1] if best[1].y < 0 else -best[1]


def collar(name, sign, inset, half, mat, lift, low, thickness=0.007):
    points, normals = [], []
    for i in range(9):          # round the back of the neck
        a = math.radians(90 - 98 * i / 8)
        p = Vector((0.078 * math.cos(a), 0.012 + 0.074 * math.sin(a), NECK + 0.040 - 0.020 * (i / 8) ** 2))
        points.append(Vector((sign * p.x, p.y, p.z)))
        normals.append(Vector((sign * math.cos(a), math.sin(a), 0.25)).normalized())
    for i in range(1, 25):
        z = NECK + 0.015 + (low - NECK - 0.015) * i / 24
        x = opening(z) - inset
        p, n = on_chest(sign * x, z, lift)
        points.append(p)
        normals.append(n)
    for _ in range(5):
        points = [points[0]] + [(a + 2 * b + d) / 4 for a, b, d in zip(points, points[1:], points[2:])] + [points[-1]]
        normals = [normals[0]] + [(a + 2 * b + d).normalized() for a, b, d in zip(normals, normals[1:], normals[2:])] + [normals[-1]]
    part(k.band(name, points, normals, half, mat, thickness), like_body)


for sign, lift in ((-1, 0.004), (1, 0.013)):
    collar("collar_inner", sign, 0.026, 0.017, INNER, lift - 0.001, WAIST + 0.20)
    collar("collar", sign, -0.004, 0.026, TRIM, lift + 0.004, WAIST + 0.01, 0.010)

long = 0.13 if ELDER else 0.17
inner = k.skirt(body, "inner", INNER, WAIST, 0.09, 0.36, FRONT + 0.5, 2 * math.pi + 0.55, 0.012, columns=130, rows=34, seed=1, key="inner")
part(inner, skirt_weights)
k.solid(inner, 0.004, True)
under = tree_of(inner)
print("inner", [round(max(v.co[n] for v in inner.data.vertices), 2) for n in range(3)])
outer = k.skirt(body, "outer", ROBE, WAIST + 0.012, long, 0.43, FRONT + 0.30, 2 * math.pi - 0.60, 0.030, columns=150, rows=36, seed=5, uneven=0.10, pleat=0.014, over=under, key="outer")
part(outer, skirt_weights)
print("outer", [(round(min(v.co[n] for v in outer.data.vertices), 2), round(max(v.co[n] for v in outer.data.vertices), 2)) for n in range(3)])
inner.modifiers.clear()
for obj in (inner, outer):
    c.modify(obj, "SOLIDIFY", thickness=0.005, offset=1)

for side in "lr":
    wide, drop, reach = (0.10, 0.27, 0.97) if ELDER else (0.080, 0.17, 0.90)
    arm = k.sleeve(body, side, "sleeve_" + side, ROBE, reach, wide, drop, key="sleeve_" + side)
    arm.data.materials.append(TRIM)
    columns = 52
    layer = arm.data.uv_layers.active.data
    for n, poly in enumerate(arm.data.polygons):
        row = n // columns
        if row >= 30:       # the hem of the sleeve: a woven border, its UV across it from 0 to 1
            poly.material_index = 1
            for loop in poly.loop_indices:
                r = arm.data.loops[loop].vertex_index // columns
                layer[loop].uv = (layer[loop].uv.x, (r - 30) / 3)
    shoulder, wrist = J["upperarm_" + side][0], J["hand_" + side][0]
    along = (wrist - shoulder).normalized()
    down = (-UP + along * along.dot(UP)).normalized()

    def sleeve_weights(p, i, side=side, shoulder=shoulder, along=along, down=down):
        a, d = (p - shoulder).dot(along), (p - shoulder).dot(down)
        length = (J["hand_" + side][0] - shoulder).length
        chest = 1 - lerp01(a, -0.06, 0.05)
        fore = lerp01(a, length * 0.42, length * 0.60)
        bag = lerp01(d, 0.045, 0.20) * lerp01(a, 0.16, 0.36)
        tip = bag * lerp01(d, 0.14, 0.30)
        return {"clav_" + side: chest, "upperarm_" + side: (1 - chest) * (1 - fore) * (1 - bag), "forearm_" + side: (1 - chest) * fore * (1 - bag),
                "sleeve_" + side: (1 - chest) * (bag - tip), "sleeve_" + side + "2": (1 - chest) * tip}

    c.modify(arm, "SOLIDIFY", thickness=0.005, offset=1)
    part(arm, sleeve_weights)
    # Under it the forearm is wrapped.
    fore = "forearm_" + side
    wrap = body.shell("wrap", lambda p, i: 0.007 + 0.0025 * math.sin(((p - shoulder).dot(along)) * 190), LEATHER if not ELDER else INNER,
                      lambda p, f: all(share(i, fore) > 0.35 and share(i, "hand_" + side) < 0.62 or share(i, fore) > 0.02 and share(i, "upperarm_" + side) > 0.2 for i in f))
    part(wrap, like_body)


bpy.data.objects.remove(stand)


# Belt ----------------------------------------------------------------------
def hoop(name, z, half, mat, lift, thickness, wave=0.0, tilt=0.0):
    points, normals = [], []
    tree = tree_of(outer)
    for i in range(73):
        a = FRONT + 2 * math.pi * i / 72
        d = Vector((math.cos(a), math.sin(a), 0))
        at = Vector((0, 0.012, z + tilt * math.cos(a) + wave * math.sin(3 * a + 1)))
        r = max((body.girth(a, z + dz, 0.0) - Vector((0, 0.012, z + dz))).length for dz in (-0.05, 0, 0.05)) + 0.042 + lift
        points.append(at + d * r)
        normals.append(d)
    for _ in range(3):
        ring = points[:-1]
        points = [(ring[i - 1] + 2 * ring[i] + ring[(i + 1) % 72]) / 4 for i in range(72)]
        points.append(points[0].copy())
    return part(k.band(name, points, normals, half, mat, thickness), lambda p, i: {"spine": 0.45, "hips": 0.55})


hoop("sash", WAIST + 0.030, 0.062, SASH, 0.000, 0.010)
hoop("sash_fold", WAIST + 0.052, 0.022, SASH, 0.008, 0.008, 0.004)
hoop("sash_fold", WAIST + 0.010, 0.026, SASH, 0.007, 0.008, 0.005, 0.004)
hoop("belt", WAIST + 0.022, 0.015, LEATHER, 0.019, 0.006, 0, 0.008)


def belt_at(a, z, lift=0.0):
    p = body.girth(a, z, 0.062 + lift)
    return p, Vector((math.cos(a), math.sin(a), 0))


p, n = belt_at(FRONT, WAIST + 0.014, 0.012)
part(c.loft("buckle", [[p + n * d + Vector((x * q, 0, z * q)) for x, z in ((0.028, 0), (0.018, 0.026), (-0.018, 0.026), (-0.028, 0), (-0.018, -0.026), (0.018, -0.026))] for d, q in ((-0.01, 1), (0.004, 1), (0.008, 0.8))], GOLD, smooth=False), only("spine"))
k.solid(outer, 0.004, True)
for a, length, half, seed in ((FRONT + 0.24, 0.62, 0.026, 1), (FRONT + 0.33, 0.50, 0.024, 2), (math.pi / 2 + 0.12, 0.74, 0.030, 3), (math.pi / 2 - 0.10, 0.60, 0.030, 4)):
    p, n = belt_at(a, WAIST, 0.030)
    part(k.ribbon(body, "ribbon%d" % seed, p, (-UP + n * 0.42).normalized(), length, half, SASH, n, key="ribbon%d" % seed), skirt_weights)
outer.modifiers.clear()
p, n = belt_at(FRONT + 0.27, WAIST + 0.012, 0.022)
part(c.ellipsoid("knot", p, (0.030, 0.022, 0.026), SASH, 14, 10), only("hips"))
p, n = belt_at(math.pi / 2, WAIST + 0.012, 0.022)
part(c.ellipsoid("knot", p, (0.034, 0.022, 0.028), SASH, 14, 10), only("hips"))
hang, n = belt_at(FRONT - 0.75, WAIST - 0.01, 0.022)
part(c.tube("cord", [hang, hang - UP * 0.10 + n * 0.02, hang - UP * 0.17 + n * 0.03], [0.0035] * 3, LEATHER, 6), skirt_weights)
gourd = hang - UP * 0.235 + n * 0.045       # a small bottle gourd
part(c.loft("gourd", [c.ellipse(gourd + UP * z, (r, 0, 0), (0, r, 0), 16) for z, r in ((0.072, 0.006), (0.066, 0.010), (0.055, 0.012), (0.044, 0.024), (0.028, 0.029), (0.012, 0.022), (0.004, 0.018), (-0.010, 0.030), (-0.032, 0.041), (-0.054, 0.034), (-0.068, 0.010))], WOOD), lambda p, i: skirt_weights(gourd))

# Trousers and boots ---------------------------------------------------------
for side in "lr":
    knee, ankle, toe = J["calf_" + side][0], J["foot_" + side][0], J["ball_" + side][1]
    leg = body.shell("trouser", lambda p, i: 0.004, TROUSER,
                     lambda p, f: all(share(i, "thigh_" + side, "shin_" + side) > 0.5 for i in f) and p.z < 0.94, cuts=0)
    part(leg, like_body)
    shaft = [(ankle.lerp(knee, t), r) for t, r in ((-0.12, 0.052), (0.02, 0.050), (0.14, 0.052), (0.34, 0.057), (0.50, 0.063), (0.53, 0.060))]
    part(c.loft("shaft", [c.ellipse(q + Vector((0, 0.006, 0)), (r, 0, 0), (0, r * 1.08, 0), 20) for q, r in shaft], LEATHER, False, False), lambda p, i, side=side, z=ankle.z: {"shin_" + side: lerp01(p.z, z - 0.01, z + 0.06), "foot_" + side: 1 - lerp01(p.z, z - 0.01, z + 0.06)})
    for t in (0.10, 0.46):
        q = ankle.lerp(knee, t)
        r = 0.055 if t < 0.3 else 0.065
        part(k.band("strap", [q + Vector((math.cos(a) * r, 0.006 + math.sin(a) * r * 1.08, 0)) for a in (2 * math.pi * n / 24 for n in range(25))], [Vector((math.cos(2 * math.pi * n / 24), math.sin(2 * math.pi * n / 24), 0)) for n in range(25)], 0.012, SASH, 0.005), only("shin_" + side))
    ahead = (toe - ankle) * Vector((1, 1, 0))
    ahead.normalize()
    across = Vector((-ahead.y, ahead.x, 0))
    heel = Vector((ankle.x, ankle.y, 0)) - ahead * 0.075
    rows = [(0.0, 0.026, 0.050, 0.052), (0.03, 0.041, 0.056, 0.058), (0.08, 0.044, 0.060, 0.060), (0.14, 0.045, 0.042, 0.042), (0.20, 0.050, 0.032, 0.032), (0.25, 0.046, 0.026, 0.026), (0.285, 0.026, 0.017, 0.022)]
    part(c.loft("boot", [[heel + ahead * d + across * w * math.cos(a) + UP * max(0.002, z + h * math.sin(a)) for a in (2 * math.pi * n / 20 for n in range(20))] for d, w, h, z in rows], LEATHER), only("foot_" + side))


# Hair: strips of painted strands -------------------------------------------
def strip(name, points, widths, normals, mat=HAIR, shade=1.0, combed=False):
    rows, uvs = [], []
    last = len(points) - 1
    column = rng.randrange(4) / 4
    for i, q in enumerate(points):
        ahead = (points[min(i + 1, last)] - points[max(i - 1, 0)]).normalized()
        out = normals[i] if isinstance(normals, list) else normals
        side = ahead.cross(out)
        side = side.normalized() if side.length > 1e-4 else Vector((1, 0, 0))
        up = side.cross(ahead).normalized()
        w = widths(i / last)
        rows.append([q - side * w - up * w * 0.25, q + up * w * 0.12, q + side * w - up * w * 0.25])
        v = 0.10 + 0.80 * (i / last) ** 0.55 if combed else 1 - i / last      # combed hair begins with its fine ends, so no line shows on the forehead
        uvs.append([(column + x, v) for x in (0.005, 0.125, 0.245)])
    obj = k.sheet(name, rows, uvs, mat)
    obj.data.color_attributes["Col"].data.foreach_set("color", [x for _ in range(len(obj.data.vertices)) for x in (shade, 1, 0, 1)])
    return obj


scalp = [i for i in used if "scalp" in body.marks[i]]
middle = sum((body.points[i] for i in scalp), Vector()) / len(scalp)
skull = Vector((0, middle.y + 0.005, CROWN_Z - 0.085))
TIE = Vector((0, skull.y + 0.055, CROWN_Z + 0.012)) if not ELDER else Vector((0, skull.y + 0.030, CROWN_Z + 0.020))
top_tree = BVHTree.FromPolygons(body.points, [f for f in body.faces if all(body.weights[i].get("head", 0) > 0.5 for i in f)])


def on_skull(q, lift):
    d = (q - skull).normalized()
    hit = top_tree.ray_cast(skull + d * 0.4, -d)
    return (hit[0] if hit[0] else q) + d * lift, d


edge = [i for i in scalp if any("scalp" not in body.marks[j] for f in shown if i in f for j in f)]
inner = set(scalp) - set(edge)       # the rim itself is only painted on the skin
cap = body.shell("cap", lambda p, i: 0.0035, HAIR, lambda p, f: all(i in inner for i in f), cuts=0)
layer = cap.data.uv_layers.active.data
for i in range(len(layer)):
    q = cap.data.vertices[cap.data.loops[i].vertex_index].co - skull
    layer[i].uv = (0.02 + 0.2 * abs(math.atan2(q.x, q.y) / math.pi), 0.75 + 0.2 * abs(math.sin(q.z * 30)))      # the thick upper part of the picture
cap.data.color_attributes["Col"].data.foreach_set("color", [x for _ in range(len(cap.data.vertices)) for x in (0.55, 1, 0, 1)])
part(cap, HEAD)

roots = sorted(edge, key=lambda i: math.atan2(body.points[i].x, body.points[i].y))
picked = []
for ring, count in ((0.0, 420), (0.10, 150), (0.50, 50)):
    for n in range(count):
        q = body.points[roots[int(n * len(roots) / count)]]
        # No straight edge: some hairs begin a little further in.
        picked.append((q.lerp(TIE, ring + (rng.uniform(0, 0.07) if ring else rng.uniform(-0.05, 0.06))), ring))
for q, ring in picked:
    if ELDER and ring == 0 and q.y > skull.y + 0.02 and rng.random() < 0.5:
        continue
    points, normals = [], []
    for i in range(9):
        t = i / 8
        at = q.lerp(TIE, t)
        spot, d = on_skull(at, 0.0030 + 0.007 * math.sin(math.pi * min(1, t * 1.1)) + ring * 0.005 + rng.uniform(0, 0.0025))
        points.append(spot.lerp(TIE, t ** 5))
        normals.append(d)
    points[0] -= normals[0] * 0.004
    part(strip("comb", points, lambda t: 0.0082 * (1 - 0.35 * t), normals, shade=rng.uniform(0.75, 1.0), combed=True), HEAD)

HAIR_BONES = [TIE + Vector((0, 0.02, 0.0)), Vector((0, skull.y + 0.17, CROWN_Z - 0.24)), Vector((0, skull.y + 0.185, CROWN_Z - 0.46)), Vector((0, skull.y + 0.17, CROWN_Z - 0.70))]


def hair_weights(p, i=None):
    z = [b.z for b in HAIR_BONES]
    if p.z > z[0] - 0.04:
        return {"head": 1}
    t = lerp01(z[0] - 0.04 - p.z, 0, 0.10)
    if p.z > (z[1] + z[2]) / 2 + 0.06:
        low = lerp01(z[1] + 0.06 - p.z, 0, 0.12)
        return {"head": 1 - t, "hair_1": t * (1 - low), "hair_2": t * low}
    low = lerp01(z[2] + 0.06 - p.z, 0, 0.12)
    return {"hair_2": 1 - low, "hair_3": low}


def tail(start, count, length, spread, bulge, half):
    for n in range(count):
        u, v = rng.uniform(-1, 1), rng.uniform(-1, 1)
        end = length * rng.uniform(0.62, 1.0)
        points = []
        for i in range(15):
            t = i / 14
            out = bulge * (1 - math.exp(-t * 7))
            fan = min(1, t * 3)
            points.append(start + Vector((u * spread * fan * (1 - 0.35 * t) + 0.012 * math.sin(t * 6 + n), out + v * spread * 0.55 * fan + 0.02 * math.sin(t * 4 + n * 0.7), 0.05 * math.sin(min(1, t * 6) * math.pi) * (1 if not ELDER else 0.2) - end * t ** 1.12)))
        part(strip("tail", points, lambda t: half * (0.55 + 0.6 * math.sin(math.pi * min(1, t * 1.3 + 0.12))) * (1 - t ** 5 * 0.7), Vector((u * 0.8, 1, 0.1)).normalized(), shade=rng.uniform(0.65, 1.0)), hair_weights)


if ELDER:
    tail(Vector((0, skull.y + 0.075, CROWN_Z - 0.10)), 46, 0.66, 0.085, 0.055, 0.015)
else:
    tail(TIE, 52, 0.72, 0.050, 0.105, 0.0135)
bun = [strip("bun", [TIE + Vector((0.030 * math.cos(a) * math.sin(b), 0.030 * math.sin(a) * math.sin(b), 0.022 + 0.032 * math.cos(b))) for b in (math.pi * (0.08 + 0.9 * i / 8) for i in range(9))], lambda t: 0.013, Vector((math.cos(a), math.sin(a), 0.3)).normalized()) for a in (2 * math.pi * n / 12 for n in range(12))]
for obj in bun:
    part(obj, HEAD)
for sign in (-1, 1):            # locks that have come loose: two long ones frame the face, thin ones hang before the ears
    for n in range(4 if not ELDER else 3):
        q, d = on_skull(skull + Vector((sign * (0.034 + 0.004 * n), -0.058 + 0.004 * n, 0.072 - 0.004 * n)), 0.001)
        end = rng.uniform(0.25, 0.33) if not ELDER else rng.uniform(0.18, 0.26)
        points = [q + Vector((sign * (0.048 * math.sin(min(1, t * 2.6) * math.pi / 2) - 0.020 * t * t + 0.004 * math.sin(t * 7 + n)), -0.020 * math.sin(t * 3.0) + 0.012 * t, -end * t ** 1.25 + 0.010 * math.sin(min(1, t * 3) * math.pi))) for t in (i / 15 for i in range(16))]
        part(strip("lock", points, lambda t: 0.0062 * (0.55 + 0.7 * math.sin(math.pi * min(1, t * 1.2 + 0.1))) * (1 - 0.65 * t ** 3), (d + Vector((sign * 0.7, -0.6, 0))).normalized(), shade=rng.uniform(0.8, 1)), HEAD)
    for n in range(7):
        q, d = on_skull(skull + Vector((sign * 0.066, -0.052 + 0.007 * n, 0.030 - 0.003 * n)), 0.002)
        end = rng.uniform(0.06, 0.17)
        points = [q + Vector((sign * (0.010 * math.sin(t * 2.4) + 0.003 * math.sin(t * 9 + n)), -0.006 * math.sin(t * 2.6), -end * t ** 1.1)) for t in (i / 9 for i in range(10))]
        part(strip("wisp", points, lambda t: 0.0042 * (1 - 0.6 * t), d, shade=rng.uniform(0.7, 1)), HEAD)

if ELDER:       # moustache and beard
    chin = min((p for p in head_points if abs(p.x) < 0.01 and p.y < skull.y - 0.05), key=lambda p: p.z)
    mouth = sum((body.points[i] for i in used if "lips" in body.marks[i]), Vector()) / max(1, sum("lips" in body.marks[i] for i in used))

    def on_jaw(x, z, lift=0.002):
        hit = top_tree.ray_cast(Vector((x, -0.4, z)), Vector((0, 1, 0)))
        return (hit[0] if hit[0] else Vector((x, chin.y, z))) + Vector((0, -lift, 0))

    for n in range(54):
        x = rng.uniform(-0.046, 0.046)
        z = mouth.z - 0.020 - 0.022 * rng.random() + 0.40 * max(0, abs(x) - 0.018)
        start = on_jaw(x, z)
        end = rng.uniform(0.13, 0.27) * (1 - 7 * abs(x))
        points = [start + Vector((-x * 0.75 * t + 0.006 * math.sin(t * 5 + n), -0.022 * math.sin(t * 2.2) - 0.006 + 0.03 * t * t, -end * t)) for t in (i / 9 for i in range(10))]
        part(strip("beard", points, lambda t: 0.0088 * (1 - 0.55 * t), Vector((x * 6, -1, 0.1)).normalized(), shade=rng.uniform(0.7, 1)), HEAD)
    for sign in (-1, 1):
        for n in range(6):
            start = on_jaw(sign * (0.004 + 0.003 * n), mouth.z + 0.013)
            points = [start + Vector((sign * (0.030 * math.sin(t * 1.7)), -0.007 * math.sin(t * 3) - 0.002 * n, -0.10 * t ** 1.6 - 0.010 * t)) for t in (i / 8 for i in range(9))]
            part(strip("moustache", points, lambda t: 0.0058 * (1 - 0.6 * t), Vector((sign * 0.4, -1, 0.2)).normalized()), HEAD)
    part(c.loft("crown", [c.ellipse(TIE + UP * z, (r, 0, 0), (0, r, 0), 24) for z, r in ((-0.016, 0.034), (-0.011, 0.039), (0.022, 0.036), (0.046, 0.030), (0.052, 0.020))], GOLD), HEAD)
    plate = [(0.0, -0.013), (0.024, -0.008), (0.028, 0.022), (0.016, 0.054), (0.0, 0.084), (-0.016, 0.054), (-0.028, 0.022), (-0.024, -0.008)]
    part(c.loft("plate", [[TIE + Vector((x * q, -0.038 - lift, 0.02 + (z - 0.02) * q)) for x, z in plate] for q, lift in ((1.0, 0.0), (1.0, 0.004), (0.76, 0.008))], GOLD, smooth=False), HEAD)
else:
    part(c.loft("cuff", [c.ellipse(TIE + UP * z, (r, 0, 0), (0, r, 0), 20) for z, r in ((-0.012, 0.028), (-0.008, 0.033), (0.010, 0.031), (0.014, 0.027))], GOLD), HEAD)
    for sign in (-1, 1):
        points = c.smooth_path([TIE + Vector((sign * 0.02, 0.030, 0.0)), TIE + Vector((sign * 0.045, 0.10, -0.03)), TIE + Vector((sign * 0.055, 0.150, -0.20)), TIE + Vector((sign * 0.07, 0.165, -0.42)), TIE + Vector((sign * 0.065, 0.160, -0.60))], 5)
        ribbon = k.sheet("tie", [[q - Vector((0.011, 0.003 * sign, 0)), q + Vector((0.011, -0.003 * sign, 0))] for q in points], [[(0, i * 0.03), (0.022, i * 0.03)] for i in range(len(points))], SASH, lambda r, kk: (len(points) - 1 - r) * 0.03)
        part(ribbon, hair_weights)
part(c.loft("pin", [c.ellipse(TIE + Vector((x, 0, 0.006)), (0, r, 0), (0, 0, r), 8) for x, r in ((-0.105, 0.0015), (-0.04, 0.0035), (0.075, 0.004), (0.082, 0.007), (0.098, 0.006), (0.104, 0.002))], GOLD), HEAD)

# What each of them carries --------------------------------------------------
if ELDER:       # a torn travelling cape over the shoulders
    CAPE_TOP, CAPE_LOW = NECK + 0.02, 0.42
    trees = [tree_of(o) for o in (torso, outer)]
    rows, uvs = [], []
    cr, cc = 44, 74
    for r in range(cr):
        t = r / (cr - 1)
        row, line = [], []
        for n in range(cc):
            q = 2 * n / (cc - 1) - 1
            a = math.pi / 2 - q * (1.75 + 0.15 * t)
            d = Vector((math.cos(a), math.sin(a), 0))
            over = min(1, t / 0.16)                                    # first out over the shoulders, then down
            radius = 0.085 + 0.185 * math.sin(over * math.pi / 2) * (0.72 + 0.28 * abs(math.cos(a))) + 0.10 * max(0, t - 0.16) + 0.014 * math.sin(n * 0.75) * over
            z = CAPE_TOP - 0.085 * over ** 2 - (CAPE_TOP - CAPE_LOW - 0.085) * max(0, t - 0.16) / 0.84
            row.append(Vector((0, 0.022, z)) + d * radius)
            line.append((q * (0.25 + 0.55 * t), CAPE_TOP - z + 0.2 * over))
        rows.append(row)
        uvs.append(line)
    cape = k.sheet("cape", rows, uvs, CAPE, lambda r, n: min((cr - 1 - r) * 0.026, 0.05 + min(n, cc - 1 - n) * 0.02))
    for o in (torso, outer, *(o for o, _ in parts if o.name.startswith("sleeve"))):
        k.solid(o, 0.006, True)
    k.drape(cape, [1.0 if r < 3 else 0.0 for r in range(cr) for _ in range(cc)], 45, bend=0.8, weight=0.35, key="cape")
    for o, _ in parts:
        for mod in [m for m in o.modifiers if m.type == "COLLISION"]:
            o.modifiers.remove(mod)
    c.modify(cape, "SOLIDIFY", thickness=0.006, offset=1)
    CAPE_BONES = {name: [Vector((x * s, y, z)) for z, s, y in ((NECK - 0.10, 1, 0.16), (1.12, 1.15, 0.22), (0.80, 1.3, 0.26), (0.44, 1.4, 0.28))] for name, x in (("cape_l", 0.17), ("cape_m", 0.0), ("cape_r", -0.17))}

    def cape_weights(p, i=None):
        near = like_body(p)
        free = lerp01(NECK - 0.02 - p.z, 0.0, 0.16)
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

    part(cape, cape_weights)
    for n in range(420):        # a collar of coarse fur
        a = math.pi / 2 - (2 * rng.random() - 1) * 2.35
        ring = n % 6
        d = Vector((math.cos(a), math.sin(a), 0))
        wide = 1 + 0.45 * abs(math.cos(a))
        start = Vector((0, 0.022, NECK + 0.040 - 0.014 * ring)) + d * (0.078 + 0.018 * ring) * wide
        aside = Vector((-d.y, d.x, 0)) * rng.uniform(-0.035, 0.035)
        reach = rng.uniform(0.055, 0.085)
        points = [start + d * reach * t + aside * t * t + UP * (0.024 * math.sin(t * 2.6) - 0.065 * t * t) for t in (i / 5 for i in range(6))]
        part(strip("fur", points, lambda t: 0.016 * (1 - 0.5 * t), (UP + d * 0.4).normalized(), FUR, rng.uniform(0.6, 1.0)), like_body)
else:           # the sword case (剑匣), slung across the back
    CAPE_BONES = {}
    lean = Matrix.Rotation(math.radians(24), 4, "Y")
    seat = Vector((0, max(torso_tree.ray_cast(Vector((0, 0.6, z)), Vector((0, -1, 0)))[0].y for z in (1.18, 1.26, 1.34)) + 0.058, 1.20))
    at = lambda x, y, z: seat + lean @ Vector((x, y, z))
    outline = [(-0.075, -0.034), (0.075, -0.034), (0.082, -0.010), (0.070, 0.034), (-0.070, 0.034), (-0.082, -0.010)]
    grown = lambda q, z: [at(x * q, y * q, z) for x, y in outline]
    part(c.loft("case", [grown(q, z) for z, q in ((-0.56, 0.72), (-0.545, 0.84), (-0.40, 0.92), (0.0, 0.97), (0.40, 1.0), (0.455, 1.0), (0.46, 1.04), (0.50, 1.04), (0.515, 0.92))], WOOD, smooth=False), only("chest"))
    for z, half in ((-0.545, 0.030), (-0.30, 0.012), (0.10, 0.012), (0.36, 0.020)):
        part(c.loft("fitting", [grown(1.045 * q, z + h) for h, q in ((-half, 0.94), (-half, 1.0), (half, 1.0), (half, 0.94))], GOLD, False, False, smooth=False), only("chest"))
    for x in (-0.040, 0.0, 0.040):      # hilts looking out at the top
        base = at(x, 0.0, 0.50)
        axis = lean @ UP
        part(c.tube("hilt", [base + axis * z for z in (0, 0.02, 0.08, 0.14, 0.152, 0.17)], [0.011, 0.0105, 0.0095, 0.0105, 0.016, 0.010], LEATHER if x else SASH, 10), only("chest"))
        part(c.ellipsoid("pommel", base + axis * 0.168, (0.014, 0.014, 0.013), GOLD, 12, 8), only("chest"))
    def across_chest(t):                # the strap: over the right shoulder, down to the left hip
        z = NECK - 0.03 + (WAIST + 0.09 - NECK) * t
        x = -0.115 + 0.245 * t
        q, normal = on_chest(x, z, 0.020)
        return q, normal
    points, normals = zip(*[across_chest(i / 17) for i in range(18)])
    over_shoulder = [(at(-0.02, -0.03, 0.30), Vector((0, 1, 0.2))), (Vector((-0.125, 0.075, NECK - 0.002)), Vector((0, 0.6, 0.8)))]
    round_side = [(Vector((0.185, 0.0, WAIST + 0.08)), Vector((1, 0, 0))), (at(0.06, -0.03, -0.12), Vector((0.5, 1, 0)))]
    points = [q for q, _ in over_shoulder] + list(points) + [q for q, _ in round_side]
    normals = [v.normalized() for _, v in over_shoulder] + list(normals) + [v.normalized() for _, v in round_side]
    for _ in range(2):
        points = [points[0]] + [(a + 2 * b + d) / 4 for a, b, d in zip(points, points[1:], points[2:])] + [points[-1]]
    part(k.band("strap", points, normals, 0.019, LEATHER, 0.007), lambda p, i: {"chest": 0.75, "spine": 0.25} if p.z < 1.25 else {"chest": 1})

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

names = {b.name for b in arm_data.bones}
for obj, weights in parts:
    groups = {}
    for v in obj.data.vertices:
        w = sorted(((n, x) for n, x in weights(v.co, v.index).items() if x > 0.004), key=lambda e: -e[1])[:4]      # Unity keeps four
        total = sum(x for _, x in w)
        for name, x in w:
            assert name in names, name
            group = groups.get(name) or groups.setdefault(name, obj.vertex_groups.new(name=name))
            group.add([v.index], x / total, "REPLACE")

# How much of the sky each point sees, kept in the red channel --------------
everything = c.join("Cultivator", [obj for obj, _ in parts])
everything.data.shade_smooth()
everything.data.set_sharp_from_angle(angle=math.radians(50))
tree = tree_of(everything)
colors = everything.data.color_attributes["Col"].data
rays = [Vector((math.cos(a) * math.sqrt(1 - z * z), math.sin(a) * math.sqrt(1 - z * z), z)) for z, a in (((n + 0.5) / 20, n * 2.39996) for n in range(20))]
for v in everything.data.vertices:
    n = v.normal
    basis = n.to_track_quat("Z", "Y")
    blocked = 0
    for ray in rays:
        hit = tree.ray_cast(v.co + n * 0.006, basis @ ray, 0.22)
        if hit[0]:
            blocked += 1 - hit[3] / 0.22
    red, green, blue, _ = colors[v.index].color
    colors[v.index].color = (red * (1 - 0.95 * min(1, blocked / len(rays) * 1.25)), green, blue, 1)

everything.parent = rig
everything.modifiers.new("Armature", "ARMATURE").object = rig
print("triangles", sum(len(p.vertices) - 2 for p in everything.data.polygons), "bones", len(arm_data.bones))

actions = pilot_motion.animate(rig, ELDER)
rig.animation_data.action = actions["Idle"]
bpy.context.scene.frame_set(1)
if "preview" in option:
    folder = option["preview"]
    os.makedirs(folder, exist_ok=True)
    views = {"front": (1.5, -3.6, 1.35), "side": (3.9, -0.4, 1.2), "back": (-1.4, 3.6, 1.6)}
    for name, frame in (("Idle", 1), ("Fly", 11), ("FlyBack", 13), ("FlyRight", 13), ("Cast", 1), ("Cast", 8), ("Sweep", 2), ("Sweep", 7), ("Sweep", 12), ("Chop", 1), ("Chop", 8), ("Lift", 1), ("Lift", 8), ("Whirl", 6), ("Spell", 7), ("Spell", 11), ("Hit", 2), ("HitRight", 2), ("Defeat", 14), ("Down", 8), ("Down", 31), ("Raise", 1), ("Draw", 1)):
        rig.animation_data.action = actions[name]
        bpy.context.scene.frame_set(frame)
        for view, camera in views.items():
            c.render(os.path.join(folder, "%s_%02d_%s.png" % (name, frame, view)), camera, (0, 0, 0.92), (420, 520), 62)
    rig.animation_data.action = actions["Idle"]
    bpy.context.scene.frame_set(1)
    c.render(os.path.join(folder, "face.png"), (0.42, -1.05, CROWN_Z - 0.05), (0, 0, CROWN_Z - 0.13), (800, 800), 75)
    c.render(os.path.join(folder, "nape.png"), (0.7, 1.4, CROWN_Z), (0, 0, CROWN_Z - 0.25), (800, 800), 60)
    c.render(os.path.join(folder, "whole.png"), (1.2, -3.2, 1.3), (0, 0, 0.93), (800, 1000), 58)
    c.render(os.path.join(folder, "whole_back.png"), (-1.2, 3.2, 1.6), (0, 0, 0.93), (800, 1000), 58)
    for obj in [o for o in bpy.context.scene.objects if o.name.startswith("_preview")]:
        bpy.data.objects.remove(obj)

os.makedirs(os.path.dirname(OUTPUT), exist_ok=True)
c.export_fbx(OUTPUT, [rig, everything], animations=True, colors="LINEAR")
