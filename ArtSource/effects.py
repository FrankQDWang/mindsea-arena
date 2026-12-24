"""Draws the effect textures and builds the effect meshes.

Run: Blender --background --factory-startup --python ArtSource/effects.py -- <effects_dir> <models_dir> [preview_dir]
Textures are white with the shape in alpha, so the game can tint them with a side's qi colour.
TalismanPaper is the exception: it is opaque and in colour.
"""
import math
import os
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


def talisman():
    """Yellow paper with a cinnabar charm. TalismanInk is the charm alone, for the glow when it fires."""
    width, height = 384, 1024
    x, y = grid(width, height)
    x = x * width / height  # same units both ways: x runs -0.375..0.375
    ink = np.full(x.shape, 9.0)
    for px in (-0.13, 0, 0.13):  # three marks for the Three Pure Ones
        stroke(ink, x, y, ((px - 0.030, 0.86), (px - 0.010, 0.82), (px + 0.045, 0.90)), (0.006, 0.013, 0.004))
    stroke(ink, x, y, ((-0.23, 0.72), (0, 0.735), (0.23, 0.715)), (0.010, 0.016, 0.011))
    stroke(ink, x, y, ((-0.23, 0.72), (-0.25, 0.64), (-0.235, 0.58)), (0.010, 0.013, 0.004))
    stroke(ink, x, y, ((0.23, 0.715), (0.25, 0.65), (0.20, 0.60)), (0.011, 0.014, 0.004))
    stroke(ink, x, y, ((0, 0.78), (0, 0.50)), (0.012, 0.012), False)
    for px, py in ((-0.12, 0.655), (-0.12, 0.590), (0.12, 0.655), (0.12, 0.590)):
        stroke(ink, x, y, ((px - 0.030, py + 0.012), (px + 0.028, py - 0.010)), (0.008, 0.012), False)
    stroke(ink, x, y, ((-0.19, 0.49), (0.19, 0.50)), (0.012, 0.012), False)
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
    paper = np.array((0.90, 0.72, 0.30)) * (0.88 + 0.20 * fibre)[..., None]
    paper = paper * (1 - 0.35 * smooth(0.05 - border + (fibre - 0.5) * 0.05, 0, 0.05))[..., None]
    red = np.array((0.68, 0.09, 0.05))
    cover = (np.maximum(charm * (0.80 + 0.35 * smooth(dry, 0.2, 0.6)), frame * 0.75)).clip(0, 1)[..., None]
    save("TalismanPaper", rgb=paper * (1 - cover) + red * cover)
    save("TalismanInk", np.maximum(charm, frame * 0.7) + 0.35 * np.exp(-np.clip(ink, 0, None) / 0.014) * smooth(border, 0, 0.03))


for draw in (glow, spark, sword_trail, mist, shockwave, spell_circle, talisman):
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


for build in (talisman_mesh, swirl_mesh):
    obj = build()
    print(obj.name, sum(len(p.vertices) - 2 for p in obj.data.polygons), "triangles", [round(d, 3) for d in obj.dimensions], "normal", [round(v, 2) for v in obj.data.polygons[0].normal])
    c.export_fbx(os.path.join(MODELS, obj.name + ".fbx"), [obj])
