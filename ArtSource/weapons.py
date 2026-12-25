"""Builds the two starting swords.

Run: Blender --background --python ArtSource/weapons.py -- <models_dir> [preview_dir]
Swords point along -Y in Blender (+Z in Unity) with the origin at the centre of mass.
"""
import os
import sys

import bpy

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c

args = sys.argv[sys.argv.index("--") + 1:]
MODELS = os.path.abspath(args[0])
PREVIEW = os.path.abspath(args[1]) if len(args) > 1 else None
c.reset_scene()

import swords  # noqa: E402  after the reset, because it creates materials

os.makedirs(MODELS, exist_ok=True)
objects = {"LightSword": swords.light_sword(), "HeavySword": swords.heavy_sword()}
objects["HeavySword"].location.x = 0.45
if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    c.render(os.path.join(PREVIEW, "swords.png"), (0.25, -0.9, 2.3), (0.22, -0.12, 0), (760, 760), 55)
    c.render(os.path.join(PREVIEW, "hilts.png"), (0.30, -0.15, 1.0), (0.24, 0.24, 0), (900, 760), 50)
objects["HeavySword"].location.x = 0
for name, obj in objects.items():
    obj.hide_render = False
    print(name, sum(len(p.vertices) - 2 for p in obj.data.polygons), "triangles")
    c.export_fbx(os.path.join(MODELS, name + ".fbx"), [obj])
