"""Pictures for the pilots: weaves packed from photographs, and strands of hair and a woven border drawn here.

Run: python3 ArtSource/pilot_textures.py <folder with the Poly Haven maps> Assets/Art/Surfaces     (needs numpy and Pillow)
Reads <name>_Diffuse.jpg, <name>_arm.jpg and <name>_nor_gl.jpg.
"""
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

source, out = sys.argv[1:3]
SIZE = 1024


def load(name, kind):
    picture = np.asarray(Image.open(os.path.join(source, "%s_%s.jpg" % (name, kind))).convert("RGB").resize((SIZE, SIZE), Image.LANCZOS), np.float32) / 255
    if name != "fabric_leather_01":
        return picture
    # This hide has a seam down one side. Keep the part without it, and mirror that so it still repeats.
    half = picture[:SIZE // 2, SIZE // 2 - 100:SIZE - 100]
    back, below = half[:, ::-1].copy(), half[::-1].copy()
    if kind == "nor_gl":
        back[..., 0], below[..., 1] = 1 - back[..., 0], 1 - below[..., 1]
    both = below[:, ::-1].copy()
    if kind == "nor_gl":
        both[..., 0] = 1 - both[..., 0]
    return np.vstack([np.hstack([half, back]), np.hstack([below, both])])


for ours, theirs in (("Linen", "rough_linen"), ("Wool", "poly_wool_herringbone"), ("Silk", "crepe_satin"), ("Leather", "fabric_leather_01")):
    grey = load(theirs, "Diffuse") @ np.array([0.3, 0.59, 0.11], np.float32)
    # Only the pattern: its own colour is taken out, so a robe can be dyed. 0.5 is the middle shade.
    soft = np.asarray(Image.fromarray((grey * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(60)), np.float32) / 255
    detail = grey / np.maximum(soft, 0.02)
    detail = 0.5 + (detail - detail.mean()) / (detail.std() * 2 + 1e-4) * 0.17
    arm = load(theirs, "arm")
    packed = np.stack([np.clip(detail, 0, 1), arm[..., 1], arm[..., 0]], -1)
    Image.fromarray((packed * 255).astype(np.uint8)).save(os.path.join(out, ours + "Mask.jpg"), quality=90)
    Image.fromarray((load(theirs, "nor_gl") * 255).astype(np.uint8)).save(os.path.join(out, ours + "Normal.jpg"), quality=92)

# Four locks side by side, roots at the top. Each is a sheaf of single hairs that ends in thin tips.
rng = np.random.default_rng(4)
W, H, S = 512, 1024, 3
shade, cover = Image.new("L", (W * S // 2, H), 0), Image.new("L", (W * S // 2, H), 0)
WS = W * S // 2
for lock in range(4):
    left, wide = lock * WS / 4, WS / 4
    for n in range(230):
        root = rng.uniform(0.06, 0.94)
        end = 0.52 + 0.48 * rng.random() ** 0.7 * (1 - 0.45 * abs(root - 0.5) * 2)
        tip = 0.5 + (root - 0.5) * rng.uniform(0.15, 0.8) + rng.normal(0, 0.05)
        wave = rng.uniform(-0.03, 0.03)
        bright = int(rng.uniform(40, 235))
        last = None
        for i in range(61):
            t = i / 60 * end
            x = left + wide * np.clip(root + (tip - root) * (t / end) ** 1.6 + wave * np.sin(t * 9 + n), 0.03, 0.97)
            y = t * H
            if last:
                w = 3 if t < end * 0.7 else 2 if t < end * 0.9 else 1
                ImageDraw.Draw(shade).line([last, (x, y)], bright, w)
                ImageDraw.Draw(cover).line([last, (x, y)], 255, w)
            last = (x, y)
shade, cover = shade.resize((W, H), Image.LANCZOS), cover.resize((W, H), Image.LANCZOS)
a, s = np.asarray(cover, np.float32), np.asarray(shade, np.float32)
fill = np.where(a > 8, np.clip(s * 255 / np.maximum(a, 8), 0, 255), 110).astype(np.uint8)
Image.fromarray(np.dstack([fill, fill, fill, a.astype(np.uint8)])).save(os.path.join(out, "Strands.png"))

# The border: a running fret (回纹) between two lines, one step of it per tile.
steps = ["11111111111111111", "00000000000000000", "11111111111111110", "10000000000000010", "10111111111111010", "10100000000001010", "10101111111101010",
         "10101000000101010", "10101011110101010", "10101010010101010", "10101010000101010", "10101011111101010", "10101000000001010", "10101111111111010", "10100000000000010", "10111111111111111", "00000000000000000", "11111111111111111"]
fret = np.array([[int(x) for x in row] for row in steps], np.uint8) * 255
image = Image.fromarray(fret).resize((17 * 15, 18 * 14), Image.NEAREST).resize((256, 256), Image.LANCZOS)
Image.merge("RGB", [image] * 3).save(os.path.join(out, "Fret.jpg"), quality=92)
