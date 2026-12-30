"""Villagers' voices: tiny friendly nonsense syllables, made to be chained while text appears.

One syllable is a soft consonant opening into a vowel, 95 to 155 ms long. A glottal pulse runs
through five moving formants; the lips or tongue add a short murmur, a puff or a breath. Each
speaker has ten syllables that sit on neighbouring pitches of a pentatonic scale, so a random
string of them has the up and down of a contented sentence.
"""
import numpy as np

from creatures import curve
from swaudio import (SR, TAU, bp, db, fade, formants, glottal_table, highshelf, hp, hz, lp, noise, note, peak1, phase_of, read, rms,
                     rng_for, save_shot, secs, smoothstep, tt, unit, wander)

MAKE = {}

# vowel targets for a relaxed adult male; other speakers scale them up
VOWEL = {"a": (720, 1180, 2500), "e": (500, 1750, 2520), "i": (315, 2150, 2850), "o": (460, 850, 2450), "u": (340, 900, 2300),
         "ae": (640, 1580, 2450), "uh": (560, 1180, 2430), "eh": (570, 1650, 2500)}

# where the mouth starts for each consonant: formants, murmur level, how fast it opens (s)
START = {"m": ((260, 950, 2200), .42, .030), "n": ((270, 1550, 2450), .40, .028), "b": ((230, 800, 2150), .0, .020), "d": ((260, 1650, 2600), .0, .022),
         "w": ((290, 650, 2250), .60, .048), "l": ((340, 1250, 2700), .55, .030), "y": ((270, 2150, 2900), .60, .045), "h": (None, .0, .022),
         "g": ((250, 1900, 2350), .0, .026), "p": ((250, 850, 2200), .0, .020)}

WORDS = [("m", "a", "a"), ("n", "o", "u"), ("b", "ae", "eh"), ("w", "eh", "i"), ("l", "a", "uh"), ("d", "o", "u"), ("h", "uh", "uh"), ("y", "ae", "e"),
         ("m", "i", "i"), ("g", "u", "o")]
TUNE = [0, 2, 4, 7, 4, 2, 0, 9, 7, -3]                    # semitones over the speaker's home pitch
BEND = [.6, -1.0, 1.2, -1.4, .8, -1.2, -.8, 1.4, -1.0, -1.6]        # how far each syllable glides


def syllable(r, home, size, i, breath, open_q, tilt):
    c, v1, v2 = WORDS[i]
    d = (.128, .120, .110, .132, .118, .112, .104, .134, .108, .122)[i] * r.uniform(.97, 1.03)
    n = secs(d + .035)
    t = tt(n)
    start, murmur, open_s = START[c]
    lead = .030 if murmur else (.012 if c in "bdgp" else .018)                      # time before the mouth is open
    f0 = hz(home + .55 * TUNE[i] + BEND[i] * curve([(0, -.45), (.35, .25), (.75, .1), (1, -.5)], n)) * (1 + .006 * wander(n, r, 26, .5))
    # voice, with a little breath that follows each opening of the cords
    ph = phase_of(f0, r.uniform())
    voice = read(glottal_table(float(f0.mean()), open_q, tilt, 9000), ph)
    puff = hp(r.standard_normal(n), 1200, 1) * (.35 + .65 * np.clip(np.sin(TAU * ph), 0, 1)) * breath
    src = voice + puff
    # mouth: consonant shape -> vowel -> vowel
    go = smoothstep((t - lead) / open_s)
    late = smoothstep((t - d * .45) / (d * .5))
    tracks = []
    for k in range(3):
        a, b = VOWEL[v1][k] * size, VOWEL[v2][k] * size
        s = a if start is None else start[k] * size
        f = s + (a - s) * go + (b - a) * late
        tracks.append((f, (75, 95, 140)[k] * size ** .5 * (1.25 if k == 0 else 1), 1))
    tracks += [(3450 * size ** .8, 230, 1), (4500 * size ** .7, 330, 1)]
    y = formants(src, tracks)
    y = lp(y, 7800, 1)
    # loudness: murmur, opening, soft fall
    body = murmur * (1 - go) * smoothstep(t / .012) + go
    a = body * smoothstep((d + .030 - t) / (d * .62)) ** 1.15
    y = y * a
    if c in "bdgp":                                                                 # lips or tongue letting go
        k = secs(.012)
        lo, hi = {"b": (300, 1500), "d": (1800, 5200), "g": (1300, 3200), "p": (400, 1800)}[c]
        pop = bp(r.standard_normal(k), lo * size, hi * size, 1) * np.exp(-tt(k) / .0035)
        y[:k] += pop / np.abs(pop).max() * np.abs(y).max() * .16
        y = hp(y, 60, 1)
    if c == "h":
        k = secs(.050)
        h = formants(noise(k, r, tilt=-2), [(VOWEL[v1][q] * size, 180, 1) for q in range(3)]) * np.sin(np.pi * np.linspace(0, 1, k) ** .8)
        y[:k] += h / np.abs(h).max() * np.abs(y).max() * .20
    return y


def speaker(name, home, size, breath, open_q, tilt):
    for i in range(10):
        def make(i=i):
            r = rng_for("voice", name, i)
            y = syllable(r, home, size, i, breath, open_q, tilt)
            y = highshelf(highshelf(hp(y, home_hz * .7, 1), 1500, 5.5), 3400, 2.5)
            save_shot("Voice", f"voice_{name}_{i + 1}", y, -17.0, fin=.004, fout=.022, floor=-38.0, lowcut=85 if name == 'low' else 150)
        home_hz = float(hz(home))
        MAKE[f"voice_{name}_{i + 1}"] = make


speaker("low", note("A2") + .3, 1.00, .13, .56, -.5)        # around 115 to 150 Hz
speaker("mid", note("F#3") + .2, 1.14, .19, .60, -1.0)       # around 190 to 240 Hz
speaker("high", note("D4") - .2, 1.30, .22, .62, -1.5)       # around 290 to 360 Hz
