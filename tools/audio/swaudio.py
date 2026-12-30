"""Stillwind audio toolkit.

Shared building blocks for every sound in the game: random curves, shaped noise,
moving filters, struck-object (modal) banks, plucked strings, wavetables, voices,
grain clouds, bubbles, reverb, level control and WAV output.

Conventions
- Signals are float64 numpy arrays at 44.1 kHz. Mono is (n,), stereo is (n, 2).
- `loop=True` means the signal is treated as a circle: filters, reverbs and grain
  clouds wrap from the end back to the start, so the file repeats without a seam.
- Every sound takes its randomness from `rng_for(name)`, so builds are repeatable.
"""
import os

for _v in ("VECLIB_MAXIMUM_THREADS", "OMP_NUM_THREADS", "OPENBLAS_NUM_THREADS"):
    os.environ.setdefault(_v, "1")

import wave
import zlib
from pathlib import Path

import numpy as np
from scipy import fft as sfft
from scipy.ndimage import gaussian_filter1d, maximum_filter1d
from scipy.signal import butter, lfilter, oaconvolve, sosfilt

SR = 44100
ROOT = Path(__file__).resolve().parents[2]
OUT = ROOT / "Assets" / "Audio"
PREVIEW = ROOT / "tools" / "art" / "previews" / "Audio"
TAU = 2 * np.pi


# ---------------------------------------------------------------- basics

def rng_for(*key):
    """Random generator that is always the same for the same name."""
    return np.random.default_rng(zlib.crc32(repr(key).encode()))


def secs(t):
    return int(round(t * SR))


def tt(n):
    return np.arange(n) / SR


def db(x):
    return 10.0 ** (np.asarray(x, float) / 20.0)


def to_db(x):
    return 20 * np.log10(np.maximum(np.abs(x), 1e-12))


def hz(m):
    """MIDI note number to frequency, A4 = 440."""
    return 440.0 * 2.0 ** ((np.asarray(m, float) - 69) / 12.0)


_STEP = {"C": 0, "D": 2, "E": 4, "F": 5, "G": 7, "A": 9, "B": 11}


def note(name):
    """'F#4' -> 66."""
    s = _STEP[name[0]]
    rest = name[1:]
    while rest[0] in "#b":
        s += 1 if rest[0] == "#" else -1
        rest = rest[1:]
    return s + 12 * (int(rest) + 1)


def rms(x):
    return float(np.sqrt(np.mean(np.square(x))))


def unit(x):
    """Scale to RMS 1."""
    return x / max(rms(x), 1e-12)


def peak1(x):
    return x / max(np.max(np.abs(x)), 1e-12)


def lerp(a, b, t):
    return a + (b - a) * t


def smoothstep(x):
    x = np.clip(x, 0, 1)
    return x * x * (3 - 2 * x)


# ---------------------------------------------------------------- envelopes and curves

def env(points, n, kind="cos"):
    """Envelope through (time_s, value) points. 'cos' eases between them, 'lin' is
    straight, 'exp' moves evenly in decibels."""
    t = np.array([p[0] for p in points], float) * SR
    v = np.array([p[1] for p in points], float)
    x = np.arange(n)
    if kind == "exp":
        return np.exp(np.interp(x, t, np.log(np.maximum(v, 1e-5))))
    if kind == "lin":
        return np.interp(x, t, v)
    i = np.clip(np.searchsorted(t, x, side="right") - 1, 0, len(t) - 2)
    f = smoothstep((x - t[i]) / np.maximum(t[i + 1] - t[i], 1))
    return v[i] + (v[i + 1] - v[i]) * f


def decay(n, t60, attack=0.0):
    """Exponential fall reaching -60 dB at t60, with an optional eased attack."""
    e = np.exp(-6.908 * tt(n) / t60)
    if attack > 0:
        a = min(secs(attack), n)
        e[:a] *= smoothstep(np.arange(a) / max(a, 1))
    return e


def fade(x, fin=0.002, fout=0.01):
    x = np.array(x, float)
    a, b = min(secs(fin), len(x)), min(secs(fout), len(x))
    ramp = lambda k: smoothstep(np.arange(k) / max(k, 1))
    if a:
        x[:a] = (x[:a].T * ramp(a)).T
    if b:
        x[-b:] = (x[-b:].T * ramp(b)[::-1]).T
    return x


def wander(n, rng, rate, slope=1.0, loop=False):
    """Smooth random curve, mean 0 and spread 1, with nothing faster than `rate` Hz.
    A higher slope makes it lazier."""
    m = n if loop else sfft.next_fast_len(int(max(2 * n, 4 * SR / rate)), real=True)
    k = max(2, int(rate * m / SR))
    k = min(k, m // 2)
    s = np.zeros(m // 2 + 1, complex)
    f = np.arange(1, k + 1)
    s[1:k + 1] = (rng.standard_normal(k) + 1j * rng.standard_normal(k)) * f ** -float(slope)
    if m <= 1 << 16 or k < 200:
        # few partials: build at a low rate, then stretch
        q = int(min(m, max(64, 32 * k)))
        lo = sfft.irfft(s[: q // 2 + 1], q)
        x = np.interp(np.arange(n) * (q / m), np.arange(q + 1), np.append(lo, lo[0]))
    else:
        x = sfft.irfft(s, m)[:n]
    x -= x.mean() if loop else 0
    return x / max(x.std(), 1e-9)


def swell01(x, sharp=0.9):
    """Squash a wander() curve into 0..1."""
    return 0.5 + 0.5 * np.tanh(sharp * x)


# ---------------------------------------------------------------- noise

def noise(n, rng, tilt=0.0, lo=0.0, hi=0.0, loop=False, order=2):
    """Gaussian noise, RMS 1. tilt is dB per octave; lo/hi are gentle cut-offs in Hz."""
    m = n if loop else sfft.next_fast_len(n + 2048, real=True)
    f = sfft.rfftfreq(m, 1 / SR)
    g = np.ones_like(f)
    if tilt:
        g *= (np.maximum(f, 20) / 1000.0) ** (tilt / 6.0206)
    if lo:
        g /= np.sqrt(1 + (lo / np.maximum(f, 1e-3)) ** (2 * order))
    if hi:
        g /= np.sqrt(1 + (f / hi) ** (2 * order))
    g[f < 12] = 0
    s = (rng.standard_normal(f.size) + 1j * rng.standard_normal(f.size)) * g
    return unit(sfft.irfft(s, m)[:n])


def shape(x, fn, loop=False):
    """Filter by a magnitude curve fn(freqs)."""
    n = len(x)
    m = n if loop else sfft.next_fast_len(n + 8192, real=True)
    f = sfft.rfftfreq(m, 1 / SR)
    g = fn(f)
    if x.ndim == 2:
        g = g[:, None]
    return sfft.irfft(sfft.rfft(x, m, axis=0) * g, m, axis=0)[:n]


def tvf(x, gain, win=2048, loop=False):
    """Moving filter. `gain(t, f)` gets times (frames, 1) and freqs (1, bins) and returns
    magnitudes. Loop lengths must divide by win / 4."""
    hop = win // 4
    n = len(x)
    if x.ndim == 2:
        return np.stack([tvf(x[:, c], gain, win, loop) for c in range(x.shape[1])], 1)
    if loop:
        if n % hop:
            raise ValueError(f"loop length {n} does not divide by hop {hop}")
        pad = np.concatenate([x[-win:], x, x[:win]])
    else:
        pad = np.concatenate([np.zeros(win), x, np.zeros(2 * win)])
    frames = (len(pad) - win) // hop + 1
    w = np.sqrt(np.hanning(win + 1)[:-1])
    idx = np.arange(frames)[:, None] * hop + np.arange(win)[None, :]
    s = sfft.rfft((pad[idx] * w).astype(np.float32), axis=1)
    t = ((np.arange(frames) * hop + win / 2 - win) / SR)[:, None]
    if loop:
        t = t % (n / SR)
    f = sfft.rfftfreq(win, 1 / SR)[None, :]
    s *= np.asarray(gain(t, f), np.float32)
    y = sfft.irfft(s, win, axis=1) * w
    out = np.zeros(len(pad) + win)
    for k in range(4):  # overlap-add: frames 4 apart never touch
        part = y[k::4]
        seg = out[k * hop: k * hop + part.size]
        seg += part.reshape(-1)
    return out[win: win + n] / 2.0


def at(curve, t):
    """Read a per-sample curve at the frame times used by tvf (keeps the shape of t)."""
    i = np.clip((np.asarray(t) * SR).astype(int), 0, len(curve) - 1)
    return curve[i]


def bell_curve(f, fc, octaves):
    """Rounded band around fc on a log-frequency axis."""
    return np.exp(-0.5 * (np.log2(np.maximum(f, 1.0) / fc) / octaves) ** 2)


def lowpass_curve(f, fc, order=2.0):
    return 1.0 / np.sqrt(1.0 + (f / fc) ** (2 * order))


def highpass_curve(f, fc, order=2.0):
    return 1.0 / np.sqrt(1.0 + (fc / np.maximum(f, 1e-3)) ** (2 * order))


def turbulence(n, rng, depth=0.35, lo=90.0, hi=9000.0, bands=11, slow=0.7, fast=9.0, loop=True):
    """Gain field for a moving filter: neighbouring bands swell and thin out on their own, the high ones faster.
    Steady noise sounds like a radio between stations; air and water never hold still like this.
    depth is the spread in powers of e. Returns gain(t, f)."""
    centre = np.linspace(np.log2(lo), np.log2(hi), bands)
    rate = slow * (fast / slow) ** np.linspace(0, 1, bands)
    own = [wander(n, rng, q, 0.45, loop=loop) for q in rate]
    step = centre[1] - centre[0]

    def gain(t, f):
        x = np.log2(np.maximum(f, 20.0))
        w = [np.exp(-0.5 * ((x - c) / (0.62 * step)) ** 2) for c in centre]
        w[0] = np.where(x < centre[0], 1.0, w[0])
        w[-1] = np.where(x > centre[-1], 1.0, w[-1])
        return np.exp(depth * np.clip(sum(at(o, t) * q for o, q in zip(own, w)) / np.sqrt(sum(q ** 2 for q in w)), -2.6, 2.2))

    return gain


# ---------------------------------------------------------------- fixed filters

def run_sos(s, x, loop=False):
    if loop:
        pre = min(len(x), SR)
        y = sosfilt(s, np.concatenate([x[-pre:], x]), axis=0)
        return y[pre:]
    return sosfilt(s, x, axis=0)


def lp(x, fc, order=2, loop=False):
    return run_sos(butter(order, min(fc, SR * 0.49), "low", fs=SR, output="sos"), x, loop)


def hp(x, fc, order=2, loop=False):
    return run_sos(butter(order, fc, "high", fs=SR, output="sos"), x, loop)


def bp(x, lo, hi, order=2, loop=False):
    return run_sos(butter(order, [lo, min(hi, SR * 0.49)], "band", fs=SR, output="sos"), x, loop)


def _biquad(kind, f, q, g):
    a = 10 ** (g / 40)
    w = TAU * f / SR
    c, al = np.cos(w), np.sin(w) / (2 * q)
    if kind == "peak":
        b = [1 + al * a, -2 * c, 1 - al * a]
        d = [1 + al / a, -2 * c, 1 - al / a]
    else:
        s = 1 if kind == "low" else -1
        r = 2 * np.sqrt(a) * al
        b = [a * ((a + 1) - s * (a - 1) * c + r), s * 2 * a * ((a - 1) - s * (a + 1) * c),
             a * ((a + 1) - s * (a - 1) * c - r)]
        d = [(a + 1) + s * (a - 1) * c + r, -s * 2 * ((a - 1) + s * (a + 1) * c),
             (a + 1) + s * (a - 1) * c - r]
    b, d = np.array(b), np.array(d)
    return np.concatenate([b / d[0], d / d[0]])[None, :]


def peak(x, f, q, gain, loop=False):
    return run_sos(_biquad("peak", f, q, gain), x, loop)


def lowshelf(x, f, gain, loop=False):
    return run_sos(_biquad("low", f, 0.7, gain), x, loop)


def highshelf(x, f, gain, loop=False):
    return run_sos(_biquad("high", f, 0.7, gain), x, loop)


# ---------------------------------------------------------------- struck and rubbed things

def ring(x, f, t60, phase=0.0):
    """One resonance: excite with x, rings at f and falls 60 dB in t60 seconds."""
    if f >= SR * 0.48 or f <= 0:
        return np.zeros_like(x)
    r = 10 ** (-3.0 / (t60 * SR))
    w = TAU * f / SR
    return lfilter([np.sin(phase), r * np.sin(w - phase)], [1, -2 * r * np.cos(w), r * r], x)


def bank(x, modes, n=None):
    """Sum of resonances. modes: rows of (freq, amp, t60)."""
    if n is not None and n > len(x):
        x = np.concatenate([x, np.zeros(n - len(x))])
    y = np.zeros(len(x))
    for f, a, t in modes:
        y += a * ring(x, f, t)
    return y


def bank_loop(x, modes, pre=2.0):
    p = min(len(x), secs(pre))
    return bank(np.concatenate([x[-p:], x]), modes)[p:]


def hit(ms, n=None, hard=1.0):
    """Contact pulse of a mallet or finger: short is bright, long is soft. Sum is 1.
    Little survives above 1500 / ms Hz, so 0.3 ms suits glass and 2 ms suits felt on wood."""
    k = max(3, secs(ms / 1000))
    p = np.sin(np.pi * (np.arange(k) + 0.5) / k) ** (2.0 / hard)
    p /= p.sum()
    if n is None:
        return p
    y = np.zeros(n)
    y[: min(k, n)] = p[:n]
    return y


def strike(n, modes, ms=2.0, rng=None, split=0.0, hard=1.0):
    """Strike a set of modes. split (in Hz per 1000 Hz) gives every mode a slightly
    detuned twin, which is what makes real bells and tubes shimmer."""
    x = hit(ms, n, hard)
    y = np.zeros(n)
    for f, a, t in modes:
        if split and rng is not None:
            d = split * f / 1000.0 * rng.uniform(0.5, 1.5) + rng.uniform(0.05, 0.25)
            m = rng.uniform(0.62, 0.85)
            y += a * m * ring(x, f - d / 2, t) + a * (1 - m) * ring(x, f + d / 2, t * rng.uniform(0.85, 1.1))
        else:
            y += a * ring(x, f, t)
    return y


def body_ir(rng, lo, hi, count, t60_lo, t60_hi, tilt=-6.0, length=0.25, cap=2.2):
    """Dense random resonances of a box or soundboard. Average gain between lo and hi is 1,
    and no single resonance may stick out by more than about `cap`."""
    n = secs(length)
    f = np.exp(rng.uniform(np.log(lo), np.log(hi), count))
    x = np.zeros(n)
    x[0] = 1
    y = np.zeros(n)
    for q in f:
        u = np.log(q / lo) / np.log(hi / lo)
        a = (q / lo) ** (tilt / 6.02) * rng.normal(0, 1)
        y += a * ring(x, q, np.exp(lerp(np.log(t60_lo), np.log(t60_hi), u)), rng.uniform(0, TAU))
    y = fade(y, 0, length * 0.3)
    m = 2 * n
    h = sfft.rfft(y, m)
    fr = sfft.rfftfreq(m, 1 / SR)
    band = (fr > lo) & (fr < hi)
    h /= np.sqrt(np.mean(np.abs(h[band]) ** 2))
    h /= np.sqrt(1 + (np.abs(h) / cap) ** 2)
    return fade(sfft.irfft(h, m)[:n], 0, length * 0.2)


def stick_slip(n, rng, rate, rough=0.15, soft_ms=0.25):
    """Friction pulses. `rate` is pulses per second (array or number); rough adds jitter."""
    rate = np.broadcast_to(np.asarray(rate, float), (n,))
    jit = 1 + rough * wander(n, rng, 60, 0.3)
    ph = np.cumsum(np.maximum(rate * jit, 0.5)) / SR
    k = np.flatnonzero(np.diff(np.floor(ph)) > 0)
    x = np.zeros(n)
    x[k] = rng.lognormal(0, 0.35, k.size)
    p = hit(soft_ms)
    d = np.concatenate([p, -0.6 * hit(soft_ms * 2.2)])
    return oaconvolve(x, d)[:n]


def pluck(f, n, rng, t60=3.0, bright=0.5, pick=0.17, damp=0.5, noise_amt=0.15):
    """Plucked string: a delay loop (Karplus-Strong) with exact tuning.
    bright 0..1 is the finger, pick is where along the string, damp 0..1 how fast the
    upper partials die."""
    s = 0.03 + 0.42 * damp                      # 3-tap loop filter, one sample of delay
    loop3 = np.array([s / 2, 1 - s, s / 2])
    # the loop filter also damps the fundamental a little: make up for it
    w = TAU * f / SR
    g = 10 ** (-3.0 / (f * t60)) / ((1 - s) + s * np.cos(w))
    period = SR / f - 1.0
    whole = int(np.floor(period)) - 1
    d = period - whole                          # 1..2: best range for the 4-point reader
    lag = np.array([
        -(d - 1) * (d - 2) * (d - 3) / 6, d * (d - 2) * (d - 3) / 2,
        -d * (d - 1) * (d - 3) / 2, d * (d - 1) * (d - 2) / 6])
    taps = np.convolve(loop3, lag) * min(g, 0.9998)
    a = np.zeros(whole + taps.size)
    a[0] = 1
    a[whole: whole + taps.size] -= taps
    # displacement of a plucked string leaves the bridge as a pulse of width pick*period
    p = int(round(SR / f))
    ex = np.zeros(n)
    w1 = max(2, int(round(p * pick)))
    ex[:w1] = 1.0
    ex[:p] -= ex[:p].mean()
    nz = rng.standard_normal(p)
    ex[:p] += noise_amt * (nz - nz.mean())
    fc = 500 * 2 ** (4.2 * bright)
    ex = lp(ex, fc, 1)
    ex = lp(ex, fc * 2.2, 1)
    if n * whole < 1.2e7:
        return lfilter([1.0], a, ex)
    # long strings: the same loop solved in one go in the frequency domain
    m = sfft.next_fast_len(int(2.2 * n), real=True)
    z = np.exp(-1j * TAU * np.arange(m // 2 + 1) / m)
    loop = np.zeros(z.size, complex)
    for c in taps[::-1]:
        loop = loop * z + c
    loop *= np.exp(-1j * TAU * whole * np.arange(m // 2 + 1) / m)
    return sfft.irfft(sfft.rfft(ex, m) / (1 - loop), m)[:n]


# ---------------------------------------------------------------- pitched tone sources

TABLE = 8192


def table(amps, phases=None):
    """One cycle from harmonic amplitudes (index 0 is the fundamental)."""
    amps = np.asarray(amps, float)
    s = np.zeros(TABLE // 2 + 1, complex)
    k = min(len(amps), TABLE // 2 - 1)
    ph = np.zeros(k) if phases is None else np.asarray(phases)[:k]
    s[1:k + 1] = -1j * amps[:k] * np.exp(1j * ph) * TABLE / 2
    w = sfft.irfft(s, TABLE)
    return np.append(w, w[0])


def phase_of(freq, start=0.0):
    p = np.cumsum(np.asarray(freq, float)) / SR
    return p - p[0] + start


def read(tab, ph):
    """Read a table() at the given phase (in cycles)."""
    p = ph - np.floor(ph)
    p *= TABLE
    i = p.astype(np.int32)
    p -= i
    t = tab.astype(np.float32)
    y = np.take(np.diff(t), i, mode="clip") * p.astype(np.float32)
    y += np.take(t, i, mode="clip")
    return y


class Partials:
    """sin(k * phase) for k = 1, 2, 3... by rotation, much cheaper than calling sin each time."""

    def __init__(self, ph):
        a = (TAU * (ph - np.floor(ph))).astype(np.float32)
        self.s1, self.c1 = np.sin(a), np.cos(a)
        self.s, self.c = np.zeros_like(a), np.ones_like(a)

    def next(self, offset=0.0):
        s = self.s * self.c1 + self.c * self.s1
        self.c = self.c * self.c1 - self.s * self.s1
        self.s = s
        if offset:
            return s * np.float32(np.cos(offset)) + self.c * np.float32(np.sin(offset))
        return s


def glottal_table(f0, open_q=0.6, tilt=0.0, top=16000.0):
    """Voice source: slope of a smooth glottal pulse, limited to the harmonics that fit.
    tilt in dB/octave above 1 kHz softens it further."""
    t = np.arange(TABLE) / TABLE
    te = open_q
    tp = te * 0.68
    g = np.where(t < tp, 0.5 * (1 - np.cos(np.pi * t / tp)),
                 np.where(t < te, np.cos(0.5 * np.pi * (t - tp) / (te - tp)), 0.0))
    s = sfft.rfft(np.gradient(g))
    k = np.arange(s.size)
    f = k * f0
    s[f > min(top, SR * 0.45)] = 0
    s *= np.where(f > 1000, (np.maximum(f, 1) / 1000.0) ** (tilt / 6.02), 1.0)
    s[0] = 0
    w = sfft.irfft(s, TABLE)
    w /= np.sqrt(np.mean(w ** 2))
    return np.append(w, w[0])


def formants(x, tracks, block=32, parallel=False):
    """Vocal tract. tracks: list of (freq, bandwidth, gain) where each is a number or a
    per-sample curve. Cascade by default (gain ignored), or parallel with gains."""
    n = len(x)
    starts = np.arange(0, n, block)
    mid = np.minimum(starts + block // 2, n - 1)
    out = np.zeros(n)
    y = x
    for j, (f, b, g) in enumerate(tracks):
        fc = np.broadcast_to(np.asarray(f, float), (n,))[mid]
        bw = np.broadcast_to(np.asarray(b, float), (n,))[mid]
        r = np.exp(-np.pi * bw / SR)
        c = -2 * r * np.cos(TAU * fc / SR)
        d = r * r
        if parallel:
            w = TAU * fc / SR                       # unity gain at the peak
            k = (1 - r) * np.sqrt(1 - 2 * r * np.cos(2 * w) + d)
        else:
            k = 1 + c + d                           # unity gain at 0 Hz
        src = x if parallel else y
        z = np.zeros(2)
        res = np.empty(n)
        for i, s0 in enumerate(starts):
            seg, z = lfilter([k[i], 0.0, 0.0], [1.0, c[i], d[i]], src[s0: s0 + block], zi=z)
            res[s0: s0 + block] = seg
        if parallel:
            out += res * (g if j % 2 == 0 else -g)      # alternate signs: no holes between formants
        else:
            y = res
    return out if parallel else y


# ---------------------------------------------------------------- grains, drops and bubbles

def events(rate, rng, n):
    """Random moments (sample positions) from an events-per-second number or curve."""
    rate = np.broadcast_to(np.asarray(rate, float), (n,))
    c = np.cumsum(np.maximum(rate, 0)) / SR
    k = rng.poisson(c[-1])
    return np.sort(np.interp(rng.uniform(0, c[-1], k), c, np.arange(n))).astype(int)


def scatter(n, times, amps, kernels, rng, loop=False, pick=None):
    """Drop small sounds at the given moments, choosing a kernel at random for each."""
    times = np.asarray(times, int)
    amps = np.broadcast_to(np.asarray(amps, float), times.shape)
    pick = rng.integers(0, len(kernels), times.size) if pick is None else np.asarray(pick)
    longest = max(len(k) for k in kernels)
    times = times % n if loop else np.clip(times, 0, n)
    out = np.zeros(n + longest)
    for t, a, i in zip(times.tolist(), amps.tolist(), pick.tolist()):
        k = kernels[i]
        out[t: t + len(k)] += a * k
    if loop:                                    # what rings past the end returns at the start
        tail = out[n:]
        for s in range(0, longest, n):
            part = tail[s: s + n]
            out[: len(part)] += part
    return out[:n]


def heavy(rng, count, tail=1.6, top=9.0):
    """How hard things break: nearly all softly, now and then one much harder. A smaller tail means wilder."""
    return np.minimum((1 - rng.random(count)) ** (-1.0 / tail), top)


def crumble(rng, n, rate, lo, hi, t60=(0.0012, 0.006), tone=0.3, tail=1.6, clump=0.8, pace=26.0, kinds=32, loop=False):
    """Dry matter giving way under weight: tiny breaks that come in clumps. rate is per second (number or curve)."""
    lump = np.exp(clump * wander(n, rng, pace, 0.3, loop=loop))
    full = np.broadcast_to(np.asarray(rate, float), (n,))
    e = events(full * lump / np.exp(0.5 * clump ** 2), rng, n)
    size = heavy(rng, e.size, tail) * (0.35 + 0.65 * np.sqrt(full[np.minimum(e, n - 1)] / max(full.max(), 1e-9)))
    return scatter(n, e, size, click_set(rng, lo, hi, kinds, t60, tone), rng, loop=loop)


def flutter(rng, n, rate, lo, hi, ticks=(3, 9), gap=(0.0012, 0.0045), t60=(0.0008, 0.0035), tone=0.3, tail=1.7, fall=2.2, kinds=48, loop=False):
    """Blades and leaves: each one speaks several times in a row with its own voice, softer every time."""
    b = events(rate, rng, n)
    if not b.size:
        return np.zeros(n)
    m = rng.integers(ticks[0], ticks[1] + 1, b.size)
    who = np.repeat(np.arange(b.size), m)
    first = np.repeat(np.cumsum(m) - m, m)
    k = np.arange(who.size) - first
    own = rng.uniform(gap[0], gap[1], b.size)[who] * rng.uniform(0.65, 1.35, who.size)
    c = np.cumsum(own)
    t = b[who] + (c - c[first]) * SR
    full = np.broadcast_to(np.asarray(rate, float), (n,))
    a = (heavy(rng, b.size, tail) * (0.2 + 0.8 * np.sqrt(full[np.minimum(b, n - 1)] / full.max())))[who] * np.exp(-fall * k / m[who]) * rng.uniform(0.55, 1.2, who.size)
    ok = np.ones(t.size, bool) if loop else t < n - 1
    kern = click_set(rng, lo, hi, kinds, t60, tone)
    voice = rng.integers(0, kinds, b.size)[who]
    return scatter(n, t[ok].astype(int), a[ok], kern, rng, loop=loop, pick=voice[ok])


def bubble(f, rng, rise=0.1, length=None):
    """A bubble in water: a short sine that falls away and often bends upward."""
    r = 3.26 / f                                # radius in metres for this pitch
    d = 0.13 / r + 0.0072 * r ** -1.5           # damping per second
    n = secs(length or min(0.35, 5.5 / d))
    t = tt(n)
    ph = TAU * f * (t + 0.5 * rise * d * t * t)
    y = np.sin(ph) * np.exp(-d * t)
    a = max(4, int(SR / f * 0.25))
    y[:a] *= smoothstep(np.arange(a) / a)
    return y


def bubble_set(rng, lo, hi, count, rise=(0.0, 0.25), tilt=-1.0):
    """Many bubbles between two pitches, smaller ones quieter by `tilt` powers of f."""
    f = np.exp(rng.uniform(np.log(lo), np.log(hi), count))
    return [bubble(q, rng, rng.uniform(*rise)) * (q / lo) ** tilt for q in f]


def click_set(rng, lo, hi, count, t60=(0.002, 0.012), tone=0.5):
    """Tiny knocks: each is a very short resonance with a breath of noise."""
    out = []
    for _ in range(count):
        f = np.exp(rng.uniform(np.log(lo), np.log(hi)))
        d = np.exp(rng.uniform(np.log(t60[0]), np.log(t60[1])))
        n = max(32, secs(d * 1.3))
        e = decay(n, d)
        s = np.sin(TAU * f * tt(n) + rng.uniform(0, TAU))
        w = bp(rng.standard_normal(n), f * 0.6, min(f * 1.7, 18000), 1)
        w /= max(rms(w), 1e-9)
        k = (tone * s + (1 - tone) * w * 0.7) * e
        a = min(8, n)
        k[:a] *= np.arange(a) / a
        out.append(k / np.sqrt(np.sum(k ** 2)) * rng.uniform(0.6, 1.2))
    return out


# ---------------------------------------------------------------- space

def pan(x, p):
    """Equal-power pan, -1 left to 1 right. p may be a curve."""
    a = (np.clip(p, -1, 1) + 1) * np.pi / 4
    return np.stack([x * np.cos(a), x * np.sin(a)], 1)


def place(x, p, loop=False):
    """Pan with level, a tiny time difference and head shadow, for headphones."""
    d = abs(p) * 0.00028 * SR
    far = lp(x, 9000 - 5200 * abs(p), 1, loop)
    i = int(d)
    if i:
        far = np.roll(far, i) if loop else np.concatenate([np.zeros(i), far[:-i]])
    a = (p + 1) * np.pi / 4
    left, right = (x, far) if p < 0 else (far, x)
    return np.stack([left * np.cos(a), right * np.sin(a)], 1)


def stereo_noise(n, rng, width=0.8, **kw):
    """Two related noises. width 0 is mono, 1 fully separate."""
    m = noise(n, rng, **kw)
    s = noise(n, rng, **kw)
    c, q = np.cos(width * np.pi / 4), np.sin(width * np.pi / 4)
    return np.stack([m * c + s * q, m * c - s * q], 1)


_IR = {}


def room(name, rt=(2.6, 2.2, 1.1), pre=0.018, build=0.03, lo=120.0, hi=9000.0, early=10,
         early_span=0.07, early_gain=0.5, width=0.95):
    """Impulse response of a space: a few early echoes, then dense noise whose highs fade
    faster than its lows. rt = seconds to -60 dB at 150 Hz, 1 kHz and 8 kHz."""
    key = (name, rt, pre, build, lo, hi, early, early_span, early_gain, width)
    if key in _IR:
        return _IR[key]
    rng = rng_for("room", name)
    n = secs(max(rt) * 1.05 + 0.05)
    x = stereo_noise(n, rng, width)
    lt = np.log([150.0, 1000.0, 8000.0])

    def g(t, f):
        r = np.exp(np.interp(np.log(np.maximum(f, 40)), lt, np.log(rt)))
        t = np.maximum(t, 0)
        return 10 ** (-3.0 * t / r) * highpass_curve(f, lo, 1.0) * lowpass_curve(f, hi, 1.0)

    x = tvf(x, g, 1024)
    x *= smoothstep(tt(n) / build)[:, None]
    x /= np.sqrt(np.sum(x ** 2) / 2)
    e = np.zeros((n, 2))
    for k in range(early):
        t = 0.007 + early_span * ((k + rng.uniform(0.2, 0.8)) / early) ** 1.2
        a = 0.8 ** k * rng.choice([-1, 1])
        p = rng.uniform(-0.9, 0.9)
        e[secs(t)] += a * np.array([np.cos((p + 1) * np.pi / 4), np.sin((p + 1) * np.pi / 4)])
    if early:
        e = lp(e, hi * 0.6, 1)
        e /= np.sqrt(np.sum(e ** 2) / 2)
    y = np.concatenate([np.zeros((secs(pre), 2)), x + early_gain * e])
    y = fade(y, 0, 0.05)
    y /= np.sqrt(np.sum(y ** 2) / 2)
    _IR[key] = y
    return y


def convolve(x, ir, loop=False):
    """Convolve mono or stereo x with a stereo (or mono) response."""
    if ir.ndim == 1 and x.ndim == 1:
        if loop:
            return sfft.irfft(sfft.rfft(x) * sfft.rfft(ir, len(x)), len(x))
        return oaconvolve(x, ir)
    if x.ndim == 1:
        x = np.stack([x, x], 1)
    if ir.ndim == 1:
        ir = np.stack([ir, ir], 1)
    if loop:
        n = len(x)
        if len(ir) > n:
            raise ValueError("reverb longer than loop")
        return sfft.irfft(sfft.rfft(x, axis=0) * sfft.rfft(ir, n, axis=0), n, axis=0)
    return np.stack([oaconvolve(x[:, c], ir[:, c]) for c in range(2)], 1)


def reverb(x, ir, wet=0.3, dry=1.0, loop=False, tail=True):
    """Mix in a space. Non-loops grow by the length of the tail."""
    w = convolve(x, ir, loop)
    d = x if x.ndim == 2 else np.stack([x, x], 1)
    if not loop:
        d = np.concatenate([d, np.zeros((len(w) - len(d), 2))])
    y = dry * d + wet * w
    return y if (tail or loop) else y[: len(x)]


def mono(x):
    return x.mean(1) if x.ndim == 2 else x


# ---------------------------------------------------------------- level

def warm(x, drive=1.0):
    """Gentle tape-like rounding of peaks."""
    return np.tanh(x * drive) / drive


def limit_gain(x, ceiling=0.88, look=0.004, loop=False):
    """The gain curve of a look-ahead limiter: dips smoothly around moments above the ceiling."""
    a = np.max(np.abs(x), 1) if x.ndim == 2 else np.abs(x)
    if a.max() <= ceiling:
        return np.ones(len(x))
    k = max(3, secs(look))
    mode = "wrap" if loop else "nearest"
    e = maximum_filter1d(a, 4 * k + 1, mode=mode)
    g = np.minimum(1.0, ceiling / np.maximum(e, 1e-9))
    g = gaussian_filter1d(g, k * 0.5, mode=mode, truncate=4.0)
    return g * min(1.0, ceiling / np.max(a * g))


def limit(x, ceiling=0.88, look=0.004, loop=False):
    """Turns loud moments down smoothly instead of clipping them."""
    g = limit_gain(x, ceiling, look, loop)
    return x * (g[:, None] if x.ndim == 2 else g)


_KW = np.array([
    [1.5308412300503478, -2.6509799951547297, 1.1690790799215869, 1.0, -1.6636551132560204, 0.7125954280732254],
    [1.0, -2.0, 1.0, 1.0, -1.9891696736297957, 0.9891990357870394]])


def lufs(x):
    """K-weighted loudness over the whole signal (no gating)."""
    y = sosfilt(_KW, x, axis=0)
    p = np.mean(y ** 2, axis=0)
    return float(-0.691 + 10 * np.log10(np.sum(p) + 1e-15))


def loud_rms(x, span=12.0, win=0.03):
    """RMS in dBFS over the loud part: frames within `span` dB of the loudest one."""
    a = np.mean(x ** 2, 1) if x.ndim == 2 else x ** 2
    k = min(max(8, secs(win)), len(a))
    c = np.cumsum(np.concatenate([[0], a]))
    e = (c[k:] - c[:-k]) / k
    e = e[:: max(1, k // 4)]
    top = e.max()
    return float(10 * np.log10(e[e >= top * 10 ** (-span / 10)].mean() + 1e-15))


def ear(x):
    """The signal as loudness meters weigh it: lows count less, everything above 2 kHz more."""
    return sosfilt(_KW, x, axis=0)


def shrillness(x):
    """Share of what the ear notices that lies between 2 and 5.5 kHz, 0..1."""
    y = ear(x)
    y = y.mean(1) if y.ndim == 2 else y
    p = np.abs(sfft.rfft(y, sfft.next_fast_len(len(y), real=True))) ** 2
    f = np.linspace(0, SR / 2, p.size)
    return float(p[(f > 2000) & (f < 5500)].sum() / max(p.sum(), 1e-18))


def loud_ear(x):
    """Loudness as heard: weighted, slow to notice very short things, and a little more for sounds that sit where the
    ear is sharpest."""
    y = ear(x)
    a = np.mean(y ** 2, 1) if y.ndim == 2 else y ** 2
    k = secs(0.125)
    c = np.cumsum(np.concatenate([[0], a, np.zeros(k)]))
    fast = 10 * np.log10((c[k:] - c[:-k]).max() / k + 1e-15)
    return float(min(fast, loud_rms(y))) + 2.5 * shrillness(x)


def tame(x, times=4.5):
    """Round off the few loudest grains, so that no leaf sounds like a spark."""
    k = times * max(rms(x), 1e-9)
    return k * np.tanh(x / k)


def even(x):
    """Scale so the loud part has RMS 1. Layers mixed after this keep their balance whatever the dice say."""
    return x * db(-loud_rms(x))


def trim(x, floor=-62.0, pre=0.001):
    """Cut silence from both ends, judged against the loudest moment."""
    a = np.max(np.abs(x), 1) if x.ndim == 2 else np.abs(x)
    a = maximum_filter1d(a, 65)
    ok = np.flatnonzero(a > a.max() * db(floor))
    return x[max(0, ok[0] - secs(pre)): ok[-1] + 1]


# ---------------------------------------------------------------- output

def write(path, x, dither=True):
    path.parent.mkdir(parents=True, exist_ok=True)
    y = x * 32767.0
    if dither:
        r = np.random.default_rng(7)
        y = y + r.random(y.shape) - r.random(y.shape)
    y = np.clip(np.round(y), -32768, 32767).astype("<i2")
    if not dither:
        y[0] = 0
        y[-1] = 0
    with wave.open(str(path), "wb") as w:
        w.setnchannels(1 if x.ndim == 1 else x.shape[1])
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(y.tobytes())
    return path


def load(path):
    with wave.open(str(path), "rb") as w:
        c, n = w.getnchannels(), w.getnframes()
        x = np.frombuffer(w.readframes(n), "<i2").astype(float) / 32768.0
    return x.reshape(-1, c) if c > 1 else x


def save_shot(group, name, x, level=-15.0, top=-1.5, fin=0.0015, fout=0.015, floor=-60.0,
              lowcut=28.0):
    """One-shot: high-pass, trim, fade, set loudness of the loud part as the ear hears it, tame peaks, write."""
    x = hp(np.asarray(x, float), lowcut, 2)
    x = trim(x, floor)
    x = fade(x, fin, min(fout, len(x) / SR * 0.4))
    x = x * db(level - loud_ear(x))
    x = limit(x, float(db(top)), 0.002)
    x = fade(x, 0.0005, 0.004)
    w = np.sin(np.pi * (np.arange(len(x)) + 0.5) / len(x)) ** 2          # short thumps lean to one side: centre them
    x = x - w * (x.mean() / w.mean())
    return write(OUT / group / f"{name}.wav", x, dither=False)


def save_loop(group, name, x, level=-26.0, top=-1.5, lowcut=22.0, by="rms", look=0.03):
    """Seamless loop: remove rumble on the circle, set loudness, tame peaks, write."""
    x = shape(np.asarray(x, float), lambda f: highpass_curve(f, lowcut, 3.0) * (f > 0), loop=True)
    now = to_db(rms(x)) if by == "rms" else lufs(x) + 2.5 * shrillness(x)
    x = x * db(level - now)
    x = limit(x, float(db(top)), look, loop=True)
    return write(OUT / group / f"{name}.wav", x)
