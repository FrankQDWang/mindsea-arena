"""Hair, brows and beards, person by person. Everything is narrow strips from the picture Hairs.png (see person_head.Hair)."""
import math

import numpy as np
from mathutils import Vector

from person_head import Hair, KINDS, smooth

UP = Vector((0, 0, 1))


class Barber:
    def __init__(self, skin, person):
        self.skin, self.person = skin, person
        self.head = Hair(skin, person["seed"])
        self.rng = self.head.rng
        cage = skin.cage
        self.scalp_marks = np.array(["scalp" in m for m in skin.data["marks"]], np.float32)
        body = np.array(["body" in m for m in skin.data["marks"]]) & (cage[:, 2] > skin.chin - 0.06)
        self.known, self.is_scalp = cage[body], self.scalp_marks[body]
        self.crown = Vector((0, skin.centre.y + 0.005, skin.top))

    def scalp(self, p):
        d = np.linalg.norm(self.known - np.array(p), axis=1)
        w = np.exp(-(d / 0.0085) ** 2) + 1e-9
        return float((w * self.is_scalp).sum() / w.sum())

    def scalp_map(self, P):
        """The same for a whole picture, coarsely."""
        flat = P[::8, ::8].reshape(-1, 3)
        out = np.zeros(len(flat), np.float32)
        for i in range(0, len(flat), 2048):
            d2 = ((flat[i:i + 2048, None] - self.known[None]) ** 2).sum(2)
            w = np.exp(-d2 / 0.0085 ** 2) + 1e-9
            out[i:i + 2048] = (w * self.is_scalp).sum(1) / w.sum(1)
        small = out.reshape(P[::8, ::8].shape[:2])
        out = np.kron(small, np.ones((8, 8), np.float32))[:P.shape[0], :P.shape[1]]
        for _ in range(2):      # no steps
            for axis in (0, 1):
                out = sum(np.roll(out, n, axis) for n in range(-4, 5)) / 9
        return out

    def tone(self, lo=0.7, hi=1.0):
        return self.rng.uniform(lo, hi)

    # Combed to a knot --------------------------------------------------------
    def combed(self, tie, count, where, half=0.0042, lift=0.004, kind=None):
        h, rng = self.head, self.rng
        for p, n in h.roots_where(where, count):
            edge = self.scalp(p)
            points, normals = [], []
            high = rng.uniform(0.0012, lift) * (0.4 + 0.6 * smooth(edge, 0.5, 0.95))
            stray = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))) * 0.004
            for i in range(9):
                t = i / 8
                q = p.lerp(tie, t) + stray * math.sin(math.pi * t)
                s, d = h.on_skin(q, high * smooth(t, 0, 0.25) + 0.0005)
                points.append(s.lerp(tie + stray * 0.6, t ** 6))
                normals.append(d)
            points[0] = p - n * 0.0008
            soft = edge < 0.72
            h.strip(points, lambda t: half * (1 - 0.35 * t), normals, kind or ("thin" if soft else "lock"), self.tone(0.6, 1.0), 0.0, 0.72, p)

    def knot(self, tie, size, count, loose=0.25):
        """Hair wound round itself, with ends that stand off."""
        h, rng = self.head, self.rng
        for n in range(count):
            a, turn = rng.uniform(0, 2 * math.pi), rng.uniform(1.6, 2.9)
            tilt = rng.uniform(-0.5, 0.5)
            r = size * rng.uniform(0.55, 1.0)
            points, normals = [], []
            for i in range(12):
                t = i / 11
                b = a + turn * t
                q = Vector((r * math.cos(b), r * math.sin(b), size * (0.75 + 0.75 * math.sin(tilt + 2.2 * t) * (1 - 0.4 * r / size)) + 0.3 * r * math.cos(b * 1.0 + tilt)))
                points.append(tie + q)
                normals.append(Vector((math.cos(b), math.sin(b), 0.35)).normalized())
            if rng.random() < loose:
                points[-1] += normals[-1] * rng.uniform(0.004, 0.014)
                points[-2] += normals[-2] * 0.004
            h.strip(points, lambda t: 0.0050 * (1 - 0.5 * t ** 3), normals, rng.choice(("lock", "lock", "thin")), self.tone(0.55, 1.0), 0, 0.95, self.crown)

    def loose(self, start, end, width, kind="thin", bend=0.01, out=None, shade=1.0):
        """One lock hanging free from start to end."""
        rng = self.rng
        side = out or (start - self.skin.centre).normalized()
        phase, wave = rng.uniform(0, 6), rng.uniform(0.002, 0.006)
        points = []
        for i in range(12):
            t = i / 11
            points.append(start.lerp(end, t) + side * (bend * math.sin(math.pi * min(1, t * 1.15)) + wave * math.sin(t * 7 + phase) * t) + UP * 0.12 * (start - end).length * math.sin(math.pi * t) * 0.6)
        self.head.strip(points, lambda t: width * (0.6 + 0.6 * math.sin(math.pi * min(1, t * 1.2 + 0.1))) * (1 - 0.6 * t ** 3), side, kind, shade * self.tone(0.7, 1.0))

    # On the face -------------------------------------------------------------
    def at_face(self, x, z, lift=0.0):
        hit = self.skin.tree.ray_cast(Vector((x, self.skin.centre.y - 0.4, z)), Vector((0, 1, 0)))
        if not hit[0]:
            return self.head.on_skin(Vector((x, self.skin.centre.y - 0.1, z)), lift)
        return hit[0] + hit[1] * lift, hit[1]

    def brows(self, thick, long, rise, count, bushy=0.0, inner=0.009, outer=0.050):
        s, rng, skin = self.skin.s, self.rng, self.skin
        for side in (1, -1):
            for _ in range(count):
                t = rng.random() ** 0.9
                x = (inner + (outer - inner) * t) * s
                arch = skin.ez + (0.0106 + rise * t ** 0.85 - 0.0030 * smooth(t, 0.78, 1.0)) * s        # a straight brow, rising outwards
                body = thick * (0.45 + 0.75 * math.sin(math.pi * min(1, t * 1.05 + 0.08))) * (1 - 0.6 * smooth(t, 0.55, 1.0)) * s
                z = arch + rng.uniform(-0.5, 0.5) * body
                p, n = self.at_face(side * x, z, 0.0)
                up = (1 - smooth(t, 0.0, 0.35)) * 1.2 + 0.18 - 0.55 * smooth(t, 0.5, 1.0) + rng.gauss(0, 0.12)
                way = Vector((side * math.cos(up), 0, math.sin(up)))
                way = (way - n * way.dot(n)).normalized()
                size = long * rng.uniform(0.6, 1.1) * s * (1 + bushy * rng.random() * smooth(t, 0.3, 0.8))
                points = [p - n * 0.0004]
                for i in range(1, 5):
                    q = i / 4
                    points.append(p + way * size * q + n * (0.0012 + 0.0022 * bushy) * math.sin(q * 2.4) - UP * bushy * 0.004 * q * q)
                self.head.strip(points, 0.0017 * s, n, rng.choice(("thin", "thin", "wisp")), self.tone(0.6, 1.0), 0, 1, p)

    def moustache(self, count, long, droop, flick, high=0.0125, width=1.0):
        s, rng, skin = self.skin.s, self.rng, self.skin
        for side in (1, -1):
            for _ in range(count):
                t = rng.random() ** 1.2
                x = side * (0.0010 + 0.0215 * t * width) * s
                z = skin.mouth.z + (high - 0.0058 * t + rng.uniform(-0.0030, 0.0032)) * s
                p, n = self.at_face(x, z)
                size = long * s * rng.uniform(0.55, 1.1) * (0.55 + 0.75 * t)
                points = [p - n * 0.0004]
                for i in range(1, 8):
                    q = i / 7
                    dx = side * size * (0.80 * q + 0.10 * q * q)
                    dz = -droop * size * math.sin(q * 1.9) * 0.9 + flick * size * q ** 3
                    spot, m = self.at_face(p.x + dx, p.z + dz, 0.0012 + 0.0030 * math.sin(q * 2.6))
                    free = p + Vector((dx, -0.006 * q, dz)) + n * 0.003
                    points.append(spot.lerp(free, smooth(q, 0.55, 1.0)) if spot.y < free.y + 0.012 else free)
                self.head.strip(points, lambda q: 0.0017 * s * (1.1 - 0.7 * q), (n + Vector((side * 0.2, -0.5, 0.1))).normalized(), rng.choice(("thin", "thin", "wisp")), self.tone(0.6, 1.0), 0, 1, p)

    def beard(self, count, long, where, gather, forward=0.012, sway=0.004, half=0.0030, kinds=("thin", "lock", "thin"), wander=0.003):
        """where(p) is how thickly it grows. It runs together to a point below the chin."""
        s, rng, skin = self.skin.s, self.rng, self.skin
        for p, n in self.head.roots_where(where, count):
            size = long(p) * rng.uniform(0.45, 1.05)
            phase = rng.uniform(0, 6)
            points = [p - n * 0.0005]
            aside = rng.gauss(0, 1) * wander
            for i in range(1, 12):
                q = i / 11
                x = p.x * (1 - gather * smooth(q, 0.0, 0.9)) + aside * q + sway * math.sin(q * 5 + phase) * q
                y = p.y + n.y * 0.008 * math.sin(min(1, q * 3) * 1.57) - forward * math.sin(q * 2.2) + 0.012 * q * q
                points.append(Vector((x, y, p.z - size * q + 0.004 * math.sin(q * 3))))
            self.head.strip(points, lambda q: half * s * (1.0 - 0.55 * q), Vector((p.x * 7, -1, 0.1)).normalized(), rng.choice(kinds), self.tone(0.55, 1.0), 0, 1, p)

    def fuzz(self, count, where, long, down=1.0, kind="thin", half=0.0022):
        """Short hair lying on the skin: whiskers, a shaved side growing out."""
        rng = self.rng
        for p, n in self.head.roots_where(where, count):
            way = Vector((rng.gauss(0, 0.3), rng.gauss(0.25, 0.25), -down))
            way = (way - n * way.dot(n)).normalized()
            size = long * rng.uniform(0.6, 1.2)
            self.head.strip([p - n * 0.0004, p + way * size * 0.5 + n * 0.0016, p + way * size + n * 0.0016], half, n, kind, self.tone(0.6, 1.0), 0, 1, p)


def lord(b):
    """Thick black hair bound high, a few locks out of place, a moustache turned up at the ends and a short pointed beard."""
    skin, s, rng = b.skin, b.skin.s, b.rng
    tie = b.crown + Vector((0, 0.034, -0.002))
    b.combed(tie, 1700, lambda p, n: smooth(b.scalp(p), 0.45, 0.80), 0.0034, 0.0085)
    b.combed(tie, 1300, lambda p, n: smooth(b.scalp(p), 0.22, 0.62) * (1 - smooth(b.scalp(p), 0.75, 0.9)), 0.0019, 0.004, "thin")
    b.combed(tie, 260, lambda p, n: smooth(b.scalp(p), 0.15, 0.4) * (1 - smooth(b.scalp(p), 0.6, 0.8)), 0.0024, 0.003, "wisp")
    b.knot(tie - UP * 0.010, 0.031, 170)
    front = lambda p, n: (0.5 < b.scalp(p) < 0.75) * (p.y < skin.centre.y - 0.035) * (abs(p.x) > 0.030) * (p.z > skin.ez + 0.03)
    for p, n in b.head.roots_where(front, 15):
        side = 1 if p.x > 0 else -1
        b.loose(p, p + Vector((side * rng.uniform(0.018, 0.034), rng.uniform(-0.014, 0.012), -rng.uniform(0.07, 0.20))), 0.0021, rng.choice(("thin", "wisp")), 0.016)
    for n in range(60):         # down the back
        a = rng.uniform(-1.0, 1.0)
        q, _ = b.head.on_skin(skin.centre + Vector((0.06 * a, 0.09, -0.02 + 0.05 * rng.random())), 0.004)
        b.loose(q, q + Vector((0.030 * a, 0.045 + 0.02 * rng.random(), -rng.uniform(0.16, 0.30))), 0.0055, "lock", 0.016)
    b.brows(0.0062, 0.0095, 0.0175, 200)
    b.moustache(150, 0.0225, 0.38, 0.42, 0.0098)
    low = skin.mouth.z - 0.0135 * s
    def grow(p, n):
        ax = abs(p.x) / s
        wide = 0.005 + 0.017 * smooth(low - p.z, 0.006, 0.028)
        return smooth(low - p.z, 0, 0.005) * (1 - smooth(ax, wide * 0.7, wide * 1.2)) * (p.y < skin.centre.y - 0.03) * (p.z > skin.chin - 0.010)
    b.beard(240, lambda p: (0.016 + 0.040 * smooth(low - p.z, 0.004, 0.030)) * s, grow, 0.55, 0.006, 0.002, 0.0017)


def swordsman(b):
    """Bald on top; what is left at the sides is white, pulled back into a small knot. Long thin beard, brows that stand out."""
    skin, s, rng = b.skin, b.skin.s, b.rng
    tie = Vector((0, b.crown.y + 0.082, b.crown.z - 0.030))
    def rest(p, n):         # the crown is bare
        bare = smooth(p.z, skin.ez + 0.045 * s, skin.ez + 0.068 * s) * (1 - smooth(p.y, skin.centre.y + 0.030, skin.centre.y + 0.065))
        temple = 1 - smooth(-(p.y - skin.centre.y), 0.030, 0.048)
        return smooth(b.scalp(p), 0.4, 0.75) * (1 - bare) * temple
    b.combed(tie, 900, rest, 0.0036, 0.0065)
    b.combed(tie, 260, lambda p, n: 0.25 * smooth(b.scalp(p), 0.5, 0.8) * (1 - rest(p, n)) * smooth(p.y, skin.centre.y - 0.075, skin.centre.y - 0.02), 0.0030, 0.004, "wisp")
    b.knot(tie + Vector((0, 0.004, -0.008)), 0.021, 95, 0.5)
    for n in range(34):
        side = rng.choice((1, -1))
        q, _ = b.head.on_skin(skin.centre + Vector((side * 0.07, rng.uniform(-0.03, 0.06), rng.uniform(-0.01, 0.045))), 0.003)
        b.loose(q, q + Vector((side * rng.uniform(0.004, 0.030), rng.uniform(0.0, 0.05), -rng.uniform(0.05, 0.15))), 0.0026, rng.choice(("wisp", "thin")), 0.012)
    for n in range(26):
        q = tie + Vector((rng.uniform(-0.012, 0.012), 0.014, -0.012))
        b.loose(q, q + Vector((rng.uniform(-0.035, 0.035), rng.uniform(0.02, 0.055), -rng.uniform(0.08, 0.20))), 0.0040, "thin", 0.012, Vector((0, 1, 0)))
    b.brows(0.0066, 0.0135, 0.0150, 150, 0.7)
    b.moustache(75, 0.044, 1.25, 0.0, 0.0105)
    low = skin.mouth.z - 0.014 * s
    def grow(p, n):
        ax = abs(p.x) / s
        return smooth(low - p.z, 0, 0.006) * (1 - smooth(ax, 0.010, 0.030)) * (p.y < skin.centre.y - 0.03) * (p.z > skin.chin - 0.010)
    b.beard(260, lambda p: 0.205 * s * (1 - 0.62 * min(1, abs(p.x) / 0.03)), grow, 0.70, 0.016, 0.006, 0.0027, ("thin", "thin", "wisp"), 0.010)


STYLES = {"lord": lord, "swordsman": swordsman}


def growth(b, person):
    """What is painted on the skin under the hair."""
    skin = b.skin

    def scalp(_, P, N):
        there = b.scalp_map(P)
        out = np.clip((there - 0.35) / 0.4, 0, 1)
        if person["style"] == "swordsman":
            y, z, s = P[..., 1], P[..., 2], skin.s
            bare = np.clip((z - skin.ez - 0.045 * s) / (0.023 * s), 0, 1) * (1 - np.clip((y - skin.centre.y - 0.030) / 0.035, 0, 1))
            out = out * (1 - 0.93 * bare) * 0.7
        return out
    return scalp
