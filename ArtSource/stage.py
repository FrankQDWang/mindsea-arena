"""Builds the duelling stage (演法台), a ruined terrace on a mountain top, and the peaks around it.

Run: Blender --background --factory-startup --python ArtSource/stage.py -- <models_dir> [preview_dir]
The stage top is at z = 0. The game lays photographed surfaces on it by material name, without UVs; only the
cut-out leaves and grass have UVs. Vertex colour "Col": red is a random number per stone, blue is how far a leaf bends in the wind.
"""
import math
import os
import random
import sys

import bpy
from mathutils import Matrix, Vector, noise

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c

args = sys.argv[sys.argv.index("--") + 1:]
MODELS = os.path.abspath(args[0])
PREVIEW = os.path.abspath(args[1]) if len(args) > 1 else None
c.reset_scene()
random.seed(7)

STONE = c.material("Stone", (0.42, 0.42, 0.42), 0.92)
STONE_DARK = c.material("StoneDark", (0.22, 0.23, 0.24), 0.95)
STONE_WARM = c.material("StoneWarm", (0.47, 0.44, 0.39), 0.92)
ROCK = c.material("Rock", (0.23, 0.24, 0.25), 0.97)
EARTH = c.material("Earth", (0.20, 0.17, 0.12), 1.0)
BARK = c.material("Bark", (0.16, 0.12, 0.09), 0.95)
BRONZE = c.material("OldBronze", (0.25, 0.21, 0.15), 0.6, 0.6)
IRON = c.material("OldIron", (0.16, 0.15, 0.15), 0.6, 0.6)
LANTERN = c.material("Lantern", (1.0, 0.62, 0.28), 0.6, 0, 2.5)
NEEDLES = c.material("Needles", (0.16, 0.20, 0.13), 1.0)
GRASS = c.material("Grass", (0.42, 0.37, 0.24), 1.0)

RADIUS = 18.0
UP = Vector((0, 0, 1))
parts = []


def mark(obj, shade=None):
    """Gives one stone its own random number."""
    shade = random.random() if shade is None else shade
    colors = obj.data.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
    colors.data.foreach_set("color", [x for _ in range(len(colors.data)) for x in (shade, 1, 0, 1)])
    return obj


def add(obj, shade=None):
    parts.append(mark(obj, shade))
    return obj


def rough(p, scale, amount, seed=0.0, octaves=4):
    return noise.fractal(Vector(p) / scale + Vector((seed, seed * 0.7, -seed)), 0.6, 2.1, octaves) * amount


def polar(r, a):
    return Vector((r * math.cos(a), r * math.sin(a)))


# Floor -------------------------------------------------------------------
def slab(outline, top, mat, wear=0.018, tilt=0.004, height=0.35):
    """A paving stone: the rim is chipped and rounded off, the top is nearly flat. outline is counter-clockwise."""
    seed = random.uniform(0, 90)
    middle = sum(outline, Vector((0, 0))) / len(outline)
    lean = Vector((random.uniform(-1, 1), random.uniform(-1, 1))) * tilt
    rim = []
    for a, b in zip(outline, outline[1:] + outline[:1]):
        steps = max(1, round((b - a).length / 0.16))
        rim += [a + (b - a) * k / steps for k in range(steps)]
    low, edge, inner = [], [], []
    for p in rim:
        into = (middle - p).normalized()
        chip = wear * (0.5 + 2.6 * max(0, noise.noise(Vector((p.x * 2.3, p.y * 2.3, seed))) + 0.12) ** 1.3 * 2)
        z = top + (p - middle).dot(lean)
        low.append(Vector((p.x, p.y, -height)))
        q = p + into * chip * 0.35
        edge.append(Vector((q.x, q.y, z - chip * 0.9)))
        q = p + into * chip * 1.5
        inner.append(Vector((q.x, q.y, z)))
    return add(c.loft("slab", [low, edge, inner], mat, False, True))


def paving(inner, outer, count, mats, uneven=0.016, gap=0.026):
    shift = random.random()
    for i in range(count):
        a0, a1 = 2 * math.pi * (i + shift) / count, 2 * math.pi * (i + 1 + shift) / count
        g0, g1 = gap / inner / 2, gap / outer / 2
        r0, r1 = inner + gap / 2, outer - gap / 2
        at = lambda r, t: polar(r, a0 + (a1 - a0) * t + (g0 if r < (r0 + r1) / 2 else g1) * (1 - 2 * t))
        ts = [k / 4 for k in range(5)]
        mat = random.choice(mats)
        top = -random.random() * uneven
        luck = random.random()
        if luck < 0.05 and inner > 5.5:           # broken up: a few shards sunk in earth
            for k in range(4):
                t0, t1 = k / 4 + 0.02, (k + 1) / 4 - 0.02
                cut = random.uniform(0.35, 0.65)
                for lo, hi in ((0, cut - 0.02), (cut + 0.02, 1)):
                    q0, q1 = r0 + (r1 - r0) * lo, r0 + (r1 - r0) * hi
                    slab([at(q0, t0), at(q1, t0 + random.uniform(-0.03, 0.03)), at(q1, t1), at(q0, t1 + random.uniform(-0.04, 0.02))], -random.uniform(0.01, 0.055), mat, 0.03, 0.03)
        elif luck < 0.30:                          # cracked across
            t0, t1 = random.uniform(0.25, 0.75), random.uniform(0.25, 0.75)
            crack = [at(r0 + (r1 - r0) * k, t0 + (t1 - t0) * k + (random.uniform(-0.06, 0.06) if 0 < k < 1 else 0)) for k in (0, 0.2, 0.4, 0.6, 0.8, 1)]
            left = [at(r0, t) for t in ts if t < t0 - 0.02], [at(r1, t) for t in ts if t < t1 - 0.02]
            right = [at(r0, t) for t in ts if t > t0 + 0.02], [at(r1, t) for t in ts if t > t1 + 0.02]
            slab((left[0] + crack + left[1][::-1])[::-1], top, mat, 0.010)
            slab((crack[::-1] + right[0] + right[1][::-1])[::-1], top - random.uniform(0.004, 0.022), mat, 0.010)
        else:
            slab(([at(r0, t) for t in ts] + [at(r1, t) for t in ts][::-1])[::-1], top, mat)


def meander(radius, count, size, mat):
    """A ring of the thunder pattern (回纹), cut in low relief, worn away in places."""
    path = [(-0.5, -0.5), (-0.5, 0.5), (0.34, 0.5), (0.34, -0.22), (-0.14, -0.22), (-0.14, 0.14), (0.06, 0.14)]
    for i in range(count):
        a = 2 * math.pi * i / count
        if noise.noise(Vector((math.cos(a) * 2.1, math.sin(a) * 2.1, radius))) > 0.22:
            continue
        out, side = polar(1, a), polar(1, a + math.pi / 2)
        points = [out * (radius + y * size) + side * x * size for x, y in path]
        for p, q in zip(points, points[1:]):
            along = (q - p).normalized() * size * 0.055
            wide = Vector((-along.y, along.x))
            corners = [p - along - wide, q + along - wide, q + along + wide, p - along + wide]
            shrink = lambda v: v + ((p + q) / 2 - v) * 0.06
            add(c.loft("meander", [[Vector((v.x, v.y, z)) for v in ring] for ring, z in ((corners, -0.12), (corners, -0.018), ([shrink(v) for v in corners], -0.006))], mat, False, True, smooth=False), 0.4)


def floor():
    add(c.loft("bed", [c.ellipse((0, 0, z), (r, 0, 0), (0, r, 0), 96) for z, r in ((-1.3, RADIUS + 0.15), (-0.40, RADIUS + 0.15), (-0.052, RADIUS - 0.2))], EARTH))
    light, mixed, dark = (STONE, STONE, STONE_WARM), (STONE, STONE_WARM, STONE_DARK), (STONE_DARK, STONE_DARK, STONE)
    for inner, outer, count, mats in ((2.6, 5.15, 12, light), (6.0, 7.5, 24, mixed), (7.5, 9.0, 28, light), (9.0, 10.6, 32, light), (10.6, 12.2, 40, mixed), (12.2, 13.8, 44, light), (13.8, 15.2, 52, light), (16.1, 18.0, 44, dark)):
        paving(inner, outer, count, mats)
    for inner, outer, count, size in ((5.15, 6.0, 44, 0.50), (15.2, 16.1, 120, 0.54)):
        paving(inner, outer, count // 3, (STONE_DARK,), 0.004, 0.018)
        for k in range(1):
            meander((inner + outer) / 2, count * 5 // 3 if count < 60 else 168, size, STONE_WARM)
    # Yin-yang centre: two comma shapes, one of them lower
    for flip, mat, z in ((1, STONE, 0.0), (-1, STONE_DARK, -0.012)):
        outline = [polar(2.35, math.pi * i / 24 - math.pi / 2) for i in range(25)]
        outline += [Vector((0, 1.175)) + polar(1.175, math.pi / 2 + math.pi * i / 14) for i in range(1, 15)]
        outline += [Vector((0, -1.175)) + polar(1.175, math.pi / 2 - math.pi * i / 14) for i in range(1, 14)]
        points = [Vector((flip * p.x, flip * p.y)) for p in outline]
        ring = lambda q, h: [Vector((p.x * q, p.y * q, h)) for p in points]
        obj = c.mesh_object("taiji", ring(1, -0.3) + ring(1, z - 0.02) + ring(0.992, z), [], mat)
        n = len(points)
        faces = [tuple(range(2 * n, 3 * n))] + [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for k in range(2) for i in range(n)]
        verts = [tuple(v.co) for v in obj.data.vertices]
        obj.data.clear_geometry()
        obj.data.from_pydata(verts, [], faces)
        c.fix_normals(obj)
        add(obj)
        add(c.loft("eye", [c.ellipse((0, flip * 1.175, h), (r, 0, 0), (0, r, 0), 32) for h, r in ((-0.1, 0.34), (0.006, 0.34), (0.014, 0.325))], STONE_DARK if mat is STONE else STONE))
    # The eight trigrams (先天八卦) in dull bronze, let into the floor; 1 is an unbroken line, bottom line first
    for lines, degrees in (("111", 90), ("110", 135), ("101", 180), ("100", 225), ("000", 270), ("001", 315), ("010", 0), ("011", 45)):
        a = math.radians(degrees)
        out, side = polar(1, a), polar(1, a + math.pi / 2)
        for k, line in enumerate(lines):
            for x0, x1 in (((-0.62, 0.62),) if line == "1" else ((-0.62, -0.10), (0.10, 0.62))):
                r = 7.86 + 0.32 * k
                corners = [out * (r + dr) + side * x for dr, x in ((-0.055, x0), (-0.055, x1), (0.055, x1), (0.055, x0))]
                add(c.loft("trigram", [[Vector((p.x, p.y, z)) for p in corners] for z in (-0.06, 0.006)], BRONZE, False, True, smooth=False))
    for r in (2.48, 9.0, 12.2):
        add(c.loft("bronze_ring", [c.ellipse((0, 0, z), (q, 0, 0), (0, q, 0), 128) for q, z in ((r - 0.030, -0.05), (r - 0.024, 0.003), (r + 0.024, 0.003), (r + 0.030, -0.05))], BRONZE, False, False, smooth=False))


# Pillars -----------------------------------------------------------------
def turned(x, y, profile, mat, seed, segments=28, wear=0.02, flutes=0):
    """A turned stone with a worn surface. profile is (z, radius) from the bottom up."""
    rings = []
    for z, r in profile:
        ring = []
        for i in range(segments):
            a = 2 * math.pi * i / segments
            p = Vector((math.cos(a), math.sin(a), 0))
            bite = min(0.0, rough((p.x * r, p.y * r, z), 0.35, 1, seed) + 0.10) * wear * 6
            groove = -0.028 * max(0, math.cos(a * flutes)) ** 3 if flutes else 0
            q = r + groove + bite + rough((p.x * r, p.y * r, z), 0.12, wear * 0.35, seed)
            ring.append(Vector((x + q * p.x, y + q * p.y, z + bite * 0.25)))
        rings.append(ring)
    return rings


def pillar(x, y, top, broken, seed):
    """Collision treats it as a cylinder of radius 0.6: keep the shaft inside that."""
    square = lambda r, z: [Vector((x + r * px, y + r * py, z)) for px, py in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    add(c.loft("plinth", [square(0.84, -0.3), square(0.84, 0.10), square(0.80, 0.14)], STONE_DARK, smooth=False))
    add(c.loft("base", turned(x, y, ((0.13, 0.76), (0.20, 0.80), (0.30, 0.80), (0.38, 0.74), (0.44, 0.63), (0.50, 0.62), (0.54, 0.56)), STONE_WARM, seed), STONE_WARM))
    for i in range(12):  # lotus petals round the base
        a = 2 * math.pi * i / 12
        add(c.ellipsoid("petal", (x + 0.72 * math.cos(a), y + 0.72 * math.sin(a), 0.27), (0.12, 0.12, 0.14), STONE_WARM, 9, 6), 0.3)
    shaft_top = top - (0.0 if broken else 0.62)
    z, k = 0.54, 0
    while z < shaft_top - 0.05:       # the shaft is made of drums, each a little out of line
        high = min(shaft_top, z + random.uniform(0.95, 1.35))
        if shaft_top - high < 0.4:
            high = shaft_top
        r0, r1 = 0.555 - 0.011 * z, 0.555 - 0.011 * high
        off = polar(random.uniform(0, 0.012), random.uniform(0, 6.28))
        last = broken and high == shaft_top
        steps = 9
        rows = [(z, r0 - 0.030), (z + 0.022, r0)] + [(z + (high - z) * j / steps, r0 + (r1 - r0) * j / steps) for j in range(1, steps)] + [(high - 0.022, r1), (high, r1 - 0.030)]
        rings = turned(x + off.x, y + off.y, rows, STONE, seed + k * 3.1, 48, 0.022, 16)
        if last:
            for row, ring in enumerate(rings[4:], 4):
                for v in ring:
                    tilt = 0.55 * noise.noise(Vector((v.x * 1.3, v.y * 1.3, seed * 5.1))) - 0.18
                    v.z = min(v.z, high + tilt + rough(v, 0.18, 0.10, seed) - 0.02)
            centre = Vector((x, y, high - 0.42))
            rings.append([centre + (v - centre) * 0.45 for v in rings[-1]])
        add(c.loft("drum", rings, STONE))
        z, k = high, k + 1
    # A dragon's body winds up the shaft (盘龙), flat enough to stay inside the collision radius
    turns = 0.8 if broken else 2.3
    path, radii, steps = [], [], int(40 * turns)
    end = 1.7 if broken else top - 1.0
    for i in range(steps + 1):
        t = i / steps
        h = 0.85 + (end - 0.85) * t
        a = 2 * math.pi * turns * t + seed
        q = 0.548 - 0.011 * h
        swell = 0.25 + 0.75 * math.sin(math.pi * min(1, 0.12 + 0.88 * t)) ** 0.6
        path.append(Vector((x + q * math.cos(a), y + q * math.sin(a), h + 0.06 * math.sin(a * 3))))
        radii.append((0.115 * swell, 0.055 * swell + 0.008))
    add(c.tube("dragon", path, radii, STONE_WARM, 8, (0, 0, 1)), 0.2)
    for i in range(3, steps - 1, 2):  # its back fins
        p, out = path[i], Vector((path[i].x - x, path[i].y - y, 0)).normalized()
        along = (path[i + 1] - path[i - 1]).normalized()
        s = radii[i][1]
        tip = p + out * (s * 0.7) + UP * radii[i][0] * 1.35 - along * 0.05
        foot = p + UP * radii[i][0] * 0.8
        add(c.mesh_object("fin", [foot - along * 0.055 + out * s * 0.3, foot + along * 0.055 + out * s * 0.3, foot + out * s, tip], [(0, 1, 3), (1, 2, 3), (2, 0, 3)], STONE_WARM, False), 0.2)
    if not broken:
        add(c.loft("capital", turned(x, y, ((top - 0.66, 0.47), (top - 0.60, 0.56), (top - 0.54, 0.56), (top - 0.49, 0.48), (top - 0.40, 0.55), (top - 0.30, 0.70), (top - 0.24, 0.72)), STONE_WARM, seed), STONE_WARM))
        add(c.loft("cap", [square(r, z) for z, r in ((top - 0.25, 0.70), (top - 0.17, 0.78), (top - 0.04, 0.78), (top, 0.73))], STONE_DARK, smooth=False))


# The mountain top round the floor -----------------------------------------
def rock(name, center, radii, mat, seed, jag=0.34, detail=(40, 26), flat_top=None):
    obj = c.ellipsoid(name, (0, 0, 0), (1, 1, 1), mat, *detail)
    for v in obj.data.vertices:
        n = v.co.normalized()
        ridge = 1 - abs(noise.noise(n * 1.7 + Vector((seed, 0, 0)))) * 2
        q = 1 + jag * (0.7 * ridge - 0.35 + rough(n, 0.55, 0.8, seed) + rough(n, 0.16, 0.22, seed))
        p = Vector((n.x * radii[0], n.y * radii[1], n.z * radii[2])) * q
        if flat_top is not None and p.z > flat_top:
            p.z = flat_top + (p.z - flat_top) * 0.06
        v.co = p + Vector(center)
    return obj


def ground_height(x, y):
    r = math.hypot(x, y)
    fall = max(0, r - 21.5)
    return -0.62 - 0.10 * (r - 18) + rough((x, y, 0), 5, 0.55, 3) - 0.16 * fall ** 1.7


def hill():
    """Rough ground round the terrace, falling off into the mist."""
    rings, segments = [], 168
    radii = [17.9 + 0.30 * k for k in range(14)] + [22.1 + 0.55 * k for k in range(12)]
    for r in radii:
        ring = []
        for s in range(segments):
            a = 2 * math.pi * s / segments
            edge = r + (r - 17.9) * 0.22 * noise.noise(Vector((math.cos(a) * 2, math.sin(a) * 2, 4)))
            p = polar(edge, a)
            ring.append(Vector((p.x, p.y, ground_height(p.x, p.y))))
        rings.append(ring)
    add(c.loft("hill", rings, EARTH, False, False))
    core = rock("mountain", (0, 0, -34), (31, 30, 34), ROCK, 3, 0.36, (150, 90), 30.6)
    add(core)
    rng = random.Random(4)
    for i in range(46):  # boulders on the slope
        a = rng.uniform(0, 2 * math.pi)
        r = rng.uniform(19.4, 25.5)
        q = rng.uniform(0.35, 1.0) * (1.9 if r > 22.5 else 1)
        p = polar(r, a)
        add(rock("boulder", (p.x, p.y, ground_height(p.x, p.y) + q * 0.1), (q * rng.uniform(0.9, 1.5), q * rng.uniform(0.8, 1.2), q * rng.uniform(0.5, 0.8)), ROCK, i * 1.7, 0.42, (26, 18)))


# Leaves and grass: cut-out cards ------------------------------------------
class Cards:
    def __init__(self, name, mat):
        self.name, self.mat, self.verts, self.faces, self.uvs, self.sway = name, mat, [], [], [], []

    def card(self, foot, side, up, sway=(0, 1), bend=None):
        """side is half the width, up the full height."""
        n = len(self.verts)
        mid = foot + up * 0.55 + (bend or Vector())
        top = foot + up
        self.verts += [foot - side, foot + side, mid + side, mid - side, top + side, top - side]
        self.faces += [(n, n + 1, n + 2, n + 3), (n + 3, n + 2, n + 4, n + 5)]
        self.uvs += [(0, 0), (1, 0), (1, 0.55), (0, 0.55), (1, 1), (0, 1)]
        half = (sway[0] + sway[1]) / 2
        self.sway += [sway[0], sway[0], half, half, sway[1], sway[1]]

    def finish(self):
        obj = c.mesh_object(self.name, self.verts, self.faces, self.mat)
        uv = obj.data.uv_layers.new(name="UV")
        colors = obj.data.color_attributes.new("Col", "FLOAT_COLOR", "CORNER")
        for loop in obj.data.loops:
            uv.data[loop.index].uv = self.uvs[loop.vertex_index]
            colors.data[loop.index].color = (0.5, 1, self.sway[loop.vertex_index], 1)
        return obj


needles, grass = Cards("needles", NEEDLES), Cards("grass", GRASS)


def pine(base, height, seed, heading):
    """A wind-bent mountain pine: twisted trunk, long level boughs, flat clouds of needles."""
    rng = random.Random(seed)
    base = Vector(base)
    lean = Vector((math.cos(heading), math.sin(heading), 0))
    across = Vector((-lean.y, lean.x, 0))
    spine = lambda t: base + UP * height * t + lean * height * (0.30 * t * t + 0.05 * math.sin(7 * t + seed)) + across * height * (0.09 * math.sin(4.4 * t + seed) - 0.09 * math.sin(seed))
    steps = [i / 14 for i in range(15)]
    add(c.tube("trunk", [spine(t) for t in steps], [0.050 * height * ((1.12 - t) ** 0.8 + 0.9 * math.exp(-t * 16)) * (1 + 0.12 * math.sin(i * 2.3)) for i, t in enumerate(steps)], BARK, 12, (0, 1, 0)))
    for k in range(5):  # roots
        a = heading + 2 * math.pi * k / 5 + rng.uniform(-0.3, 0.3)
        d = Vector((math.cos(a), math.sin(a), 0))
        add(c.tube("root", [base + UP * 0.05 * height, base + d * 0.09 * height + UP * 0.012 * height, base + d * 0.20 * height - UP * 0.05 * height], [0.030 * height, 0.020 * height, 0.008 * height], BARK, 7, (0, 0, 1)))

    def cloud(at, size, heading_):
        for j in range(int(15 * size / (0.2 * height)) + 6):
            a = rng.uniform(0, 2 * math.pi)
            q = size * math.sqrt(rng.random())
            out = Vector((math.cos(a), math.sin(a), 0))
            foot = at + out * q * 0.75 + UP * rng.uniform(-0.25, 0.35) * size * 0.28
            up = (out * rng.uniform(0.7, 1.0) + UP * rng.uniform(-0.05, 0.42)).normalized() * size * rng.uniform(0.55, 0.85)
            roll = rng.uniform(-0.7, 0.7)
            side = (up.cross(UP).normalized() * math.cos(roll) + up.normalized().cross(up.cross(UP).normalized()) * math.sin(roll)) * up.length * 0.52
            needles.card(foot, side, up, (0.15, 0.5), UP * 0.04 * size)

    cloud(spine(1.0), 0.17 * height, heading)
    for k, t in enumerate((0.40, 0.52, 0.63, 0.74, 0.84, 0.92)):
        a = heading + 2.4 * k + rng.uniform(-0.4, 0.4) + (0.5 if k % 2 else -0.2)
        reach = height * (0.46 - 0.30 * (t - 0.4)) * rng.uniform(0.75, 1.1)
        out = Vector((math.cos(a), math.sin(a), 0))
        start = spine(t)
        path = c.smooth_path([start, start + out * reach * 0.35 + UP * 0.02 * height, start + out * reach * 0.7 - UP * 0.02 * height + across * rng.uniform(-0.05, 0.05) * height, start + out * reach + UP * 0.03 * height], 4)
        add(c.tube("bough", path, [0.020 * height * (1.15 - i / len(path)) for i in range(len(path))], BARK, 7, (0, 0, 1)))
        for q, size in ((0.55, 0.11), (0.98, 0.145)):
            cloud(path[int(q * (len(path) - 1))] + UP * 0.02 * height, size * height * rng.uniform(0.85, 1.15), a)


def tuft(p, high, count, rng, wide=0.55):
    for _ in range(count):
        a = rng.uniform(0, math.pi)
        side = Vector((math.cos(a), math.sin(a), 0)) * high * wide
        lean = Vector((rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), 0)) * high
        grass.card(p, side, UP * high * rng.uniform(0.8, 1.15) + lean)


def meadow():
    rng = random.Random(31)
    for _ in range(900):
        a, r = rng.uniform(0, 2 * math.pi), 18.35 + 6.2 * rng.random() ** 1.3
        p = polar(r, a)
        if noise.noise(Vector((p.x * 0.3, p.y * 0.3, 8))) < -0.12:
            continue
        tuft(Vector((p.x, p.y, ground_height(p.x, p.y) - 0.04)), rng.uniform(0.35, 0.85), 2, rng)
    for _ in range(230):  # in the cracks of the floor, low enough not to hide anything
        r = rng.choice((5.15, 6.0, 7.5, 9.0, 10.6, 12.2, 13.8, 15.2, 16.1, 17.95)) + rng.uniform(-0.03, 0.03)
        a = rng.uniform(0, 2 * math.pi)
        p = polar(r, a)
        if noise.noise(Vector((p.x * 0.25, p.y * 0.25, 2))) < 0.05:
            continue
        tuft(Vector((p.x, p.y, -0.05)), rng.uniform(0.09, 0.24), 2, rng, 0.7)


# Things left behind --------------------------------------------------------
def stone_lantern(x, y, z, turn):
    ring = lambda r, h, n=6: [Vector((x, y, z + h)) + Vector((r * math.cos(a), r * math.sin(a), 0)) for a in (turn + 2 * math.pi * i / n for i in range(n))]
    add(c.loft("lantern", [ring(r, h) for r, h in ((0.36, -0.2), (0.36, 0.16), (0.17, 0.24), (0.14, 0.80), (0.30, 0.92), (0.31, 1.00))], STONE_WARM, smooth=False))
    add(c.loft("lantern_light", [ring(0.15, 1.00), ring(0.15, 1.30)], LANTERN, smooth=False))
    for p in ring(0.21, 1.15):
        add(c.box("lantern_post", p, (0.055, 0.055, 0.32), STONE_WARM))
    add(c.loft("lantern_roof", [ring(r, h) for r, h in ((0.24, 1.28), (0.50, 1.31), (0.46, 1.37), (0.20, 1.54), (0.07, 1.62), (0.09, 1.70), (0.01, 1.82))], STONE_WARM, smooth=False))


def great_sword(at, length, lean, turn, mat=IRON, broken=False):
    """A sword as tall as a tower, driven into the rock long ago. Its point is below at."""
    frame = Matrix.Translation(Vector(at)) @ Matrix.Rotation(turn, 4, "Z") @ Matrix.Rotation(lean, 4, "X")
    unit = length / 10
    place = lambda pts: [frame @ (Vector(p) * unit) for p in pts]
    blade = lambda z, w, t: place([(-w, 0, z), (-w * 0.62, -t, z), (w * 0.62, -t, z), (w, 0, z), (w * 0.62, t, z), (-w * 0.62, t, z)])
    rows = []
    for k in range(25):
        z = -3 + (6.2 if broken else 10) * k / 24
        nick = max(0, noise.noise(Vector((z * 1.9, turn, 2))) - 0.25) * 0.22
        rows.append(blade(z, 0.50 + 0.012 * (7 - z) * -1 + 0.03 - nick, 0.10))
    if broken:
        for v, up in zip(rows[-1], (0.9, 0.5, -0.2, -0.7, -0.3, 0.4)):
            v += frame.to_3x3() @ Vector((0, 0, up * unit))
    add(c.loft("great_blade", rows, mat, smooth=False))
    if broken:      # only a stump of the blade is left
        return
    guard = [(-1.45, 7.35, 0.10), (-1.25, 7.10, 0.18), (-0.5, 7.0, 0.24), (0.5, 7.0, 0.24), (1.25, 7.10, 0.18), (1.45, 7.35, 0.10)]
    add(c.loft("great_guard", [place([(x, -d, z - 0.16), (x, d, z - 0.16), (x, d, z + 0.16), (x, -d, z + 0.16)]) for x, z, d in guard], mat, smooth=False))
    add(c.loft("great_grip", [place([(r * math.cos(a), r * math.sin(a), z) for a in (2 * math.pi * i / 10 for i in range(10))]) for z, r in [(7.1 + 0.2 * k, 0.17 + 0.025 * (k % 2)) for k in range(11)]], mat))
    add(c.loft("great_pommel", [place([(r * math.cos(a), r * 0.7 * math.sin(a), z) for a in (2 * math.pi * i / 12 for i in range(12))]) for z, r in ((9.05, 0.16), (9.2, 0.34), (9.45, 0.40), (9.7, 0.30), (9.85, 0.06))], mat))


def sword_graves():
    """Great swords on stacks of rock in the mist: what is left of an older war."""
    for i, (degrees, r, z, length, lean, stack) in enumerate((
            (58, 33, -7.0, 21, 0.16, 7.5), (74, 47, -13, 30, -0.10, 11), (118, 39, -9.5, 24, 0.24, 9), (146, 58, -15, 34, -0.16, 13), (196, 35, -8.5, 19, -0.20, 7),
            (228, 52, -14, 31, 0.12, 12), (263, 36, -9.0, 23, 0.20, 8.5), (292, 60, -17, 38, -0.13, 14), (322, 37, -8, 20, 0.22, 7.5), (16, 54, -14, 33, 0.14, 12))):
        a = math.radians(degrees)
        p = polar(r, a)
        peak(p.x, p.y, stack * 0.8, z + 1.5, 40 + i)
        great_sword((p.x, p.y, z), length, lean, a + 1.2 + i, broken=i in (3, 6))


def roof(center, wide, deep, high, along):
    """A tiled hip roof with corners that sweep up."""
    across = Vector((-along.y, along.x, 0))
    rows, columns = 7, 44
    verts, faces = [], []
    for side in (-1, 1):
        base = len(verts)
        for r in range(rows + 1):
            t = r / rows
            for s in range(columns + 1):
                u = 2 * s / columns - 1
                x = u * wide * (0.80 + 0.20 * t)
                sweep = 0.42 * abs(u) ** 5 * t
                tile = 0.035 * (1 if s % 2 else -1)
                z = high * (1 - t) ** 1.7 + sweep + tile
                p = Vector(center) + along * x + across * side * deep * t + UP * z
                verts += [p]
        for r in range(rows):
            for s in range(columns):
                q = base + r * (columns + 1) + s
                faces.append((q, q + 1, q + columns + 2, q + columns + 1))
    obj = c.mesh_object("roof", verts, faces, STONE_DARK, False)
    c.modify(obj, "SOLIDIFY", thickness=0.12, offset=0)
    c.fix_normals(obj)
    add(obj)
    ridge = [Vector(center) + along * wide * u * 0.82 + UP * (high + 0.10 + 0.30 * abs(u) ** 4) for u in (-1, -0.9, -0.6, 0, 0.6, 0.9, 1)]
    add(c.tube("ridge", ridge, [(0.16, 0.11)] * 7, STONE_WARM, 6, (0, 0, 1)))


def gate(degrees, distance, z):
    """A memorial gate (牌坊) at the head of the stairs, half of it fallen."""
    a = math.radians(degrees)
    out = Vector((math.cos(a), math.sin(a), 0))
    along = Vector((-out.y, out.x, 0))
    at = out * distance + UP * z
    for x, high in ((-4.6, 5.2), (-1.9, 7.6), (1.9, 7.6), (4.6, 2.3)):
        p = at + along * x
        rows = turned(p.x, p.y, [(z - 1.5, 0.40), (z, 0.40)] + [(z + high * k / 8, 0.40 - 0.01 * k) for k in range(1, 9)], STONE, x, 20, 0.03)
        if high < 3:
            for v in rows[-1] + rows[-2]:
                v.z += 0.5 * noise.noise(v * 1.7)
        add(c.loft("gate_post", rows, STONE))
        add(c.loft("gate_foot", [[p + along * u * q + out * v * q + UP * h for u, v in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for h, q in ((-1.5, 0.75), (0.8, 0.72), (1.0, 0.55))], STONE_DARK, smooth=False))

    def beam(x0, x1, h, tall, deep):
        verts = lambda x, grow: [at + along * x + out * d * (deep + grow) + UP * (h + e * (tall + grow)) for d, e in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        add(c.loft("beam", [verts(x0 + (x1 - x0) * k / 8, 0.02 * math.sin(k * 2.1)) for k in range(9)], STONE, smooth=False))

    beam(-2.6, 2.6, 6.5, 0.26, 0.24)
    beam(-2.3, 2.3, 5.4, 0.20, 0.20)
    beam(-5.3, -1.9, 4.4, 0.22, 0.22)
    beam(-1.2, 1.2, 5.95, 0.36, 0.10)
    roof(at + UP * 7.5, 3.6, 1.5, 1.15, along)
    roof(at + along * -3.7 + UP * 5.2, 2.3, 1.2, 0.85, along)
    p = at + along * 5.2 + out * 1.2                      # the fallen side
    add(c.tube("fallen_post", [p + out * k * 0.8 + along * 0.5 * k + UP * (0.25 - 0.02 * k) for k in range(5)], [0.38] * 5, STONE, 16, (0, 0, 1), False))
    rng = random.Random(12)
    for k in range(16):
        q = rng.uniform(0.2, 0.55)
        d = at + along * rng.uniform(2.6, 7) + out * rng.uniform(-1.6, 2.4) + UP * q * 0.2
        add(rock("rubble", d, (q, q * 0.8, q * 0.7), STONE, 70 + k, 0.35, (16, 11)))


def stairs(degrees):
    a = math.radians(degrees)
    out = Vector((math.cos(a), math.sin(a), 0))
    along = Vector((-out.y, out.x, 0))
    for k in range(9):
        r, z = 18.05 + 0.44 * k, -0.17 * (k + 1)
        for j in range(4):
            x0, x1 = -3.0 + 1.5 * j + 0.012, -1.5 + 1.5 * j - 0.012
            outline = [out * (r + d) + along * x for d, x in ((-0.05, x0), (0.44, x0), (0.44, x1), (-0.05, x1))]
            slab([Vector((p.x, p.y)) for p in outline][::-1], z - random.uniform(0, 0.02), random.choice((STONE, STONE_WARM, STONE_DARK)), 0.022, 0.012, 1.6 - z)
    for side in (-1, 1):
        rail = [out * r + along * side * 3.25 + UP * z for r, z in ((17.95, 0.15), (19.9, -0.45), (22.0, -1.25))]
        add(c.tube("rail", rail, [(0.34, 0.20)] * 3, STONE_DARK, 4, (0, 0, 1), False))
    for j in range(5):   # landing in front of the gate
        for k in range(3):
            x, d = -4.0 + 1.6 * j, 22.0 + 1.35 * k
            outline = [out * (d + u) + along * (x + v) for u, v in ((0.01, 0.01), (1.34, 0.01), (1.34, 1.59), (0.01, 1.59))]
            slab([Vector((p.x, p.y)) for p in outline][::-1], -1.62 - random.uniform(0, 0.05), random.choice((STONE, STONE_DARK)), 0.03, 0.02, 4)


def stage():
    floor()
    for i in range(8):
        p = polar(16.9, 2 * math.pi * (i + 0.5) / 8)
        broken = i in (2, 5)
        pillar(p.x, p.y, 2.6 if broken else 6.4, broken, i)
        if broken:  # what fell lies on the grass, clear of the fight
            out = Vector((p.x, p.y, 0)).normalized()
            side = Vector((-out.y, out.x, 0))
            for k, (d, shift, length) in enumerate(((20.4, -1.0, 1.7), (21.2, 1.3, 1.1))):
                mid = out * d + side * shift
                mid.z = ground_height(mid.x, mid.y) + 0.25
                axis = (side + out * (0.4 - k)).normalized() * length / 2
                add(c.tube("fallen", [mid + axis * (j / 3 - 1) for j in range(7)], [0.47 + 0.02 * math.sin(j * 2) for j in range(7)], STONE, 24, (0, 0, 1), False))
            for k in range(7):
                at = out * (18.9 + 0.5 * k) + side * random.uniform(-1.6, 1.6)
                q = random.uniform(0.18, 0.42)
                add(rock("rubble", (at.x, at.y, ground_height(at.x, at.y) + 0.05), (q, q * 0.8, q * 0.7), STONE, i + k, detail=(16, 11)))
    hill()
    # Anything tall stays outside the 36 m square the pilots can reach
    for i, (a, r, h) in enumerate(((0.30, 21.4, 5.6), (1.95, 21.4, 6.6), (3.42, 21.3, 6.0), (4.42, 21.5, 5.2), (4.86, 21.9, 4.0), (5.98, 21.7, 4.6), (2.62, 27.0 - 4.4, 4.2))):
        p = polar(r, a)
        pine((p.x, p.y, ground_height(p.x, p.y) - 0.1), h, 20 + i, a + random.uniform(-0.8, 0.8))
    for a in (0.0, 1.0, 1.5):
        for off in (-0.13, 0.13):
            p = polar(19.3, a * math.pi + off)
            stone_lantern(p.x, p.y, ground_height(p.x, p.y), a * math.pi)
    stairs(90)
    gate(90, 24.0, -1.62)
    for side in (-1, 1):
        stone_lantern(side * 4.3, 21.0, -1.35, 0.3)
    sword_graves()
    meadow()
    parts.append(needles.finish())
    parts.append(grass.finish())
    return finished("Stage", 38)


def finished(name, angle):
    obj = c.join(name, parts)
    parts.clear()
    obj.data.shade_smooth()
    obj.data.set_sharp_from_angle(angle=math.radians(angle))
    return obj


# Far peaks -----------------------------------------------------------------
def column(x, y, wide, high, seed, foot=-45):
    """One upright splinter of a cliff: a few flat sides, stepped where its layers break, a slanted and chipped top."""
    rng = random.Random(seed)
    corners = rng.randint(5, 7)
    angles = sorted((k + rng.uniform(-0.32, 0.32)) * 2 * math.pi / corners for k in range(corners))
    outline = [polar(rng.uniform(0.78, 1.12), a) for a in angles]
    around = []                     # two points on every side besides the corners, for cracks
    for k, p in enumerate(outline):
        q = outline[(k + 1) % corners]
        around += [p, p.lerp(q, rng.uniform(0.25, 0.42)), p.lerp(q, rng.uniform(0.58, 0.75))]
    dent = [0 if k % 3 == 0 else rng.uniform(-0.02, 0.13) for k in range(len(around))]
    lean = polar(rng.uniform(0, 0.07), rng.uniform(0, 6.28))
    slope = polar(rng.uniform(0.25, 0.9), rng.uniform(0, 6.28))
    # Layers of uneven thickness. Each stands a little back from the one below, and now and then a ledge sticks out.
    heights, z = [foot], min(-15, high - 6)           # the clouds hide everything below
    while z < high - 1.5:
        heights.append(z)
        z += rng.uniform(0.24, 0.60) * wide
    size = 1.22
    rings = []
    for k, z in enumerate(heights):
        t = (z - foot) / (high - foot)
        size = max(0.5, size - rng.uniform(0, 0.055)) if rng.random() < 0.72 else min(1.3, size + rng.uniform(0.0, 0.05))
        shift = polar(rng.uniform(0, 0.05), rng.uniform(0, 6.28))
        top = heights[k + 1] if k + 1 < len(heights) else high
        for at, grow in ((z + 0.02, 1.0), (top - 0.10 * (top - z), 0.985 - 0.03 * rng.random())):
            ring = []
            for p, d in zip(around, dent):
                crack = d * (0.6 + 0.8 * noise.noise(Vector((p.x * 3, p.y * 3, z / wide + seed))))
                q = (p * (1 - crack) * size * grow + shift) * wide
                chip = rough((q.x, q.y, at), 0.45 * wide, 0.10 * wide, seed)
                q *= 1 + chip / max(q.length, 0.1)
                ring.append(Vector((x + q.x + lean.x * (at - foot), y + q.y + lean.y * (at - foot), at)))
            rings.append(ring)
    # The top is broken off at a slant.
    last = rings[-1]
    middle = sum(last, Vector()) / len(last)
    for shrink, up in ((0.86, 0.10), (0.45, 0.24)):
        rings.append([middle + (v - middle) * shrink * rng.uniform(0.85, 1.1) + UP * wide * (up + 0.35 * slope.dot(Vector(((v.x - middle.x), (v.y - middle.y)))) / wide * shrink + rng.uniform(-0.05, 0.07)) for v in last])
    for v in last:
        v.z += 0.35 * slope.dot(Vector((v.x - middle.x, v.y - middle.y)))
    add(c.loft("peak", rings, ROCK, False, True, smooth=False), rng.random())
    return middle + UP * wide * 0.2


def peak(x, y, wide, high, seed):
    """A group of splinters, tallest in the middle. Returns the tops, the highest first."""
    rng = random.Random(seed)
    tops = [column(x, y, wide * rng.uniform(0.34, 0.44), high, seed * 100)]
    count = 6 + int(wide / 3)
    squash, turn = rng.uniform(0.55, 0.95), rng.uniform(0, 3.14)
    for k in range(count):
        a = 2.4 * k + rng.uniform(-0.4, 0.4)
        d = wide * (0.32 + 0.68 * ((k + 0.5) / count) ** 0.7)
        q = Vector((math.cos(a) * d, math.sin(a) * d * squash, 0))
        q = Matrix.Rotation(turn, 3, "Z") @ q
        fall = (d / wide) ** 1.3
        size = wide * rng.uniform(0.20, 0.36) * (1.1 - 0.3 * fall)
        tops.append(column(x + q.x, y + q.y, size, max(-6, high * (1 - 0.72 * fall) + rng.uniform(-0.12, 0.10) * high - 5 * fall), seed * 100 + k + 1))
    return sorted(tops, key=lambda v: -v.z)


def peaks():
    global needles
    needles = Cards("needles", NEEDLES)
    rng = random.Random(9)
    for i in range(17):
        a = 2 * math.pi * i / 17 + rng.uniform(-0.12, 0.12)
        near = i % 3 == 0
        r = rng.uniform(75, 105) if near else rng.uniform(130, 230)
        high = rng.uniform(4, 26) if near else rng.uniform(25, 82)
        wide = rng.uniform(9, 14) if near else rng.uniform(15, 27)
        p = polar(r, a)
        tops = peak(p.x, p.y, wide, high, i + 1)
        if near and i % 2 == 0:
            great_sword((p.x, p.y, high - 1), 44, rng.uniform(-0.2, 0.2), rng.uniform(0, 6))
        # Pines hold on to the broken tops.
        for k, top in enumerate(tops[1:4] if near else tops[:3]):
            if top.z > 2:
                pine(top - UP * 1.0, rng.uniform(5, 7) if near else rng.uniform(8, 12), 300 + 10 * i + k, rng.uniform(0, 6.28))
    parts.append(needles.finish())
    return finished("Peaks", 32)


os.makedirs(MODELS, exist_ok=True)
objects = {"Stage": stage(), "Peaks": peaks()}
if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    c.render(os.path.join(PREVIEW, "stage.png"), (17, -36, 15), (0, 0, 0), (1200, 760), 32)
    c.render(os.path.join(PREVIEW, "stage_low.png"), (2, -15, 3.0), (0, 6, 4), (1200, 700), 26)
for name, obj in objects.items():
    print(name, sum(len(p.vertices) - 2 for p in obj.data.polygons), "triangles")
    c.export_fbx(os.path.join(MODELS, name + ".fbx"), [obj])
