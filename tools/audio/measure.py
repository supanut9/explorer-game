"""One table of every sound, for judging by numbers what nobody has listened to yet.

    python3 measure.py                        everything
    python3 measure.py Sfx 'foot_*'           groups, names or patterns
    python3 measure.py --against <folder>     the same files in another Assets/Audio, side by side
    python3 measure.py --takes                how much the takes of one sound differ

Columns: seconds, peak, LUFS, loudest 0.4 s (LUFS), loudest third-octave band (Hz), share of the K-weighted energy in
six bands (percent), how far the strongest partial between 2 and 5 kHz sticks out of its surroundings (dB, a whistle
is over 20), movement (dB, spread of the loudness from one 50 ms to the next), attack (ms) and the time to fall 20 dB (ms),
left-right correlation, and the longest pause (s).
"""
import fnmatch
import sys
from pathlib import Path

import numpy as np
from scipy.ndimage import median_filter
from scipy.signal import sosfilt

from swaudio import _KW, OUT, SR, load, to_db

BANDS = [(20, 90), (90, 250), (250, 800), (800, 2000), (2000, 5000), (5000, 20000)]
HEAD = ["sec", "peak", "lufs", "max", "top Hz", "<90", "<250", "<800", "<2k", "<5k", ">5k", "whistle", "move", "att", "fall", "corr", "pause"]


def frames(p, k, hop):
    c = np.cumsum(np.concatenate([[0], p]))
    i = np.arange(0, max(1, len(p) - k + 1), hop)
    return (c[np.minimum(i + k, len(p))] - c[i]) / k


def measure(x):
    m = x if x.ndim == 2 else x[:, None]
    n = len(m)
    y = sosfilt(_KW, m, axis=0)
    p = np.sum(y ** 2, 1)
    total = -0.691 + 10 * np.log10(p.mean() + 1e-15)
    k = min(n, int(.4 * SR))
    top = -0.691 + 10 * np.log10(frames(p, k, max(1, k // 8)).max() + 1e-15)
    w = min(8192, 2 ** int(np.log2(max(n, 256))))
    pad = np.concatenate([y, np.zeros((w, y.shape[1]))])
    at = np.arange(0, max(1, n - w // 2), w // 2)
    s = sum((np.abs(np.fft.rfft(pad[at[:, None] + np.arange(w), c] * np.hanning(w), axis=1)) ** 2).sum(0) for c in range(y.shape[1]))
    f = np.fft.rfftfreq(w, 1 / SR)
    share = [100 * s[(f >= a) & (f < b)].sum() / s.sum() for a, b in BANDS]
    e = 25 * 2 ** (np.arange(30) / 3)
    third = [s[(f >= a) & (f < a * 2 ** (1 / 3))].sum() for a in e]
    q = (f > 2000) & (f < 5000)
    d = 10 * np.log10(s + 1e-18)
    whistle = float((d - median_filter(d, max(9, int(500 / (SR / w)) | 1)))[q].max()) if share[4] > 1 else 0.0
    h = frames(np.mean(m ** 2, 1), int(.05 * SR), int(.025 * SR))
    live = to_db(np.sqrt(h) + 1e-9)
    live = live[live > live.max() - 40]
    a = np.sqrt(frames(np.mean(m ** 2, 1), 132, 44))
    i = int(a.argmax())
    rise = np.flatnonzero(a[: i + 1] < .1 * a[i])
    fall = np.flatnonzero(a[i:] < .1 * a[i])
    quiet = np.sqrt(frames(np.mean(m ** 2, 1), 441, 441)) < 10 ** (-52 / 20) * a.max()
    run = best = 0
    for v in quiet:
        run = run + 1 if v else 0
        best = max(best, run)
    corr = float(np.corrcoef(m[:, 0], m[:, 1])[0, 1]) if m.shape[1] == 2 else 1.0
    return [n / SR, float(to_db(np.abs(m).max())), float(total), float(top), float(e[int(np.argmax(third))] * 2 ** (1 / 6)), *share, whistle, float(live.std()),
            1000 * (i - (rise[-1] if rise.size else 0)) * 44 / SR, 1000 * (fall[0] if fall.size else len(a) - i) * 44 / SR, corr, best * .01]


def row(name, v):
    return (f"{name:22s} {v[0]:6.2f} {v[1]:6.1f} {v[2]:6.1f} {v[3]:6.1f} {v[4]:7.0f} " + " ".join(f"{q:4.0f}" for q in v[5:11])
            + f" {v[11]:8.1f} {v[12]:5.1f} {v[13]:5.0f} {v[14]:5.0f} {v[15]:5.2f} {v[16]:5.2f}")


def picture(x):
    """Loudness in 24 bands over 24 moments, in dB below the loudest: what a take looks like from far away."""
    m = x.mean(1) if x.ndim == 2 else x
    w = 512
    at = np.linspace(0, max(1, len(m) - w), 24).astype(int)
    s = np.abs(np.fft.rfft(np.concatenate([m, np.zeros(w)])[at[:, None] + np.arange(w)] * np.hanning(w), axis=1)) ** 2
    f = np.fft.rfftfreq(w, 1 / SR)
    e = 90 * 2 ** (np.arange(25) * .31)
    b = np.stack([s[:, (f >= a) & (f < max(z, a + 90))].mean(1) for a, z in zip(e[:-1], e[1:])], 1)
    d = 10 * np.log10(b + 1e-12)
    return np.maximum(d - d.max(), -45)


def chosen(args):
    for g in ("Music", "Ambience", "Sfx", "Creatures", "Voice"):
        names = sorted((p.stem for p in (OUT / g).glob("*.wav")), key=lambda q: (q.rstrip("0123456789"), len(q), q))
        yield g, [n for n in names if not args or g in args or any(fnmatch.fnmatch(n, a) for a in args)]


def main(args):
    other = None
    if "--against" in args:
        i = args.index("--against")
        other = Path(args[i + 1])
        del args[i: i + 2]
    takes = "--takes" in args
    args = [a for a in args if a != "--takes"]
    print(f"{'':22s} " + " ".join(f"{h:>{w}s}" for h, w in zip(HEAD, (6, 6, 6, 6, 7, 4, 4, 4, 4, 4, 4, 8, 5, 5, 5, 5, 5))))
    for g, names in chosen(args):
        if takes:
            stems = {}
            for n in names:
                stems.setdefault(n.rsplit("_", 1)[0], []).append(n)
            for s, q in stems.items():
                if len(q) > 1:
                    p = [picture(load(OUT / g / f"{n}.wav")) for n in q]
                    d = [np.abs(a - b).mean() for i, a in enumerate(p) for b in p[i + 1:]]
                    print(f"{s:22s} {len(q)} takes differ by {np.mean(d):.1f} dB (closest pair {np.min(d):.1f})")
            continue
        if names:
            print(f"-- {g}")
        for n in names:
            if other and (other / g / f"{n}.wav").exists():
                print(row(n + " was", measure(load(other / g / f"{n}.wav"))))
            print(row(n, measure(load(OUT / g / f"{n}.wav"))))


if __name__ == "__main__":
    main(sys.argv[1:])
