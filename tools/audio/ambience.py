"""Places: seamless stereo beds of wind, water, weather, birds and village life.

Every bed is made on a circle. Noise, curves, grains, filters and reverbs all wrap around, so
there is no seam to hide. Lengths are multiples of 4096 samples so the moving filters fit.
"""
import numpy as np

import instruments as I
from creatures import call, chirp, croak, curve, hoot, song
from sfx import knock
from swaudio import (SR, TAU, Partials, at, bell_curve, bubble, bubble_set, click_set, convolve, db, decay, env, events, fade,
                     highpass_curve, hit, hp, hz, lerp, lowpass_curve, lp, mono, noise, note, pan, peak1, phase_of, place, ring, rms,
                     rng_for, room, save_loop, scatter, secs, shape, smoothstep, stereo_noise, swell01, tame, tt, turbulence, tvf, unit, wander, heavy, flutter,
                     highshelf)

MAKE = {}
SHORT, MID, LONG = 4096 * 270, 4096 * 324, 4096 * 384          # 25.1, 30.1 and 35.7 seconds


def bed(name, n=MID, level=-26.0, **kw):
    def deco(fn):
        MAKE[name] = lambda: save_loop("Ambience", name, fn(n, rng_for("bed", name)), level, by="lufs", **kw)
        return fn
    return deco


# ---------------------------------------------------------------- tools on the circle

def drift(n, r, rate, slope=0.7):
    return wander(n, r, rate, slope, loop=True)


def gust(n, r, rate=0.22, slope=0.6, bias=0.0, sharp=1.0, calm=0.0):
    """Slow 0..1 curve of wind strength. `calm` is how much is left between gusts."""
    return calm + (1 - calm) * swell01(bias + drift(n, r, rate, slope), sharp)


def sizes(r, count, middle=-0.2, spread=0.7, top=3.2):
    """How hard each drop, leaf or spark hits: mostly small, a few big, none absurd."""
    return np.minimum(r.lognormal(middle, spread, count), top)


def lag(c, s):
    return np.roll(c, secs(s))


def add(y, x, t, g=1.0):
    """Drop x into the circle y at t seconds, wrapping past the end."""
    i = (secs(t) + np.arange(len(x))) % len(y)
    y[i] += x * g


def moving(n, r, fn, tilt=0.0, width=0.8, win=4096):
    """Stereo noise through a moving filter. fn(channel, t, f) returns gains."""
    s = stereo_noise(n, r, width, tilt=tilt, loop=True)
    return np.stack([tvf(s[:, c], lambda t, f, c=c: fn(c, t, f), win, loop=True) for c in range(2)], 1)


def wind(n, r, s, low=180, high=720, moan=0.6, hiss=0.12, rumble=0.35, buffet=0.18, width=0.75, cross=1.1, thin=95, swirl=.34):
    """Wind of strength s (0..1): it gets louder and brighter together, finds moving moans in the
    landscape, and shakes on short time scales. The gust reaches the right ear a moment later."""
    y = np.zeros((n, 2))
    sides = [s, lag(s, cross)]
    shake = [1 + buffet * drift(n, r, 9, .35) * (.4 + .6 * q) for q in sides]
    fc = [low * (high / low) ** np.clip(q, 0, 1.2) for q in sides]
    churn = [turbulence(n, r, swirl, 90, 7000, 10, .45, 8) for _ in sides]           # eddies: every band has a life of its own
    roar = moving(n, r, lambda c, t, f: (np.maximum(f, 40) / 200) ** -.78 * lowpass_curve(f, 1.7 * at(fc[c], t), 1.05)
                  * highpass_curve(f, thin, 1.2) * (.12 + at(sides[c], t) ** 1.5) * churn[c](t, f), width=width)
    y += unit(roar)
    if moan:
        for ratio, octaves, g in ((1.0, .16, 1.0), (1.62, .11, .62), (2.55, .10, .34)):
            own = np.clip(.62 * lag(s, r.uniform(-1.5, 3)) + .45 * gust(n, r, .45, .5), 0, 1.2)     # every hollow answers in its own time
            track = [ratio * low * (high / low) ** (.75 * own) * 2 ** (.20 * drift(n, r, .6)) for _ in (0, 1)]
            m = moving(n, r, lambda c, t, f: bell_curve(f, at(track[c], t), octaves * 1.35) * at(own, t) ** 2.2, width=width * .7)
            y += moan * g * .55 * unit(m)
    if rumble:
        k = [np.clip(1 + .8 * drift(n, r, 5, .3), .05, None) * q ** 1.4 for q in sides]
        y += rumble * unit(moving(n, r, lambda c, t, f: bell_curve(f, 72, .75) * at(k[c], t), width=.9))
    for c in (0, 1):
        y[:, c] *= shake[c]
    if hiss:                                                                       # grass and edges
        k = [np.clip(q, 0, None) ** 1.8 * (1 + .30 * drift(n, r, 6, .4)) for q in sides]
        y += hiss * unit(moving(n, r, lambda c, t, f: bell_curve(f, 2600 + 1500 * at(sides[c], t), .85) * at(k[c], t) * churn[c](t, f), width=.95, win=2048))
    return y


class Stage:
    """Places small sounds in a landscape: near ones dry and clear, far ones soft, dull and wet."""

    def __init__(self, n):
        self.n, self.dry, self.send = n, np.zeros((n, 2)), np.zeros((n, 2))

    def add(self, x, t, p=0.0, far=0.4, gain=1.0):
        x = lp(np.concatenate([x, np.zeros(300)]), 12000 * (1 - .74 * far), 1)
        y = place(x, p)
        i = (secs(t) + np.arange(len(y))) % self.n
        self.dry[i] += y * gain * (1 - .62 * far) / (1 + 2.4 * far)
        self.send[i] += y * gain * (.30 + .85 * far) / (1 + 2.4 * far)

    def layer(self, x, p=0.0, far=0.4, gain=1.0):
        """A sound that already fills the circle."""
        y = place(lp(x, 12000 * (1 - .74 * far), 1, True), p, True) * gain / (1 + 2.4 * far)
        self.dry += y * (1 - .62 * far)
        self.send += y * (.30 + .85 * far)

    def out(self, ir, wet=0.5):
        return self.dry + wet * convolve(self.send, ir, loop=True)


def open_land():
    return room("open land", rt=(1.3, 1.5, .8), pre=.03, build=.10, lo=250, hi=6500, early=6, early_span=.20, early_gain=.35)


def woodland():
    """Sound scattered by trunks: a slow build and a dense, soft tail."""
    return room("woodland", rt=(1.5, 1.9, .9), pre=.02, build=.14, lo=260, hi=7000, early=14, early_span=.22, early_gain=.45)


def closes(r, n, period, jitter=0.12):
    """Start times about `period` seconds apart that fit the circle exactly."""
    d = n / SR
    k = max(1, round(d / period))
    g = np.clip(r.normal(1, jitter, k), .5, 1.6)
    return (np.cumsum(g) / g.sum() * d + r.uniform(0, period)) % d


# ---------------------------------------------------------------- wind

@bed("wind_soft", LONG, -28.0)
def wind_soft(n, r):
    s = gust(n, r, .20, .7, -.15, .9, .36)
    return wind(n, r, s, 170, 560, moan=.36, hiss=.16, rumble=.15, buffet=.14)


@bed("wind_strong", LONG, -24.0)
def wind_strong(n, r):
    s = gust(n, r, .32, .5, .15, 1.1, .40)
    y = wind(n, r, s, 190, 980, moan=.56, hiss=.20, rumble=.44, buffet=.26, cross=.7, swirl=.42)
    far = wind(n, r, gust(n, r, .2, .6, calm=.35), 240, 640, moan=.9, hiss=0, rumble=0, buffet=.10, width=.95)
    return y + .30 * far


@bed("wind_glide", SHORT, -25.0)
def wind_glide(n, r):
    """Air pouring past the ears at speed: steady, wide, fluttering, alive but never gusting away."""
    s = np.clip(.72 + .09 * drift(n, r, .5, .4), .3, 1)
    ear = [s * (1 + .10 * drift(n, r, 1.2, .5)) for _ in range(2)]
    fl = [1 + .20 * drift(n, r, 14, .25) for _ in range(2)]
    tear = [turbulence(n, r, .44, 90, 8000, 10, 1.6, 16) for _ in (0, 1)]             # the stream tears off the ear in lumps
    rush = moving(n, r, lambda c, t, f: (np.maximum(f, 60) / 300) ** -.62 * lowpass_curve(f, 900 + 2600 * at(ear[c], t) ** 2, 1.1) * highpass_curve(f, 90, 1) * tear[c](t, f), width=.9, win=2048)
    slip = moving(n, r, lambda c, t, f: bell_curve(f, 3000 + 1300 * at(ear[c], t), .7) * at(ear[c], t) ** 2 * tear[c](t, f), width=1.0, win=2048)
    thump = [np.clip(.55 + .8 * drift(n, r, 11, .25), 0, None) for _ in range(2)]
    low = moving(n, r, lambda c, t, f: bell_curve(f, 95, .7) * at(thump[c], t), width=.95, win=2048)
    edge = np.zeros((n, 2))
    for f0, g in ((470, 1), (735, .55), (1180, .30)):                              # the wing's own soft voices
        k = f0 * 2 ** (.10 * drift(n, r, .6))
        edge += g * unit(moving(n, r, lambda c, t, f: bell_curve(f, at(k, t), .075) * at(ear[c], t) ** 3, width=.6))
    y = unit(rush) + .16 * unit(slip) + .42 * unit(low) + .16 * edge
    for c in (0, 1):
        y[:, c] *= fl[c]
    return y


@bed("mountain_wind", LONG, -27.0)
def mountain_wind(n, r):
    """Thin, high and cold: little body, long gliding whistles between the rocks."""
    s = gust(n, r, .22, .6, -.05, 1.1, .34)
    y = .75 * wind(n, r, s, 330, 1050, moan=.55, hiss=.12, rumble=.06, buffet=.10, width=.95, cross=1.8, thin=240)
    for f0, q, g, p in ((520, .045, .8, -.5), (790, .038, .7, .45), (1230, .032, .42, -.15), (1720, .028, .20, .7)):
        own = np.clip(.5 * lag(s, r.uniform(-2, 4)) + .55 * gust(n, r, .4, .5, 0, 1.4), 0, 1.1)              # each crack in the rock has its own wind
        a = np.clip(own * 1.35 - .34 + .12 * drift(n, r, .9), .02, None) ** 1.7
        k = f0 * 2 ** (.42 * (own - .5) + .05 * drift(n, r, 1.8, .5))
        w = tvf(noise(n, r, loop=True), lambda t, f: bell_curve(f, at(k, t), q), 4096, loop=True)
        y += place(g * .50 * unit(w) * a / max(rms(a), .2) * (1 + .22 * drift(n, r, 7, .4)), p, True)
    e = events(260 * s ** 3, r, n)                                                  # ice dust on stone
    dust = scatter(n, e, sizes(r, e.size, 0, .8), click_set(r, 4200, 11000, 18, (.0008, .0025), .2), r, loop=True)
    return y + .012 * place(dust, .25, True)


@bed("leaves_rustle", LONG, -26.0)
def leaves_rustle(n, r):
    """Three trees taking turns. Every leaf is a tiny dry tick; together they sigh."""
    base = gust(n, r, .24, .55, -.05, 1.1, .16)
    y = .16 * wind(n, r, base, 170, 520, moan=.25, hiss=0, rumble=.15)
    for p, d, g, lo, hi in ((-.68, 0, 1.0, 1500, 6300), (.10, 1.0, .8, 1150, 4900), (.72, 2.1, .95, 1750, 7200)):
        s = np.clip(.72 * lag(base, d) + .42 * gust(n, r, .55, .5, -.2, 1.2) - .10, .02, None)
        flick = np.clip(1 + .55 * drift(n, r, 7, .35), .1, None)
        stir = np.exp(.55 * drift(n, r, 3.2, .35))                                  # twig by twig, not the whole crown at once
        ticks = flutter(r, n, 560 * s ** 1.6 * flick * stir, lo * .8, hi * .85, (2, 7), (.011, .036), (.0013, .0070), .24, 2.6, 1.7, 90, loop=True)
        twigs = flutter(r, n, 26 * s ** 2.2 * stir, 420, 1500, (1, 4), (.03, .09), (.003, .011), .45, 1.7, 1.5, 30, loop=True)
        own = turbulence(n, r, .50, 700, 9000, 7, 1.2, 9)
        veil = tvf(noise(n, r, tilt=-1.8, loop=True), lambda t, f: bell_curve(f, lerp(lo * 1.1, hi * .52, at(np.clip(s, 0, 1), t)), .95) * own(t, f), 2048, loop=True)
        tree = .66 * unit(tame(ticks, 4)) + .10 * unit(tame(twigs, 5)) + .36 * unit(veil * s ** 1.6 * flick)
        y += g * .72 * place(tree, p, True)
    return highshelf(y, 6000, -3.5, loop=True)


# ---------------------------------------------------------------- insects and birds

def cricket_pulse(r, f, d=.018, droop=.025):
    n = secs(d)
    u = np.linspace(0, 1, n)
    ph = np.cumsum(f * (1 + droop * (.4 - u))) / SR
    a = np.sin(np.pi * u ** .72) ** 1.6
    return (np.sin(TAU * ph) + .05 * np.sin(2 * TAU * ph)) * a


def cricket(n, r, f, pulses=3, step=.041, period=.78):
    """Field cricket: neat little chirps, never quite regular."""
    takes = []
    for _ in range(6):
        y = np.zeros(secs(step * pulses + .03))
        for k in range(pulses):
            x = cricket_pulse(r, f * r.uniform(.994, 1.006), .0175 * r.uniform(.92, 1.08))
            i = secs(k * step * r.uniform(.98, 1.02))
            y[i: i + len(x)] += x * (.55, .88, 1.0, .85)[min(k, 3)] * r.uniform(.88, 1.05)
        takes.append(y)
    t = closes(r, n, period, .07)
    mood = np.clip(1 + .30 * drift(n, r, .3), .15, None)
    rest = gust(n, r, .12, .4, .55, 2.5)                                          # sometimes it stops to listen
    i = (t * SR).astype(int) % n
    return scatter(n, i, mood[i] * smoothstep((rest[i] - .25) / .3) * r.uniform(.85, 1.1, i.size), takes, r, loop=True)


def tree_cricket(n, r, f, rate=44):
    """A long silvery trill that breathes: a few insects in one bush, never quite the same note."""
    y = np.zeros(n)
    for k in range(3):
        cyc = round(rate * r.uniform(.94, 1.06) * n / SR)
        ph = np.arange(n) / n * cyc + .35 * drift(n, r, 2)
        am = np.clip(.5 + .5 * np.cos(TAU * ph), 0, 1) ** 1.3
        c = f * r.uniform(.985, 1.015)
        car = shape(noise(n, r, loop=True), lambda q: np.exp(-.5 * ((q - c) / (.0065 * c)) ** 2), loop=True)     # a narrow rustle, not a sine
        y += unit(car) * am * (.10 + .90 * gust(n, r, .20, .4, -.1, 1.8))
    return unit(y) * .5


def grasshopper(r, d, f=6800, rate=38):
    """Dry scratching buzz, legs on wings."""
    n = secs(d)
    x = noise(n, r, lo=f * .72, hi=f * 1.45, order=3)
    ph = np.cumsum(rate * (1 + .05 * wander(n, r, 5))) / SR
    am = np.clip(1 - np.abs(2 * (ph % 1) - .75), 0, 1) ** 2.2
    return x * am * env([(0, 0), (d * .35, .8), (d * .8, 1), (d, 0)], n)


def bumblebee(n, r, t, d=6.0, p0=-.9, p1=.8, gain=1.0):
    """Wanders past, changing its mind about flowers."""
    m = secs(d)
    f = 172 * (1 + .055 * wander(m, r, 1.3) + .006 * wander(m, r, 30, .3)) * env([(0, 1.03), (d * .5, 1.0), (d, .955)], m)
    part = Partials(np.cumsum(f) / SR)
    y = sum(part.next() * a for a in (1, .85, .55, .42, .26, .20, .13, .09, .06, .04))
    y = (y + .10 * noise(m, r, lo=400, hi=3000)) * (1 + .18 * wander(m, r, 24, .3))
    y *= env([(0, 0), (d * .28, .30), (d * .5, 1), (d * .66, .45), (d, 0)], m)
    out = np.zeros((n, 2))
    side = np.clip(env([(0, p0), (d, p1)], m) + .12 * wander(m, r, .8), -1, 1)
    add(out, pan(y, side), t, gain)
    return out


def singer(stage, r, kind, p, far, period, gain, takes=(1, 2, 3)):
    """One bird with its own perch, its own few phrases and its own patience."""
    vocab = [song(kind, i, r) for i in takes]
    last = -1
    for t in closes(r, stage.n, period, .22):
        k = r.integers(len(vocab))
        if k == last:
            k = (k + 1) % len(vocab)
        last = k
        stage.add(vocab[k], t, p + r.uniform(-.03, .03), far, gain * r.uniform(.75, 1.05))


def lark(r, d=7.0):
    """Skylark high over the field: a bubbling stream of short syllables, each said a few times."""
    y = np.zeros(secs(d + .3))
    t = 0.0
    while t < d:
        c = np.exp(r.uniform(np.log(2700), np.log(5000)))
        a, b, e = c * r.uniform(.82, 1.25), c, c * r.uniform(.78, 1.22)
        ln, gap = r.uniform(.035, .085), r.uniform(.010, .030)
        tr = (r.uniform(45, 90), r.uniform(.01, .04)) if r.random() < .35 else None
        for _ in range(r.integers(2, 6)):
            x = chirp(r, ln * r.uniform(.94, 1.06), [(0, a), (.5, b), (1, e)], h2=.03, trill=tr)
            i = secs(t)
            if i + len(x) > len(y):
                break
            y[i: i + len(x)] += x * r.uniform(.5, 1)
            t += ln + gap
        t += r.uniform(0, .05)
    return y * env([(0, 0), (.8, 1), (d - 1.2, .9), (d, 0)], len(y))


def cuckoo(r):
    """The two oldest notes of summer, a third apart."""
    a = hoot(r, .17, 740 * r.uniform(.995, 1.005), .05, amp=[(0, 0), (.2, 1), (.7, .8), (1, 0)])
    b = hoot(r, .30, 587 * r.uniform(.995, 1.005), .03, amp=[(0, 0), (.15, .9), (.5, .8), (1, 0)])
    y = np.zeros(secs(.62))
    y[: len(a)] += a
    y[secs(.27): secs(.27) + len(b)] += .85 * b
    return y


def pigeon(r):
    """hoo HOOO hoo, hoo-hoo: breathy and round."""
    y = np.zeros(secs(2.5))
    for t, d, f, g in ((0, .22, 415, .6), (.34, .46, 455, 1), (.92, .40, 435, .85), (1.42, .20, 440, .55), (1.72, .24, 420, .6)):
        x = hoot(r, d, f * r.uniform(.99, 1.01), .08)
        x = x + .10 * rms(x) * noise(len(x), r, lo=300, hi=1100) * np.sin(np.pi * np.linspace(0, 1, len(x)))
        i = secs(t)
        y[i: i + len(x)] += g * x
    return y


def woodpecker(r):
    """A dead branch used as a drum."""
    y = np.zeros(secs(1.1))
    t = 0.0
    for k in range(15):
        x = knock(r, 640 * r.uniform(.98, 1.02), .7, .05, .12, 6, .02)
        i = secs(t)
        y[i: i + len(x)] += x * (.55 + .45 * np.sin(np.pi * min(1, (k + 2) / 11))) * (1 if k < 9 else .84 ** (k - 8))
        t += lerp(.062, .043, k / 14)
    return y


@bed("meadow_day", LONG, -28.0)
def meadow_day(n, r):
    st = Stage(n)
    s = gust(n, r, .18, .7, -.1, .8, .45)
    air = wind(n, r, s, 190, 480, moan=.25, hiss=.22, rumble=0, buffet=.08, thin=130)
    st.add(lark(r, 8.5), 3.0, .25, .72, .55)
    st.add(lark(r, 6.5), 21.5, .10, .82, .55)
    singer(st, r, "c", -.65, .62, 9.0, .75, (1, 2))
    singer(st, r, "b", .75, .74, 8.0, .65, (1, 2))
    for f, per, p, far, g in ((4650, .92, -.55, .45, .10), (4980, 1.10, .62, .62, .12)):
        st.layer(cricket(n, r, f, 3, .043, per), p, far, g)
    for t, d, p, far, f, g in ((1.5, 1.3, -.8, .35, 7000, .050), (6.2, .8, .45, .5, 7600, .050), (10.4, 1.7, .85, .3, 6500, .045), (15.8, 1.0, -.3, .5, 7300, .050),
                               (19.4, 1.4, -.85, .35, 7000, .050), (26.3, .9, .5, .45, 7600, .050), (31.0, 1.5, .8, .3, 6500, .045)):
        st.add(grasshopper(r, d, f * .82, r.uniform(30, 46)), t, p, far + .12, g * 1.0)
    y = .032 * air + .62 * st.out(open_land(), .62)
    return y + bumblebee(n, r, 11.5, 6.5, -.95, .75, .030) + bumblebee(n, r, 29.0, 5.0, .9, -.2, .018)


@bed("forest_day", LONG, -26.0)
def forest_day(n, r):
    st = Stage(n)
    s = gust(n, r, .22, .6, -.05, 1.0, .30)
    for kind, p, far, per, g, takes in (("a", -.45, .22, 6.8, .62, (1, 2, 3)), ("a", .82, .70, 8.6, .80, (2, 3)), ("b", .38, .34, 7.4, .46, (1, 2, 3)),
                                        ("b", -.88, .78, 9.5, .85, (1, 3)), ("c", -.12, .55, 8.0, .62, (1, 2, 3)), ("c", .62, .86, 11.0, .95, (1, 2))):
        singer(st, r, kind, p, far, per, g, takes)
    for t in (4.2, 5.75, 7.3, 21.8, 23.4, 24.9, 26.5):
        st.add(cuckoo(r), t, -.30 if t < 15 else -.26, .92, 1.9)
    for t in (12.6, 15.4, 31.2):
        st.add(pigeon(r), t, .55, .74, 1.0)
    st.add(woodpecker(r), 18.6, .72, .92, 1.7)
    for t in closes(r, n, 3.1, .5):                                                 # small birds high in the leaves
        c, p, far = r.uniform(5200, 7200), r.uniform(-.9, .9), r.uniform(.5, .9)
        for k in range(r.integers(1, 5)):
            st.add(chirp(r, r.uniform(.03, .06), [(0, c * 1.12), (.5, c), (1, c * r.uniform(.86, 1.1))]), t + k * r.uniform(.09, .14), p, far, .22)
    air = wind(n, r, s, 180, 460, moan=.18, hiss=0, rumble=0, buffet=.06, thin=120)
    canopy = [flutter(r, n, 200 * np.clip(lag(s, c * .9), .05, 1) ** 1.8 * np.exp(.6 * drift(n, r, 2.4, .35)), 1200, 4600, (2, 7), (.012, .040),
                      (.0014, .0075), .24, 2.4, 1.7, 60, loop=True) for c in (0, 1)]
    own = [turbulence(n, r, .55, 600, 8000, 7, 1.0, 8) for _ in (0, 1)]
    veil = moving(n, r, lambda c, t, f: bell_curve(f, 1700 + 1000 * at(s, t), .95) * (.10 + at(lag(s, c * .9), t) ** 1.8) * own[c](t, f), width=1.0, win=2048)
    return .056 * air + .034 * unit(tame(np.stack(canopy, 1), 4)) + .026 * unit(veil) + .55 * st.out(woodland(), .72)


@bed("night_crickets", LONG, -27.0)
def night_crickets(n, r):
    st = Stage(n)
    for f, k, step, per, p, far, g in ((4120, 3, .042, .80, -.52, .42, .36), (4460, 4, .038, .97, .60, .52, .34), (4280, 3, .044, 1.12, .12, .70, .46),
                                       (4680, 3, .040, .70, -.90, .80, .42), (3950, 4, .043, 1.30, .92, .84, .54)):
        st.layer(cricket(n, r, f, k, step, per), p, far, g)
    for f, rate, p, g in ((2540, 37, -.75, .11), (2890, 42, .80, .11), (2760, 40, .05, .07), (3270, 47, -.95, .07), (3540, 52, .55, .05)):
        st.layer(tree_cricket(n, r, f, rate), p, .88, g)
    s = gust(n, r, .16, .8, -.2, .8, .5)
    air = wind(n, r, s, 170, 360, moan=.20, hiss=.08, rumble=0, buffet=.06, thin=140)
    hush = moving(n, r, lambda c, t, f: bell_curve(f, 7200, .45) * (1 + .25 * np.sin(TAU * 11.5 * t + c)), width=1.0, win=1024)
    for t, p, f in ((5.5, -.7, 520), (6.35, -.7, 520), (17.2, .5, 610), (28.4, -.65, 520), (29.2, -.65, 520), (29.95, -.65, 520)):
        x = croak(r, .30, 42, [(f, 1, .020), (f * 2.3, .35, .012)], [(0, 0), (.15, .8), (.6, 1), (1, 0)], (1, .72))
        st.add(peak1(x), t, p, .9, .55)
    return .026 * air + .005 * unit(hush) + .40 * st.out(open_land(), .75)


# ---------------------------------------------------------------- water

def babble(n, r, rate, lo, hi, count=60, rise=(.02, .26), tilt=-.85, speed=1.6, depth=.55, spread=.6):
    """Running water made of thousands of bubbles, gathering and thinning out."""
    q = rate * np.clip(1 + depth * drift(n, r, speed, .4), .05, None)
    e = events(q, r, n)
    return scatter(n, e, r.lognormal(0, spread, e.size), bubble_set(r, lo, hi, count, rise, tilt), r, loop=True)


def breaker(r, size, side):
    """One wave from first swell to the last fizz running back between the pebbles."""
    d = 12.5
    m = secs(d)
    b = 3.0 + .5 * size                                                             # the moment it breaks
    out = np.zeros((m, 2))
    roll = stereo_noise(m, r, .5, tilt=-5, lo=38, hi=260) * env([(0, 0), (b - 1.6, .28), (b - .1, .8), (b + .35, 1), (b + 1.5, .45), (b + 4, 0)], m)[:, None]
    fc = env([(0, 320), (b - .7, 460), (b + .25, 1350), (b + 1.0, 880), (b + 2.8, 420), (d, 300)], m, "exp")
    r_mid = r.uniform(420, 980, 4)
    boil, lace = (turbulence(m, r, d_, 120, 9000, 11, a_, b_, loop=False) for d_, a_, b_ in ((.62, 1.6, 16), (.50, 1.0, 12)))
    crash = tvf(noise(m, r, tilt=-1.5), lambda t, f: bell_curve(f, at(fc, t), 1.05) * boil(t, f), 2048)
    crash = unit(crash) * env([(0, 0), (b - 1.4, .04), (b - .5, .22), (b + .32, .80), (b + .9, .55), (b + 2.0, .20), (b + 3.8, 0)], m) * (1 + .22 * wander(m, r, 12, .3))
    parts = np.zeros((m, 2))
    for k in range(4):                                                              # it falls over in sections, one after another
        t0 = b - .25 + .42 * k + r.uniform(-.12, .12)
        q = env([(0, 0), (t0 - .22, 0), (t0 + .10, 1), (t0 + .45, .42), (t0 + 1.5, 0), (d, 0)], m)
        parts += pan(tvf(noise(m, r, tilt=-1.5), lambda t, f: bell_curve(f, r_mid[k], .95) * boil(t, f), 2048) * q, float(np.clip(side * (1 - .55 * k), -.9, .9)))
    parts /= max(rms(parts), 1e-9) / rms(crash)
    run = np.clip(env([(0, side), (b - .1, side), (b + 1.8, -side * .65), (d, -side * .8)], m), -1, 1)      # it breaks along the beach
    fz = [env([(0, 0), (b - .1, .04), (b + 1.0 + .3 * c, 1), (b + 2.0, .72), (b + 3.8, .28), (b + 5.4, .06), (d, 0)], m) for c in (0, 1)]
    top = env([(0, 2200), (b + .6, 3600), (b + 3, 3000), (d, 2400)], m, "exp")
    foam = np.stack([tvf(noise(m, r), lambda t, f: bell_curve(f, at(top, t), .85) * lace(t, f), 2048) for _ in (0, 1)], 1)
    foam = foam / rms(foam) * np.stack(fz, 1)
    back = env([(0, 0), (b + 2.7, 0), (b + 4.3, .75), (b + 5.6, .55), (b + 7.6, .10), (min(d, b + 8.6), 0)], m)
    suck = env([(0, 1500), (b + 3, 1900), (b + 6, 1150), (d, 800)], m, "exp")
    draw = np.stack([tvf(noise(m, r), lambda t, f: bell_curve(f, at(suck, t), .8) * lace(t, f), 2048) for _ in (0, 1)], 1)
    draw = draw / rms(draw) * back[:, None]
    for c in (0, 1):
        e = events(2600 * fz[c] ** 1.2 + 130 * back, r, m)
        fizz = scatter(m, e, sizes(r, e.size, -.2, .7), bubble_set(r, 700, 6400, 150, (0, .15), .80), r)
        e = events(330 * back ** 1.3, r, m)                                           # pebbles
        rattle = scatter(m, e, sizes(r, e.size, -.2, .8), click_set(r, 900, 3800, 26, (.002, .008), .5), r)
        out[:, c] += .062 * fizz + .16 * rattle
    for k in range(4):                                                              # the lip drops: soft blows you feel more than hear
        z = secs(.9)
        blow = np.sin(TAU * np.cumsum(r.uniform(44, 74) * (1 + .45 * np.exp(-tt(z) / .05))) / SR) * decay(z, r.uniform(.45, .8), .012)
        a = secs(max(b - .05 + .30 * k + r.uniform(-.09, .09), 0))
        out[a: a + z] += pan(blow, float(np.clip(side * (1 - .55 * k), -.6, .6))) * r.uniform(.5, 1) * .85 * .75 ** k
    out += .55 * roll + .55 * pan(crash, run) + .56 * parts + .29 * foam + .20 * draw
    return fade(out, .4, .8) * size


@bed("sea_shore", 4096 * 408, -25.0)
def sea_shore(n, r):
    y = np.zeros((n, 2))
    t = 0.0
    for size, side, gap in ((.90, -.55, 7.9), (.68, .45, 6.7), (1.0, -.30, 8.6), (.62, .65, 6.6), (.82, .25, 8.1)):
        add(y, breaker(r, size, side), t)
        t += gap
    s = [np.clip(1 + .35 * drift(n, r, .25), .2, None) for _ in (0, 1)]
    bay = [turbulence(n, r, .40, 80, 3000, 8, .35, 3) for _ in (0, 1)]
    far = moving(n, r, lambda c, t, f: (np.maximum(f, 50) / 200) ** -.8 * lowpass_curve(f, 620, 1.0) * highpass_curve(f, 60, 1) * at(s[c], t) * bay[c](t, f), width=1.0)
    air = wind(n, r, gust(n, r, .2, .7, -.3), 200, 560, moan=.2, hiss=.10, rumble=0)
    return y + .115 * unit(far) + .045 * air


@bed("sea_open", LONG, -26.0)
def sea_open(n, r):
    """Deep water: slow hills passing under the boat, crests hissing away, slaps and gurgles close by."""
    d = n / SR
    ph = np.arange(n) / n
    swell = [.5 + .5 * np.sin(TAU * (5 * ph + .06 * drift(n, r, .2) + .10 * c)) for c in (0, 1)]
    cross = [.5 + .5 * np.sin(TAU * (8 * ph + .3 + .08 * drift(n, r, .3) - .12 * c)) for c in (0, 1)]
    h = [.62 * a ** 1.5 + .38 * b ** 1.6 for a, b in zip(swell, cross)]
    deep = moving(n, r, lambda c, t, f: (np.maximum(f, 40) / 120) ** -.9 * lowpass_curve(f, 210 + 420 * at(h[c], t), 1.2) * highpass_curve(f, 38, 1.4) * (.30 + at(h[c], t)), width=.85)
    skin = [turbulence(n, r, .45, 200, 6000, 9, .8, 9) for _ in (0, 1)]
    wash = moving(n, r, lambda c, t, f: bell_curve(f, 760 + 900 * at(h[c], t), .95) * (.05 + at(h[c], t) ** 2.4) * skin[c](t, f), width=.95, win=2048)
    y = unit(deep) + .30 * unit(wash)
    for t, p, g in ((2.6, -.6, .9), (9.1, .5, .7), (14.4, -.2, 1.0), (21.3, .75, .8), (28.0, -.75, .9), (32.6, .2, .6)):       # small crests fold over
        m = secs(3.4)
        fc = env([(0, 1300), (.5, 2500), (3.4, 1600)], m, "exp")
        x = unit(tvf(noise(m, r), lambda q, f: bell_curve(f, at(fc, q), .9), 2048)) * env([(0, 0), (.55, 1), (1.3, .45), (3.39, 0)], m)
        e = events(1700 * env([(0, 0), (.6, 1), (1.6, .35), (3.39, 0)], m), r, m)
        x += .55 * scatter(m, e, sizes(r, e.size, -.2, .7), bubble_set(r, 900, 5200, 30, (0, .2), -.5), r)
        add(y, pan(x, env([(0, p), (3.4, p * .4)], m)), t, .30 * g)
    slap = babble(n, r, 34, 240, 1500, 50, (.04, .30), -.9, .9, .9, .8)
    air = wind(n, r, gust(n, r, .2, .6, -.1), 190, 560, moan=.35, hiss=.05, rumble=.1)
    return y + .22 * place(unit(slap), -.15, True) + .30 * air


@bed("lake_lap", MID, -28.0)
def lake_lap(n, r):
    """Little waves patting the bank and the underside of a jetty."""
    y = np.zeros((n, 2))
    for p, per, base, g in ((-.50, 2.3, 300, .84), (.55, 2.7, 380, 1.0), (.08, 3.7, 230, .7)):
        for t in closes(r, n, per, .20):
            size = r.uniform(.45, 1.0)
            m = secs(1.7)
            q = env([(0, 0), (.14, 1), (.45, .4), (1.0, .16), (1.69, 0)], m)
            e = events(75 * size * q + 1, r, m)
            pats = scatter(m, e, sizes(r, e.size, -.2, .7) * (.4 + .6 * q[e]), bubble_set(r, base, base * 6.5, 26, (.05, .34), -1.05), r)
            glup = bubble(base * r.uniform(.62, .95), r, r.uniform(.15, .4), .3)
            pats[secs(.05): secs(.05) + len(glup)] += r.uniform(.5, 1.3) * glup
            fc = env([(0, 420), (.2, 900), (1.69, 500)], m, "exp")
            wash = unit(tvf(noise(m, r), lambda a, f: bell_curve(f, at(fc, a), .95), 1024)) * env([(0, 0), (.20, 1), (.6, .35), (1.69, 0)], m)
            add(y, place(pats + .13 * wash, p + r.uniform(-.1, .1)), t, g * size)
    trickle = babble(n, r, 16, 700, 3200, 40, (.04, .25), -.8, .8, .8, .7)
    calm = moving(n, r, lambda c, t, f: (np.maximum(f, 60) / 200) ** -.9 * lowpass_curve(f, 700, 1) * highpass_curve(f, 70, 1), width=1.0)
    air = wind(n, r, gust(n, r, .2, .7, -.3), 160, 430, moan=.2, hiss=.06, rumble=0)
    y = convolve(y, open_land(), loop=True) * .10 + y
    return unit(y) + .10 * place(unit(trickle), .7, True) + .10 * unit(calm) + .12 * air


@bed("river_flow", MID, -26.0)
def river_flow(n, r):
    """A brook over stones: four little falls, each with its own voice."""
    y = np.zeros((n, 2))
    for p, rate, lo, hi, g in ((-.78, 380, 420, 3400, .85), (-.22, 260, 280, 2300, 1.0), (.34, 420, 520, 4300, .80), (.85, 300, 360, 2900, .85)):
        y += g * place(unit(babble(n, r, rate, lo, hi, 80, (.02, .28), -.62, 2.2, .50, .75)), p, True)
    y += .36 * place(unit(babble(n, r, 11, 190, 620, 40, (.0, .11), -.7, 1.0, .8, .6)), -.10, True)
    k = [np.clip(1 + .22 * drift(n, r, 2.5, .4), .2, None) for _ in (0, 1)]
    tumble = [turbulence(n, r, .46, 160, 8000, 11, 1.2, 13) for _ in (0, 1)]
    rush = moving(n, r, lambda c, t, f: bell_curve(f, 1150 * at(k[c], t), 1.35) * at(k[c], t) * tumble[c](t, f), width=1.0, win=2048)
    body = moving(n, r, lambda c, t, f: bell_curve(f, 240, .8) * at(k[c], t) * tumble[c](t, f), width=.8)
    silk = moving(n, r, lambda c, t, f: bell_curve(f, 4700, .8) * at(k[c], t) ** 2 * tumble[c](t, f), width=1.0, win=2048)
    return unit(y) + .62 * unit(rush) + .26 * unit(body) + .09 * unit(silk)


@bed("waterfall", SHORT, -24.0)
def waterfall(n, r):
    k = [np.clip(1 + .10 * drift(n, r, 1.8, .4), .3, None) for _ in (0, 1)]
    sheet = [turbulence(n, r, .34, 90, 9000, 11, .8, 15) for _ in (0, 1)]
    roar = moving(n, r, lambda c, t, f: (np.maximum(f, 60) / 300) ** -.52 * lowpass_curve(f, 2400 * at(k[c], t), .9) * highpass_curve(f, 55, 1.2) * at(k[c], t) * sheet[c](t, f), width=.95, win=2048)
    q = [np.clip(1 + .65 * drift(n, r, 6, .3), .05, None) for _ in (0, 1)]
    plunge = moving(n, r, lambda c, t, f: bell_curve(f, 110, .75) * at(q[c], t), width=.8)                    # water hitting water, far down
    spray = moving(n, r, lambda c, t, f: bell_curve(f, 5000, .8) * at(k[c], t) ** 2.5 * sheet[c](t, f), width=1.0, win=2048)
    drops = [unit(babble(n, r, 1500, 450, 5200, 90, (0, .22), -.75, 3, .3, .8)) for _ in (0, 1)]
    return unit(roar) + .42 * unit(plunge) + .10 * unit(spray) + .34 * np.stack(drops, 1)


# ---------------------------------------------------------------- weather

@bed("rain_soft", MID, -27.0)
def rain_soft(n, r):
    """Fine rain on grass and a few puddles."""
    ease = [np.clip(1 + .18 * drift(n, r, .4), .4, None) for _ in (0, 1)]
    mist = moving(n, r, lambda c, t, f: (np.maximum(f, 300) / 2500) ** -.35 * highpass_curve(f, 900, .8) * lowpass_curve(f, 5600, 1) * at(ease[c], t), width=1.0, win=2048)
    y = .50 * unit(mist)
    fine = np.zeros((n, 2))
    for c in (0, 1):
        e = events(1500 * ease[c], r, n)
        fine[:, c] = scatter(n, e, sizes(r, e.size, -.2, .8, 2.8), click_set(r, 1200, 6800, 60, (.0010, .0045), .28), r, loop=True)
    y += .62 * unit(fine)
    pats, plips = np.zeros((n, 2)), np.zeros((n, 2))
    for p in (-.8, -.35, .15, .6, .9):
        e = events(13, r, n)
        pats += place(scatter(n, e, sizes(r, e.size, -.2, .6), click_set(r, 380, 1700, 24, (.004, .014), .35), r, loop=True), p, True)
        e = events(2.6, r, n)
        plips += place(scatter(n, e, sizes(r, e.size, -.3, .5), bubble_set(r, 1100, 3600, 24, (.04, .22), -.7), r, loop=True), p, True)
    low = moving(n, r, lambda c, t, f: bell_curve(f, 260, 1.1) * at(ease[c], t), width=.95)
    return highshelf(y + .38 * unit(pats) + .17 * unit(plips) + .30 * unit(low), 5200, -4.0, loop=True)


@bed("rain_leaves", MID, -26.0)
def rain_leaves(n, r):
    """Under a tree: big round drops tapping broad leaves, the shower itself further off."""
    s = gust(n, r, .3, .5, 0, 1.0)
    ease = [np.clip(1 + .20 * drift(n, r, .5), .4, None) for _ in (0, 1)]
    far = moving(n, r, lambda c, t, f: (np.maximum(f, 200) / 1200) ** -.55 * highpass_curve(f, 500, .8) * lowpass_curve(f, 5200, 1) * at(ease[c], t), width=1.0, win=2048)
    y = .42 * unit(far)
    near = np.zeros((n, 2))
    for p, g in ((-.85, .8), (-.45, 1), (-.05, .8), (.4, 1), (.85, .8)):
        e = events(150 * (.6 + .8 * s), r, n)
        near += g * place(scatter(n, e, sizes(r, e.size, -.2, .75), click_set(r, 700, 4200, 50, (.003, .012), .38), r, loop=True), p, True)
    y += .72 * unit(near)
    big = np.zeros((n, 2))
    for p in (-.6, .0, .55):
        t = events(5.5 + 9 * s ** 3, r, n)
        big += place(scatter(n, t, sizes(r, t.size, -.2, .5), [fade(peak1(ring(hit(1.6, secs(.06)), f, .030) + .6 * ring(hit(1.0, secs(.06)), f * 2.3, .014)), .0004, .01)
                                                                  for f in np.exp(r.uniform(np.log(300), np.log(950), 20))], r, loop=True), p, True)
    low = moving(n, r, lambda c, t, f: bell_curve(f, 300, 1.1) * at(ease[c], t), width=.95)
    return highshelf(y + .46 * unit(big) + .26 * unit(low), 5200, -3.0, loop=True)


# ---------------------------------------------------------------- fire, deep water, the whale

def crack(r, f, big=0.0):
    """Wood letting go: a hair-thin click, the stick ringing for a moment, sometimes a knock from inside the log."""
    n = secs(.035 + .10 * big)
    x = hit(float(r.uniform(.07, .30) + .25 * big), n)
    y = ring(x, f, r.uniform(.003, .010) + .018 * big) + .7 * ring(x, f * r.uniform(1.9, 2.5), .004 + .006 * big) + .45 * ring(x, f * r.uniform(3.3, 4.6), .0025)
    k = secs(.004 + .008 * big)
    y[:k] += .30 * np.abs(y).max() * noise(k, r, lo=1500, hi=9000) * decay(k, k / SR, .0002)
    if big:
        y += .55 * big * ring(x, r.uniform(170, 390), .045)
    return fade(y / np.sqrt(np.sum(y ** 2)), .0001, .004)


@bed("fire_crackle", SHORT, -25.0, top=-2.0)
def fire_crackle(n, r):
    """A small camp fire (mono): flames fluttering low, sticks ticking in runs, long quiet moments, now and then a snap."""
    lick = np.clip(.62 + .20 * drift(n, r, .8, .5) + .17 * drift(n, r, 5.5, .35), .12, None)
    churn = turbulence(n, r, .50, 70, 3000, 8, .9, 11)
    flame = tvf(noise(n, r, tilt=-3.5, loop=True), lambda t, f: bell_curve(f, 115 + 120 * at(lick, t), 1.1) * at(lick, t) * churn(t, f), 2048, loop=True)
    tongue = tvf(noise(n, r, tilt=-1.5, loop=True), lambda t, f: bell_curve(f, 480 + 380 * at(lick, t), .95) * at(lick, t) ** 2.4 * churn(t, f), 2048, loop=True)
    heat = np.exp(.75 * drift(n, r, .45, .5))
    heat /= heat.mean()
    ts, am, who = [], [], []
    sticks = [[crack(r, f * r.uniform(.86, 1.16)) for _ in range(7)] for f in np.exp(r.uniform(np.log(750), np.log(3300), 12))]
    for c in events(2.1 * heat, r, n):                                              # one stick speaks at a time, in a run of ticks
        k = min(int(r.geometric(.11)), 38)
        ts.append(c + np.cumsum(r.exponential(np.exp(r.uniform(np.log(.007), np.log(.070))) * SR, k)))
        am.append(heavy(r, k, 1.35, 12) * r.uniform(.25, 1.0))
        who.append(r.integers(len(sticks)) * 7 + r.integers(0, 7, k))
    ticks = scatter(n, np.concatenate(ts).astype(int) % n, np.concatenate(am), [q for s in sticks for q in s], r, loop=True, pick=np.concatenate(who))
    e = events(9 * heat, r, n)
    dust = scatter(n, e, heavy(r, e.size, 1.6, 7), [crack(r, f) for f in r.uniform(2400, 5600, 20)], r, loop=True)
    snap = [crack(r, f, 1.0) for f in np.exp(r.uniform(np.log(380), np.log(1250), 9))]
    e = np.unique(np.concatenate([events(.36, r, n), secs(1) * np.array([4.9, 5.06, 13.4, 19.9])]).astype(int))
    snaps = scatter(n, e, r.uniform(.35, 1.0, e.size), snap, r, loop=True)
    y = .50 * unit(flame) + .10 * unit(tongue) + .52 * unit(ticks) + .13 * unit(dust) + .30 * unit(snaps)
    for t, d, f in ((7.6, 1.1, 4300), (16.8, .7, 5200), (21.3, 1.6, 3700)):          # sap finding a way out
        m = secs(d)
        sap = tvf(noise(m, r), lambda q, g: bell_curve(g, f * (1 - .16 * q / d), .32), 512) * env([(0, 0), (.04, 1), (d * .4, .55), (d, 0)], m) * np.exp(.5 * wander(m, r, 30, .3))
        add(y, sap, t, .040)
    small = room("clearing", rt=(.5, .45, .3), pre=.004, build=.01, lo=200, hi=6000, early=6, early_span=.03)[:, 0]
    return y + .10 * convolve(y, small, loop=True)


@bed("underwater", LONG, -26.0)
def underwater(n, r):
    """Pressure, slow currents, and strings of bubbles that climb past."""
    s = [gust(n, r, .22, .6, 0, 1) for _ in (0, 1)]
    deep = moving(n, r, lambda c, t, f: (np.maximum(f, 40) / 90) ** -.72 * lowpass_curve(f, 230 + 210 * at(s[c], t), 1.6) * highpass_curve(f, 48, 1.6) * (.5 + at(s[c], t)), width=.75, win=8192)
    flow = np.zeros((n, 2))
    for f0, g in ((210, 1), (330, .55), (520, .28)):
        k = [f0 * 2 ** (.22 * drift(n, r, .4)) for _ in (0, 1)]
        flow += g * unit(moving(n, r, lambda c, t, f: bell_curve(f, at(k[c], t), .20) * (.3 + at(s[c], t) ** 2), width=.9))
    st = Stage(n)
    for t in closes(r, n, 4.4, .35):
        p, base, x = r.uniform(-.8, .8), r.uniform(330, 720), 0.0
        for i in range(r.integers(5, 17)):
            b = bubble(base * (1 + .035 * i) * r.uniform(.80, 1.28), r, r.uniform(.08, .30), .22)
            st.add(b, t + x, p + .02 * i * r.choice([-1, 1]), .35, r.uniform(.35, 1) * np.sin(np.pi * (i + 1) / 18) ** .5)
            x += r.uniform(.035, .16)
    tiny = babble(n, r, 7, 900, 2400, 30, (.05, .25), -.9, .5, .9, .6)
    st.layer(unit(tiny), .3, .7, .10)
    ir = room("under", rt=(3.6, 1.9, .4), pre=.01, build=.05, lo=70, hi=1300, early=6)
    wet = st.out(ir, .85)
    return .62 * unit(deep) + .34 * flow + 2.3 * shape(wet, lambda f: lowpass_curve(f, 1250, 1.1), loop=True)


@bed("whale_hum", LONG, -26.0, lowcut=26.0)
def whale_hum(n, r):
    """The sleeping whale: three slow breaths. The tone is almost too low to be a note; what you
    hear is its body, the hull of ribs around it, and air moving through halls."""
    y = np.zeros((n, 2))
    d = n / SR / 3
    for k, (a, b, c) in enumerate(((33.0, 35.2, 32.8), (38.0, 37.6, 34.9), (33.2, 33.0, 30.2))):         # midi: A1-B1, D2-B1, A1-F#1
        m = secs(d + 4.0)
        pitch = env([(0, a - 1.2), (3.6, a), (5.6, b), (8.0, b - .3), (d + 1.5, c), (d + 4, c - 1.0)], m)
        loud = env([(0, 0), (3.4, .05), (5.4, .85), (6.6, 1), (8.6, .72), (d + .4, .30), (d + 3.9, 0)], m)
        inhale = env([(0, 0), (1.2, .30), (3.2, 1), (4.3, .35), (5.2, 0)], m)
        exhale = env([(0, 0), (4.6, 0), (6.0, 1), (8.2, .6), (d + 3.9, 0)], m)
        for ch in (0, 1):
            f = hz(pitch + .05 * wander(m, r, 2.2) + (.035, -.035)[ch])
            part = Partials(np.cumsum(f) / SR + r.uniform())
            tone = np.zeros(m, np.float32)
            for h in range(1, 13):
                fh = f * h
                body = .35 + 1.0 * bell_curve(fh, 118, .36) + .85 * bell_curve(fh, 196, .28) + .60 * bell_curve(fh, 305, .25) + .22 * bell_curve(fh, 470, .25)
                tone += part.next(r.uniform(0, TAU)) * h ** -.72 * body * (1 + .22 * wander(m, r, 1.6))
            purr = 1 - .30 * env([(0, 0), (5.2, 1), (7.4, .3), (d + 4, 0)], m) * (.5 + .5 * np.sin(TAU * np.cumsum(env([(0, 5.2), (d + 4, 3.2)], m)) / SR))
            air = tvf(noise(m, r, tilt=-2), lambda t, f: bell_curve(f, 190 + 330 * at(inhale, t), .8), 4096)
            out = tvf(noise(m, r, tilt=-2), lambda t, f: bell_curve(f, 135 + 120 * at(exhale, t), .8), 4096)
            i = (secs(k * d) + np.arange(m)) % n
            y[i, ch] += .60 * tone * loud * purr + .34 * unit(air) * inhale + .42 * unit(out) * exhale
    ir = room("ribs", rt=(4.6, 2.6, .7), pre=.03, build=.16, lo=45, hi=1500, early=8, early_span=.18)
    still = moving(n, r, lambda c, t, f: (np.maximum(f, 35) / 80) ** -1.0 * lowpass_curve(f, 170, 1.4) * highpass_curve(f, 34, 1.4), width=.9)
    return y + .42 * convolve(y, ir, loop=True) + .075 * unit(still)


# ---------------------------------------------------------------- the village

def cluck(r, d=.075, f=(330, 480, 300), g=1.0):
    """A hen talking to herself."""
    form = [(820, 170, 0), ([(0, 1450), (.4, 1750), (1, 1500)], 240, -1), (2900, 380, -6), (4200, 600, -14)]
    return g * peak1(call(d, [(0, f[0]), (.35, f[1]), (1, f[2])], [(0, 0), (.18, 1), (.55, .7), (1, 0)], form, r, open_q=.45, tilt=-2, jitter=.02, breath=.16, rough=.2))


def hens(r, kind):
    y = np.zeros(secs(2.6))
    t = 0.0
    if kind:                                                                        # laid an egg and must tell everyone
        for k in range(r.integers(3, 6)):
            x = cluck(r, r.uniform(.065, .085), (350, 500, 330), r.uniform(.4, .7))
            y[secs(t): secs(t) + len(x)] += x
            t += r.uniform(.17, .25)
        x = cluck(r, .40, (430, 640, 420), 1.0)
        y[secs(t): secs(t) + len(x)] += x
        return y
    for k in range(r.integers(3, 8)):
        x = cluck(r, r.uniform(.055, .11), (300 * r.uniform(.9, 1.1), 430 * r.uniform(.9, 1.1), 280), r.uniform(.35, .9))
        y[secs(t): secs(t) + len(x)] += x
        t += r.uniform(.16, .46)
    return y


@bed("village_day", LONG, -28.0)
def village_day(n, r):
    st = Stage(n)
    s = gust(n, r, .2, .6, -.1, .8, .42)
    for t, count, base, p, far, g in ((1.6, 4, 330, .70, .80, 1.5), (4.1, 3, 335, .70, .80, 1.5), (13.6, 5, 325, .72, .80, 1.4), (25.0, 4, 332, .70, .82, 1.5),      # someone mending a roof
                                      (9.2, 1, 142, -.55, .60, 1.1), (18.4, 2, 210, -.25, .66, .9), (31.4, 1, 150, -.58, .62, 1.1)):                           # a door, a crate
        for k in range(count):
            st.add(knock(r, base * r.uniform(.98, 1.02), 1.1, .07, .22, 8, .05), t + k * .47 + r.uniform(-.015, .015), p, far, 1.5 * g * r.uniform(.7, 1))
    for t, kind, p, far in ((2.9, 0, -.72, .55), (7.4, 0, -.66, .55), (11.4, 1, -.78, .66), (16.1, 0, -.70, .52), (21.9, 0, -.60, .6), (27.6, 1, .30, .85), (33.2, 0, -.74, .55)):
        st.add(hens(r, kind), t, p, far, .72)
    pipes = [note(q) for q in ("D5", "E5", "F#5", "A5", "B5", "D6")]
    for start, count in ((5.6, 6), (15.0, 4), (23.2, 7), (30.4, 4)):                 # chimes on a porch when the breeze comes
        t = start
        for _ in range(count):
            st.add(I.tube(pipes[r.integers(6)], r.uniform(.25, .7), r, 3.4), t, .26 + r.uniform(-.06, .06), .48, .27)
            t += r.exponential(.34) + .05
    for t in (19.6, 20.7, 21.75, 22.9, 24.0):                                       # a broom on stone
        m = secs(.46)
        fc = env([(0, 1700), (.2, 3000), (.45, 2100)], m, "exp")
        x = unit(tvf(noise(m, r), lambda q, f: bell_curve(f, at(fc, q), .7), 512)) * env([(0, 0), (.16, 1), (.30, .5), (.459, 0)], m) * (1 + .4 * wander(m, r, 60, .3))
        st.add(x, t, .5, .6, .10)
    for t in closes(r, n, 1.35, .6):                                                # sparrows in the thatch
        c, p, far = r.uniform(3100, 4300), r.choice([-.35, .1, .85]) + r.uniform(-.05, .05), r.uniform(.45, .85)
        for k in range(r.integers(1, 4)):
            st.add(chirp(r, r.uniform(.05, .09), [(0, c * .86), (.22, c * 1.18), (.55, c), (1, c * .84)], [(0, 0), (.12, 1), (.5, .7), (1, 0)], h2=.12, jit=.008), t + k * r.uniform(.16, .26), p, far, r.uniform(.12, .26))
    singer(st, r, "a", -.9, .92, 12.0, .42, (1, 2))
    air = wind(n, r, s, 190, 480, moan=.25, hiss=.16, rumble=0, buffet=.08, thin=130)
    yard = room("village", rt=(1.0, 1.1, .6), pre=.02, build=.05, lo=220, hi=6500, early=14, early_span=.16, early_gain=.6)
    return .015 * air + .62 * st.out(yard, .62)
