"""Clothes for the pilots. Every piece is cut as a plain sheet and hung on the body by Blender's cloth simulation,
so the folds are real ones.

A piece is a mesh object with a UV layer in metres and a colour attribute "Col":
red = open to the light (0 in deep folds, filled in later), green = distance from a worn edge (0 at the edge, 1 from 0.3 m on).
"""
import hashlib
import math
import os

import bpy
import numpy as np
from mathutils import Vector, noise
from mathutils.bvhtree import BVHTree

import common as c

FRONT = -math.pi / 2
UP = Vector((0, 0, 1))


def sheet(name, rows, uvs, mat, edge=None, closed=False):
    """rows[r][k] is a grid of points, uvs the same in metres. edge(r, k) gives the distance to a worn edge in metres."""
    nr, nk = len(rows), len(rows[0])
    verts = [p for row in rows for p in row]
    faces, loops = [], []
    for r in range(nr - 1):
        for k in range(nk if closed else nk - 1):
            n = (k + 1) % nk
            faces.append((r * nk + k, r * nk + n, (r + 1) * nk + n, (r + 1) * nk + k))
            step = uvs[r][1][0] - uvs[r][0][0]
            right = (uvs[r][n], uvs[r + 1][n]) if n else ((uvs[r][k][0] + step, uvs[r][k][1]), (uvs[r + 1][k][0] + step, uvs[r + 1][k][1]))
            loops += [uvs[r][k], right[0], right[1], uvs[r + 1][k]]
    obj = c.mesh_object(name, verts, faces, mat)
    layer = obj.data.uv_layers.new(name="UV")
    layer.data.foreach_set("uv", [x for uv in loops for x in uv])
    worn = [min(1, (edge(r, k) if edge else 9) / 0.3) for r in range(nr) for k in range(nk)]
    paint(obj, worn)
    return obj


def paint(obj, worn):
    colors = obj.data.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
    colors.data.foreach_set("color", [x for w in worn for x in (1, w, 0, 1)])


def solid(obj, thickness=0.006, sheet=False):
    """Lets cloth rest on obj. A sheet pushes from both of its sides, a closed body only outwards."""
    mod = obj.modifiers.new("Body", "COLLISION")
    obj.collision.thickness_outer = thickness
    obj.collision.cloth_friction = 12
    obj.collision.damping = 0.6
    obj.collision.use_culling = not sheet
    return mod


CACHE = None        # a folder: pieces that have not changed are not simulated again


def drape(obj, pins, frames=45, stiff=18, bend=0.6, grow=0.0, weight=0.25, key=None):
    """Hangs a piece. pins[i] is how firmly vertex i is held, 0 to 1. grow makes the cloth larger than its cut, for more folds."""
    points = np.empty(len(obj.data.vertices) * 3, np.float32)
    obj.data.vertices.foreach_get("co", points)
    below = b""
    for other in bpy.context.scene.objects:
        if any(m.type == "COLLISION" for m in other.modifiers):
            shape = np.empty(len(other.data.vertices) * 3, np.float32)
            other.data.vertices.foreach_get("co", shape)
            below += shape.round(3).tobytes()
    cut = hashlib.md5(points.round(4).tobytes() + below + repr((pins, frames, stiff, bend, grow, weight)).encode()).hexdigest()[:12]
    kept = os.path.join(CACHE, "%s-%s.npy" % (key, cut)) if CACHE and key else None
    if kept and os.path.exists(kept):
        obj.data.vertices.foreach_set("co", np.load(kept))
        obj.data.update()
        return obj
    group = obj.vertex_groups.new(name="pins")
    for i, w in enumerate(pins):
        if w > 0:
            group.add([i], w, "REPLACE")
    mod = obj.modifiers.new("Cloth", "CLOTH")
    s = mod.settings
    s.vertex_group_mass = "pins"
    s.quality = 8
    s.mass = weight
    s.air_damping = 2
    s.tension_stiffness = s.compression_stiffness = stiff
    s.shear_stiffness = stiff * 0.4
    s.bending_stiffness = bend
    s.tension_damping = s.compression_damping = 8
    s.shrink_min = -grow
    mod.collision_settings.distance_min = 0.004
    mod.collision_settings.collision_quality = 3
    mod.point_cache.frame_start, mod.point_cache.frame_end = 1, frames
    scene = bpy.context.scene
    scene.frame_start, scene.frame_end = 1, frames
    for f in range(1, frames + 1):
        scene.frame_set(f)
    shown = obj.evaluated_get(bpy.context.evaluated_depsgraph_get())
    shown.data.vertices.foreach_get("co", points)
    obj.modifiers.remove(mod)
    obj.vertex_groups.remove(group)
    obj.data.vertices.foreach_set("co", points)
    obj.data.update()
    scene.frame_set(1)
    if kept:
        np.save(kept, points)
    return obj


class Body:
    """What the tailor measures."""
    def __init__(self, data):
        self.points, self.joints, self.weights, self.marks = data["points"], data["joints"], data["weights"], data["marks"]
        self.faces = [f for f in data["faces"] if all("body" in self.marks[i] for i in f)]
        self.uvs = {f: uv for f, uv in zip(data["faces"], data["uvs"])}
        self.tree = BVHTree.FromPolygons(self.points, self.faces)
        trunk = [f for f in self.faces if all(sum(self.weights[i].get(b, 0) for b in ("upperarm_l", "upperarm_r", "forearm_l", "forearm_r", "hand_l", "hand_r")) < 0.3 for i in f)]
        self.trunk = BVHTree.FromPolygons(self.points, trunk)
        self.waist = self.joints["spine_01"][0].z + 0.035
        self.normals = [Vector() for _ in self.points]
        for f in self.faces:
            a, b, d = (self.points[i] for i in f[:3])
            n = (b - a).cross(d - a)
            for i in f:
                self.normals[i] += n
        self.normals = [n.normalized() if n.length else UP for n in self.normals]

    def girth(self, angle, z, offset=0.0):
        """The point of the trunk's surface at this height, seen from its middle."""
        d = Vector((math.cos(angle), math.sin(angle), 0))
        hit = self.trunk.ray_cast(Vector((0, 0.012, z)) + d * 0.6, -d)[0]
        r = (hit - Vector((0, 0.012, z))).length if hit else 0.12
        return Vector((0, 0.012, z)) + d * (r + offset)

    def shell(self, name, offset, mat, inside, worn=None, cuts=1):
        """A copy of the skin moved outwards by offset(point, i), for close-fitting pieces."""
        faces = [f for f in self.faces if inside(sum((self.points[i] for i in f), Vector()) / len(f), f)]
        used = sorted({i for f in faces for i in f})
        index = {i: k for k, i in enumerate(used)}
        verts = [self.points[i] + self.normals[i] * offset(self.points[i], i) for i in used]
        obj = c.mesh_object(name, verts, [tuple(index[i] for i in f) for f in faces], mat)
        layer = obj.data.uv_layers.new(name="UV")
        layer.data.foreach_set("uv", [x for f in faces for uv in self.uvs[f] for x in (uv[0] * 1.9, uv[1] * 1.9)])
        obj["source"] = used
        if cuts:
            c.modify(obj, "SUBSURF", levels=cuts, render_levels=cuts)
        paint(obj, [1.0 if worn is None else worn(v.co) for v in obj.data.vertices])
        return obj


def skirt(body, name, mat, top, bottom, flare, start, sweep, offset=0.02, columns=150, rows=44, pleat=0.010, frames=50, bend=0.5, seed=0.0, uneven=0.03, over=None, key=None):
    """A sheet wrapped round the waist. start is the angle of its free edge and sweep how far it goes round; more than a full turn overlaps."""
    grid, uvs = [], []
    lengths = [top - (top - bottom - uneven * noise.noise(Vector((k * 0.05, seed, 3)))) for k in range(columns)]
    for r in range(rows):
        t = r / (rows - 1)
        row, line = [], []
        for k in range(columns):
            q = k / (columns - 1)
            a = start + sweep * q
            z = top + (lengths[k] - top) * t
            waist = body.girth(a, top, offset + 0.012 * q * abs(sweep) / (2 * math.pi))
            middle = Vector((0, 0.012, 0))
            d = Vector((math.cos(a), math.sin(a), 0))
            r0 = (Vector((waist.x, waist.y, 0)) - middle).length
            hips = body.girth(a, max(z, body.joints["thigh_l"][0].z), offset + 0.01)
            r1 = max((Vector((hips.x, hips.y, 0)) - middle).length, r0) if t > 0.05 else r0
            fold = pleat * math.sin(k * 0.9 + 2.5 * noise.noise(Vector((k * 0.11, seed, 0)))) * min(1, t * 4 + 0.35)
            radius = r1 + (flare - 0.16) * t ** 1.15 + fold
            if over:        # start clear of the layer below, wherever that has come to hang
                hit = over.ray_cast(middle + UP * z + d * 0.9, -d)[0]
                if hit:
                    radius = max(radius, (hit - middle - UP * z).length + 0.012)
            row.append(middle + d * radius + UP * z)
            line.append((abs(sweep) * q * (0.20 + (flare - 0.14) * t), (top - z)))
        grid.append(row)
        uvs.append(line)
    long = top - bottom
    obj = sheet(name, grid, uvs, mat, lambda r, k: min((1 - r / (rows - 1)) * long, 0.12 + min(k, columns - 1 - k) * 0.03))
    return drape(obj, [1.0 if r == 0 else 0.7 if r == 1 else 0.0 for r in range(rows) for _ in range(columns)], frames, bend=bend, key=key)


def sleeve(body, side, name, mat, reach, wide, drop, frames=40, segments=52, rows=34, start=-0.055, bend=0.5, key=None):
    """A wide sleeve, hanging from the arm. wide and drop size its mouth: half its width, and how far it hangs below the wrist."""
    shoulder, elbow = body.joints["upperarm_" + side][0], body.joints["lowerarm_" + side][0]
    wrist = body.joints["hand_" + side][0]
    along = (wrist - shoulder).normalized()
    length = (wrist - shoulder).length
    down = (-UP + along * along.dot(UP)).normalized()
    across = along.cross(down).normalized()
    grid, uvs = [], []
    for r in range(rows):
        t = r / (rows - 1)
        a = start + (length * reach - start) * t
        open_ = max(0, t - 0.05) ** 1.35
        arm = 0.072 - 0.026 * min(1, max(0, a) / length)
        w = arm + (wide - arm) * open_
        h_up = arm * 0.95
        h_down = arm + 0.006 + drop * open_
        row, line = [], []
        for k in range(segments):
            q = 2 * math.pi * k / segments
            s, cs = math.sin(q), math.cos(q)
            pull = 0.006 * math.sin(k * 1.7 + a * 40)
            p = shoulder + along * a + across * cs * (w + pull) + down * (s * (h_down if s > 0 else h_up) + 0.004)
            row.append(p)
            line.append((q / (2 * math.pi) * (0.45 + 0.6 * open_), a))
        grid.append(row)
        uvs.append(line)
    obj = sheet(name, grid, uvs, mat, lambda r, k: (1 - r / (rows - 1)) * length * reach, True)
    pins = [1.0 if r == 0 else 0.8 if r == 1 else 0.3 if r == 2 else 0.0 for r in range(rows) for _ in range(segments)]
    return drape(obj, pins, frames, bend=bend, weight=0.2, key=key)


def band(name, points, normals, half, mat, thickness=0.006, worn=False, stretch=1.0):
    """A strip of cloth laid along points: collars, belts, wraps. Its UV runs along it in metres and across it from 0 to 1."""
    rows, uvs, walked = [], [], 0
    last = len(points) - 1
    for i, p in enumerate(points):
        ahead = (points[min(i + 1, last)] - points[max(i - 1, 0)]).normalized()
        side = ahead.cross(normals[i]).normalized() * (half(i / last) if callable(half) else half)
        if i:
            walked += (p - points[i - 1]).length
        rows.append([p - side + normals[i] * 0.0, p - side * 0.5 + normals[i] * thickness * 0.8, p + normals[i] * thickness, p + side * 0.5 + normals[i] * thickness * 0.8, p + side])
        uvs.append([(walked * stretch, x) for x in (0, 0.25, 0.5, 0.75, 1)])
    obj = sheet(name, rows, uvs, mat, (lambda r, k: (last - r) * 0.02) if worn else None)
    return obj


def ribbon(body, name, start, direction, length, half, mat, sway, pins=2, columns=5, frames=45, taper=0.0, key=None):
    """A loose strip, hung from one end."""
    rows, uvs = [], []
    count = max(8, int(length / 0.028))
    side = direction.cross(sway).normalized()
    for r in range(count):
        t = r / (count - 1)
        p = start + direction * length * t + sway * (0.05 * math.sin(t * 5) * t)
        w = half * (1 - taper * t)
        rows.append([p + side * w * (2 * k / (columns - 1) - 1) for k in range(columns)])
        uvs.append([(half * 2 * k / (columns - 1), length * t) for k in range(columns)])
    obj = sheet(name, rows, uvs, mat, lambda r, k: (count - 1 - r) * 0.028)
    return drape(obj, [1.0 if r < pins else 0.0 for r in range(count) for _ in range(columns)], frames, bend=0.3, weight=0.2, key=key)
