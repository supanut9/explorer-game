"""Inside the six homes: a clock, a kettle, a rocking chair, toys, Juno's instruments, Bram's oven (mono, saved with the other effects).

Everything here is heard from an arm's length in a small wooden room, so it is close, soft and nearly dry. What has a
pitch takes it from the notes of the island: D, E, F#, A and B, the same the handpan and the marimba play.
"""
import numpy as np
import scipy.fft as sfft
from scipy.signal import oaconvolve

import instruments as I
from creatures import curve
from sfx import PAN, air, cloth, creak, knock, mix, splash, sweep, thud, wood
from swaudio import (SR, TAU, at, bank, bank_loop, bell_curve, body_ir, bp, bubble, bubble_set, click_set, crumble, decay, env, even, events, fade,
                     formants, glottal_table, heavy, highpass_curve, highshelf, hit, hp, hz, lowpass_curve, lp, mono, noise, note, peak1, phase_of,
                     pluck, read, ring, rms, rng_for, room, save_loop, save_shot, scatter, secs, smoothstep, stick_slip, strike, tt, turbulence, tvf,
                     unit, wander)

MAKE = {}


def shot(name, level=-16.0, **kw):
    def deco(fn):
        MAKE[name] = lambda: save_shot("Sfx", name, fn(rng_for("home", name)), level, **kw)
        return fn
    return deco


def many(stem, count, level=-16.0, **kw):
    """Several takes of the same sound; the function gets its take number 0, 1, 2..."""
    def deco(fn):
        for i in range(count):
            name = f"{stem}_{i + 1}"
            MAKE[name] = lambda i=i, name=name: save_shot("Sfx", name, fn(rng_for("home", name), i), level, **kw)
        return fn
    return deco


def loop(name, blocks, level, take="", **kw):
    """A circle of blocks x 4096 samples, so that the moving filters fit. take picks another throw of the dice: the one in which nothing stands out."""
    def deco(fn):
        MAKE[name] = lambda: save_loop("Sfx", name, fn(rng_for("home", name + take), 4096 * blocks), level, by="lufs", **kw)
        return fn
    return deco


# ---------------------------------------------------------------- tools

def pitch(name):
    return float(hz(note(name)))


def drift(n, r, rate, slope=.5):
    return wander(n, r, rate, slope, loop=True)


def about(r, modes, spread=.03, loud=.3):
    """The same thing touched at another place: every mode a little off in pitch and strength."""
    return [(f * r.uniform(1 - spread, 1 + spread), a * r.uniform(1 - loud, 1 + loud), t * r.uniform(.85, 1.15)) for f, a, t in modes]


def touch(r, modes, ms, dur, spread=.03, loud=.3):
    return fade(peak1(bank(hit(ms, secs(dur)), about(r, modes, spread, loud))), 0, dur * .3)


def indoors(x, wet=.12, bright=5200):
    """A small room with wooden walls and a rug: the nearest wall answers at once, and nothing rings on."""
    ir = room("parlour", rt=(.42, .34, .17), pre=.0025, build=.007, lo=130, hi=bright, early=12, early_span=.024, early_gain=.9)[:, 0]
    w = oaconvolve(x, ir)
    y = np.concatenate([x, np.zeros(len(w) - len(x))])
    return y + wet * w * rms(x) / max(rms(w[: len(x)]), 1e-9)


def spaced(r, n, count, jitter=.25):
    """Moments spread evenly over a circle, each a little early or late."""
    return ((np.arange(count) + r.uniform(-jitter, jitter, count)) * n / count).astype(int) % n


def stick(r, n, rate):
    """Friction on a circle: `rate` small slips a second, evenly but never exactly."""
    count = int(n / SR * rate)
    return scatter(n, spaced(r, n, count, .30), r.lognormal(0, .3, count), [hit(.4), hit(.55), hit(.7)], r, loop=True)


def coil(x, echo, top, turns=36, a=.62, back=.74):
    """A long wire spring. Low waves run through it faster than high ones, so every trip to its end and back is a small rising 'oing'.
    echo is the time of one trip, top the highest tone the wire carries, back how much of a wave comes home."""
    n = len(x)
    m = sfft.next_fast_len(n + secs(2.2), real=True)
    w = TAU * np.arange(m // 2 + 1) / m
    late = np.exp(-1j * w * SR / (2 * top))
    trip = ((a + late) / (1 + a * late)) ** turns * np.exp(-1j * w * echo * SR) * back / np.sqrt(1 + (w * SR / TAU / (top * .8)) ** 6)
    return sfft.irfft(sfft.rfft(x, m) * trip / (1 + trip), m)[:n]


# ---------------------------------------------------------------- Wren: clock, kettle, rocking chair

@many("clock_tick", 2, -19.0)
def clock_tick(r, i):
    """A tooth lands on the pallet, and two metres of wooden case say the rest. The way back is lower and rounder."""
    up = (1.0, .87)[i]
    n = secs(.24)
    pallet = bank(hit(.30, n), [(1720 * up, 1, .016), (2610 * up, .65, .011), (3900 * up, .28, .007)])
    plate = bank(hit(.8, n), [(560 * up, 1, .036), (815 * up, .85, .028), (1190 * up, .6, .019)])
    case = bank(hit(2.2, n), [(122, .5, .10), (187, .9, .09), (268, .9, .07), (395, .7, .055)])
    tooth = mix((0, peak1(pallet), (.55, .40)[i]), (0, peak1(plate), .80), (.0012, peak1(case), .38))
    slip = touch(r, [(1450 * up, 1, .012), (2300 * up, .6, .008)], .35, .05)
    return indoors(mix((0, slip, .10), (.011, tooth, 1), (.036, tooth, .14)), .10)


@shot("clock_strike", -16.0, fout=1.0, floor=-56)
def clock_strike(r):
    """A leather hammer on long steel rods: D, with a low D under it and a little F# over it. Every partial is a pair that beats slowly, and the case hums along."""
    n = secs(2.9)
    y = np.zeros(n)
    for k, (name, g) in enumerate((("D4", 1), ("D3", .36), ("F#4", .40))):
        f = pitch(name)
        x = np.zeros(n)
        h = hit(1.18 * r.uniform(.9, 1.1))
        x[secs(.005 * k): secs(.005 * k) + len(h)] = h
        for q, a, d in ((1, 1, 3.5), (2.756, .64, 2.4), (5.404, .48, 1.43), (8.93, .60, .77), (13.3, .24, .33)):      # a rod that is held at one end
            if f * q < 7000:
                split = (.25 + f * q / 900) * 3.4
                w = r.uniform(.6, .8)
                y += g * r.uniform(.8, 1.1) * a * (w * ring(x, f * q - split * .4, d) + (1 - w) * ring(x, f * q + split * .6, d))
    hammer = mix((0, thud(r, 92, .09, .2), 1), (0, touch(r, [(170, 1, .06), (290, .8, .05), (470, .4, .03)], 2.8, .12), .7))
    y = peak1(y)
    y[: len(hammer)] += .46 * hammer
    wooden = oaconvolve(y, body_ir(r, 90, 1300, 60, .16, .05, tilt=-4))[:n]
    return indoors(peak1(y) + .33 * peak1(wooden), .10, 4200)


LID = [(941, .45, .023), (1510, 1, .027), (1978, .8, .025), (2394, .8, .021), (2957, .7, .018), (3482, .45, .016), (4378, .32, .013), (5888, .18, .009)]


@loop("kettle_rattle", 43, -24.0, "_g", top=-3.0, lowcut=60)
def kettle_rattle(r, n):
    """Water that rolls in a small iron belly, and a lid that the steam lifts again and again: it drops back with a few small hops, on another spot of its rim each time."""
    heat = np.exp(.164 * drift(n, r, 1.6))
    e = events(705 * heat * np.exp(.416 * drift(n, r, 15, .3)), r, n)
    bubbles = scatter(n, e, np.minimum(r.lognormal(0, .57, e.size), 4), bubble_set(r, 216, 3710, 90, (.02, .149), -.668), r, loop=True)
    churn = turbulence(n, r, .45, 90, 3000, 8, 1.2, 14)
    water = unit(unit(bubbles) + .546 * unit(tvf(noise(n, r, tilt=-3, loop=True), lambda t, f: bell_curve(f, 278, 1.15) * churn(t, f), 2048, loop=True)))
    r = rng_for("home", "kettle_lid_f")
    kinds = []
    for _ in range(24):
        a = touch(r, LID, r.uniform(.18, .65), .12, .036, .95)
        rim = bp(r.standard_normal(secs(.02)), 1150, 4200, 1) * decay(secs(.02), .012, .0008)
        a[: len(rim)] += .15 * peak1(rim)
        kinds.append(a)
    lifts = spaced(r, n, 14, .4)
    ts, am = [], []
    for c, a in zip(lifts, np.clip(r.lognormal(0, .20, lifts.size), .7, 1.25)):
        gap = r.uniform(.022, .051)
        for _ in range(r.integers(2, 7)):
            ts.append(c)
            am.append(a)
            c, gap, a = c + secs(gap), gap * r.uniform(.62, .92), a * r.uniform(.5, .9)
    chatter = scatter(n, ts, am, kinds, r, loop=True)
    pot = bank_loop(chatter, [(395, 1, .05), (610, .7, .04)], .5)
    puff = scatter(n, lifts, 1.0, [env([(0, 0), (.025, 1), (.09, .2), (.15, 0)], secs(.15))], r, loop=True)
    steam = tvf(noise(n, r, loop=True), lambda t, f: bell_curve(f, 2900, .75), 1024, loop=True) * (.35 + np.minimum(puff, 1.6))
    return lp(water + .60 * unit(unit(chatter) + .16 * unit(pot)) + .22 * unit(steam), 5600, 1, loop=True)


@shot("kettle_whistle", -17.0, fin=.03, fout=.12, floor=-50)
def kettle_whistle(r):
    """Steam finds the hole in the spout: first only breath, then a note that climbs into place, wavers, and sinks when the kettle leaves the fire."""
    d = 3.05
    n = secs(d)
    t = tt(n)
    sing = env([(0, 0), (.8, .25), (1.15, 1), (2.2, 1), (2.6, .3), (d, 0)], n)
    waver = np.sin(TAU * np.cumsum(5.0 * (1 + .10 * wander(n, r, 1.5))) / SR)
    m = note("A6") + env([(0, -6.9), (.35, -3.8), (.75, -.8), (1.05, 0), (2.22, 0), (2.5, -1.4), (d, -9.5)], n) + .21 * sing * waver + .055 * wander(n, r, 14, .3)
    loud = env([(0, 0), (.15, .03), (.5, .20), (.85, .72), (1.1, 1), (2.2, .95), (2.45, .55), (2.75, .16), (d, 0)], n) * (1 + .07 * sing * np.roll(waver, 900) + .036 * wander(n, r, 40, .2))
    f = hz(m)
    ph = phase_of(f)
    y = (np.sin(TAU * ph) + .07 * np.sin(2 * TAU * ph + .6) + .01 * np.sin(3 * TAU * ph + 1.1)) * loud
    lag = np.interp(t - .05, t, m) - 3 + .06 * wander(n, r, 6, .5)                    # a second hole, F# under the A, speaks later and softer
    y += .39 * np.sin(TAU * phase_of(hz(lag))) * env([(0, 0), (.80, 0), (1.25, 1), (2.15, .9), (2.40, .2), (2.6, 0), (d, 0)], n) * loud
    breath = tvf(noise(n, r), lambda q, g: np.exp(-.5 * ((g - at(f, q)) / (.0106 * at(f, q))) ** 2) + .06 * bell_curve(g, 1.6 * at(f, q), .35), 1024)
    steam = tvf(noise(n, r, tilt=-1), lambda q, g: bell_curve(g, 1400 + 920 * at(sing, q), .8), 1024) * env([(0, 0), (.3, .55), (1.0, 1), (2.2, .9), (2.7, .4), (d, 0)], n)
    return indoors(y + .38 * unit(breath) * loud ** .7 + .045 * unit(steam), .24)


@shot("pour_tea", -17.0, fin=.004, fout=.08)
def pour_tea(r):
    """A thin stream into a cup. The air above the tea gets shorter, so its note climbs; at the end two drops are left."""
    d = 1.62
    n = secs(d)
    flow = env([(0, 0), (.03, .8), (.12, 1), (1.05, .9), (1.28, .45), (1.40, .05), (1.46, 0), (d, 0)], n)
    full = np.clip(np.cumsum(flow) / np.sum(flow), 0, 1)
    air_note = 343 / (4 * (.129 - .088 * full))                                       # a pipe closed at one end, 13 cm long and then 4
    e = events(1380 * flow * np.exp(.5 * wander(n, r, 22, .3)), r, n)
    f = np.sort(np.exp(r.uniform(np.log(527), np.log(5700), 120)))
    pick = np.clip(np.searchsorted(f, 1.52 * air_note[e] ** .93 * 1500 ** .07 * np.exp(r.normal(0, .55, e.size))), 0, 119)      # small bubbles as the room gets small
    babble = scatter(n, e, np.minimum(r.lognormal(0, .73, e.size), 4) * flow[e], [bubble(q, r, r.uniform(.02, .27)) * (q / 700) ** -.365 for q in f], r, pick=pick)
    stream = noise(n, r, tilt=-.4, lo=300, hi=6500) * flow * np.exp(.30 * wander(n, r, 30, .3))
    src = unit(babble) + .126 * unit(stream)
    sung = tvf(src, lambda q, g: bell_curve(g, at(air_note, q), .26) + .30 * bell_curve(g, 3 * at(air_note, q), .21), 1024)
    y = unit(src) + .75 * unit(sung)
    splat = mix((0, touch(r, [(900, 1, .03), (1650, .6, .02), (2700, .3, .012)], .8, .08), .5), (0, air(r, .06, [(0, 0), (.002, 1), (.02, .3), (.059, 0)], 500, 3600, -2), .30))
    y[: len(splat)] += .4 * splat
    for q, g in ((1.44, 1.0), (1.535, .55)):
        b = bubble(float(air_note[-1]) * r.uniform(.80, .95), r, .22, .07)
        y[secs(q): secs(q) + len(b)] += 1.6 * g * b[: n - secs(q)]
    return indoors(lp(y, 7000, 1), .10)


@many("chair_rock", 2, -18.0, fout=.06)
def chair_rock(r, i):
    """Two curved runners roll over four boards, spot after spot, while the weight leans into a joint that creaks: quicker on the way there, slower on the way back."""
    d = .95
    n = secs(d)
    lean = env([(0, 0), (.12, .4), (.44, 1), (.72, .45), (d, 0)], n)
    roll = tvf(noise(n, r, tilt=-3), lambda t, f: bell_curve(f, 115 * (1 + .45 * at(lean, t)), .7), 2048) * lean * np.exp(.6 * wander(n, r, 34, .2))
    q = np.sort(r.uniform(.06, .86, 34))
    grain = [touch(r, [(150, .5, .035), (262, .9, .035), (430, 1, .026), (720, .7, .018), (1240, .4, .012), (2100, .15, .007)], r.uniform(.5, 1.6), .10, .2, .5) for _ in range(12)]
    spots = scatter(n, [secs(v) for v in q], at(lean, q) * r.lognormal(0, .5, 34), grain, r)
    parts = [(0, unit(roll), .04), (0, peak1(spots), .34)]
    for k, (v, g) in enumerate(((.13, .55), (.31, .8), (.50, 1.0), (.70, .5))):       # each board has its own voice
        base = (118, 134, 109, 126)[k if i == 0 else 3 - k]
        parts.append((v + r.uniform(-.015, .015), mix((0, knock(r, base, 2.4, .075, .30, 6, .008), 1), (.013, knock(r, base * 1.09, 2.2, .06, .24, 6, .008), .5), (0, thud(r, base * .62, .08, .1), .6)), .28 * g))
    rate = ([(0, 24), (.22, 52), (.55, 80)], [(0, 80), (.18, 52), (.55, 24)])[i]
    joint = creak(r, .55, rate, [(0, 0), (.06, .7), (.30, 1), (.47, .5), (.55, 0)], wood(r, (420, 365)[i], 1.2, .045, 8), .06, .5, .03)
    return indoors(lp(mix(*parts, (.20, peak1(joint), .85)), 4800, 1), .14)


# ---------------------------------------------------------------- Pip: marbles, a bell, a bed to hop on, a spinning top

@loop("marble_roll", 28, -23.0, "_d", top=-4.0, lowcut=90)
def marble_roll(r, n):
    """Glass in a wooden groove: a smooth, hollow purr. The marble is not quite round, so it comes and goes nine times in this loop, and the grain of the wood ticks a little."""
    g = rng_for("home", "marble_track")                                               # the boards of the track answer everywhere, no tone sticks out
    f = np.exp(np.linspace(np.log(378), np.log(4760), 16)) * g.uniform(.94, 1.06, 16)
    track = list(zip(f, np.exp(-.5 * (np.log2(f / 920) / 1.56) ** 2) * g.uniform(.7, 1.3, 16), .0158 * (f / 900) ** -.6))
    turn = np.arange(n) / n * 9
    wobble = 1 + .15 * np.sin(TAU * turn + .5 * drift(n, r, .8)) + .075 * np.sin(2 * TAU * turn + 1.1) + .06 * drift(n, r, 5)
    grain = crumble(r, n, 1270 * wobble ** 2, 700, 4200, (.0004, .0018), .2, 3.2, .35, 40, 48, loop=True)
    smooth = noise(n, r, tilt=-.5, lo=180, hi=5000, loop=True) * wobble * np.exp(.06 * drift(n, r, 40, .2))
    x = .30 * unit(grain) + unit(smooth)
    return lp(unit(bank_loop(x, track, 1.0)) + .10 * unit(lp(x, 6000, 1, loop=True)), 5700, 1, loop=True)


TOK = [(538, .8, .027), (908, 1, .022), (1449, .95, .017), (2357, .71, .012), (3565, .43, .008)]


@many("marble_drop", 3, -17.5)
def marble_drop(r, i):
    """Glass on wood: a bright little tock and a small hop or two, each shorter and softer than the one before."""
    gap, spring, lift, hops = ((.118, .50, 1.0, 3), (.096, .42, 1.12, 2), (.150, .40, .90, 3))[i]
    t, g, parts = 0.0, 1.0, []
    for _ in range(hops):
        spot = [(f * lift, a, q) for f, a, q in TOK]
        parts += [(t, touch(r, spot, .24 + .25 * (1 - g), .12, .03, .35), g), (t, touch(r, [(5300, 1, .010), (7100, .5, .007), (3650, .6, .012)], .10, .03), .15 * g), (t, thud(r, 165 * lift, .045, .1), .24 * g)]
        t, gap, g = t + gap, gap * spring, g * spring * r.uniform(.85, 1.1)
    return indoors(lp(mix(*parts), 8500, 1), .13)


@shot("toy_bell", -17.0, fout=.5)
def toy_bell(r):
    """A brass bell no bigger than a plum: one bright note, and the clapper swings on and touches it once more."""
    f = pitch("D6") * .997
    n = secs(2.6)
    one = peak1(strike(n, [(f * .5, .15, 2.21), (f, 1, 2.0), (f * 2, .36, 1.33), (f * 2.42, .097, 1.1), (f * 3, .097, .88), (f * 3.72, .25, .66), (f * 4.6, .25, .44), (f * 5.9, .175, .29)], .17, r, 5.75))
    tick = touch(r, [(3100, 1, .012), (4700, .6, .008), (1900, .5, .015)], .15, .04)
    return indoors(highshelf(mix((0, one, 1), (.262, one, .40), (0, tick, .08)), 3200, -1.0), .12)


@many("bed_spring", 3, -15.5, fout=.12)
def bed_spring(r, i):
    """Somebody lands on a mattress: straw gives, the coils under it take the weight, throw it back, and go on about it for a while."""
    f = pitch(("A2", "B2", "D3")[i])
    n = secs(1.05)
    t = tt(n)
    sway = (9.0, 9.7, 10.5)[i]
    swing = np.sin(TAU * sway * t - 1.2) * np.exp(-t / .24)
    ph = np.cumsum(f * (1 + .12 * np.exp(-t / .035) + .06 * swing)) / SR
    lips = 520 * 2 ** (.6 * swing)                                                    # opens and closes: this is the "oi"
    y = np.zeros(n)
    for k in range(1, 9):
        g = k ** -1.2 * (.35 + 1.25 * bell_curve(k * f, lips, .55))
        y += g * np.sin(TAU * k * np.sqrt(1 + .004 * k * k) * ph + r.uniform(0, .8)) * np.exp(-t / (.16 * k ** -.45))
    y *= smoothstep(t / .009) * (1 - .35 * np.exp(-t / .4) * (.5 - .5 * np.cos(TAU * sway * t)))
    push = np.zeros(n)
    push[: len(hit(.8))] = hit(.8)
    push[: secs(.02)] += .04 * bp(r.standard_normal(secs(.02)), 200, 1500, 1) * decay(secs(.02), .02, .002)
    push[secs(.15): secs(.15) + len(hit(1.2))] += .4 * hit(1.2)                       # the weight leaves them again
    trip = (.060, .056, .052)[i]
    springs = sum(g * peak1(coil(push, trip * q * r.uniform(.97, 1.03), top, back=.67)) for q, top, g in ((1, 1150, 1), (.77, 940, .45), (1.29, 1030, .30), (.6, 1500, .27)))
    down = env([(0, 0), (.012, 1), (.06, .35), (.15, .05), (.22, .30), (.30, .10), (.45, 0), (1.05, 0)], n)
    straw = crumble(r, n, 1500 * down, 700, 3300, (.0010, .0055), .2, 1.8, .9, 30)
    sack = noise(n, r, tilt=-4, lo=90, hi=800) * down
    return indoors(lp(mix((0, peak1(y), .60), (0, peak1(springs), .75), (0, thud(r, f * .62, .13, .35, .03), .5), (0, peak1(sack), .48), (0, even(straw), .045)), 5000, 1), .12)


@loop("top_hum", 28, -24.0, top=-4.0, lowcut=60)
def top_hum(r, n):
    """A wooden top with slots in its belly: it blows a small chord as it turns, leans a little, and its tip sings on the board."""
    base = np.arange(n) / n
    lean = np.sin(TAU * 21 * base + .6 * drift(n, r, .7))                             # eight times a second
    chord = (("A4", 1.0), ("D5", .22), ("A5", .16), ("D6", .32), ("F#6", .19))
    y = np.zeros(n)
    for q, a in chord:
        whole = round(pitch(q) * n / SR)                                              # whole waves in the circle
        for k, h in ((1, 1), (2, .10), (3, .185)):                                    # every slot is a small reed of air
            for side, g in ((0, .7), (1, .3)):
                y += a * h * g * np.sin(TAU * (k * whole + side) * base + .09 * a * lean + r.uniform(0, TAU)) * (1 + .10 * drift(n, r, 3))
    y *= 1 + .25 * lean
    blow = tvf(noise(n, r, loop=True), lambda t, g: sum(a * bell_curve(g, pitch(q), .0215) for (q, _), a in zip(chord, (1, .6, .4, .3, .2))), 4096, loop=True)
    tip = bank_loop(stick(r, n, 101) + .02 * noise(n, r, loop=True), [(310, 1, .030), (540, .9, .022), (905, .6, .016), (1500, .35, .010)], 1.0) * (1 + .5 * lean)
    return lp(unit(y) + .52 * unit(blow) + .16 * unit(tip), 5000, 1, loop=True)


# ---------------------------------------------------------------- Juno: gramophone, piano, lute

@loop("record_crackle", 124, -33.0, top=-9.0, lowcut=40)
def record_crackle(r, n):
    """The groove between two songs: a soft hiss through the horn, dust, and a turntable that breathes. No click stands out, so none can be recognised."""
    turns = 15                                                                        # 78 a minute
    swish = np.sin(TAU * turns * np.arange(n) / n + .5 * drift(n, r, .4))
    horn = lambda f: (.55 + bell_curve(f, 820, .55) + .55 * bell_curve(f, 1900, .45)) * highpass_curve(f, 210, 1.5) * lowpass_curve(f, 3200, 2.0)
    hiss = tvf(noise(n, r, tilt=-1.5, loop=True), lambda t, f: horn(f) * (1 + .10 * at(swish, t)), 2048, loop=True)
    rumble = tvf(noise(n, r, tilt=-3, loop=True), lambda t, f: bell_curve(f, 62, .6), 4096, loop=True) * (1 + .2 * drift(n, r, 2))
    fine = events(26 * np.exp(.5 * drift(n, r, 1.2)), r, n)
    dust = scatter(n, fine, np.minimum(heavy(r, fine.size, 1.7), 3.2), click_set(r, 900, 4200, 40, (.0006, .0022), .25), r, loop=True)
    some = events(3.4 * np.exp(.4 * drift(n, r, 1.0)), r, n)
    pops = scatter(n, some, r.uniform(.6, 1.0, some.size), click_set(r, 420, 1700, 24, (.0015, .0050), .5), r, loop=True)
    crack = tvf(dust + 1.5 * pops, lambda t, f: horn(f), 1024, loop=True)
    return unit(hiss) + .55 * unit(rumble) + .80 * unit(crack)


@shot("record_needle", -18.0, fout=.25, floor=-52)
def record_needle(r):
    """The needle touches down: a soft thump in the horn, a short scratch until it finds the groove, then dust."""
    n = secs(.95)
    down = mix((0, thud(r, 78, .12, .3, .02), 1), (0, touch(r, [(330, 1, .022), (610, .8, .016), (1150, .6, .010), (2100, .3, .006)], .92, .07), .55))
    slide = env([(0, 0), (.014, .6), (.074, 1), (.105, .35), (.148, .8), (.20, .15), (.253, 0), (.95, 0)], n)
    fc = env([(0, 1380), (.074, 1990), (.105, 1380), (.148, 1790), (.211, 1100), (.95, 1100)], n, "exp")
    scratch = tvf(noise(n, r), lambda t, f: bell_curve(f, at(fc, t), .30), 512) * slide * np.exp(.33 * wander(n, r, 90, .2))
    groove = noise(n, r, tilt=-2, lo=400, hi=3200) * env([(0, 0), (.08, .2), (.24, 1), (.6, .8), (.94, 0)], n)
    dust = scatter(n, [secs(q) for q in np.sort(r.uniform(.22, .78, 9))], r.uniform(.3, 1, 9), click_set(r, 700, 2600, 8, (.0010, .0035), .4), r)
    return indoors(lp(mix((0, down, .88), (.084, unit(scratch), .062), (0, unit(groove), .022), (0, peak1(dust), .34)), 5200, 1), .10, 3800)


@many("crank", 3, -17.5)
def crank(r, i):
    """A quarter turn of the crank: teeth slip past the pawl, each a little later and stronger than the last, and the spring in the box tightens."""
    tight = (1.0, 1.07, 1.15)[i]
    times = np.cumsum(np.concatenate([[.022], np.linspace(.085, .120, 4) * r.uniform(.92, 1.08, 4)]))
    parts = []
    for k, q in enumerate(times):
        g = .6 + .1 * k
        tooth = touch(r, [(1024 * tight, 1, .021), (1737 * tight, .9, .016), (2737 * tight, .55, .011), (4025 * tight, .30, .007)], .20, .08, .02)
        parts += [(q, tooth, .60 * g), (q, touch(r, [(196, 1, .055), (318, .85, .042), (505, .5, .030), (820, .25, .018)], 1.5, .14, .02), .27 * g), (q - .014, tooth, .12 * g)]
    d = float(times[-1]) + .05
    n = secs(d)
    pull = env([(0, 0), (.05, .5), (d * .7, 1), (d - .02, .6), (d, 0)], n)
    x = stick_slip(n, r, env([(0, 92 * tight), (d, 138 * tight)], n), .20, .7) * pull
    spring = bank(np.concatenate([x, np.zeros(secs(.08))]), [(178 * tight, 1, .060), (301 * tight, .8, .050), (467 * tight, .55, .040), (790 * tight, .3, .028)])
    return indoors(lp(mix(*parts, (0, peak1(spring), .07)), 6000, 1), .13)


@many("piano", 8, -14.0, fout=1.1, floor=-56)
def piano(r, i):
    """A small piano with felt in front of the strings: a round note, a hint of the hammer, a long warm end."""
    y = mono(I.felt_piano(note(PAN[i]), 3.6, .62, r)) * 2
    return indoors(y, .08, 3800)


LUTE = ["A3", "D4", "F#4", "A4", "D5"]


@many("lute_strum", 2, -15.0, fout=.7, floor=-54)
def lute_strum(r, i):
    """Five courses of gut under a thumb, a D that begins on its fifth: down over all of them, then back up."""
    n = secs(2.7)
    y = np.zeros(n)
    t = .0
    for k, s in enumerate((range(5), range(4, -1, -1))[i]):
        f = pitch(LUTE[s])
        g = ((.80, .86, .92, 1.0, .95), (.95, 1.0, .88, .72, .58))[i][k] * r.uniform(.93, 1.05)
        m = n - secs(t)
        for cents, w in ((-2.0, .62), (2.0, .42)):                                    # every course is a pair
            q = pluck(f * 2 ** ((cents + r.uniform(-.5, .5)) / 1200), m, r, 2.1 * (f / 220) ** -.30, (.67, .62)[i], .204 * r.uniform(.9, 1.1), .58, .08)
            y[secs(t):] += g * w * q * smoothstep(tt(m) / .0015)
        tip = bp(r.standard_normal(secs(.03)), 700, 4200, 1) * decay(secs(.03), .018, .002)
        y[secs(t): secs(t) + len(tip)] += .15 * g * tip
        t += .029 * (1.1, 1.0, .95, .9, 0)[k] * r.uniform(.85, 1.15)
    belly = body_ir(r, 95, 3800, 120, .13, .03, tilt=-3.0, length=.22)
    return indoors(lp(.6 * y + .4 * oaconvolve(y, belly)[:n], 7000, 1), .10)


# ---------------------------------------------------------------- Bram: oven, dough, ladles, flour

@many("door_knock", 3, -15.5, fout=.06)
def door_knock(r, i):
    """Knuckles on a thick door: skin and bone first, then the boards, then the hollow of the room behind them."""
    q = (1.0, 1.045, .965)[i]                                                         # nobody hits the same spot twice
    boards = touch(r, [(188 * q, 1, .050), (301 * q, .95, .046), (468 * q, .7, .036), (742 * q, .45, .025), (1190 * q, .24, .015), (1840 * q, .10, .009)], .9, .26, .02)
    hollow = mix((0, thud(r, 92 * q, .085, .10, .02), 1), (.004, thud(r, 147 * q, .060, .06), .5))
    knuckle = air(r, .024, [(0, 0), (.0012, 1), (.006, .3), (.023, 0)], 500, 3600, -3)
    latch = touch(r, [(1320, 1, .018), (2160, .7, .014), (3240, .35, .009)], .3, .06)  # the iron on the other side answers a little
    return indoors(lp(mix((0, boards, .78), (.001, hollow, .52), (0, knuckle, .16), (.009, latch, .045)), 5600, 1), .15)


@shot("oven_door", -16.5, fout=.10)
def oven_door(r):
    """A small iron door: the latch lifts, the hinge murmurs, the fire takes a breath, and the plate leans against the bricks."""
    plate = [(270, 1, .165), (413, .8, .178), (630, .8, .165), (959, .7, .140), (1435, .45, .102), (2106, .25, .064)]
    latch = mix((0, touch(r, [(640, 1, .036), (1080, .9, .032), (1760, .7, .026), (2700, .4, .018)], .29, .12), .8), (.052, touch(r, plate, .5, .40), .53))
    hinge = creak(r, .50, [(0, 69), (.22, 117), (.50, 80)], [(0, 0), (.10, .8), (.28, 1), (.50, 0)], [(q * r.uniform(.96, 1.04), a, t * .4) for q, a, t in plate[1:]], .19, .7, .05)
    breath = sweep(r, .95, [(0, 110), (.30, 230), (.94, 130)], [(0, 0), (.30, 1), (.6, .55), (.94, 0)], .9, -3, 2048, ([(0, 8), (.9, 6)], .3))
    stop = mix((0, touch(r, plate, .92, .55), .52), (0, thud(r, 96, .11), .5), (0, knock(r, 148, 2.4, .08, .24, 6, .01), .5))
    return indoors(lp(mix((0, latch, .48), (.10, peak1(hinge), .50), (.12, breath, .065), (.63, stop, .72)), 5200, 1), .13)


@loop("oven_roar", 128, -27.0, top=-4.0, lowcut=34)
def oven_roar(r, n):
    """Fire in a chamber of bricks: it breathes low and slow, flutters, and what cracks in there arrives as a soft knock."""
    draught = .70 + .20 * np.tanh(.6 * drift(n, r, .5) + .5 * drift(n, r, 4.5, .4))   # no gust may stand out, or the loop would be known by it
    churn = turbulence(n, r, .276, 45, 1500, 8, .8, 7.8)
    body = tvf(noise(n, r, tilt=-3.5, loop=True), lambda t, f: (bell_curve(f, 119 * (1 + .35 * at(draught, t)), .75) + .5 * bell_curve(f, 205, .5)) * at(draught, t) * churn(t, f), 2048, loop=True)
    lick = tvf(noise(n, r, tilt=-2, loop=True), lambda t, f: bell_curve(f, 581 * (1 + .4 * at(draught, t)), .8) * at(draught, t) ** 2.2 * churn(t, f), 2048, loop=True)
    e = events(5.6 * np.exp(.5 * drift(n, r, .6)), r, n)
    logs = scatter(n, e, r.uniform(.45, 1.0, e.size), [touch(r, [(168, 1, .045), (290, .8, .032), (520, .4, .018), (880, .15, .010)], r.uniform(.5, 1.4), .10, .22) for _ in range(20)], r, loop=True)
    e = events(18.9 * np.exp(.7 * drift(n, r, 1.1)), r, n)
    embers = scatter(n, e, np.minimum(heavy(r, e.size, 1.6), 3.5), click_set(r, 500, 2680, 30, (.0008, .005), .5), r, loop=True)
    chamber = bank_loop(body + .5 * lick, [(94, 1, .20), (151, .6, .15), (237, .35, .10)], 1.5)
    return lp(.80 * unit(body) + .43 * unit(lick) + .30 * unit(chamber) + .12 * unit(logs) + .14 * unit(embers), 3800, 1, loop=True)


@many("dough", 3, -18.0)
def dough(r, i):
    """Bram's hands: a slap on the floured table, a long push, a fold that pats itself down."""
    table = lambda g: mix((0, knock(r, 128, 3.0, .08, .22, 6, .004), .04), (0, thud(r, 72, .055, .16, .02), 1.0)) * g        # hardly any wood: the dough lies between
    pap = lambda g, lo=480, hi=2300: air(r, .13, [(0, 0), (.006, 1), (.020, .34), (.055, .10), (.128, 0)], lo, hi, -2.6) * g
    flour = lambda d, g: sweep(r, d, [(0, 1500), (d, 1100)], [(0, 0), (.02, 1), (d * .4, .35), (d - .002, 0)], .7, -1, 512) * g

    def lump(f, g):                                                                   # the dough itself: soft and a little wet, it gives way under the hand
        n = secs(.20)
        y = tvf(noise(n, r), lambda t, q: bell_curve(q, f * (1 + .5 * np.exp(-np.maximum(t, 0) / .025)), .83), 512)
        return g * unit(y * env([(0, 0), (.007, 1), (.035, .5), (.09, .12), (.198, 0)], n))

    def cling(d, rate, g):                                                            # it lets go of the hand in small sticky clicks
        n = secs(d)
        e = events(env([(0, 0), (d * .2, rate), (d * .7, rate * .5), (d, 0)], n), r, n)
        return peak1(scatter(n, e, np.minimum(r.lognormal(0, .8, e.size), 4), click_set(r, 420, 2200, 30, (.0015, .006), .8), r)) * g

    if i == 0:
        y = mix((0, pap(1), .30), (0, table(1), .42), (.004, lump(850, 1), .236), (.03, cling(.18, 210, 1), .18), (.01, flour(.26, 1), .044))
    elif i == 1:
        d = .52
        n = secs(d)
        push = env([(0, 0), (.10, .5), (.26, 1), (.40, .5), (d, 0)], n)
        squash = tvf(noise(n, r, tilt=-3), lambda t, f: bell_curve(f, 230 + 260 * at(push, t), .8), 1024) * push * np.exp(.55 * wander(n, r, 26, .3))
        skin = crumble(r, n, 420 * push, 380, 1700, (.002, .008), .5, 1.8, 1.0, 22)
        lean = creak(r, .36, [(0, 30), (.18, 44), (.36, 34)], [(0, 0), (.16, 1), (.36, 0)], wood(r, 185, 1, .05, 6), .2, .6)
        y = mix((0, unit(squash), .12), (0, even(skin), .040), (.08, peak1(lean), .07), (.04, cling(.42, 90, 1), .10), (.30, table(1), .20), (.30, lump(800, 1), .06))
    else:
        fold = mix((0, pap(1), .216), (0, table(1), .32), (.004, lump(880, 1), .17))
        rest = mix((0, pap(1, 420, 1900), .15), (0, table(1), .21), (.003, lump(760, 1), .12))
        y = mix((0, cling(.12, 160, 1), .08), (.07, fold, 1), (.235, rest, 1), (.25, flour(.20, 1), .030))
    return indoors(lp(y, 4800, 1), .12)


@many("ladle", 4, -18.0, fout=.25)
def ladle(r, i):
    """Copper bowls and iron handles on one rail: they swing into each other, touch a few times and hang still."""
    a, b = (("B4", "E5"), ("D5", "A5"), ("A4", "D5"), ("F#5", "B5"))[i]

    def bowl(name, long):
        f = pitch(name) * 1.0085                                                      # the lower one of each pair is the stronger one: this puts the ear back on the note
        upper = ((1.47, .334, .7), (2.09, .213, .6), (2.66, .213, .5), (3.39, .213, .4), (4.12, .244, .32), (5.35, .244, .24), (6.9, .171, .16))
        return peak1(strike(secs(1.1), [(f, .771, long)] + [(f * q * r.uniform(.99, 1.01), g, long * h) for q, g, h in upper], .49, r, 15.5))

    iron = lambda: touch(r, [(410, .5, .045), (815, .8, .060), (1420, 1, .055), (2260, .9, .050), (3350, .6, .035), (4700, .35, .025)], .164, .20, .08, .6)
    scrape = lambda: bp(r.standard_normal(secs(.05)), 1500, 5000, 1) * decay(secs(.05), .04, .003) / 4
    t, g, gap, parts = 0.0, 1.0, r.uniform(.045, .10), []
    for k in range((4, 3, 5, 4)[i]):
        one, two = (a, b) if k % 2 == 0 else (b, a)
        parts += [(t, bowl(one, .68 * r.uniform(.7, 1.2)), .55 * g), (t + .001, bowl(two, .68 * r.uniform(.4, .8)), .32 * g), (t, iron(), .90 * g), (t, scrape(), .47 * g)]
        t, gap, g = t + gap, gap * r.uniform(.55, 1.5), g * r.uniform(.45, .9)
    return indoors(highshelf(lp(mix(*parts), 8000, 1), 2600, -5.9), .13)


@shot("flour_puff", -18.0, fout=.12, floor=-52)
def flour_puff(r):
    """A pat on a full sack: soft weight, linen, and a cloud that takes its time."""
    n = secs(.80)
    m = secs(.16)
    lump = tvf(noise(m, r), lambda t, f: bell_curve(f, 202 * (1 + .4 * np.exp(-np.maximum(t, 0) / .03)), .43), 1024) * env([(0, 0), (.012, 1), (.05, .42), (.10, .12), (.159, 0)], m)
    pat = mix((0, unit(lump), .35), (0, thud(r, 202, .10, .25, .012), .20), (0, air(r, .13, [(0, 0), (.0124, 1), (.040, .35), (.128, 0)], 160, 620, -3), .38))
    linen = cloth(r, .20, [(0, 0), (.014, 1), (.06, .35), (.195, 0)], 420, 2600, 34)
    cloud = tvf(noise(n, r, tilt=-1), lambda t, f: bell_curve(f, 2110 * np.exp(-np.maximum(t, 0) / .55) + 420, .75), 1024)
    cloud *= env([(0, 0), (.027, .8), (.077, 1), (.25, .45), (.50, .12), (.79, 0)], n) * np.exp(.25 * wander(n, r, 16, .4))
    return indoors(mix((0, pat, .85), (0, linen, .020), (.004, unit(cloud), .037)), .10)


# ---------------------------------------------------------------- a sneeze

VOWEL = {"i": (420, 1950, 2650), "u": (380, 1080, 2350), "uh": (560, 1220, 2450)}


def mouth(r, dur, f0, amp, vowels, breath, size=1.18, open_q=.62, tilt=-1.5):
    """The throat of the villagers' voices: a pulse and some breath through five formants. f0 and amp run over 0..1, vowels is (from, to)."""
    n = secs(dur)
    f = curve(f0, n, log=True) * (1 + .008 * wander(n, r, 30, .5))
    ph = phase_of(f, r.uniform())
    voice = read(glottal_table(float(f.mean()), open_q, tilt, 9000), ph)
    puff = hp(r.standard_normal(n), 900, 1) * (.35 + .65 * np.clip(np.sin(TAU * ph), 0, 1)) * breath
    go = smoothstep(np.linspace(0, 1, n))
    tracks = [((a + (b - a) * go) * size, w * size ** .5, 1) for a, b, w in zip(VOWEL[vowels[0]], VOWEL[vowels[1]], (90, 110, 160))]
    y = formants(voice + puff, tracks + [(3450 * size ** .8, 240, 1), (4500 * size ** .7, 340, 1)])
    return lp(y, 7000, 1) * np.clip(curve(amp, n), 0, None)


@shot("sneeze", -16.0, fin=.01, fout=.05, floor=-46, lowcut=120)
def sneeze(r):
    """A small gasp that climbs, a moment of surprise, and out it comes. No words, nobody in particular."""
    gasp = mouth(r, .28, [(0, 327), (.6, 392), (1, 496)], [(0, 0), (.25, .35), (.75, 1), (.93, .8), (1, 0)], ("uh", "i"), 1.29, open_q=.74, tilt=-5)
    n = secs(.141)
    hush = tvf(noise(n, r), lambda t, f: bell_curve(f, 2870 * (1 - .22 * np.clip(np.maximum(t, 0) / .141, 0, 1)), .40) + .32 * bell_curve(f, 1250, .45), 512)
    hush *= env([(0, 0), (.015, 1), (.063, .75), (.106, .30), (.140, 0)], n) * np.exp(.25 * wander(n, r, 60, .3))
    pop = bp(r.standard_normal(secs(.016)), 500, 2600, 1) * decay(secs(.016), .012, .0008)
    out = mouth(r, .216, [(0, 377), (.12, 502), (.4, 432), (1, 250)], [(0, 0), (.10, .8), (.22, 1), (.5, .55), (.8, .18), (1, 0)], ("uh", "u"), .54, open_q=.58)
    return indoors(mix((0, peak1(gasp), .27), (.44, peak1(pop), .20), (.44, unit(hush), .125), (.555, peak1(out), .87), (.44, thud(r, 128, .07, .3), .20)), .10)


# ---------------------------------------------------------------- Ines and the player's own house

@many("glass", 4, -18.5, fout=.5)
def glass(r, i):
    """Drops of coloured glass on threads: two of them meet, part, and touch again more softly."""
    a, b = (("E6", "B5"), ("F#6", "D6"), ("A6", "E6"), ("B6", "F#6"))[i]

    def drop(name, long):
        f = pitch(name)
        m = [(f, 1, long), (f * 2.0, .006, long * .55), (f * 2.32, .31, long * .5), (f * 2.76, .31, long * .42), (f * 3.55, .35, long * .3), (f * 4.6, .50, long * .2), (f * 5.9, .50, long * .14)]
        return peak1(strike(secs(1.8), [q for q in m if q[0] < 12000], .128, r, 1.0))

    gap = r.uniform(.040, .098)
    again = r.uniform(.195, .345)
    y = mix((0, drop(a, 1.19), 1), (.0015, drop(b, .95), .29), (gap, drop(b, 1.19), .23), (again, drop(a, 1.19), .092), (again * 1.6, drop(b, 1.19), .057))
    return indoors(highshelf(lp(y, 9500, 1), 3600, -1.3), .12)


@many("paint_step", 3, -18.5)
def paint_step(r, i):
    """A boot in a puddle of oil paint: a flat pat, the paint squeezes out under the sole, and does not want to let go."""
    lean = (1.0, .88, 1.13)[i]
    d = .50
    n = secs(d)
    up = .176 * r.uniform(.94, 1.06)                                                  # here the boot begins to come off
    pat = air(r, .10, [(0, 0), (.004, 1), (.016, .40), (.050, .10), (.098, 0)], 180 * lean, 1390 * lean, -3)
    board = mix((0, knock(r, 118 * lean, 2.4, .085, .22, 6, .006), .8), (0, thud(r, 82 * lean, .09, .15), 1))
    press = env([(0, 0), (.010, 1), (.05, .55), (.12, .10), (.16, 0), (d, 0)], n)
    lift = env([(0, 0), (up, 0), (up + .06, .8), (up + .11, 1), (up + .16, .45), (up + .22, .06), (d, 0)], n)
    wet = press + 1.08 * lift
    gap = env([(0, 920), (.10, 480), (up, 410), (up + .16, 1390), (d, 1390)], n, "exp") * lean      # the hollow under the sole closes and opens: its note sinks and climbs
    f = np.sort(np.exp(r.uniform(np.log(300), np.log(5000), 100)))

    def blob(q):                                                                      # paint is thick: its bubbles are over at once
        b = bubble(q, r, r.uniform(.05, .37))
        return b * np.exp(-tt(len(b)) / .035) * (q / 700) ** -.5

    e = events(647 * wet, r, n)
    pick = np.clip(np.searchsorted(f, gap[e] * np.exp(r.normal(0, .626, e.size))), 0, len(f) - 1)
    blobs = scatter(n, e, np.minimum(r.lognormal(0, .7, e.size), 4), [blob(q) for q in f], r, pick=pick)
    film = tvf(noise(n, r, tilt=-1), lambda t, q: bell_curve(q, at(gap, t), .59) + .35 * bell_curve(q, 2.6 * at(gap, t), .59), 512) * wet * np.exp(.96 * wander(n, r, 55, .25))
    e = events(1010 * (.3 * press + lift ** 1.5), r, n)
    threads = scatter(n, e, np.minimum(r.lognormal(0, .8, e.size), 4), click_set(r, 450 * lean, 2600 * lean, 40, (.0012, .006), .8), r)
    gulp = splash(r, .34, .403 / lean, 1.0, .55, .40)
    return indoors(lp(mix((0, pat, .463), (0, board, .20), (0, unit(blobs), .245), (0, unit(film), .054), (0, unit(threads), .031), (0, gulp, .60), (up + .05, gulp, .32)), 3760, 1), .12)


@shot("barometer_tap", -18.0, fout=.08)
def barometer_tap(r):
    """A knuckle on the glass; the brass behind it answers for a moment, and the wall behind that."""
    pane = touch(r, [(646, .8, .039), (1048, 1, .042), (1675, .8, .034), (2527, .5, .026), (3650, .25, .016)], .37, .14)
    brass = strike(secs(.55), [(pitch("D5"), 1, .32), (pitch("B5"), .55, .26), (pitch("F#6"), .28, .18), (2330, .10, .10)], .8, r, 1.8)
    wall = mix((0, thud(r, 148, .060, .1), 1), (0, knock(r, 205, 2.2, .06, .18, 6, .005), .7))
    knuckle = air(r, .03, [(0, 0), (.0015, 1), (.008, .25), (.029, 0)], 300, 2600, -3)
    return indoors(mix((0, pane, .70), (0, peak1(brass), .075), (0, wall, .38), (0, knuckle, .20)), .12)


@shot("blanket", -18.5, fin=.02, fout=.15, floor=-46)
def blanket(r):
    """Wool lifts, somebody slides in, and it settles with a small sigh of air."""
    lift = cloth(r, .50, [(0, 0), (.10, .7), (.22, 1), (.36, .4), (.49, 0)], 230, 2100, 16, 1.5)
    slide = cloth(r, .62, [(0, 0), (.12, .8), (.26, .45), (.40, .9), (.61, 0)], 260, 2500, 22, 1.4)
    wave = sweep(r, 1.15, [(0, 210), (.25, 680), (.55, 435), (.85, 610), (1.14, 190)], [(0, 0), (.22, 1), (.45, .35), (.80, .85), (.95, .30), (1.14, 0)], .85, -2.5, 1024)
    settle = mix((0, thud(r, 88, .10, .2), .8), (0, air(r, .20, [(0, 0), (.018, 1), (.07, .35), (.195, 0)], 110, 760, -3), .6))
    n = secs(1.05)
    rub = crumble(r, n, 315 * env([(0, 0), (.15, .8), (.3, .3), (.5, 1), (.75, .5), (1.04, 0)], n), 500, 3000, (.0010, .005), .4, 1.8, .9, 40)
    return indoors(lp(mix((0, lift, .066), (.34, slide, .073), (0, wave, .069), (.80, settle, .144), (.02, peak1(rub), .128)), 3600, 1), .10)


@many("canvas_flip", 2, -18.0)
def canvas_flip(r, i):
    """A stretched canvas tips over: a breath of air, then the frame lands on its neighbour and the cloth booms like a small drum."""
    f = (104, 122)[i]
    fall = sweep(r, .17, [(0, 230), (.12, 520), (.169, 340)], [(0, 0), (.115, 1), (.150, .4), (.169, 0)], .8, -2, 512)
    skin = mix((0, thud(r, f, .15, .06, .03), 1), (0, thud(r, f * 1.61, .09, .05), .5), (0, thud(r, f * 2.18, .06, .04), .28))
    frame = lambda q: touch(r, [(236 * q, 1, .045), (398 * q, .9, .036), (640 * q, .6, .026), (1060 * q, .32, .016), (1720 * q, .12, .010)], 1.5, .16, .03)
    weave = air(r, .12, [(0, 0), (.004, 1), (.03, .3), (.118, 0)], 300, 2400, -3)
    q = (1.0, .92)[i]
    again = .125 + (.046, .058)[i]                                                    # the other corner comes down a moment later
    return indoors(lp(mix((0, fall, .11), (.125, skin, .66), (.125, frame(q), .42), (.125, weave, .20), (again, frame(q * 1.04), .16), (again, skin, .14)), 4600, 1), .13)
