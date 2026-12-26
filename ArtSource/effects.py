"""Draws the effect textures and builds the effect meshes.

Run: Blender --background --factory-startup --python ArtSource/effects.py -- <effects_dir> <models_dir> [preview_dir]
Textures are white with the shape in alpha, so the game can tint them with a side's qi colour.
TalismanPaper is the exception: it is opaque and in colour.
"""
import math
import os
import random
import struct
import sys
import zlib

import bpy
import numpy as np
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import common as c

args = [os.path.abspath(a) for a in sys.argv[sys.argv.index("--") + 1:]]
TEXTURES, MODELS = os.path.join(args[0], "Textures"), args[1]
PREVIEW = args[2] if len(args) > 2 else None
for folder in filter(None, (TEXTURES, MODELS, PREVIEW)):
    os.makedirs(folder, exist_ok=True)
rng = np.random.default_rng(5)


# Drawing helpers ------------------------------------------------------------
def save(name, alpha=None, rgb=None):
    alpha = np.ones(rgb.shape[:2]) if alpha is None else np.clip(alpha, 0, 1)
    rgb = np.ones((*alpha.shape, 3)) if rgb is None else np.clip(rgb, 0, 1)
    pixels = (np.dstack([rgb, alpha]) * 255 + 0.5).astype(np.uint8)
    height, width = alpha.shape
    rows = b"".join(b"\0" + pixels[y].tobytes() for y in range(height))
    chunk = lambda kind, data: struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))
    with open(os.path.join(TEXTURES, name + ".png"), "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(rows, 9)) + chunk(b"IEND", b""))


def grid(width, height):
    """x to the right and y up, both -1..1 at pixel centres."""
    x = (np.arange(width) + 0.5) / width * 2 - 1
    y = 1 - (np.arange(height) + 0.5) / height * 2
    return np.meshgrid(x, y)


def smooth(x, lo, hi):
    t = np.clip((x - lo) / (hi - lo), 0, 1)
    return t * t * (3 - 2 * t)


def tiling_noise(width, height, cells_x, cells_y, octaves=4):
    """Value noise that repeats at the edges, 0..1."""
    total, weight, amount = np.zeros((height, width)), 0, 1.0
    for _ in range(octaves):
        lattice = rng.random((cells_y, cells_x))
        fx, fy = np.arange(width) / width * cells_x, np.arange(height) / height * cells_y
        x0, y0 = fx.astype(int), fy.astype(int)
        tx, ty = fx - x0, fy - y0
        tx, ty = (tx * tx * (3 - 2 * tx))[None, :], (ty * ty * (3 - 2 * ty))[:, None]
        x1, y1 = (x0 + 1) % cells_x, (y0 + 1) % cells_y
        a, b = lattice[np.ix_(y0, x0)], lattice[np.ix_(y0, x1)]
        d, e = lattice[np.ix_(y1, x0)], lattice[np.ix_(y1, x1)]
        total += amount * ((a * (1 - tx) + b * tx) * (1 - ty) + (d * (1 - tx) + e * tx) * ty)
        weight, amount, cells_x, cells_y = weight + amount, amount / 2, cells_x * 2, cells_y * 2
    return total / weight


def stroke(field, x, y, points, widths, curved=True):
    """Lower `field` to the distance from a brush stroke's edge (negative inside)."""
    points = [Vector((p[0], p[1], 0)) for p in points]
    if curved and len(points) > 2:
        points = c.smooth_path(points, 8)
    count = len(points) - 1
    width_at = lambda i: np.interp(i / count, np.linspace(0, 1, len(widths)), widths)
    for i in range(count):
        a, b = points[i], points[i + 1]
        dx, dy = b.x - a.x, b.y - a.y
        t = np.clip(((x - a.x) * dx + (y - a.y) * dy) / max(dx * dx + dy * dy, 1e-12), 0, 1)
        np.minimum(field, np.hypot(x - a.x - t * dx, y - a.y - t * dy) - (width_at(i) * (1 - t) + width_at(i + 1) * t), out=field)


# Textures -------------------------------------------------------------------
def glow():
    x, y = grid(256, 256)
    r = np.hypot(x, y)
    save("Glow", (np.exp(-(r / 0.13) ** 2) * 0.7 + np.exp(-(r / 0.42) ** 2) * 0.45) * smooth(1 - r, 0, 0.25))


def spark():
    x, y = grid(64, 256)
    taper = np.clip(1 - np.abs(y) ** 1.6, 0, 1)
    save("Spark", np.exp(-(x / (0.10 + 0.22 * taper)) ** 2) * taper * smooth(1 - np.abs(x), 0, 0.2))


def sword_trail():
    """u = 0 at the sword, 1 at the tail; v across."""
    x, y = grid(1024, 128)
    u = (x + 1) / 2
    wisps = tiling_noise(1024, 128, 6, 8)
    core = np.exp(-(y / (0.10 * (1 - u) + 0.02)) ** 2)
    veil = np.exp(-(y / 0.45) ** 2) * smooth(wisps + 0.28 * (1 - u), 0.42, 0.78)
    save("SwordTrail", (core + 0.75 * veil) * (1 - u) ** 0.8 * smooth(u, 0, 0.015) * smooth(1 - np.abs(y), 0, 0.3))


def mist():
    """Four different puffs in a 2 x 2 sheet."""
    cells = []
    for _ in range(4):
        x, y = grid(256, 256)
        n, m = tiling_noise(256, 256, 3, 3, 5), tiling_noise(256, 256, 4, 4, 5)
        r = np.hypot(x + (n - 0.5) * 0.7, y * 1.25 + (m - 0.5) * 0.7)
        cells.append(smooth(0.86 - r, 0, 0.75) * (0.35 + 0.9 * smooth(n * 0.6 + m * 0.4, 0.3, 0.75)) * smooth(1 - np.hypot(x, y), 0, 0.2))
    save("Mist", np.vstack([np.hstack(cells[:2]), np.hstack(cells[2:])]))


def shockwave():
    x, y = grid(512, 512)
    r, a = np.hypot(x, y), np.arctan2(y, x) / (2 * math.pi) % 1
    n = tiling_noise(512, 512, 24, 4)
    streaks = n[(np.clip(r, 0, 0.999) * 511).astype(int), (a * 511).astype(int)]
    edge = 0.86 + 0.03 * (streaks - 0.5)
    ring = np.exp(-((r - edge) / 0.022) ** 2)
    wake = smooth(r, 0.35, 0.86) * (r < edge) * smooth(streaks, 0.35, 0.8) * 0.6
    save("Shockwave", ring + wake)


TRIGRAMS = ("111", "011", "010", "001", "000", "100", "101", "110")  # clockwise from the top, inner line first


def ward():
    """The ward that flares up where a guard holds: the eight trigrams round a heart of tortoise shell, broken towards the rim."""
    x, y = grid(512, 512)
    r, size = np.hypot(x, y), 0.20
    best, second, cell = np.full(x.shape, 9.0), np.full(x.shape, 9.0), np.zeros(x.shape)
    for row in range(-8, 9):
        for column in range(-8, 9):
            cx, cy = (column + 0.5 * (row % 2)) * size, row * size * 0.866
            d = np.hypot(x - cx, y - cy)
            nearer = d < best
            second = np.where(nearer, best, np.minimum(second, d))
            best = np.where(nearer, d, best)
            cell = np.where(nearer, (math.sin(cx * 91.7 + cy * 47.3) * 43758.5) % 1, cell)
    shell = np.exp(-((second - best) / 0.014) ** 2) * smooth(0.62 - r + 0.40 * (cell - 0.5), 0, 0.30)
    field = np.full(x.shape, 9.0)
    for radius, width in ((0.93, 0.010), (0.665, 0.004)):
        np.minimum(field, np.abs(r - radius) - width, out=field)
    for i, lines in enumerate(TRIGRAMS):
        t = 2 * math.pi * i / 8
        out, side = np.array((math.sin(t), math.cos(t))), np.array((math.cos(t), -math.sin(t)))
        for k, line in enumerate(lines):
            for s0, s1 in (((-0.13, 0.13),) if line == "1" else ((-0.13, -0.03), (0.03, 0.13))):
                centre = out * (0.735 + 0.062 * k)
                stroke(field, x, y, (centre + side * s0, centre + side * s1), (0.015, 0.015), False)
    line = smooth(-field, -0.004, 0.004) + 0.22 * np.exp(-np.clip(field, 0, None) / 0.02) * (r < 0.99)
    save("Ward", np.maximum(line, 0.8 * shell) + 0.10 * np.exp(-(r / 0.4) ** 2))


def spell_circle():
    x, y = grid(1024, 1024)
    r, a = np.hypot(x, y), np.arctan2(x, y)  # clockwise from the top
    field = np.full(x.shape, 9.0)
    for radius, width in ((0.95, 0.007), (0.90, 0.003), (0.66, 0.005), (0.62, 0.002), (0.30, 0.005)):
        np.minimum(field, np.abs(r - radius) - width, out=field)
    ticks = np.abs((a * 72 / (2 * math.pi) + 0.5) % 1 - 0.5) * 2 * math.pi / 72 * r
    np.minimum(field, np.maximum(ticks - 0.0022, np.abs(r - 0.922) - 0.014), out=field)
    for k in range(2):  # two crossed squares
        corners = [(0.62 * math.sin(math.pi / 4 * k + math.pi / 2 * i), 0.62 * math.cos(math.pi / 4 * k + math.pi / 2 * i)) for i in range(5)]
        for p, q in zip(corners, corners[1:]):
            stroke(field, x, y, (p, q), (0.0028, 0.0028), False)
    for i, lines in enumerate(TRIGRAMS):
        t = 2 * math.pi * i / 8
        out, side = np.array((math.sin(t), math.cos(t))), np.array((math.cos(t), -math.sin(t)))
        for k, line in enumerate(lines):
            for s0, s1 in (((-0.075, 0.075),) if line == "1" else ((-0.075, -0.018), (0.018, 0.075))):
                centre = out * (0.725 + 0.050 * k)
                stroke(field, x, y, (centre + side * s0, centre + side * s1), (0.0095, 0.0095), False)
    # Yin-yang heart
    s = np.where(y > 0, np.hypot(x, y - 0.125) - 0.125, 0.125 - np.hypot(x, y + 0.125))
    half = np.where(np.abs(y) < 0.25, np.where(x * 1.0 > 0, np.where(y > 0, 1, np.sign(np.hypot(x, y + 0.125) - 0.125)), np.where(y > 0, np.sign(0.125 - np.hypot(x, y - 0.125)), -1)), 0)
    heart = smooth(0.25 - r, -0.002, 0.002) * (half > 0)
    heart = np.where(np.hypot(x, y - 0.125) < 0.034, 0, heart)
    heart = np.where(np.hypot(x, y + 0.125) < 0.034, 1, heart)
    np.minimum(field, np.abs(r - 0.25) - 0.0025, out=field)
    line = smooth(-field, -0.0016, 0.0016)
    halo = np.exp(-np.clip(field, 0, None) / 0.012) * 0.30
    save("SpellCircle", np.maximum(line, heart * 0.55) + halo * (r < 0.99))


def storm_head(ink, x, y):
    """The seal of thunder under a rain radical: the standard slip."""
    stroke(ink, x, y, ((-0.23, 0.72), (0, 0.735), (0.23, 0.715)), (0.010, 0.016, 0.011))
    stroke(ink, x, y, ((-0.23, 0.72), (-0.25, 0.64), (-0.235, 0.58)), (0.010, 0.013, 0.004))
    stroke(ink, x, y, ((0.23, 0.715), (0.25, 0.65), (0.20, 0.60)), (0.011, 0.014, 0.004))
    stroke(ink, x, y, ((0, 0.78), (0, 0.50)), (0.012, 0.012), False)
    for px, py in ((-0.12, 0.655), (-0.12, 0.590), (0.12, 0.655), (0.12, 0.590)):
        stroke(ink, x, y, ((px - 0.030, py + 0.012), (px + 0.028, py - 0.010)), (0.008, 0.012), False)
    stroke(ink, x, y, ((-0.19, 0.49), (0.19, 0.50)), (0.012, 0.012), False)


def wind_head(ink, x, y):
    for px, py, size in ((-0.02, 0.63, 0.21), (0.10, 0.55, 0.11)):  # curling gusts
        path = [(px + size * (1 - 0.80 * t) * math.cos(0.6 + 8.4 * t), py + size * 0.72 * (1 - 0.80 * t) * math.sin(0.6 + 8.4 * t)) for t in (q / 14 for q in range(15))]
        stroke(ink, x, y, path, (0.006, 0.017, 0.012, 0.005))
    stroke(ink, x, y, ((-0.25, 0.50), (-0.08, 0.46), (0.08, 0.51), (0.25, 0.46)), (0.004, 0.014, 0.012, 0.004))


def guard_head(ink, x, y):
    for half, w in ((0.21, 0.014), (0.145, 0.009)):  # a turtle shell
        corners = [(half * math.sin(math.pi / 3 * q), 0.62 + half * 0.78 * math.cos(math.pi / 3 * q)) for q in range(7)]
        for a, b in zip(corners, corners[1:]):
            stroke(ink, x, y, (a, b), (w, w), False)
    for q in range(6):
        a = math.pi / 3 * q
        stroke(ink, x, y, ((0.145 * math.sin(a), 0.62 + 0.113 * math.cos(a)), (0.21 * math.sin(a), 0.62 + 0.164 * math.cos(a))), (0.009, 0.009), False)
    for py in (0.665, 0.62, 0.575):
        stroke(ink, x, y, ((-0.070, py), (0.070, py)), (0.011, 0.011), False)


def fire_head(ink, x, y):
    stroke(ink, x, y, ((0.02, 0.80), (0.00, 0.68), (-0.08, 0.57), (-0.21, 0.49)), (0.005, 0.017, 0.016, 0.004))
    stroke(ink, x, y, ((0.00, 0.67), (0.08, 0.57), (0.22, 0.48)), (0.012, 0.018, 0.005))
    stroke(ink, x, y, ((-0.17, 0.74), (-0.12, 0.68), (-0.16, 0.61)), (0.004, 0.016, 0.006))
    stroke(ink, x, y, ((0.18, 0.76), (0.12, 0.69), (0.15, 0.62)), (0.004, 0.016, 0.006))


def shadow_head(ink, x, y):
    for side in (-1, 1):  # two crescents back to back
        stroke(ink, x, y, [(side * (0.035 + 0.165 * math.sin(math.pi * t)), 0.76 - 0.27 * t) for t in (q / 8 for q in range(9))], (0.004, 0.024, 0.004))
    stroke(ink, x, y, ((0, 0.75), (0, 0.50)), (0.006, 0.014), False)
    for py in (0.68, 0.59):
        stroke(ink, x, y, ((-0.040, py), (0.040, py)), (0.009, 0.009), False)


def talisman(suffix="", head=storm_head, paper=(0.90, 0.72, 0.30), pigment=(0.68, 0.09, 0.05)):
    """Paper with a charm. TalismanInk is the charm alone, for the glow when it fires."""
    width, height = 384, 1024
    x, y = grid(width, height)
    x = x * width / height  # same units both ways: x runs -0.375..0.375
    ink = np.full(x.shape, 9.0)
    for px in (-0.13, 0, 0.13):  # three marks for the Three Pure Ones
        stroke(ink, x, y, ((px - 0.030, 0.86), (px - 0.010, 0.82), (px + 0.045, 0.90)), (0.006, 0.013, 0.004))
    head(ink, x, y)
    for side in (-1, 1):  # boxed heart with coils either side
        stroke(ink, x, y, ((side * 0.12, 0.42), (side * 0.12, 0.18)), (0.011, 0.011), False)
        stroke(ink, x, y, ((side * 0.12, 0.10), (side * 0.25, 0.04), (side * 0.27, -0.10), (side * 0.17, -0.16), (side * 0.11, -0.08), (side * 0.18, -0.03)), (0.010, 0.013, 0.012, 0.005))
        stroke(ink, x, y, ((side * 0.02, -0.20), (side * 0.16, -0.27), (side * 0.24, -0.40), (side * 0.13, -0.48), (side * 0.03, -0.42)), (0.010, 0.014, 0.012, 0.004))
    for py in (0.42, 0.30, 0.18):
        stroke(ink, x, y, ((-0.12, py), (0.12, py)), (0.011, 0.011), False)
    stroke(ink, x, y, ((0, 0.50), (0, 0.12), (0.03, -0.02), (-0.03, -0.14), (0.03, -0.26), (-0.03, -0.38), (0.02, -0.52), (0, -0.70), (0.00, -0.80)), (0.011, 0.012, 0.014, 0.012, 0.003))
    stroke(ink, x, y, ((-0.20, -0.58), (-0.08, -0.64), (0.10, -0.57), (0.21, -0.62)), (0.005, 0.014, 0.012, 0.004))
    stroke(ink, x, y, ((-0.14, -0.72), (0, -0.70), (0.15, -0.73)), (0.005, 0.013, 0.005))
    fibre = tiling_noise(width, height, 24, 32, 4)
    dry = tiling_noise(width, height, 60, 8, 3)
    charm = smooth(-ink + (fibre - 0.5) * 0.008, -0.002, 0.003)
    border = np.minimum(0.375 - np.abs(x), 1 - np.abs(y))
    frame = smooth(0.0045 - np.abs(border - 0.035), -0.0015, 0.0015)
    paper = np.array(paper) * (0.88 + 0.20 * fibre)[..., None]
    paper = paper * (1 - 0.35 * smooth(0.05 - border + (fibre - 0.5) * 0.05, 0, 0.05))[..., None]
    red = np.array(pigment)
    cover = (np.maximum(charm * (0.80 + 0.35 * smooth(dry, 0.2, 0.6)), frame * 0.75)).clip(0, 1)[..., None]
    save("TalismanPaper" + suffix, rgb=paper * (1 - cover) + red * cover)
    save("TalismanInk" + suffix, np.maximum(charm, frame * 0.7) + 0.35 * np.exp(-np.clip(ink, 0, None) / 0.014) * smooth(border, 0, 0.03))


def four(draw):
    """Four variations of a picture in a 2 x 2 sheet."""
    cells = [draw(*grid(256, 256)) for _ in range(4)]
    return np.vstack([np.hstack(cells[:2]), np.hstack(cells[2:])])


def flame():
    """Tongues of fire, pointing up."""
    def one(x, y):
        n, m = tiling_noise(256, 256, 4, 3, 4), tiling_noise(256, 256, 7, 5, 4)
        up = (y + 0.85) / 1.75
        sway = (n - 0.5) * 1.1 * np.clip(up, 0, 1)
        half = 0.52 * np.clip(up + 0.10, 0, 1) ** 0.45 * np.clip(1 - up, 0, 1) ** 0.85
        body = smooth(half - np.abs(x + sway) + (m - 0.5) * 0.22, 0, 0.20)
        hollow = 1 - 0.55 * smooth(m, 0.45, 0.75) * smooth(up, 0.25, 0.8)
        return body * hollow * smooth(1 - np.abs(x), 0, 0.15) * smooth(1 - np.abs(y), 0, 0.10)
    save("Flame", four(one))


def bolt():
    """Forked lightning from the bottom to the top of each cell."""
    def one(x, y):
        field = np.full(x.shape, 9.0)
        def fork(px, py, tilt, reach, width, depth):
            points = [(px, py)]
            steps = max(3, int(reach / 0.16))
            for q in range(steps):
                px += tilt * reach / steps + rng.uniform(-0.11, 0.11)
                py += reach / steps
                points.append((px, py))
            stroke(field, x, y, points, (width, width * 0.25), False)
            if depth:
                for start in rng.choice(np.arange(1, steps), 2, replace=False):
                    fork(*points[start], rng.choice((-1, 1)) * rng.uniform(0.5, 1.1), reach * rng.uniform(0.30, 0.5), width * 0.6, depth - 1)
        fork(0.0, -0.92, 0.0, 1.84, 0.022, 2)
        d = np.clip(field, 0, None)
        return (smooth(-field, -0.012, 0.004) + 0.34 * np.exp(-d / 0.03) + 0.07 * np.exp(-d / 0.10)) * smooth(1 - np.abs(x), 0, 0.35) * smooth(1 - np.abs(y), 0, 0.20)
    save("Bolt", four(one))


def swoosh():
    """Three gusts chasing each other round a ring."""
    x, y = grid(512, 512)
    r, a = np.hypot(x, y), np.arctan2(y, x) / (2 * math.pi) % 1
    n = tiling_noise(512, 512, 14, 5)
    streaks = n[(np.clip(r, 0, 0.999) * 511).astype(int), (a * 511).astype(int)]
    total = np.zeros(x.shape)
    for k, (radius, width, sweep) in enumerate(((0.80, 0.110, 0.62), (0.58, 0.085, 0.70), (0.36, 0.060, 0.74))):
        t = (a - k * 0.36) % 1 / sweep
        inside = (t < 1) * np.clip(t, 0, 1) ** 1.3 * smooth(1 - t, 0, 0.10)
        across = (r - radius - 0.05 * t) / (width * (0.35 + 0.65 * np.clip(t, 0, 1)))
        total = np.maximum(total, inside * np.exp(-across ** 2) * (0.35 + 0.9 * smooth(streaks, 0.35, 0.7)))
    save("Swoosh", total * smooth(1 - r, 0, 0.06))


def frost():
    """A six-armed ice crystal."""
    x, y = grid(512, 512)
    a = (np.arctan2(x, y) + math.pi / 6) % (math.pi / 3) - math.pi / 6
    r = np.hypot(x, y)
    u, v = np.abs(r * np.sin(a)), r * np.cos(a)  # one arm along v, mirrored
    field = np.full(x.shape, 9.0)
    stroke(field, u, v, ((0, 0), (0, 0.92)), (0.016, 0.006), False)
    for at, reach in ((0.24, 0.13), (0.42, 0.21), (0.60, 0.17), (0.76, 0.09)):
        stroke(field, u, v, ((0, at), (reach * 0.80, at + reach * 0.62)), (0.011, 0.004), False)
    stroke(field, u, v, ((0, 0.30), (0.173, 0.0)), (0.008, 0.008), False)
    save("Frost", smooth(-field, -0.004, 0.004) + 0.35 * np.exp(-np.clip(field, 0, None) / 0.030) * smooth(1 - r, 0, 0.1))


for draw in (glow, spark, sword_trail, mist, shockwave, spell_circle, talisman):
    draw()
talisman("Wind", wind_head, (0.78, 0.86, 0.76), (0.10, 0.34, 0.27))
talisman("Guard", guard_head, (0.42, 0.52, 0.64), (0.95, 0.86, 0.55))
talisman("Fire", fire_head, (0.70, 0.13, 0.09), (0.98, 0.82, 0.38))
talisman("Shadow", shadow_head, (0.11, 0.10, 0.15), (0.86, 0.84, 0.94))
def soft():
    """A glow without a bright centre: several in a row blend into one even halo."""
    x, y = grid(128, 128)
    r = np.hypot(x, y)
    save("Soft", 0.24 * np.exp(-(r / 0.48) ** 2) * smooth(1 - r, 0, 0.35))


def marker(name, field):
    """A screen marker from a distance field: white inside, with a dark rim so it also shows on a pale background."""
    inside = smooth(-field, -0.012, 0.012)
    rim = 0.75 * np.exp(-(np.clip(field, 0, None) / 0.055) ** 2)
    save(name, np.maximum(inside, rim), np.repeat(inside[..., None], 3, axis=2))


def threat_arrow():
    """Points up: a sword tip on a short arc of a circle around the crosshair."""
    x, y = grid(256, 256)
    side = np.abs(x)
    tip = np.maximum((side - 0.30 * (0.80 - y)) * 0.95, 0.02 - y)
    r = np.hypot(x, y + 2.0)
    arc = np.maximum(np.abs(r - 1.86) - 0.06 * np.clip(1 - (side / 0.86) ** 2, 0, 1), side - 0.80)
    marker("ThreatArrow", np.minimum(tip, arc))


def threat_ring():
    """A thin ring with four marks pointing inward."""
    x, y = grid(256, 256)
    r = np.hypot(x, y)
    marks = np.maximum(np.minimum(np.abs(x), np.abs(y)) - 0.045, np.abs(r - 0.70) - 0.13)
    marker("ThreatRing", np.minimum(np.abs(r - 0.82) - 0.030, marks))


def ferns():
    """Ice flowers as they grow on a window, for the wall of a cold field. Repeats at the edges."""
    size, fine = 1024, np.zeros((1024, 1024))
    line = random.Random(11)

    def twig(px, py, qx, qy, wide):
        reach = 7
        x0, x1 = int(min(px, qx)) - reach, int(max(px, qx)) + reach + 1
        y0, y1 = int(min(py, qy)) - reach, int(max(py, qy)) + reach + 1
        x, y = np.meshgrid(np.arange(x0, x1), np.arange(y0, y1))
        dx, dy = qx - px, qy - py
        t = np.clip(((x - px) * dx + (y - py) * dy) / max(dx * dx + dy * dy, 1e-9), 0, 1)
        d = np.hypot(x - px - t * dx, y - py - t * dy) - wide * (1 - 0.7 * t)
        at = np.ix_(np.arange(y0, y1) % size, np.arange(x0, x1) % size)
        fine[at] = np.maximum(fine[at], np.maximum(smooth(-d, -0.8, 0.8), 0.30 * np.exp(-np.clip(d, 0, None) / 2.2)))

    def branch(x, y, way, length, wide, depth, bend):
        steps = max(3, int(length / 13))
        for i in range(steps):
            t = i / steps
            nx, ny = x + math.cos(way) * length / steps, y + math.sin(way) * length / steps
            twig(x, y, nx, ny, wide * (1 - 0.6 * t))
            if depth and i:
                for side in (-1, 1):
                    branch(nx, ny, way + side * 1.05, length * 0.42 * (1 - t) * line.uniform(0.7, 1.15) + 5, wide * 0.6, depth - 1, 0)
            x, y, way = nx, ny, way + bend

    for i in range(26):
        x, y, turn = line.uniform(0, size), line.uniform(0, size), line.uniform(0, 6.28)
        for k in range(line.choice((2, 3, 3))):
            branch(x, y, turn + k * 2.09 + line.uniform(-0.3, 0.3), line.uniform(130, 270), 2.3, 2, line.uniform(-0.05, 0.05))
    save("FieldFrost", fine)


def plates():
    """The wall of a guarding field, unrolled from a ball: tortoise shell. Alpha the seams, red a different grey for each plate, green the way to its middle."""
    golden = (1 + 5 ** 0.5) / 2
    corners = [np.array(v, float) / math.hypot(1, golden) for a in (-1, 1) for b in (-golden, golden) for v in ((0, a, b), (a, b, 0), (b, 0, a))]
    side = min(np.linalg.norm(p - q) for p in corners for q in corners if p is not q)
    near = lambda p, q: abs(np.linalg.norm(p - q) - side) < 1e-6
    middles = []
    for i, a in enumerate(corners):
        for j, b in enumerate(corners[:i]):
            for k, d in enumerate(corners[:j]):
                if near(a, b) and near(b, d) and near(a, d):
                    for u in range(5):
                        for v in range(5 - u):
                            p = (a * u + b * v + d * (4 - u - v)) / 4
                            middles.append(tuple(np.round(p / np.linalg.norm(p), 6)))
    middles = np.array(sorted(set(middles)))
    x, y = grid(1024, 512)
    polar, turn = (1 - y) / 2 * math.pi, (x + 1) * math.pi
    n = np.dstack([np.sin(polar) * np.cos(turn), np.cos(polar), np.sin(polar) * np.sin(turn)])
    angle = np.arccos(np.clip(n @ middles.T, -1, 1))
    order = np.argsort(angle, axis=2)[..., :2]
    best, second = np.take_along_axis(angle, order[..., :1], 2)[..., 0], np.take_along_axis(angle, order[..., 1:], 2)[..., 0]
    grey = (np.sin(order[..., 0] * 78.233) * 43758.5) % 1
    gap = second - best
    save("FieldPlates", np.exp(-(gap / 0.016) ** 2) + 0.45 * np.exp(-((gap - 0.075) / 0.010) ** 2), np.dstack([grey, np.clip(1 - best / 0.22, 0, 1), grey * 0]))


def seals():
    """What a field stands on, one drawing for each thing it can do: cold, weight, wind / whirl, pull, push / guard, and one that is only a ring."""
    x, y = grid(512, 512)
    r, a = np.hypot(x, y), np.arctan2(x, y)

    def drawing(kind):
        field = np.full(x.shape, 9.0)
        def ring(radius, wide): np.minimum(field, np.abs(r - radius) - wide, out=field)
        def round_(count, draw):
            for i in range(count):
                t = 2 * math.pi * i / count
                out, side = np.array((math.sin(t), math.cos(t))), np.array((math.cos(t), -math.sin(t)))
                draw(lambda u, v: tuple(out * v + side * u))
        def pen(points, *widths, curved=True): stroke(field, x, y, points, widths, curved)
        ring(0.955, 0.010); ring(0.80, 0.004)
        for i, lines in enumerate(TRIGRAMS):
            t = 2 * math.pi * i / 8
            out, side = np.array((math.sin(t), math.cos(t))), np.array((math.cos(t), -math.sin(t)))
            for k, line in enumerate(lines):
                for s0, s1 in (((-0.10, 0.10),) if line == "1" else ((-0.10, -0.022), (0.022, 0.10))):
                    centre = out * (0.838 + 0.036 * k)
                    pen((centre + side * s0, centre + side * s1), 0.009, 0.009, curved=False)
        if kind == "cold":
            def arm(at):
                pen((at(0, 0.06), at(0, 0.74)), 0.014, 0.005, curved=False)
                for v, reach in ((0.22, 0.12), (0.38, 0.18), (0.54, 0.13)):
                    for s in (-1, 1): pen((at(0, v), at(s * reach * 0.85, v + reach * 0.6)), 0.010, 0.004, curved=False)
            round_(6, arm)
        elif kind == "weight":
            for half, wide in ((0.54, 0.012), (0.13, 0.008)):       # the round heaven inside the square earth, as on an old coin
                np.minimum(field, np.abs(np.maximum(np.abs(x), np.abs(y)) - half) - wide, out=field)
            ring(0.42, 0.009); ring(0.33, 0.004)
            round_(4, lambda at: pen((at(-0.09, 0.71), at(0, 0.62), at(0.09, 0.71)), 0.010, 0.014, 0.010, curved=False))
        elif kind == "wind":
            for s in (-0.42, -0.14, 0.14, 0.42):
                pen([(s + 0.05 * math.sin(6 * v + s * 9), v) for v in np.linspace(-0.60, 0.52, 9) * math.sqrt(1 - s * s)], 0.003, 0.016, 0.012, 0.004)
                top = 0.52 * math.sqrt(1 - s * s)
                pen(((s - 0.09, top - 0.05), (s + 0.05 * math.sin(6 * top + s * 9), top + 0.09), (s + 0.09, top - 0.05)), 0.003, 0.014, 0.003, curved=False)
        elif kind == "whirl":
            round_(5, lambda at: pen([(math.sin(t0) * q, math.cos(t0) * q) for q, t0 in ((0.12 + 0.62 * u, math.atan2(*at(0, 1)) + 2.6 * u) for u in np.linspace(0, 1, 12))], 0.003, 0.022, 0.018, 0.003))
        elif kind in ("pull", "push"):
            s = 1 if kind == "push" else -1
            for v, wide in ((0.22, 0.05), (0.42, 0.085), (0.62, 0.12)):
                round_(8, lambda at: pen((at(-wide, v - s * 0.05), at(0, v + s * 0.05), at(wide, v - s * 0.05)), 0.003, 0.015, 0.003, curved=False))
            ring(0.09, 0.012)
        elif kind == "guard":
            q, h = 0.20, 0.20 * math.sqrt(3) / 2
            for i in range(-4, 5):
                for j in range(-4, 5):
                    cx, cy = 1.5 * q * i, 2 * h * (j + 0.5 * (i % 2))
                    if math.hypot(cx, cy) < 0.60:
                        for k in range(6):
                            t0, t1 = k * math.pi / 3, (k + 1) * math.pi / 3
                            pen(((cx + q * math.cos(t0), cy + q * math.sin(t0)), (cx + q * math.cos(t1), cy + q * math.sin(t1))), 0.007, 0.007, curved=False)
        return smooth(-field, -0.004, 0.004) + 0.20 * np.exp(-np.clip(field, 0, None) / 0.022) * (r < 0.995)

    draw = [drawing(kind) for kind in ("cold", "weight", "wind", "whirl", "pull", "push", "guard", "none")]
    save("FieldSeals", np.vstack([np.hstack(draw[:4]), np.hstack(draw[4:])]))


for draw in (flame, bolt, swoosh, frost, soft, threat_arrow, threat_ring, ward, ferns, plates, seals):
    draw()


# Meshes ---------------------------------------------------------------------
def sheet(name, rows, mat):
    """Quad grid from rows of points. u runs along each row, v along the rows."""
    count = len(rows[0])
    verts = [v for row in rows for v in row]
    faces = [(r * count + s, r * count + s + 1, (r + 1) * count + s + 1, (r + 1) * count + s) for r in range(len(rows) - 1) for s in range(count - 1)]
    obj = c.mesh_object(name, verts, faces, mat)
    layer = obj.data.uv_layers.new(name="UVMap")
    for loop in obj.data.loops:
        layer.data[loop.index].uv = ((loop.vertex_index % count) / (count - 1), (loop.vertex_index // count) / (len(rows) - 1))
    return obj


c.reset_scene()


def talisman_mesh():
    """9 x 24 cm slip, gently curled, upright, its face toward -Y (+Z in Unity)."""
    rows = []
    for r in range(13):
        t = r / 12
        rows.append([Vector(((s / 4 - 0.5) * 0.09, 0.012 * math.sin(math.pi * 1.3 * t) + 0.006 * (s / 2 - 1) ** 2, (t - 0.5) * 0.24)) for s in range(5)])
    return sheet("Talisman", rows, c.material("TalismanPaper", (0.90, 0.72, 0.30), 0.9))


def swirl_mesh():
    """Three qi ribbons winding round a sphere of radius 1; scale it to the spell body's radius."""
    mat = c.material("Swirl", (0.6, 0.95, 1.0), 0.5, 0, 2.0)
    parts = []
    for k in range(3):
        rows = [[], []]
        for i in range(41):
            t = i / 40
            polar = math.pi * (0.14 + 0.72 * t)
            a = 2 * math.pi * (k / 3 + 0.85 * t)
            half = 0.17 * math.sin(math.pi * t) ** 0.7
            for row, shift in zip(rows, (half, -half)):
                p = polar + shift
                row.append(Vector((math.sin(p) * math.cos(a), math.sin(p) * math.sin(a), math.cos(p))) * (1.0 + 0.04 * k))
        parts.append(sheet("swirl", rows, mat))
    return c.join("SpellSwirl", parts)


def shard_mesh():
    """A long ice crystal of length 1, for bursts and bodies of ice."""
    ring = lambda z, q, lean: [Vector((q * math.cos(a) + lean, q * 0.8 * math.sin(a), z)) for a in (2 * math.pi * i / 6 for i in range(6))]
    return c.join("IceShard", [c.loft("shard", [ring(-0.5, 0.01, 0), ring(-0.30, 0.13, 0.01), ring(0.22, 0.10, -0.01), ring(0.5, 0.005, 0.02)], c.material("Ice", (0.62, 0.86, 1.0), 0.12), smooth=False)])


def ice_burst_mesh():
    """Spikes of ice that shoot out of one point, one metre across. The height in the texture coordinates runs from root to tip."""
    rng = random.Random(4)
    parts = []

    def spike(start, way, length, thick):
        aside = way.cross(Vector((0.3, 0.8, 0.5))).normalized()
        other = way.cross(aside)
        turn = rng.uniform(0, 6)
        def ring(t, q, lean=0.0):
            return [start + way * (length * t) + aside * lean + (aside * math.cos(a) + other * math.sin(a) * 0.8) * q for a in (turn + 2 * math.pi * i / 5 for i in range(5))]
        lean = rng.uniform(-0.02, 0.02)
        parts.append(c.loft("spike", [ring(0, thick * 0.35), ring(0.45, thick, lean / 2), ring(0.80, thick * 0.72, lean), ring(1, 0.002, lean * 1.6)], ice, smooth=False))

    ice = c.material("Ice", (0.62, 0.86, 1.0), 0.12)
    count = 24
    for i in range(count):
        z = 1 - 2 * (i + 0.5) / count
        a = i * 2.39996 + rng.uniform(-0.25, 0.25)
        way = Vector((math.sqrt(1 - z * z) * math.cos(a), math.sqrt(1 - z * z) * math.sin(a), z + rng.uniform(-0.12, 0.12))).normalized()
        length = rng.uniform(0.40, 0.5) if i % 3 == 0 else rng.uniform(0.22, 0.36)
        spike(way * 0.02, way, length, length * rng.uniform(0.08, 0.13))
        for _ in range(2):
            off = (way + Vector([rng.uniform(-0.5, 0.5) for _ in range(3)])).normalized()
            spike(way * length * rng.uniform(0.15, 0.4), off, length * rng.uniform(0.3, 0.5), length * 0.05)
    obj = c.join("IceBurst", parts)
    mesh = obj.data
    layer = mesh.uv_layers.active or mesh.uv_layers.new(name="Height")
    for loop in mesh.loops:
        layer.data[loop.index].uv = (0.5, 0.42 + 1.1 * mesh.vertices[loop.vertex_index].co.length)
    return obj


for build in (talisman_mesh, swirl_mesh, shard_mesh, ice_burst_mesh):
    obj = build()
    print(obj.name, sum(len(p.vertices) - 2 for p in obj.data.polygons), "triangles", [round(d, 3) for d in obj.dimensions], "normal", [round(v, 2) for v in obj.data.polygons[0].normal])
    c.export_fbx(os.path.join(MODELS, obj.name + ".fbx"), [obj])
