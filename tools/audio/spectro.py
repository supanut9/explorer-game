"""Spectrogram pictures for checking sounds by eye (no plotting library needed)."""
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import fft as sfft

from swaudio import OUT, PREVIEW, SR, load, to_db

_STOPS = np.array([(0, 0, 4), (28, 16, 68), (79, 18, 123), (129, 37, 129), (181, 54, 122),
                   (229, 80, 100), (251, 135, 97), (254, 194, 135), (252, 253, 191)], float)


def colour(v):
    v = np.clip(v, 0, 1) * (len(_STOPS) - 1)
    i = np.minimum(v.astype(int), len(_STOPS) - 2)
    f = (v - i)[..., None]
    return (_STOPS[i] * (1 - f) + _STOPS[i + 1] * f).astype(np.uint8)


def spectrogram(x, cols, win):
    pad = np.concatenate([np.zeros(win // 2), x, np.zeros(win)])
    pos = np.linspace(0, len(x) - 1, cols).astype(int)
    w = np.hanning(win)
    s = sfft.rfft(pad[pos[:, None] + np.arange(win)[None, :]] * w, axis=1)
    return np.abs(s) / (w.sum() / 2)


def panel(x, title="", w=1500, h=420, lo=30.0, hi=20000.0, span=75.0, log=True, win=None, top=None):
    """One picture: waveform strip on top, spectrogram below."""
    ch = x.ndim == 2
    m = x.mean(1) if ch else x
    left, strip, foot = 52, 54, 18
    cols, rows = w - left - 6, h - strip - foot - 16
    win = win or (4096 if len(m) > 4 * SR else 2048 if len(m) > SR else 1024)
    s = spectrogram(m, cols, win)
    if log:
        fq = lo * (hi / lo) ** (np.arange(rows)[::-1] / (rows - 1))
    else:
        fq = lo + (hi - lo) * np.arange(rows)[::-1] / (rows - 1)
    b = fq * win / SR
    i = np.minimum(b.astype(int), s.shape[1] - 2)
    # bands wider than one bin take the largest value so thin partials stay visible
    img = s[:, i] * (1 - (b - i)) + s[:, i + 1] * (b - i)
    edge = np.append(b, b[-1])
    for r in range(rows):
        a, z = int(np.floor(edge[r + 1])), int(np.ceil(edge[r]))
        if z - a > 2:
            img[:, r] = s[:, a:z].max(1)
    d = to_db(img)
    t = d.max() if top is None else top
    pic = Image.new("RGB", (w, h), (18, 18, 22))
    pic.paste(Image.fromarray(colour((d.T - (t - span)) / span)), (left, strip + 16))
    dr = ImageDraw.Draw(pic)
    font = ImageFont.load_default(12)
    dr.text((6, 2), f"{title}   {len(m) / SR:.2f}s  peak {to_db(np.abs(x).max()):.1f}  "
                    f"rms {to_db(np.sqrt(np.mean(x ** 2))):.1f} dBFS  top {t:.0f} dB", fill=(235, 235, 235), font=font)
    seg = np.linspace(0, len(m), cols + 1).astype(int)
    mid = 16 + strip // 2
    k = strip / 2 / max(np.abs(m).max(), 1e-9)
    for c in range(cols):
        part = m[seg[c]: max(seg[c + 1], seg[c] + 1)]
        dr.line([(left + c, mid - part.max() * k), (left + c, mid - part.min() * k)], fill=(120, 200, 190))
    for f in (50, 100, 200, 500, 1000, 2000, 5000, 10000):
        if lo < f < hi:
            y = np.log(hi / f) / np.log(hi / lo) if log else (hi - f) / (hi - lo)
            y = strip + 16 + y * (rows - 1)
            dr.line([(left - 5, y), (left, y)], fill=(200, 200, 200))
            dr.text((4, y - 7), f"{f if f < 1000 else str(f // 1000) + 'k'}", fill=(190, 190, 190), font=font)
    total = len(m) / SR
    step = next(q for q in (0.02, 0.05, 0.1, 0.2, 0.5, 1, 2, 5, 10, 20) if total / q <= 16)
    for q in np.arange(0, total + 1e-9, step):
        xx = left + q / total * cols
        dr.line([(xx, h - foot), (xx, h - foot + 4)], fill=(200, 200, 200))
        dr.text((xx + 2, h - foot + 1), f"{q:.2f}".rstrip("0").rstrip(".") or "0", fill=(190, 190, 190), font=font)
    return pic


def stack(pics):
    w = max(p.width for p in pics)
    out = Image.new("RGB", (w, sum(p.height for p in pics) + 4 * (len(pics) - 1)), (60, 60, 66))
    y = 0
    for p in pics:
        out.paste(p, (0, y))
        y += p.height + 4
    return out


def grid(pics, cols):
    rows = [pics[i: i + cols] for i in range(0, len(pics), cols)]
    w, h = max(p.width for p in pics), max(p.height for p in pics)
    out = Image.new("RGB", (cols * (w + 4) - 4, len(rows) * (h + 4) - 4), (60, 60, 66))
    for r, row in enumerate(rows):
        for c, p in enumerate(row):
            out.paste(p, (c * (w + 4), r * (h + 4)))
    return out


def save(pic, name):
    PREVIEW.mkdir(parents=True, exist_ok=True)
    path = PREVIEW / f"{name}.png"
    pic.convert("RGB").quantize(160, method=2, dither=0).save(path, optimize=True)        # a small palette keeps the files light
    return path


if __name__ == "__main__":
    # python3 spectro.py <picture name> <columns> Group/name [Group/name ...]
    name, cols, files = sys.argv[1], int(sys.argv[2]), sys.argv[3:]
    wide = 1500 // cols
    pics = [panel(load(OUT / f"{f}.wav"), f, w=wide, h=420 if cols == 1 else 300) for f in files]
    print(save(grid(pics, cols), name))
