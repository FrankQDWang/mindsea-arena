"""Pictures of a person built by person.py, before they go into the game.

Run: blender --background <scene.blend> --python ArtSource/person_preview.py -- <Name> pictures=<dir> photos=<dir> out=<dir> [views=whole,bust,...] [size=1000] [fine]
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Quaternion, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import people  # noqa: E402
import pilot_motion as motion  # noqa: E402

args = sys.argv[sys.argv.index("--") + 1:]
NAME, ME = args[0], people.PEOPLE[args[0]]
option = {a.split("=")[0]: a.split("=")[1] for a in args if "=" in a}
SURFACES = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Art", "Surfaces")
SIZE = int(option.get("size", 1000))
person, rig = bpy.data.objects[NAME], bpy.data.objects["CultivatorRig"]


def find(name):
    return next((os.path.join(d, name) for d, _, files in os.walk(option["photos"]) if name in files), None)


def build(mat, color=None, normal=None, mask=None, dye=(1, 1, 1), scale=1.0, rough=None, metal=0.0, hair=False, skin=False, dirt=0.0, wear=0.0, strength=1.0):
    """A stand-in for the game's shaders, made of the same pictures."""
    mat.use_nodes = True
    t = mat.node_tree
    t.nodes.clear()
    L = t.links
    out, p = t.nodes.new("ShaderNodeOutputMaterial"), t.nodes.new("ShaderNodeBsdfPrincipled")
    L.new(p.outputs[0], out.inputs[0])
    uv = t.nodes.new("ShaderNodeUVMap")
    uv.uv_map = "UV"
    place = t.nodes.new("ShaderNodeMapping")
    place.inputs["Scale"].default_value = (scale,) * 3
    L.new(uv.outputs[0], place.inputs[0])

    def picture(path, plain=False):
        n = t.nodes.new("ShaderNodeTexImage")
        n.image = bpy.data.images.load(path, check_existing=True)
        if plain:
            n.image.colorspace_settings.name = "Non-Color"
        L.new(place.outputs[0], n.inputs[0])
        return n

    def math_(kind, a, b):
        n = t.nodes.new("ShaderNodeMath")
        n.operation = kind
        for i, x in enumerate((a, b)):
            if isinstance(x, (int, float)):
                n.inputs[i].default_value = x
            else:
                L.new(x, n.inputs[i])
        return n.outputs[0]

    def mix(a, b, f, kind="MIX"):
        n = t.nodes.new("ShaderNodeMix")
        n.data_type, n.blend_type = "RGBA", kind
        for i, x in ((0, f), (6, a), (7, b)):
            if isinstance(x, (int, float)):
                n.inputs[i].default_value = x
            elif isinstance(x, tuple):
                n.inputs[i].default_value = (*x, 1)
            else:
                L.new(x, n.inputs[i])
        return n.outputs[2]

    vertex = t.nodes.new("ShaderNodeVertexColor")
    vertex.layer_name = "Col"
    split = t.nodes.new("ShaderNodeSeparateColor")
    L.new(vertex.outputs[0], split.inputs[0])
    shade = dye
    if color:
        image = picture(color)
        shade = mix(image.outputs[0], dye, 1.0, "MULTIPLY")
        if hair:
            L.new(image.outputs[1], p.inputs["Alpha"])
    if mask:
        packed = t.nodes.new("ShaderNodeSeparateColor")
        L.new(picture(mask, True).outputs[0], packed.inputs[0])
        if skin:
            L.new(packed.outputs[0], p.inputs["Roughness"])
        else:
            weave = t.nodes.new("ShaderNodeCombineColor")
            tone = math_("ADD", math_("MULTIPLY", packed.outputs[0], 1.5), 0.25)
            for i in range(3):
                L.new(tone, weave.inputs[i])
            shade = mix(shade, weave.outputs[0], 1.0, "MULTIPLY")
            if rough is None:
                L.new(packed.outputs[1], p.inputs["Roughness"])
            else:
                L.new(math_("MULTIPLY", packed.outputs[1], rough * 1.4), p.inputs["Roughness"])
    elif rough is not None:
        p.inputs["Roughness"].default_value = rough
    if dirt or wear:
        where = t.nodes.new("ShaderNodeTexCoord")
        for size, amount, tint in ((3.5, dirt, (0.055, 0.042, 0.030)), (16.0, dirt * 0.6, (0.10, 0.080, 0.058))):
            cloud = t.nodes.new("ShaderNodeTexNoise")
            cloud.inputs["Scale"].default_value, cloud.inputs["Detail"].default_value = size, 6
            L.new(where.outputs["Object"], cloud.inputs["Vector"])
            shade = mix(shade, tint, math_("MULTIPLY", math_("MAXIMUM", math_("SUBTRACT", cloud.outputs[0], 0.44), 0.0), amount * 4))
        if wear:
            edge = math_("MULTIPLY", math_("MAXIMUM", math_("SUBTRACT", 0.30, split.outputs[1]), 0.0), wear * 3)
            shade = mix(shade, (0.12, 0.095, 0.07), edge)
    light = t.nodes.new("ShaderNodeCombineColor")
    for i in range(3):
        L.new(split.outputs[0], light.inputs[i])
    shade = mix(shade, light.outputs[0], 1.0, "MULTIPLY")
    L.new(shade, p.inputs["Base Color"])
    if normal:
        n = t.nodes.new("ShaderNodeNormalMap")
        n.inputs["Strength"].default_value = strength
        L.new(picture(normal, True).outputs[0], n.inputs["Color"])
        L.new(n.outputs[0], p.inputs["Normal"])
    p.inputs["Metallic"].default_value = metal
    if skin:
        p.inputs["Subsurface Weight"].default_value = 0.22
        p.inputs["Subsurface Radius"].default_value = (1, 0.35, 0.2)
        p.inputs["Subsurface Scale"].default_value = 0.004


cloth = lambda kind: dict(normal=os.path.join(SURFACES, kind + "Normal.jpg"), mask=os.path.join(SURFACES, kind + "Mask.jpg"))
drawn = lambda name: os.path.join(option["pictures"], name)
HAIRS = drawn("Hairs.png")
LOOKS = {
    NAME + "Skin": dict(color=drawn(NAME + "Skin.jpg"), normal=drawn(NAME + "SkinNormal.png"), mask=drawn(NAME + "SkinMask.jpg"), skin=True),
    NAME + "Body": dict(color=find(ME["photo"]), dye=ME["tint"], rough=0.55, skin=True, dirt=ME["dirt"] * 0.5),
    NAME + "Eye": dict(color=drawn(NAME + "Eye.jpg"), rough=0.06),
    NAME + "Hair": dict(color=HAIRS, dye=tuple(x * 1.5 for x in ME["hair"]), rough=0.55, hair=True),
    "Lash": dict(color=HAIRS, dye=(0.01, 0.008, 0.007), rough=0.6, hair=True),
    "LordCoat": dict(dye=(0.105, 0.020, 0.017), scale=3.0, dirt=0.7, wear=1.0, **cloth("Wool")),
    "LordUnder": dict(dye=(0.14, 0.115, 0.085), scale=3.0, dirt=0.8, wear=1.0, **cloth("Linen")),
    "LordTrim": dict(dye=(0.030, 0.024, 0.022), scale=3.0, dirt=0.5, wear=0.6, **cloth("Wool")),
    "LordCloak": dict(dye=(0.034, 0.029, 0.030), scale=2.4, dirt=0.35, wear=1.0, **cloth("Wool")),
    "Iron": dict(dye=(0.17, 0.155, 0.14), scale=3.0, rough=0.62, metal=0.85, dirt=0.9, strength=0.5, **cloth("Leather")),
    "Bronze": dict(dye=(0.19, 0.125, 0.065), scale=5.0, rough=0.75, metal=0.9, dirt=0.8, strength=0.4, **cloth("Leather")),
    "DarkLeather": dict(dye=(0.055, 0.031, 0.020), scale=3.0, dirt=0.6, **cloth("Leather")),
    "Fur": dict(color=HAIRS, dye=(0.115, 0.090, 0.070), rough=0.8, hair=True),
    "Hemp": dict(dye=(0.150, 0.126, 0.098), scale=2.6, dirt=1.0, wear=1.0, strength=1.3, **cloth("Linen")),
    "HempDark": dict(dye=(0.050, 0.044, 0.041), scale=2.6, dirt=1.0, wear=1.0, strength=1.3, **cloth("Linen")),
    "Wraps": dict(dye=(0.18, 0.15, 0.11), scale=4.0, dirt=1.2, strength=1.3, **cloth("Linen")),
    "Straw": dict(color=HAIRS, dye=(0.30, 0.215, 0.110), rough=0.75, hair=True),
    "Rope": dict(dye=(0.20, 0.145, 0.080), scale=9.0, dirt=0.8, strength=1.5, **cloth("Linen")),
    "Gourd": dict(dye=(0.16, 0.070, 0.024), scale=2.0, rough=0.42, dirt=0.7, strength=0.3, **cloth("Leather")),
}
for slot in person.material_slots:
    if slot.material.name in LOOKS:
        build(slot.material, **LOOKS[slot.material.name])

# A way of standing for each ---------------------------------------------------
X, Y, Z = motion.X, motion.Y, motion.Z
lean = motion.forward
STAND = {
    "lord": dict(chest=(lean(-4), (Z, 10)), head=(lean(2), (Z, -4)), right=((-0.42, 0.10, -0.90), (0.42, -0.62, -0.42), (0.75, -0.62, -0.10), (0.1, -0.3, -1)), left=((0.42, 0.18, -0.90), (0.10, 0.02, -1), (0.05, -0.05, -1), (0, -1, 0)),
                 legs=((5, 2, 6, 1), (-3, 3, 3, 0))),
    "swordsman": dict(hips=(lean(5),), spine=(lean(6),), chest=(lean(8), (Z, 12)), head=(lean(4), (Z, -6), (Y, 3)), right=((-0.35, 0.05, -0.93), (-0.12, -0.18, -1), (-0.05, -0.15, -1), (0, -1, -0.1)), left=((-0.40, 0.12, -0.90), (0.35, -0.55, -0.50), (0.60, -0.60, -0.25), (0, -0.3, -1)),
                      legs=((9, 0, 9, -2), (-6, 1, 6, 0))),
}


def stand(shape):
    pose = motion.pose_of(**shape)
    rest = {b.name: b.matrix_local.to_quaternion() for b in rig.data.bones}
    rig.animation_data.action = None
    for pb in rig.pose.bones:
        pb.rotation_mode = "QUATERNION"
        pb.rotation_quaternion = rest[pb.name].inverted() @ pose.get(pb.name, Quaternion()) @ rest[pb.name]
        pb.location = (0, 0, 0)


if "flying" not in args:
    stand(STAND[ME["style"]])
for key in person.data.shape_keys.key_blocks[1:]:
    key.value = float(option.get(key.name, 0))
bpy.context.view_layer.update()

# Light and views --------------------------------------------------------------
scene = bpy.context.scene
scene.render.engine = "CYCLES" if "fine" in args else "BLENDER_EEVEE"
if "fine" in args:
    scene.cycles.samples, scene.cycles.use_denoising, scene.cycles.device, scene.cycles.transparent_max_bounces = 64, True, "CPU", 32
else:
    scene.eevee.taa_render_samples = 48
scene.view_settings.view_transform, scene.view_settings.look = "AgX", "AgX - Medium High Contrast"
world = bpy.data.worlds.new("dusk")
scene.world = world
t = world.node_tree
if t:
    g = next((n for n in t.nodes if n.type == "BACKGROUND"), None) or t.nodes.new("ShaderNodeBackground")
    o = next((n for n in t.nodes if n.type == "OUTPUT_WORLD"), None) or t.nodes.new("ShaderNodeOutputWorld")
    t.links.new(g.outputs[0], o.inputs[0])
    g.inputs[0].default_value = (0.060, 0.066, 0.076, 1)
head = rig.matrix_world @ rig.pose.bones["head"].head
top = head.z + 0.24


def lamp(at, aim, energy, size, color):
    light = bpy.data.lights.new("lamp", "AREA")
    light.energy, light.size, light.color = energy, size, color
    obj = bpy.data.objects.new("lamp", light)
    scene.collection.objects.link(obj)
    obj.location = at
    obj.rotation_euler = (aim - Vector(at)).to_track_quat("-Z", "Y").to_euler()


middle = Vector((0, 0, top * 0.62))
lamp((2.2, -2.9, 3.1), middle, 210, 0.9, (1, 0.95, 0.88))
lamp((-2.6, 2.2, 2.6), middle, 330, 1.2, (0.62, 0.76, 1))
lamp((2.4, 2.4, 1.8), middle, 90, 1.0, (0.8, 0.86, 1))
lamp((-2.6, -2.6, 1.2), middle, 24, 2.2, (0.7, 0.82, 1))
lamp((0.5, -2.6, top + 0.4), head, 7, 0.2, (1, 1, 1))
ground = bpy.data.meshes.new("ground")
ground.from_pydata([(-9, -9, 0), (9, -9, 0), (9, 9, 0), (-9, 9, 0)], [], [(0, 1, 2, 3)])
floor = bpy.data.objects.new("ground", ground)
scene.collection.objects.link(floor)
shown = person.evaluated_get(bpy.context.evaluated_depsgraph_get())
spots = np.empty(len(shown.data.vertices) * 3, np.float32)
shown.data.vertices.foreach_get("co", spots)
floor.location.z = float(np.sort(spots[2::3])[40])
earth = bpy.data.materials.new("earth")
ground.materials.append(earth)
earth.use_nodes = True
b = next((n for n in earth.node_tree.nodes if n.type == "BSDF_PRINCIPLED"), None)
if b:
    b.inputs["Base Color"].default_value, b.inputs["Roughness"].default_value = (0.045, 0.043, 0.042, 1), 0.95
camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
scene.collection.objects.link(camera)
scene.camera = camera
VIEWS = {       # at, from (relative), lens, width / height
    "whole": ((0, 0, top * 0.50), (1.6, -6.0, 0.15), 70, 0.62), "front": ((0, 0, top * 0.50), (0, -6.2, 0.1), 70, 0.62), "back": ((0, 0, top * 0.50), (-1.8, 5.9, 0.4), 70, 0.62), "side": ((0, 0, top * 0.50), (6.2, -0.3, 0.2), 70, 0.62),
    "bust": ((head.x, head.y, head.z - 0.03), (0.55, -1.75, 0.02), 80, 0.85), "face": ((head.x, head.y, head.z + 0.05), (0.10, -1.40, 0.0), 125, 0.85), "profile": ((head.x, head.y, head.z + 0.0), (1.5, -0.2, 0.0), 95, 0.85),
}
for view in option.get("views", "whole,back,bust").split(","):
    at, away, lens, shape = VIEWS[view]
    camera.data.lens = lens
    camera.data.sensor_fit = "VERTICAL"
    camera.data.sensor_height = 24
    camera.location = Vector(at) + Vector(away)
    camera.rotation_euler = (-Vector(away)).to_track_quat("-Z", "Y").to_euler()
    scene.render.resolution_x, scene.render.resolution_y = int(SIZE * shape), SIZE
    scene.render.filepath = os.path.join(option["out"], "%s_%s.png" % (NAME, view))
    bpy.ops.render.render(write_still=True)
