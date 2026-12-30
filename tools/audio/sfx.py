"""Hands, feet, wood, water, cloth, bells and magic: the one-shot sounds of the world (mono).

Each sound is a small physical story: something touches (a contact), something rings or gives way
(modes, grains), and air or water moves around it (shaped noise).
"""
import numpy as np
from scipy.ndimage import gaussian_filter1d
from scipy.signal import oaconvolve

import instruments as I
from swaudio import (SR, TAU, at, bank, bell_curve, bp, bubble, bubble_set, click_set, crumble, db, decay, env, even, events, fade, flutter,
                     highpass_curve, highshelf, hit, hp, hz, lerp, limit, lowpass_curve, lp, mono, noise, note, peak, peak1, phase_of, reverb, ring, rms,
                     rng_for, room, run_sos, tame, save_loop, save_shot, scatter, secs, shape, smoothstep, stick_slip, strike, tt, tvf,
                     unit, wander, warm)

MAKE = {}


def shot(name, level=-15.0, **kw):
    def deco(fn):
        MAKE[name] = lambda: save_shot("Sfx", name, fn(rng_for("sfx", name)), level, **kw)
        return fn
    return deco


def takes(name, count, level=-15.0, **kw):
    """Several takes, the first of which keeps the plain name and its old dice; the function gets the take number."""
    def deco(fn):
        for i in range(count):
            n = name if i == 0 else f"{name}_{i + 1}"
            MAKE[n] = lambda i=i, n=n: save_shot("Sfx", n, fn(rng_for("sfx", n), i), level, **kw)
        return fn
    return deco


def many(stem, count, level=-15.0, **kw):
    """Several takes of the same sound; the function gets its take number 0, 1, 2..."""
    def deco(fn):
        for i in range(count):
            name = f"{stem}_{i + 1}"
            MAKE[name] = lambda i=i, name=name: save_shot("Sfx", name, fn(rng_for("sfx", name), i), level, **kw)
        return fn
    return deco


# ---------------------------------------------------------------- building blocks

def mix(*parts, tail=0.02):
    """parts: (start_s, signal, gain)."""
    n = max(secs(t) + len(s) for t, s, _ in parts) + secs(tail)
    y = np.zeros(n)
    for t, s, g in parts:
        a = secs(t)
        y[a: a + len(s)] += g * s
    return y


def air(r, dur, pts, lo, hi, tilt=0.0):
    """Band of noise following an envelope of (time, level)."""
    n = secs(dur)
    return noise(n, r, tilt=tilt, lo=lo, hi=hi) * env(pts, n)


def sweep(r, dur, centre, amp, width=0.7, tilt=-1.0, win=1024, flutter=None):
    """Whoosh: a rounded band of noise whose pitch (time, Hz) and loudness (time, level) move."""
    n = secs(dur)
    c = env(centre, n, "exp")
    w = env(width, n) if isinstance(width, list) else np.full(n, float(width))
    y = tvf(noise(n, r, tilt=tilt), lambda t, f: bell_curve(f, at(c, t), at(w, t)), win)
    a = env(amp, n)
    if flutter:
        rate, depth = flutter
        rate = env(rate, n) if isinstance(rate, list) else np.full(n, float(rate))
        q = np.sin(TAU * np.cumsum(rate * (1 + 0.12 * wander(n, r, 5))) / SR)
        a = a * (1 - depth * (0.5 + 0.5 * q))
    return unit(y) * a


def thud(r, f, t60, bend=0.35, drop=0.018):
    """Dull weight: a low note that sags as it lands."""
    n = secs(t60 * 1.1)
    t = tt(n)
    ph = np.cumsum(f * (1 + bend * np.exp(-t / drop))) / SR
    return np.sin(TAU * ph) * decay(n, t60, 0.0022)


def grit(r, dur, rate, lo, hi, t60=(0.002, 0.010), tone=0.4, kinds=16, spread=0.8):
    """Crumbs: many tiny knocks. rate: (time, per second) points; loudness varies a lot."""
    n = secs(dur)
    k = click_set(r, lo, hi, kinds, t60, tone)
    e = events(env(rate, n), r, n)
    return scatter(n, e, r.lognormal(0, spread, e.size), k, r)


def cloth(r, dur, pts, lo=500, hi=5200, rough=38, depth=1.3):
    """Fabric rubbing on itself: folds catch and let go, and every slip drags a few threads along."""
    n = secs(dur)
    e = env(pts, n)
    slip = (0.10 + np.abs(wander(n, r, rough, 0.35)) ** depth) * np.exp(0.6 * wander(n, r, rough * 0.4, 0.35))
    rub = noise(n, r, tilt=-3.5, lo=lo * 0.6, hi=hi) * slip * e
    threads = crumble(r, n, 1500 * slip * e, lo, hi * 0.72, (0.0010, 0.0050), 0.12, 1.9, 0.7, rough)
    return 0.9 * e.max() * even(even(rub) + 0.55 * even(threads))


def creak(r, dur, rate, amp, modes, rough=0.12, soft=0.3, breath=0.0):
    """Dry friction: slip-stick pulses at `rate` (time, per second) shaking a wooden body."""
    n = secs(dur)
    q = env(rate, n, "exp") * (1 + 0.10 * wander(n, r, 9, 0.6))
    x = stick_slip(n, r, q, rough, soft) * env(amp, n) * (0.75 + 0.25 * np.clip(wander(n, r, 14, 0.4), -1, 1.5))
    y = bank(np.concatenate([x, np.zeros(secs(0.12))]), modes)
    if breath:
        y[:n] += breath * rms(y) * noise(n, r, tilt=-2, lo=700, hi=5000) * env(amp, n)
    return y


def wood(r, base, spread=1.0, t=0.10, n=8):
    """Modes of a plank or beam."""
    ratios = [1, 1.83, 2.71, 3.62, 4.95, 6.6, 8.9, 11.8, 15.1][:n]
    return [(base * q * r.uniform(1 - .05 * spread, 1 + .05 * spread), r.uniform(.6, 1.1) / (1 + .35 * i), t * (1 + i) ** -0.55)
            for i, q in enumerate(ratios)]


def knock(r, base, ms=1.0, t=0.10, n=0.30, modes=8, click=0.05):
    """A single wooden knock."""
    n = secs(n)
    y = peak1(bank(hit(ms, n), wood(r, base, 1.0, t, modes)))
    k = secs(0.012)
    y[:k] += click * bp(r.standard_normal(k), 1500, 7000, 1) * decay(k, 0.008, 0.0005)
    return y


def drops(r, dur, rate, lo=900, hi=4200, rise=(0.02, 0.18)):
    """Loose droplets falling back onto water."""
    n = secs(dur)
    e = events(env(rate, n), r, n)
    return scatter(n, e, r.lognormal(-0.4, 0.7, e.size), bubble_set(r, lo, hi, 14, rise, -0.6), r)


def splash(r, dur=0.6, size=1.0, body=1.0, spray=1.0, slap=1.0):
    """Something meets water: slap, the hollow gulp of the cavity closing, spray, late drops.
    size 0.3 is a pebble, 1 a foot, 3 a diving person."""
    n = secs(dur)
    s = size ** 0.5
    a = 0.03 * s
    contact = air(r, min(dur, 0.16 * s + 0.05), [(0, 0), (0.0025 * s, 1), (0.03 * s, .35), (0.12 * s, 0)], 220 / s, 6500, -3)
    gulp = np.zeros(n)
    for k in range(5):                                                              # hollows closing one after the other, none of them a clean note
        f = 270 / s * r.uniform(0.75, 1.5) * (1 + 0.32 * k)
        b = bubble(f, r, r.uniform(0.0, 0.05), min(dur * 0.7, 0.13 * s + 0.04))
        b *= np.exp(0.5 * wander(len(b), r, 70, 0.3)) * np.exp(-tt(len(b)) / (0.045 * s))
        p = secs(0.014 * s * (1 + 1.3 * k) + r.uniform(0, 0.02))
        m = min(len(b), n - p)
        gulp[p: p + m] += b[:m] * (1, .7, .75, .5, .45)[k]
    t = tt(n)
    rate = 1500 * spray * np.exp(-t / (0.09 * s + 0.03)) * smoothstep(t / a) + 70 * np.exp(-t / (0.35 * dur))
    e = events(rate, r, n)
    fizz = scatter(n, e, r.lognormal(-0.5, 0.75, e.size) * np.exp(-t[e] / (0.5 * dur)), bubble_set(r, 650 / s, 5200, 36, (0, .22), -0.75), r)
    veil = noise(n, r, tilt=-2.5, lo=900 / s, hi=8500) * smoothstep(t / a) * np.exp(-t / (0.10 * s + 0.03)) * (1 + 0.35 * wander(n, r, 40, .4))
    late = drops(r, dur, [(0, 0), (dur * .3, 0), (dur * .45, 34 * spray), (dur * .8, 14 * spray), (dur, 0)])
    y = np.zeros(n)
    y[: len(contact)] += 0.36 * slap * contact[:n]
    lump = np.exp(0.45 * wander(n, r, 21, 0.3))                                     # water falls back in lumps, never as an even spray
    heave = noise(n, r, tilt=-3.5, lo=110 / s, hi=1100 / s) * smoothstep(t / a) * np.exp(-t / (0.075 * s + 0.03)) * np.exp(0.6 * wander(n, r, 38, 0.3))
    return fade(y + body * (0.62 * gulp + 0.26 * heave) + (0.38 * fizz + 0.13 * spray * veil) * lump + 0.10 * late, 0.0005, dur * 0.25)


def open_air(x, wet=0.10, bright=6500):
    """Short outdoor scatter so sounds do not feel glued to the ear."""
    ir = room("yard", rt=(0.45, 0.4, 0.25), pre=0.008, build=0.012, lo=220, hi=bright, early=8, early_span=0.05)[:, 0]
    w = oaconvolve(x, ir)
    y = np.concatenate([x, np.zeros(len(w) - len(x))])
    return y + wet * w * rms(x) / max(rms(w[: len(x)]), 1e-9)


def magic_air(x, wet=0.35):
    """The longer, softer space used by wonder sounds."""
    ir = room("wonder", rt=(2.2, 2.4, 1.6), pre=0.02, build=0.06, lo=200, hi=9000, early=8)[:, 0]
    w = oaconvolve(x, ir)
    y = np.concatenate([x, np.zeros(len(w) - len(x))])
    return y + wet * w


# ---------------------------------------------------------------- feet

# Five ways to put a foot down: weight of the heel, weight of the ball, how much the sole drags, lean toward high or low.
# Every ground uses all five, so no two takes are the same step with other dice.
WAYS = [(1.0, .62, .35, 0.0), (.78, .85, .15, .16), (1.08, .40, .75, -.14), (.90, .72, .05, -.06), (.70, .55, 1.0, .10)]


def gait(r, i, slow=0.0):
    """When the ball follows the heel, and how this step is carried."""
    heel, ball, drag, lean = WAYS[i]
    k = lambda: r.uniform(.92, 1.08)
    return r.uniform(.092, .138) + slow, heel * k(), ball * k(), drag * k(), 2 ** (lean + r.uniform(-.05, .05))


def weight(t, heel, ball, dur, soft=0.0):
    """Load on the ground: down with the heel, over the arch, off with the ball."""
    return [(0, 0), (.010 + soft, heel), (.045 + soft, heel * .42), (t - .014, .16), (t + .016 + soft, ball), (t + .07 + soft, ball * .34), (t + .16 + soft, .05), (dur, 0)]


def load(points, gain, power=1.0):
    return [(t, gain * v ** power) for t, v in points]


def layers(*parts, tail=0.02):
    """parts: (start_s, signal, dB). Every layer is evened out first, so the numbers are what you hear."""
    return mix(*[(t, even(s), float(db(g))) for t, s, g in parts], tail=tail)


def afar(y, fc=4600.0):
    """A foot is a body's length away from the ear and the ground swallows the top."""
    return lp(y, fc, 1)


def close_walls(x, r, wet=-13.0, size=1.0):
    """The first few echoes of a hard place: this is what tells stone from a recording booth."""
    y = np.concatenate([x, np.zeros(secs(.10 * size))])
    for k in range(6):
        d = secs(size * (.0052 + .0098 * k * r.uniform(.85, 1.2)))
        echo = lp(x, 5200 * .84 ** k, 1) * float(db(wet - 2.2 * k)) * r.choice([-1, 1])
        y[d: d + len(x)] += echo[: len(y) - d]
    return y


@many("foot_grass", 5, -18.0)
def foot_grass(r, i):
    """Thirty blades bending, each with its own rasp, over soft soil."""
    t, heel, ball, drag, lean = gait(r, i)
    d = .44
    n, w = secs(d), weight(t, heel, ball, d, .004)
    blades = flutter(r, n, env(load(w, 330 + 200 * drag, .8), n), 1050 * lean, 4300 * lean, (4, 11), (.0011, .0042), (.0012, .005), .38, 2.0)
    stalks = flutter(r, n, env(load(w, 90, .7), n), 620 * lean, 1900 * lean, (2, 6), (.002, .006), (.002, .007), .45, 1.8)
    sweep_ = sweep(r, d, [(0, 900 * lean), (t, 1700 * lean), (d, 1100 * lean)], load(w, 1, 1.3), .95, -2, 512) * np.exp(.55 * wander(n, r, 34, .3))
    soil = mix((0, thud(r, 84 / lean ** .5, .085), heel), (t, thud(r, 101 / lean ** .5, .060), ball * .62))
    pat = noise(n, r, tilt=-3, lo=130, hi=640) * env(load(w, 1, 2.0), n)
    return afar(layers((0, tame(blades, 4), 0), (0, tame(stalks, 4), -3), (0, sweep_, -8 + 4 * drag), (0, soil, 2.5), (0, pat, -2)))


@many("foot_dirt", 5, -18.0)
def foot_dirt(r, i):
    """A trodden path: a dull pat, crumbs under the sole, a pebble or two that rolls away."""
    t, heel, ball, drag, lean = gait(r, i)
    d = .36
    n, w = secs(d), weight(t, heel, ball, d)
    crumbs = crumble(r, n, env(load(w, 760 + 500 * drag, .9), n), 640 * lean, 3300 * lean, (.0016, .008), .45, 1.5, 1.0, 34)
    fine = crumble(r, n, env(load(w, 1500 * (.4 + drag), 1.2), n), 2200, 6800, (.0007, .0022), .15, 2.2, .7)
    pat = noise(n, r, tilt=-3, lo=150 * lean, hi=900 * lean) * env(load(w, 1, 2.2), n)
    body = mix((0, thud(r, 92 / lean ** .6, .080), heel), (t, thud(r, 112 / lean ** .6, .055), ball * .55))
    stones = np.zeros(n)
    at_ = t + r.uniform(.03, .06)
    for k in range(r.integers(1, 5)):
        c = peak1(bank(hit(.35, secs(.03)), [(r.uniform(1500, 3100), 1, .011), (r.uniform(3300, 5200), .5, .006)]))
        s = secs(at_)
        if s + len(c) < n:
            stones[s: s + len(c)] += c * r.uniform(.3, 1) * .8 ** k
        at_ += r.uniform(.018, .055)
    return afar(layers((0, body, 3), (0, pat, 0), (0, tame(crumbs, 4), -5), (0, fine, -17)) + .16 * np.pad(stones, (0, secs(.02))))


@many("foot_sand", 5, -18.0)
def foot_sand(r, i):
    """No knock at all: it gives way, squeezes, and trickles back into the print."""
    t, heel, ball, drag, lean = gait(r, i, .022)
    d = .56
    n, w = secs(d), weight(t, heel, ball, d, .016)
    grains = crumble(r, n, env(load(w, 5200, 1.1), n), 1500 * lean, 6200 * lean, (.0006, .0024), .10, 2.3, .55, 40)
    squeeze = sweep(r, d, [(0, 520 * lean), (.05, 980 * lean), (t + .05, 1350 * lean), (d, 700)], load(w, 1, 1.5), .95, -2, 512) * np.exp(.42 * wander(n, r, 30, .3))
    sink = noise(n, r, tilt=-4, lo=70, hi=400) * env(load(w, 1, 1.8), n)
    back = env([(0, 0), (t + .05, 0), (t + .11, 1), (t + .24, .30), (d, 0)], n)
    trickle = crumble(r, n, 520 * back * (.5 + drag), 2100, 7400, (.0005, .0018), .12, 2.0, 1.1, 14)
    return afar(layers((0, grains, -5), (0, squeeze, 0), (0, sink, -2), (0, trickle, -17), (0, thud(r, 66, .10, .2), -4)), 4000)


@many("foot_stone", 5, -18.0)
def foot_stone(r, i):
    """A leather sole on a flagstone: a tock, a slap, some grit, and the wall answering."""
    t, heel, ball, drag, lean = gait(r, i)
    d = .30
    n = secs(d)
    plate = [(f * lean * r.uniform(.95, 1.05), a * r.uniform(.6, 1.15), q * r.uniform(.8, 1.25)) for f, a, q in
             ((268, .85, .034), (455, 1, .030), (735, .9, .023), (1190, .72, .017), (1840, .42, .012), (2700, .22, .008), (3900, .10, .005))]
    tock = bank(hit(r.uniform(.55, .95), secs(.11)), plate)
    slap = bank(hit(r.uniform(1.1, 1.7), secs(.11)), [(f * r.uniform(1.04, 1.22), a, q * .85) for f, a, q in plate])
    leather = noise(secs(.05), r, tilt=-3, lo=380, hi=2600) * env([(0, 0), (.0012, 1), (.011, .28), (.049, 0)], secs(.05))
    w = [(0, 0), (.004, .5 * heel), (.03, .12), (t - .02, .15 + .7 * drag), (t + .012, .55 * ball + .3 * drag), (t + .07, .12 + .3 * drag), (t + .15, 0), (d, 0)]
    grit_ = crumble(r, n, env(load(w, 1100, 1.0), n), 1300, 5200, (.0007, .0032), .28, 1.5, 1.2, 40)
    y = mix((0, peak1(tock), .62 * heel), (0, leather / np.abs(leather).max(), .20 * heel), (t, peak1(slap), .42 * ball), (t, leather / np.abs(leather).max(), .20 * ball),
            (0, thud(r, 104 * lean, .055, .25), .52 * heel), (t, thud(r, 128 * lean, .042), .26 * ball), (0, even(grit_), .014 + .006 * drag))
    return close_walls(afar(y, 5200), r)


@many("foot_wood", 5, -18.0)
def foot_wood(r, i):
    """Boards over nothing: the plank knocks, the hollow underneath hums, sometimes a nail complains."""
    t, heel, ball, drag, lean = gait(r, i)
    base = 112 * lean ** .8 * r.uniform(.95, 1.05)
    plank = wood(r, base, 1.6, .15, 8)
    knock_ = peak1(bank(hit(1.2, secs(.30)), plank))
    ball_ = peak1(bank(hit(1.7, secs(.26)), [(q * r.uniform(1.0, 1.10), a * r.uniform(.6, 1.2), d * .85) for q, a, d in plank]))
    box = peak1(bank(hit(1.0, secs(.18)), [(q * lean * r.uniform(.93, 1.07), a * r.uniform(.6, 1.1), d) for q, a, d in ((318, 1, .055), (505, .85, .040), (800, .55, .028), (1290, .32, .018), (2100, .16, .010))]))
    sole = noise(secs(.045), r, tilt=-3, lo=450, hi=3000) * env([(0, 0), (.0012, 1), (.010, .3), (.044, 0)], secs(.045))
    sole = peak1(sole)
    n = secs(.30)
    w = [(0, 0), (.004, .4), (.03, .1), (t - .02, .1 + .6 * drag), (t + .01, .5), (t + .08, .1 + .2 * drag), (t + .14, 0), (.30, 0)]
    dust = crumble(r, n, env(load(w, 620), n), 1100, 4400, (.0009, .004), .3, 1.5, 1.2, 36)
    parts = [(0, knock_, .50 * heel), (t, ball_, .36 * ball), (0, box, .42 * heel), (t, box, .30 * ball), (0, sole, .15 * heel), (t, sole, .12 * ball), (0, even(dust), .007 + .010 * drag),
             (0, thud(r, base * .72, .10, .15), .20 * heel)]
    if i in (1, 4):
        parts.append((t * .5, peak1(creak(r, .24, [(0, 44), (.12, 82), (.24, 58)], [(0, 0), (.06, 1), (.17, .6), (.24, 0)], wood(r, 390, 1, .04, 6))), .11))
    return open_air(afar(mix(*parts), 5600), .12)


@many("foot_snow", 5, -18.0)
def foot_snow(r, i):
    """Crust breaking in clumps, then the packed snow groaning as it gets denser."""
    t, heel, ball, drag, lean = gait(r, i, .030)
    d = .52
    n = secs(d)
    w = [(0, 0), (.014, .45 * heel), (.050, heel), (.092, .40 * heel), (t - .008, .22), (t + .040, .92 * ball), (t + .095, .42 * ball), (t + .19, .09), (d, 0)]
    crust = crumble(r, n, env(load(w, 1500, 1.4), n), 620 * lean, 3000 * lean, (.0018, .009), .45, 1.6, .85, 24, 40)
    powder = crumble(r, n, env(load(w, 4200, 1.3), n), 2300, 7400, (.0005, .0018), .10, 2.4, .7, 30)
    rate = [(0, 70 * lean), (.05, 128 * lean), (t, 96 * lean), (t + .06, 170 * lean), (t + .16, 205 * lean), (d, 205 * lean)]
    groan = creak(r, d, rate, load(w, 1, 1.7), [(560 * lean, 1, .010), (940 * lean, .95, .008), (1480 * lean, .62, .006), (2300 * lean, .30, .004)], .42, .40)[:n]
    pack = noise(n, r, tilt=-4, lo=75, hi=430) * env(load(w, 1, 2.0), n) * np.exp(.35 * wander(n, r, 22, .3))
    return afar(layers((0, tame(crust, 4), 0), (0, tame(powder, 4), -12), (0, groan, -4 - 4 * r.random()), (0, pack, -1), (.006, thud(r, 74, .10, .15), -2)))


@many("foot_water", 5, -18.0)
def foot_water(r, i):
    """In, a gulp, out again, and drops off the boot."""
    t, heel, ball, drag, lean = gait(r, i, .03)
    down = splash(r, .50, r.uniform(.8, 1.3) / lean, .95, .80, .75)
    lift = splash(r, .40, r.uniform(.35, .6), .55, .7 + .4 * drag, .30)
    wade = sweep(r, .5, [(0, 330 * lean), (.08, 620 * lean), (t + .08, 480), (.49, 360)], [(0, 0), (.03, 1), (.10, .4), (t + .06, .75), (.30, .2), (.49, 0)], .8, -2, 512) * np.exp(.4 * wander(secs(.5), r, 24, .3))
    y = mix((0, down, heel), (t + .05, lift, .62 * ball), (0, wade, .10), (0, thud(r, 88, .09, .2), .42 * heel), (t + .10, drops(r, .36, [(0, 0), (.05, 30), (.2, 16), (.36, 0)]), .10))
    return highshelf(y, 2600, -3.0)


@shot("land_soft", -15.0)
def land_soft(r):
    pat = air(r, .16, [(0, 0), (.004, 1), (.04, .4), (.15, 0)], 90, 700, -3)
    grass = grit(r, .34, [(0, 300), (.02, 1900), (.08, 500), (.33, 0)], 1900, 7600, (.0015, .006), .25)
    fold = cloth(r, .30, [(0, 0), (.03, 1), (.10, .4), (.29, 0)])
    return mix((0, thud(r, 72, .13), .85), (.028, thud(r, 84, .10), .5), (0, pat, .30), (.028, pat, .18), (0, grass / 9, .55), (.015, fold, .055))


@shot("land_hard", -13.0)
def land_hard(r):
    pat = air(r, .24, [(0, 0), (.003, 1), (.05, .42), (.23, 0)], 70, 1100, -3)
    earth = grit(r, .62, [(0, 500), (.015, 2300), (.09, 700), (.25, 160), (.6, 0)], 700, 6000, (.002, .010), .4, 20, .95)
    fold = cloth(r, .5, [(0, 0), (.03, 1), (.14, .45), (.3, .2), (.49, 0)], 350, 4600)
    knee = mix((.075, thud(r, 88, .10), .42), (.075, pat, .12))
    return mix((0, thud(r, 54, .24, .5, .03), 1.0), (.022, thud(r, 70, .16), .55), (0, pat, .42), (0, knee, 1), (0, earth / 9, .55), (.02, fold, .10))


@takes("jump_cloth", 3, -17.0)
def jump_cloth(r, i):
    dip, back, top = [(.10, .17, 620), (.13, .21, 520), (.08, .15, 760)][i]
    a = cloth(r, .36, [(0, 0), (.035, 1), (dip, .35), (back, .65), (.35, 0)], 420, 4300, 44)
    push = sweep(r, .36, [(0, 260), (.12, top), (.35, 400)], [(0, 0), (.06, 1), (.18, .5), (.35, 0)], .8, -1, 1024)
    scuff = grit(r, .12, [(0, 500), (.02, 900), (.11, 0)], 1500, 6000, (.0015, .005), .3)
    return afar(mix((0, a, .17), (0, push, .13), (0, scuff / 9, (.20, .12, .26)[i]), (0, thud(r, (105, 96, 114)[i], .05), .26)))


# ---------------------------------------------------------------- glider

@shot("glide_open", -14.0)
def glide_open(r):
    pull = cloth(r, .20, [(0, 0), (.10, .5), (.16, 1), (.19, 0)], 700, 6500, 60)
    fill = sweep(r, 1.15, [(0, 300), (.13, 900), (.22, 520), (.6, 380), (1.14, 300)],
                 [(0, 0), (.10, .4), (.15, 1), (.28, .5), (.6, .25), (1.14, 0)], [(0, .6), (.15, 1.2), (.5, .8), (1.14, .7)], -2, 1024, ([(0, 26), (.3, 21), (1.1, 11)], .55))
    snap = air(r, .16, [(0, 0), (.003, 1), (.022, .35), (.15, 0)], 260, 3800, -3)
    boom = thud(r, 84, .24, .55, .035)
    flap = cloth(r, .9, [(0, .9), (.12, .5), (.4, .25), (.88, 0)], 350, 3200, 22, 1.6)
    strap = creak(r, .32, [(0, 75), (.15, 120), (.32, 90)], [(0, 0), (.06, 1), (.3, 0)], wood(r, 520, 1, .03, 6), .2)
    tok = knock(r, 330, 1.0, .05, .14)
    return open_air(mix((0, pull, .11), (0, fill, .26), (.13, snap, .40), (.132, boom, .80), (.14, flap, .115), (.20, peak1(strap), .09), (.125, tok, .20)), .10)


@shot("glide_close", -16.0)
def glide_close(r):
    flap = cloth(r, .55, [(0, 0), (.03, .8), (.10, .5), (.18, 1), (.32, .4), (.54, 0)], 300, 3600, 26, 1.6)
    sigh = sweep(r, .6, [(0, 900), (.2, 620), (.59, 260)], [(0, 0), (.04, .7), (.18, 1), (.35, .3), (.59, 0)], .9, -1, 1024, ([(0, 13), (.5, 24)], .5))
    return open_air(mix((0, flap, .21), (0, sigh, .20), (.19, thud(r, 96, .12), .42), (.30, knock(r, 300, 1.2, .05, .14), .15)), .08)


# ---------------------------------------------------------------- water

@many("swim_stroke", 4, -17.0)
def swim_stroke(r, i):
    d = r.uniform(.85, 1.05)
    pull = sweep(r, d, [(0, 420), (d * .35, 800 * r.uniform(.9, 1.15)), (d * .7, 520), (d, 340)],
                 [(0, 0), (d * .12, .35), (d * .38, 1), (d * .7, .4), (d, 0)], .85, -2)
    n = secs(d)
    e = events(env([(0, 40), (d * .15, 160), (d * .4, 420), (d * .7, 150), (d, 0)], n), r, n)
    boil = scatter(n, e, r.lognormal(-.3, .6, e.size), bubble_set(r, 260, 2400, 30, (0.02, .28), -.9), r)
    boil = fade(boil, .02, d * .45)
    enter = splash(r, .5, r.uniform(.5, .8), .35, .9, .5)
    drip = drops(r, .5, [(0, 0), (.1, 26), (.3, 16), (.5, 0)])
    return mix((0, enter, .5), (.03, pull, .25), (.03, boil, .24), (d - .28, drip, .12))


@many("splash_small", 3, -15.0)
def splash_small(r, i):
    return open_air(splash(r, .80, (.55, .90, 1.35)[i], 1.0, .85), .10)


@shot("splash_big", -13.0)
def splash_big(r):
    main = splash(r, 1.7, 3.6, 1.15, 2.2, 1.1)
    fall = sweep(r, 1.5, [(0, 1500), (.25, 2600), (1.49, 1500)], [(0, 0), (.16, .8), (.35, 1), (.8, .35), (1.49, 0)], 1.1, -1.5)
    rain = drops(r, 1.7, [(0, 0), (.25, 110), (.6, 150), (1.1, 50), (1.7, 0)], 600, 4200)
    boil = sweep(r, 1.2, [(0, 180), (.2, 260), (1.19, 150)], [(0, 0), (.04, 1), (.3, .5), (1.19, 0)], .8, -3)
    return open_air(mix((0, main, 1), (.05, fall, .13), (.05, rain, .17), (0, boil, .33), (0, thud(r, 58, .2, .5, .04), .55)), .14)


@many("skip_plip", 4, -15.0)
def skip_plip(r, i):
    f = 560 * 1.17 ** i
    slap = air(r, .035, [(0, 0), (.0008, 1), (.007, .3), (.033, 0)], 1100, 8500, -2)
    stone = strike(secs(.05), [(2350 * 1.06 ** i, 1, .02), (3900, .5, .012)], .25)
    plip = bubble(f, r, .20, .11)
    ring2 = bubble(f * 1.72, r, .12, .07)
    fizz = splash(r, .30, .16, .25, .8, .4)
    return open_air(mix((0, slap, .38), (0, peak1(stone), .16), (.004, plip, .72), (.012, ring2, .30), (.004, fizz, .55)), .12)


@shot("stone_throw", -17.0)
def stone_throw(r):
    arm = sweep(r, .36, [(0, 380), (.13, 1250), (.35, 560)], [(0, 0), (.08, .5), (.14, 1), (.22, .35), (.35, 0)], .62, 0, 512)
    return mix((0, arm, .3), (.02, cloth(r, .26, [(0, 0), (.06, 1), (.25, 0)], 700, 5000, 50), .055))


@many("oar", 3, -16.0)
def oar(r, i):
    pin = knock(r, (205, 188, 226)[i], 1.8, .10, .26, 7, .03)
    groan = peak1(creak(r, .42, [(0, 46), (.2, 78), (.42, 52)], [(0, 0), (.08, .8), (.3, 1), (.42, 0)], wood(r, 260, 1, .06, 7), .16))
    dip = splash(r, .5, .8, .55, .7, .5)
    pull = sweep(r, .85, [(0, 420), (.35, 760), (.84, 430)], [(0, 0), (.3, 1), (.6, .5), (.84, 0)], .8, -2)
    n = secs(.8)
    e = events(env([(0, 60), (.3, 330), (.7, 60), (.8, 0)], n), r, n)
    swirl = fade(scatter(n, e, r.lognormal(-.3, .6, e.size), bubble_set(r, 280, 1900, 24, (.02, .25), -.9), r), .02, .40)
    drip = drops(r, .55, [(0, 0), (.08, 34), (.3, 18), (.55, 0)])
    return mix((0, dip, .55), (.07, pin, .34), (.12, groan, .17), (.10, pull, .20), (.10, swirl, .20), (.72, drip, .13))


# ---------------------------------------------------------------- the standing stones

STONE_NOTES = ["D4", "E4", "F#4", "A4", "B4"]


@many("stone_tone", 5, -14.0, fout=.5, floor=-70)
def stone_tone(r, i):
    """A rock that sings: hand lands on stone, then the tone opens from inside it."""
    f = float(hz(note(STONE_NOTES[i])))
    d = 4.0
    n = secs(d)
    t = tt(n)

    def bloom(rise, peak_at, t60):
        return smoothstep(t / rise) * np.where(t < peak_at, 1, np.exp(-6.908 * (t - peak_at) / t60))

    y = np.zeros(n)
    for ratio, a, rise, top, t60, beat in [
            (0.5, .36, .30, .55, 4.6, .24), (1.0, 1.0, .55, .85, 5.2, .42), (1.5, .07, .8, 1.1, 3.6, .5), (2.0, .34, .75, 1.0, 4.0, .66),
            (3.0, .12, .95, 1.2, 3.2, .9), (4.02, .050, 1.0, 1.25, 2.6, 1.1), (5.43, .022, 1.0, 1.25, 2.0, 1.4)]:
        w = r.uniform(.60, .72)
        q = f * ratio
        slow = 1 + .05 * wander(n, r, 2.5)
        p, u = r.uniform(0, TAU), t - .95
        tone = w * np.sin(TAU * (q - beat * .32) * u + p) + (1 - w) * np.sin(TAU * (q + beat * .68) * u + p)
        y += a * tone * bloom(rise, top, t60) * slow
    # the stone is rough: a rubbed, breathy edge that lives inside the note
    rub = noise(n, r, tilt=-1)
    rub = ring(rub, f, .30) + .55 * ring(rub, 2 * f, .22) + .30 * ring(rub, 3 * f, .16)
    y += .16 * unit(rub) * bloom(.40, .7, 3.0) * (1 + .35 * wander(n, r, 9, .5))
    grain = grit(r, 1.6, [(0, 60), (.3, 260), (.8, 160), (1.5, 0)], 900, 3400, (.003, .012), .5)
    m = secs(.30)
    touch = bank(hit(2.6, m), [(118, 1, .12), (203, .8, .09), (347, .6, .06), (590, .4, .04), (960, .25, .03)])
    y[:m] += .52 * peak1(touch)
    y[: len(grain)] += .012 * grain
    y[: secs(.9)] += .05 * noise(secs(.9), r, tilt=-5, lo=45, hi=190) * env([(0, 0), (.12, 1), (.89, 0)], secs(.9))
    ir = room("cairn", rt=(1.9, 1.6, .7), pre=.012, build=.03, lo=90, hi=5000, early=8)[:, 0]
    w = oaconvolve(y, ir)[:n]
    y = warm(y / np.abs(y).max(), .9) + .17 * w / np.abs(y).max()
    return y * env([(0, 1), (2.6, 1), (d, 0)], n)


# ---------------------------------------------------------------- bells and tuned things

@shot("great_bell", -13.5, fout=.9, floor=-57)
def great_bell(r):
    """Taller than a person. The hum under the note lasts longest."""
    b = mono(I.bronze_bell(50, .78, r, 14.0, clapper=.5, sustain=2.6)) * 2
    ir = room("hillside", rt=(3.4, 2.6, 1.0), pre=.05, build=.08, lo=90, hi=4200, early=10, early_span=.25)[:, 0]
    w = oaconvolve(b, ir)[: len(b)]
    y = peak1(b) + .34 * w / np.abs(b).max()
    y = peak(y, 146.8, 1.2, 1.5)
    return highshelf(highshelf(y, 480, 7.0), 4500, -4.0) * env([(0, 1), (8.0, 1), (13.6, 0)], len(y))


@many("bell_small", 3, -15.0, fout=.5)
def bell_small(r, i):
    """Little brass bells, like the one on a door or a goat."""
    m = (74, 78, 81)[i]
    b = mono(I.bronze_bell(m, .5, r, 2.6, clapper=1.3)) * 2
    return open_air(highshelf(hp(b, float(hz(m)) * .95, 2), 5000, -4.0), .12)        # thin metal: hardly any hum


@shot("buoy_bell", -15.0, fout=1.2)
def buoy_bell(r):
    """Rolls with the swell: one full stroke, then a lazy half stroke back."""
    a = mono(I.bronze_bell(57, .62, r, 5.0, clapper=1.4)) * 2
    b = mono(I.bronze_bell(57, .34, r, 4.2, clapper=1.2)) * 2
    clank = peak1(strike(secs(.25), [(712, 1, .14), (1184, .7, .09), (2230, .5, .06), (3490, .3, .04)], .35, r, 1.5))
    y = mix((0, a, 1), (.0, clank, .07), (.74, b, .8), (.74, clank, .035))
    ir = room("open water", rt=(1.6, 1.2, .5), pre=.04, build=.05, lo=160, hi=3800, early=5, early_span=.2)[:, 0]
    return y + .16 * oaconvolve(y, ir)[: len(y)]


@many("chime", 6, -16.0, fout=.8)
def chime(r, i):
    m = [note(q) for q in ("D5", "E5", "F#5", "A5", "B5", "D6")][i]
    y = I.tube(m, .7, r, 4.4)
    touch = I.tube([note(q) for q in ("A5", "B5", "D6", "E6", "F#6", "A6")][i], .25, r, 2.4)     # its neighbour, barely
    return open_air(highshelf(mix((0, y, 1), (.13 + .03 * r.random(), touch, .16)), 4500, -2), .14)


SCALE = ["D4", "E4", "F#4", "A4", "B4", "D5", "E5", "F#5"]


@many("marimba", 8, -14.0, fout=.12)
def marimba(r, i):
    """Rosewood bar over a tuned tube, yarn mallet."""
    f = float(hz(note(SCALE[i])))
    d = 1.5 * (f / 294) ** -.4
    n = secs(d)
    t = 1.15 * (f / 294) ** -.75
    x = hit(.30, n)
    bar = ring(x, f, t * .62) + .30 * ring(x, f * 3.93, .20 * (f / 294) ** -.5) + .16 * ring(x, f * 9.6, .07) + .07 * ring(x, f * 6.1, .07)
    tube = ring(x, f * 1.0009, t) * (1 - np.exp(-tt(n) / .012))                    # the air column answers a moment later
    y = peak1(bar + .55 * tube)
    k = secs(.05)
    mallet = bank(hit(.8, k), [(260, 1, .02), (540, .8, .016), (930, .5, .012), (1700, .25, .008)])
    yarn = air(r, .03, [(0, 0), (.0015, 1), (.009, .25), (.028, 0)], 500, 3800, -2)
    y[:k] += .20 * peak1(mallet)
    y[: len(yarn)] += .035 * yarn
    return open_air(y, .08)


PAN = ["D3", "A3", "B3", "D4", "E4", "F#4", "A4", "B4"]


@many("handpan", 8, -14.0, fout=.6)
def handpan(r, i):
    """Steel shell played with the fingertips: note, octave and fifth hammered into one field."""
    f = float(hz(note(PAN[i])))
    n = secs(3.4)
    t60 = 3.4 * (f / 220) ** -.35
    tm = tt(n)
    y = np.zeros(n)
    for q, a, d in [(1, 1, 1), (2.0, .52, .72), (2.997, .26, .52), (4.01, .075, .32), (5.12, .04, .22), (6.3, .025, .15), (8.7, .012, .09)]:
        for side, g in ((-1, .68), (1, .32)):
            fr = f * q + side * r.uniform(.10, .30) * q ** .5
            glide = 1 + .0045 * np.exp(-tm / .035)
            y += a * g * np.sin(TAU * np.cumsum(fr * glide) / SR + r.uniform(0, .4)) * decay(n, t60 * d, .0016)
    for m in PAN:                                                        # the other notes wake up a little
        q = float(hz(note(m)))
        if abs(q - f) > 1:
            y += .010 * r.uniform(.5, 1.3) * np.sin(TAU * q * tm + r.uniform(0, TAU)) * decay(n, 2.6, .12)
    k = secs(.09)
    skin = air(r, .05, [(0, 0), (.001, 1), (.010, .3), (.048, 0)], 600, 4800, -2)
    y[: len(skin)] += .055 * skin
    y[:k] += .16 * peak1(bank(hit(2.2, k), [(88, 1, .09), (176, .5, .05), (410, .3, .03)]))
    ir = room("near", rt=(1.3, 1.1, .6), pre=.006, build=.012, lo=160, hi=8500, early=12, early_span=.04)[:, 0]
    return y + .12 * oaconvolve(y, ir)[:n]


# ---------------------------------------------------------------- machines, wood, rope

@shot("lever_creak", -15.0)
def lever_creak(r):
    a = creak(r, .62, [(0, 34), (.2, 58), (.45, 92), (.62, 120)], [(0, 0), (.05, .8), (.3, 1), (.55, .7), (.62, 0)], wood(r, 235, 1, .06, 8), .14, breath=.05)
    iron = peak1(strike(secs(.3), [(610, 1, .10), (1130, .7, .08), (1960, .45, .05), (3120, .25, .03)], .5, r, 2.0))
    clunk = mix((0, knock(r, 118, 2.4, .13, .34), 1), (0, thud(r, 76, .12), .7), (.004, iron, .16))
    return open_air(mix((0, peak1(a), .72), (.66, clunk, .62), (.02, knock(r, 260, 1.2, .05, .12), .14)), .10)


@many("capstan_creak", 3, -15.0)
def capstan_creak(r, i):
    d = (.95, 1.15, .85)[i]
    base = (150, 132, 168)[i]
    groan = creak(r, d, [(0, 20), (d * .3, 34 * r.uniform(.9, 1.2)), (d * .7, 27), (d, 40)], [(0, 0), (.08, .9), (d * .5, 1), (d * .9, .8), (d, 0)], wood(r, base, 1, .09, 9), .22, .45, .06)
    pawl = knock(r, 285, 1.0, .06, .16, 7, .06)
    parts = [(0, peak1(groan), .62)]
    for q in (d * .22, d * .60, d * .96):
        parts += [(q + r.uniform(-.02, .02), pawl, r.uniform(.30, .46)), (q, thud(r, 92, .07), .2)]
    return open_air(mix(*parts), .10)


@shot("gate_rise", -15.0, fout=.12, lowcut=42)
def gate_rise(r):
    """Counterweights drop, chains run, and a heavy gate climbs its slot until it locks."""
    d = 3.1
    n = secs(d)
    rumble = tvf(noise(n, r, tilt=-4), lambda t, f: bell_curve(f, 95, 1.1), 2048)
    rumble = unit(rumble) * env([(0, 0), (.25, .8), (1.6, 1), (2.7, .8), (d, 0)], n) * (1 + .3 * wander(n, r, 9, .5))
    scrape = creak(r, d - .15, [(0, 26), (1.0, 44), (2.2, 52), (d - .15, 34)], [(0, 0), (.2, 1), (1.5, .8), (2.6, 1), (d - .15, 0)], wood(r, 178, 1, .07, 9), .3, .5, .15)
    chain_modes = [(1480, 1, .05), (2270, .8, .04), (3350, .6, .03), (4700, .35, .02), (870, .5, .05)]
    links = np.zeros(n)
    ts = np.cumsum(r.normal(.118, .010, 30))
    for q in ts[ts < 2.75]:
        c = peak1(strike(secs(.10), [(f * r.uniform(.95, 1.06), a, t) for f, a, t in chain_modes], .4, r, 1.0))
        k = secs(.15 + q)
        m = min(len(c), n - k)
        links[k: k + m] += c[:m] * r.uniform(.5, 1)
    dust = grit(r, d, [(0, 60), (.5, 260), (2.5, 200), (d, 0)], 1100, 5200, (.002, .008), .4)
    lock = mix((0, thud(r, 52, .32, .4, .03), 1), (0, knock(r, 96, 3, .18, .5), .8), (.02, knock(r, 210, 1.2, .08, .2), .3))
    start = mix((0, knock(r, 128, 2, .1, .3), .6), (0, thud(r, 70, .12), .5))
    return open_air(mix((0, rumble, .075), (.05, peak1(scrape), .60), (0, links, .36), (0, dust / 8, .45), (0, start, .7), (2.92, lock, .95)), .14)


@takes("sail_whoosh", 4, -17.0, fin=.05, fout=.15)
def sail_whoosh(r, i):
    """One great canvas blade going by. The mill has four of them, and no two sound alike."""
    peak, high, bright, flaps, groans, late = [(.78, 330, 1500, .06, .045, .62), (.70, 290, 1250, .10, .0, .5), (.86, 365, 1750, .045, .07, .72), (.74, 310, 1350, .08, .03, .30)][i]
    body = sweep(r, 1.7, [(0, 150), (.7, high), (1.0, (270, 237, 299, 254)[i]), (1.69, 120)], [(0, 0), (.35, .25), (peak, 1), (1.05, .6), (1.69, 0)], .85, -2, 2048, (7.5, .25))
    edge = sweep(r, 1.7, [(0, 700), (.75, bright), (1.05, 1000), (1.69, 500)], [(0, 0), (.45, .15), ((.80, .72, .88, .76)[i], 1), (1.0, .4), (1.69, 0)], .7, -1, 1024, (15, .4))
    canvas = cloth(r, 1.1, [(0, 0), (.45, .8), (.6, 1), (1.09, 0)], 250, 2600, (16, 11, 21, 14)[i], 1.7)
    groan = creak(r, .5, [(0, 30), (.25, 44), (.5, 28)], [(0, 0), (.2, 1), (.5, 0)], wood(r, (190, 190, 215, 170)[i], 1, .06, 6), .2)
    return mix((0, body, .34), (0, edge, .075), (.28, canvas, flaps), (late, peak1(groan), groans))


@many("fur_shake", 2, -17.0, fin=.01, fout=.12)
def fur_shake(r, i):
    """A wet animal shakes itself from the ears to the tail: loose skin claps to and fro, quicker and quicker, and drops fly."""
    d, slow, fast = [(1.25, 3.9, 4.6), (1.28, 3.4, 4.1)][i]          # as long and as fast as the animals of the island do it
    n = secs(d)
    whole = env([(0, 0), (.10, .8), (d * .55, 1), (d * .85, .6), (d, 0)], n)
    speed = env([(0, slow), (d * .45, fast), (d, slow * 1.1)], n)
    turns = 2 * np.cumsum(speed) / SR                               # one clap at each end of the swing
    y = np.zeros(n + secs(.2))
    for k in range(1, int(turns[-1])):
        a = int(np.searchsorted(turns, k))
        side = k % 2
        hit_ = air(r, .075, [(0, 0), (.006, 1), (.022, .45), (.074, 0)], (260, 340)[side], (1500, 2100)[side], -3)
        slap = thud(r, r.uniform(150, 190), .035, .25)
        g = whole[a] * r.uniform(.8, 1.1)
        y[a: a + len(hit_)] += unit(hit_) * .16 * g
        y[a: a + len(slap)] += slap * .20 * g
    rub = cloth(r, d, [(0, 0), (.1, .7), (d * .6, 1), (d, 0)], 600, 3600, 26, 1.5)
    wet = drops(r, d + .1, [(0, 0), (.15, 40), (d * .6, 85), (d, 12), (d + .1, 0)], 1400, 5200)
    return open_air(mix((0, y, 1.0), (0, unit(rub), .035), (.05, unit(wet), .05)), .10)


@many("bees", 2, -19.0, fin=.12, fout=.7)
def bees(r, i):
    """A handful of bees that have something to discuss: each hums its own note, comes near and goes away again."""
    d = (3.2, 3.6)[i]
    n = secs(d)
    t = tt(n)
    y = np.zeros(n)
    for k in range(8):
        f0 = r.uniform(196, 262) * (1 + .022 * wander(n, r, 2.2) + .008 * wander(n, r, 18, .5))
        ph = phase_of(f0, r.uniform())
        s = np.zeros(n)
        for h in range(1, 13):
            s += np.sin(TAU * h * ph + r.uniform(0, TAU)) / h ** (1.0 if h % 2 else 1.25)
        near = np.clip(.5 + .42 * wander(n, r, .9), .06, 1.4) ** 1.6
        y += lp(s, 1300 + 900 * r.uniform(), 1) * near
    y = unit(hp(y, 170, 2)) + .10 * noise(n, r, tilt=-4, lo=500, hi=4000) * np.clip(.6 + .4 * wander(n, r, 6), 0, 2)
    return open_air(y * env([(0, 0), (.25, 1), (d * .7, .85), (d, 0)], n) * .2, .12)


@many("wood_creak", 4, -16.0)
def wood_creak(r, i):
    d, lo, hi, base = [(.42, 48, 110, 310), (.75, 30, 62, 215), (.55, 70, 170, 420), (.95, 24, 48, 180)][i]
    y = creak(r, d, [(0, lo), (d * .4, hi), (d * .75, hi * .8), (d, lo * 1.2)], [(0, 0), (d * .12, .8), (d * .5, 1), (d * .8, .6), (d, 0)], wood(r, base, 1, .065, 9), .15, .3, .05)
    return open_air(peak1(y), .12)


@many("rope_creak", 3, -17.0)
def rope_creak(r, i):
    d = (.55, .85, .7)[i]
    twist = creak(r, d, [(0, 60), (d * .5, (130, 95, 160)[i]), (d, 75)], [(0, 0), (d * .2, .7), (d * .55, 1), (d, 0)],
                  [(q * r.uniform(.94, 1.06), a, t) for q, a, t in ((340, .7, .025), (720, 1, .018), (1180, .8, .014), (1850, .5, .010), (2700, .3, .008))], .30, .35, .22)
    fibre = grit(r, d, [(0, 0), (d * .3, 210), (d * .6, 280), (d, 0)], 1500, 5200, (.0015, .005), .3)
    return open_air(mix((0, peak1(twist), .7), (0, fibre / 8, .30)), .10)


@shot("door_open", -16.0)
def door_open(r):
    latch = mix((0, knock(r, 640, .5, .03, .09, 6, .08), .8), (.055, knock(r, 480, .7, .04, .10, 6, .05), .6))
    hinge = creak(r, .60, [(0, 70), (.2, 128), (.4, 170), (.6, 140)], [(0, 0), (.08, .6), (.25, 1), (.5, .5), (.6, 0)], wood(r, 520, 1, .04, 7), .08, .22)
    swing = sweep(r, .75, [(0, 220), (.35, 420), (.74, 240)], [(0, 0), (.3, 1), (.74, 0)], .8, -2)
    return open_air(mix((0, latch, .42), (.02, thud(r, 120, .06), .35), (.12, peak1(hinge), .30), (.10, swing, .085)), .14)


@shot("door_close", -14.0)
def door_close(r):
    hinge = creak(r, .24, [(0, 120), (.24, 80)], [(0, 0), (.06, 1), (.24, 0)], wood(r, 520, 1, .04, 7), .08, .22)
    puff = sweep(r, .3, [(0, 260), (.2, 380), (.29, 200)], [(0, 0), (.2, 1), (.24, .3), (.29, 0)], .8, -2)
    slam = mix((0, knock(r, 112, 1.5, .16, .4), 1), (0, thud(r, 72, .15), .55), (.006, knock(r, 245, .9, .07, .2), .6), (0, air(r, .06, [(0, 0), (.001, 1), (.012, .3), (.058, 0)], 500, 3200, -2), .16))
    latch = knock(r, 610, .5, .03, .09, 6, .08)
    return open_air(mix((0, peak1(hinge), .16), (0, puff, .07), (.215, slam, .80), (.262, latch, .32)), .16)


@shot("chest_open", -15.0)
def chest_open(r):
    clasp = peak1(strike(secs(.22), [(1240, 1, .07), (2110, .8, .06), (3420, .5, .04), (5200, .25, .02)], .3, r, 2.0))
    lid = creak(r, .62, [(0, 40), (.25, 85), (.62, 130)], [(0, 0), (.1, .8), (.4, 1), (.62, 0)], wood(r, 285, 1, .06, 8), .12, .28)
    stop = mix((0, knock(r, 150, 2.0, .11, .3), 1), (0, thud(r, 88, .10), .5))
    breath = sweep(r, .8, [(0, 500), (.4, 900), (.79, 600)], [(0, 0), (.3, 1), (.79, 0)], .8, -1)
    glow = mix((0, mono(I.kalimba(note("A5"), .4, r)), .8), (.09, mono(I.kalimba(note("D6"), .4, r)), .8), (.18, mono(I.kalimba(note("F#6"), .35, r)), .7))
    return open_air(mix((0, clasp, .28), (.012, knock(r, 420, .8, .05, .12), .30), (.13, peak1(lid), .42), (.12, breath, .035), (.74, stop, .62), (.78, glow[: secs(1.5)], .16)), .14)


# ---------------------------------------------------------------- fire and light

def crackle(r, dur, rate, big=.12):
    """Wood splitting in heat: many ticks, a few real snaps."""
    small = grit(r, dur, rate, 1400, 7800, (.0008, .004), .25, 20, 1.0)
    snaps = grit(r, dur, [(t, v * big) for t, v in rate], 420, 2600, (.004, .016), .55, 14, .9)
    n = min(len(small), len(snaps))
    return small[:n] + 2.2 * snaps[:n]


@shot("lantern_light", -17.0, fout=.4)
def lantern_light(r):
    scratch = sweep(r, .16, [(0, 3200), (.1, 4600), (.15, 3000)], [(0, 0), (.02, .8), (.09, 1), (.15, 0)], .6, 0, 256, (90, .5))
    puff = sweep(r, .7, [(0, 260), (.06, 620), (.25, 330), (.69, 210)], [(0, 0), (.05, 1), (.16, .45), (.69, 0)], [(0, .8), (.1, 1.2), (.69, .7)], -2)
    glass = strike(secs(.6), [(1860, 1, .45), (2930, .5, .3), (4210, .3, .2)], .3, r, 1.2)
    flame = air(r, 1.2, [(0, 0), (.1, 1), (.5, .5), (1.19, 0)], 110, 520, -4) * (1 + .5 * wander(secs(1.2), r, 11, .4))
    warmth = mix((0, mono(I.glass_bell(note("A5"), .30, r, 2.2)), 1), (.10, mono(I.glass_bell(note("D6"), .28, r, 2.2)), .9))
    return magic_air(mix((0, scratch, .10), (.13, puff, .17), (.34, peak1(glass), .055), (.15, flame, .035), (.15, crackle(r, .8, [(0, 60), (.2, 24), (.79, 0)]) / 8, .20), (.24, warmth, .50)), .16)[: secs(2.4)]


@shot("fire_start", -15.0, fout=.35)
def fire_start(r):
    sparks = grit(r, .5, [(0, 0), (.03, 700), (.06, 60), (.21, 60), (.24, 900), (.28, 100), (.49, 0)], 2600, 9000, (.0008, .003), .3)
    whump = sweep(r, 1.9, [(0, 120), (.12, 420), (.35, 260), (1.89, 190)], [(0, 0), (.10, 1), (.32, .55), (1.0, .42), (1.89, 0)], 1.0, -2.5, 2048, ([(0, 9), (1.9, 6)], .35))
    hiss = sweep(r, 1.9, [(0, 1500), (.15, 2600), (1.89, 1900)], [(0, 0), (.12, 1), (.4, .35), (1.89, 0)], .9, -1)
    pops = crackle(r, 1.9, [(0, 0), (.1, 160), (.6, 60), (1.3, 50), (1.89, 0)])
    return open_air(mix((0, sparks / 9, .45), (.26, whump, .34), (.26, hiss, .050), (.30, pops / 7, .55), (.27, thud(r, 72, .18, .4, .04), .35)), .10)


# ---------------------------------------------------------------- plants, paper, small things

@many("mushroom_boing", 3, -14.0)
def mushroom_boing(r, i):
    """A springy cap: round low note that dips, rebounds and wobbles to rest."""
    f = float(hz(note(("D3", "F#3", "A3")[i])))
    d = 1.0
    n = secs(d)
    t = tt(n)
    bend = 1 - .26 * np.exp(-t / .030) + .16 * np.exp(-((t - .10) / .045) ** 2) + .035 * np.sin(TAU * 8.5 * t) * np.exp(-t / .16)
    ph = np.cumsum(f * bend) / SR
    a = smoothstep(t / .008) * np.exp(-t / .15) * (1 - .30 * np.exp(-t / .3) * (.5 + .5 * np.cos(TAU * 8.5 * t + .6)))
    y = (np.sin(TAU * ph) + .22 * np.sin(2 * TAU * ph + .5) * np.exp(-t / .09) + .07 * np.sin(3 * TAU * ph) * np.exp(-t / .05)) * a
    cap = air(r, .14, [(0, 0), (.006, 1), (.04, .35), (.13, 0)], 160, 900, -4)
    spores = sweep(r, .5, [(0, 1600), (.1, 2600), (.49, 1700)], [(0, 0), (.05, 1), (.18, .35), (.49, 0)], .7, -1, 512)
    return open_air(mix((0, y, .8), (0, cap, .16), (.02, spores, .022), (0, thud(r, f * .5, .12, .1), .30)), .10)


def leaves(r, dur, pts, lo=1300, hi=5600, dens=1500):
    """A handful of leaves: every one flutters a few times with its own dry voice, and twigs knock underneath."""
    n = secs(dur)
    e = env(pts, n)
    stir = e * np.exp(.55 * wander(n, r, 13, .35))                                  # they do not all move at once
    ticks = flutter(r, n, dens / 5.5 * stir, lo, hi, (2, 7), (.011, .034), (.0014, .0065), .26, 1.7, 1.8, 60)
    dry = flutter(r, n, dens / 16 * stir, lo * .45, lo * 1.5, (2, 5), (.013, .040), (.003, .010), .4, 1.6, 1.8, 24)
    veil = noise(n, r, tilt=-2.5, lo=lo * .5, hi=hi) * e ** 1.5 * np.exp(.7 * wander(n, r, 19, .35))
    return tame(ticks / 7 + .55 * dry / 7, 4) + .030 * veil


@many("leaves_shake", 3, -15.5)
def leaves_shake(r, i):
    d = (.75, .95, .85)[i]
    q = lambda: r.uniform(.8, 1.2)
    y = leaves(r, d, [(0, 0), (.04 * q(), 1), (.13, .30 * q()), (.22 * q(), .85 * q()), (.35, .22), (.46 * q(), .50 * q()), (.60, .16), (d, 0)], dens=(1700, 2100, 1500)[i])
    branch = air(r, d, [(0, 0), (.05, 1), (.2, .3), (.3, .7), (d, 0)], 130, 620, -4)
    twigs = crumble(r, secs(d), env([(0, 0), (.03, 60), (.15, 14), (.24, 44), (.5, 8), (d, 0)], secs(d)), 380, 1500, (.004, .013), .5, 1.7, .8, 9)
    return open_air(afar(layers((0, y, 0), (0, branch, -13), (0, twigs, -10)), 5200), .12)


@shot("fruit_drop", -15.0)
def fruit_drop(r):
    snap = knock(r, 720, .5, .03, .07, 6, .08)
    brush = leaves(r, .32, [(0, .8), (.08, 1), (.31, 0)], dens=900)
    def bump(g, f):
        return mix((0, thud(r, f, .085, .3), 1), (0, air(r, .08, [(0, 0), (.003, 1), (.02, .3), (.078, 0)], 180, 1200, -3), .28), (0, grit(r, .12, [(0, 900), (.03, 500), (.11, 0)], 2200, 7000, (.0015, .005), .25) / 9, .4))
    return open_air(mix((0, snap, .22), (.01, brush, .45), (.38, bump(1, 112), .9), (.60, bump(1, 128), .42), (.72, bump(1, 138), .18)), .10)


@shot("pick_up", -16.0, fout=.1)
def pick_up(r):
    a, b = mono(I.kalimba(note("A4"), .55, r)), mono(I.kalimba(note("D5"), .6, r))
    lift = sweep(r, .22, [(0, 900), (.12, 2000), (.21, 1500)], [(0, 0), (.07, 1), (.21, 0)], .7, 0, 512)
    return mix((0, a[: secs(.5)] * decay(secs(.5), .55), .7), (.075, b[: secs(.62)] * decay(secs(.62), .8), .9), (0, thud(r, 170, .05), .22), (0, lift, .035),
               (0, cloth(r, .12, [(0, 0), (.02, 1), (.11, 0)], 900, 5200), .03))


@takes("page_turn", 3, -16.5)
def page_turn(r, i):
    """Paper: the sheet buckles in small cracks while it lifts, sails over, and lands with a soft pat."""
    d = .54
    cracks, over = [(420, 1700), (300, 1500), (540, 1950)][i]
    n = secs(d)
    lift = env([(0, 0), (.02, .8), (.07, .35), (.15, .7), (.21, .25), (.30, 1), (.36, .3), (.42, .1), (d, 0)], n)
    buckle = crumble(r, n, cracks * lift, 1100, 4600, (.0012, .0060), .22, 1.35, 1.1, 24)
    drag = crumble(r, n, 2600 * lift ** 1.5, 2200, 6500, (.0005, .0020), .08, 2.3, .6, 30)
    sail = sweep(r, d, [(0, 900), (.15, 700), (.30, over), (.40, 900), (d, 600)], [(0, 0), (.05, .4), (.12, .2), (.28, 1), (.38, .35), (d, 0)], 1.0, -2, 512, ([(0, 24), (.3, 41), (d, 20)], .55))
    pat = air(r, .08, [(0, 0), (.003, 1), (.02, .35), (.078, 0)], 170, 1300, -4)
    y = layers((0, buckle, -2), (0, drag, -10), (0, sail, 0), (.385, pat, 1), (.385, thud(r, 140, .05, .1), -3))
    return highshelf(y, 5000, -4.0)


@shot("shutter", -17.0)
def shutter(r):
    leaf = lambda f, g: peak1(strike(secs(.06), [(f, 1, .018), (f * 1.62, .7, .012), (f * 2.7, .45, .008), (f * 4.1, .2, .005)], .22, r, 2.0)) * g
    body = thud(r, 185, .035)
    spring = sweep(r, .09, [(0, 3000), (.08, 4600)], [(0, 0), (.02, 1), (.085, 0)], .4, 0, 256, (160, .6))
    return mix((0, leaf(1450, 1), .42), (0, body, .5), (.012, spring, .05), (.082, leaf(1180, 1), .55), (.082, body, .42), (.096, leaf(1900, 1), .16), (.0, air(r, .03, [(0, 0), (.001, 1), (.03, 0)], 700, 4500, -2), .05))


# ---------------------------------------------------------------- interface

@shot("ui_move", -20.0)
def ui_move(r):
    y = mono(I.kalimba(note("A5"), .32, r))[: secs(.16)] * decay(secs(.16), .13)
    return mix((0, y, .62), (0, knock(r, 520, .7, .025, .07, 6, .02), .30))


@shot("ui_accept", -17.0, fout=.1)
def ui_accept(r):
    a, b = mono(I.kalimba(note("D5"), .5, r)), mono(I.kalimba(note("A5"), .52, r))
    g = mono(I.glass_bell(note("A5"), .3, r, 1.2))
    return mix((0, a[: secs(.5)] * decay(secs(.5), .6), .75), (.07, b[: secs(.7)] * decay(secs(.7), .8), .85), (.07, g[: secs(.7)] * decay(secs(.7), .8), .12), (0, thud(r, 146.8, .07, .1), .18))


@shot("ui_back", -18.5, fout=.08)
def ui_back(r):
    a, b = mono(I.kalimba(note("A5"), .38, r)), mono(I.kalimba(note("E5"), .42, r))
    return lp(mix((0, a[: secs(.3)] * decay(secs(.3), .3), .6), (.065, b[: secs(.45)] * decay(secs(.45), .45), .85), (.065, thud(r, 165, .05, .1), .14)), 4200, 1)


# ---------------------------------------------------------------- wonder

@shot("discover", -16.0, fout=.5, floor=-52)
def discover(r):
    """The first three notes of the island's song, played on harp and glass, over a warm breath."""
    y = [(0, mono(I.harp(note("D4"), .55, r)), .55)]
    for i, q in enumerate(("D5", "E5", "A5")):
        t = (0, .115, .23)[i]
        y += [(t, mono(I.harp(note(q), .62, r)), .85), (t + .006, mono(I.glass_bell(note(q), .5, r, 3.0)), .42)]
    y += [(.36, mono(I.glass_bell(note("D6"), .4, r, 2.8)), .22), (.23, mono(I.harp(note("F#4"), .4, r)), .4)]
    n = secs(2.3)
    t = tt(n)
    glow = np.zeros(n)
    for q, a in (("D4", 1), ("A4", .8), ("F#5", .35), ("E5", .3)):
        f = float(hz(note(q)))
        for c in (-3, 0, 3.5):
            glow += a * np.sin(TAU * f * 2 ** (c / 1200) * t + r.uniform(0, TAU))
    glow = lp(glow, 1400, 1) * env([(0, 0), (.45, 1), (.9, .7), (2.29, 0)], n)
    sigh = sweep(r, 1.6, [(0, 1100), (.4, 2400), (1.59, 1500)], [(0, 0), (.3, 1), (1.59, 0)], .8, -1)
    return magic_air(mix(*y, (0, glow, .028), (0, sigh, .016)), .30)[: secs(3.2)]


def riser(r, dur, chord, top, seed_gain=1.0, dark=300, bright=3600):
    """A chord that wakes up: many soft voices drifting into tune while the light opens."""
    n = secs(dur)
    t = tt(n)
    e = env(top, n)
    y = np.zeros(n)
    for m, a in chord:
        for k in range(4):
            off = r.uniform(-1, 1) * .55 * np.exp(-t / (dur * .22)) + .05 * r.uniform(-1, 1) + .03 * wander(n, r, 1.5)
            ph = np.cumsum(hz(m + off)) / SR + r.uniform()
            y += a * (np.sin(TAU * ph) + .42 * np.sin(2 * TAU * ph) + .2 * np.sin(3 * TAU * ph) + .10 * np.sin(4 * TAU * ph) + .05 * np.sin(5 * TAU * ph)) / 4
    y = tvf(y, lambda q, f: lowpass_curve(f, dark * (bright / dark) ** at(e, q), 1.4), 2048)
    return y * e ** 1.2


@shot("wake_small", -15.5, fin=.02, fout=.9, floor=-50)
def wake_small(r):
    """Something old stirs, gathers itself, and opens."""
    d = 5.6
    chord = [(50, 1), (57, .9), (62, .9), (64, .5), (66, .7), (69, .6), (74, .35), (78, .2)]
    pad = riser(r, 4.9, chord, [(0, 0), (1.2, .22), (2.6, .75), (3.0, 1), (3.6, .6), (4.89, 0)])
    wind = sweep(r, 4.6, [(0, 260), (2.0, 700), (2.95, 2300), (4.59, 900)], [(0, 0), (1.4, .25), (2.8, 1), (3.3, .4), (4.59, 0)], .8, -1.5, 2048)
    low = sweep(r, 4.4, [(0, 60), (2.9, 110), (4.39, 70)], [(0, 0), (1.5, .6), (2.9, 1), (3.4, .4), (4.39, 0)], .6, -2, 2048)
    parts = [(0, pad, .24), (0, wind, .055), (0, low, .045), (2.98, thud(r, 73.4, .5, .3, .05), .40)]
    run = [62, 64, 66, 69, 71, 74, 76, 78, 81, 83, 86]
    for i, m in enumerate(run):                                             # the harp climbs, faster and faster
        t = 1.45 + 1.5 * (1 - (1 - (i + 1) / len(run)) ** 1.35)
        parts.append((t, mono(I.harp(m, .35 + .035 * i, r, 2.6)), .62))
    for t, q, g in ((3.0, "D5", .8), (3.0, "A5", .8), (3.16, "E6", .5), (3.36, "F#6", .5), (3.62, "B6", .34)):
        parts.append((t, mono(I.glass_bell(note(q), .55, r, 3.4)), .62 * g))
    voices = mono(I.choir([(1.2, 1.9, 69, .5, False), (3.0, 1.5, 69, .85, True)], secs(5.2), 0.0, r, 4) + I.choir([(1.2, 1.9, 74, .45, False), (3.0, 1.5, 78, .8, True)], secs(5.2), 0.0, r, 4))
    parts.append((0, voices, .17))
    return magic_air(mix(*parts), .34)[: secs(d)]


@shot("wake_whale", -16.0, fin=.05, fout=1.6, floor=-50)
def wake_whale(r):
    """The mountain in the sky takes its first breath in a thousand years."""
    from creatures import whale_call
    d = 9.6
    chord = [(38, .9), (45, .8), (50, 1), (57, .9), (62, .8), (64, .45), (66, .7), (69, .6), (74, .4), (78, .3)]
    pad = riser(r, 8.8, chord, [(0, 0), (2.4, .15), (4.5, .42), (4.95, .38), (5.25, 1), (6.6, .66), (8.79, 0)], dark=180, bright=3200)
    call = whale_call(r, 4.4, [(0, 38), (.22, 40), (.42, 45), (.56, 50), (.78, 50.2), (.9, 48), (1, 45)], [(0, 0), (.12, .4), (.4, .8), (.6, 1), (.8, .8), (1, 0)],
                      cry=([(0, 62), (.5, 66), (.62, 71), (.8, 71), (1, 66)], [(0, 0), (.45, 0), (.62, .4), (.82, .2), (1, 0)]), tail=2.6)
    inhale = sweep(r, 4.9, [(0, 160), (3.6, 520), (4.6, 1500), (4.89, 900)], [(0, 0), (2.0, .3), (4.3, 1), (4.89, 0)], .9, -2, 2048)
    exhale = sweep(r, 3.8, [(0, 1500), (.5, 900), (3.79, 220)], [(0, 0), (.12, 1), (1.0, .5), (3.79, 0)], 1.1, -2.5, 2048)
    quake = sweep(r, 7.0, [(0, 48), (4.8, 74), (6.99, 50)], [(0, 0), (1.5, .55), (4.9, 1), (5.8, .5), (6.99, 0)], .7, -1, 4096)
    stones = grit(r, 4.6, [(0, 12), (2.4, 60), (3.4, 90), (4.59, 0)], 300, 2600, (.006, .030), .5, 18, 1.0)
    parts = [(0, pad, .17), (.55, call, .27), (0, inhale, .055), (5.0, exhale, .13), (0, quake, .065), (1.8, stones / 8, .22),
             (5.0, thud(r, 41, .9, .5, .07), .8), (5.0, thud(r, 73.4, .5, .3, .05), .35), (5.0, mono(I.bronze_bell(38, .4, r, 4.5)), .60)]
    horns = I.horn([(5.0, 1.25, 50, .85, False), (6.2, .4, 52, .8, True), (6.6, 1.9, 57, .95, True)], secs(9.2), 0.0, r)
    voices = mono(I.choir([(3.2, 1.8, 69, .55, False), (5.0, 3.0, 74, .95, True)], secs(9.2), 0.0, r, 5, vowel=.4) + I.choir([(3.2, 1.8, 66, .5, False), (5.0, 3.0, 66, .9, True)], secs(9.2), 0.0, r, 4, vowel=.4))
    parts += [(0, mono(horns), .50), (0, voices, .40)]
    for t, q in ((5.02, "D5"), (5.35, "A5"), (5.7, "F#6"), (6.6, "E6"), (7.3, "B6")):
        parts.append((t, mono(I.glass_bell(note(q), .5, r, 3.8)), .34))
    return magic_air(mix(*parts), .30)[: secs(d)]


@shot("bloom", -17.0, fin=.01, fout=.7, floor=-50)
def bloom(r):
    """Flowers opening in a wave: hundreds of tiny soft chimes, air, and petals unfolding."""
    d = 3.6
    n = secs(d)
    pitches = [note(q) for q in ("D5", "E5", "F#5", "A5", "B5", "D6", "E6", "F#6", "A6", "B6", "D7")]
    e = events(env([(0, 0), (.25, 14), (1.1, 34), (1.9, 26), (2.8, 8), (3.4, 0)], n), r, n)
    y = np.zeros(n + secs(2.4))
    for k in e:
        u = k / n
        c = np.clip(r.normal(2.0 + 7.5 * u, 1.9), 0, len(pitches) - 1)                # the wave drifts upward
        m = pitches[int(round(c))]
        s = mono(I.glass_bell(m, r.uniform(.12, .4), r, 1.7) if r.random() < .6 else I.kalimba(m, r.uniform(.12, .35), r)[: secs(1.7)])
        y[k: k + len(s)] += s * r.uniform(.35, 1)
    petals = leaves(r, d, [(0, 0), (.4, .4), (1.4, 1), (2.4, .5), (d, 0)], 2600, 9000, 420)
    breath = sweep(r, d, [(0, 500), (1.5, 1700), (d, 1100)], [(0, 0), (.9, .7), (1.7, 1), (d, 0)], .9, -1.5, 2048)
    glow = riser(r, d, [(62, 1), (69, .8), (74, .6), (76, .3)], [(0, 0), (1.4, .8), (2.0, 1), (d - .02, 0)], bright=1800)
    return magic_air(mix((0, y, .36), (0, petals, .18), (0, breath, .045), (0, glow, .060)), .42)[: secs(4.4)]


# ---------------------------------------------------------------- sails, wings, weather

def snapcloth(r, f=95, d=.22):
    return mix((0, air(r, .10, [(0, 0), (.0025, 1), (.018, .32), (.098, 0)], 240, 3200, -3), .5), (0, thud(r, f, .10, .4), .55), (.012, cloth(r, d, [(0, 1), (.05, .4), (d, 0)], 400, 3800, 34), .10))


@many("sail_flap", 2, -15.0)
def sail_flap(r, i):
    times = ([0, .16, .27, .45], [0, .11, .30])[i]
    parts = [(t, snapcloth(r, r.uniform(78, 105)), g) for t, g in zip(times, (1, .55, .75, .35))]
    parts.append((0, sweep(r, .85, [(0, 360), (.2, 520), (.84, 260)], [(0, 0), (.06, 1), (.4, .45), (.84, 0)], .9, -2, 1024, (12, .5)), .14))
    return open_air(mix(*parts), .12)


@shot("ice_wind_gust", -17.0, fin=.12, fout=.5, floor=-46)
def ice_wind_gust(r):
    d = 3.4
    n = secs(d)
    e = env([(0, 0), (.7, .5), (1.35, 1), (1.9, .6), (2.4, .7), (d, 0)], n)
    body = tvf(noise(n, r, tilt=-3), lambda t, f: bell_curve(f, 300 + 620 * at(e, t), .8), 2048)
    y = .20 * unit(body) * e ** 1.2
    for c, q, g in ((610, 34, .55), (930, 40, .42), (1420, 44, .24)):                      # wind finding cracks in the ice
        track = c * (1 + .30 * e + .035 * wander(n, r, 3))
        w = tvf(noise(n, r), lambda t, f: np.exp(-.5 * ((f - at(track, t)) / (at(track, t) / q)) ** 2), 4096)
        y += .36 * g * unit(w) * e ** 2.2 * (1 + .3 * wander(n, r, 6, .5))
    frost = grit(r, d, [(0, 0), (.8, 500), (1.4, 1500), (2.4, 600), (d, 0)], 4200, 10500, (.0008, .0025), .2)
    return y + .016 * frost


def flap(r, d=.085, f=700, g=1.0):
    """One stroke of a small bird's wings: a soft clap of feathers and air."""
    down = sweep(r, d, [(0, f * .7), (d * .35, f * 1.5), (d, f * .8)], [(0, 0), (d * .22, 1), (d * .55, .35), (d, 0)], .9, -1, 512)
    feather = air(r, d, [(0, 0), (d * .2, 1), (d * .5, .25), (d, 0)], 2200, 7500, -2)
    return g * (down + .16 * feather)


@many("wing_flap", 3, -16.0)
def wing_flap(r, i):
    if i == 0:
        parts = [(0, flap(r, .13, 370), 1), (.004, thud(r, 125, .05), .20)]
    elif i == 1:
        parts = [(k * .118, flap(r, .10, 460 * r.uniform(.94, 1.06)), g) for k, g in enumerate((.8, 1, .7))]
    else:
        parts = [(k * .085, flap(r, .075, 600 * r.uniform(.94, 1.06)), g) for k, g in enumerate((.6, .9, 1, .85, .6))]
    return open_air(mix(*parts), .08)


@shot("wing_burst", -15.0, fout=.3)
def wing_burst(r):
    parts = []
    for b in range(8):
        start, rate, f = r.uniform(0, .28) * (b > 0), r.uniform(9.5, 14), r.uniform(340, 660)
        g0, t = r.uniform(.5, 1), start
        while t < start + 1.6:
            u = (t - start) / 1.6
            parts.append((t, flap(r, .085, f * (1 - .25 * u)), g0 * (1 - u) ** 1.4 * r.uniform(.75, 1)))
            t += 1 / rate * r.uniform(.92, 1.08) * (1 + .15 * u)
    y = mix(*parts)
    y = tvf(y, lambda t, f: lowpass_curve(f, 7500 * np.exp(-np.maximum(t, 0) / .9) + 900, 1.2), 1024)          # they leave
    return open_air(mix((0, y, 1), (0, leaves(r, .5, [(0, .8), (.1, 1), (.49, 0)], dens=900), .5)), .16)


# ---------------------------------------------------------------- loops (mono)

def kite_flutter():
    r = rng_for("sfx", "kite_flutter")
    n = 4096 * 40                                                              # 3.7 s
    g = .5 + .5 * np.tanh(wander(n, r, .8, .6, loop=True))
    rate = 15 + 7 * g
    rate *= round(rate.mean() * n / SR) / (rate.mean() * n / SR)
    ph = np.cumsum(rate * (1 + .10 * wander(n, r, 6, .4, loop=True)))
    ph = ph / ph[-1] * round(ph[-1] / SR)
    k = np.flatnonzero(np.diff(np.floor(ph)) > 0)
    flaps = [mix((0, flap(r, r.uniform(.035, .055), r.uniform(650, 1250)), 1), (0, thud(r, r.uniform(150, 210), .03), .25)) for _ in range(14)]
    y = scatter(n, k, (.45 + .55 * g[k]) * r.uniform(.7, 1.15, k.size), flaps, r, loop=True)
    ripple = tvf(noise(n, r, tilt=-1, loop=True), lambda t, f: bell_curve(f, 900 + 1100 * at(g, t), .8), 2048, loop=True)
    y = y + .16 * unit(ripple) * (.4 + .6 * g) * (1 + .5 * wander(n, r, 26, .3, loop=True)) * rms(y)
    line = ring(np.concatenate([y, y]), 312, .05)[n:]                            # the string hums faintly
    return save_loop("Sfx", "kite_flutter", y + .06 * line / rms(line) * rms(y), -21.0, top=-3, lowcut=60)


def snow_roll():
    """The same snow as under the boots, but giving way all the time, a little more on one side of the ball."""
    r = rng_for("sfx", "snow_roll")
    n = 4096 * 48                                                              # 4.5 s
    turn = .42 + .58 * np.sin(np.pi * np.arange(n) / n * 5) ** 2 * np.clip(1 + .30 * wander(n, r, 3, loop=True), .4, 1.6)
    crust = crumble(r, n, 900 * turn ** 1.3, 620, 3000, (.0018, .010), .45, 1.6, .85, 13, 48, loop=True)
    powder = crumble(r, n, 2600 * turn, 2300, 6500, (.0005, .0018), .10, 2.4, .6, 20, loop=True)
    pack = tvf(noise(n, r, tilt=-3, loop=True), lambda t, f: bell_curve(f, 165, 1.0), 2048, loop=True) * turn * np.exp(.40 * wander(n, r, 12, .4, loop=True))
    ph = np.cumsum((96 + 60 * turn) * (1 + .06 * wander(n, r, 5, loop=True)))
    ph = ph / ph[-1] * round(ph[-1] / SR)                                       # whole groans per loop
    k = np.flatnonzero(np.diff(np.floor(ph)) > 0)
    slip = scatter(n, k, turn[k] ** 2 * r.lognormal(0, .45, k.size), [hit(.45)], r, loop=True)
    groan = sum(a * ring(np.concatenate([slip, slip]), f, q)[n:] for f, a, q in ((540, 1, .010), (930, .9, .008), (1500, .5, .006)))
    y = even(crust) + db(-13) * even(powder) + db(-3) * even(pack) + db(-9) * even(groan)
    return save_loop("Sfx", "snow_roll", lp(y, 4800, 1, loop=True), -21.0, top=-3, lowcut=40)


MAKE["kite_flutter"] = kite_flutter
MAKE["snow_roll"] = snow_roll
