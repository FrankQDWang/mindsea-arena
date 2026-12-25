"""Shared mesh helpers for the procedural art scripts (Blender Python)."""
import math

import bmesh
import bpy
from mathutils import Vector


def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name, rgb, roughness=0.75, metallic=0.0, emission=0.0):
    mat = bpy.data.materials.get(name)
    if mat:
        return mat
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    mat.diffuse_color = (*rgb, 1)
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*rgb, 1)
    bsdf.inputs["Roughness"].default_value = roughness
    bsdf.inputs["Metallic"].default_value = metallic
    if emission:
        bsdf.inputs["Emission Color"].default_value = (*rgb, 1)
        bsdf.inputs["Emission Strength"].default_value = emission
    return mat


def mesh_object(name, verts, faces, mat, smooth=True):
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata([tuple(v) for v in verts], [], faces)
    mesh.validate()
    mesh.materials.append(mat)
    for poly in mesh.polygons:
        poly.use_smooth = smooth
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def loft(name, rings, mat, cap_start=True, cap_end=True, skip=None, smooth=True):
    """Join rings of equal length. skip(ring_index, segment_index) leaves a hole."""
    count = len(rings[0])
    verts = [v for ring in rings for v in ring]
    faces = []
    for r in range(len(rings) - 1):
        for s in range(count):
            if skip and skip(r, s):
                continue
            n = (s + 1) % count
            faces.append((r * count + s, r * count + n, (r + 1) * count + n, (r + 1) * count + s))
    if cap_start:
        faces.append(tuple(reversed(range(count))))
    if cap_end:
        faces.append(tuple(range((len(rings) - 1) * count, len(rings) * count)))
    obj = mesh_object(name, verts, faces, mat, smooth)
    fix_normals(obj)
    return obj


def ellipse(center, u, v, segments=24):
    center, u, v = Vector(center), Vector(u), Vector(v)
    return [center + u * math.cos(a) + v * math.sin(a)
            for a in (2 * math.pi * i / segments for i in range(segments))]


def ellipsoid(name, center, radii, mat, segments=24, rows=14, shape=None):
    center = Vector(center)
    verts, faces = [], []
    for r in range(rows + 1):
        phi = math.pi * r / rows
        for s in range(segments):
            theta = 2 * math.pi * s / segments
            p = Vector((math.sin(phi) * math.cos(theta), math.sin(phi) * math.sin(theta), math.cos(phi)))
            if shape:
                p = shape(p)
            verts.append(center + Vector((p.x * radii[0], p.y * radii[1], p.z * radii[2])))
    for r in range(rows):
        for s in range(segments):
            n = (s + 1) % segments
            faces.append((r * segments + s, (r + 1) * segments + s, (r + 1) * segments + n, r * segments + n))
    obj = mesh_object(name, verts, faces, mat)
    weld(obj)
    return obj


def box(name, center, size, mat, bevel=0.0):
    cx, cy, cz = center
    x, y, z = (s / 2 for s in size)
    verts = [(cx + a * x, cy + b * y, cz + c * z) for a in (-1, 1) for b in (-1, 1) for c in (-1, 1)]
    faces = [(0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3)]
    obj = mesh_object(name, verts, faces, mat, smooth=False)
    if bevel:
        modify(obj, "BEVEL", width=bevel, segments=2)
    return obj


def ribbon(name, points, sides, mat, thickness=0.006):
    """Flat strip along points. sides[i] is the half-width vector at points[i]."""
    verts, faces = [], []
    for p, s in zip(points, sides):
        verts += [Vector(p) - Vector(s), Vector(p) + Vector(s)]
    for i in range(len(points) - 1):
        faces.append((2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2))
    obj = mesh_object(name, verts, faces, mat)
    modify(obj, "SOLIDIFY", thickness=thickness, offset=0)
    return obj


def tube(name, points, radii, mat, segments=10, side=(1, 0, 0), round_end=True):
    """Sweep an ellipse along points. radii[i] is (across `side`, across the other axis)."""
    points = [Vector(p) for p in points]
    radii = [r if isinstance(r, tuple) else (r, r) for r in radii]
    last = len(points) - 1
    rings = []
    for i, p in enumerate(points):
        tangent = (points[min(i + 1, last)] - points[max(i - 1, 0)]).normalized()
        u = Vector(side) - tangent * tangent.dot(Vector(side))
        u.normalize()
        v = tangent.cross(u)
        rings.append(ellipse(p, u * radii[i][0], v * radii[i][1], segments))
        if i == last and round_end:
            for push, shrink in ((0.6, 0.78), (0.95, 0.35)):
                rings.append(ellipse(p + tangent * min(radii[i]) * push, u * radii[i][0] * shrink, v * radii[i][1] * shrink, segments))
    return loft(name, rings, mat)


def smooth_path(points, steps=6):
    """Catmull-Rom curve through points."""
    points = [Vector(p) for p in points]
    ends = [2 * points[0] - points[1], *points, 2 * points[-1] - points[-2]]
    out = []
    for i in range(1, len(ends) - 2):
        a, b, c, d = ends[i - 1:i + 3]
        for k in range(steps):
            t = k / steps
            out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out + [points[-1]]


def modify(obj, kind, **settings):
    mod = obj.modifiers.new(kind, kind)
    for key, value in settings.items():
        setattr(mod, key, value)
    select_only(obj)
    bpy.ops.object.modifier_apply(modifier=mod.name)


def weld(obj, distance=1e-5):
    edit(obj, lambda bm: (bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=distance), bmesh.ops.recalc_face_normals(bm, faces=bm.faces)))


def fix_normals(obj):
    edit(obj, lambda bm: bmesh.ops.recalc_face_normals(bm, faces=bm.faces))


def edit(obj, change):
    """Without operators, which get slower with every object in the scene."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    change(bm)
    bm.to_mesh(obj.data)
    bm.free()


def select_only(*objects):
    bpy.ops.object.select_all(action="DESELECT")
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]


def join(name, objects):
    select_only(*objects)
    bpy.ops.object.join()
    obj = bpy.context.view_layer.objects.active
    obj.name = obj.data.name = name
    return obj


def export_fbx(path, objects, animations=False, colors="SRGB"):
    select_only(*objects)
    bpy.ops.export_scene.fbx(
        filepath=path,
        use_selection=True,
        apply_scale_options="FBX_SCALE_ALL",
        axis_forward="-Z",
        axis_up="Y",
        add_leaf_bones=False,
        bake_anim=animations,
        bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=animations,
        mesh_smooth_type="FACE",
        colors_type=colors,
    )


def render(path, camera_at, look_at, size=(900, 900), lens=50, sun=3.0, sky=(0.55, 0.65, 0.75)):
    scene = bpy.context.scene
    for obj in [o for o in scene.objects if o.name.startswith("_preview")]:
        bpy.data.objects.remove(obj)
    cam = bpy.data.objects.new("_preview_cam", bpy.data.cameras.new("_preview_cam"))
    cam.data.lens = lens
    cam.data.clip_end = 2000
    cam.location = camera_at
    cam.rotation_euler = (Vector(look_at) - Vector(camera_at)).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(cam)
    for angle, energy in (((0.9, 0.2, 0.6), sun), ((1.1, 0, -2.2), sun * 0.35)):
        light = bpy.data.objects.new("_preview_sun", bpy.data.lights.new("_preview_sun", "SUN"))
        light.data.energy = energy
        light.data.angle = 0.1
        light.rotation_euler = angle
        scene.collection.objects.link(light)
    world = scene.world or bpy.data.worlds.new("World")
    scene.world = world
    world.use_nodes = True
    background = next((n for n in world.node_tree.nodes if n.type == "BACKGROUND"), None)
    if background:
        background.inputs[0].default_value = (*sky, 1)
        background.inputs[1].default_value = 0.6
    scene.camera = cam
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = size
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
