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

# The game scene has nothing for metal to reflect, so full metallic blades turn black. A faint glow keeps them visible from afar.
STEEL = c.material("Steel", (0.80, 0.87, 0.92), 0.3, 0.2, 0.45)
IRON = c.material("DarkIron", (0.20, 0.23, 0.29), 0.45, 0.2, 0.35)
GOLD = c.material("Gold", (0.80, 0.58, 0.22), 0.3, 0.9)
GRIP = c.material("Grip", (0.16, 0.05, 0.05), 0.8)
RUNE = c.material("Rune", (0.25, 0.85, 0.95), 0.4, 0, 3.0)
STONE = c.material("Stone", (0.42, 0.44, 0.45), 0.92)
STONE_DARK = c.material("StoneDark", (0.25, 0.27, 0.29), 0.95)
ROCK = c.material("Rock", (0.23, 0.26, 0.28), 0.97)
MOSS = c.material("Moss", (0.17, 0.27, 0.15), 1.0)
LEAF = c.material("Pine", (0.07, 0.17, 0.12), 0.95)
BARK = c.material("Bark", (0.16, 0.10, 0.07), 0.95)
STONE_WARM = c.material("StoneWarm", (0.47, 0.45, 0.41), 0.92)
BRONZE = c.material("Bronze", (0.34, 0.27, 0.16), 0.5, 0.7)
GRASS = c.material("Grass", (0.24, 0.36, 0.17), 1.0)
LANTERN = c.material("Lantern", (1.0, 0.62, 0.28), 0.6, 0, 2.5)
JADE = c.material("Jade", (0.30, 0.62, 0.45), 0.25)


def along(y, half_width, half_thick):
    """Diamond cross-section of a blade at position y."""
    return [Vector((half_width, y, 0)), Vector((0, y, half_thick)), Vector((-half_width, y, 0)), Vector((0, y, -half_thick))]


def round_at(y, r, n=16, squash=1.0):
    return c.ellipse((0, y, 0), (r, 0, 0), (0, 0, r * squash), n)


def wrapped_grip(y0, y1, r, squash, turns):
    """A grip with cord wound around it."""
    core = c.loft("grip", [round_at(y0, r * 0.94, 14, squash), round_at((y0 + y1) / 2, r * 1.06, 14, squash), round_at(y1, r * 0.92, 14, squash)], GRIP)
    path, steps = [], turns * 10
    for i in range(steps + 1):
        a, t = 2 * math.pi * turns * i / steps, i / steps
        q = r * (0.94 + 0.12 * math.sin(math.pi * t))
        path.append((q * math.cos(a), y0 + (y1 - y0) * t, q * squash * math.sin(a)))
    return [core, c.tube("cord", path, [r * 0.17] * len(path), GOLD, 5, (0, 1, 0), False)]


def light_sword():
    def section(y, w, h):  # shallow groove either side of the ridge
        return [Vector((x * w, y, z * h)) for x, z in ((1, 0), (0.55, 0.62), (0.22, 0.55), (0, 1), (-0.22, 0.55), (-0.55, 0.62),
                                                      (-1, 0), (-0.55, -0.62), (-0.22, -0.55), (0, -1), (0.22, -0.55), (0.55, -0.62))]
    blade = c.loft("blade", [section(*row) for row in ((0.17, 0.0175, 0.0050), (0.13, 0.0165, 0.0048), (-0.20, 0.0150, 0.0044), (-0.48, 0.0135, 0.0036),
                                                       (-0.58, 0.0115, 0.0030), (-0.63, 0.0070, 0.0022), (-0.66, 0.0008, 0.0006))], STEEL, smooth=False)
    # Qi channel along the ridge: keeps a thin flying sword visible
    channel = c.loft("channel", [[Vector((x * w, y, z)) for x, z in ((1, 0), (0, h), (-1, 0), (0, -h))] for y, w, h in ((0.12, 0.0008, 0.0050), (0.09, 0.0026, 0.0056), (-0.40, 0.0020, 0.0048), (-0.52, 0.0005, 0.0032))], RUNE, smooth=False)
    collar = c.loft("collar", [round_at(y, r, 16, 0.55) for y, r in ((0.150, 0.0175), (0.156, 0.0205), (0.172, 0.0215))], GOLD)
    guard = c.loft("guard", [c.ellipse((x, 0.186 - bend, 0), (0, h, 0), (0, 0, d), 14) for x, bend, h, d in
                             ((-0.066, 0.026, 0.004, 0.005), (-0.060, 0.024, 0.0095, 0.0085), (-0.048, 0.013, 0.0085, 0.0085), (-0.030, 0.004, 0.0125, 0.011), (0, 0.0, 0.019, 0.0135),
                              (0.030, 0.004, 0.0125, 0.011), (0.048, 0.013, 0.0085, 0.0085), (0.060, 0.024, 0.0095, 0.0085), (0.066, 0.026, 0.004, 0.005))], GOLD)
    gem = c.ellipsoid("gem", (0, 0.186, 0), (0.009, 0.011, 0.0165), JADE, 14, 8)
    pommel = c.loft("pommel", [round_at(y, r, 16, 0.75) for y, r in ((0.306, 0.011), (0.312, 0.017), (0.326, 0.0195), (0.338, 0.014), (0.343, 0.006))], GOLD)
    knot = c.ellipsoid("knot", (0, 0.362, 0), (0.0085, 0.010, 0.0085), JADE, 12, 8)
    cord = c.loft("tassel_cord", [round_at(0.34, 0.002, 6), round_at(0.385, 0.002, 6)], GRIP)
    strands = [c.loft("tassel_top", [round_at(y, r, 12) for y, r in ((0.380, 0.004), (0.386, 0.0085), (0.402, 0.0085))], GOLD)]
    for i in range(9):
        a, q = 2 * math.pi * i / 8, 0.0055 if i < 8 else 0.0
        x, z = q * math.cos(a), q * math.sin(a)
        strands.append(c.tube("strand", [(x, 0.398, z), (x * 1.5, 0.44, z * 1.5), (x * 1.8 + 0.003 * math.sin(i), 0.500 + 0.012 * (i % 3), z * 1.8)], [0.0030, 0.0036, 0.0018], GRIP, 6))
    return c.join("LightSword", [blade, channel, collar, guard, gem, *wrapped_grip(0.200, 0.306, 0.0130, 0.8, 9), pommel, knot, cord, *strands])


GLYPHS = (  # strokes on a 1 x 1 cell, seal-script flavoured
    ((-0.5, 0.45, 0.5, 0.45), (0, 0.45, 0, -0.5), (-0.4, 0.0, 0.4, 0.0), (-0.5, -0.5, 0.5, -0.5)),
    ((-0.5, 0.5, -0.5, -0.2), (0.5, 0.5, 0.5, -0.2), (-0.5, -0.2, 0.5, -0.2), (0, 0.5, 0, -0.5)),
    ((0, 0.5, -0.5, 0.05), (0, 0.5, 0.5, 0.05), (-0.35, -0.12, 0.35, -0.12), (-0.5, -0.5, 0, -0.12), (0.5, -0.5, 0, -0.12)),
    ((-0.5, 0.5, 0.5, 0.5), (-0.5, 0.5, -0.5, -0.5), (0.5, 0.5, 0.5, -0.5), (-0.2, 0.15, 0.2, 0.15), (-0.2, -0.2, 0.2, -0.2)),
)


def heavy_sword():
    outline = [(0.205, 0.046), (0.185, 0.054), (0.15, 0.062), (-0.20, 0.068), (-0.55, 0.074), (-0.70, 0.070), (-0.775, 0.030), (-0.80, 0.004)]
    section = ((1, 0.0015), (0.80, 0.0125), (0.62, 0.0170), (0.40, 0.0170), (0.36, 0.0140))
    rows = []
    for y, w in outline:
        thin = 1 if y > -0.60 else max(0.25, 1 + (y + 0.60) * 3.2)
        half = [(x * w, z * thin) for x, z in section]
        top = half + [(-x, z) for x, z in reversed(half)]
        rows.append([Vector((x, y, z)) for x, z in top] + [Vector((x, y, -z)) for x, z in reversed(top)])
    parts = [c.loft("blade", rows, IRON, smooth=False)]
    for face in (1, -1):
        for i, glyph in enumerate(GLYPHS):
            for x0, y0, x1, y1 in glyph:
                a = Vector((face * x0 * 0.034, -0.40 + 0.135 * i + y0 * 0.075, face * 0.0142))
                b = Vector((face * x1 * 0.034, -0.40 + 0.135 * i + y1 * 0.075, face * 0.0142))
                along_ = (b - a).normalized()
                parts.append(c.tube("rune", [a - along_ * 0.002, b + along_ * 0.002], [(0.0026, 0.0016)] * 2, RUNE, 6, along_.cross(Vector((0, 0, 1)))))
    parts.append(c.box("collar", (0, 0.186, 0), (0.122, 0.054, 0.044), GOLD, 0.006))
    parts.append(c.loft("guard", [c.ellipse((x, 0.225 + lift, 0), (0, h, 0), (0, 0, d), 12) for x, lift, h, d in
                                  ((-0.108, -0.030, 0.006, 0.010), (-0.100, -0.026, 0.019, 0.022), (-0.078, -0.008, 0.017, 0.022), (-0.045, 0.0, 0.025, 0.028), (0, 0.0, 0.031, 0.033),
                                   (0.045, 0.0, 0.025, 0.028), (0.078, -0.008, 0.017, 0.022), (0.100, -0.026, 0.019, 0.022), (0.108, -0.030, 0.006, 0.010))], GOLD))
    parts.append(c.ellipsoid("gem", (0, 0.225, 0), (0.016, 0.018, 0.038), RUNE, 14, 8))
    parts += wrapped_grip(0.252, 0.485, 0.0195, 1.0, 12)
    parts.append(c.loft("pommel", [round_at(y, r, 16) for y, r in ((0.483, 0.018), (0.492, 0.026), (0.505, 0.026), (0.512, 0.016))], GOLD))
    ring_path = [(0.030 * math.sin(a), 0.543 - 0.030 * math.cos(a), 0) for a in (2 * math.pi * i / 20 for i in range(21))]
    parts.append(c.tube("pommel_ring", ring_path, [0.0065] * 21, GOLD, 8, (0, 0, 1), False))
    return c.join("HeavySword", parts)


def rock(name, center, radii, mat, seed, rough=0.32, flat_top=None, detail=(26, 16)):
    obj = c.ellipsoid(name, (0, 0, 0), (1, 1, 1), mat, *detail)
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


def slab(outline, top, mat, height=0.35, chamfer=0.022):
    """A paving stone with a worn, chamfered top edge. outline is counter-clockwise."""
    middle = sum(outline, Vector((0, 0))) / len(outline)
    inset = []
    for p in outline:
        d = middle - p
        inset.append(p + d.normalized() * min(chamfer * 1.5, d.length * 0.3))
    tilt = Vector((random.uniform(-1, 1), random.uniform(-1, 1))) * 0.004
    ring = lambda pts, z, lean=0: [Vector((p.x, p.y, z + (p - middle).dot(tilt) * lean)) for p in pts]
    return c.loft("tile", [ring(outline, -height), ring(outline, top - chamfer, 1), ring(inset, top, 1)], mat, False, True, smooth=False)


def ring_tiles(inner, outer, count, z_jitter, mat_pick, height=0.35, gap=0.03):
    tiles = []
    shift = random.random()
    for i in range(count):
        a0, a1 = 2 * math.pi * (i + shift) / count, 2 * math.pi * (i + 1 + shift) / count
        g0, g1 = gap / inner / 2, gap / outer / 2
        top = -random.random() * z_jitter
        r0, r1 = inner + gap / 2, outer - gap / 2
        at = lambda r, t, g: Vector((r * math.cos(a0 + g + (a1 - a0 - 2 * g) * t), r * math.sin(a0 + g + (a1 - a0 - 2 * g) * t)))
        mat = mat_pick(i)
        low = [at(r0, t, g0) for t in (0, 0.33, 0.67, 1)]
        high = [at(r1, t, g1) for t in (0, 0.33, 0.67, 1)]
        if random.random() < 0.16:  # cracked across, one half sunk a little
            t0, t1 = random.uniform(0.3, 0.7), random.uniform(0.3, 0.7)
            crack = [at(r0, t0, g0)]
            for k in (0.3, 0.55, 0.8):
                crack.append(at(r0 + (r1 - r0) * k, t0 + (t1 - t0) * k + random.uniform(-0.09, 0.09), g0))
            crack.append(at(r1, t1, g1))
            left = [low[0]] + [high[0]] + [p for p, t in zip(high[1:3], (0.33, 0.67)) if t < t1] + crack[::-1] + [p for p, t in zip(low[2:0:-1], (0.67, 0.33)) if t < t0]
            right = crack + [p for p, t in zip(high[1:3], (0.33, 0.67)) if t > t1] + [high[3], low[3]] + [p for p, t in zip(low[2:0:-1], (0.67, 0.33)) if t > t0]
            tiles.append(slab(left[::-1], top, mat, height, 0.016))
            tiles.append(slab(right[::-1], top - random.uniform(0.008, 0.03), mat, height, 0.016))
        else:
            tiles.append(slab((low[::-1] + high), top, mat, height))
    return tiles


def pine(base, height, seed):
    """A leaning mountain pine: bent trunk, a few boughs, flat pads of needles."""
    random.seed(seed)
    base = Vector(base)
    heading = random.uniform(0, 2 * math.pi)
    lean = Vector((math.cos(heading), math.sin(heading), 0)) * height * 0.24
    bend = Vector((-lean.y, lean.x, 0)) * 0.5
    spine = lambda t: base + Vector((0, 0, height * t)) + lean * t * t + bend * math.sin(math.pi * t * 1.6) * 0.5
    steps = [i / 8 for i in range(9)]
    parts = [c.tube("trunk", [spine(t) for t in steps], [0.046 * height * (1.25 - 1.0 * t if t else 1.7) for t in steps], BARK, 8, (0, 1, 0))]
    pads = [(1.0, 0.0, 0.24)]
    for k, t in enumerate((0.42, 0.54, 0.66, 0.78, 0.89)):
        pads.append((t, 0.34 - 0.22 * (t - 0.4), 0.27 - 0.10 * (t - 0.4)))
    for k, (t, reach, size) in enumerate(pads):
        a = heading + 2.4 * k + random.uniform(-0.3, 0.3)
        start = spine(t * 0.94)
        tip = spine(t) + Vector((math.cos(a), math.sin(a), 0.12)) * reach * height
        if reach:
            parts.append(c.tube("bough", c.smooth_path([start, (start + tip) / 2 + Vector((0, 0, -0.02 * height)), tip], 2), [0.016 * height * f for f in (1.2, 1.0, 0.8, 0.6, 0.4)], BARK, 6, (0, 0, 1)))
        for j in range(3):
            b = a + 2.1 * j
            offset = Vector((math.cos(b), math.sin(b), 0)) * size * height * 0.42 + Vector((0, 0, random.uniform(-0.01, 0.03) * height))
            q = size * height * random.uniform(0.55, 0.75)
            parts.append(rock("leaf", tip + offset, (q, q * 0.9, 0.055 * height), LEAF, seed + k * 10 + j, 0.45, detail=(12, 7)))
    return parts


def stone_lantern(x, y, z):
    ring = lambda r, h, n=6: c.ellipse((x, y, z + h), (r, 0, 0), (0, r, 0), n)
    body = c.loft("lantern", [ring(r, h) for r, h in ((0.34, 0), (0.34, 0.16), (0.16, 0.24), (0.13, 0.80), (0.30, 0.92), (0.30, 1.00))], STONE_WARM, smooth=False)
    light = c.loft("lantern_light", [ring(0.17, 1.00), ring(0.17, 1.30)], LANTERN, smooth=False)
    posts = []
    for i in range(6):
        a = math.pi * i / 3
        posts.append(c.box("lantern_post", (x + 0.19 * math.cos(a), y + 0.19 * math.sin(a), z + 1.15), (0.05, 0.05, 0.32), STONE_WARM))
    roof = c.loft("lantern_roof", [ring(r, h) for r, h in ((0.24, 1.28), (0.47, 1.33), (0.44, 1.38), (0.17, 1.56), (0.07, 1.60), (0.09, 1.67), (0.01, 1.76))], STONE_WARM, smooth=False)
    return [body, light, *posts, roof]


def pillar(x, y, top, broken, seed):
    """Collision treats it as a cylinder of radius 0.6: keep the shaft inside that."""
    at = lambda z, r, n=8, turn=0.0: [Vector((x + r * math.cos(a + turn), y + r * math.sin(a + turn), z)) for a in (2 * math.pi * i / n for i in range(n))]
    parts = [c.loft("plinth", [at(z, r) for z, r in ((-0.3, 0.86), (0.22, 0.86), (0.26, 0.82))], STONE_DARK, smooth=False)]
    parts.append(c.loft("base", [at(z, r, 20) for z, r in ((0.24, 0.72), (0.34, 0.78), (0.46, 0.76), (0.56, 0.62), (0.62, 0.62), (0.66, 0.54))], STONE_WARM, smooth=False))
    for i in range(10):  # lotus petals round the base
        a = 2 * math.pi * i / 10
        parts.append(c.ellipsoid("petal", (x + 0.70 * math.cos(a), y + 0.70 * math.sin(a), 0.42), (0.13, 0.13, 0.15), STONE_WARM, 7, 5))
    count = 32

    def shaft_ring(z, r):
        return [Vector((x + q * math.cos(a), y + q * math.sin(a), z)) for a, q in ((2 * math.pi * i / count, r * (1.0 if i % 2 else 0.945)) for i in range(count))]

    shaft_top = top - (0.0 if broken else 0.62)
    levels = [0.62 + (shaft_top - 0.62) * k / 6 for k in range(7)]
    rows = [shaft_ring(z, 0.52 - 0.012 * z) for z in levels]
    if broken:
        rng = random.Random(seed)
        jag = [rng.uniform(-0.55, 0) for _ in range(8)]
        for i, v in enumerate(rows[-1]):
            v.z += jag[i * 8 // count] + rng.uniform(-0.05, 0)
        rows.append([Vector((x + (v.x - x) * 0.4, y + (v.y - y) * 0.4, v.z * 0.35 + (top - 0.35) * 0.65)) for v in rows[-1]])
    parts.append(c.loft("shaft", rows, STONE, smooth=False))
    # Cloud band spiralling up the shaft
    turns, path, radii = (0.8 if broken else 2.1), [], []
    steps = int(26 * turns)
    for i in range(steps + 1):
        t = i / steps
        z = 1.0 + ((1.75 if broken else top - 1.15) - 1.0) * t
        a = 2 * math.pi * turns * t + seed
        q = 0.535 - 0.012 * z
        path.append((x + q * math.cos(a), y + q * math.sin(a), z + 0.03 * math.sin(a * 5)))
        radii.append((0.150 * (0.20 + 0.80 * math.sin(math.pi * min(1, max(0, t)))) , 0.050))
    parts.append(c.tube("cloud_band", path, radii, STONE_WARM, 6, (0, 0, 1)))
    parts.append(c.loft("pillar_rune", [at(z, 0.548, 24) for z in (0.76, 0.84)], RUNE, False, False, smooth=False))
    if not broken:
        parts.append(c.loft("capital", [at(z, r, 20) for z, r in ((top - 0.66, 0.46), (top - 0.60, 0.56), (top - 0.54, 0.56), (top - 0.50, 0.48), (top - 0.34, 0.66), (top - 0.26, 0.66))], STONE_WARM, smooth=False))
        parts.append(c.loft("cap", [at(z, r) for z, r in ((top - 0.27, 0.74), (top - 0.20, 0.82), (top - 0.05, 0.82), (top, 0.76))], STONE_DARK, smooth=False))
    return parts


RADIUS = 18.0


def stage():
    parts = [c.loft("core", [c.ellipse((0, 0, z), (r, 0, 0), (0, r, 0), 64) for z, r in ((-1.1, RADIUS + 0.2), (-0.30, RADIUS + 0.2), (-0.12, RADIUS - 0.1))], STONE_DARK, smooth=False)]
    pick = lambda i: random.choice((STONE, STONE, STONE, STONE_WARM, STONE_WARM, STONE_DARK))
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
    # The eight trigrams (先天八卦) in bronze, set just proud of the floor; 1 is an unbroken line, bottom line first
    for lines, degrees in (("111", 90), ("110", 135), ("101", 180), ("100", 225), ("000", 270), ("001", 315), ("010", 0), ("011", 45)):
        a = math.radians(degrees)
        out, side = Vector((math.cos(a), math.sin(a))), Vector((-math.sin(a), math.cos(a)))
        for k, line in enumerate(lines):
            for x0, x1 in (((-0.62, 0.62),) if line == "1" else ((-0.62, -0.10), (0.10, 0.62))):
                r = 7.05 + 0.34 * k
                corners = [out * (r + dr) + side * x for dr, x in ((-0.075, x0), (-0.075, x1), (0.075, x1), (0.075, x0))]
                bar = c.loft("trigram", [[Vector((p.x, p.y, z)) for p in corners] for z in (-0.06, 0.010)], BRONZE, False, True, smooth=False)
                parts.append(bar)
    for r in (2.48, 9.0, 12.2):
        parts.append(c.loft("bronze_ring", [c.ellipse((0, 0, z), (q, 0, 0), (0, q, 0), 96) for q, z in ((r - 0.035, -0.05), (r - 0.03, 0.004), (r + 0.03, 0.004), (r + 0.035, -0.05))], BRONZE, False, False, smooth=False))
    for i in range(8):
        a = 2 * math.pi * (i + 0.5) / 8
        x, y = 16.9 * math.cos(a), 16.9 * math.sin(a)
        broken = i in (2, 5)
        parts += pillar(x, y, 2.6 if broken else 6.4, broken, i)
        if broken:  # what fell lies on the grass, clear of the fight
            out = Vector((math.cos(a), math.sin(a), 0))
            side = Vector((-out.y, out.x, 0))
            for k, (d, shift, length) in enumerate(((20.4, -1.0, 1.7), (21.2, 1.3, 1.1))):
                mid = out * d + side * shift + Vector((0, 0, -0.62))
                axis = (side + out * (0.4 - k)).normalized() * length / 2
                parts.append(c.tube("fallen", [mid - axis, mid, mid + axis], [0.50, 0.49, 0.48], STONE, 14, (0, 0, 1), False))
            for k in range(5):
                at = out * (18.9 + 0.5 * k) + side * random.uniform(-1.6, 1.6)
                q = random.uniform(0.18, 0.42)
                parts.append(rock("rubble", (at.x, at.y, -0.75), (q, q * 0.8, q * 0.7), STONE, i + k, detail=(9, 6)))
    parts.append(rock("island", (0, 0, -8.6), (23, 22, 11.5), ROCK, 3, 0.30, 7.6))
    parts.append(rock("grass", (0, 0, -1.25), (22.5, 21.5, 0.55), MOSS, 9, 0.28))
    # Anything tall stays outside the 36 m square the pilots can reach
    for i, (a, r, h) in enumerate(((0.26, 21.2, 4.6), (1.80, 21.0, 5.4), (1.46, 21.9, 3.4), (3.36, 21.3, 5.0), (4.47, 21.4, 4.4), (4.86, 21.8, 3.2), (6.02, 21.6, 3.6))):
        parts += pine((r * math.cos(a), r * math.sin(a), -0.95), h, 20 + i)
    for a in (0.0, 0.5, 1.0, 1.5):
        for off in (-0.13, 0.13):
            parts += stone_lantern(19.3 * math.cos(a * math.pi + off), 19.3 * math.sin(a * math.pi + off), -0.80)
    random.seed(31)
    verts, faces = [], []
    for _ in range(620):  # grass tufts, below floor level
        a, r = random.uniform(0, 2 * math.pi), random.uniform(18.35, 22.0)
        root = Vector((r * math.cos(a), r * math.sin(a), -0.86))
        for _ in range(4):
            b, h, w = random.uniform(0, 2 * math.pi), random.uniform(0.22, 0.52), 0.035
            foot = root + Vector((random.uniform(-0.12, 0.12), random.uniform(-0.12, 0.12), 0))
            span = Vector((math.cos(b), math.sin(b), 0)) * w
            n = len(verts)
            verts += [foot - span, foot + span, foot + Vector((-span.y, span.x, 0)) * 4 + Vector((0, 0, h))]
            faces += [(n, n + 1, n + 2)]
    parts.append(c.mesh_object("tufts", verts, faces, GRASS, False))
    return c.join("Stage", parts)


def peaks():
    """Karst towers: vertical flutes, ledges with greenery."""
    parts = []
    for i in range(15):
        a = 2 * math.pi * i / 15 + random.uniform(-0.16, 0.16)
        r = random.uniform(80, 185)
        h = random.uniform(30, 92) * (0.75 + r / 420)
        w = random.uniform(10, 20) * (0.7 + r / 330)
        x, y = r * math.cos(a), r * math.sin(a)
        seg, levels = 30, 22
        lean = Vector((random.uniform(-0.10, 0.10), random.uniform(-0.10, 0.10))) * w * 2
        rows = []
        for k in range(levels):
            t = k / (levels - 1)
            step = noise.noise(Vector((i * 3.1, 0, t * 9))) * 0.12
            width = w * (1.30 - 0.62 * t ** 0.9 + step) * (1 if t < 0.86 else max(0.06, 1 - ((t - 0.86) / 0.14) ** 2.2 * 0.94))
            ring = []
            for s in range(seg):
                b = 2 * math.pi * s / seg
                p = Vector((math.cos(b), math.sin(b), 0))
                big = noise.noise(p * 1.2 + Vector((i * 5, 0, t * 1.6)))
                flute = 1 - abs(noise.noise(p * 3.6 + Vector((0, i * 5, t * 0.9)))) * 2
                fine = noise.noise(p * 6 + Vector((i, i, t * 14)))
                q = width * (1 + 0.42 * big + 0.16 * flute + 0.07 * fine)
                ring.append(Vector((x + lean.x * t * t + q * p.x, y + lean.y * t * t + q * p.y, -60 + (h + 60) * t + 1.6 * fine)))
            rows.append(ring)
        tower = c.loft("peak", rows, ROCK, False, True, smooth=False)
        tower.data.materials.append(MOSS)
        for poly in tower.data.polygons:
            if poly.normal.z > 0.42:
                poly.material_index = 1
        parts.append(tower)
        rng = random.Random(i)
        for _ in range(16):  # trees on the crown and ledges
            t = rng.choice((0.60, 0.72, 0.84, 0.92, 0.96, 0.96, 0.99, 0.99))
            ring = rows[round(t * (levels - 1))]
            at = rng.choice(ring)
            q = w * rng.uniform(0.10, 0.20)
            parts.append(rock("peak_tree", at, (q, q, q * 0.62), LEAF, i, 0.5, detail=(9, 6)))
    return c.join("Peaks", parts)


os.makedirs(MODELS, exist_ok=True)
objects = {"LightSword": light_sword(), "HeavySword": heavy_sword()}
objects["HeavySword"].location.x = 0.45
if PREVIEW:
    os.makedirs(PREVIEW, exist_ok=True)
    c.render(os.path.join(PREVIEW, "swords.png"), (0.25, -0.9, 2.3), (0.22, -0.12, 0), (760, 760), 55)
    c.render(os.path.join(PREVIEW, "hilts.png"), (0.30, -0.15, 1.0), (0.24, 0.24, 0), (900, 760), 50)
objects["HeavySword"].location.x = 0
for obj in list(objects.values()):
    obj.hide_render = True
objects["Stage"], objects["Peaks"] = stage(), peaks()
if PREVIEW:
    c.render(os.path.join(PREVIEW, "stage.png"), (17, -36, 15), (0, 0, 0), (1200, 760), 32)
    c.render(os.path.join(PREVIEW, "stage_low.png"), (2, -15, 3.0), (0, 6, 4), (1200, 700), 26)
    c.render(os.path.join(PREVIEW, "stage_close.png"), (8, -10, 1.8), (16, -6, 2.2), (1000, 700), 28)
    c.render(os.path.join(PREVIEW, "stage_top.png"), (0, -1, 34), (0, 0, 0), (900, 900), 32)
for name, obj in objects.items():
    obj.hide_render = False
    print(name, sum(len(p.vertices) - 2 for p in obj.data.polygons), "triangles")
    c.export_fbx(os.path.join(MODELS, name + ".fbx"), [obj])
