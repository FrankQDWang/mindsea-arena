"""The bodies of the two pilots, from the MakeHuman base mesh (CC0) through the Blender add-on MPFB.

make_body() returns the skin with its arms straightened and its fingers posed, the places of the joints, and the
bone weights, all in our own bone names. Blender space: Z up, the character faces -Y, metres.
"""
import gzip
import importlib
import math
import os

import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector

MPFB = "bl_ext.user_default.mpfb"

# Which of our bones takes over the weights of which MakeHuman bone.
BONES = {"pelvis": "hips", "spine_01": "spine", "spine_02": "spine", "spine_03": "chest", "neck_01": "neck", "head": "head"}
for s in "lr":
    BONES.update({"clavicle_" + s: "clav_" + s, "upperarm_" + s: "upperarm_" + s, "lowerarm_" + s: "forearm_" + s, "hand_" + s: "hand_" + s,
                  "thigh_" + s: "thigh_" + s, "calf_" + s: "shin_" + s, "foot_" + s: "foot_" + s, "ball_" + s: "foot_" + s})
    for f in ("index", "middle", "ring", "pinky", "thumb"):
        for k in (1, 2, 3):
            BONES["%s_0%d_%s" % (f, k, s)] = "hand_" + s

YOUNG = dict(gender=1.0, age=0.56, muscle=0.66, weight=0.36, height=0.63, proportions=0.85)
OLD = dict(gender=1.0, age=0.90, muscle=0.58, weight=0.40, height=0.66, proportions=0.70)
# A lean face with a high nose and long eyes. "l-" stands for both sides.
YOUNG_FACE = {
    "head/head-oval": 0.25, "head/head-fat-decr": 0.60, "head/head-scale-horiz-decr": 0.15, "head/head-scale-vert-decr": 0.25, "head/head-angle-in": 0.10,
    "cheek/l-cheek-volume-decr": 0.55, "cheek/l-cheek-bones-incr": 0.30, "cheek/l-cheek-inner-decr": 0.25,
    "chin/chin-width-decr": 0.10, "chin/chin-prominent-incr": 0.30, "chin/chin-jaw-drop-decr": 0.25, "chin/chin-bones-incr": 0.45,
    "eyes/l-eye-scale-incr": 0.42, "eyes/l-eye-corner2-up": 0.45, "eyes/l-eye-corner1-down": 0.15, "eyes/l-eye-height2-incr": 0.05, "eyes/l-eye-height3-decr": 0.10, "eyes/l-eye-bag-decr": 0.30, "eyes/l-eye-epicanthus-out": 0.25,
    "eyebrows/eyebrows-trans-forward": 0.22, "eyebrows/eyebrows-trans-down": 0.30, "eyebrows/eyebrows-angle-up": 0.20,
    "nose/nose-width1-decr": 0.35, "nose/nose-width2-decr": 0.35, "nose/nose-width3-decr": 0.55, "nose/nose-greek-incr": 0.35, "nose/nose-flaring-decr": 0.40, "nose/nose-point-width-decr": 0.35, "nose/nose-scale-depth-incr": 0.25, "nose/nose-volume-decr": 0.15, "nose/nose-scale-vert-decr": 0.25,
    "neck/neck-scale-horiz-incr": 0.30,
    "mouth/mouth-scale-horiz-decr": 0.32, "mouth/mouth-lowerlip-volume-decr": 0.30, "mouth/mouth-upperlip-volume-decr": 0.15, "mouth/mouth-cupidsbow-incr": 0.35,
}
OLD_FACE = {
    "head/head-fat-decr": 0.75, "head/head-rectangular": 0.25, "head/head-scale-horiz-decr": 0.25, "head/head-age-incr": 0.25,
    "cheek/l-cheek-volume-decr": 0.95, "cheek/l-cheek-bones-incr": 0.75, "cheek/l-cheek-inner-decr": 0.45,
    "chin/chin-bones-incr": 0.35, "chin/chin-prominent-incr": 0.25,
    "eyes/l-eye-scale-incr": 0.25, "eyes/l-eye-corner2-up": 0.30, "eyes/l-eye-bag-incr": 0.45, "eyes/l-eye-push1-in": 0.30, "eyes/l-eye-eyefold-down": 0.25, "eyes/l-eye-epicanthus-out": 0.20,
    "eyebrows/eyebrows-trans-forward": 0.65, "eyebrows/eyebrows-angle-down": 0.20, "forehead/forehead-temple-decr": 0.45,
    "nose/nose-hump-incr": 0.45, "nose/nose-greek-incr": 0.30, "nose/nose-width1-decr": 0.35, "nose/nose-width3-decr": 0.35, "nose/nose-point-down": 0.30, "nose/nose-scale-depth-incr": 0.30, "nose/nose-flaring-decr": 0.25,
    "mouth/mouth-lowerlip-volume-decr": 0.45, "mouth/mouth-upperlip-volume-decr": 0.45, "mouth/mouth-angles-down": 0.25,
}


OPEN_HAND = False       # the left hand flat with its fingers spread, for palm.py


def targets_folder():
    return os.path.join(os.path.dirname(importlib.import_module(MPFB).__file__), "data", "targets")


def target_delta(name, count):
    """How far a MakeHuman target moves every vertex, in our space."""
    out = np.zeros((count, 3), np.float32)
    with gzip.open(os.path.join(targets_folder(), name + ".target.gz"), "rt") as lines:
        for line in lines:
            if line.strip() and line[0] != "#":
                i, x, y, z = line.split()
                if int(i) < count:
                    out[int(i)] = (float(x) * 0.1, -float(z) * 0.1, float(y) * 0.1)
    return out


def make_body(elder):
    """elder is False or True for the first two pilots, or a dict with "macro", "race" and "face" (see people.py)."""
    person = elder if isinstance(elder, dict) else None
    human = importlib.import_module(MPFB + ".services.humanservice").HumanService
    targets = importlib.import_module(MPFB + ".services.targetservice").TargetService
    detail = targets.get_default_macro_info_dict()
    detail.update(person["macro"] if person else OLD if elder else YOUNG)
    detail["race"] = person["race"] if person else {"asian": 1.0, "caucasian": 0.0, "african": 0.0} if not elder else {"asian": 0.8, "caucasian": 0.2, "african": 0.0}
    body = human.create_human(mask_helpers=False, detailed_helpers=True, extra_vertex_groups=True, feet_on_ground=True, scale=0.1, macro_detail_dict=detail)
    folder = targets_folder()
    for name, strength in (person["face"] if person else OLD_FACE if elder else YOUNG_FACE).items():
        # "l-" means both sides, unless the name begins with "=".
        for each in {name.lstrip("="), name if name[0] == "=" else name.replace("/l-", "/r-")} - {name if name[0] == "=" else ""}:
            path = os.path.join(folder, each + ".target.gz")
            assert os.path.exists(path), path
            targets.load_target(body, path, weight=strength, name=os.path.basename(each))
    rig = human.add_builtin_rig(body, "game_engine")
    pose(rig)
    bpy.context.view_layer.update()

    # Freeze shape and pose into plain vertices.
    shaped = body.evaluated_get(bpy.context.evaluated_depsgraph_get())
    mesh = shaped.to_mesh()
    points = np.empty(len(mesh.vertices) * 3, np.float32)
    mesh.vertices.foreach_get("co", points)
    points = points.reshape(-1, 3)
    world = np.array(body.matrix_world)
    points = points @ world[:3, :3].T + world[:3, 3]
    shaped.to_mesh_clear()
    joints = {b.name: ((rig.matrix_world @ b.head).copy(), (rig.matrix_world @ b.tail).copy()) for b in rig.pose.bones}

    names = {g.index: g.name for g in body.vertex_groups}
    weights, marks = [], []
    for v in body.data.vertices:
        w, m = {}, set()
        for g in v.groups:
            name = names[g.group]
            if name in BONES:
                w[BONES[name]] = w.get(BONES[name], 0) + g.weight
            elif g.weight > 0.5:
                m.add(name)
        total = sum(w.values()) or 1
        weights.append({k: x / total for k, x in w.items() if x / total > 0.004})
        marks.append(m)
    faces = [tuple(p.vertices) for p in body.data.polygons]
    uv = body.data.uv_layers.active.data
    uvs = [[tuple(uv[i].uv) for i in p.loop_indices] for p in body.data.polygons]
    bpy.data.objects.remove(body)
    bpy.data.objects.remove(rig)
    return dict(points=[Vector(p) for p in points.tolist()], faces=faces, uvs=uvs, weights=weights, marks=marks, joints=joints)


def pose(rig):
    """Arms straight and lower, the right hand in the sword-finger seal (剑指), the left one at ease."""
    bones = rig.pose.bones

    def aim(name, direction):
        bone = bones[name]
        bpy.context.view_layer.update()
        now = (bone.tail - bone.head).normalized()
        turn = now.rotation_difference(Vector(direction).normalized())
        bone.matrix = Matrix.Translation(bone.head) @ turn.to_matrix().to_4x4() @ Matrix.Translation(-bone.head) @ bone.matrix

    for side, sign in (("l", 1), ("r", -1)):
        along = Vector((sign * math.cos(0.75), 0, -math.sin(0.75)))
        aim("upperarm_" + side, along)
        aim("lowerarm_" + side, along)
        # Bring the middle finger in line with the arm, so the hand goes straight on from it.
        bpy.context.view_layer.update()
        hand = bones["hand_" + side]
        knuckle = bones["middle_01_" + side]
        turn = (knuckle.head - hand.head).normalized().rotation_difference(along)
        hand.matrix = Matrix.Translation(hand.head) @ turn.to_matrix().to_4x4() @ Matrix.Translation(-hand.head) @ hand.matrix
        bpy.context.view_layer.update()
        # Then roll it until the knuckles lie across the arm from front to back.
        across = (bones["index_01_" + side].head - bones["pinky_01_" + side].head)
        across = (across - along * across.dot(along)).normalized()
        roll = across.rotation_difference(Vector((0, -1, 0)))
        hand.matrix = Matrix.Translation(hand.head) @ roll.to_matrix().to_4x4() @ Matrix.Translation(-hand.head) @ hand.matrix
        palm = Vector((-sign * math.sin(0.75), 0, -math.cos(0.75)))      # the way the palm faces

        def curl(finger, degrees, spread=0.0):
            for k, d in enumerate(degrees, 1):
                bpy.context.view_layer.update()
                bone = bones["%s_0%d_%s" % (finger, k, side)]
                angle = math.radians(d)
                base = along * math.cos(angle) + palm * math.sin(angle) + Vector((0, -1, 0)) * spread
                aim(bone.name, base)

        if side == "r":
            curl("index", (4, 6, 8), 0.02)
            curl("middle", (3, 5, 7), 0.0)
            curl("ring", (62, 150, 205))
            curl("pinky", (60, 148, 205))
            thumb = ((0.55, 0.62, -0.55), (0.62, 0.70, -0.10), (0.55, 0.62, 0.42))
        elif OPEN_HAND:
            curl("index", (2, 4, 6), 0.16)
            curl("middle", (0, 3, 5), 0.03)
            curl("ring", (2, 4, 6), -0.12)
            curl("pinky", (4, 6, 8), -0.30)
            thumb = ((0.62, 0.20, -0.80), (0.72, 0.14, -0.70), (0.78, 0.10, -0.62))
        else:
            curl("index", (10, 24, 38), 0.05)
            curl("middle", (16, 34, 50), 0.01)
            curl("ring", (22, 42, 60), -0.02)
            curl("pinky", (26, 46, 64), -0.08)
            thumb = ((0.72, 0.36, -0.60), (0.85, 0.36, -0.36), (0.90, 0.38, -0.15))
        for k, (a, p, y) in enumerate(thumb, 1):
            aim("thumb_0%d_%s" % (k, side), along * a + palm * p + Vector((0, 1, 0)) * y)
