"""Paints the cut-out pictures of pine needles, dry grass and single fallen leaves.

Run: python ArtSource/leaves.py <textures_dir>      (needs numpy and Pillow)
Colour is kept under the transparent parts too, so no light rim shows at the edges.
"""
import math
import os
import random
import sys

from PIL import Image, ImageDraw, ImageFilter

OUT = os.path.abspath(sys.argv[1])
SCALE = 3


def finish(image, name, size, back):
    small = image.resize(size, Image.LANCZOS)
    alpha = small.getchannel("A")
    solid = Image.new("RGBA", image.size, back)
    solid.alpha_composite(image.filter(ImageFilter.GaussianBlur(12)))
    solid.alpha_composite(image)
    result = solid.resize(size, Image.LANCZOS)
    result.putalpha(alpha)
    result.save(os.path.join(OUT, name + ".png"))


def shade(rgb, by):
    return tuple(max(0, min(255, int(c * by))) for c in rgb) + (255,)


def needles():
    """A flat bough seen from above: twigs fanning out, each covered with needles."""
    random.seed(3)
    n = 512 * SCALE
    image = Image.new("RGBA", (n, n))
    draw = ImageDraw.Draw(image)
    root = (n * 0.5, n * 0.97)
    twigs = []
    for i in range(17):
        a = -math.pi / 2 + (i - 8) * 0.155 + random.uniform(-0.05, 0.05)
        long = n * (0.86 - 0.035 * abs(i - 8)) * random.uniform(0.85, 1)
        bend = random.uniform(-0.25, 0.25)
        twigs.append([(root[0] + math.cos(a + bend * t) * long * t, root[1] + math.sin(a + bend * t) * long * t) for t in (k / 24 for k in range(25))])
    random.shuffle(twigs)
    for layer, twig in enumerate(twigs):
        light = 0.55 + 0.5 * layer / len(twigs)
        draw.line(twig, fill=shade((70, 54, 40), light), width=5 * SCALE // 2)
        for k in range(4, 25):
            x, y = twig[k]
            along = math.atan2(twig[k][1] - twig[k - 1][1], twig[k][0] - twig[k - 1][0])
            for _ in range(13):
                a = along + random.choice((-1, 1)) * random.uniform(0.25, 1.15)
                q = n * random.uniform(0.045, 0.085)
                green = random.choice(((66, 82, 56), (78, 92, 60), (92, 98, 62), (58, 74, 58), (112, 100, 62)))
                draw.line([(x, y), (x + math.cos(a) * q, y + math.sin(a) * q)], fill=shade(green, light * random.uniform(0.8, 1.25)), width=SCALE)
    finish(image, "Needles", (512, 512), (52, 60, 44, 255))


def grass():
    random.seed(5)
    w, h = 512 * SCALE, 512 * SCALE
    image = Image.new("RGBA", (w, h))
    draw = ImageDraw.Draw(image)
    for i in range(105):
        depth = i / 105
        x = w * random.uniform(0.16, 0.84)
        tall = h * random.uniform(0.45, 0.97) * (1 - 0.35 * abs(x / w - 0.5))
        lean = w * random.uniform(-0.26, 0.26)
        half = SCALE * random.uniform(1.6, 3.4)
        steps = 16
        left, right = [], []
        for k in range(steps + 1):
            t = k / steps
            cx, cy = x + lean * t ** 2.1, h - tall * t + abs(lean) * 0.25 * t ** 3
            r = half * (1 - t ** 1.6)
            left.append((cx - r, cy))
            right.append((cx + r, cy))
        tone = random.choice(((150, 130, 88), (132, 116, 76), (112, 104, 66), (164, 144, 102), (96, 92, 60)))
        draw.polygon(left + right[::-1], fill=shade(tone, 0.5 + 0.6 * depth))
        if random.random() < 0.22:
            tip = left[-1]
            for k in range(14):
                draw.line([tip, (tip[0] + random.uniform(-9, 9) * SCALE, tip[1] + random.uniform(-2, 20) * SCALE)], fill=shade((176, 158, 118), 0.7 + 0.4 * depth), width=SCALE)
    finish(image, "Grass", (512, 512), (110, 98, 66, 255))


def fallen():
    """Four dry leaves, one per quarter."""
    random.seed(8)
    n = 256 * SCALE
    image = Image.new("RGBA", (n, n))
    draw = ImageDraw.Draw(image)
    for i, tone in enumerate(((178, 120, 56), (150, 84, 44), (186, 146, 76), (128, 92, 60))):
        cx, cy = (i % 2 + 0.5) * n / 2, (i // 2 + 0.5) * n / 2
        turn = random.uniform(0, 6.28)
        long, wide = n * 0.19, n * (0.075 + 0.02 * i)
        rim = []
        for k in range(40):
            a = 2 * math.pi * k / 40
            q = 1 + 0.10 * math.sin(a * 9 + i)
            x, y = long * math.cos(a), wide * math.sin(a) * (1 - 0.35 * math.cos(a)) * q
            rim.append((cx + x * math.cos(turn) - y * math.sin(turn), cy + x * math.sin(turn) + y * math.cos(turn)))
        draw.polygon(rim, fill=shade(tone, 1))
        draw.line([(cx - long * 1.15 * math.cos(turn), cy - long * 1.15 * math.sin(turn)), (cx + long * 0.9 * math.cos(turn), cy + long * 0.9 * math.sin(turn))], fill=shade(tone, 0.6), width=2 * SCALE)
    finish(image, "Fallen", (256, 256), (140, 100, 58, 255))


if __name__ == "__main__":
    os.makedirs(OUT, exist_ok=True)
    needles()
    grass()
    fallen()
