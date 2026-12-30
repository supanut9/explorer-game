"""Animals of the island. Mono one-shots plus a purring loop.

Mammals and water birds: a throat (pulse source) into a moving mouth (formants).
Songbirds: a whistling syrinx, drawn as pitch and loudness curves.
The whale: a slow huge throat, its calls bent around the notes of the island's song.
"""
import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.ndimage import gaussian_filter1d
from scipy.signal import oaconvolve

from swaudio import (SR, TAU, Partials, bank, bp, bubble, bubble_set, click_set, convolve, db, decay, env, events, fade,
                     formants, glottal_table, highshelf, hit, hp, hz, lerp, lowpass_curve, lp, mono, noise, note, peak,
                     peak1, phase_of, read, reverb, ring, rms, rng_for, room, save_loop, save_shot, scatter, secs, shape,
                     smoothstep, tt, tvf, unit, wander, at)


def curve(points, n, log=False):
    """Smooth line through (0..1, value) points."""
    x = np.array([p[0] for p in points], float)
    y = np.array([p[1] for p in points], float)
    if len(points) == 1:
        return np.full(n, y[0])
    c = PchipInterpolator(x, np.log(y) if log else y)(np.linspace(0, 1, n))
    return np.exp(c) if log else c


def outdoors(x, wet=0.12, size="glade"):
    """A breath of open air around a dry sound, folded to mono."""
    rt = {"glade": (0.7, 0.6, 0.35), "valley": (1.8, 1.5, 0.7)}[size]
    ir = room(size, rt=rt, pre=0.012, build=0.02, lo=250, hi=7000, early=9, early_span=0.09)[:, 0]
    w = oaconvolve(x, ir)
    y = np.concatenate([x, np.zeros(len(w) - len(x))])
    return y + wet * w * rms(x) / max(rms(w[: len(x)]), 1e-9)


def join(parts, tail=0.05):
    """parts: (start_s, signal, gain)."""
    n = max(secs(t) + len(s) for t, s, _ in parts) + secs(tail)
    y = np.zeros(n)
    for t, s, g in parts:
        y[secs(t): secs(t) + len(s)] += g * s
    return y


# ---------------------------------------------------------------- throat and mouth

def call(dur, f0, amp, forms, rng, open_q=0.62, tilt=-3.0, jitter=0.008, shimmer=0.06, breath=0.10, rough=0.0,
         trem=None, drive=0.0, parallel=True, fry=0.0, grow=None):
    """One voiced sound. f0 and amp are curves over 0..1. forms: (freq curve, bandwidth, gain dB).
    fry: no two openings of the throat are alike. grow: how far a tremble has set in, over 0..1."""
    n = secs(dur)
    f = curve(f0, n, log=True)
    f = f * (1 + jitter * wander(n, rng, 45, 0.4) + 0.5 * jitter * wander(n, rng, 6, 0.6))
    a = np.clip(curve(amp, n), 0, None) * (1 + shimmer * wander(n, rng, 40, 0.3))
    if trem:
        rate, fm, am = trem
        p = TAU * np.cumsum(rate * (1 + 0.16 * wander(n, rng, 2.6, 0.5))) / SR + rng.uniform(0, TAU)
        w = 0.80 * np.sin(p + 0.55 * np.sin(p + 0.8))                               # it catches and lets go, never a sine
        deep = curve(grow, n) if grow else 1.0
        deep = deep * np.clip(1 + 0.35 * wander(n, rng, 5, 0.4), 0.2, 1.7)
        f = f * (1 + fm * w * deep)
        a = a * np.clip(1 - am * deep * (0.5 - 0.5 * w), 0.04, None)
    ph = phase_of(f, rng.uniform())
    if fry:
        k = np.arange(int(ph[-1]) + 3)
        ph = ph + np.interp(ph, k, 0.055 * fry * rng.normal(0, 1, k.size))
    y = read(glottal_table(float(f.max()), open_q, tilt), ph).astype(float)
    if fry:
        each = np.clip(1 + fry * rng.normal(0, 1, k.size + 2), 0.15, 2.0)
        y *= each[np.clip(np.floor(ph).astype(int), 0, k.size + 1)]
    if rough:                                       # uneven folds: every other pulse differs
        y *= 1 + rough * np.sin(np.pi * ph + 0.6 * wander(n, rng, 8)) + 0.4 * rough * wander(n, rng, 120, 0.2)
    if drive:
        y = np.tanh(y * drive) / np.tanh(drive)
    nz = hp(rng.standard_normal(n), 300, 1)
    y = y + breath * nz * (0.55 + 0.45 * np.sin(TAU * ph)) * np.exp(0.35 * wander(n, rng, 32, 0.3))
    y *= a
    tr = [(curve(q, n) if isinstance(q, list) else q, b, float(db(g))) for q, b, g in forms]
    return fade(formants(y, tr, parallel=parallel), 0.002, 0.012)


def sheep(rng, base=205, dur=1.05, size=1.0, wobble=9.0):
    k = size
    f = [([(0, 330 * k), (.10, 520 * k), (.2, 760 * k), (.8, 730 * k), (1, 560 * k)], 110, 0),
         ([(0, 1050 * k), (.12, 1380 * k), (.25, 1620 * k), (.8, 1560 * k), (1, 1300 * k)], 170, 6),
         (2650 * k, 260, 5), (3500 * k, 340, 0), (4600 * k, 500, -8)]
    y = call(dur, [(0, base * .86), (.12, base * 1.04), (.45, base), (.85, base * .93), (1, base * .80)],
             [(0, 0), (.04, .20), (.10, .34), (.17, .92), (.3, 1), (.62, .80), (.84, .42), (.95, .13), (1, 0)], f, rng,
             open_q=0.46, tilt=-2.2, jitter=0.013, breath=0.24, rough=0.16, trem=(wobble, 0.050, 0.60), drive=0.9, fry=0.20,
             grow=[(0, 0), (.16, .15), (.34, 1), (.8, .85), (1, .45)])
    y = peak(y, 1050 * k, 2.2, -5)                  # nose: a dip between the first two formants
    return highshelf(y, 3600, -3.0)


def quack(rng, base=245, dur=0.17, size=1.0, soft=0.0):
    """A torn reed: hardly two pulses alike, the mouth snapping open and closing slowly."""
    f = [([(0, 480 * size), (.2, 700 * size), (1, 540 * size)], 190, -6), ([(0, 900 * size), (.18, 1330 * size), (.6, 1190 * size), (1, 960 * size)], 210, 0),
         ([(0, 1900 * size), (.25, 2380 * size), (1, 1980 * size)], 300, 1), (3300 * size, 420, -5), (4600 * size, 700, -14)]
    y = call(dur * 1.45, [(0, base * .84), (.10, base * 1.10), (.35, base * 1.02), (.75, base * .86), (1, base * .70)],
             [(0, 0), (.035, .75), (.12, 1), (.34, .74), (.6, .36), (.82, .12), (1, 0)], f, rng, open_q=0.36, tilt=-2.0 - 3 * soft,
             jitter=0.030, shimmer=0.16, breath=0.42, rough=0.38, drive=1.3, fry=0.40)
    return hp(lp(y, 6200 - 2800 * soft, 1), 330, 2)


def meow(rng, dur, f0, vowel, amp, breath=0.07, trem=None, size=1.0):
    f1, f2 = vowel
    f = [([(t, v * size) for t, v in f1], 150, 0), ([(t, v * size) for t, v in f2], 200, 6),
         (3300 * size, 300, 0), (4700 * size, 420, -6), (6300 * size, 700, -14)]
    return call(dur, f0, amp, f, rng, open_q=0.46, tilt=-2.6, jitter=0.008, shimmer=0.07, breath=breath * 2.0, trem=trem, fry=0.075)


def yip(rng, dur, lo, hi, end, size=1.0, breath=0.18, rough=0.10, soft=0.0):
    f = [([(0, 620 * size), (.35, 1080 * size), (1, 700 * size)], 190, 0),
         ([(0, 1650 * size), (.4, 2250 * size), (1, 1750 * size)], 260, 5), (3500 * size, 420, -3), (5000 * size, 700, -12)]
    return call(dur, [(0, lo), (.35, hi), (1, end)], [(0, 0), (.10, .8), (.35, 1), (.7, .55), (1, 0)], f, rng,
                open_q=0.46, tilt=-2.6 - 3 * soft, jitter=0.016, shimmer=0.12, breath=breath * 1.35, rough=rough, drive=0.8, fry=0.16)


def bark(rng, dur=0.19, lo=330, hi=520, end=260, size=1.0, soft=0.0):
    y = yip(rng, dur, lo, hi, end, size * 0.74, breath=0.85, rough=0.55, soft=soft)
    y = np.tanh(1.3 * y / np.abs(y).max()) * (1 + 0.20 * wander(len(y), rng, 90, 0.3))
    k = secs(0.05)
    huff = bp(rng.standard_normal(k), 350, 1900, 1) * decay(k, 0.05, 0.006)
    y[:k] += 0.35 * huff * rms(y) / rms(huff)
    chest = bank(hit(4, len(y)), [(150 * size, 1, .12), (240 * size, .7, .09)])
    return y + 0.5 * chest / np.abs(chest).max() * np.abs(y).max()


# ---------------------------------------------------------------- frogs, owls, gulls

def croak(rng, dur, pulse, carriers, amp, bend=(1, 1), knock=0.004):
    """A string of throat clicks ringing a balloon of air."""
    n = secs(dur)
    rate = curve([(0, pulse * bend[0]), (1, pulse * bend[1])], n)
    ph = np.cumsum(rate * (1 + 0.03 * wander(n, rng, 12))) / SR
    k = np.flatnonzero(np.diff(np.floor(ph)) > 0)
    x = np.zeros(n)
    x[k] = curve(amp, n)[k] * rng.uniform(0.85, 1.12, k.size)
    x = oaconvolve(x, hit(0.35))[:n]
    lift = curve([(0, 1.0), (1, bend[1] / bend[0])], n)
    y = np.zeros(n + secs(0.06))
    x = np.concatenate([x, np.zeros(secs(0.06))])
    for f, a, t in carriers:
        y += a * ring(x, f, t)
    y += knock * bp(rng.standard_normal(y.size), 700, 3500, 1) * np.interp(np.arange(y.size), np.arange(n), curve(amp, n))
    return hp(y, 0.62 * carriers[0][0], 2)


def hoot(rng, dur, f, bend=0.03, vib=0.0, amp=None):
    n = secs(dur)
    fr = f * (1 - bend + bend * curve([(0, 0), (.18, 1), (.7, 1), (1, .3)], n)) * (1 + 0.0025 * wander(n, rng, 20, 0.5))
    if vib:
        fr = fr * (1 + 0.012 * vib * np.sin(TAU * 7.4 * tt(n)) * curve([(0, 0), (.4, .3), (1, 1)], n))
    a = np.clip(curve(amp or [(0, 0), (.14, .8), (.4, 1), (.75, .7), (1, 0)], n), 0, None)
    if vib:
        a = a * (1 - 0.22 * vib * (0.5 + 0.5 * np.sin(TAU * 7.4 * tt(n) + 1)) * curve([(0, 0), (.4, .3), (1, 1)], n))
    ph = phase_of(fr)
    y = np.sin(TAU * ph) + 0.085 * np.sin(2 * TAU * ph + 0.7) + 0.05 * np.sin(3 * TAU * ph + 1.9) + 0.012 * np.sin(4 * TAU * ph)
    nz = bp(rng.standard_normal(n), f * 0.7, f * 1.6, 1) * 0.10 + bp(rng.standard_normal(n), 900, 3000, 1) * 0.018
    return fade((y + nz) * a ** 1.4, 0.01, 0.02)


def gull(rng, dur, f0, amp, bright=0.0, rough=0.12):
    f = [([(0, 880), (.25, 1320), (.8, 1120), (1, 860)], 340, 2), ([(0, 2000), (.3, 2550), (1, 2000)], 480, -2),
         (3900, 650, -9 + bright), (5800, 900, -18 + bright)]
    y = call(dur, f0, amp, f, rng, open_q=0.5, tilt=-2.6, jitter=0.016, shimmer=0.12, breath=0.26, rough=rough + .12, drive=0.9, fry=0.17)
    n = len(y)
    torn = np.clip(wander(n, rng, 7, 0.4) - .5, 0, 1.2)                             # now and then the cry breaks
    return y * (1 - .45 * torn * (.5 + .5 * np.sin(np.pi * np.cumsum(curve(f0, n, log=True)) / SR)))


# ---------------------------------------------------------------- songbirds

def chirp(rng, dur, f, a=None, h2=0.05, jit=0.0035, trill=None, buzz=None):
    """One syllable: pitch curve in Hz over 0..1, optional fast trill (rate, depth) and buzz (rate, depth)."""
    n = secs(dur)
    fr = curve(f, n, log=True) * (1 + jit * wander(n, rng, 70, 0.4))
    if trill:
        fr = fr * (1 + trill[1] * np.sin(TAU * trill[0] * tt(n) + rng.uniform(0, TAU)))
    am = np.clip(curve(a or [(0, 0), (.12, .85), (.45, 1), (.8, .7), (1, 0)], n), 0, None)
    am = am * (1 + 0.10 * wander(n, rng, 60, 0.4))
    if buzz:
        am = am * (1 - buzz[1] * (0.5 + 0.5 * np.sin(TAU * buzz[0] * tt(n))))
    ph = phase_of(fr, rng.uniform())
    loud = am / max(am.max(), 1e-9)
    y = np.sin(TAU * ph) + h2 * (.4 + .9 * loud) * np.sin(2 * TAU * ph + 0.9) + 0.25 * h2 * loud * np.sin(3 * TAU * ph + 0.3)
    c = float(fr.mean())
    y += 0.055 * bp(rng.standard_normal(n), c * .72, min(c * 1.45, 15000), 1) * (1.5 - .8 * loud)
    return fade(y * am ** 1.15, 0.0015, 0.004)


def thrush(rng, notes, twitter=True, gap=0.045):
    """song_a: mellow flute-like phrase. notes: (length, start pitch, middle, end) in Hz."""
    parts, t = [], 0.0
    for d, f1, f2, f3 in notes:
        d *= rng.uniform(0.93, 1.07)
        q = rng.uniform(0.985, 1.015)
        trill = (rng.uniform(22, 30), 0.012) if d > 0.2 and rng.random() < 0.5 else None
        w = lambda: rng.uniform(.984, 1.014)
        parts.append((t, chirp(rng, d, [(0, f1 * q), (.2, f2 * q), (.4, f2 * q * w()), (.6, f2 * q * w()), (.8, f2 * q * w()), (1, f3 * q)],
                               [(0, 0), (.10, rng.uniform(.6, .9)), (.35, 1), (.6, rng.uniform(.7, 1)), (.8, .8), (1, 0)],
                               rng.uniform(.03, .08), 0.004, trill), rng.uniform(.8, 1)))
        t += d + gap * rng.uniform(0.6, 1.7)
    if twitter:
        t += 0.02
        for i in range(rng.integers(5, 9)):
            d = rng.uniform(0.022, 0.05)
            f = rng.uniform(3600, 5600)
            parts.append((t, chirp(rng, d, [(0, f * rng.uniform(.8, 1.25)), (.5, f), (1, f * rng.uniform(.75, 1.2))], h2=0.03), rng.uniform(.10, .26)))
            t += d + rng.uniform(0.008, 0.035)
    return join(parts)


def titmouse(rng, pair, reps, step, lengths=(0.085, 0.10), rise=0.0):
    """song_b: clear see-saw notes, 'tea-cher tea-cher'."""
    parts, t = [], 0.0
    for i in range(reps):
        q = 1 + rise * i / max(reps - 1, 1) + rng.normal(0, 0.003)
        g = 0.72 + 0.28 * min(1, i / 1.5)
        for f, d in zip(pair, lengths):
            f = f * q
            parts.append((t, chirp(rng, d, [(0, f * 1.10), (.18, f * 1.01), (.8, f), (1, f * .94)],
                                   [(0, 0), (.08, .8), (.3, 1), (.8, .85), (1, 0)], 0.04, 0.002), g * (1 if f == max(pair) else .85)))
            t += d + step
        t += step * 0.9
    return join(parts)


def finch(rng, top, low, count, start=0.095, end=0.048, flourish=True, up=False):
    """song_c: a trill that tumbles downhill and speeds up, then a flick at the end."""
    parts, t = [], 0.0
    for i in range(count):
        u = i / (count - 1)
        c = top * (low / top) ** (u if not up else 1 - u)
        d = lerp(0.058, 0.032, u) * rng.uniform(0.95, 1.05)
        parts.append((t, chirp(rng, d, [(0, c * 1.34), (.25, c * 1.12), (.7, c * .86), (1, c * .80)],
                               [(0, 0), (.15, 1), (.5, .8), (1, 0)], 0.05), 0.35 + 0.65 * min(1, u * 1.8)))
        t += lerp(start, end, u ** 0.8)
    if flourish:
        t += 0.012
        parts.append((t, chirp(rng, 0.085, [(0, low * 1.1), (.4, low * 1.75), (1, low * 1.2)], h2=0.06), 1.0))
        parts.append((t + 0.10, chirp(rng, 0.12, [(0, low * 1.25), (.3, low * .92), (.7, low * 1.02), (1, low * .86)], h2=0.07, trill=(45, .03)), .95))
        parts.append((t + 0.235, chirp(rng, 0.05, [(0, low * 1.5), (1, low * 1.9)], h2=0.03), .5))
    return join(parts)


D6, E6, FS6, A6, B6 = (float(hz(note(q))) for q in ("D6", "E6", "F#6", "A6", "B6"))


def song(kind, i, rng):
    """The recorded songs, also used (from a distance) by the meadow and forest beds."""
    if kind == "a":
        if i == 1:
            return thrush(rng, [(.20, 2050, 2380, 2250), (.26, 1700, 1760, 1720), (.13, 2300, 2700, 2500), (.30, 2050, 1980, 1700)])
        if i == 2:
            return thrush(rng, [(.12, 1900, 2150, 2100), (.12, 1900, 2150, 2100), (.28, 2650, 2560, 2300), (.22, 1600, 1840, 1900)])
        # the third song remembers the island's five notes
        return thrush(rng, [(.24, D6 * .96, D6, D6 * 1.02), (.10, E6 * .97, E6, E6 * 1.03), (.30, A6 * .93, A6, A6 * .99),
                            (.16, FS6 * 1.04, FS6, FS6), (.36, B6 * .92, B6, B6 * .97)], gap=0.03)
    if kind == "b":
        if i == 1:
            return titmouse(rng, (4350, 3300), 4, 0.034)
        if i == 2:
            return titmouse(rng, (3750, 3150), 2, 0.05, (0.26, 0.30))
        return titmouse(rng, (3500, 4600), 5, 0.024, (0.055, 0.075), 0.02)
    if i == 1:
        return finch(rng, 4700, 2900, 13)
    if i == 2:
        return finch(rng, 4100, 3300, 9, 0.085, 0.060)
    return finch(rng, 5000, 2700, 17, 0.080, 0.040)


# ---------------------------------------------------------------- whale

def whale_call(rng, dur, line, amp, cry=None, creak=0.0, size=1.0, vib=(3.6, 0.012), space=True, tail=3.2):
    """A throat the size of a boat. line: (0..1, midi) glide; cry: optional second voice above."""
    n = secs(dur)
    m = gaussian_filter1d(curve(line, n), SR * 0.045)
    m = m + 0.10 * wander(n, rng, 1.6, 0.7)
    sway = curve([(0, 0), (.35, .5), (.8, 1), (1, .8)], n)
    m = m + 12 * np.log2(1 + vib[1] * np.sin(TAU * np.cumsum(vib[0] * (1 + 0.12 * wander(n, rng, 0.7))) / SR) * sway)
    f = hz(m)
    a = np.clip(curve(amp, n), 0, None)
    a = a * (1 + 0.10 * wander(n, rng, 2.2, 0.6))
    ph = phase_of(f, 0.2)
    waves = Partials(ph)
    y = np.zeros(n)
    # the mouth of a cave: broad resonances that open as the call swells
    r1 = curve([(0, 150), (.3, 260), (.65, 330), (1, 180)], n) * size
    r2 = curve([(0, 420), (.35, 760), (.7, 900), (1, 480)], n) * size
    for k in range(1, 15):
        fk = k * f
        g = (np.exp(-0.5 * (np.log2(fk / r1) / 0.75) ** 2) + 0.42 * np.exp(-0.5 * (np.log2(fk / r2) / 0.42) ** 2)
             + 0.05 * (fk / 300) ** -1.0)
        g = g * (0.45 + 0.55 * a) ** (0.5 * k ** 0.5) * (1 + 0.18 * wander(n, rng, 2.5, 0.5))
        y += waves.next(rng.uniform(0, 1.0)) * g / k ** 0.35
    sub = np.sin(np.pi * ph) * 0.55 + 0.25 * np.sin(np.pi * ph * 3)                 # an octave below: chest
    y = y + sub * (0.6 + 0.4 * a)
    if creak:                                                                     # folds rattling slowly
        rate = curve([(0, 26), (.5, 17), (1, 11)], n) * (1 + 0.06 * wander(n, rng, 4))
        p = np.cumsum(rate) / SR
        pulse = np.exp(-((p - np.floor(p)) * 5.5))
        y = y * (1 - creak + creak * 1.6 * pulse)
    y *= a ** 1.25
    if cry:
        pts, ca = cry
        cm = gaussian_filter1d(curve(pts, n), SR * 0.03) + 0.07 * wander(n, rng, 3, 0.6)
        cp = phase_of(hz(cm))
        e = np.clip(curve(ca, n), 0, None)
        c = np.sin(TAU * cp) + 0.34 * np.sin(2 * TAU * cp + .6) + 0.16 * np.sin(3 * TAU * cp + 1.2) + 0.06 * np.sin(4 * TAU * cp)
        y += 0.95 * c * e * (1 + 0.16 * wander(n, rng, 7, 0.4))
    breath = tvf(noise(n, rng, tilt=-4), lambda t, q: np.exp(-0.5 * (np.log2(np.maximum(q, 1) / at(2.2 * r1, t)) / 0.8) ** 2), 2048)
    y += 0.20 * unit(breath) * a ** 0.8 * rms(y)
    y = np.tanh(0.45 * y / max(rms(y), 1e-9)) / 0.45
    if not space:
        return y
    deep = room("deep", rt=(6.5, 4.2, 1.0), pre=0.09, build=0.16, lo=45, hi=2600, early=9, early_span=0.42, early_gain=0.7)[:, 0]
    x = np.concatenate([y, np.zeros(secs(tail))])
    w = oaconvolve(x, deep)[: len(x)]
    far = np.zeros(len(x))
    for d, g in ((0.62, 0.20), (1.31, 0.11), (2.07, 0.06)):                         # answers from far cliffs
        far[secs(d):] += g * lp(x, 700, 1)[: len(x) - secs(d)]
    out = 0.75 * x + far + 0.60 * w * rms(y) / max(rms(w[: n]), 1e-9)
    return fade(out, 0.05, min(2.4, tail * 0.75))


# ---------------------------------------------------------------- the list

def shot(name, level=-15.0, **kw):
    def deco(fn):
        MAKE[name] = lambda: save_shot("Creatures", name, fn(rng_for("creature", name)), level, **kw)
        return fn
    return deco


MAKE = {}
shot("sheep_1")(lambda r: outdoors(sheep(r, 198, 1.05, 1.0, 9.0), 0.10))
shot("sheep_2")(lambda r: outdoors(sheep(r, 232, 0.78, 1.06, 10.2), 0.10))
shot("sheep_3")(lambda r: outdoors(sheep(r, 372, 0.72, 1.26, 11.0), 0.10))          # lamb
shot("duck_1")(lambda r: outdoors(quack(r, 250, 0.19), 0.10))
shot("duck_2")(lambda r: outdoors(join([(0, quack(r, 262, 0.20), 1.0), (.27, quack(r, 250, 0.16), .8), (.49, quack(r, 240, 0.15), .62),
                                        (.70, quack(r, 230, 0.13), .42)]), 0.10))
shot("duck_3")(lambda r: outdoors(join([(q, quack(r, 215 + 12 * np.sin(i * 2.1), 0.075, 0.95, 0.8), .55 + .4 * np.sin(np.pi * (i + .5) / 6))
                                        for i, q in enumerate(np.cumsum([0, .115, .105, .12, .11, .13]))]), 0.10))
shot("cat_meow_1")(lambda r: outdoors(meow(
    r, 0.82, [(0, 430), (.18, 610), (.42, 690), (.75, 560), (1, 420)],
    ([(0, 330), (.16, 520), (.38, 980), (.65, 860), (1, 430)], [(0, 1500), (.18, 2350), (.42, 1900), (.7, 1250), (1, 900)]),
    [(0, 0), (.08, .35), (.25, .85), (.45, 1), (.75, .7), (1, 0)]), 0.08))
shot("cat_meow_2")(lambda r: outdoors(join([
    (0, meow(r, 0.24, [(0, 330), (.6, 420), (1, 520)], ([(0, 380), (1, 560)], [(0, 1500), (1, 2100)]),
             [(0, 0), (.2, .7), (.7, .8), (1, .4)], 0.10, (27, 0.02, 0.75)), .8),
    (.215, meow(r, 0.26, [(0, 520), (.5, 740), (1, 820)], ([(0, 560), (.5, 860), (1, 640)], [(0, 2100), (.5, 2250), (1, 2050)]),
                [(0, .4), (.25, 1), (.7, .75), (1, 0)]), 1.0)]), 0.08))
shot("fox_1")(lambda r: outdoors(join([(0, yip(r, 0.13, 560, 930, 620, 1.05), .9), (.21, yip(r, 0.15, 600, 1010, 580, 1.05), 1.0)]), 0.12))
shot("fox_2")(lambda r: outdoors(join([(0, yip(r, 0.16, 520, 880, 560, 1.05), 1.0),
                                       (.24, yip(r, 0.30, 760, 840, 610, 1.1, 0.22, 0.03, 0.8), .45)]), 0.12))
shot("fox_3")(lambda r: outdoors(join([(q, yip(r, 0.095, 470 + 40 * i, 760 + 55 * i, 540, 1.0, 0.22, 0.06, 0.4), .6 + .13 * i)
                                       for i, q in enumerate((0, .145, .275, .42))]), 0.12))
shot("dog_1")(lambda r: outdoors(join([(0, bark(r, 0.18, 340, 520, 270), 1.0), (.33, bark(r, 0.20, 330, 490, 250), .92)]), 0.12))
shot("dog_2")(lambda r: outdoors(join([(0, bark(r, 0.15, 230, 300, 190, 0.9, 0.9), .7), (.30, bark(r, 0.19, 320, 470, 250, 1.0, 0.3), 1.0)]), 0.12))
shot("frog_1")(lambda r: outdoors(join([
    (0, croak(r, 0.12, 78, [(1050, 1, .016), (1480, .6, .012), (2350, .35, .008)], [(0, 0), (.3, .8), (1, .5)]), .8),
    (.155, croak(r, 0.24, 84, [(1160, 1, .016), (1690, .7, .012), (2560, .4, .008)], [(0, .2), (.5, 1), (.85, .9), (1, 0)], (0.95, 1.12)), 1.0)]), 0.14))
shot("frog_2")(lambda r: outdoors(croak(r, 0.62, 42, [(230, 1, .030), (410, .8, .022), (640, .5, .014), (1100, .18, .008)],
                                        [(0, 0), (.25, .7), (.6, 1), (.85, .8), (1, 0)], (0.9, 1.15), 0.002), 0.14))
shot("frog_3")(lambda r: outdoors(join([(q, croak(r, 0.055, 120, [(780, 1, .022), (1260, .5, .014), (1900, .2, .008)],
                                                  [(0, .6), (.4, 1), (1, .2)]), g) for q, g in ((0, .8), (.17, 1.0), (.33, .7))]), 0.14))
shot("owl_1")(lambda r: outdoors(join([(0, hoot(r, 0.42, 392, 0.05), .75), (.95, hoot(r, 0.13, 372, 0.05), .5), (1.15, hoot(r, 0.15, 380, 0.05), .6),
                                       (1.40, hoot(r, 0.95, 398, 0.05, 1.0), 1.0)]), 0.40, "valley"))
shot("owl_2")(lambda r: outdoors(join([(0, hoot(r, 0.34, 352, 0.06), .85), (.62, hoot(r, 0.62, 340, 0.05, 0.6), 1.0)]), 0.40, "valley"))
shot("gull_1", -16.5)(lambda r: outdoors(gull(r, 0.68, [(0, 610), (.07, 760), (.14, 1090), (.42, 1040), (.75, 840), (1, 640)],
                                       [(0, 0), (.05, .45), (.15, 1), (.42, .85), (.72, .40), (1, 0)]), 0.22, "valley"))
shot("gull_2", -16.5)(lambda r: outdoors(join([(q, gull(r, d, [(0, 700 * p), (.16, 1130 * p), (.5, 1060 * p), (1, 700 * p)], [(0, 0), (.12, 1), (.42, .8), (.75, .32), (1, 0)]), g)
                                        for q, d, p, g in ((0, .24, .96, .7), (.30, .22, 1.02, .95), (.57, .21, 1.03, 1), (.83, .20, 1.0, .85), (1.08, .22, .95, .6))]), 0.20, "valley"))
shot("gull_3", -16.5)(lambda r: outdoors(gull(r, 0.95, [(0, 560), (.2, 760), (.45, 930), (.7, 850), (1, 580)],
                                       [(0, 0), (.12, .4), (.42, 1), (.7, .62), (.88, .22), (1, 0)], -4, 0.05), 0.27, "valley"))
for _k in "abc":
    for _i in (1, 2, 3):
        shot(f"song_{_k}_{_i}", -16.0)(lambda r, k=_k, i=_i: outdoors(song(k, i, r), 0.13))
shot("deer_1")(lambda r: outdoors(lp(call(
    0.46, [(0, 300), (.3, 395), (.7, 360), (1, 270)], [(0, 0), (.15, .7), (.45, 1), (.8, .6), (1, 0)],
    [([(0, 420), (.3, 620), (1, 470)], 130, 0), ([(0, 1500), (.35, 1950), (1, 1600)], 190, -6), (2800, 300, -14)],
    r, open_q=0.68, tilt=-5, breath=0.20, rough=0.05, trem=(11, 0.012, 0.18)), 5000, 1), 0.12))


@shot("rabbit_1", -17.0)
def rabbit(r):
    sniff = lambda d: bp(r.standard_normal(secs(d)), 1500, 6500, 1) * env([(0, 0), (d * .35, 1), (d, 0)], secs(d))
    squeak = call(0.075, [(0, 640), (.4, 980), (1, 700)], [(0, 0), (.3, 1), (1, 0)], [(1150, 260, 0), (2600, 420, -8)],
                  r, open_q=0.7, tilt=-6, breath=0.25)
    squeak /= np.abs(squeak).max()
    foot = bank(hit(3.5, secs(0.2)), [(82, 1, .14), (131, .6, .09), (210, .3, .05)])
    foot = foot / np.abs(foot).max() + 0.10 * lp(r.standard_normal(secs(0.2)), 900, 1) * decay(secs(0.2), 0.05, 0.002)
    return outdoors(join([(0, sniff(.055), .22), (.105, sniff(.05), .26), (.20, sniff(.055), .20), (.32, squeak, .42), (.44, squeak, .30), (.66, foot, .85)]), 0.10)


def cat_purr():
    """A loop of two slow breaths. The muscle flutters about 25 times a second, in and out."""
    r = rng_for("creature", "cat_purr")
    n = 4096 * 60                                             # 5.57 s
    u = np.arange(n) / n * 2                                  # two breaths
    out = np.sin(np.pi * np.clip((u % 1) / 0.56, 0, 1)) ** 0.45
    inn = np.sin(np.pi * np.clip(((u % 1) - 0.58) / 0.40, 0, 1)) ** 0.5
    rate = 25.4 * out + 27.6 * inn + 25 * (1 - np.maximum(out, inn))
    rate *= 1 + 0.03 * wander(n, r, 5, 0.7, loop=True)
    rate *= round(rate.mean() * n / SR) / (rate.mean() * n / SR)          # whole number of flutters
    ph = np.cumsum(rate) / SR
    k = np.flatnonzero(np.diff(np.floor(ph)) > 0)
    kernels = []
    for i in range(16):
        m = secs(0.075)
        x = bank(hit(r.uniform(2.2, 3.4), m), [(58, 1.0, .05), (104, .9, .045), (176, .7, .035), (262, .45, .028),
                                              (410, .26, .02), (690, .12, .013), (1150, .05, .009)])
        rasp = noise(m, r, tilt=-5, lo=150, hi=1100, order=2) * env([(0, 0), (.006, 1), (.03, .25), (.07, 0)], m)
        kernels.append(x / np.abs(x).max() + 0.24 * rasp * r.uniform(.7, 1.3))
    a = 1.0 * out + 0.72 * inn
    y = scatter(n, k, a[k] * r.uniform(0.82, 1.15, k.size), kernels, r, loop=True)
    # the inward breath is thinner
    y = y * (1 - 0.5 * inn) + 0.75 * inn * hp(y, 210, 1, loop=True)
    air = noise(n, r, tilt=-5, lo=300, hi=2000, loop=True) * (0.7 * out + 1.0 * inn) * 0.022
    return save_loop("Creatures", "cat_purr", lp(y + air, 2600, 2, loop=True), -20.0, top=-3.0, lowcut=35)


MAKE["cat_purr"] = cat_purr

shot("whale_song_1", -14.0, lowcut=44, fin=0.05, fout=0.8, floor=-48)(lambda r: whale_call(
    r, 5.0, [(0, 45.0), (.09, 48.5), (.20, 50), (.29, 50.4), (.37, 52), (.52, 57), (.73, 57.3), (.86, 54.2), (1, 47.5)],
    [(0, 0), (.08, .35), (.3, .6), (.5, .95), (.7, 1), (.88, .55), (1, 0)],
    cry=([(0, 62), (.4, 64), (.55, 69), (.8, 69), (1, 65)], [(0, 0), (.42, 0), (.6, .34), (.78, .28), (.95, .05), (1, 0)]), tail=3.2))
shot("whale_song_2", -14.0, lowcut=44, fin=0.05, fout=0.8, floor=-48)(lambda r: whale_call(
    r, 4.6, [(0, 49.0), (.13, 53.6), (.29, 54.2), (.46, 59), (.67, 59.4), (.83, 56), (1, 49.5)],
    [(0, 0), (.10, .45), (.28, .6), (.5, 1), (.72, .9), (.9, .4), (1, 0)],
    cry=([(0, 66), (.3, 66), (.5, 71), (.76, 71), (1, 67)], [(0, 0), (.3, .02), (.52, .42), (.74, .30), (.95, .03), (1, 0)]), tail=3.0))
shot("whale_song_3", -14.0, lowcut=33, fin=0.05, fout=0.9, floor=-48)(lambda r: whale_call(
    r, 6.2, [(0, 53.0), (.10, 50.5), (.30, 45.4), (.50, 40.8), (.68, 38.1), (.84, 38), (1, 43.5)],
    [(0, 0), (.08, .5), (.25, .95), (.5, .8), (.68, 1), (.86, .7), (1, 0)], creak=0.55, size=0.8, vib=(2.7, 0.010), tail=3.6))
shot("whale_song_4", -14.0, lowcut=44, fin=0.05, fout=0.8, floor=-48)(lambda r: whale_call(
    r, 3.7, [(0, 50.5), (.17, 56.6), (.34, 61.5), (.49, 66), (.62, 64.4), (.81, 59.5), (1, 52)],
    [(0, 0), (.14, .5), (.38, .9), (.55, 1), (.8, .55), (1, 0)], size=1.25, vib=(4.4, 0.016),
    cry=([(0, 66), (.35, 73), (.5, 78), (.64, 76.4), (.82, 71.5), (1, 64)], [(0, 0), (.3, .05), (.5, .5), (.72, .30), (.95, .02), (1, 0)]), tail=2.8))


# ---------------------------------------------------------------- dolphins

def whistle(r, parts, breath=0.05):
    """A whistle through water and air: one line that never stands still. parts: (start_s, length_s, pitch curve in Hz, loudness)."""
    out = []
    for t, d, f, g in parts:
        n = secs(d)
        y = chirp(r, d, f, [(0, 0), (.10, .55), (.32, 1), (.62, .86), (.86, .42), (1, 0)], h2=0.16, jit=0.0028, trill=(r.uniform(7.5, 9.5), 0.012))
        fr = curve(f, n, log=True)
        low = np.sin(TAU * phase_of(fr * 0.5, r.uniform())) * curve([(0, 0), (.2, 1), (.7, .7), (1, 0)], n)       # a warm octave below, hardly there
        air = bp(r.standard_normal(n), 1400, 5200, 1)
        out.append((t, y + 0.10 * low + breath * air * curve([(0, 0), (.15, 1), (.7, .5), (1, 0)], n), g))
    return lp(join(out), 7000, 1)


def creak(r, dur, rate, f, amp, soft=4800):
    """Clicks so close together that they become a creaking voice. rate: clicks a second over 0..1."""
    n = secs(dur)
    ph = np.cumsum(curve(rate, n, log=True) * (1 + 0.05 * wander(n, r, 18, 0.5))) / SR
    k = np.flatnonzero(np.diff(np.floor(ph)) > 0)
    fr, am = curve(f, n, log=True), np.clip(curve(amp, n), 0, None)
    y = np.zeros(n + secs(0.06))
    for i in k:
        c, m = fr[i] * r.uniform(0.96, 1.04), secs(0.034)
        x = bank(hit(r.uniform(0.35, 0.55), m), [(c, 1.0, .013), (c * 1.62, .55, .009), (c * 2.35, .22, .006), (c * 0.42, .45, .016)])
        y[i: i + m] += x / np.abs(x).max() * am[i] * r.uniform(.8, 1.12)
    return lp(y, soft, 1)


def blow(r, out, size=1.0):
    """Breath out through a wet hole, a short breath in, and the drops that fall back."""
    n = secs(out)
    puff = bp(r.standard_normal(n), 240 / size, 2600, 1) * env([(0, 0), (.018, 1), (.07, .80), (out * .55, .30), (out, 0)], n)
    puff += 0.55 * bp(r.standard_normal(n), 1800, 6500, 1) * env([(0, 0), (.012, 1), (.05, .5), (out * .6, .12), (out, 0)], n)
    puff *= 1 + 0.45 * wander(n, r, 55, 0.3) * env([(0, 0), (.05, .4), (out, 1)], n)                              # lips of water flutter in it
    thump = lp(r.standard_normal(n), 260, 2) * env([(0, 0), (.012, 1), (.09, .2), (.16, 0), (out, 0)], n)
    m = secs(0.19)
    gasp = bp(r.standard_normal(m), 900, 3600, 1) * env([(0, 0), (.09, 1), (.15, .55), (.19, 0)], m)
    q = secs(0.75)
    k = np.sort((r.random(30) ** 1.7 * (q - secs(.05))).astype(int))
    fall = scatter(q, k, r.uniform(.15, .7, 30) ** 1.6 * (1 - .85 * k / q), bubble_set(r, 900, 3200, 12), r)
    return join([(0, puff / np.abs(puff).max(), 1.0), (0, thump / np.abs(thump).max(), .5), (out * .86, gasp / np.abs(gasp).max(), .26), (.14, fall / max(np.abs(fall).max(), 1e-9), .13)])


shot("dolphin_whistle_1", -17.5)(lambda r: outdoors(whistle(r, [
    (0, .60, [(0, 1500), (.18, 1620), (.45, 2350), (.68, 2900), (.84, 2760), (1, 2450)], 1.0)]), 0.30, "valley"))
shot("dolphin_whistle_2", -17.5)(lambda r: outdoors(whistle(r, [
    (0, .30, [(0, 2500), (.3, 2280), (.7, 1650), (1, 1560)], .75), (.27, .50, [(0, 1560), (.3, 2050), (.62, 2950), (.85, 3080), (1, 2900)], 1.0)]), 0.30, "valley"))
shot("dolphin_whistle_3", -17.5)(lambda r: outdoors(whistle(r, [
    (0, .24, [(0, 1800), (.45, 2600), (1, 1900)], .8), (.22, .25, [(0, 1900), (.45, 2820), (1, 2050)], 1.0),
    (.45, .42, [(0, 2050), (.28, 2980), (.6, 2350), (1, 1700)], .85)]), 0.30, "valley"))
shot("dolphin_click_1", -18.0)(lambda r: outdoors(creak(r, .78, [(0, 17), (.35, 30), (.72, 74), (1, 96)], [(0, 1250), (.5, 1500), (1, 2100)],
                                                       [(0, .45), (.3, .8), (.7, 1), (.92, .6), (1, .1)]), 0.16))
shot("dolphin_click_2", -18.0)(lambda r: outdoors(join([
    (0, creak(r, .26, [(0, 44), (.5, 58), (1, 46)], [(0, 1150), (.5, 1750), (1, 1250)], [(0, .3), (.4, 1), (1, .15)]), .85),
    (.30, creak(r, .24, [(0, 46), (.5, 62), (1, 50)], [(0, 1200), (.5, 1900), (1, 1350)], [(0, .3), (.4, 1), (1, .15)]), 1.0),
    (.58, creak(r, .34, [(0, 52), (.4, 60), (1, 26)], [(0, 1300), (.4, 1850), (1, 1050)], [(0, .3), (.3, 1), (1, .1)]), .8)]), 0.16))
shot("dolphin_blow_1", -16.0)(lambda r: outdoors(blow(r, .42), 0.12))
shot("dolphin_blow_2", -16.0)(lambda r: outdoors(blow(r, .33, 1.15), 0.12))


@shot("fish_jump", -15.0)
def fish_jump(r):
    from sfx import splash                                    # same water as the rest of the world
    out = splash(r, 0.35, size=0.35, body=0.4)
    back = splash(r, 0.9, size=0.6, body=1.0)
    tail = bp(r.standard_normal(secs(.10)), 900, 5000, 1) * env([(0, 0), (.02, 1), (.05, .3), (.07, .8), (.1, 0)], secs(.10)) * .05
    return outdoors(join([(0, out, .5), (.10, tail, 1.0), (.44, back, 1.0)]), 0.10)
