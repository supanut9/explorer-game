"""Previews and checks for the generated textures.

python3 tools/art/textures/preview.py grass_meadow rock_cliff      lit previews in tools/art/previews/Textures
python3 tools/art/textures/preview.py --verify                     wrap, size and channel checks for everything
"""
import os
import sys

import numpy as np
from PIL import Image

from swtex import OUT, PREV, blur, canvas, hexof, samp, to_lin, to_srgb

F = np.float32
SUN = np.array([-0.52, 0.50, 0.69], F)
SUN_C, SKY_C = np.array([1.06, 0.96, 0.80], F) * 1.02, np.array([0.50, 0.62, 0.80], F) * 0.62


def load(group, name):
    return np.asarray(Image.open(os.path.join(OUT, group, name + ".png")))


def find(name, suffix=""):
    for g in sorted(os.listdir(OUT)):
        if os.path.exists(os.path.join(OUT, g, name + suffix + ".png")):
            return g
    raise FileNotFoundError(name + suffix)


def shade(rgb8, n8, sun=SUN, spec=True, strength=1.0):
    """Simple sun + sky lighting in linear space. n8 holds normal XY, smoothness, occlusion."""
    c = to_lin(rgb8[..., :3].astype(F) / 255)
    n = n8.astype(F) / 255
    xy = (n[..., :2] * 2 - 1) * strength
    nz = np.sqrt(np.maximum(1 - (xy ** 2).sum(-1), 0.02))
    l = sun / np.linalg.norm(sun)
    d = np.maximum(xy[..., 0] * l[0] + xy[..., 1] * l[1] + nz * l[2], 0)
    ao = n[..., 3]
    out = c * (d[..., None] * SUN_C * (0.35 + 0.65 * ao[..., None]) + ao[..., None] * SKY_C * (0.75 + 0.25 * xy[..., 1:2]))
    if spec:
        h = l + np.array([0, 0, 1], F)
        h /= np.linalg.norm(h)
        s = n[..., 2]
        nh = np.maximum(xy[..., 0] * h[0] + xy[..., 1] * h[1] + nz * h[2], 0)
        p = 2 ** (1 + 9 * s)
        out = out + (nh ** p * s * s * 0.35 * ao * (d > 0))[..., None]
    return (np.clip(to_srgb(out), 0, 1) * 255 + 0.5).astype(np.uint8)


def out_path(name, folder=None):
    d = folder or PREV
    os.makedirs(d, exist_ok=True)
    return os.path.join(d, name + ".png")


def tiled(name, group=None, size=1400, folder=None):
    """2 x 2 tiles, lit."""
    g = group or find(name, "_a")
    im = shade(load(g, name + "_a"), load(g, name + "_n"))
    im = np.tile(im, (2, 2, 1))
    path = out_path(name, folder)
    Image.fromarray(im).resize((size, int(size * im.shape[0] / im.shape[1])), Image.LANCZOS).save(path)
    return path


def crop(name, x=0, y=0, w=700, h=700, zoom=2, folder=None, parts=("lit", "a", "n")):
    """Close look at a piece: lit, flat colour, normal map side by side."""
    g = find(name, "_a")
    a, n = load(g, name + "_a"), load(g, name + "_n")
    a, n = (np.roll(np.roll(v, -y, 0), -x, 1)[:h, :w] for v in (a, n))
    pics = {"lit": shade(a, n), "a": a[..., :3], "n": np.dstack([n[..., 0], n[..., 1], np.full(n.shape[:2], 255, np.uint8)]),
            "h": np.repeat(a[..., 3:4], 3, 2), "ao": np.repeat(n[..., 3:4], 3, 2), "s": np.repeat(n[..., 2:3], 3, 2)}
    im = np.concatenate([pics[p] for p in parts], 1)
    path = out_path(name + "_crop", folder)
    Image.fromarray(im).resize((int(im.shape[1] * zoom), int(im.shape[0] * zoom)), Image.LANCZOS).save(path)
    return path


def ground(name, metres=4.0, folder=None, wall=False, w=1280, h=640, height=2.4, pitch=-11, fov=52, tint=None):
    """What the player sees: the texture on a plane (or a wall) in perspective, tiled every `metres`."""
    g = find(name, "_a")
    lit = to_lin(shade(load(g, name + "_a"), load(g, name + "_n")).astype(F) / 255)
    mips = [lit]
    while mips[-1].shape[0] > 4:
        m = mips[-1]
        mips.append((m[0::2, 0::2] + m[1::2, 0::2] + m[0::2, 1::2] + m[1::2, 1::2]) / 4)
    ss = 2
    x = (np.arange(w * ss) + 0.5) / ss - w / 2
    y = h / 2 - (np.arange(h * ss) + 0.5) / ss
    f = h / 2 / np.tan(np.radians(fov / 2))
    X, Y = np.meshgrid(x / f, y / f)
    p = np.radians(pitch)
    dy, dz = Y * np.cos(p) + np.sin(p), np.cos(p) - Y * np.sin(p)
    if wall:
        t = 9.0 / np.maximum(dz + 0.35 * X, 1e-3)
        u, v = X * t * 1.06, height + dy * t
        ok, dist = np.ones_like(u, bool), t
    else:
        t = height / np.maximum(-dy, 1e-5)
        ok = dy < -0.004
        u, v = X * t, dz * t
        dist = t
    u, v = u / metres, v / metres
    px = np.maximum(np.maximum(np.abs(np.gradient(u, axis=1)), np.abs(np.gradient(v, axis=0)) * 0.45), np.abs(np.gradient(u, axis=0)))
    lod = np.clip(np.log2(np.maximum(px * lit.shape[0], 1e-6)), 0, len(mips) - 1)
    out = np.zeros(u.shape + (3,), F)
    for i, m in enumerate(mips):
        sel = ok & (np.floor(lod).astype(int) == i)
        if not sel.any():
            continue
        n = m.shape[0]
        su, sv = u[sel] * n - 0.5, -v[sel] * n - 0.5
        a0, b0 = np.floor(su).astype(int), np.floor(sv).astype(int)
        fu, fv = (su - a0)[:, None], (sv - b0)[:, None]
        g0 = m[b0 % n, a0 % n] * (1 - fu) + m[b0 % n, (a0 + 1) % n] * fu
        g1 = m[(b0 + 1) % n, a0 % n] * (1 - fu) + m[(b0 + 1) % n, (a0 + 1) % n] * fu
        out[sel] = g0 * (1 - fv) + g1 * fv
    sky = np.array([0.50, 0.70, 0.90], F)
    fog = np.clip((dist - 25) / 160, 0, 0.75)[..., None]
    out = np.where(ok[..., None], out * (1 - fog) + sky * fog, sky)
    im = to_srgb(out.reshape(h, ss, w, ss, 3).mean((1, 3)))
    path = out_path(name + ("_wall" if wall else "_ground"), folder)
    Image.fromarray((np.clip(im, 0, 1) * 255).astype(np.uint8)).save(path)
    return path


def over(name, group=None, size=700, folder=None, tint="#8DB24A", tint2="#FFFFFF"):
    """Foliage over dark green and light sky; the left pair is tinted the way the engine will do it."""
    g = group or find(name, "_a")
    a = load(g, name + "_a").astype(F) / 255
    has_n = os.path.exists(os.path.join(OUT, g, name + "_n.png"))
    n = load(g, name + "_n") if has_n else None
    al = a[..., 3:4]
    base = a[..., :3]
    lit = shade((base * 255).astype(np.uint8), n) / 255.0 if has_n else base
    sel = al[..., 0] > 0.5
    mean = to_lin(base[sel]).mean(0)
    tinted = base
    if tint:
        tl = to_lin(np.array([int(tint[i:i + 2], 16) / 255 for i in (1, 3, 5)], F))
        tinted = to_srgb(np.clip(to_lin(base) / mean.mean() * tl, 0, 1))
    if has_n:
        tinted = shade((np.clip(tinted, 0, 1) * 255).astype(np.uint8), n) / 255.0
    dark, sky = np.array([0.10, 0.19, 0.12], F), np.array([0.74, 0.87, 0.97], F)
    row1 = np.concatenate([base * al + dark * (1 - al), lit * al + sky * (1 - al)], 1)
    row2 = np.concatenate([tinted * al + dark * (1 - al), tinted * al + sky * (1 - al)], 1)
    im = np.concatenate([row1, row2], 1 if a.shape[0] > a.shape[1] else 0)
    im = Image.fromarray((np.clip(im, 0, 1) * 255).astype(np.uint8))
    k = 2 * size / im.width
    path = out_path(name, folder)
    im.resize((int(im.width * k), int(im.height * k)), Image.LANCZOS).save(path)
    return path


def sheet(paths, cols, cell, path, bg=(30, 34, 40)):
    ims = [Image.open(p).convert("RGB") for p in paths]
    rows = -(-len(ims) // cols)
    im = Image.new("RGB", (cols * cell, rows * cell), bg)
    for i, p in enumerate(ims):
        p.thumbnail((cell - 6, cell - 6), Image.LANCZOS)
        im.paste(p, ((i % cols) * cell + 3, (i // cols) * cell + 3))
    im.save(path)
    return path


def seam(a):
    """How much worse the step across the border is than an ordinary step inside (1.0 = the same)."""
    a = a.astype(F)
    if a.ndim == 2:
        a = a[..., None]
    row = np.abs(np.diff(a, axis=0)).mean((1, 2))
    col = np.abs(np.diff(a, axis=1)).mean((0, 2))
    r, c = np.abs(a[0] - a[-1]).mean(), np.abs(a[:, 0] - a[:, -1]).mean()
    near_r, near_c = np.r_[row[:24], row[-24:]], np.r_[col[:24], col[-24:]]
    return max(r / max(near_r.max(), 0.4), c / max(near_c.max(), 0.4)), max(r / max(row.mean(), 0.4), c / max(col.mean(), 0.4))


def mean_hex(rgb8):
    return hexof(to_lin(rgb8[..., :3].astype(F) / 255).reshape(-1, 3).mean(0))


if __name__ == "__main__":
    args = sys.argv[1:]
    if args and args[0] == "--verify":
        import verify
        verify.main(args[1:])
    else:
        for nm in args:
            grp = find(nm, "_a")
            print(over(nm) if grp == "Foliage" else tiled(nm))
