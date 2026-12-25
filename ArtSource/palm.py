"""Makes the palm of qi (掌) from the real hand of the pilots' body.

Run: blender --background --python ArtSource/palm.py -- Assets/Art/Models/Palm.fbx     (needs MPFB)
The hand is one metre high, fingers up, and pushes towards +Z in Unity. The height is in the second texture coordinate:
the shader lets the wrist dissolve by it.
"""
import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c  # noqa: E402
import pilot_body  # noqa: E402

for old in list(bpy.data.objects):
    bpy.data.objects.remove(old)
pilot_body.OPEN_HAND = True
data = pilot_body.make_body(False)
hand = [i for i, w in enumerate(data["weights"]) if w.get("hand_l", 0) + w.get("forearm_l", 0) > 0.6 and "body" in data["marks"][i]]
inside = set(hand)
faces = [f for f in data["faces"] if all(i in inside for i in f)]
wrist, knuckle = data["joints"]["hand_l"][0], data["joints"]["middle_01_l"][0]
up = (knuckle - wrist).normalized()
palm = Vector((-math.sin(0.75), 0, -math.cos(0.75)))
palm = (palm - up * palm.dot(up)).normalized()
side = up.cross(palm).normalized()
centre, high = wrist + up * 0.085, 0.25
turn = Matrix((side, up, palm))       # particles take the mesh as it is in the file, without the turn of its object
points = [turn @ (p - centre) / high for p in data["points"]]
faces = [f for f in faces if all(points[i].y > -0.56 for i in f)]
used = sorted({i for f in faces for i in f})
place = {i: k for k, i in enumerate(used)}
mesh = bpy.data.meshes.new("Palm")
mesh.from_pydata([points[i] for i in used], [], [[place[i] for i in f] for f in faces])
mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))
layer = mesh.uv_layers.new(name="Height")
for loop in mesh.loops:
    p = mesh.vertices[loop.vertex_index].co
    layer.data[loop.index].uv = (p.x + 0.5, p.y + 0.5)
obj = bpy.data.objects.new("Palm", mesh)
bpy.context.scene.collection.objects.link(obj)
bpy.context.view_layer.objects.active = obj
obj.select_set(True)
obj.modifiers.new("Smooth", "SUBSURF").levels = 1
bpy.ops.object.modifier_apply(modifier="Smooth")
print("Palm", sum(len(p.vertices) - 2 for p in mesh.polygons), "triangles", [round(v, 2) for v in obj.dimensions])
c.export_fbx(os.path.abspath(sys.argv[sys.argv.index("--") + 1]), [obj])
