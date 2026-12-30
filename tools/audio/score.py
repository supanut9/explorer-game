"""The island's song, written once and shared by every stem.

72 BPM, 4/4, 16 bars, D major leaning lydian. The motif is five different pitches, one for each
standing stone: D4 (1.5 beats) E4 (0.5) A4 (2) F#4 (1) B4 (3). Two rising fourths a step apart,
which is why it sounds like a question that already believes in the answer. At the height of
the song a third fourth is added on top: B4 to E5.

Part notation: `note:beats`, `_` in front means slurred from the note before, `^` slurred with a
grace flick, `r` is a rest,
`!` after the length sets loudness (default from the bar's dynamic), bars are split by `|`.
"""
import numpy as np

from swaudio import SR, note

BPM = 72
BEAT = 60.0 / BPM
BARS = 16
LOOP = 2352000                       # 64 beats at 44.1 kHz, exactly
assert LOOP == round(64 * BEAT * SR)

MOTIF = [("D4", 1.5), ("E4", 0.5), ("A4", 2.0), ("F#4", 1.0), ("B4", 3.0)]
STONES = ["D4", "E4", "F#4", "A4", "B4"]

# how full the music is in each bar
ARC = [.66, .72, .73, .64, .74, .82, .87, .74, .90, .92, .79, .68, .81, 1.0, .92, .66]


def parse(text, arc=ARC, lift=0.0, start=0.0, bars=None):
    """Notation to (start_beat, beats, midi, loudness, slurred)."""
    out, t = [], start
    rows = [b.split() for b in text.replace("\n", " ").split("|") if b.strip()]
    if bars and len(rows) != bars:
        raise ValueError(f"{len(rows)} bars, expected {bars}")
    for i, row in enumerate(rows):
        t0 = t
        for tok in row:
            vel = None
            if "!" in tok:
                tok, v = tok.split("!")
                vel = float(v)
            slur = 2 if tok.startswith("^") else tok.startswith("_")
            name, d = tok.lstrip("_^").split(":")
            d = float(d)
            if name != "r":
                k = i if arc is None else arc[i % len(arc)]
                out.append((t, d, note(name), vel if vel is not None else min(1.05, k + lift), slur))
            t += d
        if abs(t - t0 - 4) > 1e-6:
            raise ValueError(f"bar {i + 1} has {t - t0} beats: {row}")
    return out


def clock(b, depth=1.0):
    """Beat to seconds. The players run on a little inside each four-bar phrase and take the time back at its end.
    The first beat of a phrase is exactly on the grid, so the game can still count 72 beats a minute."""
    b = np.asarray(b, float)
    return b * BEAT - 0.026 * depth * np.sin(np.pi * ((b / 16) % 1.0) ** 1.7)


def seconds(notes):
    return [(float(clock(s)), float(clock(s + d) - clock(s)), m, v, l) for s, d, m, v, l in notes]


def lean(notes, amount=1.7, centre=0.86):
    """Exaggerate loud and soft for instruments that can really swell."""
    return [(s, d, m, max(0.25, min(1.1, centre + (v - centre) * amount)), l) for s, d, m, v, l in notes]


def move(notes, semis=0, beats=0.0):
    return [(s + beats, d, m + semis, v, l) for s, d, m, v, l in notes]


MELODY = parse("""
D4:1.5 _E4:.5 _A4:2          | F#4:1 _B4:2.6 r:.4          |
A4:1.5 _B4:.5 ^F#4:2         | E4:3 r:1                    |
D4:1.5 _E4:.5 _A4:2          | F#4:1 _B4:2 _C#5:1          |
^D5:1.5 _B4:.5 _A4:2         | F#4:1 ^A4:2.4 r:.6          |
B4:1.5 _C#5:.5 _D5:2         | _C#5:1 _A4:2.6 r:.4         |
B4:1.5 _A4:.5 _F#4:2         | E4:1 _F#4:2.4 r:.6          |
D4:1.5 _E4:.5 _A4:2          | F#4:1 _B4:1 _E5:2           |
^D5:1.5 _B4:.5 _A4:1 _E4:1   | F#4:3 r:1
""", bars=16)

# In the loop the flute leaves bars 11 and 12 to the bells, piano and horn.
FLUTE = [q for q in MELODY if not 40 <= q[0] < 48]

def settle(notes, amount=0.16):
    """The last note before a rest is let go gently: a singer does this without thinking."""
    out = []
    for i, (s, d, m, v, l) in enumerate(notes):
        rest = i + 1 == len(notes) or notes[i + 1][0] > s + d + 0.05
        out.append((s, d, m, v - amount if rest else v, l))
    return out


# The strings answer: the violins move while the flute holds a note and stay under its high E in bar 14. The lower
# parts change a beat late or early, so the harmony turns like a wheel and not like a row of blocks.
VIOLIN = parse("""
F#4:3 _E4:1          | _D4:2 _F#4:1 _A4:1    | _D5:3 _C#5:1         | _B4:2 _C#5:1.5 r:.5 |
D5:2 _C#5:1 _B4:1    | _B4:1 _G#4:3          | F#4:2 _B4:1 _D5:1    | _E5:2 _C#5:1.5 r:.5 |
G4:2 _A4:1 _B4:1     | A4:1 _C#5:1 _E5:2     | _E5:2 _C#5:1 _B4:1   | A4:2 _F#4:1.5 r:.5  |
G4:2 _B4:1 _D5:1     | _D5:2 _A4:2           | _G4:1 _A4:1 _B4:1 _C#5:1 | _D5:3 _A4:1
""", bars=16)
VIOLA = parse("""
D4:4                 | D4:4                  | D4:4                 | _D4:2 _C#4:2        |
D4:4                 | _D4:1 _E4:3           | _E4:1 _D4:3          | _D4:2 _C#4:1.5 r:.5 |
D4:4                 | C#4:4                 | _C#4:4               | B3:2 _A3:1.5 r:.5   |
D4:4                 | _D4:2 _F#4:2          | D4:3 _C#4:1          | _D4:4
""", bars=16)
VIOLA2 = parse("""
A3:4                 | _A3:1 _B3:3           | _B3:1 _A3:3          | _A3:4               |
A3:4                 | _B3:4                 | _B3:4                | A3:2 _G3:1.5 r:.5   |
B3:4                 | _A3:4                 | _A3:4                | _A3:2 _F#3:1.5 r:.5 |
B3:4                 | A3:4                  | B3:2 _A3:2           | _A3:4
""", bars=16)
CELLO = parse("""
D3:3 _A2:1           | _G2:3 _D3:1           | _F#2:3 _A2:1         | A2:2 _E3:2          |
_B2:3 _F#2:1         | _G#2:3 _E3:1          | _G2:3 _D3:1          | _A2:3.5 r:.5        |
G2:3 _D3:1           | _G2:4                 | _F#2:3 _C#3:1        | _B2:3 _F#2:1        |
_E2:3 _B2:1          | _F#2:3 _A2:1          | _G2:2 _A2:2          | _D3:4
""", bars=16)

# The horns carry the motif at half speed. In bars 11 and 12, where the flute rests, they have the word.
HORN = parse("""
D3:3 _E3:1           | _A3:3.5 r:.5          | F#3:2 _B3:2          | _A3:3 r:1           |
D3:3 _E3:1           | _B3:3.5 r:.5          | A3:2 _B3:2           | A3:2 _C#4:2         |
_D4:4                | _C#4:3 r:1            | C#4:1.5!.86 _B3:.5!.80 _A3:2!.84 | F#3:1!.80 _B3:2.5!.88 r:.5 |
G3:4                 | _A3:2 _D4:2           | _B3:2 _A3:1 _C#4:1   | _D4:3 r:1
""", bars=16, lift=-0.04)

BASS = parse("""
D2:3 A2:1!.5         | G2:3 D2:1!.5          | F#2:3 A2:1!.5        | A2:2 E2:2!.55       |
B2:3 F#2:1!.5        | G#2:3 E2:1!.5         | G2:3 D2:1!.5         | A2:2 A2:2!.55       |
G2:3 D2:1!.55        | G2:3 G2:1!.5          | F#2:3 C#2:1!.5       | B2:3 F#2:1!.5       |
E2:3 B2:1!.55        | F#2:3 A2:1!.6         | G2:2 A2:2            | D2:3 r:1
""", bars=16)

CHOIR_HIGH = parse("""
r:4                  | A4:2 _B4:2            | A4:4                 | _B4:2 _C#5:1.5 r:.5 |
A4:4                 | B4:4                  | _D5:4                | _D5:2 _C#5:1.5 r:.5 |
D5:2 _F#5:2          | _E5:4                 | E5:2 _C#5:2          | _D5:3.5 r:.5        |
D5:4                 | F#5:4                 | _G5:2 _E5:2          | _F#5:3 r:1
""", bars=16)
CHOIR_MID = parse("""
r:4                  | F#4:4                 | F#4:4                | E4:3.5 r:.5         |
F#4:4                | G#4:4                 | A4:4                 | A4:3.5 r:.5         |
B4:4                 | C#5:4                 | A4:4                 | A4:3.5 r:.5         |
B4:4                 | D5:4                  | _D5:2 _D5:1 _C#5:1   | D5:3 r:1
""", bars=16)
CHOIR_LOW = parse("""
r:4                  | D4:4                  | D4:4                 | D4:2 _C#4:1.5 r:.5  |
D4:4                 | E4:4                  | D4:2 _F#4:2          | E4:3.5 r:.5         |
D4:2 _F#4:2          | E4:2 _A4:2            | E4:4                 | F#4:3.5 r:.5        |
G4:4                 | A4:4                  | G4:4                 | A4:3 r:1
""", bars=16)

# windmill: eighth notes that climb the wheel and come back down
WHEEL = parse("""
D3:.5 A3:.5 E4:.5 F#4:.5 A4:.5 F#4:.5 E4:.5 D4:.5     |
G3:.5 D4:.5 F#4:.5 A4:.5 B4:.5 A4:.5 F#4:.5 D4:.5     |
F#3:.5 A3:.5 D4:.5 E4:.5 F#4:.5 A4:.5 E4:.5 D4:.5     |
A3:.5 E4:.5 A4:.5 B4:.5 C#5:1.5 A4:.5                 |
B3:.5 D4:.5 F#4:.5 A4:.5 D5:.5 A4:.5 F#4:.5 D4:.5     |
G#3:.5 E4:.5 F#4:.5 B4:.5 E5:.5 B4:.5 G#4:.5 E4:.5    |
G3:.5 D4:.5 F#4:.5 A4:.5 D5:.5 B4:.5 A4:.5 F#4:.5     |
A3:.5 E4:.5 A4:.5 C#5:.5 E5:2                         |
G3:.5 D4:.5 B4:.5 C#5:.5 F#5:.5 D5:.5 B4:.5 D4:.5     |
G3:.5 C#4:.5 E4:.5 A4:.5 C#5:.5 E5:.5 C#5:.5 A4:.5    |
F#3:.5 C#4:.5 E4:.5 A4:.5 C#5:.5 A4:.5 E4:.5 C#4:.5   |
B3:.5 F#4:.5 A4:.5 C#5:.5 D5:1.5 A4:.5                |
E3:.5 B3:.5 G4:.5 A4:.5 D5:.5 B4:.5 A4:.5 G4:.5       |
F#3:.5 A3:.5 D4:.5 F#4:.5 A4:.5 D5:.5 F#5:.5 E5:.5    |
G3:.5 D4:.5 B4:.5 A4:.5 A3:.5 E4:.5 G4:.5 B4:.5       |
D3:.25 A3:.25 D4:.25 E4:.25 F#4:.5 A4:.5 E5:2
""", bars=16)
KALIMBA = parse("""
r:2 A5:.5!.5 r:1.5             | r:1 B5:.5!.5 r:2.5                     |
r:2.5 A5:.5!.45 r:1            | r:1 E5:.5!.5 A5:.5!.5 B5:.5!.45 r:1.5  |
r:2 D5:.5!.5 r:1.5             | r:1 B5:.5!.5 r:.5 F#5:.5!.45 r:1.5     |
r:2 A5:.5!.5 r:1.5             | r:2 E5:.5!.5 A5:.5!.5 C#6:.5!.45 r:.5  |
r:1 F#5:.5!.55 r:.5 C#6:.5!.5 r:1.5 | r:1.5 E5:.5!.5 r:.5 A5:.5!.5 r:1  |
r:2 E5:.5!.45 r:1.5            | r:1 F#5:.5!.45 A5:.5!.45 D6:.5!.4 r:1.5 |
r:2 A5:.5!.5 r:1.5             | r:1 D5:.5!.5 F#5:.5!.5 A5:.5!.5 D6:.5!.5 r:1 |
r:1 B5:.5!.5 r:1.5 D5:.5!.45 r:.5 | r:2 F#5:.5!.45 A5:.5!.4 D6:.5!.35 r:.5
""", bars=16)

# stones: the motif comes back at half length, an octave up, while the tune holds its long note
BELLS = parse("""
r:4                                 | r:2 D5:.75!.7 E5:.25!.55 A5:1!.75      |
F#5:.5!.65 B5:3.5!.8                | r:1.5 B5:.5!.5 A5:.5!.5 E5:1.5!.6      |
r:4                                 | r:2 E5:.75!.7 F#5:.25!.55 B5:1!.75     |
A5:.5!.65 D6:3.5!.8                 | r:1 E5:.75!.6 A5:.25!.5 E6:2!.6        |
r:2 F#6:2!.55                       | r:2 E6:2!.55                           |
B5:1.5!.8 A5:.5!.65 F#5:2!.75       | E5:1!.7 F#5:3!.75                      |
r:4                                 | r:2 A5:.75!.65 D6:.25!.55 F#6:1!.7     |
B5:2!.6 E6:2!.6                     | r:1 D5:.75!.7 E5:.25!.55 A5:2!.75
""", bars=16)

FELT = parse("""
D4:2!.5 A4:2!.45            | r:1 B4:3!.45                | r:4                     | E4:4!.42            |
D4:2!.5 A4:2!.45            | F#4:1!.42 B4:3!.48          | r:2 A4:2!.4             | r:2 E5:2!.32        |
r:2 F#5:2!.35               | C#5:4!.40                   | B4:2!.45 F#4:2!.42      | E4:1!.42 F#4:3!.45  |
D4:1.5!.52 E4:.5!.42 A4:2!.52 | F#4:1!.48 B4:3!.56        | r:4                     | F#4:2!.42 A4:2!.34
""", bars=16)
FELT_LOW = parse("""
D3:4!.36 | r:4 | r:4 | A2:4!.34 | B2:4!.36 | r:4 | r:4 | r:4 |
G2:4!.38 | r:4 | r:4 | B2:4!.34 | E3:4!.34 | D3:4!.36 | r:4 | D3:4!.38
""", bars=16)

# pad chords, one per half bar: "note*weight"
_PAD = """
D3*.8 A3 E4*.8 F#4*.8
G2*.6 D3*.8 B3 F#4*.8 A4*.4
F#2*.5 D3*.8 A3 E4*.7 F#4*.5
A2*.7 E3*.8 A3*.9 D4*.9 ; A2*.7 E3*.8 A3*.9 C#4*.8 B3*.3
B2*.7 F#3*.8 A3*.9 D4*.9 E4*.4
G#2*.5 E3*.8 G#3*.4 B3 F#4*.7
G2*.6 D3*.8 B3 F#4*.8 A4*.4
A2*.7 E3*.8 A3*.9 D4*.9 ; A2*.7 E3*.8 G3*.6 C#4*.8 E4*.4
G2*.6 D3*.8 G3*.4 B3*.9 D4*.5
G2*.6 E3*.8 A3*.9 C#4*.8 E4*.6
F#2*.5 C#3*.6 A3*.9 E4*.9 B3*.3
B2*.7 F#3*.8 A3*.8 D4*.9
E3*.7 B2*.6 G3*.8 B3*.5 D4*.9
F#2*.5 D3*.8 A3 D4*.7 F#4*.8
G2*.6 D3*.8 B3 D4*.5 A4*.3 ; A2*.7 E3*.8 G3*.7 B3*.6
D3*.9 A3 E4*.6 F#4*.9 D2*.35
"""


def pad_chords(text=_PAD):
    out = []
    for line in text.strip().splitlines():
        halves = line.split(";")
        if len(halves) == 1:
            halves *= 2
        for h in halves:
            c = []
            for tok in h.split():
                name, _, w = tok.partition("*")
                c.append((note(name), float(w) if w else 1.0))
            out.append(c)
    return out


PAD = pad_chords()
assert len(PAD) == 32

PARTS = {"flute": FLUTE, "violin": VIOLIN, "viola": VIOLA, "viola2": VIOLA2, "cello": CELLO, "horn": HORN, "bass": BASS,
         "choir1": CHOIR_HIGH, "choir2": CHOIR_MID, "choir3": CHOIR_LOW, "bells": BELLS, "felt": FELT, "harp": WHEEL,
         "pad": [(2.0 * i, 2.0, m, w, 0) for i, c in enumerate(PAD) for m, w in c if w >= .5]}


def clashes(longer=0.9):
    """Pairs of parts that hold a half step or a minor ninth against each other for about a beat."""
    names, out = list(PARTS), []
    for i, a in enumerate(names):
        for b in names[i + 1:]:
            for s, d, m, _, _ in PARTS[a]:
                for t, e, k, _, _ in PARTS[b]:
                    both = min(s + d, t + e) - max(s, t)
                    if both >= longer and abs(m - k) in (1, 13):
                        at = max(s, t)
                        out.append((at, f"bar {int(at // 4) + 1:2d} beat {at % 4 + 1:g}: {a} {m} against {b} {k} for {both:g} beats"))
    return [q for _, q in sorted(out)]


if __name__ == "__main__":
    print("motif:", " ".join(f"{n}({d:g})" for n, d in MOTIF))
    print("different pitches:", len({n for n, _ in MOTIF}), "loop samples:", LOOP)
    held = [(s + 0.25, s + d) for s, d, _, _, _ in FLUTE if d >= 2]
    for n, part in PARTS.items():
        move_in = sum(any(a <= s < b for a, b in held) for s, *_ in part)
        print(f"{n:8s}{len(part):4d} notes, {sum(s % 4 == 0 for s, *_ in part):3d} on a bar line, {move_in:3d} start while the flute holds")
    found = clashes()
    print(f"{len(found)} clashes", *found, sep="\n  ")
