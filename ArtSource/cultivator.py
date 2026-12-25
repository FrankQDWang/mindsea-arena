"""Builds the rigged cultivator (修士) with its animations.

Run: Blender --background --python ArtSource/cultivator.py -- <output.fbx> [preview_dir] [elder]
"elder" builds the second fighter: white hair, beard, tall crown and a shoulder yoke, on the same bones,
so both fighters share one set of clips.
Blender space: Z up, the character faces -Y. Units are metres.
"""
import math
import os
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c

args = sys.argv[sys.argv.index("--") + 1:]
ELDER = "elder" in args
args = [a for a in args if a != "elder"]
OUTPUT = os.path.abspath(args[0])
PREVIEW = os.path.abspath(args[1]) if len(args) > 1 else None

c.reset_scene()
ROBE = c.material("Robe", (0.09, 0.27, 0.33))
INNER = c.material("RobeInner", (0.80, 0.82, 0.78))
TRIM = c.material("Trim", (0.86, 0.84, 0.76))
SASH = c.material("Sash", (0.42, 0.10, 0.09))
SKIN = c.material("Skin", (0.86, 0.64, 0.52), 0.6)
HAIR = c.material("Hair", (0.60, 0.62, 0.65) if ELDER else (0.025, 0.022, 0.03), 0.45)
GOLD = c.material("Gold", (0.80, 0.58, 0.22), 0.3, 0.9)
BOOT = c.material("Boot", (0.05, 0.05, 0.06))
EYE = c.material("Eye", (0.02, 0.015, 0.02), 0.2)
EYE_WHITE = c.material("EyeWhite", (0.88, 0.87, 0.84), 0.4)
LIP = c.material("Lip", (0.66, 0.32, 0.29), 0.6)
JADE = c.material("Jade", (0.30, 0.62, 0.45), 0.25)
YOKE = c.material("Yoke", (0.075, 0.085, 0.125), 0.7)

SEG = 72
FRONT = -math.pi / 2
Z_UP = Vector((0, 0, 1))

# (z, half width, half depth, pleat amplitude)
ROBE_PROFILE = [
    (1.485, 0.062, 0.060, 0), (1.465, 0.105, 0.075, 0), (1.435, 0.175, 0.095, 0), (1.38, 0.190, 0.112, 0),
    (1.28, 0.178, 0.120, 0), (1.17, 0.150, 0.108, 0), (1.09, 0.138, 0.102, 0), (1.03, 0.146, 0.110, 0),
    (0.95, 0.172, 0.135, 0.002), (0.80, 0.205, 0.172, 0.006), (0.60, 0.245, 0.215, 0.012),
    (0.38, 0.290, 0.262, 0.018), (0.20, 0.325, 0.300, 0.023), (0.12, 0.340, 0.315, 0.025),
]


def profile_at(z):
    rows = ROBE_PROFILE
    if z >= rows[0][0]:
        return rows[0][1:]
    for hi, lo in zip(rows, rows[1:]):
        if z >= lo[0]:
            t = (hi[0] - z) / (hi[0] - lo[0])
            return tuple(a + (b - a) * t for a, b in zip(hi[1:], lo[1:]))
    return rows[-1][1:]


def on_robe(angle, z, offset=0.0):
    rx, ry, pleat = profile_at(z)
    phase = angle * 11 + 0.9 * math.sin(angle * 3 + 0.4)
    wave = pleat * (0.75 * math.cos(phase) + 0.30 * math.cos(2 * phase + 0.6) + 0.45 * math.cos(angle * 5 + 1.1))
    return Vector(((rx + offset + wave) * math.cos(angle), (ry + offset + wave) * math.sin(angle), z))


def ring(z, offset=0.0):
    return [on_robe(2 * math.pi * s / SEG, z, offset) for s in range(SEG)]


def dense(z_values, steps=2):
    out = []
    for a, b in zip(z_values, z_values[1:]):
        out += [a + (b - a) * i / steps for i in range(steps)]
    return out + [z_values[-1]]


parts = []  # (object, weight function: position -> {bone: weight})


def part(obj, weights):
    parts.append((obj, weights))
    return obj


def lerp01(value, lo, hi):
    return min(1.0, max(0.0, (value - lo) / (hi - lo)))


def torso_weights(p):
    if p.z > 1.0:
        up = lerp01(p.z, 1.02, 1.22)
        return {"spine": 1 - up, "chest": up}
    down = lerp01(1.0 - p.z, 0.02, 0.25)
    angle = math.atan2(p.y, p.x)
    pull = {
        "skirt_f": max(0, math.cos(angle - FRONT)) ** 1.5,
        "skirt_b": max(0, math.cos(angle + FRONT)) ** 1.5,
        "skirt_l": max(0, math.cos(angle)) ** 1.5,
        "skirt_r": max(0, math.cos(angle - math.pi)) ** 1.5,
    }
    total = sum(pull.values())
    low = lerp01(0.66 - p.z, 0.0, 0.26)
    weights = {}
    for bone, value in pull.items():
        weights[bone] = down * (1 - low) * value / total
        weights[bone + "2"] = down * low * value / total
    weights["hips"] = 1 - down
    return weights


# Robes -------------------------------------------------------------------
z_rows = dense([row[0] for row in ROBE_PROFILE])


def front_opening(z):
    """Half angle of the gap at the front of the outer robe."""
    return 0.02 + 0.50 * lerp01(1.0 - z, 0, 0.88) if z <= 1.0 else 0.0


def open_ring(z, offset=0.0):
    gap = front_opening(z)
    return [on_robe(FRONT + gap + (2 * math.pi - 2 * gap) * s / SEG, z, offset) for s in range(SEG + 1)]


def seam(r, s):
    return s == SEG


# Crossed collar (交领右衽): each band runs from behind the neck, over the chest, to the opposite side of the waist.
CROSS_TOP, CROSS_LOW = (0.070, 1.462), (-0.062, 1.085)


def collar_line(z):
    """x of the wearer's-left band at height z; the other band mirrors it."""
    t = (CROSS_TOP[1] - z) / (CROSS_TOP[1] - CROSS_LOW[1])
    return CROSS_TOP[0] + (CROSS_LOW[0] - CROSS_TOP[0]) * t + 0.014 * math.sin(math.pi * min(1, max(0, t)))


outer = c.loft("robe", [open_ring(z) for z in z_rows], ROBE, False, False, seam)
outer.data.materials.append(INNER)
for poly in outer.data.polygons:  # the inner robe shows between the crossed bands
    centre = sum((outer.data.vertices[i].co for i in poly.vertices), Vector()) / len(poly.vertices)
    if centre.y < 0 and centre.z > 1.1 and abs(centre.x) < collar_line(min(centre.z, CROSS_TOP[1])):
        poly.material_index = 1
c.weld(outer, 1e-4)
c.modify(outer, "SOLIDIFY", thickness=0.010, offset=-1)
part(outer, torso_weights)

collar = c.loft("collar", [c.ellipse((0, 0.004, z), (r, 0, 0), (0, r * 0.98, 0), 28) for z, r in ((1.455, 0.080), (1.49, 0.064), (1.525, 0.056))], INNER, False, False)
c.modify(collar, "SOLIDIFY", thickness=0.006, offset=-1)
part(collar, torso_weights)

inner_rows = [z for z in z_rows if z <= 1.03] + [0.07]
inner = c.loft("robe_inner", [ring(max(z, 0.12), -0.022)[:] if z >= 0.12 else
                              [Vector((v.x, v.y, z)) for v in ring(0.12, -0.022)] for z in inner_rows], INNER, True, False)
c.modify(inner, "SOLIDIFY", thickness=0.008, offset=-1)
part(inner, torso_weights)

# Hem band on the outer robe, with a thin gold line above it
hem = c.loft("hem", [open_ring(z, 0.006) for z in (0.182, 0.150, 0.118)], TRIM, False, False, seam)
c.modify(hem, "SOLIDIFY", thickness=0.006, offset=0)
part(hem, torso_weights)
line = c.loft("hem_line", [open_ring(z, 0.007) for z in (0.206, 0.197)], GOLD, False, False, seam)
c.modify(line, "SOLIDIFY", thickness=0.004, offset=0)
part(line, torso_weights)


def robe_normal(angle, z):
    du = on_robe(angle + 0.01, z) - on_robe(angle - 0.01, z)
    dz = on_robe(angle, z + 0.004) - on_robe(angle, z - 0.004)
    return du.cross(dz).normalized()


def collar_band(name, sign, inset, offset, half_width, mat, thickness, low=CROSS_LOW[1]):
    path = [(math.radians(a), z) for a, z in ((90, 1.500), (65, 1.499), (40, 1.496), (15, 1.490), (-12, 1.481))]
    steps = 18
    for i in range(steps + 1):
        z = CROSS_TOP[1] + (low - CROSS_TOP[1]) * i / steps
        rx = profile_at(z)[0]
        path.append((-math.acos(max(-1, min(1, (collar_line(z) - inset) / rx))), z))
    if sign < 0:
        path = [(math.pi - a, z) for a, z in path]
    points = [on_robe(a, z, 0.004) for a, z in path]
    normals = [robe_normal(a, z) for a, z in path]
    for _ in range(3):
        points = [points[0]] + [(a + 2 * b + d) / 4 for a, b, d in zip(points, points[1:], points[2:])] + [points[-1]]
        normals = [normals[0]] + [(a + 2 * b + d).normalized() for a, b, d in zip(normals, normals[1:], normals[2:])] + [normals[-1]]
    last = len(points) - 1
    sides = [(points[min(i + 1, last)] - points[max(i - 1, 0)]).cross(normals[i]).normalized() * half_width for i in range(last + 1)]
    band = c.ribbon(name, [p + n * offset for p, n in zip(points, normals)], sides, mat, thickness)
    return part(band, torso_weights)


for sign, lift in ((-1, 0.0), (1, 0.007)):
    collar_band("collar_inner", sign, 0.026, 0.006 + lift, 0.018, INNER, 0.005, 1.275)
    collar_band("collar_band", sign, 0.0, 0.010 + lift, 0.021, TRIM, 0.008)
    collar_band("collar_edge", sign, -0.022, 0.011 + lift, 0.0032, GOLD, 0.008)

# Sash and its hanging ends
sash = c.loft("sash", [ring(z, o) for z, o in ((1.125, 0.008), (1.115, 0.016), (1.06, 0.017), (1.045, 0.009))], SASH, False, False)
part(sash, torso_weights)
for z in (1.108, 1.064):
    part(c.loft("sash_cord", [ring(z + dz, o) for dz, o in ((0.004, 0.015), (0.0, 0.0205), (-0.004, 0.015))], GOLD, False, False), torso_weights)
part(c.box("buckle", on_robe(FRONT, 1.086, 0.024), (0.050, 0.012, 0.052), GOLD, 0.006), torso_weights)
part(c.ellipsoid("buckle_jade", on_robe(FRONT, 1.086, 0.031), (0.016, 0.006, 0.017), JADE, 14, 8), torso_weights)
for sign in (-1, 1):
    pts = [on_robe(FRONT + sign * (0.10 + 0.05 * i / 8), 1.05 - 0.07 * i, 0.022) for i in range(9)]
    part(c.ribbon("sash_end", pts, [Vector((0.017 + 0.0012 * i, 0, 0)) for i in range(9)], SASH), torso_weights)
    # Long ribbons from the knot at the back: they read well from the chase camera
    pts = [on_robe(-FRONT + sign * (0.05 + 0.030 * i), 1.07 - 0.078 * i, 0.024 + 0.004 * math.sin(i * 1.3)) for i in range(12)]
    part(c.ribbon("back_ribbon", pts, [Vector((0.016 + 0.0016 * i, sign * 0.004, 0)) for i in range(12)], SASH), torso_weights)
    loop = [on_robe(-FRONT, 1.086, 0.020) + Vector((sign * x, y, z)) for x, y, z in ((0, 0, 0), (0.035, 0.018, 0.030), (0.078, 0.016, 0.020), (0.070, 0.012, -0.018), (0.030, 0.012, -0.012), (0, 0.004, 0))]
    path = c.smooth_path(loop, 4)
    part(c.ribbon("bow", path, [Vector((0, 0.016, 0.004))] * len(path), SASH, 0.005), torso_weights)
part(c.ellipsoid("bow_knot", on_robe(-FRONT, 1.086, 0.030), (0.017, 0.013, 0.019), SASH, 14, 8), torso_weights)

# Jade pendant (玉佩) hanging at the wearer's left hip
hang = FRONT + 0.62
part(c.tube("pendant_cord", [on_robe(hang, z, 0.022) for z in (1.05, 0.98, 0.92)], [0.0028] * 3, GOLD, 6), torso_weights)
centre = on_robe(hang, 0.885, 0.026)
out = Vector((math.cos(hang), math.sin(hang), 0))
across = Vector((-out.y, out.x, 0))
disc = [[centre + out * d + (across * math.cos(a) + Z_UP * math.sin(a)) * r for a in (2 * math.pi * i / 24 for i in range(24))]
        for r, d in ((0.012, 0.004), (0.031, 0.004), (0.034, 0.0), (0.031, -0.004), (0.012, -0.004), (0.012, 0.004))]
part(c.loft("pendant", disc, JADE, False, False), torso_weights)
part(c.tube("pendant_tassel", [on_robe(hang, z, 0.024) for z in (0.852, 0.835, 0.80, 0.70)], [0.004, 0.009, 0.010, 0.013], SASH, 10, round_end=False), torso_weights)

# Cloud scrolls embroidered above the hem, and a smaller row between them
def scroll(angle, z, size, flip):
    """A curling cloud (卷云): one spiral with a tail, laid on the robe."""
    curve = []
    for i in range(17):
        t = i / 16
        turn_ = 0.4 + 7.2 * t
        q = size * (1 - 0.82 * t)
        curve.append((q * math.cos(turn_), q * 0.72 * math.sin(turn_)))
    curve = [(size * 2.3, -size * 0.55), (size * 1.6, -size * 0.10)] + curve
    rx = profile_at(z)[0]
    points = [on_robe(angle + flip * x / rx, z + y, 0.0035) for x, y in curve]
    normal = robe_normal(angle, z)
    return c.tube("scroll", points, [(0.0042 * (1 - 0.5 * i / len(points)), 0.0018) for i in range(len(points))], GOLD, 5, normal.cross(Z_UP), False)


for k in range(14):
    angle = FRONT + 0.62 + (2 * math.pi - 1.24) * k / 13
    part(scroll(angle, 0.292 if k % 2 == 0 else 0.352, 0.036 if k % 2 == 0 else 0.026, 1 if k < 7 else -1), torso_weights)

if ELDER:  # shoulder yoke (云肩) with lobed edges
    def yoke_ring(t, lift):
        ring_ = []
        for i in range(96):
            a = 2 * math.pi * i / 96
            side = abs(math.cos(a)) ** 1.6
            lobe = 0.5 + 0.5 * math.cos(8 * a)
            drop = (0.150 + 0.050 * lobe) * (1 - side) + (0.052 + 0.010 * lobe) * side
            z = 1.478 - drop * t
            p = on_robe(a, z, 0.016 + 0.006 * t + lift)
            p.x += math.copysign(0.030 * side * t, p.x)
            ring_.append(p)
        return ring_
    yoke = c.loft("yoke", [yoke_ring(t, 0) for t in (0.0, 0.25, 0.5, 0.75, 1.0)], YOKE, False, False)
    c.modify(yoke, "SOLIDIFY", thickness=0.007, offset=1)
    part(yoke, torso_weights)
    for t, lift in ((0.80, 0.0075), (1.0, 0.0045)):
        edge = yoke_ring(t, lift)
        part(c.tube("yoke_edge", edge + edge[:1], [0.0042 if t == 1.0 else 0.0022] * 97, GOLD, 6, (0, 0, 1), False), torso_weights)

# Arms, A pose --------------------------------------------------------------
ARM = {}
for side, sign in (("l", 1), ("r", -1)):
    direction = Vector((sign * math.cos(0.75), 0, -math.sin(0.75)))
    shoulder = Vector((sign * 0.165, 0, 1.408))
    elbow = shoulder + direction * 0.27
    wrist = elbow + direction * 0.25
    ARM[side] = (shoulder, elbow, wrist, direction)
    down = Vector((sign * -math.sin(0.75), 0, -math.cos(0.75)))
    if down.z > 0:
        down = -down
    depth = Vector((0, 1, 0))

    def arm_weights(p, side=side, shoulder=shoulder, direction=direction, down=down):
        along = (p - shoulder).dot(direction)
        chest = 1 - lerp01(along, -0.07, 0.05)
        fore = lerp01(along, 0.22, 0.32)
        bag = lerp01((p - shoulder).dot(down), 0.05, 0.22) * lerp01(along, 0.28, 0.42)
        return {"chest": chest, "upperarm_" + side: (1 - chest) * (1 - fore) * (1 - bag),
                "forearm_" + side: (1 - chest) * fore * (1 - bag), "sleeve_" + side: (1 - chest) * bag}

    sleeve_rows = [(-0.075, 0.030, 0.026, 0.030), (-0.050, 0.054, 0.046, 0.022), (-0.01, 0.068, 0.062, 0.014), (0.10, 0.068, 0.070, 0.012), (0.20, 0.066, 0.078, 0.02),
                   (0.28, 0.066, 0.098, 0.04), (0.36, 0.068, 0.132, 0.07), (0.44, 0.070, 0.172, 0.105), (0.505, 0.072, 0.205, 0.135)]
    SLEEVE_SEG = 36

    def sleeve_ring(a, d, h, drop, grow=0.0):
        fold = 0.0035 + 0.011 * lerp01(a, 0.15, 0.50)
        fold *= lerp01(a, -0.03, 0.08)
        elbow_crease = 0.0045 * math.exp(-((a - 0.255) / 0.07) ** 2)
        out = []
        for i in range(SLEEVE_SEG):
            t = 2 * math.pi * i / SLEEVE_SEG
            wave = fold * (0.7 * math.cos(5 * t + 1.2 + 3 * a) + 0.4 * math.cos(9 * t - 7 * a)) + elbow_crease * math.cos(a * 190 + 2 * math.sin(t))
            out.append(shoulder + direction * a + down * (drop + (h + wave + grow) * math.sin(t)) + depth * ((d + wave + grow) * math.cos(t)))
        return out

    dense_rows = []
    for row, after in zip(sleeve_rows, sleeve_rows[1:]):
        dense_rows += [tuple(x + (y - x) * k / 3 for x, y in zip(row, after)) for k in range(3)]
    dense_rows.append(sleeve_rows[-1])
    rows = [sleeve_ring(*row) for row in dense_rows]
    sleeve = c.loft("sleeve_" + side, rows, ROBE, True, False)
    c.modify(sleeve, "SOLIDIFY", thickness=0.009, offset=-1)
    part(sleeve, arm_weights)
    a, d, h, drop = sleeve_rows[-1]
    b = dense_rows[-3]
    mix = lambda t: tuple(x + (y - x) * t for x, y in zip(b, dense_rows[-1]))
    cuff = c.loft("cuff_" + side, [sleeve_ring(*mix(t), 0.004) for t in (0.0, 0.5, 1.06)], TRIM, False, False)
    c.modify(cuff, "SOLIDIFY", thickness=0.008, offset=0)
    part(cuff, arm_weights)
    b = dense_rows[-4]
    line = c.loft("cuff_line_" + side, [sleeve_ring(*mix(t), 0.006) for t in (0.15, 0.29)], GOLD, False, False)
    c.modify(line, "SOLIDIFY", thickness=0.006, offset=0)
    part(line, arm_weights)
    under = c.loft("undersleeve_" + side, [c.ellipse(shoulder + direction * a, depth * r, down * r, 16) for a, r in ((0.30, 0.040), (0.50, 0.034))], INNER)
    part(under, arm_weights)

    hand_bone = {"hand_" + side: 1.0}
    hand = lambda p, w=hand_bone: w

    def at(along, across, drop):
        return wrist + direction * along + depth * across + down * drop

    pieces = [c.loft("palm", [c.ellipse(at(a, y, 0), depth * r1, down * r2, 16) for a, y, r1, r2 in
                              ((-0.03, 0, 0.021, 0.017), (0.0, 0, 0.023, 0.016), (0.02, -0.002, 0.031, 0.017), (0.05, 0, 0.037, 0.016), (0.078, 0, 0.037, 0.013), (0.090, 0, 0.032, 0.009))], SKIN)]
    # Index and middle fingers extended: the sword-finger seal (剑指). The thumb holds the two curled ones.
    for y, length, r in ((-0.026, 0.074, 0.0088), (-0.0085, 0.081, 0.0090)):
        pieces.append(c.tube("finger", [at(0.074, y, -0.001), at(0.086, y, -0.002), at(0.086 + length * 0.45, y * 0.86, -0.003), at(0.086 + length * 0.75, y * 0.80, -0.001), at(0.086 + length, y * 0.76, 0.002)],
                             [r * 1.05, r * 1.08, r, r * 0.92, r * 0.72], SKIN, 10, depth))
    for y, r in ((0.0095, 0.0090), (0.0265, 0.0080)):
        path = c.smooth_path([at(0.074, y, -0.001), at(0.098, y, -0.001), at(0.112, y * 0.95, 0.014), at(0.098, y * 0.9, 0.028), at(0.074, y * 0.85, 0.025)], 3)
        pieces.append(c.tube("finger", path, [r * (1.05 - 0.25 * i / len(path)) for i in range(len(path))], SKIN, 10, depth))
    thumb = c.smooth_path([at(0.012, -0.020, 0.004), at(0.036, -0.038, 0.014), at(0.062, -0.030, 0.026), at(0.080, -0.006, 0.034)], 3)
    pieces.append(c.tube("thumb", thumb, [0.0125 - 0.0045 * i / len(thumb) for i in range(len(thumb))], SKIN, 10, depth))
    for piece in pieces:
        part(piece, hand)

# Legs and boots ----------------------------------------------------------
for side, sign in (("l", 1), ("r", -1)):
    x = sign * 0.085

    def leg_weights(p, side=side):
        shin = 1 - lerp01(p.z, 0.46, 0.56)
        foot = 1 - lerp01(p.z, 0.08, 0.14)
        return {"thigh_" + side: 1 - shin, "shin_" + side: shin * (1 - foot), "foot_" + side: shin * foot}

    part(c.loft("trouser", [c.ellipse((x, 0, z), (r, 0, 0), (0, r, 0), 16) for z, r in ((0.92, 0.075), (0.50, 0.060), (0.30, 0.052))], INNER), leg_weights)
    part(c.loft("boot_shaft", [c.ellipse((x, 0, z), (r, 0, 0), (0, r * 1.05, 0), 16) for z, r in ((0.36, 0.060), (0.22, 0.054), (0.08, 0.050))], BOOT), leg_weights)
    rows = [c.ellipse((x, y, z), (w, 0, 0), (0, 0, h), 14) for y, w, h, z in
            ((0.062, 0.030, 0.034, 0.045), (0.02, 0.046, 0.046, 0.050), (-0.06, 0.048, 0.040, 0.043), (-0.13, 0.044, 0.029, 0.032), (-0.175, 0.026, 0.018, 0.030))]
    part(c.loft("boot_foot", rows, BOOT), leg_weights)

# Head --------------------------------------------------------------------
HEAD = {"head": 1.0}
head = lambda p: HEAD
part(c.loft("neck", [c.ellipse((0, 0.004, z), (r, 0, 0), (0, r, 0), 18) for z, r in ((1.44, 0.056), (1.50, 0.046), (1.56, 0.045))], SKIN),
     lambda p: {"chest": 1 - lerp01(p.z, 1.46, 1.54), "head": lerp01(p.z, 1.46, 1.54)})


def face_shape(p):
    chin = lerp01(-p.z, 0.05, 1.0)
    front = max(0, -p.y)
    return Vector((p.x * (1 - 0.40 * chin), p.y * (1 - 0.20 * chin) - 0.10 * chin * front, p.z * (1 + 0.05 * chin)))


HC = Vector((0, -0.004, 1.650))


def bump(x, z, cx, cz, sx, sz):
    return math.exp(-((x - cx) / sx) ** 2 - ((z - cz) / sz) ** 2)


def relief(x, z):
    """How far the face stands out from the plain head shape, in metres."""
    x = abs(x)
    ridge = lerp01(1.690 - z, 0, 0.020) * lerp01(z, 1.622, 1.630)
    down_nose = lerp01(1.690 - z, 0, 0.060)
    out = ridge * (0.004 + 0.011 * down_nose ** 1.4) * math.exp(-(x / (0.0062 + 0.0030 * down_nose)) ** 2)  # nose
    out += 0.0050 * bump(x, z, 0.0085, 1.6285, 0.0050, 0.0055)      # nostril wings
    out += 0.0028 * bump(x, z, 0.030, 1.680, 0.020, 0.008)          # brow ridge
    out -= 0.0062 * bump(x, z, 0.031, 1.660, 0.017, 0.011)          # eye sockets
    out += 0.0026 * bump(x, z, 0.047, 1.632, 0.017, 0.016)          # cheekbones
    out += 0.0040 * bump(x, z, 0, 1.6035, 0.017, 0.0050) + 0.0044 * bump(x, z, 0, 1.5935, 0.014, 0.0050)  # lips
    out -= 0.0022 * bump(x, z, 0, 1.5985, 0.020, 0.0018)            # mouth line
    out -= 0.0020 * bump(x, z, 0, 1.584, 0.016, 0.0045)             # below the lower lip
    out += 0.0042 * bump(x, z, 0, 1.566, 0.017, 0.011)              # chin
    return out


def face_mesh():
    seg, rows = 60, 52
    verts, faces = [], []
    for r in range(rows + 1):
        phi = math.pi * r / rows
        for s in range(seg):
            u = 2 * s / seg - 1  # -1..1 with 0 at the front, where the columns are packed closer
            theta = FRONT + math.pi * math.copysign(abs(u) ** 1.55, u)
            p = face_shape(Vector((math.sin(phi) * math.cos(theta), math.sin(phi) * math.sin(theta), math.cos(phi))))
            v = HC + Vector((p.x * 0.079, p.y * 0.095, p.z * 0.116))
            v.y -= relief(v.x, v.z) * lerp01(-p.y, 0.25, 0.65)
            verts.append(v)
    for r in range(rows):
        for s in range(seg):
            n = (s + 1) % seg
            faces.append((r * seg + s, (r + 1) * seg + s, (r + 1) * seg + n, r * seg + n))
    obj = c.mesh_object("face", verts, faces, SKIN)
    c.weld(obj)
    return obj


face = part(face_mesh(), head)
face_tree = BVHTree.FromPolygons([v.co for v in face.data.vertices], [tuple(p.vertices) for p in face.data.polygons])


def on_face(x, z, lift):
    hit = face_tree.ray_cast(Vector((x, -1, z)), Vector((0, 1, 0)))
    return hit[0] + Vector((0, -lift, 0))


def painted(name, lower, upper, x0, x1, mat, lift, sign, columns=16, rows=4):
    """A patch following the face between two curves z = lower(x) and z = upper(x)."""
    verts, faces = [], []
    for i in range(columns + 1):
        x = x0 + (x1 - x0) * i / columns
        lo, hi = lower(x), max(lower(x), upper(x))
        verts += [on_face(sign * x, lo + (hi - lo) * j / rows, lift) for j in range(rows + 1)]
    for i in range(columns):
        for j in range(rows):
            a = i * (rows + 1) + j
            quad = (a, a + rows + 1, a + rows + 2, a + 1)
            faces.append(quad if sign > 0 else quad[::-1])
    return part(c.mesh_object(name, verts, faces, mat), head)


EYE_IN, EYE_OUT = 0.0165, 0.0475


def eye_t(x):
    return min(1.0, max(0.0, (x - EYE_IN) / (EYE_OUT - EYE_IN)))


def eye_axis(x):
    return 1.6565 + 0.0030 * eye_t(x)


def lid_top(x):
    t = eye_t(x)
    return eye_axis(x) + 0.0066 * math.sin(math.pi * t ** 0.85) ** 0.75


def lid_low(x):
    t = eye_t(x)
    return eye_axis(x) - 0.0044 * math.sin(math.pi * t ** 1.15) ** 0.8


def disc(cx, cz, r, side):
    return lambda x: cz + side * math.sqrt(max(0.0, r * r - (x - cx) ** 2))


for sign in (-1, 1):
    part(c.ellipsoid("ear", (sign * 0.073, 0.002, 1.645), (0.009, 0.017, 0.028), SKIN, 12, 8), head)
    painted("eye_white", lid_low, lid_top, EYE_IN, EYE_OUT, EYE_WHITE, 0.0006, sign, 20)
    cx, cz, r = 0.0318, 1.6590, 0.0070
    low, top = disc(cx, cz, r, -1), disc(cx, cz, r, 1)
    painted("iris", lambda x: max(low(x), lid_low(x)), lambda x: min(top(x), lid_top(x)), cx - r, cx + r, EYE, 0.0012, sign, 16)
    glint = disc(cx - 0.0022, cz + 0.0026, 0.0015, -1), disc(cx - 0.0022, cz + 0.0026, 0.0015, 1)
    painted("glint", *glint, cx - 0.0037, cx - 0.0007, EYE_WHITE, 0.0018, sign, 6, 2)
    painted("lash", lambda x: lid_top(x) - 0.0006, lambda x: lid_top(x) + 0.0006 + 0.0020 * eye_t(x) ** 0.6, EYE_IN + 0.0005, EYE_OUT + 0.0030, EYE, 0.0016, sign, 20, 2)
    painted("lower_lash", lambda x: lid_low(x) - 0.0005, lambda x: lid_low(x) + 0.0002, EYE_IN + 0.012, EYE_OUT, EYE, 0.0010, sign, 14, 1)
    brow_t = lambda x: (x - 0.0135) / 0.038
    brow = lambda x: 1.6765 + 0.0085 * brow_t(x) - 0.0045 * brow_t(x) ** 3
    painted("brow", lambda x: brow(x) - 0.0026 * (1 - brow_t(x)) ** 0.6, lambda x: brow(x) + 0.0020 * (1 - brow_t(x) ** 2) ** 0.8 + 0.0002, 0.0135, 0.0515, HAIR, 0.0014, sign, 18, 2)
    # Lips, one half at a time
    half = 0.0190
    full = lambda x: max(0.0, 1 - (x / half) ** 2)
    painted("lip_top", lambda x: 1.5984 + 0.0008 * (x / half) ** 2, lambda x: 1.5988 + 0.0062 * full(x) ** 0.8 - 0.0012 * math.exp(-(x / 0.004) ** 2), 0, half, LIP, 0.0005, sign, 14, 3)
    painted("lip_low", lambda x: 1.5982 - 0.0070 * full(x) ** 0.7, lambda x: 1.5980 + 0.0008 * (x / half) ** 2, 0, half * 0.94, LIP, 0.0005, sign, 14, 3)


def hair_cap():
    seg, rows = 72, 18
    verts, faces = [], []
    for r in range(rows + 1):
        for s in range(seg):
            theta = 2 * math.pi * s / seg
            facing = max(0.0, math.cos(theta - FRONT))
            limit = math.pi * (0.72 - 0.42 * lerp01(facing, 0.05, 0.85) + 0.035 * lerp01(facing, 0.9, 1.0))
            phi = limit * r / rows
            p = Vector((math.sin(phi) * math.cos(theta), math.sin(phi) * math.sin(theta), math.cos(phi)))
            strands = 1 + math.sin(phi) * (0.011 * math.cos(24 * theta + 2 * math.sin(3 * theta)) + 0.008 * math.cos(11 * theta + 1))  # combed up to the bun
            verts.append(HC + Vector((p.x * 0.088 * strands, p.y * 0.105 * strands + 0.006, p.z * 0.125 + 0.004)))
    for r in range(rows):
        for s in range(seg):
            n = (s + 1) % seg
            faces.append((r * seg + s, (r + 1) * seg + s, (r + 1) * seg + n, r * seg + n))
    obj = c.mesh_object("hair_cap", verts, faces, HAIR)
    c.weld(obj)
    c.modify(obj, "SOLIDIFY", thickness=0.010, offset=-1)
    return obj


part(hair_cap(), head)
part(c.ellipsoid("bun", (0, 0.022, 1.802), (0.036, 0.036, 0.040), HAIR, 20, 12), head)
if ELDER:  # tall crown with a front plate
    part(c.loft("crown", [c.ellipse((0, 0.022, z), (r, 0, 0), (0, r, 0), 24) for z, r in ((1.768, 0.043), (1.780, 0.047), (1.835, 0.043), (1.862, 0.034), (1.868, 0.020))], GOLD), head)
    plate = [(0.0, 1.770), (0.030, 1.775), (0.034, 1.815), (0.018, 1.860), (0.0, 1.905), (-0.018, 1.860), (-0.034, 1.815), (-0.030, 1.775)]
    part(c.loft("plate", [[Vector((x * q, -0.030 - lift, 1.835 + (z - 1.835) * q)) for x, z in plate] for q, lift in ((1.0, 0.0), (1.0, 0.005), (0.72, 0.009))], GOLD, smooth=False), head)
    part(c.ellipsoid("crown_gem", (0, -0.040, 1.832), (0.010, 0.006, 0.014), JADE, 12, 8), head)
else:
    part(c.loft("crown", [c.ellipse((0, 0.022, z), (r, 0, 0), (0, r, 0), 20) for z, r in ((1.770, 0.040), (1.782, 0.043), (1.800, 0.041))], GOLD), head)
part(c.loft("pin", [c.ellipse((x, 0.022, 1.792), (0, r, 0), (0, 0, r), 8) for x, r in ((-0.085, 0.0025), (0.07, 0.004), (0.092, 0.006))], GOLD), head)


def hair_weights(p):
    low = 1 - lerp01(p.z, 1.28, 1.42)
    top = lerp01(p.z, 1.56, 1.64)
    return {"head": top, "hair_1": (1 - top) * (1 - low), "hair_2": (1 - top) * low}


tail = [(1.70, 0.070, 0.070, 0.030), (1.62, 0.090, 0.074, 0.030), (1.54, 0.102, 0.072, 0.026), (1.46, 0.122, 0.074, 0.022), (1.36, 0.142, 0.072, 0.019),
        (1.24, 0.146, 0.064, 0.016), (1.13, 0.140, 0.048, 0.012), (1.05, 0.136, 0.020, 0.006)]
part(c.loft("hair_back", [c.ellipse((0, y - 0.004, z), (w * 0.90, 0, 0), (0, d * 0.8, 0), 20) for z, y, w, d in [(1.725, 0.060, 0.030, 0.012)] + tail[:-1]], HAIR), hair_weights)
for k in range(9):  # separate locks over the core, ending at different heights
    u = (k - 4) / 4
    depth_shift = 0.018 * (1 - u * u) if k % 2 == 0 else 0.006 * (1 - u * u)
    end = 1.06 + 0.13 * abs(u) + (0.05 if k % 2 else 0)
    points, radii = [], []
    for i in range(13):
        t = i / 12
        z = 1.715 + (end - 1.715) * t
        z = max(z, tail[-1][0])
        hi, lo = next((a, b) for a, b in zip(tail, tail[1:]) if z >= b[0] - 1e-6)
        f = max(0, (hi[0] - z) / (hi[0] - lo[0]))
        y, w, d = (a + (b - a) * f for a, b in zip(hi[1:], lo[1:]))
        points.append(Vector((u * max(w, 0.040) * min(0.90, 0.45 + 3.2 * t) + 0.004 * math.sin(5 * t + k), y + d * 0.35 + depth_shift, z)))
        size = min(1, 0.20 + 5 * t) * (1 - lerp01(t, 0.62, 1.0) ** 1.6 * 0.88)
        radii.append((0.0185 * size, 0.0140 * size))
    part(c.tube("hair_lock", points, radii, HAIR, 8, round_end=False), hair_weights)
for sign in (-1, 1):  # hair ribbons from the crown
    pts = c.smooth_path([(sign * 0.012, 0.062, 1.785), (sign * 0.020, 0.112, 1.755), (sign * 0.030, 0.146, 1.64), (sign * 0.036, 0.176, 1.48), (sign * 0.050, 0.186, 1.30), (sign * 0.058, 0.184, 1.14)], 4)
    part(c.ribbon("hair_ribbon", pts, [Vector((0.0075 + 0.0002 * i, sign * 0.002, 0)) for i in range(len(pts))], SASH, 0.003), hair_weights)
for sign in (-1, 1):
    # Side locks grow out of the hairline at the temple and swing free below the jaw.
    pts = c.smooth_path([(sign * 0.050, -0.052, 1.735), (sign * 0.071, -0.058, 1.705), (sign * 0.080, -0.060, 1.660), (sign * 0.079, -0.064, 1.605), (sign * 0.073, -0.074, 1.545), (sign * 0.078, -0.088, 1.480), (sign * 0.072, -0.094, 1.430)], 4)
    part(c.tube("lock", pts, [(0.0062 * min(1, 0.25 + 4 * t) * (1 - 0.88 * t ** 2.2), 0.0125 * min(1, 0.25 + 4 * t) * (1 - 0.9 * t ** 1.8)) for t in (i / (len(pts) - 1) for i in range(len(pts)))], HAIR, 9), head)

if ELDER:  # moustache and a long beard
    for sign in (-1, 1):
        path = c.smooth_path([on_face(sign * 0.003, 1.6125, 0.001), on_face(sign * 0.015, 1.6085, 0.003), on_face(sign * 0.027, 1.597, 0.004), Vector((sign * 0.034, -0.084, 1.570)), Vector((sign * 0.033, -0.092, 1.530))], 4)
        part(c.tube("moustache", path, [(0.0050 * (1 - 0.85 * i / len(path)), 0.0036 * (1 - 0.8 * i / len(path))) for i in range(len(path))], HAIR, 7), head)
    for k in range(7):
        u = (k - 3) / 3
        end = 1.395 + 0.055 * abs(u) + (0.018 if k % 2 else 0)
        start = on_face(u * 0.026, 1.572 + 0.012 * u * u, -0.002)
        path = c.smooth_path([start, Vector((u * 0.031, start.y - 0.012, 1.540)), Vector((u * 0.026, start.y - 0.018, 1.480)), Vector((u * 0.010, start.y - 0.012, end))], 4)
        part(c.tube("beard", path, [(0.0100 * math.sin(math.pi * (0.32 + 0.66 * i / len(path))), 0.0085 * math.sin(math.pi * (0.32 + 0.66 * i / len(path)))) for i in range(len(path))], HAIR, 8), head)

# Rig ---------------------------------------------------------------------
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
    return b


bone("root", (0, 0, 0), (0, 0, 0.15))
bone("hips", (0, 0, 0.95), (0, 0, 1.03), "root")
bone("spine", (0, 0, 1.03), (0, 0, 1.20), "hips")
bone("chest", (0, 0, 1.20), (0, 0, 1.47), "spine")
bone("head", (0, 0, 1.50), (0, 0, 1.78), "chest")
bone("hair_1", (0, 0.075, 1.62), (0, 0.125, 1.38), "head")
bone("hair_2", (0, 0.125, 1.38), (0, 0.136, 1.05), "hair_1")
for name, x, y in (("skirt_f", 0, -1), ("skirt_b", 0, 1), ("skirt_l", 1, 0), ("skirt_r", -1, 0)):
    bone(name, (x * 0.13, y * 0.10, 0.96), (x * 0.24, y * 0.21, 0.55), "hips")
    bone(name + "2", (x * 0.24, y * 0.21, 0.55), (x * 0.33, y * 0.30, 0.15), name)
for side, sign in (("l", 1), ("r", -1)):
    shoulder, elbow, wrist, direction = ARM[side]
    bone("upperarm_" + side, shoulder, elbow, "chest")
    bone("forearm_" + side, elbow, wrist, "upperarm_" + side)
    bone("hand_" + side, wrist, wrist + direction * 0.12, "forearm_" + side)
    fall = Vector((sign * -math.sin(0.75), 0, -math.cos(0.75)))
    bone("sleeve_" + side, shoulder + direction * 0.42 + fall * 0.05, shoulder + direction * 0.42 + fall * 0.30, "forearm_" + side)
    x = sign * 0.085
    bone("thigh_" + side, (x, 0, 0.92), (x, -0.01, 0.51), "hips")
    bone("shin_" + side, (x, -0.01, 0.51), (x, 0, 0.10), "thigh_" + side)
    bone("foot_" + side, (x, 0, 0.10), (x, -0.14, 0.03), "shin_" + side)
bpy.ops.object.mode_set(mode="OBJECT")

for obj, weights in parts:
    groups = {}
    for v in obj.data.vertices:
        w = {k: max(0.0, x) for k, x in weights(v.co).items()}
        total = sum(w.values())
        for name, value in w.items():
            if value > 0.001:
                group = groups.get(name) or groups.setdefault(name, obj.vertex_groups.new(name=name))
                group.add([v.index], value / total, "REPLACE")
body = c.join("Cultivator", [obj for obj, _ in parts])
body.parent = rig
body.modifiers.new("Armature", "ARMATURE").object = rig

# Animation ---------------------------------------------------------------
bpy.context.scene.render.fps = 30
REST = {b.name: b.matrix_local.to_quaternion() for b in arm_data.bones}
for pb in rig.pose.bones:
    pb.rotation_mode = "QUATERNION"
X, Y, Z = Vector((1, 0, 0)), Vector((0, 1, 0)), Vector((0, 0, 1))


def turn(*steps):
    """Compose rotations given as (axis, degrees) in character space, first step applied first."""
    q = Quaternion()
    for axis, degrees in steps:
        q = Quaternion(axis, math.radians(degrees)) @ q
    return q


def clip(name, keys):
    """keys: list of (frame, {bone: quaternion}, hips offset)."""
    action = bpy.data.actions.new(name)
    action.use_fake_user = True
    rig.animation_data_create()
    rig.animation_data.action = action
    previous = {}
    for frame, pose, offset in keys:
        for pb in rig.pose.bones:
            q = REST[pb.name].inverted() @ pose.get(pb.name, Quaternion()) @ REST[pb.name]
            if pb.name in previous and previous[pb.name].dot(q) < 0:
                q.negate()
            previous[pb.name] = q.copy()
            pb.rotation_quaternion = q
            pb.keyframe_insert("rotation_quaternion", frame=frame)
        hips = rig.pose.bones["hips"]
        hips.location = REST["hips"].inverted() @ Vector(offset)
        hips.keyframe_insert("location", frame=frame)
    return action


# Poses -------------------------------------------------------------------
# A pose is written as each limb's direction in character space (x = the wearer's left, -y = front),
# then turned into rotations relative to the parent bone.
def forward(degrees):
    """Tips the top toward the front, so whatever hangs from there swings to the back."""
    return (X, degrees)


def frame_of(along, fall):
    along = Vector(along).normalized()
    fall = Vector(fall)
    fall = (fall - along * fall.dot(along)).normalized()
    side = along.cross(fall)
    return Matrix((along, fall, side)).transposed()


REST_FRAME = {}
for side, sign in (("l", 1), ("r", -1)):
    REST_FRAME[side] = frame_of(ARM[side][3], (sign * -math.sin(0.75), 0, -math.cos(0.75)))

# Arm shapes for the wearer's right arm: upper arm, forearm, fingers, palm. The left arm mirrors x.
SEAL = ((-0.42, -0.30, -0.85), (0.50, -0.72, 0.48), (0.22, -0.30, 0.93), (0.80, 0.50, -0.10))       # sword fingers upright before the chest (剑诀)
BEHIND = ((-0.42, 0.45, -0.79), (0.66, 0.68, -0.30), (0.85, 0.30, -0.35), (0.10, 1.0, 0.0))          # hand resting behind the back (负手)
POINT = ((-0.30, -0.86, -0.18), (0.10, -0.99, 0.06), (0.05, -1.0, 0.04), (0.10, 0, -1.0))             # sword fingers thrust ahead
DRAWN = ((-0.80, 0.42, -0.38), (0.30, -0.85, 0.30), (0.25, -0.95, 0.15), (0.6, 0.1, -0.8))            # pulled back beside the shoulder
TRAIL = ((-0.52, 0.62, -0.58), (-0.36, 0.86, -0.36), (-0.30, 0.90, -0.30), (0.3, -0.2, -0.9))         # streaming behind
SPREAD = ((-0.78, -0.02, -0.62), (-0.86, -0.24, -0.44), (-0.90, -0.30, -0.20), (0.1, -0.3, -0.95))    # held out for balance
GUARD = ((-0.40, -0.55, -0.73), (0.18, -0.90, 0.30), (0.15, -0.70, 0.70), (0.5, 0.5, -0.4))           # reaching ahead while backing off
HOLD = ((-0.55, -0.15, -0.82), (0.55, -0.80, 0.10), (0.35, -0.90, 0.20), (0.95, 0.1, -0.1))           # one half of a ball held between the palms
PUSH = ((-0.22, -0.92, -0.20), (0.10, -0.98, 0.12), (0.10, -0.62, 0.78), (0.0, -0.85, -0.50))         # palm pushed ahead
RAISED = ((-0.72, -0.16, 0.67), (-0.16, -0.12, 0.98), (0.02, -0.14, 0.99), (0.9, 0.2, 0.0))             # sword fingers held up to the sky
COILED = ((-0.72, 0.62, 0.10), (0.42, -0.60, 0.66), (0.10, -0.98, 0.18), (0.3, 0.1, -0.9))            # elbow far back at shoulder height, fingers on the foe
ACROSS = ((-0.10, -0.62, -0.62), (0.82, -0.40, 0.34), (0.70, -0.25, 0.66), (0.2, 0.9, -0.2))          # drawn across to the other shoulder
FLICK = ((-0.62, -0.68, -0.22), (-0.42, -0.90, 0.12), (-0.40, -0.90, 0.05), (0.2, 0.0, -1.0))         # flung open to the outside
FLUNG = ((-0.78, -0.50, -0.10), (-0.55, -0.74, 0.30), (-0.50, -0.70, 0.40), (0.0, 0.0, -1.0))         # thrown forward by a blow
LOWERED = ((-0.16, -0.80, -0.58), (0.06, -0.84, -0.54), (0.05, -0.86, -0.50), (0.1, 0.4, -0.9))         # sword fingers pointing down ahead
LIMP = ((-0.62, -0.30, -0.70), (-0.40, -0.55, -0.73), (-0.20, -0.50, -0.84), (0.6, 0.2, -0.6))


def blend(a, b, t):
    return tuple(tuple(x + (y - x) * t for x, y in zip(u, v)) for u, v in zip(a, b))


def pose_of(hips=(), spine=(), chest=(), head=(), right=SEAL, left=BEHIND, flow=(0, 0, 0), sag=0.0,
            cloth=(), hem=(), hair=(), hair_tip=(), knee=(10, 16), knee_l=(0, 6), ripple=0.0):
    """cloth, hem and hair are total rotations in character space. flow pushes the sleeves (opposite to the motion)."""
    pose = {}
    base = turn(*hips)
    trunk = base @ turn(*spine)
    upper = trunk @ turn(*chest)
    pose["hips"], pose["spine"], pose["chest"], pose["head"] = base, turn(*spine), turn(*chest), upper.inverted() @ turn(*head)
    for side, shape in (("r", right), ("l", left)):
        mirror = 1 if side == "r" else -1
        directions = [Vector((mirror * x, y, z)) for x, y, z in shape]
        fall = Vector(flow) * 0.7 + Vector((0, 0, -1))
        parent = upper
        for name, along, down in (("upperarm_", directions[0], fall), ("forearm_", directions[1], fall), ("hand_", directions[2], directions[3])):
            total = (frame_of(along, down) @ REST_FRAME[side].transposed()).to_quaternion()
            pose[name + side] = parent.inverted() @ total
            parent = total
            if name == "forearm_":
                bag = (frame_of(along, Vector(flow) * 1.5 + Vector((sag, 0, -1))) @ REST_FRAME[side].transposed()).to_quaternion()
                pose["sleeve_" + side] = total.inverted() @ bag
    skirt, low = turn(*cloth), turn(*hem)
    # The legs ride with the skirt, so they can never come through it.
    for side, (thigh, shin) in (("r", knee), ("l", knee_l)):
        leg = skirt @ turn(forward(-thigh))
        pose["thigh_" + side] = base.inverted() @ leg
        lower = low.slerp(skirt, 0.5) @ turn(forward(shin - thigh))
        pose["shin_" + side] = leg.inverted() @ lower
        pose["foot_" + side] = turn(forward(24))
    for name, phase in (("skirt_f", 0.0), ("skirt_l", 1.4), ("skirt_b", 2.8), ("skirt_r", 4.2)):
        wave = 2.2 * math.sin(ripple + phase), 5.0 * math.sin(ripple + phase - 1.1)
        axis = X if name[-1] in "fb" else Y
        top = skirt @ turn((axis, wave[0]))
        pose[name] = base.inverted() @ top
        pose[name + "2"] = top.inverted() @ low @ turn((axis, wave[1]))
    skull = turn(*head)
    pose["hair_1"] = skull.inverted() @ turn(*hair)
    pose["hair_2"] = turn(*hair).inverted() @ turn(*hair_tip)
    return pose


def loop(length, make, lift=0.02, beats=8):
    keys = []
    for i in range(beats + 1):
        a = 2 * math.pi * i / beats
        keys.append((1 + round(length * i / beats), make(a), (0, 0, lift * math.sin(a))))
    return keys


def idle(a=0.0):
    s, late = math.sin(a), math.sin(a - 0.9)
    return pose_of(chest=(forward(-1.5 * s),), head=(forward(1.0 * s),), right=blend(SEAL, POINT, 0.03 + 0.03 * s),
                   cloth=(forward(2 + 2 * s), (Y, 1.5 * late)), hem=(forward(4 + 4 * late), (Y, 3 * late)),
                   hair=(forward(3 + 2 * s),), hair_tip=(forward(6 + 5 * late),), sag=0.10 * late, ripple=a)


def fly(a):
    s, late = math.sin(a), math.sin(a - 0.9)
    return pose_of(hips=(forward(36 + s),), spine=(forward(-5),), chest=(forward(-6), (Z, 8)), head=(forward(8),),
                   right=POINT, left=TRAIL, flow=(0, 1.1 + 0.25 * s, 0.1 * late),
                   cloth=(forward(48 + 2 * s),), hem=(forward(62 + 6 * late),), hair=(forward(58 + 5 * s),), hair_tip=(forward(72 + 10 * late),),
                   knee=(6, 14), knee_l=(0, 4), ripple=a)


def fly_back(a):
    s, late = math.sin(a), math.sin(a - 0.9)
    return pose_of(hips=(forward(-14 + s),), spine=(forward(6),), chest=(forward(6),), head=(forward(2),),
                   right=SEAL, left=GUARD, flow=(0, -0.7 - 0.2 * s, 0),
                   cloth=(forward(-20 + 2 * s),), hem=(forward(-30 + 5 * late),), hair=(forward(-1 + 2 * s),), hair_tip=(forward(-2 + 4 * late),),
                   knee=(8, 20), knee_l=(0, 8), ripple=a)


def fly_side(direction):
    """direction: +1 toward the wearer's left, -1 toward the right. The body leans into the motion and the cloth trails."""
    def make(a):
        s, late = math.sin(a), math.sin(a - 0.9)
        return pose_of(hips=(forward(7), (Y, direction * (15 + s))), spine=((Y, -direction * 3),), chest=((Z, direction * 10), (Y, -direction * 3)), head=((Y, direction * 3), forward(2)),
                       right=SEAL if direction < 0 else blend(SEAL, GUARD, 0.35), left=SPREAD if direction < 0 else BEHIND, flow=(-direction * (0.9 + 0.2 * s), 0.15, 0.05 * late),
                       cloth=(forward(10), (Y, direction * (27 + 2 * s))), hem=(forward(14 + 3 * late), (Y, direction * (40 + 6 * late))),
                       hair=(forward(8), (Y, direction * (20 + 4 * s))), hair_tip=(forward(12), (Y, direction * (34 + 9 * late))),
                       knee=(12, 26), knee_l=(2, 10), ripple=a)
    return make


STILL = (0, 0, 0)


def strike(wind, blow, over):
    """Starts at full stretch backwards, because the blade is already leaving, snaps through, swings a little too far, and settles slowly."""
    return [(1, wind, STILL), (3, wind, (0, 0.03, 0)), (6, blow, (0, -0.07, 0.01)), (9, over, (0, -0.08, 0.01)), (17, blend_pose(over, blow), (0, -0.05, 0)), (30, idle(), STILL)]


def blend_pose(a, b, t=0.5):
    return {name: a[name].slerp(b[name], t) for name in a}


def cast():
    """A thrust: the hand is drawn back to the shoulder, then the sword fingers stab ahead with the whole shoulder behind them."""
    wind = pose_of(spine=((Z, -14),), chest=((Z, -30), forward(-6)), head=(forward(2),), right=DRAWN, left=GUARD, flow=(0, -0.5, 0))
    blow = pose_of(spine=((Z, 12), forward(6)), chest=((Z, 32), forward(10)), head=(forward(4),), right=POINT, left=TRAIL, flow=(0, 1.2, 0))
    over = pose_of(spine=((Z, 16), forward(8)), chest=((Z, 38), forward(13)), head=(forward(5),), right=POINT, left=TRAIL, flow=(0, 0.6, 0))
    return strike(wind, blow, over)


def sweep():
    """A cut from the far shoulder out to the side, the trunk unwinding with it."""
    wind = pose_of(spine=((Z, 18), forward(4)), chest=((Z, 34), forward(5)), head=(forward(2),), right=ACROSS, left=BEHIND, flow=(0.9, 0, 0))
    blow = pose_of(spine=((Z, -12), forward(4)), chest=((Z, -30), forward(3)), head=(forward(3),), right=FLICK, left=ACROSS, flow=(1.2, 0.2, 0))
    over = pose_of(spine=((Z, -18), forward(4)), chest=((Z, -40), forward(2)), head=(forward(3),), right=SPREAD, left=ACROSS, flow=(0.8, 0.3, 0))
    return strike(wind, blow, over)


def chop():
    """Both arms bring it down from above the head."""
    wind = pose_of(spine=(forward(-12),), chest=(forward(-16), (Z, -8)), head=(forward(4),), right=RAISED, left=blend(RAISED, GUARD, 0.35), flow=(0, 0.4, 0))
    blow = pose_of(spine=(forward(14),), chest=(forward(20), (Z, 12)), head=(forward(2),), right=blend(POINT, LOWERED, 0.4), left=blend(PUSH, LOWERED, 0.5), flow=(0, 0.6, 1.4))
    over = pose_of(spine=(forward(18),), chest=(forward(25), (Z, 16)), head=(forward(2),), right=LOWERED, left=TRAIL, flow=(0, 0.4, 0.8))
    return strike(wind, blow, over)


def spell():
    """Qi gathers between the palms at the waist and both hands push it out."""
    gather = pose_of(hips=(forward(-4),), chest=(forward(4),), head=(forward(9),), right=HOLD, left=HOLD,
                     cloth=(forward(-3),), hem=(forward(-9),), hair=(forward(4),), hair_tip=(forward(2),), flow=(0, -0.2, 0.2), knee=(14, 30), knee_l=(6, 18))
    push = pose_of(hips=(forward(11),), chest=(forward(8),), head=(forward(4),), right=PUSH, left=PUSH,
                   cloth=(forward(18),), hem=(forward(34),), hair=(forward(28),), hair_tip=(forward(50),), flow=(0, 1.0, 0.1), knee=(18, 34))
    settle = pose_of(hips=(forward(7),), chest=(forward(6),), head=(forward(3),), right=PUSH, left=PUSH,
                     cloth=(forward(8),), hem=(forward(10),), hair=(forward(10),), hair_tip=(forward(14),), flow=(0, 0.3, 0), knee=(16, 30))
    return [(1, idle(), STILL), (6, gather, (0, 0.03, -0.03)), (10, push, (0, -0.08, 0.02)), (18, settle, (0, -0.07, 0)), (32, idle(), STILL)]


def talisman():
    """A quick flick from the opposite shoulder."""
    wind = pose_of(chest=((Z, 20),), head=(forward(2),), right=ACROSS, cloth=(forward(2),), hem=(forward(0),), hair=(forward(2),), hair_tip=(forward(0),), flow=(0.3, 0, 0))
    flick = pose_of(hips=(forward(4),), chest=((Z, -14), forward(4)), head=(forward(3),), right=FLICK, cloth=(forward(6), (Y, 4)), hem=(forward(12), (Y, 9)),
                    hair=(forward(8), (Y, 6)), hair_tip=(forward(14), (Y, 12)), flow=(0.7, 0.5, 0))
    return [(1, idle(), STILL), (4, wind, STILL), (8, flick, (0, -0.03, 0)), (14, flick, (0, -0.03, 0)), (24, idle(), STILL)]


def hold(right, left, sway):
    """The arms while a blade gathers. The game plays these on the arms alone, over any flight clip."""
    def make(a):
        s = math.sin(a)
        return pose_of(right=blend(right, SEAL, 0.03 + 0.03 * s), left=blend(left, SEAL, 0.03 - 0.03 * s), flow=(0, sway * s, 0), sag=0.08 * s, ripple=a)
    return loop(60, make, 0)


def hit():
    hurt = pose_of(hips=(forward(-12),), spine=(forward(-16),), chest=(forward(26), (Z, 20)), head=(forward(16), (Y, 10)), right=FLUNG, left=LIMP,
                   cloth=(forward(-26),), hem=(forward(-40),), hair=(forward(-14),), hair_tip=(forward(-24),), flow=(0, -1.4, 0.3), knee=(20, 34), knee_l=(10, 26))
    dazed = pose_of(spine=(forward(6),), chest=(forward(14), (Z, 8)), head=(forward(12),), right=blend(FLUNG, SEAL, 0.5), left=LIMP, flow=(0, 0.3, 0))
    return [(1, hurt, (0, 0.12, 0)), (4, hurt, (0, 0.12, 0)), (10, dazed, (0, 0.04, 0)), (20, idle(), STILL)]


def defeat():
    fall = pose_of(hips=(forward(-58),), spine=(forward(14),), chest=(forward(12),), head=(forward(-52),), right=LIMP, left=SPREAD,
                   cloth=(forward(-40),), hem=(forward(-22),), hair=(forward(-18),), hair_tip=(forward(-6),), knee=(26, 44), knee_l=(10, 26))
    return [(1, idle(), STILL), (8, hit()[0][1], (0, 0.12, 0)), (36, fall, (0, 0.25, -0.35)), (60, fall, (0, 0.25, -0.40))]


CLIPS = {"Idle": loop(90, idle, 0.025), "Fly": loop(40, fly, 0.015), "FlyBack": loop(48, fly_back), "FlyLeft": loop(48, fly_side(1)), "FlyRight": loop(48, fly_side(-1)),
         "Cast": cast(), "Sweep": sweep(), "Chop": chop(), "Spell": spell(), "Talisman": talisman(), "Hit": hit(), "Defeat": defeat(),
         "Raise": hold(RAISED, BEHIND, 0.15), "Draw": hold(COILED, PUSH, 0.15)}
actions = {name: clip(name, keys) for name, keys in CLIPS.items()}

os.makedirs(os.path.dirname(OUTPUT), exist_ok=True)
rig.animation_data.action = actions["Idle"]
bpy.context.scene.frame_set(1)
print("triangles", sum(len(p.vertices) - 2 for p in body.data.polygons), "bones", len(arm_data.bones))

if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    views = {"front": (1.5, -3.5, 1.35), "side": (3.8, -0.4, 1.2), "back": (-1.6, 3.4, 1.5)}
    for name, frames in (("Idle", (1,)), ("Fly", (11,)), ("FlyBack", (13,)), ("FlyLeft", (13,)), ("FlyRight", (13, 37)), ("Cast", (2, 7)), ("Sweep", (2, 7)), ("Chop", (2, 7)), ("Spell", (6, 10)), ("Talisman", (4, 8)), ("Hit", (2, 10)), ("Defeat", (36,)), ("Raise", (1,)), ("Draw", (1,))):
        for frame in frames:
            for view, camera in views.items():
                rig.animation_data.action = actions[name]
                bpy.context.scene.frame_set(frame)
                c.render(os.path.join(PREVIEW, "%s_%02d_%s.png" % (name, frame, view)), camera, (0, 0, 0.92), (360, 460), 60)
    rig.animation_data.action = actions["Idle"]
    bpy.context.scene.frame_set(1)
    c.render(os.path.join(PREVIEW, "face.png"), (0.35, -1.1, 1.68), (0, 0, 1.62), (640, 640), 70)
    c.render(os.path.join(PREVIEW, "face_back.png"), (0.75, 0.85, 1.75), (0, 0, 1.60), (640, 640), 70)
    c.render(os.path.join(PREVIEW, "hand.png"), (1.0, -0.9, 0.95), (0.40, 0, 0.98), (640, 640), 80)
    for obj in [o for o in bpy.context.scene.objects if o.name.startswith("_preview")]:
        bpy.data.objects.remove(obj)
    rig.animation_data.action = actions["Idle"]
    bpy.context.scene.frame_set(1)

c.export_fbx(OUTPUT, [rig, body], animations=not ELDER)  # the elder plays the clips of the first fighter
