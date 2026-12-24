"""Builds every sword: the two standard ones and the looks a creation can choose.

Run: Blender --background --factory-startup --python ArtSource/swords.py -- <models_dir> [preview_dir]
Swords point along -Y in Blender (+Z in Unity) with the origin at the centre of mass.
Looks keep the length of the standard sword of their weight, because the engine's contact radius does not change.
"""
import math
import os
import random
import sys

import bpy
from mathutils import Vector, noise

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c

if __name__ == "__main__":
    c.reset_scene()

# The game scene has nothing for metal to reflect, so full metallic blades turn black. A faint glow keeps them visible from afar.
STEEL = c.material("Steel", (0.80, 0.87, 0.92), 0.3, 0.2, 0.45)
IRON = c.material("DarkIron", (0.20, 0.23, 0.29), 0.45, 0.2, 0.35)
GOLD = c.material("Gold", (0.80, 0.58, 0.22), 0.3, 0.9)
GRIP = c.material("Grip", (0.16, 0.05, 0.05), 0.8)
RUNE = c.material("Rune", (0.25, 0.85, 0.95), 0.4, 0, 3.0)
BRONZE = c.material("Bronze", (0.34, 0.27, 0.16), 0.5, 0.7)
JADE = c.material("Jade", (0.30, 0.62, 0.45), 0.25)
BAMBOO = c.material("Bamboo", (0.16, 0.42, 0.25), 0.35, 0, 0.12)
BAMBOO_PALE = c.material("BambooPale", (0.50, 0.66, 0.38), 0.45, 0, 0.12)
ICE = c.material("Ice", (0.42, 0.70, 0.88), 0.12, 0, 0.12)
ICE_CORE = c.material("IceCore", (0.80, 0.94, 1.0), 0.2, 0, 0.5)
MOON = c.material("Moon", (0.58, 0.63, 0.76), 0.25, 0.1, 0.10)
SHADE = c.material("Shade", (0.13, 0.09, 0.21), 0.3, 0.1, 0.35)
SHADE_EDGE = c.material("ShadeEdge", (0.66, 0.50, 0.95), 0.3, 0, 1.2)
BLACK_JADE = c.material("BlackJade", (0.07, 0.08, 0.10), 0.18, 0, 0.3)
WHITE_JADE = c.material("WhiteJade", (0.70, 0.71, 0.65), 0.25, 0, 0.08)
COPPER = c.material("Copper", (0.33, 0.135, 0.075), 0.35, 0.25, 0.10)
METEOR = c.material("Meteor", (0.17, 0.15, 0.17), 0.9, 0, 0.25)
METEOR_CRACK = c.material("MeteorCrack", (1.0, 0.80, 0.42), 0.4, 0, 2.6)
STELE = c.material("Stele", (0.36, 0.38, 0.37), 0.9, 0, 0.08)
SILK = c.material("Silk", (0.55, 0.12, 0.11), 0.8)
SILK_PALE = c.material("SilkPale", (0.88, 0.88, 0.84), 0.8)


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


# Looks ---------------------------------------------------------------------
def lens(y, w, h, x=0.0):
    """Leaf-shaped cross-section with sharp edges."""
    return [Vector((x + w * k, y, h * z)) for k, z in ((1, 0), (0.6, 0.72), (0, 1), (-0.6, 0.72), (-1, 0), (-0.6, -0.72), (0, -1), (0.6, -0.72))]


def spike(base, tip, r, mat, sides=6):
    """A faceted crystal: widest a third of the way up."""
    base, tip = Vector(base), Vector(tip)
    d = tip - base
    u = d.cross(Vector((0.3, 0.2, 1))).normalized()
    v = d.cross(u).normalized()
    ring = lambda t, q: c.ellipse(base + d * t, u * q, v * q, sides)
    return c.loft("spike", [ring(0, r * 0.6), ring(0.3, r), ring(0.75, r * 0.7), ring(1, r * 0.04)], mat, smooth=False)


def tassel(y, mat, cap=None, length=0.10):
    parts = [c.loft("tassel_cord", [round_at(y, 0.002, 6), round_at(y + 0.04, 0.002, 6)], mat),
             c.loft("tassel_top", [round_at(y + q, r, 12) for q, r in ((0.035, 0.004), (0.041, 0.0085), (0.056, 0.0085))], cap or GOLD)]
    for i in range(9):
        a, q = 2 * math.pi * i / 8, 0.0055 if i < 8 else 0.0
        x, z = q * math.cos(a), q * math.sin(a)
        parts.append(c.tube("strand", [(x, y + 0.052, z), (x * 1.5, y + 0.05 + length * 0.45, z * 1.5), (x * 1.8, y + 0.05 + length + 0.010 * (i % 3), z * 1.8)], [0.0030, 0.0036, 0.0018], mat, 6))
    return parts


def light_bamboo():
    """竹青: a green jade blade grown in bamboo joints, with leaves for a guard."""
    joints = (0.13, -0.04, -0.21, -0.37, -0.51)
    rows = [lens(0.17, 0.0175, 0.0075)]
    for a, b in zip(joints, joints[1:]):
        w = 0.0190 + (b + 0.51) * 0.004
        rows += [lens(a - 0.006, w, 0.0078), lens((a + b) / 2, w * 0.84, 0.0064), lens(b + 0.006, w, 0.0076)]
    rows += [lens(-0.56, 0.0145, 0.0056), lens(-0.62, 0.0085, 0.0036), lens(-0.66, 0.0008, 0.0008)]
    parts = [c.loft("blade", rows, BAMBOO, smooth=False)]
    for y in joints[1:]:
        parts.append(c.loft("joint", [lens(y + q, w, h) for q, w, h in ((0.007, 0.0188, 0.0075), (0.003, 0.0225, 0.0105), (-0.003, 0.0225, 0.0105), (-0.007, 0.0188, 0.0075))], BAMBOO_PALE))
    for sign in (-1, 1):
        for reach, bend, lift in ((0.105, -0.055, 0.004), (0.078, 0.030, -0.004)):
            path = c.smooth_path([(0, 0.186, 0), (sign * reach * 0.5, 0.186 + bend * 0.25, lift * 2), (sign * reach, 0.186 + bend, lift)], 5)
            parts.append(c.ribbon("leaf", path, [Vector((-bend * 0.02, 0.0015 + 0.014 * math.sin(math.pi * (0.10 + 0.88 * i / (len(path) - 1))), 0)) for i in range(len(path))], BAMBOO_PALE if bend > 0 else BAMBOO, 0.004))
    grip = []
    for a, b in ((0.180, 0.232), (0.232, 0.284), (0.284, 0.336)):
        grip += [round_at(a, 0.0155), round_at(a + 0.006, 0.0125), round_at(b - 0.006, 0.0125), round_at(b, 0.0155)]
    parts.append(c.loft("grip", grip, BAMBOO))
    return c.join("LightBamboo", parts + tassel(0.336, SILK_PALE, BAMBOO_PALE))


def light_frost():
    """霜刃: a blade of ice with shards breaking from its edges."""
    rng = random.Random(3)
    rows = [[Vector((x * w, y, z * h)) for x, z in ((1, 0), (0.35, 1), (-0.35, 1), (-1, 0), (-0.35, -1), (0.35, -1))]
            for y, w, h in ((0.17, 0.016, 0.009), (0.08, 0.025, 0.011), (-0.05, 0.019, 0.010), (-0.20, 0.026, 0.0105), (-0.36, 0.018, 0.0085), (-0.48, 0.022, 0.0075), (-0.58, 0.013, 0.0055), (-0.66, 0.0008, 0.0008))]
    parts = [c.loft("blade", rows, ICE, smooth=False)]
    parts.append(c.loft("core", [lens(y, w, h) for y, w, h in ((0.12, 0.001, 0.0125), (0.05, 0.0045, 0.0128), (-0.30, 0.0035, 0.0110), (-0.52, 0.0008, 0.0080))], ICE_CORE, smooth=False))
    for i in range(9):
        sign = 1 if i % 2 else -1
        y = 0.09 - 0.066 * i
        size = rng.uniform(0.035, 0.060)
        parts.append(spike((sign * 0.012, y, 0), (sign * (0.018 + size * 0.55), y - size, rng.uniform(-0.008, 0.008)), 0.0075, ICE))
    for sign in (-1, 1):
        for reach, back, r in ((0.095, -0.050, 0.014), (0.080, 0.020, 0.011), (0.055, -0.070, 0.010)):
            parts.append(spike((sign * 0.008, 0.184, 0), (sign * reach, 0.184 + back, rng.uniform(-0.012, 0.012)), r, ICE))
    parts.append(c.ellipsoid("heart", (0, 0.184, 0), (0.017, 0.017, 0.017), ICE_CORE, 8, 5))
    parts += wrapped_grip(0.200, 0.306, 0.0125, 0.85, 8)
    parts.append(spike((0, 0.300, 0), (0, 0.375, 0), 0.017, ICE))
    return c.join("LightFrost", parts)


def light_moon():
    """月轮: a crescent wheel, for swords that circle."""
    parts, rings = [], []
    steps = 72
    for i in range(steps):
        a = 2 * math.pi * i / steps
        out = Vector((math.sin(a), -math.cos(a), 0))  # a = 0 is the leading side
        width = 0.030 + 0.075 * (0.5 + 0.5 * math.cos(a)) ** 1.4
        outer, middle, inner = 0.355, 0.355 - width * 0.42, 0.355 - width
        rings.append([out * outer, out * middle + Vector((0, 0, 0.0095)), out * inner, out * middle - Vector((0, 0, 0.0095))])
    verts = [v for ring in rings for v in ring]
    faces = [(4 * i + s, 4 * i + (s + 1) % 4, 4 * ((i + 1) % steps) + (s + 1) % 4, 4 * ((i + 1) % steps) + s) for i in range(steps) for s in range(4)]
    wheel = c.mesh_object("wheel", verts, faces, MOON, smooth=False)
    c.fix_normals(wheel)
    parts.append(wheel)
    for k in range(5):  # teeth sweep the same way round, so the spin reads
        a = 2 * math.pi * (k + 0.5) / 5
        out, side = Vector((math.sin(a), -math.cos(a), 0)), Vector((math.cos(a), math.sin(a), 0))
        parts.append(c.loft("tooth", [[out * 0.335 - side * 0.055, out * 0.350 + Vector((0, 0, 0.007)), out * 0.335 + side * 0.030, out * 0.350 - Vector((0, 0, 0.007))],
                                      [out * 0.420 + side * 0.080 + q for q in (Vector((0.0004, 0, 0)), Vector((0, 0, 0.0004)), Vector((-0.0004, 0, 0)), Vector((0, 0, -0.0004)))]], MOON, smooth=False))
    line = [(0.302 * math.sin(a), -0.302 * math.cos(a) - 0.012, 0.0105 * s) for s in (1,) for a in (math.radians(-100 + 5 * i) for i in range(41))]
    for face in (1, -1):
        parts.append(c.tube("line", [(x, y, z * face) for x, y, z in line], [0.0032] * len(line), RUNE, 6, (0, 0, 1)))
    bar = [(x, 0.10, 0) for x in (-0.315, -0.10, 0.10, 0.315)]
    parts.append(c.tube("bar", bar, [0.010, 0.013, 0.013, 0.010], GOLD, 12, (0, 0, 1), False))
    parts.append(c.tube("grip", [(-0.085, 0.10, 0), (0, 0.10, 0), (0.085, 0.10, 0)], [0.0165, 0.018, 0.0165], GRIP, 14, (0, 0, 1), False))
    return c.join("LightMoon", parts)


def light_shade():
    """游影: a dark serpentine blade."""
    sway = lambda y: 0.020 * math.sin((0.17 - y) * 21) * min(1, (0.17 - y) * 6)
    ys = [0.17 - 0.83 * i / 48 for i in range(49)]
    width = lambda y: 0.0175 * min(1, (y + 0.66) / 0.14) ** 0.8 + 0.0006
    rows = [lens(y, width(y), 0.0062 * min(1, (y + 0.66) / 0.10) + 0.0005, sway(y)) for y in ys]
    parts = [c.loft("blade", rows, SHADE, smooth=False)]
    for sign in (-1, 1):
        parts.append(c.tube("edge", [(sway(y) + sign * width(y), y, 0) for y in ys], [0.0022] * len(ys), SHADE_EDGE, 6, (0, 0, 1)))
        for reach, back in ((0.090, -0.060), (0.075, -0.015), (0.050, 0.020)):
            path = c.smooth_path([(0, 0.186, 0), (sign * reach * 0.6, 0.190 + back * 0.1, 0), (sign * reach, 0.186 + back, 0)], 4)
            parts.append(c.tube("wing", path, [(0.0075 * (1 - 0.92 * i / (len(path) - 1)), 0.0050 * (1 - 0.9 * i / (len(path) - 1))) for i in range(len(path))], SHADE, 8, (0, 1, 0)))
    parts.append(c.ellipsoid("eye", (0, 0.186, 0), (0.013, 0.008, 0.014), SHADE_EDGE, 14, 8))
    parts += wrapped_grip(0.200, 0.306, 0.0125, 0.8, 9)
    parts.append(c.ellipsoid("pommel", (0, 0.316, 0), (0.016, 0.016, 0.014), SHADE, 14, 8))
    return c.join("LightShade", parts + tassel(0.326, SHADE_EDGE, SHADE, 0.12))


def light_twin(name, blade_mat, line_mat, silk):
    """阴 / 阳: one shape in black and in white jade, made to be carried as a pair."""
    rows = [lens(y, w, h) for y, w, h in ((0.17, 0.0140, 0.0066), (0.05, 0.0150, 0.0064), (-0.15, 0.0185, 0.0060), (-0.34, 0.0250, 0.0056), (-0.46, 0.0255, 0.0050), (-0.56, 0.0180, 0.0040), (-0.63, 0.0070, 0.0024), (-0.66, 0.0008, 0.0006))]
    parts = [c.loft("blade", rows, blade_mat, smooth=False)]
    for face in (1, -1):
        path = [(0.0042 * math.sin(i * 0.55), 0.13 - 0.0155 * i, face * (0.0070 - 0.00005 * i)) for i in range(41)]
        parts.append(c.tube("line", path, [0.0018] * 41, line_mat, 6, (0, 0, 1)))
    disc = [[Vector((r * math.cos(a), 0.196 + r * math.sin(a), z)) for a in (2 * math.pi * i / 28 for i in range(28))] for r, z in ((0.002, 0.011), (0.036, 0.011), (0.040, 0.0), (0.036, -0.011), (0.002, -0.011))]
    parts.append(c.loft("disc", disc, blade_mat, False, False))
    parts.append(c.tube("disc_rim", [(0.040 * math.cos(a), 0.196 + 0.040 * math.sin(a), 0) for a in (2 * math.pi * i / 28 for i in range(29))], [0.0042] * 29, GOLD, 8, (0, 0, 1), False))
    for face in (1, -1):  # the fish curve
        curve = c.smooth_path([(0, 0.160, face * 0.0115), (0.017, 0.178, face * 0.0115), (0, 0.196, face * 0.0115), (-0.017, 0.214, face * 0.0115), (0, 0.232, face * 0.0115)], 5)
        parts.append(c.tube("curve", curve, [0.0030] * len(curve), line_mat, 6, (0, 0, 1)))
        parts.append(c.ellipsoid("dot", (0, 0.214, face * 0.0112), (0.0055, 0.0055, 0.0020), line_mat, 12, 6))
    parts += wrapped_grip(0.232, 0.325, 0.0125, 0.85, 8)
    parts.append(c.loft("pommel", [round_at(y, r, 16, 0.8) for y, r in ((0.322, 0.011), (0.330, 0.018), (0.342, 0.018), (0.350, 0.008))], blade_mat))
    return c.join(name, parts + tassel(0.348, silk))


def heavy_copper():
    """赤铜: a broad single-edged sabre with rings through its spine."""
    rows = []
    for y, edge, spine, h in ((0.205, -0.036, 0.034, 0.014), (0.10, -0.050, 0.044, 0.015), (-0.15, -0.070, 0.054, 0.015), (-0.42, -0.098, 0.062, 0.014), (-0.60, -0.112, 0.066, 0.013), (-0.70, -0.088, 0.070, 0.011), (-0.77, -0.020, 0.074, 0.008), (-0.80, 0.066, 0.078, 0.004)):
        w = spine - edge
        rows.append([Vector((edge + w * k, y, h * z)) for k, z in ((0, 0), (0.30, 0.62), (0.42, 1), (0.94, 1), (1, 0.6), (1, -0.6), (0.94, -1), (0.42, -1), (0.30, -0.62))])
    parts = [c.loft("blade", rows, COPPER, smooth=False)]
    for i in range(5):
        y = 0.03 - 0.135 * i
        x = 0.050 + 0.012 * i / 4
        ring_path = [(x + 0.014 + 0.026 * math.cos(a), y, 0.026 * math.sin(a)) for a in (2 * math.pi * k / 16 for k in range(17))]
        parts.append(c.tube("ring", ring_path, [0.0055] * 17, GOLD, 8, (0, 1, 0), False))
    for face in (1, -1):  # cloud scroll
        path = c.smooth_path([(0.010, 0.13, face * 0.0165), (0.020, 0.0, face * 0.0165), (0.002, -0.13, face * 0.0165), (0.022, -0.27, face * 0.0160), (0.002, -0.41, face * 0.0155), (0.024, -0.53, face * 0.0145), (0.004, -0.60, face * 0.0140)], 6)
        parts.append(c.tube("scroll", path, [0.0042] * len(path), RUNE, 6, (0, 0, 1)))
    parts.append(c.loft("guard", [round_at(y, r, 24, 0.55) for y, r in ((0.196, 0.040), (0.203, 0.078), (0.219, 0.082), (0.228, 0.050))], GOLD))
    parts += wrapped_grip(0.230, 0.470, 0.0200, 0.9, 12)
    parts.append(c.loft("pommel", [round_at(y, r, 16) for y, r in ((0.468, 0.018), (0.480, 0.030), (0.500, 0.030), (0.512, 0.014))], COPPER))
    for sign in (-1, 1):
        path = c.smooth_path([(0, 0.505, 0), (sign * 0.030, 0.540, 0.012), (sign * 0.020, 0.600, -0.010), (sign * 0.050, 0.660, 0.006)], 5)
        parts.append(c.ribbon("scarf", path, [Vector((0.010 + 0.010 * i / len(path), 0.004, 0)) for i in range(len(path))], SILK, 0.003))
    return c.join("HeavyCopper", parts)


def heavy_meteor():
    """陨星: a slab of fallen star, heaviest at the tip, light showing through its cracks."""
    outline = [(0.205, 0.040, 0.026), (0.10, 0.050, 0.032), (-0.08, 0.058, 0.034), (-0.28, 0.072, 0.040), (-0.46, 0.094, 0.050), (-0.60, 0.108, 0.056), (-0.71, 0.092, 0.050), (-0.775, 0.050, 0.030), (-0.80, 0.010, 0.008)]
    rows, steps = [], 40
    size_at = lambda y: next((tuple(p + (q - p) * (a[0] - y) / (a[0] - b[0]) for p, q in zip(a[1:], b[1:])) for a, b in zip(outline, outline[1:]) if y >= b[0]), outline[-1][1:])

    def skin(y, a, lift=0.0):
        w, h = size_at(y)
        p = Vector((math.cos(a) * w, y, math.sin(a) * h))
        n = noise.noise(p * 17) * 0.30 + noise.noise(p * 43) * 0.13
        return Vector((p.x * (1 + n) + math.cos(a) * lift, y, p.z * (1 + n) + math.sin(a) * lift))
    for i in range(steps + 1):
        y = 0.205 - 1.005 * i / steps
        rows.append([skin(y, 2 * math.pi * s / 18) for s in range(18)])
    parts = [c.loft("blade", rows, METEOR, smooth=False)]
    rng = random.Random(11)
    for face in (1, -1):
        for start, count in ((0.10, 15), (-0.30, 11), (-0.44, 9)):
            a, y, path = face * math.pi / 2 + rng.uniform(-0.5, 0.5), start, []
            for _ in range(count):
                path.append(skin(y, a, 0.0015))
                y -= rng.uniform(0.018, 0.034)
                a += rng.uniform(-0.34, 0.34)
                y = max(y, -0.75)
            parts.append(c.tube("crack", path, [0.0052 * (1 - 0.7 * i / count) for i in range(count)], METEOR_CRACK, 6, (0, 0, 1)))
    for y in (0.165, 0.045):
        parts.append(c.loft("band", [round_at(y + q, r, 20, 0.72) for q, r in ((0.016, 0.050), (0.012, 0.060), (-0.012, 0.062), (-0.016, 0.052))], IRON))
    parts.append(c.box("guard", (0, 0.215, 0), (0.170, 0.034, 0.052), IRON, 0.008))
    parts += wrapped_grip(0.232, 0.480, 0.0205, 1.0, 12)
    parts.append(c.ellipsoid("pommel", (0, 0.500, 0), (0.034, 0.030, 0.034), METEOR, 9, 6))
    return c.join("HeavyMeteor", parts)


def heavy_stele():
    """山碑: an inscribed standing stone on a handle."""
    parts = [c.box("slab", (0, -0.250, 0), (0.150, 0.86, 0.052), STELE, 0.010),
             c.box("cap", (0, -0.705, 0), (0.196, 0.070, 0.074), STELE, 0.012), c.box("crown", (0, -0.768, 0), (0.120, 0.064, 0.056), STELE, 0.014),
             c.box("foot", (0, 0.175, 0), (0.190, 0.070, 0.076), STELE, 0.012)]
    for face in (1, -1):
        for x in (-0.062, 0.062):
            parts.append(c.tube("border", [(x, 0.115, face * 0.0265), (x, -0.660, face * 0.0265)], [(0.0022, 0.0016)] * 2, GOLD, 6, (1, 0, 0)))
        for i in range(5):
            for x0, y0, x1, y1 in GLYPHS[i % len(GLYPHS)]:
                a = Vector((face * x0 * 0.074, -0.555 + 0.145 * i + y0 * 0.095, face * 0.0265))
                b = Vector((face * x1 * 0.074, -0.555 + 0.145 * i + y1 * 0.095, face * 0.0265))
                along_ = (b - a).normalized()
                parts.append(c.tube("glyph", [a - along_ * 0.003, b + along_ * 0.003], [(0.0046, 0.0022)] * 2, RUNE, 6, along_.cross(Vector((0, 0, 1)))))
    parts += wrapped_grip(0.210, 0.480, 0.0215, 1.0, 13)
    for y in (0.205, 0.482):
        parts.append(c.loft("collar", [round_at(y + q, r, 16) for q, r in ((-0.012, 0.022), (-0.008, 0.032), (0.012, 0.032), (0.018, 0.020))], IRON))
    return c.join("HeavyStele", parts)


LOOKS = {
    "LightBamboo": light_bamboo, "LightFrost": light_frost, "LightMoon": light_moon, "LightShade": light_shade,
    "LightYin": lambda: light_twin("LightYin", BLACK_JADE, WHITE_JADE, SILK_PALE), "LightYang": lambda: light_twin("LightYang", WHITE_JADE, BLACK_JADE, SILK),
    "HeavyCopper": heavy_copper, "HeavyMeteor": heavy_meteor, "HeavyStele": heavy_stele,
}

if __name__ == "__main__":
    args = [os.path.abspath(a) for a in sys.argv[sys.argv.index("--") + 1:]]
    os.makedirs(os.path.join(args[0], "Looks"), exist_ok=True)
    built = {"LightSword": light_sword(), "HeavySword": heavy_sword(), **{name: make() for name, make in LOOKS.items()}}
    for name, obj in built.items():
        ys = [v.co.y for v in obj.data.vertices]
        print("SWORD", name, sum(len(p.vertices) - 2 for p in obj.data.polygons), "triangles, y %.3f to %.3f" % (min(ys), max(ys)))
        c.export_fbx(os.path.join(args[0], "Looks" if name in LOOKS else "", name + ".fbx"), [obj])
    if len(args) > 1:
        os.makedirs(args[1], exist_ok=True)
        for i, obj in enumerate(built.values()):
            obj.location.x = i * 0.32 + (0.22 if i > 3 else 0) + (0.24 if i > 4 else 0)
        c.render(os.path.join(args[1], "looks.png"), (2.0, -1.2, 5.2), (2.0, -0.08, 0), (1900, 760), 48)
