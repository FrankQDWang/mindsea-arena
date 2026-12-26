"""Synthesises every sound effect. Run: python3 SoundSource/sounds.py Assets/Sound   (needs numpy)"""
import sys
import wave

import numpy as np

RATE = 44100
rng = np.random.default_rng(7)


def time(seconds):
    return np.arange(int(seconds * RATE)) / RATE


def noise(t):
    return rng.standard_normal(len(t))


def band(signal, low, high):
    """Keeps low..high Hz, with soft edges."""
    spectrum = np.fft.rfft(signal)
    f = np.fft.rfftfreq(len(signal), 1 / RATE)
    gain = 1 / (1 + (low / np.maximum(f, 1e-3)) ** 6) / (1 + (f / high) ** 6)
    return np.fft.irfft(spectrum * gain, len(signal))


def swept(t, low, high, width=0.5):
    """Noise whose pitch follows low(t)..high(t): cross-fades between fixed bands."""
    centers = np.geomspace(150, 9000, 14)
    raw = noise(t)
    target = low + (high - low) * t / t[-1]
    out = np.zeros_like(t)
    for c in centers:
        out += band(raw, c * 0.8, c * 1.25) * np.exp(-(np.log2(target / c) / width) ** 2)
    return out


def tone(t, frequency):
    """A sine whose frequency may change over time."""
    return np.sin(2 * np.pi * np.cumsum(np.broadcast_to(frequency, t.shape)) / RATE)


def struck(t, partials):
    """Metal, bells, wood: (frequency, loudness, decay seconds) for each partial."""
    return sum(a * np.sin(2 * np.pi * f * t + rng.uniform(0, 6)) * np.exp(-t / d) for f, a, d in partials)


def rise(t, seconds):
    return np.clip(t / seconds, 0, 1)


def save(name, signal, peak=0.8, loop=False):
    if not loop:
        fade = int(0.01 * RATE)
        signal[-fade:] *= np.linspace(1, 0, fade)
    signal = signal / np.max(np.abs(signal)) * peak
    with wave.open(sys.argv[1] + "/" + name + ".wav", "wb") as f:
        f.setnchannels(1)
        f.setsampwidth(2)
        f.setframerate(RATE)
        f.writeframes((signal * 32767).astype("<i2").tobytes())


def looped(make, seconds, overlap=0.5):
    """Folds the tail over the head, so the end runs into the start without a click."""
    signal = make(time(seconds + overlap))
    n, k = int(seconds * RATE), int(overlap * RATE)
    k = min(k, len(signal) - n)
    x = np.linspace(0, np.pi / 2, k)
    signal[:k] = signal[:k] * np.sin(x) + signal[n:n + k] * np.cos(x)
    return signal[:n]


t = time(0.45)
save("Launch", swept(t, 700, 4200) * rise(t, 0.05) * np.exp(-t / 0.13) + 0.25 * struck(t, [(2900, 1, 0.12), (4350, 0.6, 0.09)]))

save("Flight", looped(lambda t: band(noise(t), 500, 1600) * (1 + 0.25 * tone(t, 7)) + 0.35 * band(noise(t), 2500, 5000), 2), 0.6, loop=True)

for i, base in enumerate((2150, 2480, 1890)):
    t = time(0.9)
    ring = struck(t, [(base * r, a, d) for r, a, d in ((1, 1, 0.30), (1.47, 0.8, 0.22), (2.09, 0.7, 0.16), (2.76, 0.5, 0.11), (3.91, 0.4, 0.06))])
    save("Clash%d" % (i + 1), ring + 1.6 * band(noise(t), 2500, 11000) * np.exp(-t / 0.012))

t = time(0.5)
save("Stone", band(noise(t), 200, 2600) * np.exp(-t / 0.035) + 0.9 * struck(t, [(190, 1, 0.07), (410, 0.5, 0.04)]) + 0.2 * struck(t, [(1700, 1, 0.12)]))

t = time(0.5)
save("Wound", 1.4 * tone(t, 60 + 90 * np.exp(-t / 0.04)) * np.exp(-t / 0.11) + band(noise(t), 300, 1800) * np.exp(-t / 0.05) + 0.4 * swept(t, 3500, 900) * np.exp(-t / 0.08))

t = time(1.0)
glow = sum(tone(t, f * (1 + 0.25 * rise(t, 0.45))) * a for f, a in ((220, 1), (330, 0.7), (441, 0.5), (662, 0.3)))
save("Cast", (glow + 0.5 * swept(t, 400, 3000)) * rise(t, 0.30) ** 2 * np.exp(-np.clip(t - 0.35, 0, None) / 0.16), 0.7)

t = time(1.4)
save("Burst", 1.8 * tone(t, 38 + 95 * np.exp(-t / 0.09)) * np.exp(-t / 0.30) + band(noise(t), 80, 1400) * np.exp(-t / 0.16) + 0.5 * band(noise(t), 1500, 7000) * np.exp(-t / 0.05), 0.9)

t = time(0.9)
flutter = band(noise(t), 1800, 9000) * (0.5 + 0.5 * tone(t, 38)) * np.exp(-t / 0.07)
save("Talisman", flutter + 0.7 * struck(t, [(1320, 1, 0.25), (1980, 0.7, 0.20), (2643, 0.4, 0.14)]) * rise(t, 0.02))

t = time(4.0)
save("Gong", struck(t, [(98, 1, 1.6), (147, 0.8, 1.3), (201, 0.7, 1.1), (263, 0.6, 0.9), (338, 0.5, 0.7), (452, 0.4, 0.5), (611, 0.3, 0.35)]) * (1 + 0.2 * tone(t, 3.1)) + 0.5 * band(noise(t), 200, 2500) * np.exp(-t / 0.05))

# The vein: rising for the near side, falling for the other, and two dull bells as a warning.
for name, notes in (("VeinOurs", (392, 523, 784)), ("VeinTheirs", (466, 370, 277))):
    t = time(1.6)
    signal = np.zeros_like(t)
    for i, base in enumerate(notes):
        start = int(i * 0.13 * RATE)
        signal[start:] += struck(t[:len(t) - start], [(base, 1, 0.45), (base * 2.01, 0.4, 0.25), (base * 3.02, 0.15, 0.12)])
    save(name, signal, 0.6)

t = time(2.0)
signal = np.zeros_like(t)
for start in (0, int(0.4 * RATE)):
    signal[start:] += struck(t[:len(t) - start], [(294, 1, 0.5), (311, 0.7, 0.5), (590, 0.5, 0.3), (883, 0.3, 0.2)])
save("VeinWarning", signal, 0.7)

t = time(0.09)
save("Click", struck(t, [(1250, 1, 0.012), (2500, 0.4, 0.006)]), 0.4)

save("Wind", looped(lambda t: band(noise(t), 90, 520) * (1 + 0.35 * np.sin(2 * np.pi * t / 6) + 0.2 * np.sin(2 * np.pi * t / 4)) + 0.10 * band(noise(t), 700, 1800), 12, 2), 0.5, loop=True)

# The own sword is back: a small clear bell, far above the clash of blades and softer. It stays last, so that the noise in the others does not change.
t = time(0.5)
save("Home", struck(t, [(1568, 1, 0.13), (2352, 0.55, 0.10), (3136, 0.25, 0.06)]) * rise(t, 0.004), 0.4)
