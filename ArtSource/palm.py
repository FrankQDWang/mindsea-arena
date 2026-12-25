"""Draws the palm of qi (掌) from the real hand of the pilots' body.

Run: blender --background --python ArtSource/palm.py -- Assets/Art/Effects/Textures/Palm.png     (needs MPFB)
"""
import math
import os
import sys

import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import pilot_body  # noqa: E402

for old in list(bpy.data.objects):
    bpy.data.objects.remove(old)
pilot_body.OPEN_HAND = True
data = pilot_body.make_body(False)
hand = [i for i, w in enumerate(data["weights"]) if w.get("hand_l", 0) + w.get("forearm_l", 0) > 0.6 and "body" in data["marks"][i]]
inside = set(hand)
faces = [f for f in data["faces"] if all(i in inside for i in f)]
mesh = bpy.data.meshes.new("hand")
mesh.from_pydata(data["points"], [], faces)
obj = bpy.data.objects.new("hand", mesh)
bpy.context.scene.collection.objects.link(obj)
bpy.context.view_layer.objects.active = obj
obj.modifiers.new("Smooth", "SUBSURF").levels = 2
shown = obj.evaluated_get(bpy.context.evaluated_depsgraph_get()).data
points = [v.co.copy() for v in shown.vertices]
normals = [v.normal.copy() for v in shown.vertices]
polygons = [tuple(p.vertices) for p in shown.polygons]
tree = BVHTree.FromPolygons(points, polygons)

wrist, knuckle = data["joints"]["hand_l"][0], data["joints"]["middle_01_l"][0]
up = (knuckle - wrist).normalized()
palm = Vector((-math.sin(0.75), 0, -math.cos(0.75)))
palm = (palm - up * palm.dot(up)).normalized()
side = up.cross(palm).normalized()
centre = wrist + up * 0.085
SIZE, half = 512, 0.125
solid, rim, depth = (np.zeros((SIZE, SIZE)) for _ in range(3))
for row in range(SIZE):
    for col in range(SIZE):
        x, y = ((col + 0.5) / SIZE * 2 - 1) * half, (1 - (row + 0.5) / SIZE * 2) * half
        at, _, face, far = tree.ray_cast(centre + side * x + up * y + palm * 0.3, -palm)
        if at is None:
            continue
        near = polygons[face]
        w = [1 / ((points[i] - at).length + 1e-5) for i in near]
        n = sum((normals[i] * k for i, k in zip(near, w)), Vector()).normalized()
        solid[row, col], rim[row, col], depth[row, col] = 1, 1 - max(0, n.dot(palm)), far


def blur(a, size):
    k = np.exp(-(np.arange(-3 * size, 3 * size + 1) / size) ** 2 / 2)
    k /= k.sum()
    a = np.apply_along_axis(np.convolve, 0, a, k, "same")
    return np.apply_along_axis(np.convolve, 1, a, k, "same")


y = 1 - (np.arange(SIZE) + 0.5) / SIZE * 2
wristfade = np.clip((y + 0.98) / 0.45, 0, 1)[:, None] ** 1.3
creases = np.clip((blur(depth, 5) - depth) * -260, 0, 1) * blur(solid, 4)
body = blur(solid, 9) * solid          # denser in the middle of the fingers and the palm than at their edges
alpha = solid * (0.30 + 0.42 * body + 0.22 * rim) - 0.30 * creases * solid + 0.42 * blur(solid, 14) * (1 - solid)
alpha = blur(np.clip(alpha, 0, 1), 1) * wristfade
pixels = np.ones((SIZE, SIZE, 4), np.float32)
pixels[..., 3] = np.clip(alpha, 0, 1)
image = bpy.data.images.new("Palm", SIZE, SIZE, alpha=True)
image.colorspace_settings.name = "Non-Color"
image.alpha_mode = "CHANNEL_PACKED"
image.pixels = pixels[::-1].ravel()
image.filepath_raw = os.path.abspath(sys.argv[sys.argv.index("--") + 1])
image.file_format = "PNG"
image.save()
