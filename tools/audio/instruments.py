"""The Stillwind orchestra: every instrument used by the music, built from physics-minded parts.

Struck and plucked instruments return one note at a time. Blown, bowed and sung parts take a
whole line of notes and perform it in one breath, so pitch and loudness move continuously.
"""
import numpy as np
from scipy.ndimage import gaussian_filter1d
from scipy.signal import oaconvolve

from scipy import fft as sfft

from swaudio import (SR, TAU, Partials, at, bank, body_ir, bp, convolve, db, decay, fade, highpass_curve,
                     highshelf, hit, hp, hz, lerp, limit, lowpass_curve, lp, noise, pan, peak,
                     peak1, place, pluck, read, ring, rms, rng_for, scatter, secs, smoothstep, strike,
                     swell01, table, tt, tvf, unit, wander, click_set, events)

CR = 32  # control curves are drawn every 32 samples, then stretched


class Canvas:
    """Stereo tape. In loop mode, anything past either end wraps to the other side."""

    def __init__(self, n, loop=True):
        self.n, self.loop = n, loop
        self.x = np.zeros((n, 2))

    def add(self, sig, t, gain=1.0, p=None):
        if sig.ndim == 1:
            sig = pan(sig, 0.0 if p is None else p)
        s, i, size = secs(t), 0, len(sig)
        if self.loop:
            pos = s % self.n
            while i < size:
                k = min(size - i, self.n - pos)
                self.x[pos: pos + k] += gain * sig[i: i + k]
                i, pos = i + k, 0
        else:
            i = max(0, -s)
            pos = max(0, s)
            k = min(size - i, self.n - pos)
            if k > 0:
                self.x[pos: pos + k] += gain * sig[i: i + k]


# ---------------------------------------------------------------- struck and plucked notes

_BODY = {}


def _body(name, *args, **kw):
    if name not in _BODY:
        _BODY[name] = [body_ir(rng_for("body", name, i), *args, **kw) for i in range(2)]
    return _BODY[name]


def felt_piano(m, dur, vel, rng):
    """Upright piano with a felt strip between hammers and strings: round, close, wooden."""
    f0 = float(hz(m))
    n = secs(min(dur + 0.9, 8.0))
    stretch = 0.00036 * 2 ** ((m - 60) / 8.5)
    fc = 330 + 620 * vel + 0.25 * f0            # felt swallows what lies above this
    lift = (1 + (f0 / fc) ** 2) ** 0.95
    x = np.zeros(n)
    x[0] = 1
    y = np.zeros((n, 2))
    side = np.clip((m - 64) / 40, -0.45, 0.45)
    for k in range(1, 30):
        f = k * f0 * np.sqrt(1 + stretch * k * k)
        a = (1 + (f / fc) ** 2) ** -1.35 * lift * (0.22 + 0.78 * abs(np.sin(np.pi * k * 0.122)) / 0.95)
        if f > 6500 or a < 2e-4:
            break
        a *= rng.uniform(0.82, 1.18)
        t = 8.5 * (f / 220) ** -0.62 * (1.0 if m > 50 else 1.25)
        cents = rng.uniform(0.2, 0.75)
        up_, dn = f * 2 ** (cents / 2400), f * 2 ** (-cents / 2400)
        early = ring(x, up_, t * 0.34, 0.0)
        late = ring(x, dn, t, rng.uniform(-0.3, 0.3))
        q = side + rng.uniform(-0.25, 0.25)
        y += pan(a * 0.72 * early, q) + pan(a * 0.30 * late, 2 * side - q)
    y *= smoothstep(tt(n) / lerp(0.0065, 0.0035, vel))[:, None]
    # hammer thump, felt and key: quiet, but this is what makes it sound near and real
    k = secs(0.16)
    thump = noise(k, rng, tilt=-5, lo=60, hi=300) * decay(k, 0.070, 0.004)
    knock = bank(hit(1.6, k), [(92, 1, .09), (143, .8, .08), (217, .6, .06), (341, .4, .05), (520, .2, .04)])
    felt = noise(k, rng, lo=600, hi=2400) * decay(k, 0.05, 0.007)
    mech = 0.055 * thump + 0.045 * knock + 0.009 * felt
    lead = np.zeros((n, 2))
    lead[:k] = pan(mech * (0.45 + 0.55 * vel), side * 0.6)
    ir = _body("piano", 70, 2600, 160, 0.22, 0.05, tilt=-5.0, length=0.3)
    wood = np.stack([oaconvolve(y[:, c] + lead[:, c], ir[c])[:n] for c in range(2)], 1)
    y = y * 0.8 + lead + 0.36 * wood
    # damper falls
    off = np.ones(n)
    a = secs(dur)
    if a < n:
        off[a:] = np.exp(-np.arange(n - a) / SR / 0.13)
    return fade(y * off[:, None], 0.0, 0.05) * vel ** 0.8 * 0.62


def harp(m, vel, rng, ring_s=None):
    """Gut-string harp: two slightly unequal string motions into a wooden body."""
    f = float(hz(m))
    t60 = (ring_s or 4.6) * (f / 220) ** -0.38
    n = secs(min(t60 * 0.95, 5.5))
    b = 0.44 + 0.36 * vel + rng.uniform(-0.05, 0.05)
    where = rng.uniform(0.29, 0.38)
    one = pluck(f * 2 ** (rng.uniform(-1.2, 1.2) / 1200), n, rng, t60, b, where, 0.38, 0.06)
    two = pluck(f * 2 ** (rng.uniform(0.4, 1.6) / 1200), n, rng, t60 * 0.6, b * 0.9, where * 0.9, 0.55, 0.06)
    s = 0.62 * one + 0.38 * two
    s *= smoothstep(tt(n) / 0.0022)
    ir = _body("harp", 110, 3200, 150, 0.12, 0.03, tilt=-3.0, length=0.2)
    y = np.stack([0.62 * s + 0.40 * oaconvolve(s, ir[c])[:n] for c in range(2)], 1)
    k = secs(0.05)
    tip = bp(rng.standard_normal(k), 1100, 6500, 1) * decay(k, 0.020, 0.002)
    y[:k] += 0.026 * (0.4 + vel) * tip[:, None]
    y = y * decay(n, t60 * 1.6)[:, None]
    return fade(y, 0.0, 0.12) * vel ** 0.9 * 0.55 * (f / 300) ** 0.30


def kalimba(m, vel, rng):
    """Thumb piano: a steel tine on a small hollow box."""
    f = float(hz(m))
    n = secs(2.6)
    t = 2.1 * (f / 440) ** -0.45
    modes = [(f, 1.0, t), (f * 2.01, 0.06, t * 0.4), (f * 5.42, 0.17 * vel, 0.24),
             (f * 6.3, 0.09 * vel, 0.15), (f * 14.6, 0.04 * vel, 0.05)]
    y = strike(n, [q for q in modes if q[0] < 12000], lerp(0.34, 0.18, vel), rng, 0.5)
    y *= smoothstep(tt(n) / 0.0009)
    k = secs(0.12)
    box = bank(hit(1.0, k), [(188, 1, .07), (312, .7, .06), (505, .5, .05), (870, .3, .03)])
    nail = bp(rng.standard_normal(k), 1800, 6500, 1) * decay(k, 0.012, 0.0008)
    y[:k] += 0.075 * box + 0.028 * nail
    ir = _body("kalimba", 160, 3800, 90, 0.09, 0.02, tilt=-3.0, length=0.15)
    st = np.stack([0.75 * y + 0.35 * oaconvolve(y, ir[c])[:n] for c in range(2)], 1)
    return fade(st, 0.0003, 0.2) * vel ** 0.9 * 0.7


def glass_bell(m, vel, rng, long=4.6):
    """Blown-glass bell: paired partials that beat slowly, soft cork mallet."""
    f = float(hz(m))
    n = secs(long)
    t = long * 0.95 * (f / 880) ** -0.4
    modes = [(f, 1.0, t), (f * 2.0, 0.17, t * 0.62), (f * 2.76, 0.10 + 0.20 * vel, t * 0.42),
             (f * 4.07, 0.05 + 0.15 * vel, t * 0.26), (f * 5.43, 0.02 + 0.12 * vel, t * 0.17), (f * 8.9, 0.05 * vel, 0.22)]
    y = strike(n, [q for q in modes if q[0] < 11000], lerp(0.26, 0.14, vel), rng, 0.5)
    wide = strike(n, [(f * 1.0005, 0.42, t * 0.9), (f * 2.002, 0.08, t * 0.5)], 0.5, rng, 0.6)
    k = secs(0.03)
    tick = bp(rng.standard_normal(k), 2500, 9000, 1) * decay(k, 0.010, 0.001)
    y[:k] += 0.016 * tick
    p = rng.uniform(-0.3, 0.3)
    return fade(pan(y, p) + pan(wide, -p * 2.2), 0.0007, 0.5) * vel ** 0.9 * 0.7


def tube(m, vel, rng, long=4.0):
    """Wind-chime tube (free bar partials)."""
    f = float(hz(m))
    n = secs(long)
    t = long * 0.9
    modes = [(f, 1.0, t), (f * 2.756, 0.60, t * 0.66), (f * 5.404, 0.40, t * 0.36), (f * 8.933, 0.20, t * 0.17), (f * 13.34, 0.08, t * 0.07)]
    y = strike(n, [q for q in modes if q[0] < 13000], 0.11, rng, 1.1)          # a tube is never quite round, so it shimmers
    return fade(y, 0.0004, 0.4) * vel * 0.7


def bronze_bell(m, vel, rng, long=12.0, third=1.255, clapper=1.0, sustain=1.0):
    """Cast bell. m is the note people hear; a hum sounds an octave below. The third is tuned
    major so the bell agrees with the island's key. Every partial is a slightly split pair."""
    f = float(hz(m))
    n = secs(long)
    big = (147.0 / f) ** 0.35
    modes = [  # ratio, level, seconds to -60 dB, split in Hz
        (0.500, 0.62, 15.0, 0.22), (1.000, 0.80, 8.5, 0.38), (third, 0.52, 7.0, 0.55), (1.502, 0.30, 5.0, 0.6),
        (2.003, 0.78, 5.6, 0.8), (2.520, 0.24, 3.4, 1.1), (2.665, 0.20, 3.0, 1.2), (3.011, 0.36, 2.9, 1.3),
        (3.76, 0.10, 1.9, 1.6), (4.166, 0.24, 2.0, 1.7), (4.95, 0.09, 1.3, 2.0), (5.433, 0.15, 1.35, 2.2),
        (6.796, 0.10, 0.95, 2.8), (8.215, 0.065, 0.7, 3.4), (9.70, 0.042, 0.5, 4.0), (11.3, 0.028, 0.38, 4.5)]
    x = hit(0.42 / (0.5 + vel) * big, n)
    y = np.zeros((n, 2))
    for r, a, t, split in modes:
        t *= sustain
        q = f * r * (1 + rng.normal(0, 0.0006))
        if q > 13000:
            break
        w = rng.uniform(0.70, 0.86)
        d = split * rng.uniform(0.8, 1.2) / big
        p = rng.uniform(-0.5, 0.5)
        a *= rng.uniform(0.9, 1.1) * (0.55 + 0.45 * vel if r > 2.1 else 1.0)
        y += pan(a * w * ring(x, q - d / 2, t * big), p) + pan(a * (1 - w) * ring(x, q + d / 2, t * big * 0.93), -p)
    k = secs(0.18)
    clang = np.zeros(k)
    for q in np.exp(rng.uniform(np.log(900), np.log(7000), 26)):      # iron on bronze, gone in a blink
        clang += ring(hit(0.12, k), q, rng.uniform(0.03, 0.16)) * rng.normal(0, 1) * (q / 1500) ** -0.5
    thud = bank(hit(3.0, k), [(f * 0.72, 1, .12), (f * 1.35, .7, .08), (f * 2.4, .4, .05)])
    y[:k] += (0.075 * clapper * clang + 0.35 * thud)[:, None] * vel
    y *= smoothstep(tt(n) / 0.0025)[:, None]
    return fade(y, 0.0, min(2.0, long * 0.3)) * vel ** 0.7 * 0.5


def music_box(m, vel, rng):
    """Steel comb tooth plucked by a pin, on a little wooden box."""
    f = float(hz(m))
    n = secs(2.8)
    t = 2.6 * (f / 1000) ** -0.5
    modes = [(f, 1.0, t), (f * 2.0, 0.06, t * 0.5), (f * 6.27, 0.14 * vel, 0.20), (f * 3.01, 0.04, 0.4)]
    y = strike(n, [q for q in modes if q[0] < 12000], 0.13, rng, 0.25)
    k = secs(0.06)
    box = bank(hit(0.8, k), [(420, 1, .03), (760, .8, .025), (1350, .5, .02)])
    y[:k] += 0.05 * box
    return fade(y, 0.0004, 0.3) * vel ** 0.8 * 0.7


def soft_bass(m, dur, vel, rng):
    """Upright bass played with the pad of the thumb, over a round sustained tone."""
    f = float(hz(m))
    n = secs(dur + 0.6)
    t = tt(n)
    y = pluck(f, n, rng, 3.2, 0.10, 0.30, 0.75, 0.02) * smoothstep(t / 0.012)
    ph = TAU * f * t
    s = np.sin(ph + 0.25 * np.sin(ph)) + 0.30 * np.sin(2 * ph + 0.4) + 0.10 * np.sin(3 * ph + 1.0) + 0.035 * np.sin(4 * ph)
    e = np.interp(t, [0, 0.5, dur + 0.6], [1, 0.82, 0.48]) * smoothstep(t / 0.11) * (1 - smoothstep((t - dur) / 0.45))
    y = 0.55 * lp(y, 700, 2) * np.interp(t, [0, dur, dur + 0.3, dur + 0.6], [1, 1, 0.05, 0]) + 0.34 * s * e
    k = secs(0.05)
    y[:k] += 0.02 * lp(rng.standard_normal(k), 500, 2) * decay(k, 0.03, 0.004)
    return fade(y, 0.002, 0.08) * vel


# ---------------------------------------------------------------- drums and shakers

def frame_drum(vel, rng, f0=74.0, size=1.0, finger=False):
    """Skin on a wide wooden hoop. The pitch sags as the skin relaxes after the hit."""
    n = secs(1.5 * size)
    t = tt(n)
    where = 0.85 if finger else 0.55
    y = np.zeros(n)
    for r, a, d in [(1.0, 1.0, 0.95), (1.59, 0.62, 0.50), (2.14, 0.46, 0.38), (2.30, 0.28, 0.31),
                    (2.65, 0.26, 0.27), (2.92, 0.22, 0.24), (3.50, 0.16, 0.19), (4.06, 0.13, 0.15),
                    (4.60, 0.10, 0.12), (5.41, 0.07, 0.10), (6.2, 0.05, 0.08)]:
        a *= rng.uniform(0.75, 1.2) * (1 if r == 1 else where * (0.5 + 0.9 * vel))
        if finger and r == 1:
            a *= 0.16
        bend = 1 + 0.045 * vel * np.exp(-t / 0.045)
        ph = TAU * np.cumsum(f0 * r * bend) / SR
        y += a * np.sin(ph) * decay(n, d * size * rng.uniform(0.9, 1.1), 0.0025 if finger else 0.0045)
    k = secs(0.14)
    palm = noise(k, rng, tilt=-3, lo=160, hi=1300) * decay(k, 0.055, 0.003)
    skin = noise(k, rng, lo=900, hi=4200) * decay(k, 0.028, 0.0015)
    y[:k] += (0.17 * palm + (0.075 if finger else 0.045) * skin) * (0.4 + 0.6 * vel)
    hoop = bank(hit(1.0, secs(0.2)), [(212, 1, .10), (388, .7, .07), (640, .5, .05), (1040, .3, .035)])
    y[: len(hoop)] += 0.12 * hoop
    return fade(y, 0.0005, 0.2) * vel * 0.6


def shaker(vel, rng, up=0.045, down=0.055):
    """Seeds in a gourd: many small knocks swelling into the beat. The beat is at `up`."""
    n = secs(up + down * 3)
    t = tt(n)
    e = np.where(t < up, (t / up) ** 2.2, np.exp(-(t - up) / (down * 0.42)))
    k = click_set(rng, 3200, 7800, 14, (0.0015, 0.006), 0.25)
    y = scatter(n, events(2600 * e + 20, rng, n), 1.0, k, rng) * (0.25 + e)
    y = lp(hp(y, 1900, 1), 8500, 1)
    return fade(y * 0.9, 0.004, 0.03) * vel


def cymbal_swell(dur, rng, rise=0.8):
    """Soft mallets rolling on a dark cymbal; peaks at `rise` of its length."""
    n = secs(dur)
    t = tt(n) / dur
    e = np.where(t < rise, (t / rise) ** 2.6, np.exp(-(t - rise) / (1 - rise) * 4.6))
    x = noise(n, rng, tilt=-2, lo=300, hi=9000)
    f = np.exp(rng.uniform(np.log(340), np.log(8200), 70))
    metal = np.zeros(n)
    for q in f:
        metal += ring(x, q, rng.uniform(0.25, 0.7)) * rng.uniform(0.4, 1) * (q / 1000) ** -0.45
    y = unit(metal) + 0.35 * x
    y = tvf(y, lambda tm, fr: lowpass_curve(fr, 700 + 7500 * at(e, tm) ** 1.2, 1.5), 1024)
    return hp(fade(unit(y) * e, 0.02, 0.1), 260, 2) * 0.2


# ---------------------------------------------------------------- lines: blown, bowed, sung

def perform(notes, n, t0, rng, attack=0.09, release=0.14, glide=0.05, dip=0.75, dip_s=0.03,
            swell=0.15, scoop=0.0, late=0.0, vib_wait=0.35, vib_rise=0.45):
    """Turn notes into continuous control curves (every CR samples).

    notes: (start_s, length_s, midi, loudness 0..1, slurred_from_previous). A slur value of 2 adds
    a finger flick (a very short higher note) in front. t0 is the time of the first output sample. Returns pitch in semitones, loudness, vibrato depth, onset pulses."""
    m = n // CR + 2
    t = t0 + np.arange(m) * CR / SR
    k = SR / CR
    pitch = np.full(m, float(notes[0][2]))
    level, gate, vib, puff, flick = (np.zeros(m) for _ in range(5))
    shape_ = np.ones(m)

    def span(a, b):                       # the stretch of the curves between two moments
        return slice(max(0, int((a - t0) * k)), max(0, min(m, int((b - t0) * k) + 1)))

    groups = []
    for s, d, p, v, slur in notes:
        s = s + rng.normal(0, late)
        if slur == 2:
            w = span(s - 0.05, s + 0.10)
            flick[w] += 2.2 * smoothstep((t[w] - s + 0.012) / 0.012) * (1 - smoothstep((t[w] - s - 0.040) / 0.014))
        if slur and groups:
            groups[-1].append((s, d, p, v))
        else:
            groups.append([(s, d, p, v)])
    for g in groups:
        s0, end = g[0][0], g[-1][0] + g[-1][1]
        w = span(s0 - attack, end + release)
        gate[w] = np.maximum(gate[w], smoothstep((t[w] - (s0 - attack * 0.35)) / attack)
                             * (1 - smoothstep((t[w] - (end - release * 0.45)) / release)))
        last = None
        for s, d, p, v in g:
            if last is None:
                on = span(s0 - attack * 0.5, 1e9)
                pitch[on], level[on] = p, v
                w = span(s0 - attack * 0.5, s0 + attack * 6)
                pitch[w] -= scoop * np.exp(-np.maximum(t[w] - s0 + attack * 0.35, 0) / (attack * 0.8))
                w = span(s - attack * 0.35, s + 0.6)
                puff[w] += np.exp(-np.maximum(t[w] - s + attack * 0.35, 0) / 0.055) * v
            else:
                gl = glide * rng.uniform(0.8, 1.25)
                w = span(s - gl, s + gl)
                pitch[w] = lerp(pitch[w], p, smoothstep((t[w] - (s - gl * 0.5)) / gl))
                pitch[w.stop:] = p
                w = span(s - 0.05, s + 0.08)
                level[w] = lerp(level[w], v, smoothstep((t[w] - (s - 0.05)) / 0.12))
                level[w.stop:] = v
                w = span(s - dip_s * 4, s + dip_s * 4)
                shape_[w] *= 1 - (1 - dip) * np.exp(-0.5 * ((t[w] - s) / dip_s) ** 2)
                w = span(s - 0.09, s + 0.09)
                puff[w] += 0.35 * np.exp(-0.5 * ((t[w] - s) / 0.022) ** 2) * v
            w = span(s, s + d)
            u = np.clip((t[w] - s) / max(d, 1e-3), 0, 1)
            shape_[w] += swell * np.sin(np.pi * u ** 0.8) * min(1.0, d / 1.2)
            vib[w] = np.maximum(vib[w], smoothstep((t[w] - s - vib_wait) / vib_rise) * min(1.0, d / 0.9))
            last = p
    return {"pitch": gaussian_filter1d(pitch, 0.006 * k) + gaussian_filter1d(flick, 0.003 * k),
            "loud": gaussian_filter1d(gate * level * shape_, 0.010 * k),
            "gate": gate, "vib": gaussian_filter1d(vib, 0.05 * k), "puff": puff}


_RAMP = (np.arange(CR)[None, :] / CR).astype(np.float32)


def up(c, n):
    """Stretch a control curve to audio rate (straight lines between points)."""
    q = (n + CR - 1) // CR
    c = np.asarray(c, np.float32)
    a = c[:q, None]
    return (a + (c[1: q + 1, None] - a) * _RAMP).reshape(-1)[:n]


def cwander(m, rng, rate, slope=1.0):
    """wander() at control rate."""
    k = max(3, int(rate * 2 * m * CR / SR))
    q = sfft.next_fast_len(16 * k, real=True)
    f = np.arange(1, k + 1)
    s = np.zeros(q // 2 + 1, complex)
    s[1: k + 1] = (rng.standard_normal(k) + 1j * rng.standard_normal(k)) * f ** -float(slope)
    lo = sfft.irfft(s, q)
    x = np.interp(np.arange(m) * (q / (2 * m)), np.arange(q + 1), np.append(lo, lo[0]))
    return x / max(x.std(), 1e-9)


def vibrato(m, rng, rate, wobble=0.06):
    r = rate * (1 + wobble * cwander(m, rng, 0.8))
    return np.sin(TAU * np.cumsum(r) * CR / SR + rng.uniform(0, TAU))


def flute(notes, n, t0, rng, air=1.0, vib_cents=11.0, rate=4.9, swell=0.20):
    """Wooden flute: few harmonics, breath that rides on the tone, vibrato mostly in loudness.
    swell: how much a long note opens up and closes again."""
    c = perform(notes, n, t0, rng, attack=0.085, release=0.13, glide=0.038, dip=0.72, dip_s=0.020,
                swell=swell, scoop=0.42)
    m = len(c["pitch"])
    v = vibrato(m, rng, rate) * c["vib"]
    pitch = c["pitch"] + v * vib_cents / 100 + 0.030 * cwander(m, rng, 2.5) + 0.10 * (c["loud"] - 0.7)
    f = hz(pitch)
    dyn = c["loud"] * (1 + 0.10 * np.roll(v, -8) + 0.035 * cwander(m, rng, 7, 0.5))
    ph = np.cumsum(up(f, n), dtype=float) / SR
    reg = np.clip((pitch - 62) / 22, 0, 1)
    waves = Partials(ph)
    y = np.zeros(n, np.float32)
    for k in range(1, 12):
        fall = -lerp(5.4, 11.5, reg) * (k - 1) ** lerp(1.0, 0.88, reg) - (2.0 if k % 2 == 0 and k > 2 else 0)
        a = fall + 10 * (np.clip(dyn, 0, 1.3) - 0.8) * (k - 1) ** 0.55 + 1.1 * cwander(m, rng, 6, 0.4)
        a = np.where(k * f > 9000, -90, a)
        # the upper register speaks first, the fundamental blooms a moment later
        lead = 1 + (0.9 if k in (2, 3) else -0.25 if k == 1 else 0.2) * np.clip(c["puff"], 0, 1)
        y += waves.next(rng.uniform(0, TAU)) * up(db(a) * lead * dyn, n)
    fr = up(f, n)

    def breath(t, q):
        b = at(fr, t)
        g = 0.115 * highpass_curve(q, 1100, 2) * lowpass_curve(q, 6800, 2.2)
        for k in range(1, 7):
            g = g + 0.74 ** k * np.exp(-0.5 * ((q - k * b) / (26 + 0.035 * q)) ** 2)
        return g

    nz = tvf(noise(n, rng, tilt=-1.5), breath, 2048)
    ride = up((0.060 * c["loud"] + 0.20 * np.clip(c["puff"], 0, 1.2) * (0.3 + c["gate"])) * c["gate"] ** 0.5, n)
    y += air * 1.5 * nz * ride * (1 + 0.55 * np.sin(TAU * ph)) * 3.0
    y = peak(hp(y, 170, 2), 480, 0.8, 1.5)
    return highshelf(y, 5200, -3.0) * 0.4


def horn(notes, n, t0, rng, players=3, bright=1.0):
    """Low horns behind the orchestra: nearly pure when soft, golden when they lean in."""
    out = np.zeros((n, 2))
    share = [1.0, 0.62, 0.55, 0.5][:players]
    for i in range(players):
        r = rng_for("horn", i, int(rng.integers(1 << 30)))
        c = perform(notes, n, t0, r, attack=0.19, release=0.30, glide=0.075, dip=0.80, dip_s=0.045,
                    swell=0.24, scoop=0.25, late=0.012, vib_wait=0.7)
        m = len(c["pitch"])
        pitch = (c["pitch"] + r.normal(0, 0.025) + 0.045 * cwander(m, r, 0.9)
                 + 0.035 * vibrato(m, r, r.uniform(4.2, 5.0)) * c["vib"])
        f = hz(pitch)
        dyn = np.clip(c["loud"] * (1 + 0.03 * cwander(m, r, 5, 0.5)), 0, 1.4)
        ph = np.cumsum(up(f, n), dtype=float) / SR + r.uniform()
        y = np.zeros(n, np.float32)
        waves = Partials(ph)
        for k in range(1, 15):
            o = np.log2(np.maximum(k * f, 30) / 400)
            a = np.where(o < 0, -1.6 * np.abs(o) ** 1.5, -9.5 * o) - 2.1 * (k - 1)
            if k > 1:
                a = a + 15 * bright * (dyn - 0.75) * np.log2(k) ** 0.9 * 0.6
            y += waves.next(0.06 * k * k) * up(db(np.maximum(a, -90)) * dyn, n)
        nz = bp(noise(n, r), 250, 1500, 1) * up(0.006 * dyn + 0.02 * np.clip(c["puff"], 0, 1) * c["gate"], n)
        out += share[i] * place(y + nz, -0.24 + 0.24 * i)
    return out / np.sum(share) * 0.85


_STRINGS = {  # body resonances: (freq, q, gain dB), lowest box resonance, brightness
    "violin": ([(285, 3.0, 2.0), (510, 2.0, 3.0), (1150, 1.4, 2.5), (2900, 1.2, -2.0)], 190, 5000),
    "viola": ([(225, 3.0, 2.0), (400, 2.0, 3.0), (920, 1.4, 2.5), (2700, 1.2, -2.0)], 130, 4500),
    "cello": ([(105, 2.5, 1.5), (190, 2.5, 2.0), (360, 1.8, 2.5), (800, 1.4, 2.5), (2500, 1.2, -2.0)], 65, 3900),
}


def strings(notes, n, t0, rng, kind="violin", players=5, spot=0.0, width=0.35, tremolo=0.0, bright=1.0,
            attack=0.34, release=0.5):
    """A desk of muted strings: each player has a hand, a bow and an instrument of their own."""
    eq, low, top = _STRINGS[kind]
    hi = max(q[2] for q in notes) + 0.6
    k = int(min(60, 10000 / hz(hi)))
    order = np.arange(1, k + 1)
    tab = table(1.0 / order * np.exp(-order * hz(hi) / 14000))
    groups = [np.zeros(n) for _ in range(3)]
    noise_bed = np.zeros(n)
    for i in range(players):
        r = rng_for("player", kind, i, int(rng.integers(1 << 30)))
        c = perform(notes, n, t0, r, attack=attack * r.uniform(0.8, 1.25), release=release, glide=r.uniform(0.07, 0.13),
                    dip=0.80, dip_s=0.055, swell=0.22, late=0.022, vib_wait=0.18, vib_rise=0.5)
        m = len(c["pitch"])
        depth = r.uniform(0.10, 0.19) * (0.75 if kind == "cello" else 1.0) * (0.25 + 0.75 * c["vib"]) * (0.7 + 0.5 * c["loud"])
        pitch = c["pitch"] + r.normal(0, 0.045) + 0.035 * cwander(m, r, 1.2) + depth * vibrato(m, r, r.uniform(4.7, 6.1), 0.08)
        dyn = c["loud"] * (1 + 0.07 * cwander(m, r, 3.0, 0.7))
        if tremolo:
            stroke = 0.5 + 0.5 * np.abs(np.sin(np.pi * np.cumsum(r.uniform(9.5, 11.5) * (1 + 0.05 * cwander(m, r, 2))) * CR / SR))
            dyn = dyn * lerp(1.0, stroke, tremolo)
        ph = np.cumsum(up(hz(pitch), n), dtype=float) / SR + r.uniform()
        e = up(dyn, n)
        y = read(tab, ph) * e
        bow = np.sin(TAU * ph) * 0.5 + 0.5
        noise_bed += r.standard_normal(n) * e * bow ** 2
        groups[i % 3] += y
    bed = bp(noise_bed, 1500, 8000, 1) * 0.13
    dyn = gaussian_filter1d(perform(notes, n, t0, rng, attack=attack, release=release)["loud"], 30)
    dyn = np.clip(up(dyn, n), 0, 1.2)
    out = np.zeros((n, 2))
    for g in range(3):
        y = groups[g] + bed / 3
        for f, q, a in eq:
            y = peak(y, f, q, a)
        ir = _body(f"{kind}{g}", low, 5200, 170, 0.075, 0.018, tilt=1.0, length=0.14)[0]
        y = 0.5 * y + 0.62 * oaconvolve(y, ir)[:n]
        dark = lp(y, top * 0.60, 1)
        light = lp(y, top * 1.4 * bright, 2)
        y = dark * (1 - 0.72 * dyn) + light * 0.72 * dyn
        out += place(hp(y, low * 0.75, 2), float(np.clip(spot + (g - 1) * width, -0.95, 0.95)))
    return out / np.sqrt(players) * 0.62


def choir(notes, n, t0, rng, singers=6, spot=0.0, width=0.8, vowel=0.0, air=1.0):
    """Quiet voices on 'ooh' (vowel 0) opening toward 'oh' (vowel 1)."""
    out = np.zeros((n, 2))
    # formants: frequency, bandwidth, level for 'oo' and 'oh'
    oo = [(345, 95, 0), (760, 110, -15), (2650, 210, -33), (3500, 260, -39)]
    oh = [(480, 100, 0), (890, 120, -8), (2700, 220, -27), (3500, 260, -34)]
    for i in range(singers):
        r = rng_for("singer", i, int(rng.integers(1 << 30)))
        c = perform(notes, n, t0, r, attack=r.uniform(0.38, 0.62), release=r.uniform(0.5, 0.8), glide=r.uniform(0.09, 0.16),
                    dip=0.86, dip_s=0.07, swell=0.30, scoop=0.30, late=0.035, vib_wait=0.45, vib_rise=0.8)
        m = len(c["pitch"])
        size = r.uniform(0.94, 1.08)
        vb = vibrato(m, r, r.uniform(4.9, 5.9), 0.07) * c["vib"]
        pitch = c["pitch"] + r.normal(0, 0.06) + 0.055 * cwander(m, r, 1.0) + 0.02 * cwander(m, r, 12, 0.3) + r.uniform(0.16, 0.34) * vb
        f = hz(pitch)
        dyn = c["loud"] * (1 + 0.06 * cwander(m, r, 3, 0.7))
        open_ = np.clip(vowel + 0.22 * (c["loud"] - 0.6), 0, 1)
        ph = np.cumsum(up(f, n), dtype=float) / SR + r.uniform()
        y = np.zeros(n, np.float32)
        waves = Partials(ph)
        for k in range(1, 13):
            fk = k * f
            if fk.min() > 5500:
                break
            g = 0.0
            for (f1, b1, a1), (f2, b2, a2) in zip(oo, oh):
                fc, bw, lv = lerp(f1, f2, open_) * size, lerp(b1, b2, open_) * 1.3, lerp(a1, a2, open_)
                if f1 < 400:
                    fc = np.maximum(fc, f * 1.02)     # singers tune the first resonance to high notes
                g = g + db(lv) / np.sqrt(1 + ((fk - fc) / bw) ** 2)
            src = k ** -1.15 * (1 + 0.10 * cwander(m, r, 5, 0.5))
            y += waves.next(r.uniform(0, 0.8)) * up(g * src * dyn, n)
        nz = r.standard_normal(n)
        br = 0.50 * bp(nz, 250, 900, 1) + 0.30 * bp(nz, 2300, 3900, 1) + 0.30 * bp(nz, 5000, 10500, 1)
        y += air * 0.062 * br * up(dyn * (1 + 1.6 * np.clip(c["puff"], 0, 1)), n) * (1 + 0.4 * np.sin(TAU * ph))
        out += place(y, float(np.clip(spot + width * (2 * (i + 0.5) / singers - 1), -0.95, 0.95)))
    return out / np.sqrt(singers) * 0.5


# ---------------------------------------------------------------- pads (always circular)

def pad(chords, n, rng, step, bright=(420, 1500), glide=0.42, shimmer=0.16, breath=0.5):
    """Warm sustained bed. chords: one list of (midi, weight) per `step` seconds, around the loop.
    Every oscillator completes whole cycles in the loop, so the bed never has a seam."""
    total = n / SR
    q = n // 64
    tc = (np.arange(q) + 0.5) * 64 / SR
    slot = np.minimum((tc / step).astype(int), len(chords) - 1)
    pitches = sorted({m for c in chords for m, _ in c})
    out = np.zeros((n, 2))
    tuned = np.zeros((n, 2))
    base = np.arange(n) / n
    air = [noise(n, rng, tilt=-2, lo=150, hi=6000, loop=True) for _ in range(2)]
    shapes = [table([1, .42, .26, .12, .10, .05, .035, .02, .015, .01]),
              table([1, .20, .34, .06, .13, .03, .05, .012, .02]),
              table([1, .60, .18, .16, .05, .06, .02, .02, .01, .01, .005])]
    for m in pitches:
        w = np.array([dict(c).get(m, 0.0) for c in chords])[slot]
        g = gaussian_filter1d(w, glide * SR / 64, mode="wrap")
        g = np.interp(np.arange(n), np.arange(q) * 64 + 32, g, period=n)
        f = float(hz(m))
        for j in range(4):
            cents = (j - 1.5) * 3.6 + rng.uniform(-1.2, 1.2)
            turns = round(f * 2 ** (cents / 1200) * total)
            drift = 0.55 * wander(n, rng, 0.35, 1.0, loop=True)
            sway = 1 + 0.22 * wander(n, rng, 0.3, 1.0, loop=True)
            y = read(shapes[j % 3], base * turns + drift + rng.uniform()) * g * sway
            out += pan(y, (-0.75, 0.4, -0.35, 0.8)[j] * rng.uniform(0.7, 1.0))
        if shimmer and m >= 57:
            for j in (-1, 1):
                turns = round(2 * f * 2 ** (j * 2.2 / 1200) * total)
                sway = swell01(wander(n, rng, 0.25, 0.8, loop=True), 1.1) ** 2
                out += shimmer * pan(np.sin(TAU * (base * turns + rng.uniform())) * g * sway, 0.7 * j)
        if breath and m >= 50:
            for c in range(2):
                pre = secs(2)
                x = np.concatenate([air[c][-pre:], air[c]])
                z = ring(x, f * (1.0006 if c else 0.9994), 0.42)[pre:] + 0.45 * ring(x, 2 * f, 0.30)[pre:]
                tuned[:, c] += z / max(rms(z), 1e-9) * g * f ** -0.35
    slow = swell01(wander(n, rng, 0.11, 0.6, loop=True), 0.9)
    lift = bright[0] * (bright[1] / bright[0]) ** slow
    out = tvf(unit(out), lambda t, f: lowpass_curve(f, at(lift, t), 1.3), 2560, loop=True)
    if breath:
        tide = 0.55 + 0.45 * swell01(wander(n, rng, 0.2, 0.7, loop=True), 1.2)
        out = unit(out) + breath * 0.32 * unit(tuned) * tide[:, None]
    return unit(out)
