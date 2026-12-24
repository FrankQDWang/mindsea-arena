"""Builds the rigged cultivator (修士) with its animations.

Run: Blender --background --python ArtSource/cultivator.py -- <output.fbx> [preview_dir]
Blender space: Z up, the character faces -Y. Units are metres.
"""
import math
import os
import sys

import bpy
from mathutils import Quaternion, Vector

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
SKIN = c.material("Skin", (0.78, 0.55, 0.42), 0.6)
HAIR = c.material("Hair", (0.025, 0.022, 0.03), 0.45)
GOLD = c.material("Gold", (0.80, 0.58, 0.22), 0.3, 0.9)
BOOT = c.material("Boot", (0.05, 0.05, 0.06))
EYE = c.material("Eye", (0.02, 0.015, 0.02), 0.2)

SEG = 48
FRONT = -math.pi / 2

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
    wave = pleat * math.cos(angle * 12)
    return Vector(((rx + offset + wave) * math.cos(angle), (ry + offset + wave) * math.sin(angle), z))


def ring(z, offset=0.0):
    return [on_robe(2 * math.pi * s / SEG, z, offset) for s in range(SEG)]


def dense(z_values, steps=3):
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


def lapel_angle(t, start, end):
    return start + (end - start) * t ** 0.8


outer = c.loft("robe", [open_ring(z) for z in z_rows], ROBE, False, False, seam)
outer.data.materials.append(INNER)
for poly in outer.data.polygons:  # the inner robe shows between the crossed lapels
    centre = sum((outer.data.vertices[i].co for i in poly.vertices), Vector()) / len(poly.vertices)
    t = (1.483 - centre.z) / 0.413
    delta = abs((math.atan2(centre.y, centre.x) - FRONT + math.pi) % (2 * math.pi) - math.pi)
    if 0 <= t <= 1 and delta < -lapel_angle(t, -1.25, 0.42):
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

# Hem band on the outer robe
hem = c.loft("hem", [open_ring(0.165, 0.006), open_ring(0.118, 0.006)], TRIM, False, False, seam)
c.modify(hem, "SOLIDIFY", thickness=0.006, offset=0)
part(hem, torso_weights)


def lapel(name, start, end, offset, mat, width):
    points, sides = [], []
    steps = 16
    for i in range(steps + 1):
        t = i / steps
        z = 1.483 + (1.07 - 1.483) * t
        angle = FRONT + lapel_angle(t, start, end)
        points.append(on_robe(angle, z, offset))
    for i in range(steps + 1):
        tangent = points[min(i + 1, steps)] - points[max(i - 1, 0)]
        normal = Vector((points[i].x, points[i].y * 1.6, 0)).normalized()
        sides.append(tangent.cross(normal).normalized() * width)
    return c.ribbon(name, points, sides, mat)


part(lapel("lapel_under", -1.15, 0.45, 0.006, INNER, 0.030), torso_weights)
part(lapel("lapel_l", -1.25, 0.42, 0.010, TRIM, 0.019), torso_weights)
part(lapel("lapel_under2", 1.15, -0.45, 0.012, INNER, 0.030), torso_weights)
part(lapel("lapel_r", 1.25, -0.42, 0.017, TRIM, 0.019), torso_weights)

# Sash and its hanging ends
sash = c.loft("sash", [ring(z, o) for z, o in ((1.125, 0.008), (1.115, 0.016), (1.06, 0.017), (1.045, 0.009))], SASH, False, False)
part(sash, torso_weights)
buckle = c.box("buckle", on_robe(FRONT, 1.085, 0.022), (0.055, 0.014, 0.05), GOLD, 0.006)
part(buckle, torso_weights)
for sign in (-1, 1):
    pts = [on_robe(FRONT + sign * (0.10 + 0.05 * i / 8), 1.05 - 0.07 * i, 0.022) for i in range(9)]
    part(c.ribbon("sash_end", pts, [Vector((0.017 + 0.0012 * i, 0, 0)) for i in range(9)], SASH), torso_weights)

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
    rows = [c.ellipse(shoulder + direction * a + down * drop, depth * d, down * h, 28) for a, d, h, drop in sleeve_rows]
    sleeve = c.loft("sleeve_" + side, rows, ROBE, True, False)
    c.modify(sleeve, "SOLIDIFY", thickness=0.009, offset=-1)
    part(sleeve, arm_weights)
    a, d, h, drop = sleeve_rows[-1]
    cuff = c.loft("cuff_" + side, [c.ellipse(shoulder + direction * (a - 0.035) + down * (drop - 0.010), depth * (d + 0.003), down * (h - 0.004), 28),
                                   c.ellipse(shoulder + direction * (a + 0.004) + down * drop, depth * (d + 0.004), down * (h + 0.005), 28)], TRIM, False, False)
    c.modify(cuff, "SOLIDIFY", thickness=0.008, offset=0)
    part(cuff, arm_weights)
    under = c.loft("undersleeve_" + side, [c.ellipse(shoulder + direction * a, depth * r, down * r, 16) for a, r in ((0.30, 0.040), (0.50, 0.034))], INNER)
    part(under, arm_weights)

    hand_bone = {"hand_" + side: 1.0}
    hand = lambda p, w=hand_bone: w
    palm = wrist + direction * 0.045
    pieces = [c.loft("palm", [c.ellipse(wrist + direction * a, depth * r1, down * r2, 14) for a, r1, r2 in
                              ((-0.02, 0.022, 0.018), (0.01, 0.030, 0.017), (0.05, 0.037, 0.016), (0.085, 0.034, 0.013))], SKIN)]
    # Index and middle fingers extended: the sword-finger seal (剑指). The others are curled.
    for k, (offset, length, curl) in enumerate(((-0.024, 0.075, 0), (-0.008, 0.082, 0), (0.009, 0.030, 1), (0.024, 0.026, 1))):
        base = wrist + direction * 0.080 + depth * offset
        tip = base + direction * length + (down * 0.018 if curl else Vector())
        pieces.append(c.loft("finger", [c.ellipse(base, depth * 0.0085, down * 0.0085, 8), c.ellipse(tip, depth * 0.0065, down * 0.0065, 8)], SKIN))
    thumb = wrist + direction * 0.03 - depth * 0.030
    pieces.append(c.loft("thumb", [c.ellipse(thumb, depth * 0.010, down * 0.010, 8),
                                   c.ellipse(thumb + direction * 0.045 - depth * 0.012 + down * 0.012, depth * 0.007, down * 0.007, 8)], SKIN))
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
part(c.ellipsoid("face", HC, (0.079, 0.095, 0.116), SKIN, 36, 24, face_shape), head)
part(c.loft("nose", [c.ellipse((0, -0.092, 1.656), (0.005, 0, 0), (0, 0.004, 0), 8), c.ellipse((0, -0.099, 1.632), (0.009, 0, 0), (0, 0.008, 0), 8),
                     c.ellipse((0, -0.094, 1.624), (0.007, 0, 0), (0, 0.004, 0), 8)], SKIN), head)
for sign in (-1, 1):
    part(c.ellipsoid("ear", (sign * 0.079, 0.006, 1.645), (0.009, 0.017, 0.028), SKIN, 12, 8), head)
    part(c.ellipsoid("eye", (sign * 0.031, -0.0862, 1.657), (0.0165, 0.006, 0.0082), EYE, 14, 8), head)
    brow = [Vector((sign * (0.014 + 0.032 * t), -0.0935 + 0.016 * t * t, 1.679 + 0.007 * t - 0.004 * t * t)) for t in (0, 0.33, 0.66, 1)]
    part(c.ribbon("brow", brow, [Vector((0, 0, 0.0032 - 0.0006 * i)) for i in range(4)], HAIR, 0.004), head)
lips = c.material("Lip", (0.55, 0.27, 0.23), 0.6)
part(c.ellipsoid("mouth", (0, -0.0905, 1.602), (0.0165, 0.0045, 0.0036), lips, 14, 6), head)


def hair_cap():
    seg, rows = 40, 20
    verts, faces = [], []
    for r in range(rows + 1):
        for s in range(seg):
            theta = 2 * math.pi * s / seg
            facing = max(0.0, math.cos(theta - FRONT))
            limit = math.pi * (0.72 - 0.42 * lerp01(facing, 0.05, 0.85) + 0.035 * lerp01(facing, 0.9, 1.0))
            phi = limit * r / rows
            p = Vector((math.sin(phi) * math.cos(theta), math.sin(phi) * math.sin(theta), math.cos(phi)))
            verts.append(HC + Vector((p.x * 0.088, p.y * 0.105 + 0.006, p.z * 0.125 + 0.004)))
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
part(c.loft("hair_back", [c.ellipse((0, y, z), (w, 0, 0), (0, d, 0), 20) for z, y, w, d in tail], HAIR), hair_weights)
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
    for obj in [o for o in bpy.context.scene.objects if o.name.startswith("_preview")]:
        bpy.data.objects.remove(obj)
    rig.animation_data.action = actions["Idle"]
    bpy.context.scene.frame_set(1)

c.export_fbx(OUTPUT, [rig, body], animations=True)
