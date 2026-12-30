"""Checks every sound against the brief and prints a summary.

    python3 check.py              problems and a table per group
    python3 check.py --detail     one line per file as well

Looks at: missing or extra files, format, exact loop lengths, loop joins (sample step, the spectrum
on both sides of the join, and whether the first samples follow from the last ones), DC, clipping, silent gaps, clicks at the ends of one-shots,
and the sum of the seven music stems, alone and in every combination.
"""
import itertools
import sys
import wave

import numpy as np

from swaudio import OUT, SR, db, hp, load, loud_ear, lufs, rms, secs, shrillness, to_db

LOOP = 2352000


def series(*specs):
    out = []
    for s in specs:
        name, _, count = s.partition("*")
        out += [f"{name}_{i + 1}" for i in range(int(count))] if count else [name]
    return out


STEMS = ["song_0_breath", "song_1_windmill", "song_2_stones", "song_3_water", "song_4_tree", "song_5_light", "song_6_summit"]
EXPECT = {
    "Music": STEMS + ["song_finale", "title_loop", "night_layer"],
    "Ambience": """wind_soft wind_strong wind_glide leaves_rustle meadow_day forest_day night_crickets sea_shore sea_open lake_lap
        river_flow waterfall mountain_wind village_day rain_soft rain_leaves fire_crackle underwater whale_hum""".split(),
    "Sfx": series(*[f"foot_{q}*5" for q in ("grass", "dirt", "sand", "stone", "wood", "snow", "water")],
                  *"""land_soft land_hard jump_cloth glide_open glide_close swim_stroke*4 splash_small*3 splash_big skip_plip*4 stone_throw
        stone_tone*5 great_bell bell_small*3 buoy_bell chime*6 marimba*8 handpan*8 lever_creak capstan_creak*3 gate_rise sail_whoosh
        clock_tick*2 clock_strike kettle_rattle kettle_whistle pour_tea chair_rock*2 record_crackle record_needle crank*3 piano*8 lute_strum*2
        marble_roll marble_drop*3 toy_bell bed_spring*3 top_hum oven_door oven_roar dough*3 ladle*4 flour_puff sneeze glass*4 paint_step*3
        barometer_tap blanket canvas_flip*2 door_knock*3
        wood_creak*4 rope_creak*3 door_open door_close chest_open lantern_light fire_start mushroom_boing*3 leaves_shake*3 fruit_drop
        pick_up page_turn shutter ui_move ui_accept ui_back discover wake_small wake_whale bloom oar*3 sail_flap*2 kite_flutter
        snow_roll wing_flap*3 wing_burst ice_wind_gust""".split()),
    "Creatures": series(*"""sheep*3 duck*3 cat_meow*2 cat_purr fox*3 dog*2 frog*3 owl*2 gull*3 song_a*3 song_b*3 song_c*3 deer_1 rabbit_1
        whale_song*4 fish_jump dolphin_whistle*3 dolphin_click*2 dolphin_blow*2""".split()),
    "Voice": series("voice_low*10", "voice_mid*10", "voice_high*10"),
}
LOOPS = {"Music": [n for n in EXPECT["Music"] if n != "song_finale"], "Ambience": EXPECT["Ambience"], "Sfx": ["kite_flutter", "snow_roll", "kettle_rattle", "record_crackle", "marble_roll", "top_hum", "oven_roar"],
         "Creatures": ["cat_purr"], "Voice": []}
LENGTH = {"song_finale": (60, 75.01), "stone_tone": (3.5, 4.3), "great_bell": (10, 12.3), "whale_song": (5, 9.2), "wake_small": (4.5, 5.8), "wake_whale": (8.4, 9.8),
          "bloom": (3.6, 4.6), "voice_": (.090, .1605)}


def frames(x, win):
    k = len(x) // win
    return np.sqrt((x[: k * win] ** 2).reshape(k, -1).mean(1))


def spectrum(x):
    """Loudness in third-octave steps of a short window, in dB."""
    w = np.hanning(len(x))
    p = np.abs(np.fft.rfft(x * w)) ** 2
    f = np.fft.rfftfreq(len(x), 1 / SR)
    e = 80 * 2 ** (np.arange(23) / 3)
    return 10 * np.log10(np.array([p[(f >= a) & (f < b)].mean() + 1e-12 for a, b in zip(e[:-1], e[1:])]))


def surprise(m, i, order=32, before=3000, after=24):
    """Fit a predictor to the sound just before moment i, let it guess the next samples, and
    return how much worse the guess is than usual. A cut or a click cannot be predicted."""
    y = np.take(m, np.arange(i - before, i + after), mode="wrap")
    a = np.lib.stride_tricks.sliding_window_view(y[:-1], order)[:, ::-1]
    b, k = y[order:], before - order
    g = a[:k].T @ a[:k]
    c = np.linalg.solve(g + 1e-9 * np.trace(g) / order * np.eye(order), a[:k].T @ b[:k])
    e = b - a @ c
    return np.sqrt(np.mean(e[k:] ** 2)) / np.sqrt(np.mean(e[:k] ** 2) + 1e-14)


def seam(x, rng, music=False):
    """How unusual is the join compared with ordinary moments in the same file?
    Returns (sample step / typical largest step, spectral jump percentile, high-frequency burst in dB)."""
    m = x.mean(1) if x.ndim == 2 else x
    n = len(m)
    d = np.abs(np.diff(m))
    step = abs(m[0] - m[-1]) / max(np.percentile(d, 99.5), 1e-9)
    w = 4096
    y = np.concatenate([m[-4 * w:], m[: 4 * w]])                                   # the join sits in the middle
    jump = np.abs(spectrum(y[3 * w: 4 * w]) - spectrum(y[4 * w: 5 * w])).mean()
    at = np.arange(1, 64) * (LOOP // 64) if music and n == LOOP else rng.integers(w, n - w, 160)     # music: against its other beats
    usual = np.array([np.abs(spectrum(m[i - w: i]) - spectrum(m[i: i + w])).mean() for i in at])
    k = 256                                                                        # 6 ms: a click would light this up
    h = hp(np.concatenate([m[-8 * w:], m[: 8 * w]]), 5000, 4)
    e = frames(h[: len(h) // k * k], k)
    c = len(h) // 2 // k
    burst = to_db(max(e[c - 1: c + 1].max(), 1e-9)) - to_db(max(np.percentile(e, 95), 1e-9))
    q = m + rng.normal(0, 2e-6, n)
    guess = surprise(q, 0) / max(max(surprise(q, int(i)) for i in at[:63]), 1.0)
    return step, float((usual < jump).mean() * 100), burst, jump / usual.max(), guess


def gaps(x, floor, longest):
    """Longest run of 10 ms frames under `floor` dBFS, if it is over `longest` seconds."""
    m = np.abs(x).max(1) if x.ndim == 2 else np.abs(x)
    k = secs(.01)
    q = m[: len(m) // k * k].reshape(-1, k).max(1) < db(floor)
    run = max((len(list(g)) for v, g in itertools.groupby(q) if v), default=0) * .01
    return run if run > longest else 0.0


def check_file(group, name, issues, rng):
    path = OUT / group / f"{name}.wav"
    with wave.open(str(path)) as w:
        fmt = (w.getframerate(), w.getsampwidth() * 8, w.getnchannels(), w.getnframes())
    say = lambda t: issues.append(f"{group}/{name}: {t}")
    want = 2 if group == "Music" or (group == "Ambience" and name != "fire_crackle") else 1
    if fmt[:2] != (44100, 16):
        say(f"format {fmt[0]} Hz {fmt[1]} bit")
    if fmt[2] != want:
        say(f"{fmt[2]} channels, expected {want}")
    x = load(path)
    n, dur = len(x), len(x) / SR
    top = np.abs(x).max()
    if top > db(-1.0):
        say(f"peak {to_db(top):.2f} dBFS")
    if (np.abs(x) >= .9999).any():
        say("clipped samples")
    dc = np.abs(x.mean(0)).max()
    if dc > .001:
        say(f"DC offset {dc:.4f}")
    if x.ndim == 2:
        lean, link = to_db(rms(x[:, 0]) / rms(x[:, 1])), np.corrcoef(x[:, 0], x[:, 1])[0, 1]
        if abs(lean) > 2.5:
            say(f"leans {lean:+.1f} dB to one side")
        if link < -.1:
            say(f"channels cancel in mono (correlation {link:.2f})")
    looped = name in LOOPS[group]
    row = dict(name=name, dur=dur, peak=float(to_db(top)), rms=float(to_db(rms(x))), loud=loud_ear(x), lufs=lufs(x), size=path.stat().st_size, dc=float(dc), loop=looped)
    if looped:
        if group == "Music" and n != LOOP:
            say(f"{n} samples instead of {LOOP}")
        if group == "Ambience" and not 24 <= dur <= 40:
            say(f"{dur:.1f} s is outside 24 to 40 s")
        step, jump, burst, over, guess = seam(x, rng, group == "Music")
        row.update(step=step, jump=jump, burst=burst, over=over, guess=guess)
        if guess > 1.3:
            say(f"loop join: a cut can be heard ({guess:.1f} times the largest surprise elsewhere)")
        if step > 1.5:
            say(f"loop join: sample step {step:.1f} times the usual largest")
        if burst > 6 and step > .5:
            say(f"loop join: high-frequency burst {burst:.1f} dB")
        if jump > 99.4 and over > (1.3 if group == "Music" else 1.0):              # a new phrase may start with a fresh note
            say(f"loop join: spectrum changes {over:.2f} times as much as anywhere else")
        g = gaps(x, -66, .25)
        sparse = name == "song_2_stones" or name == "song_4_tree"                # these two rest on purpose
        if g and not sparse:
            say(f"silent for {g:.2f} s")
    else:
        for lab, v in (("start", np.abs(x[:3]).max()), ("end", np.abs(x[-3:]).max())):
            if v > .004:
                say(f"click risk at the {lab}: {v:.3f}")
        if name != "song_finale":
            lead = np.flatnonzero((np.abs(x) if x.ndim == 1 else np.abs(x).max(1)) > top * db(-46))[0] / SR
            if lead > .12:
                say(f"starts late, {lead * 1000:.0f} ms")
            g = gaps(x, -72, .30)
            if g:
                say(f"silent for {g:.2f} s")
        for key, (a, b) in LENGTH.items():
            if name.startswith(key) and not a <= dur <= b:
                say(f"{dur:.3f} s is outside {a} to {b} s")
        if group in ("Sfx", "Creatures", "Voice") and not -21 <= row["loud"] <= -13:
            say(f"heard at {row['loud']:.1f} dB, the others sit between -20.5 and -13.5")
        if name.startswith("foot_") and shrillness(x) > .5:
            say(f"shrill: {shrillness(x):.2f} of what is heard lies in 2 to 5.5 kHz")
    return row


def stem_sum(issues):
    X = [load(OUT / "Music" / f"{n}.wav").astype(np.float32) for n in STEMS]
    if len({len(x) for x in X}) != 1:
        issues.append("Music: stems differ in length")
        return
    mix = sum(X)
    print(f"seven stems together: peak {to_db(np.abs(mix).max()):.2f} dBFS, RMS {to_db(rms(mix)):.2f} dBFS, loudness {lufs(mix):.1f} LUFS")
    if np.abs(mix).max() > db(-1.0):
        issues.append(f"Music: stem sum peaks at {to_db(np.abs(mix).max()):.2f} dBFS")
    worst, which = -99.0, None
    for bits in range(1, 128):
        if bits & 1:                                                               # breath always plays
            p = float(to_db(np.abs(sum(x[::2] for i, x in enumerate(X) if bits >> i & 1)).max()))
            if p > worst:
                worst, which = p, bits
    print(f"loudest of the 64 combinations with song_0: peak {worst:.2f} dBFS ({bin(which).count('1')} stems)")
    if worst > -.3:
        issues.append(f"Music: a combination of stems peaks at {worst:.2f} dBFS")
    pairs = [to_db(rms(mix[i * 147000: (i + 1) * 147000])) for i in range(16)]
    print("mix RMS per bar:", " ".join(f"{q:.1f}" for q in pairs))


def main(detail):
    issues, rng = [], np.random.default_rng(3)
    total = 0
    table = []
    for g, names in EXPECT.items():
        have = {p.stem for p in (OUT / g).glob("*.wav")}
        issues += [f"{g}: missing {n}" for n in names if n not in have]
        issues += [f"{g}: unexpected {n}" for n in sorted(have - set(names))]
        rows = [check_file(g, n, issues, rng) for n in names if n in have]
        if detail:
            print(f"\n{g:24s} {'sec':>7s} {'peak':>6s} {'rms':>6s} {'loud':>6s} {'lufs':>6s}   loop join: step x usual, spectrum pct, burst dB, change and surprise / largest elsewhere")
            for r in rows:
                tail = f"   {r['step']:5.2f} {r['jump']:4.0f} {r['burst']:+6.1f} {r['over']:5.2f} {r['guess']:5.2f}" if r["loop"] else ""
                print(f"{r['name']:24s} {r['dur']:7.3f} {r['peak']:6.1f} {r['rms']:6.1f} {r['loud']:6.1f} {r['lufs']:6.1f}{tail}")
        size = sum(r["size"] for r in rows)
        total += size
        q = lambda k: (min(r[k] for r in rows), float(np.median([r[k] for r in rows])), max(r[k] for r in rows))
        if rows:
            table.append((g, len(rows), len(names), sum(r["dur"] for r in rows), q("dur"), q("peak"), q("rms"), q("loud"), size, sum(r["loop"] for r in rows)))
    print(f"\n{'group':10s} {'files':>7s} {'loops':>5s} {'total':>8s} {'duration (s)':>17s} {'peak (dBFS)':>16s} {'RMS (dBFS)':>18s} {'loudness as heard':>19s} {'MB':>7s}")
    for g, k, want, dur, d, p, r, l, size, loops in table:
        print(f"{g:10s} {k:3d}/{want:<3d} {loops:5d} {dur:7.1f}s {d[0]:8.2f}..{d[2]:<7.2f} {p[0]:7.1f}..{p[2]:<6.1f}  {r[0]:7.1f}..{r[2]:<6.1f}  {l[0]:8.1f}..{l[2]:<6.1f} {size / 1e6:8.1f}")
    print(f"{'all':10s} {sum(t[1] for t in table):3d}/{sum(t[2] for t in table):<3d}{'':71s}{total / 1e6:11.1f}\n")
    stem_sum(issues)
    print(f"\n{len(issues)} problems" + ("" if not issues else ":"))
    for i in issues:
        print(" ", i)
    return 1 if issues else 0


if __name__ == "__main__":
    sys.exit(main("--detail" in sys.argv))
