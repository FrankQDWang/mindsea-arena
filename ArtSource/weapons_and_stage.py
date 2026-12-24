"""Builds the two starting swords and the duelling stage (演法台).

Run: Blender --background --python ArtSource/weapons_and_stage.py -- <models_dir> [preview_dir]
Swords point along -Y in Blender (+Z in Unity) with the origin at the centre of mass.
The stage top is at z = 0.
"""
import math
import os
import random
import sys

import bpy
from mathutils import Vector, noise

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c

args = sys.argv[sys.argv.index("--") + 1:]
MODELS = os.path.abspath(args[0])
PREVIEW = os.path.abspath(args[1]) if len(args) > 1 else None
c.reset_scene()
random.seed(7)

STEEL = c.material("Steel", (0.72, 0.78, 0.82), 0.22, 0.95)
IRON = c.material("DarkIron", (0.10, 0.11, 0.13), 0.45, 0.9)
GOLD = c.material("Gold", (0.80, 0.58, 0.22), 0.3, 0.9)
GRIP = c.material("Grip", (0.16, 0.05, 0.05), 0.8)
RUNE = c.material("Rune", (0.25, 0.85, 0.95), 0.4, 0, 3.0)
STONE = c.material("Stone", (0.42, 0.44, 0.45), 0.92)
STONE_DARK = c.material("StoneDark", (0.25, 0.27, 0.29), 0.95)
ROCK = c.material("Rock", (0.23, 0.26, 0.28), 0.97)
MOSS = c.material("Moss", (0.17, 0.27, 0.15), 1.0)
LEAF = c.material("Pine", (0.07, 0.17, 0.12), 0.95)
BARK = c.material("Bark", (0.16, 0.10, 0.07), 0.95)


def along(y, half_width, half_thick):
    """Diamond cross-section of a blade at position y."""
    return [Vector((half_width, y, 0)), Vector((0, y, half_thick)), Vector((-half_width, y, 0)), Vector((0, y, -half_thick))]


def round_at(y, r, n=16, squash=1.0):
    return c.ellipse((0, y, 0), (r, 0, 0), (0, 0, r * squash), n)


def light_sword():
    blade = c.loft("blade", [along(0.17, 0.016, 0.0045), along(-0.45, 0.0135, 0.0036), along(-0.58, 0.0115, 0.003), along(-0.66, 0.0008, 0.0006)], STEEL, smooth=False)
    guard = c.loft("guard", [c.ellipse((x, 0.185 - 0.018 * (abs(x) / 0.05) ** 2, 0), (0, h, 0), (0, 0, 0.011), 12) for x, h in ((-0.052, 0.006), (-0.03, 0.013), (0, 0.018), (0.03, 0.013), (0.052, 0.006))], GOLD)
    grip = c.loft("grip", [round_at(0.195, 0.0125, 14, 0.8), round_at(0.25, 0.0140, 14, 0.8), round_at(0.31, 0.0120, 14, 0.8)], GRIP)
    pommel = c.ellipsoid("pommel", (0, 0.325, 0), (0.019, 0.017, 0.013), GOLD, 16, 10)
    tassel = c.loft("tassel", [round_at(0.34, 0.003, 8), round_at(0.375, 0.004, 8), round_at(0.39, 0.010, 8), round_at(0.50, 0.013, 8)], GRIP)
    return c.join("LightSword", [blade, guard, grip, pommel, tassel])


def heavy_sword():
    outline = [(0.20, 0.050), (0.12, 0.062), (-0.55, 0.074), (-0.70, 0.070), (-0.80, 0.004)]
    rows = [[Vector((w, y, 0.004)), Vector((w * 0.72, y, 0.017)), Vector((-w * 0.72, y, 0.017)), Vector((-w, y, 0.004)),
             Vector((-w, y, -0.004)), Vector((-w * 0.72, y, -0.017)), Vector((w * 0.72, y, -0.017)), Vector((w, y, -0.004))] for y, w in outline]
    blade = c.loft("blade", rows, IRON, smooth=False)
    runes = [c.box("rune", (0, -0.42 + 0.13 * i, 0), (0.030, 0.055, 0.0372), RUNE) for i in range(4)]
    guard = c.box("guard", (0, 0.225, 0), (0.19, 0.05, 0.055), GOLD, 0.012)
    grip = c.loft("grip", [round_at(0.25, 0.019), round_at(0.38, 0.021), round_at(0.50, 0.018)], GRIP)
    pommel = c.ellipsoid("pommel", (0, 0.525, 0), (0.034, 0.030, 0.028), GOLD, 16, 10)
    return c.join("HeavySword", [blade, *runes, guard, grip, pommel])


def rock(name, center, radii, mat, seed, rough=0.32, flat_top=None):
    obj = c.ellipsoid(name, (0, 0, 0), (1, 1, 1), mat, 26, 16)
    for v in obj.data.vertices:
        n = noise.noise(v.co * 1.4 + Vector((seed, 0, 0))) + 0.45 * noise.noise(v.co * 3.5 + Vector((0, seed, 0)))
        p = v.co * (1 + rough * n)
        v.co = Vector((p.x * radii[0], p.y * radii[1], p.z * radii[2]))
        if flat_top is not None:
            v.co.z = min(v.co.z, flat_top)
        v.co += Vector(center)
    for poly in obj.data.polygons:
        poly.use_smooth = False
    return obj


def ring_tiles(inner, outer, count, z_jitter, mat_pick, height=0.35, gap=0.03):
    tiles = []
    for i in range(count):
        a0, a1 = 2 * math.pi * i / count, 2 * math.pi * (i + 1) / count
        g0, g1 = gap / inner / 2 if inner else 0, gap / outer / 2
        top = -random.random() * z_jitter
        pts = [(inner + gap / 2, a0 + g0), (outer - gap / 2, a0 + g1), (outer - gap / 2, (a0 + a1) / 2), (outer - gap / 2, a1 - g1), (inner + gap / 2, a1 - g0), (inner + gap / 2, (a0 + a1) / 2)]
        ring_top = [Vector((r * math.cos(a), r * math.sin(a), top)) for r, a in pts]
        ring_low = [Vector((v.x, v.y, -height)) for v in ring_top]
        tiles.append(c.loft("tile", [ring_low, ring_top], mat_pick(i), smooth=False))
    return tiles


def pine(base, height, seed):
    random.seed(seed)
    lean = Vector((random.uniform(-0.25, 0.25), random.uniform(-0.25, 0.25), 0)) * height
    base = Vector(base)
    spine = [base + Vector((0, 0, height * t)) + lean * t * t for t in (0, 0.35, 0.7, 1.0)]
    parts = [c.loft("trunk", [c.ellipse(p, (0.05 * height * (1 - 0.75 * t), 0, 0), (0, 0.05 * height * (1 - 0.75 * t), 0), 8) for p, t in zip(spine, (0, 0.35, 0.7, 1))], BARK, smooth=False)]
    for t, r in ((0.55, 0.42), (0.75, 0.34), (0.98, 0.26)):
        at = base + Vector((random.uniform(-0.16, 0.16) * height, random.uniform(-0.16, 0.16) * height, height * t)) + lean * t * t
        parts.append(rock("leaf", at, (r * height, r * height * 0.9, 0.09 * height), LEAF, seed + t * 10, 0.5))
    return parts


RADIUS = 18.0


def stage():
    parts = [c.loft("core", [c.ellipse((0, 0, z), (r, 0, 0), (0, r, 0), 64) for z, r in ((-1.1, RADIUS + 0.2), (-0.30, RADIUS + 0.2), (-0.12, RADIUS - 0.1))], STONE_DARK, smooth=False)]
    pick = lambda i: STONE if (i * 7) % 5 else STONE_DARK
    for inner, outer, count in ((2.6, 5.2, 12), (5.9, 9.0, 20), (9.0, 12.2, 28), (12.2, 15.3, 36), (16.0, 18.0, 44)):
        parts += ring_tiles(inner, outer, count, 0.035, pick)
    for r, w in ((5.55, 0.10), (15.65, 0.10)):
        parts.append(c.loft("inlay", [c.ellipse((0, 0, -0.02), (r - w, 0, 0), (0, r - w, 0), 96), c.ellipse((0, 0, -0.02), (r + w, 0, 0), (0, r + w, 0), 96)], RUNE, False, False))
    # Yin-yang centre: two raised comma shapes
    for flip, mat in ((1, STONE), (-1, STONE_DARK)):
        outline = [Vector((2.35 * math.cos(a), 2.35 * math.sin(a))) for a in [math.pi * i / 24 - math.pi / 2 for i in range(25)]]
        outline += [Vector((1.175 * math.cos(a), 1.175 + 1.175 * math.sin(a))) for a in [math.pi / 2 + math.pi * i / 12 for i in range(1, 13)]]
        outline += [Vector((1.175 * math.cos(a), -1.175 + 1.175 * math.sin(a))) for a in [math.pi / 2 - math.pi * i / 12 for i in range(1, 12)]]
        n = len(outline)
        verts = [Vector((flip * v.x, flip * v.y, z)) for z in (-0.3, 0.0) for v in outline]
        faces = [tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
        obj = c.mesh_object("taiji", verts, faces, mat, False)
        c.fix_normals(obj)
        parts.append(obj)
        other = STONE_DARK if mat is STONE else STONE
        parts.append(c.loft("eye", [c.ellipse((0, flip * 1.175, z), (0.34, 0, 0), (0, 0.34, 0), 24) for z in (-0.1, 0.015)], other, smooth=False))
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        x, y = 16.9 * math.cos(a), 16.9 * math.sin(a)
        broken = i in (2, 5)
        top = 2.6 if broken else 6.4
        prof = [(0, 0.85), (0.35, 0.85), (0.36, 0.62), (0.6, 0.55), (top - 0.6, 0.48)]
        prof += [(top, 0.47)] if broken else [(top - 0.58, 0.60), (top - 0.3, 0.78), (top, 0.80)]
        parts.append(c.loft("pillar", [c.ellipse((x, y, z), (r, 0, 0), (0, r, 0), 10) for z, r in prof], STONE, smooth=False))
        parts.append(c.loft("pillar_rune", [c.ellipse((x, y, z), (0.535, 0, 0), (0, 0.535, 0), 10) for z in (1.30, 1.42)], RUNE, False, False, smooth=False))
        if broken:
            parts.append(rock("rubble", (x * 0.93, y * 0.93, 0.15), (0.55, 0.45, 0.35), STONE, i))
    parts.append(rock("island", (0, 0, -8.6), (23, 22, 11.5), ROCK, 3, 0.30, 7.6))
    parts.append(rock("grass", (0, 0, -1.25), (22.5, 21.5, 0.55), MOSS, 9, 0.28))
    for i, (a, r, h) in enumerate(((0.35, 19.8, 4.2), (2.35, 19.9, 5.0), (2.62, 20.4, 3.2), (4.4, 19.9, 4.6), (5.5, 20.2, 3.6))):
        parts += pine((r * math.cos(a), r * math.sin(a), -0.95), h, 20 + i)
    return c.join("Stage", parts)


def peaks():
    parts = []
    for i in range(13):
        a = 2 * math.pi * i / 13 + random.uniform(-0.15, 0.15)
        r = random.uniform(85, 165)
        h = random.uniform(38, 95)
        w = random.uniform(11, 22)
        x, y = r * math.cos(a), r * math.sin(a)
        rows = []
        for k in range(9):
            t = k / 8
            width = w * (1.15 - 0.75 * t ** 1.6)
            ring = []
            for s in range(18):
                b = 2 * math.pi * s / 18
                n = noise.noise(Vector((math.cos(b) * 1.3 + i * 5, math.sin(b) * 1.3, t * 3.2)))
                q = width * (1 + 0.55 * n)
                ring.append(Vector((x + q * math.cos(b), y + q * math.sin(b), -55 + (h + 55) * t + (4 * n if k == 8 else 0))))
            rows.append(ring)
        parts.append(c.loft("peak", rows, ROCK, False, True, smooth=False))
        parts.append(rock("peak_top", (x, y, h - 1), (w * 0.46, w * 0.46, 4.5), LEAF, i, 0.5))
    return c.join("Peaks", parts)


os.makedirs(MODELS, exist_ok=True)
objects = {"LightSword": light_sword(), "HeavySword": heavy_sword()}
objects["HeavySword"].location.x = 0.45
if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    c.render(os.path.join(PREVIEW, "swords.png"), (0.25, -0.35, 2.6), (0.22, -0.12, 0), (760, 760), 60)
objects["HeavySword"].location.x = 0
for obj in list(objects.values()):
    obj.hide_render = True
objects["Stage"], objects["Peaks"] = stage(), peaks()
if PREVIEW:
    c.render(os.path.join(PREVIEW, "stage.png"), (17, -36, 15), (0, 0, 0), (1200, 760), 32)
    c.render(os.path.join(PREVIEW, "stage_low.png"), (2, -15, 3.0), (0, 6, 4), (1200, 700), 26)
for name, obj in objects.items():
    obj.hide_render = False
    print(name, sum(len(p.vertices) - 2 for p in obj.data.polygons), "triangles")
    c.export_fbx(os.path.join(MODELS, name + ".fbx"), [obj])
