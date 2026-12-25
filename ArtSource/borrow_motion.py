"""Takes single clips out of a motion library and keeps them for our own skeleton, in ArtSource/motion/borrowed.json.

Run: blender --background --factory-startup --python ArtSource/borrow_motion.py -- <UAL1_Standard.glb>
The library is Quaternius' Universal Animation Library (CC0). Every frame holds, for each of our bones, how far it has
turned from its rest pose in the space of the character, and where the hips are.
"""
import json
import math
import os
import sys

import bpy
from mathutils import Vector

CLIPS = ("Death01", "Sword_Attack", "Hit_Chest", "Hit_Head", "Punch_Cross")
BONES = {"hips": "pelvis", "spine": "spine_01", "chest": "spine_03", "neck": "neck_01", "head": "Head"}
for s in "lr":
    BONES.update({"clav_" + s: "clavicle_" + s, "upperarm_" + s: "upperarm_" + s, "forearm_" + s: "lowerarm_" + s, "hand_" + s: "hand_" + s,
                  "thigh_" + s: "thigh_" + s, "shin_" + s: "calf_" + s, "foot_" + s: "foot_" + s})

for old in list(bpy.data.objects):
    bpy.data.objects.remove(old)
bpy.ops.import_scene.gltf(filepath=sys.argv[sys.argv.index("--") + 1])
rig = next(o for o in bpy.data.objects if o.type == "ARMATURE")
turned = rig.matrix_world.to_quaternion()
rest = {ours: turned @ rig.data.bones[theirs].matrix_local.to_quaternion() for ours, theirs in BONES.items()}
place = lambda name: rig.matrix_world @ rig.data.bones[name].head_local

# Our arms rest lower than the library's. This turns them up to where its own begin.
level = {}
for s, sign in (("l", 1), ("r", -1)):
    low = Vector((sign * math.cos(0.75), 0, -math.sin(0.75)))
    for ours, a, b in (("upperarm_", "upperarm_", "lowerarm_"), ("forearm_", "lowerarm_", "hand_"), ("hand_", "hand_", "middle_01_")):
        level[ours + s] = low.rotation_difference((place(b + s) - place(a + s)).normalized())

out = {}
for name in CLIPS:
    action = bpy.data.actions[name]
    rig.animation_data.action = action
    if action.slots:
        rig.animation_data.action_slot = action.slots[0]
    frames = []
    for f in range(int(action.frame_range[0]), int(action.frame_range[1]) + 1):
        bpy.context.scene.frame_set(f)
        bones = {}
        for ours, theirs in BONES.items():
            q = turned @ rig.pose.bones[theirs].matrix.to_quaternion() @ rest[ours].inverted()
            if ours in level:
                q = q @ level[ours]
            bones[ours] = [round(x, 4) for x in q]
        hips = rig.matrix_world @ rig.pose.bones["pelvis"].head - place("pelvis")
        frames.append({"at": [round(x, 4) for x in hips], "bones": bones})
    out[name] = frames
path = os.path.join(os.path.dirname(os.path.abspath(__file__)), "motion", "borrowed.json")
os.makedirs(os.path.dirname(path), exist_ok=True)
with open(path, "w") as file:
    json.dump(out, file, separators=(",", ":"))
print({k: len(v) for k, v in out.items()}, os.path.getsize(path))
