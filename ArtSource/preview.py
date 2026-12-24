"""Renders the exported models together, framed like the in-game chase camera.

Run: Blender --background --factory-startup --python ArtSource/preview.py -- <models_dir> <output.png>
This is a Blender picture for judging the art, not a game screenshot.
"""
import math
import os
import sys

import bpy
from mathutils import Euler, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c

MODELS, OUTPUT = (os.path.abspath(a) for a in sys.argv[sys.argv.index("--") + 1:][:2])
c.reset_scene()


def load(name):
    before = set(bpy.data.objects)
    bpy.ops.import_scene.fbx(filepath=os.path.join(MODELS, name + ".fbx"))
    return [o for o in bpy.data.objects if o not in before]


def place(objects, location, heading):
    pivot = bpy.data.objects.new("pivot", None)
    bpy.context.scene.collection.objects.link(pivot)
    for o in objects:
        if o.parent is None:
            o.parent = pivot
    pivot.location = location
    pivot.rotation_euler = heading
    return pivot


def cultivator(location, heading, clip, frame, robe=None):
    objects = load("Cultivator")
    rig = next(o for o in objects if o.type == "ARMATURE")
    body = next(o for o in objects if o.type == "MESH")
    action = next(a for a in bpy.data.actions if a.name.split("|")[-1].split(".")[0] == clip)
    rig.animation_data_create().action = action
    if action.slots:
        rig.animation_data.action_slot = action.slots[0]
    if robe:
        for slot in body.material_slots:
            if slot.material.name.split(".")[0] == "Robe":
                slot.material = slot.material.copy()
                next(n for n in slot.material.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (*robe, 1)
    place(objects, location, (0, 0, heading))
    return frame


load("Stage")
load("Peaks")
cultivator((0, -4.5, 0.5), math.pi, "Cast", 15)
cultivator((-1.0, 5.0, 1.9), 0.15, "Idle", 15, (0.36, 0.08, 0.07))
place(load("LightSword"), (0.75, -2.2, 2.0), (0.12, 0.5, math.pi + 0.75))
place(load("HeavySword"), (0.25, 3.7, 2.35), (0.25, 0.4, -0.35))
bpy.context.scene.frame_set(15)

# Distance haze, close to the fog set in the game
haze = (0.62, 0.73, 0.80)
for mat in bpy.data.materials:
    if not mat.node_tree:
        continue
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    out = next((n for n in nodes if n.type == "OUTPUT_MATERIAL"), None)
    if not out or not out.inputs[0].links:
        continue
    surface = out.inputs[0].links[0].from_socket
    view = nodes.new("ShaderNodeCameraData")
    amount = nodes.new("ShaderNodeMath")
    amount.operation = "MULTIPLY"
    amount.inputs[1].default_value = 0.0062
    square = nodes.new("ShaderNodeMath")
    square.operation = "POWER"
    square.inputs[1].default_value = 2
    decay = nodes.new("ShaderNodeMath")
    decay.operation = "SUBTRACT"
    decay.inputs[0].default_value = 1
    power = nodes.new("ShaderNodeMath")
    power.operation = "EXPONENT"
    negative = nodes.new("ShaderNodeMath")
    negative.operation = "MULTIPLY"
    negative.inputs[1].default_value = -1
    links.new(view.outputs["View Distance"], amount.inputs[0])
    links.new(amount.outputs[0], square.inputs[0])
    links.new(square.outputs[0], negative.inputs[0])
    links.new(negative.outputs[0], power.inputs[0])
    links.new(power.outputs[0], decay.inputs[1])
    glow = nodes.new("ShaderNodeEmission")
    glow.inputs[0].default_value = (*haze, 1)
    mix = nodes.new("ShaderNodeMixShader")
    links.new(decay.outputs[0], mix.inputs[0])
    links.new(surface, mix.inputs[1])
    links.new(glow.outputs[0], mix.inputs[2])
    links.new(mix.outputs[0], out.inputs[0])

c.render(OUTPUT, (1.15, -8.9, 2.35), (0.1, 2.0, 1.95), (1600, 900), 26, sun=3.4, sky=haze)
