"""Leaf shapes as pure functions of (u along the midrib 0..1, v sideways in leaf lengths).

The same function decides which pixels belong to a leaf while stamping and later paints veins, folds and rims, so
every leaf can have its own lobes, lean and asymmetry instead of being a copy of one picture.
"""
import numpy as np

from swtex import F, arc_local, shapes, smooth

# width: half width in leaf lengths; belly: where the widest point sits; blunt: roundness of the outline;
# veins: side veins per half; lean: how far they sweep forward; lobe: depth of oak-like bays; saw: tooth size and count
PINNATE = {
    "oak":    dict(width=0.34, belly=0.60, blunt=0.62, veins=4.6, lean=0.24, lobe=0.54, saw=(0, 1), wave=0.03),
    "beech":  dict(width=0.30, belly=0.47, blunt=0.80, veins=8.0, lean=0.27, lobe=0.0, saw=(0.02, 9), wave=0.035),
    "birch":  dict(width=0.36, belly=0.34, blunt=0.98, veins=6.0, lean=0.30, lobe=0.0, saw=(0.13, 15), wave=0.02),
    "cherry": dict(width=0.27, belly=0.50, blunt=0.88, veins=7.0, lean=0.27, lobe=0.0, saw=(0.06, 22), wave=0.02),
    "bush":   dict(width=0.30, belly=0.55, blunt=0.70, veins=5.0, lean=0.26, lobe=0.0, saw=(0, 1), wave=0.015),
    "giant":  dict(width=0.43, belly=0.40, blunt=0.72, veins=6.0, lean=0.33, lobe=0.0, saw=(0.0, 1), wave=0.05),
    "fern":   dict(width=0.060, belly=0.24, blunt=0.55, veins=13.0, lean=0.045, lobe=0.60, saw=(0, 1), wave=0.02),
    "blade":  dict(width=0.075, belly=0.34, blunt=0.70, veins=3.2, lean=0.50, lobe=0.0, saw=(0, 1), wave=0.02),
    "lance":  dict(width=0.13, belly=0.42, blunt=0.85, veins=9.0, lean=0.20, lobe=0.0, saw=(0, 1), wave=0.02),
}
# palmate leaves: hub position on u, lobes as (angle, length, half width), outline of one lobe
PALMATE = {
    "maple": dict(hub=0.16, lobes=((0.0, 0.84, 0.215), (0.88, 0.72, 0.200), (1.82, 0.44, 0.185)),
                  prof=((0, .50), (.20, .74), (.40, .88), (.545, 1.12), (.60, .62), (.76, .70), (.80, .34), (.92, .16), (1.0, 0.0))),
    "ivy":   dict(hub=0.20, lobes=((0.0, 0.80, 0.235), (0.95, 0.62, 0.220), (1.95, 0.38, 0.215)),
                  prof=((0, .90), (.22, .98), (.42, 1.0), (.60, .84), (.78, .50), (.91, .20), (1.0, 0.0))),
}
KINDS = list(PINNATE) + list(PALMATE)


def dice(r, n):
    """Per-leaf variation shared by the stamping and the painting pass."""
    return dict(l_asym=r.normal(0, 0.05, n), l_ph=r.random(n), l_n=r.normal(0, 0.35, n), l_dep=r.normal(0, 0.12, n), l_wd=np.exp(r.normal(0, 0.09, n)))


def field(kind, u, v, p):
    """p: dict of per-leaf dice, broadcastable to u. Returns q (1 on the outline), rib, vein, bulge and side.
    rib and vein are 0..1 line masks; bulge is 1 on the pillows between side veins, 0 in the vein valleys."""
    if kind in PINNATE:
        k = PINNATE[kind]
        side = np.where(v >= 0, F(1), F(-1))
        av = np.abs(v)
        W = k["width"] * p["l_wd"] * (1 + side * p["l_asym"])
        uu = np.clip(u, 0, 1)
        a = np.log(0.5) / np.log(k["belly"])
        env = np.maximum(np.sin(np.pi * uu ** F(a)), 0) ** F(k["blunt"])
        lat = av / np.maximum(W, 1e-3)
        n = k["veins"] + p["l_n"] * (k["veins"] > 3)
        u0 = u - k["lean"] * np.minimum(lat, 1.3) ** 1.2 * (0.55 + 0.45 * uu)
        ph = u0 * n + np.where(side > 0, F(0.5), F(0)) + p["l_ph"] * 0.35
        fr = ph - np.floor(ph)
        w = env
        if k["lobe"]:
            dep = np.clip(k["lobe"] + p["l_dep"], 0.2, 0.68) * smooth(0.04, 0.22, uu) * (1 - 0.55 * smooth(0.82, 1.0, uu))
            w = w * (1 - dep * (1 - (0.5 - 0.5 * np.cos(2 * np.pi * fr)) ** 0.42))
        amp, cnt = k["saw"]
        if amp:
            tooth = uu * cnt + p["l_ph"]
            w = w * (1 + amp * ((tooth - np.floor(tooth)) - 0.6))
        w = w * (1 + k["wave"] * np.sin(uu * 17 + p["l_ph"] * 6.28 + side * 1.3))
        q = np.where((u > 0) & (u < 1), lat / np.maximum(w, 1e-4), F(9))
        fd = np.abs(fr - 0.5)
        thin = 0.010 + 0.016 * (1 - uu)
        rib = np.exp(-(av / thin) ** 2)
        vein = np.exp(-(fd / n / 0.0085) ** 2) * (1 - 0.45 * np.minimum(lat / np.maximum(w, 1e-3), 1)) * smooth(0.02, 0.1, uu)
        bulge = 1 - np.exp(-(fd / 0.17) ** 2)
        return dict(q=q.astype(F), rib=rib, vein=vein, bulge=bulge, side=side, env=env)
    k = PALMATE[kind]
    xs = np.array([x for x, _ in k["prof"]], F)
    ys = np.array([y for _, y in k["prof"]], F)
    x, y = u - k["hub"], v / p["l_wd"]
    best, rib, bulge, side, vein = None, 0, None, None, None
    for j, (ang, L, wd) in enumerate(k["lobes"]):
        for sg in ((1,) if j == 0 else (1, -1)):
            a = sg * (ang + 0.5 * p["l_asym"] * (1 if sg > 0 else -1) * (j > 0))
            LL = L * (1 + 0.6 * p["l_asym"] * sg * (j > 0))
            c, s = np.cos(a), np.sin(a)
            al, ac = (x * c + y * s) / LL, (-x * s + y * c)
            prof = np.interp(np.clip(al, 0, 1), xs, ys).astype(F) * wd
            q = np.where((al > -0.12) & (al < 1), np.abs(ac) / np.maximum(prof, 1e-4), F(9))
            line = np.exp(-(ac / (0.009 + 0.012 * (1 - np.clip(al, 0, 1)))) ** 2) * ((al > 0) & (al < 0.97))
            # side veins inside the lobe
            f2 = al * 5 - np.abs(ac) / wd * 1.4 + p["l_ph"] + (ac > 0) * 0.5
            f2 = np.abs(f2 - np.floor(f2) - 0.5)
            sv = np.exp(-(f2 / 0.07) ** 2) * (al > 0.12)
            sd, bg = np.where(ac >= 0, F(1), F(-1)), 1 - np.exp(-(f2 / 0.2) ** 2)
            if best is None:
                best, vein, bulge, side = q, sv, bg, sd
            else:
                m = q < best
                best, vein, bulge, side = np.where(m, q, best), np.where(m, sv, vein), np.where(m, bg, bulge), np.where(m, sd, side)
            rib = np.maximum(rib, line)
    return dict(q=best.astype(F), rib=rib, vein=vein * 0.8, bulge=bulge, side=side, env=np.float32(1))


def stamp(b, kind, x, y, ang, size, z, r, bend=0.0, roll=None, fold=0.0, curl=0.0, lift=0.0, thick=0.03, stalk=0.10, stalk_w=0.016, broad=1.0, **attrs):
    """Stamp leaves whose stalk joins the blade at (x, y) and which point along ang.
    z decides who lies on top (whole leaves, no cutting through each other) and is the resting height in final pixels.
    bend: radians of sideways curve, roll: 0..1 how far the leaf is turned edge-on, fold: V fold along the midrib,
    curl: rims up (+) or down (-), lift: rise from base to tip, broad: width factor. Call relief() afterwards for the real surface."""
    n = len(x)
    x, y, ang, size, z, bend, fold, curl, lift, thick = (np.broadcast_to(np.asarray(v, F), (n,)) for v in (x, y, ang, size, z, bend, fold, curl, lift, thick))
    roll = np.zeros(n, F) if roll is None else np.broadcast_to(np.asarray(roll, F), (n,))
    p = {k: v.astype(F) for k, v in dice(r, n).items()}
    broad = np.broadcast_to(np.asarray(broad, F), (n,))
    p["l_wd"] = p["l_wd"] * broad
    ca, sa = np.cos(ang), np.sin(ang)
    cx, cy = x + ca * size * 0.5, y + sa * size * 0.5
    wide = PINNATE[kind]["width"] * 1.35 if kind in PINNATE else 0.86
    back = -max(stalk, 0.0) if kind in PINNATE else -max(stalk, 0.30)

    def local(i, dx, dy):
        a, t = arc_local(dx * ca[i] + dy * sa[i] + size[i] * 0.5, -dx * sa[i] + dy * ca[i], bend[i] / size[i])
        u, v = a / size[i], t / (size[i] * (1 - 0.72 * roll[i]))
        return (u > back) & (u < 1.0) & (np.abs(v) < wide * np.maximum(broad[i], 1)), u, v

    def inside(i, u, v):
        ok = field(kind, u, v, {k: q[i] for k, q in p.items()})["q"] < 1
        if stalk:
            ok |= (u > -stalk) & (u <= 0.05) & (np.abs(v) < stalk_w)
        return np.where(ok, z[i], -np.inf)
    reach = np.hypot(0.5 + max(-back - 0.5, 0) + 0.02, min(wide * max(float(broad.max()), 1.0), 0.62)) if kind in PINNATE else 0.84
    return shapes(b, cx, cy, size * reach, local, inside, ang=ang, bend=bend, roll=roll, size=size, fold=fold, curl=curl, lift=lift, thick=thick, **p, **attrs)


def paint_field(b, kinds):
    """Evaluate the leaf functions for the winning stamps. kinds: {tag value: kind name}, or one kind for everything.
    Returns full-size maps q, rib, vein, bulge, side (q = 9 where there is no leaf)."""
    keys = ("l_asym", "l_ph", "l_n", "l_dep", "l_wd")
    out = {k: np.full(b._id.shape, 9 if k == "q" else 0, F) for k in ("q", "rib", "vein", "bulge", "side")}
    dice_ = {k: np.append(np.concatenate(b.attr[k]), F(1)) for k in keys}
    tag = b.at("tag", -1).ravel() if isinstance(kinds, dict) else None
    for t, kind in (kinds.items() if tag is not None else ((None, kinds),)):
        i = np.nonzero(b._id >= 0 if t is None else tag == t)[0]
        ids = b._id[i]
        f = field(kind, b._s[i], b._t[i], {k: v[ids] for k, v in dice_.items()})
        for k in out:
            out[k][i] = f[k]
    return {k: v.reshape(b.id.shape) for k, v in out.items()}


def relief(b, f):
    """Height of the leaf surface above its resting height, in final pixels."""
    q = np.minimum(f["q"], 1)
    s, t = b.s, np.abs(b.t)
    return b.at("size") * (b.at("fold") * t + b.at("curl") * q ** 2 * 0.12 + b.at("thick") * (f["bulge"] * 0.5 - f["rib"] * 0.9 - f["vein"] * 0.35 + 0.6 * (1 - q ** 4))) \
        + b.at("lift") * np.sin(np.clip(s, 0, 1) * 1.8)
