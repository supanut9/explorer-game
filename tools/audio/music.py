"""Music: seven stems of one song, plus the finale, the title loop and the night layer.

Every loop is 16 bars at 72 BPM (2352000 samples). Notes that ring past the last bar are folded
back onto the first, reverbs are computed on the circle, so stems repeat without a seam and stay
in step with each other.
"""
import multiprocessing as mp
import sys

import numpy as np

import instruments as I
import score as S
from instruments import Canvas
from swaudio import (SR, TAU, at, bp, db, highpass_curve, highshelf, hp, hz, limit, limit_gain, load, lowpass_curve, lowshelf,
                     lp, lufs, noise, note, OUT, pan, peak, reverb, rms, rng_for, room, save_loop, secs, shape,
                     smoothstep, stereo_noise, swell01, to_db, tt, tvf, unit, wander, warm, write, fade, scatter)

N = S.LOOP
B = S.BEAT
PRE = 2.0                                   # seconds performed before the first beat

HALL = lambda: room("hall", rt=(3.3, 2.7, 1.45), pre=0.024, build=0.05, lo=140, hi=9500, early=14, early_span=0.085)
NEAR = lambda: room("near", rt=(1.3, 1.1, 0.6), pre=0.006, build=0.012, lo=160, hi=8500, early=12, early_span=0.04)

# loudness of each stem on its own, in dBFS RMS. Together they land near -16.
LEVEL = {"song_0_breath": -25.2, "song_1_windmill": -25.2, "song_2_stones": -28.0, "song_3_water": -23.7,
         "song_4_tree": -22.3, "song_5_light": -23.7, "song_6_summit": -25.2}


def line(play, notes, rng, pre=PRE, tail=3.0, n=N, **kw):
    """Perform a whole part and lay it on the circular tape."""
    y = play(S.seconds(notes), n + secs(pre + tail), -pre, rng, **kw)
    c = Canvas(n)
    c.add(y, -pre)
    return c.x


def human(rng, ms=7.0):
    return float(np.clip(rng.normal(0, ms / 1000), -0.02, 0.02))


def echo(x, beats=0.75, back=0.42, times=4, dull=2600, beat=B):
    """Ping-pong echo on the circle, each repeat darker than the last."""
    out = x.copy()
    y = x
    for i in range(times):
        y = np.roll(lp(y, dull, 1, loop=True)[:, ::-1], secs(beats * beat), axis=0) * back
        out += y
    return out


def finish(x, wet, dry=1.0, space=None):
    return reverb(x, HALL() if space is None else space, wet, dry, loop=True)


# ---------------------------------------------------------------- stems

def breath():
    """Always there: a warm bed that breathes with the wind, and a few felt-piano notes."""
    r = rng_for("breath")
    bed = I.pad(S.PAD, N, r, 2 * B, bright=(760, 3200), shimmer=0.20, breath=0.70)
    bed = lowshelf(bed, 170, -6.5, loop=True)
    bed = peak(bed, 290, 0.8, -3.5, loop=True)
    tide = 1 + 0.16 * np.sin(TAU * (np.arange(N) / N * 8 - 0.2))        # one slow breath every two bars
    air = tvf(stereo_noise(N, r, 0.9, tilt=-3, loop=True),
              lambda t, f: np.exp(-0.5 * (np.log2(np.maximum(f, 1) / (620 + 260 * np.sin(TAU * t / (4 * 4 * B)))) / 0.9) ** 2),
              2560, loop=True)
    air = unit(air) * (0.5 + 0.5 * np.sin(TAU * (np.arange(N) / N * 8 - 0.05)))[:, None] ** 1.5
    felt = Canvas(N)
    for s, d, m, v, _ in S.FELT:
        felt.add(I.felt_piano(m, d * B + 1.6, v, r), S.clock(s) + human(r, 9))
    for s, d, m, v, _ in S.FELT_LOW:
        felt.add(I.felt_piano(m, d * B + 1.0, v, r), S.clock(s) + human(r, 9))
    x = 0.105 * bed * tide[:, None] + 0.010 * air
    return finish(x, 0.34) + finish(felt.x * 0.50, 0.42)


def windmill():
    """The wheel turns: harp arpeggios with thumb-piano sparks thrown off the rim."""
    r = rng_for("windmill")
    a, k = Canvas(N), Canvas(N)
    for i, (s, d, m, v, _) in enumerate(S.WHEEL):
        beat = s % 4
        # the wheel turns in 3 + 3 + 2, and every turn swells toward its highest string
        v = v * {0: 0.92, 1.5: 0.76, 3: 0.72}.get(beat, 0.55) + 0.16 * (m - 60) / 24 + r.normal(0, 0.035)
        side = np.clip((m - 66) / 30, -0.5, 0.5)
        y = I.harp(m, float(np.clip(v, 0.25, 0.95)), r)
        y = y @ np.array([[np.cos(0.2 * side), 0], [0, np.cos(0.2 * side)]]) * np.array([1 - 0.45 * side, 1 + 0.45 * side])
        a.add(y, S.clock(s) + human(r, 6))
        if beat == 0:                                            # deep string under each bar
            a.add(I.harp(m - 12, 0.42, r), S.clock(s) + human(r, 6), 0.55)
    for s, d, m, v, _ in S.KALIMBA:
        k.add(I.kalimba(m, v + r.normal(0, 0.04), r), S.clock(s) + human(r, 5), 0.62)
    harp = peak(hp(a.x, 70, 2, loop=True), 260, 0.9, -1.5, loop=True)
    sparks = echo(k.x, 0.75, 0.42, 4)
    return finish(harp, 0.30) + finish(sparks * 0.62, 0.42)


def stones():
    """Glass answers the motif at double speed; tubes stir at the ends of phrases."""
    r = rng_for("stones")
    c, t = Canvas(N), Canvas(N)
    for s, d, m, v, _ in S.BELLS:
        c.add(I.glass_bell(m, v, r, 5.0), S.clock(s) + human(r, 6))
        c.add(I.glass_bell(m + 12, v * 0.45, r, 3.6), S.clock(s) + human(r, 6) + 0.012, 0.22)
    # wind chimes: loose handfuls of tubes, only pentatonic pitches so they fit every chord
    tubes = [note(q) for q in ("A5", "B5", "D6", "E6", "F#6", "A6", "B6")]
    for bar, count, up in [(4, 7, 1), (8, 9, 1), (12, 7, -1), (16, 11, 1), (10, 5, -1)]:
        base = (bar - 1) * 4 + 2.2
        q = np.sort(r.uniform(0, 1, count) ** 0.8)
        order = np.sort(r.integers(0, len(tubes), count))[::up]
        for x, o in zip(q, order):
            t.add(I.tube(tubes[int(np.clip(o + r.integers(-1, 2), 0, 6))], r.uniform(0.2, 0.5), r, 3.4),
                  S.clock(base + 1.9 * x), 0.30, r.uniform(-0.8, 0.8))
    x = c.x
    y = highshelf(t.x, 4000, -3.0, loop=True)
    return finish(echo(x, 1.5, 0.25, 2, 1800), 0.62) + finish(y * 0.7, 0.8)


def water():
    """Muted strings: the violins sing an answer to the flute, the others shift the harmony underneath, never all at once."""
    r = rng_for("water")
    x = (1.30 * line(I.strings, S.lean(S.VIOLIN, 2.0), r, kind="violin", players=6, spot=-0.50, width=0.22, bright=1.15, attack=0.26)
         + 0.70 * line(I.strings, S.lean(S.VIOLA), r, kind="viola", players=4, spot=0.02, width=0.20)
         + 0.68 * line(I.strings, S.lean(S.VIOLA2), r, kind="viola", players=4, spot=0.34, width=0.16)
         + 0.72 * line(I.strings, S.lean(S.CELLO), r, kind="cello", players=4, spot=0.60, width=0.16))
    x = highshelf(lowshelf(x, 140, -3.0, loop=True), 1500, 4.5, loop=True)
    x = peak(x, 360, 0.7, -2.5, loop=True)                      # leave room for horns and voices
    return finish(x * 0.3, 0.46)


def tree():
    """Wooden flute with the tune, close enough to hear the breath."""
    r = rng_for("tree")
    y = line(I.flute, S.settle(S.lean(S.FLUTE, 1.35)), r, vib_cents=15.0, swell=0.42)
    y = y * np.array([0.92, 1.0])
    y = echo(y, 1.5, 0.20, 2, 1500)
    return finish(y * 0.4, 0.40)


def light():
    """Low horns and a round bass."""
    r = rng_for("light")
    h = peak(line(I.horn, S.lean(S.HORN, 1.8), r, bright=1.05), 270, 0.8, -3.0, loop=True)
    b = Canvas(N)
    for s, d, m, v, _ in S.BASS:
        b.add(I.soft_bass(m, d * B, v * 0.8, r), S.clock(s) + human(r, 5) + 0.004)
    return finish(h * 0.33, 0.62) + finish(b.x * 0.58, 0.12)


DRUM = [  # beat, loudness, finger tap (1) or palm (0)
    [(0, .92, 0), (1.5, .34, 1), (2, .58, 0), (2.75, .24, 1), (3.5, .38, 1)],
    [(0, .86, 0), (1, .26, 1), (1.5, .50, 0), (2.5, .34, 1), (3, .46, 0), (3.5, .30, 1)],
    [(0, .92, 0), (1.5, .32, 1), (2, .56, 0), (3.25, .22, 1), (3.5, .40, 1)],
    [(0, .84, 0), (1.5, .32, 1), (2, .44, 0), (2.75, .24, 1), (3, .34, 1), (3.25, .26, 1), (3.5, .44, 1), (3.75, .30, 1)],
]
SEEDS = [  # sixteenth-note loudness
    [.50, .14, .58, .18, .42, .14, .62, .20, .48, .14, .58, .18, .42, .16, .64, .24],
    [.48, 0, .60, .16, .40, 0, .60, .22, .46, 0, .58, .16, .42, .18, .62, 0],
    [.50, .14, .58, 0, .42, .16, .62, .20, .48, .12, .56, .18, .40, .14, .64, .22],
    [.48, .14, .60, .18, .42, 0, .58, .22, .44, 0, .50, 0, .34, 0, 0, 0],
]


def percussion(r, n=N, bars=range(16), arc=S.ARC, at_beat=None, loop=True, seeds=True):
    d, k = Canvas(n, loop), Canvas(n, loop)
    clock = at_beat or S.clock
    for i, bar in enumerate(bars):
        g = arc[bar % len(arc)]
        for b, v, finger in DRUM[i % 4]:
            d.add(I.frame_drum(v * g * r.uniform(0.92, 1.08), r, 73.4 * r.uniform(0.995, 1.005), finger=bool(finger)),
                  clock(bar * 4 + b) + human(r, 6), 1.0, -0.12 + 0.24 * finger)
        for e, v in enumerate(SEEDS[i % 4] if seeds else []):
            if v:
                k.add(I.shaker(v * g * r.uniform(0.82, 1.12), r),
                      clock(bar * 4 + e / 4) - 0.045 + (0.016 if e % 2 else 0) + human(r, 5), 1.0, 0.38)
    return d.x, k.x


def summit():
    """Hands on a frame drum, seeds in a gourd, and far voices on 'ooh'."""
    r = rng_for("summit")
    drum, seeds = percussion(r)
    ooh = (0.85 * line(I.choir, S.lean(S.CHOIR_HIGH, 2.0), r, singers=6, spot=-0.25, width=0.55)
           + line(I.choir, S.lean(S.CHOIR_MID, 2.0), r, singers=5, spot=0.05, width=0.6)
           + 0.95 * line(I.choir, S.lean(S.CHOIR_LOW, 2.0), r, singers=5, spot=0.30, width=0.5))
    ooh = hp(ooh, 170, 2, loop=True)
    return finish(drum * 0.95, 0.20) + finish(seeds * 0.42, 0.16, space=NEAR()) + finish(ooh * 0.17, 0.75)


STEMS = {"song_0_breath": breath, "song_1_windmill": windmill, "song_2_stones": stones, "song_3_water": water,
         "song_4_tree": tree, "song_5_light": light, "song_6_summit": summit}


TOP = {"song_3_water": -10.0, "song_5_light": -10.0, "song_4_tree": -9.5}


def polish(x):
    """Shared finishing curve: open the top so the mix is warm but not muffled."""
    return highshelf(highshelf(x, 1700, 6.0, loop=True), 6000, 5.0, loop=True)


def stem(name):
    x = polish(STEMS[name]())
    return save_loop("Music", name, x, LEVEL[name], top=TOP.get(name, -9.0), lowcut=30)


def balance():
    """All seven stems may play at once, so their sum must not clip. Where the sum gets too loud,
    every stem dips together by the same small amount; the mix keeps its shape."""
    files = [OUT / "Music" / f"{n}.wav" for n in STEMS]
    if not all(f.exists() for f in files):
        return
    parts = [load(f) for f in files]
    g = limit_gain(sum(parts), float(db(-1.4)), 0.05, loop=True)
    if g.min() < 0.9995:
        for f, x in zip(files, parts):
            write(f, x * g[:, None])
    print(f"stem sum: deepest dip {to_db(g.min()):.1f} dB, active {100 * np.mean(g < 0.98):.1f} % of the time")


# ---------------------------------------------------------------- title and night

def title_loop():
    """Before the game begins: one felt piano, a pad behind it, the whole tune played simply."""
    r = rng_for("title")
    bed = I.pad(S.PAD, N, r, 2 * B, bright=(600, 2600), shimmer=0.20, breath=0.65)
    bed = peak(lowshelf(bed, 170, -8.5, loop=True), 290, 0.8, -4.0, loop=True)
    p = Canvas(N)
    when = lambda b: float(S.clock(b, 2.6))                  # one player alone may take more time than a band
    for s, d, m, v, _ in S.MELODY:
        bar = int(s // 4)
        if bar in (7, 11) and s % 4 >= 1:
            v *= 0.92
        p.add(I.felt_piano(m, d * B + 1.4, 0.30 + 0.44 * v, r), when(s) + human(r, 10))
        if d >= 2 and bar in (1, 5, 6, 9, 13):               # a soft sixth or fourth under the long notes
            under = {71: 62, 69: 62, 76: 69, 74: 66, 73: 64}.get(m)
            if under:
                p.add(I.felt_piano(under, d * B + 1.0, 0.22 + 0.2 * v, r), when(s) + 0.016 + human(r, 6), 0.8)
    for bar in range(16):                                    # left hand: root, fifth, then something open
        low = sorted(m for m, w in S.PAD[bar * 2] if w >= 0.5)
        root = low[0] if low[0] < 52 else low[0] - 12
        tones = [root, root + 12 if bar in (3, 7) else low[1], low[2] if len(low) > 2 else low[1] + 12]
        for beat, m, v in zip((0, 1, 2), tones, (.40, .30, .32)):
            if beat == 2 and bar % 4 == 3:
                continue
            p.add(I.felt_piano(m, (4 - beat) * B + 0.5, v * (0.85 + 0.2 * S.ARC[bar]), r), when(bar * 4 + beat) + human(r, 10), 0.85)
    tide = 1 + 0.18 * np.sin(TAU * (np.arange(N) / N * 4 - 0.2))
    keys = peak(p.x, 210, 0.7, -3.0, loop=True)
    x = finish(0.062 * bed * tide[:, None], 0.5) + finish(keys * 0.6, 0.40)
    return save_loop("Music", "title_loop", polish(x), -22.0, top=-6.0, lowcut=30)


def night_layer():
    """Low pad and a music box somewhere behind the trees."""
    r = rng_for("night")
    low = [[(m - 12 if m > 57 else m, w) for m, w in c if m < 66] for c in S.PAD]
    low = [[(m, sum(w for q, w in c if q == m)) for m in sorted({q for q, _ in c})] for c in low]
    bed = I.pad(low, N, r, 2 * B, bright=(230, 620), glide=0.6, shimmer=0.0, breath=0.35)
    bed = lowshelf(bed, 90, -4.0, loop=True)
    box = Canvas(N)
    for s, d, m, v, _ in S.MELODY:
        box.add(I.music_box(m + 12, 0.45 + 0.4 * v, r), S.clock(s) + human(r, 8), 1.0, r.uniform(-0.1, 0.1))
    for bar in range(16):
        c = sorted(m for m, w in S.PAD[bar * 2] if w >= 0.5)
        for beat, m in ((0, c[0] + 24), (2, c[1] + 12)) if bar % 2 == 0 else ((0, c[0] + 24), (1.5, c[-1] + 12), (3, c[1] + 12)):
            while m < 60:
                m += 12
            box.add(I.music_box(m, 0.34, r), S.clock(bar * 4 + beat) + human(r, 8), 0.7, 0.15)
    far = lp(hp(box.x, 350, 1, loop=True), 3000, 1, loop=True)
    x = finish(0.075 * bed, 0.45) + finish(0.30 * far, 1.0, dry=0.42)
    return save_loop("Music", "night_layer", polish(x), -26.0, top=-8.0, lowcut=30)


# ---------------------------------------------------------------- the ending

END_ARC = [.36, .40, .48, .58, .74, .94, 1.08, 1.06, 1.0, .98, 1.0, 1.08, .94, .80, .62, .58, .54, .50, .40, .34]
END = {k: S.parse(v, END_ARC, bars=20) for k, v in {
    "flute": """
r:4 | r:4 | A4:1.5 _B4:.5 ^F#4:2 | E4:3.4 r:.6 | E4:1 _A4:1 F#4:1 _B4:1 | A4:1 _D5:1 B4:1 _E5:1 |
D5:1.5 _E5:.5 _A5:2 | F#5:1 _B5:2.7 r:.3 | A5:1.5 _B5:.5 ^F#5:2 | E5:3.5 r:.5 |
D5:1.5 _E5:.5 _A5:2 | F#5:1 _B5:1 _E6:2 | ^D6:1.5 _B5:.5 _A5:1 _E5:1 | F#5:3 r:1 |
D4:1.5 _E4:.5 _A4:2 | F#4:1 _B4:3 | _A4:2 _E4:2 | F#4:4 | r:4 | r:4""",
    "violin": """
r:4 | r:4 | F#4:4 | _E4:4 | G4:2 _A4:2 | A4:2 _B4:1 _C#5:1 |
D5:1.5 _E5:.5 _A5:2 | F#5:1 _B5:3 | A5:1.5 _B5:.5 _F#5:2 | E5:4 |
D5:1.5 _E5:.5 _A5:2 | F#5:1 _B5:1 _E6:2 | D6:1.5 _B5:.5 _A5:1 _E5:1 | F#5:4 |
_F#4:4 | _F#4:4 | _G4:2 _E4:2 | F#4:4 | _F#4:4 | r:4""",
    "violin2": """
r:4 | r:4 | D4:4 | _D4:2 _C#4:2 | D4:4 | E4:2 _G4:2 |
D4:1.5 _E4:.5 _A4:2 | F#4:1 _B4:3 | A4:1.5 _B4:.5 _F#4:2 | E4:4 |
D4:1.5 _E4:.5 _A4:2 | F#4:1 _B4:1 _E5:2 | D5:1.5 _B4:.5 _A4:1 _E4:1 | F#4:4 |
_D4:4 | D4:4 | D4:2 _C#4:2 | D4:4 | _D4:4 | r:4""",
    "viola": """
r:4 | A3:4 | A3:4 | _A3:4 | B3:4 | A3:2 _C#4:2 |
F#4:2 _D4:2 | D4:4 | D4:2 _A3:2 | D4:2 _C#4:2 |
G4:2 _D4:2 | D4:2 _F#4:2 | D4:3 _C#4:1 | D4:4 |
_A3:4 | B3:4 | B3:2 _G3:2 | A3:4 | _A3:4 | r:4""",
    "cello": """
D3:4 | _D3:4 | F#2:4 | A2:4 | E2:4 | A2:4 |
D3:4 | G2:4 | F#2:4 | A2:4 |
E2:4 | F#2:4 | G2:2 _A2:2 | D2:4 |
D3:4 | G2:4 | G2:2 _A2:2 | D2:4 | _D2:4 | r:4""",
    "horn": """
r:4 | r:4 | r:4 | r:2 E3:1 _A3:1 | B3:2 _D4:2 | _D4:2 _E4:2 |
F#4:3 _A3:1 | B3:2 _D4:2 | D4:2 _A3:2 | A3:2 _C#4:2 |
B3:4 | _A3:2 _D4:2 | B3:2 _A3:1 _C#4:1 | D4:4 |
D3:3 _E3:1 | _A3:4 | _G3:2 _E3:2 | D3:4 | r:4 | r:4""",
    "bass": """
D2:4 | D2:4 | F#2:4 | A2:4 | E2:4 | A2:2 A2:2 |
D2:3 A2:1 | G2:3 D2:1 | F#2:3 A2:1 | A2:2 A2:2 |
E2:3 B2:1 | F#2:3 A2:1 | G2:2 A2:2 | D2:4 |
D2:4 | G2:4 | G2:2 A2:2 | D2:4 | r:4 | r:4""",
    "high": """
r:4 | r:4 | r:4 | r:4 | D5:4 | _E5:4 |
F#5:4 | _F#5:1 _G5:3 | _F#5:4 | _E5:4 | G5:4 | A5:4 | _G5:2 _E5:2 | _F#5:4 |
D5:4 | _D5:4 | _D5:2 _C#5:2 | _D5:4 | _D5:3 r:1 | r:4""",
    "mid": """
r:4 | r:4 | r:4 | A4:4 | B4:4 | _D5:2 _C#5:2 |
D5:4 | _D5:4 | _D5:4 | _D5:2 _C#5:2 | D5:4 | _D5:4 | _D5:3 _C#5:1 | _D5:4 |
A4:4 | B4:4 | _A4:4 | _A4:4 | _A4:3 r:1 | r:4""",
    "low": """
r:4 | r:4 | r:4 | E4:4 | _E4:4 | _E4:4 |
_A4:4 | B4:4 | A4:4 | _A4:4 | B4:4 | A4:4 | B4:2 _A4:2 | _A4:4 |
F#4:4 | _D4:4 | _E4:4 | F#4:4 | _F#4:3 r:1 | r:4""",
    "harp": """
r:4 | r:2 D4:.5!.4 E4:.5!.35 A4:1!.42 | F#3:.5 A3:.5 D4:.5 E4:.5 F#4:.5 A4:.5 E4:.5 D4:.5 | A3:.5 E4:.5 A4:.5 B4:.5 C#5:.5 B4:.5 A4:.5 E4:.5 |
E3:.25 B3:.25 D4:.25 G4:.25 B3:.25 D4:.25 G4:.25 B4:.25 D4:.25 G4:.25 B4:.25 D5:.25 G4:.25 B4:.25 D5:.25 E5:.25 |
A3:.25 D4:.25 E4:.25 A4:.25 C#4:.25 E4:.25 A4:.25 C#5:.25 E4:.25 A4:.25 C#5:.25 E5:.25 A4:.25 C#5:.25 E5:.25 A5:.25 |
D3:.5 A3:.5 D4:.5 F#4:.5 A4:.5 D5:.5 A4:.5 F#4:.5 | G3:.5 D4:.5 G4:.5 B4:.5 D5:.5 G5:.5 D5:.5 B4:.5 |
F#3:.5 A3:.5 D4:.5 A4:.5 D5:.5 F#5:.5 D5:.5 A4:.5 | A3:.5 E4:.5 A4:.5 C#5:.5 E5:.5 A5:.5 E5:.5 C#5:.5 |
E3:.5 B3:.5 G4:.5 B4:.5 D5:.5 G5:.5 D5:.5 B4:.5 | F#3:.5 A3:.5 D4:.5 A4:.5 D5:.5 F#5:.5 A5:.5 F#5:.5 |
G3:.5 D4:.5 B4:.5 G4:.5 A3:.5 E4:.5 G4:.5 C#5:.5 | D3:.5 A3:.5 D4:.5 E4:.5 F#4:.5 A4:.5 D5:.5 E5:.5 |
D3:1 A3:1 E4:1 F#4:1 | G3:1 D4:1 A4:1 B4:1 | G3:1 D4:1 A3:1 E4:1 | D3:1 A3:1 E4:1 A4:1 | r:4 | r:4""",
}.items()}


def end_clock(b):
    """72 BPM until bar 15, then the music slows down as if settling to sleep."""
    b = np.asarray(b, float)
    late = np.maximum(b - 52, 0)
    return b * B + 0.0075 * late ** 2


END_TIME = 75.0


class Ending:
    """The finale is rendered in three independent layers so it can use three workers."""

    def __init__(self, layer):
        self.r = rng_for("finale", layer)
        self.n = secs(END_TIME)
        self.dry, self.send = np.zeros((self.n, 2)), np.zeros((self.n, 2))

    def lay(self, x, wet):
        self.dry += x
        self.send += wet * x

    def tape(self):
        return Canvas(self.n, loop=False)

    def part(self, name):
        return [(float(end_clock(s)), float(end_clock(s + d) - end_clock(s)), m, v, l) for s, d, m, v, l in END[name]]


def ending_bed():
    e = Ending("bed")
    r, n, lay, tape, part = e.r, e.n, e.lay, e.tape, e.part
    arc = np.interp(np.arange(n) / SR, end_clock(np.arange(21) * 4.0 + 2 * (np.arange(21) < 20)), END_ARC + [0.2])
    # bed: the loop's pad re-voiced for these chords, cross-faded by hand
    chords = [0, 0, 2, 3, 12, 7, 0, 1, 2, 3, 12, 13, 14, 15, 0, 1, 14, 15, 15, 15]
    m = 4096 * 810
    q = m // 64
    voices = [S.PAD[c * 2 + h] for c in chords for h in (0, 1)]
    step = [float(end_clock(i * 2.0)) for i in range(41)]
    grid = np.searchsorted(step, np.arange(q) * 64 / SR, side="right") - 1
    slots = [voices[g] if g < 40 else [(50, 0.0)] for g in grid[:: secs(0.1) // 64]]
    bed = I.pad(slots, m, r, 64 * (secs(0.1) // 64) / SR, bright=(520, 2600), shimmer=0.16, breath=0.5)[:n]
    bed = peak(lowshelf(bed, 150, -4.0), 330, 0.8, -2.0) * (0.25 + 0.75 * arc[:, None])
    bed *= np.interp(np.arange(n) / SR, [0, 4.5, 60, 73], [0, 1, 1, 0])[:, None]
    lay(0.085 * bed, 0.4)

    piano = tape()
    for s, d, mm, v in [(0, 1.5, 62, .46), (1.5, .5, 64, .40), (2, 2, 69, .48), (4, 1, 66, .44), (5, 3, 71, .52), (4, 4, 50, .34),
                        (0, 4, 38, .36), (0, 4, 45, .3), (24, 4, 38, .8), (24, 4, 50, .8), (24, 4, 62, .7), (24, 4, 66, .6), (24, 4, 69, .7),
                        (68, 8, 38, .42), (68, 8, 50, .38), (68, 8, 57, .34), (70, 8, 76, .36), (72, 8, 78, .36), (73.5, 8, 81, .30)]:
        piano.add(I.felt_piano(mm, d * B + 1.8, v, r), float(end_clock(s)) + human(r, 8) + 0.02)
    lay(piano.x * 0.42, 0.45)

    y = I.flute(part("flute"), n, 0.0, r)
    lay(0.30 * pan(y, 0.12), 0.42)
    b = tape()
    for s, d, mm, v, _ in part("bass"):
        b.add(I.soft_bass(mm, d, min(v, 1.0) * 0.85, r), s + human(r, 5))
        if v > 0.9:
            b.add(I.soft_bass(mm - 12 if mm > 40 else mm, d, 0.22, r), s)
    lay(b.x * 0.48, 0.12)

    air = tvf(stereo_noise(n, r, 0.9, tilt=-3), lambda t, f: np.exp(-0.5 * (np.log2(np.maximum(f, 1) / 700) / 0.9) ** 2), 2048)
    lay(unit(air) * 0.0045 * np.interp(np.arange(n) / SR, [0, 2, 19, 26, 60, 75], [0, 1, 1.8, .6, 1, 0])[:, None], 0.0)

    return e.dry, e.send


def ending_voices():
    e = Ending("voices")
    r, n, lay, part = e.r, e.n, e.lay, e.part
    st = (1.0 * I.strings(part("violin"), n, 0.0, r, "violin", 7, -0.55, 0.2)
          + 0.85 * I.strings(part("violin2"), n, 0.0, r, "violin", 5, -0.2, 0.2)
          + 0.85 * I.strings(part("viola"), n, 0.0, r, "viola", 5, 0.25, 0.18)
          + 0.85 * I.strings(part("cello"), n, 0.0, r, "cello", 5, 0.58, 0.18))
    bow_out = np.interp(np.arange(n) / SR, [0, 58, 68.5], [1, 1, 0.0])[:, None] ** 1.3     # the last chord melts away
    lay(highshelf(st, 1500, 4.0) * 0.205 * bow_out, 0.46)
    h = I.horn(part("horn"), n, 0.0, r, bright=1.0)
    lay(h * 0.30, 0.6)
    ch = (I.choir(part("high"), n, 0.0, r, 5, -0.3, 0.5, vowel=0.35) + I.choir(part("mid"), n, 0.0, r, 5, 0.05, 0.6, vowel=0.35)
          + I.choir(part("low"), n, 0.0, r, 5, 0.3, 0.5, vowel=0.35))
    lay(hp(ch, 170) * 0.125 * bow_out, 0.75)

    return e.dry, e.send


def ending_struck():
    e = Ending("struck")
    r, n, lay, tape, part = e.r, e.n, e.lay, e.tape, e.part
    a = tape()
    for s, d, mm, v, _ in part("harp"):
        g = float(np.clip(v * 0.78 + r.normal(0, 0.04), 0.25, 1.0))
        a.add(I.harp(mm, g, r, 3.2), s + human(r, 7))
        if v > 0.95 and mm >= 69:
            a.add(I.harp(mm + 12, g * 0.5, r, 2.6), s + human(r, 7) + 0.01, 0.5)
    lay(peak(hp(a.x, 70), 260, 0.9, -1.5) * 0.52, 0.35)

    g = tape()
    motif = [(0, 74), (1.5, 76), (2, 81), (4, 78), (5, 83)]
    for base, lift, v in [(24, 0, .85), (40, 0, .85), (24, 12, .5), (40, 12, .5)]:
        for s, mm in motif:
            g.add(I.glass_bell(mm + lift, v, r, 5.0), float(end_clock(base + s)) + human(r, 5), 0.8 if lift == 0 else 0.35)
    for s, mm, v in [(58, 74, .6), (58.75, 76, .5), (59, 81, .65), (60, 78, .55), (60.5, 83, .7), (71, 86, .5), (72, 88, .45), (73, 93, .5), (75, 90, .42), (76, 95, .45)]:
        g.add(I.glass_bell(mm, v, r, 6.0), float(end_clock(s)) + human(r, 6), 0.8)
    tubes = [note(q) for q in ("A5", "B5", "D6", "E6", "F#6", "A6", "B6")]
    for s, c in [(22.4, 12), (38.6, 9), (54.5, 8), (74, 10)]:
        for i in range(c):
            g.add(I.tube(tubes[int(np.clip(i * 7 / c + r.integers(-1, 2), 0, 6))], r.uniform(0.2, 0.5), r, 3.5),
                  float(end_clock(s)) + 1.6 * i / c + human(r, 20), 0.26, r.uniform(-0.8, 0.8))
    lay(g.x * 0.34, 0.65)

    bell = tape()
    bell.add(I.bronze_bell(50, 0.62, r, 10.0), float(end_clock(24)))
    bell.add(I.bronze_bell(50, 0.45, r, 10.0), float(end_clock(40)))
    bell.add(I.bronze_bell(50, 0.30, r, 11.0), float(end_clock(68)))
    lay(bell.x * 0.42, 0.5)

    dr, sh = percussion(r, n, range(6, 14), END_ARC, lambda q: float(end_clock(q)), loop=False)
    big = tape()
    for s, v in [(24, 1.0), (26.5, .5), (28, .85), (30.5, .45), (32, .85), (34.5, .5), (36, .8), (38, .5), (39, .6), (40, .95),
                 (42.5, .5), (44, .95), (46.5, .5), (48, .75), (50, .6), (52, .6)]:
        big.add(I.frame_drum(v, r, 55.0, 1.5), float(end_clock(s)) + human(r, 5))
    for i in range(28):                                             # hands rolling into the climax
        big.add(I.frame_drum(0.10 + 0.55 * (i / 28) ** 2, r, 73.4, finger=i % 2 == 1), float(end_clock(17 + 7 * i / 28)) + human(r, 7), 0.8, r.uniform(-0.3, 0.3))
    lay(dr * 0.42 + big.x * 0.72, 0.26)
    lay(sh * 0.30, 0.10)
    cy = tape()
    for s, length, v in [(24, 5.2, 1.0), (40, 3.6, .55), (44, 3.2, .5)]:
        cy.add(I.cymbal_swell(length, r, 0.78), float(end_clock(s)) - length * 0.78, v, r.uniform(-0.2, 0.2))
    lay(cy.x * 0.32, 0.35)
    return e.dry, e.send


def song_finale():
    layers = [ending_bed, ending_voices, ending_struck]
    if mp.current_process().daemon or "--one" in sys.argv:
        done = [q() for q in layers]
    else:
        with mp.get_context("spawn").Pool(3) as pool:
            done = [q.get() for q in [pool.apply_async(q) for q in layers]]
    dry, send = sum(d for d, _ in done), sum(w for _, w in done)
    mix = dry + reverb(send, HALL(), 1.0, 0.0, tail=False)
    mix = highshelf(highshelf(peak(mix, 290, 0.7, -1.5), 1700, 5.0), 6000, 3.5)
    mix = hp(mix, 28)
    mix = mix * db(-15.0 - to_db(rms(mix[secs(20): secs(46)])))
    mix = limit(warm(mix, 0.9), float(db(-1.5)), 0.03)
    quiet = np.flatnonzero(np.abs(mix).max(1) > db(-62))[-1]                # stop when the last glass note is gone
    mix = fade(mix[: quiet + 1], 0.01, 3.0)
    return write(OUT / "Music" / "song_finale.wav", mix)


MAKE = {n: (lambda n=n: stem(n)) for n in STEMS}
MAKE.update(song_finale=song_finale, title_loop=title_loop, night_layer=night_layer)
