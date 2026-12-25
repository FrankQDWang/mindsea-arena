"""Paints the skin of a pilot's head: complexion, brows, lids, lips, hairline, and for the elder his wrinkles.

The picture is wrapped round the head like a label round a bottle, with more room for the face than for the back.
Two pictures are written: the colour, and the height of pores, wrinkles and brows (<name>Mask.jpg).
"""
import math

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

WIDE, HIGH = 2048, 1024
DEEP = 0.002        # metres between black and white in the picture of heights


class Wrap:
    def __init__(self, points):
        self.y = sum(p.y for p in points) / len(points)
        self.low, self.top = min(p.z for p in points) - 0.004, max(p.z for p in points) + 0.004

    def uv(self, p):
        s = math.atan2(p.x, self.y - p.y) / math.pi
        return 0.5 + 0.5 * math.copysign(1.6 * abs(s) - 0.6 * s * s, s), (p.z - self.low) / (self.top - self.low)

    def uvs(self, corners):
        out = [self.uv(p) for p in corners]
        if max(u for u, _ in out) - min(u for u, _ in out) > 0.5:       # over the seam at the back
            out = [(u + 1 if u < 0.5 else u, v) for u, v in out]
        return out

    def places(self, tree, wide, high):
        """The point of the skin behind every pixel."""
        out = np.zeros((high, wide, 3), np.float32)
        for col in range(wide):
            f = (col + 0.5) / wide * 2 - 1
            s = math.copysign((1.6 - math.sqrt(2.56 - 2.4 * abs(f))) / 1.2, f)
            d = Vector((math.sin(s * math.pi), -math.cos(s * math.pi), 0))
            far = 0.1
            for row in range(high):
                z = self.low + (row + 0.5) / high * (self.top - self.low)
                hit = tree.ray_cast(Vector((0, self.y, z)) + d * 0.4, -d, 0.4)[0]
                if hit:
                    far = (hit - Vector((0, self.y, z))).length
                out[row, col] = (d.x * far, self.y + d.y * far, z)
        return out


def noise(p, size, seed=0):
    q = p / size + seed * 17.3
    i = np.floor(q).astype(np.int64)
    f = q - i
    f = f * f * (3 - 2 * f)
    def at(dx, dy, dz):
        h = (i[..., 0] + dx) * 374761393 + (i[..., 1] + dy) * 668265263 + (i[..., 2] + dz) * 2147483647
        h = (h ^ (h >> 13)) * 1274126177
        return ((h ^ (h >> 16)) & 0xFFFF) / 65535.0
    x0 = [[at(0, b, c) * (1 - f[..., 0]) + at(1, b, c) * f[..., 0] for c in (0, 1)] for b in (0, 1)]
    y0 = [x0[0][c] * (1 - f[..., 1]) + x0[1][c] * f[..., 1] for c in (0, 1)]
    return y0[0] * (1 - f[..., 2]) + y0[1] * f[..., 2]


def step(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def larger(a):
    """Twice as many rows and columns, in between by halves."""
    for axis in (0, 1):
        n = a.shape[axis]
        at = np.clip((np.arange(n * 2) - 0.5) / 2, 0, n - 1)
        i = at.astype(int)
        j = np.minimum(i + 1, n - 1)
        t = (at - i).reshape([-1 if k == axis else 1 for k in range(3)])
        a = np.take(a, i, axis) * (1 - t) + np.take(a, j, axis) * t
    return a.astype(np.float32)


def line(x, z, points, half):
    """1 on a line through the points, 0 further off than half its width, which tapers to both ends."""
    out = np.zeros_like(x)
    total = len(points) - 1
    for n, ((x0, z0), (x1, z1)) in enumerate(zip(points, points[1:])):
        dx, dz = x1 - x0, z1 - z0
        t = np.clip(((x - x0) * dx + (z - z0) * dz) / (dx * dx + dz * dz + 1e-12), 0, 1)
        d = np.hypot(x - x0 - dx * t, z - z0 - dz * t)
        taper = np.sin(np.pi * np.clip((n + t) / total, 0.04, 0.96)) ** 0.6
        out = np.maximum(out, np.exp(-(d / (half * taper + 1e-5)) ** 2) * taper)
    return out


def brow(x, z, eye, old, rng):
    """Single hairs. Low at the nose, rising outwards, thin at the end, as swordsmen are painted."""
    out = np.zeros_like(x)
    for n in range(420 if not old else 360):
        t = rng.random() ** 0.85
        thick = (0.0052 if not old else 0.0062) * (1 - 0.72 * t ** 1.5) * (0.6 + 0.4 * min(1, t / 0.12))
        x0 = eye[0] - 0.0205 + 0.050 * t
        z0 = eye[2] + 0.0165 + 0.0120 * t ** 0.9 - 0.0050 * max(0, t - 0.66) / 0.34 + rng.uniform(-1, 1) * thick
        turn = 1.15 - 1.05 * min(1, t * 2.6) + rng.uniform(-0.18, 0.18)        # upright at the nose, then lying outwards
        long = rng.uniform(0.0055, 0.0095)
        x1, z1 = x0 + math.cos(turn) * long, z0 + math.sin(turn) * long * 0.75
        near = (abs(x - (x0 + x1) / 2) < 0.007) & (abs(z - (z0 + z1) / 2) < 0.007)
        if near.any():
            dx, dz = x1 - x0, z1 - z0
            q = np.clip(((x[near] - x0) * dx + (z[near] - z0) * dz) / (dx * dx + dz * dz), 0, 1)
            d = np.hypot(x[near] - x0 - dx * q, z[near] - z0 - dz * q)
            out[near] = np.maximum(out[near], np.exp(-(d / (0.00042 * (1.2 - 0.6 * q))) ** 2) * rng.uniform(0.75, 1))
    return out


def brow_ground(x, z, eye):
    """The shade under the hairs of a brow."""
    t = (x - eye[0] + 0.0205) / 0.050
    middle = eye[2] + 0.0180 + 0.0120 * np.clip(t, 0, 1) ** 0.9 - 0.0050 * np.clip(t - 0.66, 0, None) / 0.34
    half = 0.0044 * (1 - 0.72 * np.clip(t, 0, 1) ** 1.5)
    return np.exp(-((z - middle) / half) ** 2) * step(t, -0.03, 0.16) * (1 - step(t, 0.92, 1.05))


def paint(body, wrap, faces, eyes, elder, path):
    rng = np.random.default_rng(12 if elder else 11)
    tree = BVHTree.FromPolygons(body.points, faces)
    P = larger(wrap.places(tree, WIDE // 2, HIGH // 2))
    x, y, z = P[..., 0], P[..., 1], P[..., 2]
    ax = np.abs(x)
    front = step(-(y - wrap.y), 0.0, 0.05)
    lips = [body.points[i] for i in {i for f in faces for i in f} if "lips" in body.marks[i]]
    mouth = np.array(sum(lips, Vector()) / len(lips))
    centre, radius = eyes["l"]
    eye = np.array(centre)
    wide, up = max(abs(p.x) for p in lips), max(p.z for p in lips) - mouth[2]
    down = mouth[2] - min(p.z for p in lips)
    nose = min((p for p in body.points if abs(p.x) < 0.004 and mouth[2] < p.z < eye[2]), key=lambda p: p.y)
    spot = lambda px, pz, sx, sz: np.exp(-((ax - px) / sx) ** 2 - ((z - pz) / sz) ** 2) * front

    skin = np.array((0.330, 0.212, 0.150) if elder else (0.405, 0.272, 0.200))
    color = np.ones(P.shape, np.float32) * skin
    broad, fine = noise(P, 0.022, 1) * 0.6 + noise(P, 0.009, 2) * 0.4, noise(P, 0.0016, 3)
    height = (noise(P, 0.0009, 4) - 0.5) * 0.00010 + (noise(P, 0.0022, 5) - 0.5) * 0.00012

    def tint(share, target):
        color[:] = color * (1 - share[..., None]) + np.array(target) * share[..., None]

    color *= (0.90 + 0.20 * broad)[..., None] * (0.955 + 0.09 * fine)[..., None]
    blood = 0.55 * spot(0.036, eye[2] - 0.036, 0.020, 0.017) + 0.55 * spot(0, nose.z, 0.013, 0.012) + 0.25 * spot(0, mouth[2] - 0.032, 0.02, 0.012) + 0.6 * step(ax, 0.068, 0.080)
    tint(np.clip(blood * (0.7 + 0.6 * broad), 0, 1) * 0.42, skin * (1.02, 0.66, 0.58))
    tint(0.20 * spot(0, eye[2] + 0.055, 0.05, 0.03), skin * (1.06, 1.05, 0.96))
    # Shadow of a shaved beard, on the lip and along the jaw.
    beard = (step(z, mouth[2] - 0.075, mouth[2] - 0.045) * (1 - step(z, mouth[2] - 0.002, mouth[2] + 0.018)) + 0.8 * spot(0.012, mouth[2] + up + 0.007, 0.018, 0.005)) * front
    tint(np.clip(beard, 0, 1) * (0.30 if not elder else 0.36) * (0.55 + 0.45 * (noise(P, 0.0011, 6) > 0.55)), skin * (0.60, 0.66, 0.74))
    # The hollow of the eye is darker, most of all in its inner corner and on the lid.
    hollow = np.exp(-((ax - eye[0]) / 0.021) ** 2 - ((z - eye[2]) / 0.0125) ** 2) * front
    tint(hollow * (0.42 if not elder else 0.60), skin * (0.66, 0.52, 0.50))
    tint(0.45 * spot(eye[0] - 0.013, eye[2] + 0.007, 0.008, 0.008), skin * (0.60, 0.47, 0.44))

    ball = np.sqrt((ax - eye[0]) ** 2 + (y - eye[1]) ** 2 + (z - eye[2]) ** 2) - radius
    upper = step(z, eye[2] - 0.003, eye[2] + 0.002)
    tint((1 - step(ball, 0.0012, 0.0032)) * front * (0.35 + 0.63 * upper), (0.018, 0.011, 0.009))        # the line of the lashes

    # Lips: darker where they meet, drier and paler towards the skin.
    lip_z = np.where(z > mouth[2], (z - mouth[2]) / up, (mouth[2] - z) / down)
    share = 1 - step((ax / wide) ** 2.4 + lip_z ** 2, 0.62, 1.05)
    tint(share * front * (0.80 if not elder else 0.60), (0.285, 0.128, 0.105) if not elder else (0.255, 0.135, 0.108))
    seam = np.exp(-((z - mouth[2]) / 0.0016) ** 2) * (1 - step(ax, wide * 0.80, wide * 1.02)) * front
    tint(seam * 0.72, (0.070, 0.028, 0.024))
    height -= share * front * 0.00010 * (0.5 + 0.5 * np.sin(ax * 5200 + 6 * noise(P, 0.004, 7)))

    hairs = brow(ax, z + (noise(P, 0.03, 8) - 0.5) * 0.002, eye, elder, rng) * front
    ground = brow_ground(ax, z, eye) * front
    tint(ground * (0.62 if not elder else 0.35), skin * 0.16 if not elder else (0.27, 0.25, 0.22))
    tint(np.clip(hairs, 0, 1) * 0.95, (0.020, 0.014, 0.012) if not elder else (0.34, 0.33, 0.31))
    
    height += hairs * 0.00018

    # The hairline: single hairs come out of the skin before the combed hair begins.
    edge = {i for f in faces for i in f if "scalp" in body.marks[i]}
    flags = BVHTree.FromPolygons(body.points, [f for f in faces if sum(i in edge for i in f) >= 3])
    small = P[::4, ::4]
    near = np.array([[flags.find_nearest(Vector(q), 0.03)[3] or 0 if flags.find_nearest(Vector(q), 0.03)[0] else 0.03 for q in row] for row in small.tolist()], np.float32)[..., None]
    near = larger(larger(near))[..., 0]
    strands = noise(np.stack([P[..., 0] * 1.0, P[..., 1], P[..., 2] * 0.10], -1), 0.0010, 9)
    tint((1 - step(near + strands * 0.010, 0.001, 0.0085)) * 0.96, (0.022, 0.017, 0.015) if not elder else (0.26, 0.25, 0.235))

    folds = np.zeros_like(x)
    if elder:
        for n in range(5):
            base = eye[2] + 0.041 + 0.0105 * n
            wave = 0.0032 * np.cos(ax * 62) + 0.0042 * (noise(P, 0.024, 20 + n) - 0.5)
            folds += np.exp(-((z - base - wave) / 0.0010) ** 2) * (1 - step(ax, 0.030 + 0.004 * (n % 3), 0.056)) * step(noise(P, 0.014, 30 + n), 0.22, 0.60)
        for n in range(5):          # crow's feet
            a = (n - 1.8) * 0.33
            folds += 0.75 * line(ax, z, [(eye[0] + 0.0185 + q * math.cos(a), eye[2] - 0.001 + q * math.sin(a) - 0.0015 * math.sin(q * 120)) for q in (0, 0.007, 0.014, 0.021)], 0.0009)
        for n in range(2):          # between the brows
            folds += 0.8 * line(ax, z, [(0.0052 + 0.002 * n, eye[2] + 0.010 + 0.004 * n), (0.0062 + 0.002 * n, eye[2] + 0.020), (0.0055, eye[2] + 0.031)], 0.0010)
        for n in range(3):          # under the eyes
            folds += 0.6 * line(ax, z, [(eye[0] + q, eye[2] - 0.0135 - 0.0035 * n - 0.0045 * math.cos(q * 85)) for q in (-0.016, -0.008, 0, 0.008, 0.015)], 0.0010)
        folds += 0.45 * line(ax, z, [(0.041, eye[2] - 0.036), (0.046, eye[2] - 0.050), (0.047, eye[2] - 0.066)], 0.0014)
        for q, r in ((0.031, 0.026), (0.052, 0.045), (0.018, 0.058), (0.061, 0.004)):     # spots of age
            tint(0.4 * np.exp(-((x - q) ** 2 + (z - eye[2] - r) ** 2) / 0.0028 ** 2) * front, skin * (0.52, 0.42, 0.36))
    else:
        folds += 0.10 * line(ax, z, [(0.0065, eye[2] + 0.010), (0.0070, eye[2] + 0.020)], 0.0012)
    cheek = [(abs(nose.x) + 0.0165, nose.z + 0.004), (0.0245, mouth[2] + 0.014), (wide + 0.0075, mouth[2] - 0.002)]      # from the nose to the corners of the mouth
    folds += (0.95 if elder else 0.16) * line(ax, z, cheek, 0.0017)
    lid = [(eye[0] + q, eye[2] + 0.0078 + (0.0020 if elder else 0.0010) - 42 * q * q * (0.6 if q < 0 else 0.8)) for q in np.linspace(-0.0135, 0.0165, 9)]
    folds += (0.8 if elder else 0.55) * line(ax, z, lid, 0.0008)
    folds = np.clip(folds, 0, 1.2) * front
    tint(np.clip(folds, 0, 1) * (0.34 if elder else 0.45), skin * (0.50, 0.36, 0.32))
    height -= folds * (0.00095 if elder else 0.00070)

    save(path + ".jpg", np.where(color <= 0.0031308, color * 12.92, 1.055 * np.clip(color, 1e-6, 1) ** (1 / 2.4) - 0.055))
    save(path + "Mask.jpg", np.repeat(np.clip(0.5 + height / DEEP, 0, 1)[..., None], 3, 2))


def save(path, pixels):
    image = bpy.data.images.new("painted", WIDE, HIGH)
    image.pixels.foreach_set(np.concatenate([np.clip(pixels, 0, 1), np.ones((HIGH, WIDE, 1))], 2).astype(np.float32).ravel())
    image.filepath_raw = path
    image.file_format = "JPEG"
    image.save(quality=93)
    bpy.data.images.remove(image)
