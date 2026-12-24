"""Builds the rigged cultivator (修士) with its animations.

Run: Blender --background --python ArtSource/cultivator.py -- <output.fbx> [preview_dir]
Blender space: Z up, the character faces -Y. Units are metres.
"""
import math
import os
import sys

import bpy
from mathutils import Quaternion, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c

args = sys.argv[sys.argv.index("--") + 1:]
OUTPUT = os.path.abspath(args[0])
PREVIEW = os.path.abspath(args[1]) if len(args) > 1 else None

c.reset_scene()
ROBE = c.material("Robe", (0.09, 0.27, 0.33))
INNER = c.material("RobeInner", (0.80, 0.82, 0.78))
TRIM = c.material("Trim", (0.86, 0.84, 0.76))
SASH = c.material("Sash", (0.42, 0.10, 0.09))
SKIN = c.material("Skin", (0.86, 0.64, 0.52), 0.6)
HAIR = c.material("Hair", (0.025, 0.022, 0.03), 0.45)
GOLD = c.material("Gold", (0.80, 0.58, 0.22), 0.3, 0.9)
BOOT = c.material("Boot", (0.05, 0.05, 0.06))
EYE = c.material("Eye", (0.02, 0.015, 0.02), 0.2)
EYE_WHITE = c.material("EyeWhite", (0.88, 0.87, 0.84), 0.4)
LIP = c.material("Lip", (0.66, 0.32, 0.29), 0.6)
JADE = c.material("Jade", (0.30, 0.62, 0.45), 0.25)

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
    weights = {bone: down * value / total for bone, value in pull.items()}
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

    def arm_weights(p, side=side, shoulder=shoulder, direction=direction):
        along = (p - shoulder).dot(direction)
        chest = 1 - lerp01(along, -0.07, 0.05)
        fore = lerp01(along, 0.22, 0.32)
        return {"chest": chest, "upperarm_" + side: (1 - chest) * (1 - fore), "forearm_" + side: (1 - chest) * fore}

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
    part(c.ellipsoid("ear", (sign * 0.079, 0.006, 1.645), (0.009, 0.017, 0.028), SKIN, 12, 8), head)
    painted("eye_white", lid_low, lid_top, EYE_IN, EYE_OUT, EYE_WHITE, 0.0006, sign, 20)
    cx, cz, r = 0.0318, 1.6590, 0.0070
    low, top = disc(cx, cz, r, -1), disc(cx, cz, r, 1)
    painted("iris", lambda x: max(low(x), lid_low(x)), lambda x: min(top(x), lid_top(x)), cx - r, cx + r, EYE, 0.0012, sign, 16)
    glint = disc(cx - 0.0022, cz + 0.0026, 0.0015, -1), disc(cx - 0.0022, cz + 0.0026, 0.0015, 1)
    painted("glint", *glint, cx - 0.0037, cx - 0.0007, EYE_WHITE, 0.0018, sign, 6, 2)
    painted("lash", lambda x: lid_top(x) - 0.0006, lambda x: lid_top(x) + 0.0006 + 0.0020 * eye_t(x) ** 0.6, EYE_IN + 0.0005, EYE_OUT + 0.0030, HAIR, 0.0016, sign, 20, 2)
    painted("lower_lash", lambda x: lid_low(x) - 0.0005, lambda x: lid_low(x) + 0.0002, EYE_IN + 0.012, EYE_OUT, HAIR, 0.0010, sign, 14, 1)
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
part(c.loft("crown", [c.ellipse((0, 0.022, z), (r, 0, 0), (0, r, 0), 20) for z, r in ((1.770, 0.040), (1.782, 0.043), (1.800, 0.041))], GOLD), head)
part(c.loft("pin", [c.ellipse((x, 0.022, 1.792), (0, r, 0), (0, 0, r), 8) for x, r in ((-0.085, 0.0025), (0.07, 0.004), (0.092, 0.006))], GOLD), head)


def hair_weights(p):
    low = 1 - lerp01(p.z, 1.28, 1.42)
    top = lerp01(p.z, 1.56, 1.64)
    return {"head": top, "hair_1": (1 - top) * (1 - low), "hair_2": (1 - top) * low}


tail = [(1.70, 0.070, 0.070, 0.030), (1.62, 0.090, 0.074, 0.030), (1.54, 0.102, 0.072, 0.026), (1.46, 0.122, 0.074, 0.022), (1.36, 0.142, 0.072, 0.019),
        (1.24, 0.146, 0.064, 0.016), (1.13, 0.140, 0.048, 0.012), (1.05, 0.136, 0.020, 0.006)]
part(c.loft("hair_back", [c.ellipse((0, y - 0.004, z), (w * 0.90, 0, 0), (0, d * 0.8, 0), 20) for z, y, w, d in tail[:-1]], HAIR), hair_weights)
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
        points.append(Vector((u * max(w, 0.040) * 0.90 + 0.004 * math.sin(5 * t + k), y + d * 0.35 + depth_shift, z)))
        size = min(1, 0.55 + 2.5 * t) * (1 - lerp01(t, 0.62, 1.0) ** 1.6 * 0.88)
        radii.append((0.0185 * size, 0.0140 * size))
    part(c.tube("hair_lock", points, radii, HAIR, 8, round_end=False), hair_weights)
for sign in (-1, 1):  # hair ribbons from the crown
    pts = c.smooth_path([(sign * 0.012, 0.062, 1.785), (sign * 0.020, 0.112, 1.755), (sign * 0.030, 0.146, 1.64), (sign * 0.036, 0.176, 1.48), (sign * 0.050, 0.186, 1.30), (sign * 0.058, 0.184, 1.14)], 4)
    part(c.ribbon("hair_ribbon", pts, [Vector((0.0075 + 0.0002 * i, sign * 0.002, 0)) for i in range(len(pts))], SASH, 0.003), hair_weights)
for sign in (-1, 1):
    pts = [Vector((sign * (0.074 + 0.012 * math.sin(i * 0.5)), -0.052 - 0.006 * i, 1.70 - 0.038 * i)) for i in range(8)]
    part(c.loft("lock", [c.ellipse(p, (0.0075 * (1 - i / 9), 0, 0), (0, 0.013 * (1 - i / 9), 0), 8) for i, p in enumerate(pts)], HAIR), head)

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
    bone(name, (x * 0.13, y * 0.10, 0.96), (x * 0.33, y * 0.30, 0.15), "hips")
for side, sign in (("l", 1), ("r", -1)):
    shoulder, elbow, wrist, direction = ARM[side]
    bone("upperarm_" + side, shoulder, elbow, "chest")
    bone("forearm_" + side, elbow, wrist, "upperarm_" + side)
    bone("hand_" + side, wrist, wrist + direction * 0.12, "forearm_" + side)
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


# Positive X rotation tips +Z toward -Y... in Blender it tips +Z toward -Y when negative, so
# "forward" helpers keep signs in one place. The character faces -Y.
def forward(degrees):
    return (X, degrees)


def arm_down(side, degrees):
    return (Y, degrees if side == "l" else -degrees)


def base_pose(sway=0.0):
    return {
        "upperarm_l": turn(arm_down("l", 30), forward(-6 + sway)),
        "upperarm_r": turn(arm_down("r", 30), forward(-6 - sway)),
        "forearm_l": turn(forward(-22 + sway)),
        "forearm_r": turn(forward(-22 - sway)),
        "skirt_f": turn(forward(-2 + sway)), "skirt_b": turn(forward(2 + sway * 1.5)),
        "skirt_l": turn((Y, sway)), "skirt_r": turn((Y, sway)),
        "hair_1": turn(forward(2 + sway)), "hair_2": turn(forward(3 + sway * 1.5)),
        "foot_l": turn(forward(18)), "foot_r": turn(forward(18)),
        "thigh_r": turn(forward(-10)), "shin_r": turn(forward(24)),
    }


def idle():
    keys = []
    for i in range(5):
        a = math.pi * i / 2
        pose = base_pose(2.5 * math.sin(a))
        pose["chest"] = turn(forward(-1.2 * math.cos(a)))
        keys.append((1 + 18 * i, pose, (0, 0, 0.025 * math.sin(a))))
    return keys


def flying(lean, side_lean=0):
    keys = []
    for i in range(5):
        a = math.pi * i / 2
        s = 3 * math.sin(a)
        back = lean * 0.9
        pose = base_pose(s)
        pose["hips"] = turn(forward(lean), (Y, side_lean))
        pose["head"] = turn(forward(-lean * 0.6), (Y, -side_lean * 0.4))
        pose["upperarm_l"] = turn(arm_down("l", 24), forward(back + s))
        pose["upperarm_r"] = turn(arm_down("r", 24), forward(back - s))
        pose["forearm_l"] = turn(forward(-10))
        pose["forearm_r"] = turn(forward(-10))
        pose["skirt_f"] = turn(forward(lean * 0.35 + s))
        pose["skirt_b"] = turn(forward(lean * 0.95 + s * 1.6))
        pose["skirt_l"] = turn(forward(lean * 0.6 - s), (Y, side_lean))
        pose["skirt_r"] = turn(forward(lean * 0.6 + s), (Y, side_lean))
        pose["thigh_l"] = turn(forward(lean * 0.3))
        pose["thigh_r"] = turn(forward(lean * 0.1))
        pose["hair_1"] = turn(forward(lean * 1.1 + s))
        pose["hair_2"] = turn(forward(lean * 0.7 + s * 2))
        keys.append((1 + 10 * i, pose, (0, 0, 0.015 * math.sin(a))))
    return keys


def cast():
    rest = base_pose()
    wind = base_pose()
    wind.update({"chest": turn((Z, -22)), "upperarm_r": turn(arm_down("r", 10), forward(-35)), "forearm_r": turn(forward(-95)),
                 "upperarm_l": turn(arm_down("l", 25), forward(12))})
    strike = base_pose()
    strike.update({"chest": turn((Z, 18), forward(6)), "upperarm_r": turn(arm_down("r", 47), forward(-92)), "forearm_r": turn(forward(-4)),
                   "upperarm_l": turn(arm_down("l", 20), forward(28)), "skirt_b": turn(forward(12)), "hair_1": turn(forward(10))})
    return [(1, rest, (0, 0, 0)), (6, wind, (0, 0.03, 0)), (11, strike, (0, -0.05, 0)), (19, strike, (0, -0.05, 0)), (30, rest, (0, 0, 0))]


def hit():
    rest, hurt = base_pose(), base_pose()
    hurt.update({"spine": turn(forward(-16)), "chest": turn(forward(-14), (Z, 12)), "head": turn(forward(20)),
                 "upperarm_l": turn(arm_down("l", 5), forward(-40)), "upperarm_r": turn(arm_down("r", 8), forward(-30)),
                 "skirt_f": turn(forward(-24)), "skirt_b": turn(forward(-10)), "hair_1": turn(forward(-6))})
    return [(1, rest, (0, 0, 0)), (4, hurt, (0, 0.10, 0)), (16, rest, (0, 0, 0))]


def defeat():
    fall = base_pose()
    fall.update({"hips": turn(forward(-62)), "spine": turn(forward(18)), "chest": turn(forward(12)), "head": turn(forward(-28)),
                 "upperarm_l": turn(arm_down("l", -12), forward(-22)), "upperarm_r": turn(arm_down("r", -20), forward(-14)),
                 "thigh_l": turn(forward(-24)), "shin_l": turn(forward(34)), "thigh_r": turn(forward(-8)), "shin_r": turn(forward(20)),
                 "skirt_f": turn(forward(-14)), "hair_1": turn(forward(22)), "hair_2": turn(forward(14))})
    return [(1, base_pose(), (0, 0, 0)), (12, hit()[1][1], (0, 0.12, 0)), (40, fall, (0, 0.25, -0.35)), (60, fall, (0, 0.25, -0.40))]


CLIPS = {"Idle": idle(), "Fly": flying(38), "FlyBack": flying(-16), "FlyLeft": flying(6, 18), "FlyRight": flying(6, -18),
         "Cast": cast(), "Hit": hit(), "Defeat": defeat()}
actions = {name: clip(name, keys) for name, keys in CLIPS.items()}

os.makedirs(os.path.dirname(OUTPUT), exist_ok=True)
rig.animation_data.action = actions["Idle"]
bpy.context.scene.frame_set(1)
print("triangles", sum(len(p.vertices) - 2 for p in body.data.polygons), "bones", len(arm_data.bones))

if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    shots = [("front", "Idle", 1, (1.3, -3.6, 1.35)), ("back", "Idle", 1, (-1.6, 3.4, 1.5)), ("fly", "Fly", 11, (3.6, -1.2, 1.4)), ("cast", "Cast", 15, (2.6, -2.6, 1.5))]
    for name, action, frame, camera in shots:
        rig.animation_data.action = actions[action]
        bpy.context.scene.frame_set(frame)
        c.render(os.path.join(PREVIEW, name + ".png"), camera, (0, 0, 0.92), (640, 820), 60)
    c.render(os.path.join(PREVIEW, "face.png"), (0.35, -1.1, 1.68), (0, 0, 1.62), (640, 640), 70)
    c.render(os.path.join(PREVIEW, "hand.png"), (1.0, -0.9, 0.95), (0.40, 0, 0.98), (640, 640), 80)
    for obj in [o for o in bpy.context.scene.objects if o.name.startswith("_preview")]:
        bpy.data.objects.remove(obj)
    rig.animation_data.action = actions["Idle"]
    bpy.context.scene.frame_set(1)

c.export_fbx(OUTPUT, [rig, body], animations=True)
