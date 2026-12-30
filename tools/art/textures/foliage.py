"""Leaf cards: RGBA colour with clean alpha plus a matching normal map.

How the models use them (trees.py): crown cards turn to any roll angle, so clusters are balanced round their centre and the
painted light is mostly "upper leaves light, deeper leaves dark" with only a hint of sky from above. needles_pine runs from
its root at U = 0 to the tip at U = 1. Fronds run from the root at the bottom to the tip at the top.
Colours stay pale and close to grey: the engine multiplies them with the tree's own leaf colour.
"""
import numpy as np

import leaves
import swtex as T
from swtex import F, TAU, Buf, arc_spines, blur, canvas, hx, lerp, normal, occlusion, paint, ramp, rng, sat, shift, smooth, streaks

GROUP = "Foliage"
PALE = [(0.0, "#4F5B41"), (0.25, "#7D8A64"), (0.5, "#A9B589"), (0.75, "#CFD8AF"), (1.0, "#F0F4DA")]
TWIG = [(0.0, "#5B5142"), (0.5, "#8F8470"), (1.0, "#C4BBA6")]


def fill(a, cov, levels=8):
    """Carry values from covered pixels into the empty ones around them."""
    one = a.ndim == 2
    out = T.bleed(a[..., None] if one else a, cov, levels)
    return out[..., 0] if one else out


def finish(name, lab, z, hit, ang, dome=0.0, stroke=(30, 8), strength=0.5, smoothness=0.34, ao_power=0.34, ao_r=((3, 0.6), (10, 1.0), (30, 0.8)), amount=0.5,
           sky=0.05, shade=0.26, pre=None):
    """lab, z, hit, ang at working size. dome: height in px of the soft overall swelling of the cluster."""
    ss = T.G.ss
    hf = hit.astype(F)
    a = T.down(hf)
    k = np.maximum(a, 1e-4)
    z1 = fill(T.down(np.where(hit, z, 0).astype(F)) / k, a)
    zf = np.where(hit, z, T.up(z1)).astype(F)
    ao = occlusion(np.where(hit, z, -30).astype(F), ao_r, ao_power)
    soft = blur(a, 60)
    lab = shift(lab, dl=-shade * (1 - ao), db=-0.010 * (1 - ao))
    col = fill(T.down(lab * hf[..., None]) / k[..., None], a)
    # light from the sky: the upper side of the whole cluster is a touch lighter and warmer
    gy = np.gradient(soft, axis=0) * 60
    col = shift(col, dl=sky * np.clip(gy, -1, 1), db=0.006 * np.clip(gy, -1, 1))
    an = T.down(np.where(hit, np.cos(2 * ang), 1).astype(F)), T.down(np.where(hit, np.sin(2 * ang), 0).astype(F))
    an = (0.5 * np.arctan2(an[1], an[0])).astype(F)
    col = paint(col, an, stroke[0], stroke[1], cover=2.0, seed=sum(map(ord, name)), jl=0.013, jc=0.004, amount=amount, edge=0.055, streak=0.020)
    T.save_rgba(GROUP, name + "_a", col, a)
    n = normal(blur(zf, 0.9), strength, limit=1.0)
    if dome:
        dn = normal(T.up(blur(soft, 14)) * F(dome), 1.0, limit=0.8)
        n = n + np.stack([dn[..., 0], dn[..., 1], 0 * dn[..., 0]], -1) * 1.0
    n = T.down(n * hf[..., None]) / k[..., None]
    n = n / np.maximum(np.sqrt((n * n).sum(-1, keepdims=True)), 1e-4)
    sm = T.down(np.broadcast_to(np.asarray(smoothness, F), hit.shape) * hf) / k
    m = np.stack([n[..., 0] * 0.5 + 0.5, n[..., 1] * 0.5 + 0.5, sm, T.down((0.30 + 0.70 * ao) * hf) / k], -1)
    T.write(GROUP, name + "_n", T.to8(sat(fill(m.astype(F), a)), (name, 9)))


def leaf_paint(b, f, base, tone=0.055, hue=1.0, veins=1.0, stops=PALE, tipglow=0.10):
    """Pale painted leaves. base: value 0..1 per pixel from layer and place."""
    s, t, q = b.s, b.t, np.minimum(f["q"], 1)
    v = base + tone * b.at("val") + tipglow * (s - 0.45)
    v = v + 0.050 * f["side"] + veins * (0.15 * f["rib"] + 0.065 * f["vein"] + 0.050 * (f["bulge"] - 0.6))
    v = v - 0.050 * smooth(0.60, 0.95, q) + 0.090 * smooth(0.94, 1.0, q) + 0.17 * streaks(b.id, s, t * 2.0, 3)
    lab = ramp(v, stops)
    h = b.at("hue") * hue
    return shift(lab, da=-0.005 * h, db=0.012 * h + 0.012 * f["rib"] * veins)


def bark_paint(b, lab, tag=9, stops=TWIG, lift=0.0):
    c = ramp(0.40 + lift + 0.42 * (1 - b.t ** 2) + 0.08 * b.at("val") + 0.5 * streaks(b.id, b.s, b.t, 6), stops)
    return np.where((b.at("tag", -1) == tag)[..., None], c, lab)


def stamp_all(b, r, kinds, L, stalk=0.10, stalk_w=0.014, thick=0.034):
    """L: dict of arrays x, y, ang, size, z, bend, roll, fold, curl, lift, kind, val, hue, layer."""
    for k, name in enumerate(kinds):
        m = L["kind"] == k
        if m.any():
            leaves.stamp(b, name, L["x"][m], L["y"][m], L["ang"][m], L["size"][m], L["z"][m], r, bend=L["bend"][m], roll=L["roll"][m], fold=L["fold"][m],
                         curl=L["curl"][m], lift=L["lift"][m], thick=thick, stalk=stalk, stalk_w=stalk_w, tag=k, val=L["val"][m], hue=L["hue"][m], layer=L["layer"][m])


def rosettes(r, C, size, off=0.10, jitter=0.15, turn=0.32, tilt=0.16):
    """Leaves that fan out from twig ends. C: list of dict(x, y, dir, k, spread, z, layer, scale, tone, hue)."""
    out = {k: [] for k in ("x", "y", "ang", "size", "z", "bend", "roll", "fold", "curl", "lift", "kind", "val", "hue", "layer")}
    for c in C:
        k = c["k"]
        j = np.arange(k)
        rel = np.zeros(1) if k == 1 else (j / (k - 1) * 2 - 1) * c["spread"] if c["spread"] < 3.1 else j / k * TAU + r.random() * TAU
        rel = rel + r.normal(0, jitter, k)
        a = c["dir"] + rel
        front = 0.5 + 0.5 * np.cos(rel) if c["spread"] < 3.1 else np.full(k, 0.6)
        sz = size * c.get("scale", 1) * (0.74 + 0.28 * front) * np.exp(r.normal(0, 0.07, k))
        out["x"].append(c["x"] + np.cos(a) * sz * off)
        out["y"].append(c["y"] + np.sin(a) * sz * off)
        out["ang"].append(a)
        out["size"].append(sz)
        order = r.permutation(k) * 0.5 + (1 - front) * k * 0.7
        out["z"].append(c["z"] + order / k * 13)
        out["bend"].append(r.normal(0, turn, k))
        out["roll"].append(np.clip(np.abs(r.normal(0, tilt, k)), 0, 0.5))
        out["fold"].append(r.uniform(-0.02, 0.10, k))
        out["curl"].append(r.uniform(-1.0, 0.2, k))
        out["lift"].append(r.uniform(2, 9, k))
        out["kind"].append(np.full(k, c.get("kind", 0)))
        out["val"].append(c.get("tone", 0) + r.normal(0, 0.75, k))
        out["hue"].append(c.get("hue", 0) + r.normal(0, 0.7, k))
        out["layer"].append(np.full(k, c["layer"]))
    out = {k: np.concatenate(v) for k, v in out.items()}
    out["val"] = np.clip(out["val"], -1.7, 1.5)
    return out


def ring(r, n, rad, k, spread, z, layer, scale=1.0, phase=0.0, wob=0.16, cx=512, cy=512, out=0.0, more=0.35, rough=0.09, turn=0.22, **kw):
    """n rosettes on a circle, all facing outwards."""
    C = []
    for i in range(n):
        a = phase + (i + r.normal(0, wob)) / n * TAU
        q = rad * (1 + np.clip(r.normal(0, rough), -1.6 * rough, 1.2 * rough))
        C.append(dict(x=cx + np.cos(a) * q, y=cy + np.sin(a) * q, dir=a + r.normal(0, turn) + out, k=k + (r.random() < more), spread=spread, z=z + r.random() * 5, layer=layer,
                      scale=scale * np.exp(r.normal(0, 0.05)), tone=r.normal(0, 0.75), hue=r.normal(0, 0.8), **kw))
    return C


def plug(kinds, L, r, gap=17, reach=250, most=9, z=13.5, layer=1, scale=0.86):
    """Look for holes near the middle of a cluster and lay a leaf over each, so that the twig hub stays hidden."""
    from scipy.ndimage import distance_transform_edt
    yy, xx = np.mgrid[0:256, 0:256] * 4.0 + 2
    half = [leaves.PINNATE[k]["width"] * 0.74 if k in leaves.PINNATE else 0.40 for k in kinds]

    def mark(x, y, a, size, hw):
        u, v = ((xx - x) * np.cos(a) + (yy - y) * np.sin(a)) / size, (-(xx - x) * np.sin(a) + (yy - y) * np.cos(a)) / size
        return (u > 0.04) & (u < 0.97) & (np.abs(v) < hw * np.sqrt(np.maximum(np.sin(np.pi * np.clip(u, 0, 1)), 0)))
    cov = np.zeros((256, 256), bool)
    for i in range(len(L["x"])):
        cov |= mark(L["x"][i], L["y"][i], L["ang"][i] + L["bend"][i] * 0.4, L["size"][i], half[int(L["kind"][i])] * (1 - L["roll"][i]))
    out = {k: [] for k in L}
    for i in range(most):
        d = distance_transform_edt(~cov) * 4
        d[np.hypot(xx - 512, yy - 512) > reach] = 0
        j = np.unravel_index(np.argmax(d), d.shape)
        if d[j] < gap:
            break
        cx, cy = xx[j], yy[j]
        a = np.arctan2(cy - 512, cx - 512) + r.normal(0, 0.55)
        size = float(np.median(L["size"])) * scale * np.exp(r.normal(0, 0.05))
        one = dict(x=cx - np.cos(a) * size * 0.52, y=cy - np.sin(a) * size * 0.52, ang=a, size=size, z=z + i * 0.8, bend=r.normal(0, 0.2), roll=0.05, fold=r.uniform(0, 0.08), curl=r.uniform(-0.8, 0.1),
                   lift=r.uniform(2, 7), kind=0, val=r.uniform(-0.3, 0.9), hue=r.normal(0, 0.6), layer=layer)
        cov |= mark(one["x"], one["y"], a, size, half[0])
        for k in out:
            out[k].append(one[k])
    return join(L, {k: np.array(v, L[k].dtype) for k, v in out.items()}) if out["x"] else L


def spray(name, kinds, C, size, seed, hub=70, twig=(7, 3), veins=1.0, cover=None, **kw):
    """Cluster made of rosettes C; twigs join them somewhere behind the middle. cover: options for plug()."""
    r = rng(seed)
    keep = {k: kw.pop(k) for k in ("off", "jitter", "turn", "tilt") if k in kw}
    L = rosettes(r, C, size, **keep)
    x, y, z = (np.array([c[k] for c in C], float) for k in ("x", "y", "z"))
    far = np.hypot(x - 512, y - 512) > 90
    n = far.sum()
    P = curves(r, 512 + r.normal(0, hub, n), 512 + r.normal(0, hub, n), x[far], y[far])
    L, P = fit(kinds, L, P)
    if cover is not None:
        L = plug(kinds, L, rng(seed, "plug"), **cover)
    leafy(name, kinds, L, P, r, size_tw=twig, z_tw=np.minimum(z[far] - 1.5, 12), veins=veins, **kw)


def alternate(r, P, size, k, z, layer, kind=0, start=0.24, wide=1.05, close=0.42, shrink=0.18, tone=None, hue=None, turn=0.30, tilt=0.15, rise=10):
    """Leaves that sit left and right along twigs P [n, 9, 2] and end in one terminal leaf."""
    n = len(P)
    ks = np.broadcast_to(k, n)
    tone = r.normal(0, 0.7, n) if tone is None else tone
    hue = r.normal(0, 0.8, n) if hue is None else hue
    out = {q: [] for q in ("x", "y", "ang", "size", "z", "bend", "roll", "fold", "curl", "lift", "kind", "val", "hue", "layer")}
    for i in range(n):
        m = int(ks[i])
        s = np.append(np.linspace(start, 0.93, m - 1) + r.normal(0, 0.02, m - 1), 1.0)
        side = np.append(np.where((np.arange(m - 1) + i) % 2, 1.0, -1.0), 0.0)
        q = np.clip(s, 0, 1) * 8
        j = np.minimum(q.astype(int), 7)
        f = (q - j)[:, None]
        pos = P[i, j] * (1 - f) + P[i, j + 1] * f
        d = P[i, j + 1] - P[i, j]
        a = np.arctan2(d[:, 1], d[:, 0]) + side * (wide + (close - wide) * s) + r.normal(0, 0.13, m)
        out["x"].append(pos[:, 0])
        out["y"].append(pos[:, 1])
        out["ang"].append(a)
        out["size"].append(size * (1 - shrink * np.abs(s - 0.55) * 2) * np.exp(r.normal(0, 0.08, m)))
        out["z"].append(np.broadcast_to(z, n)[i] + rise * r.permutation(m) / m)
        out["bend"].append(r.normal(0, turn, m) - side * 0.18)
        out["roll"].append(np.clip(np.abs(r.normal(0, tilt, m)), 0, 0.5))
        out["fold"].append(r.uniform(-0.02, 0.10, m))
        out["curl"].append(r.uniform(-1.0, 0.2, m))
        out["lift"].append(r.uniform(2, 9, m))
        out["kind"].append(np.full(m, kind))
        out["val"].append(tone[i] + r.normal(0, 0.75, m))
        out["hue"].append(hue[i] + r.normal(0, 0.7, m))
        out["layer"].append(np.full(m, layer))
    out = {q: np.concatenate(v) for q, v in out.items()}
    out["val"] = np.clip(out["val"], -1.7, 1.5)                      # no single bleached or black leaf that the eye finds on every card
    return out


def join(*L):
    return {k: np.concatenate([q[k] for q in L]) for k in L[0]}


def curves(r, x0, y0, x1, y1, bend=0.25, wob=1.2):
    """Twig paths [n, 9, 2] with one soft bow each."""
    x0, y0, x1, y1 = (np.asarray(v, float) for v in np.broadcast_arrays(x0, y0, x1, y1))
    n = len(x1)
    s = np.linspace(0, 1, 9)
    d = np.stack([x1 - x0, y1 - y0], 1)
    side = np.stack([-d[:, 1], d[:, 0]], 1)
    k = (r.normal(0, bend, n) if np.ndim(bend) == 0 else bend)[:, None] * (4 * s * (1 - s))[None] * 0.5
    P = np.stack([x0, y0], 1)[:, None] + d[:, None] * s[None, :, None] + side[:, None] * k[..., None]
    return P + r.normal(0, wob, P.shape) * (s * (1 - s) * 4)[None, :, None]


def fit(kinds, L, P=None, margin=20, w=1024, h=1024):
    """Move and scale a finished arrangement so that its leaves end exactly `margin` px from the border."""
    half = np.array([leaves.PINNATE[k]["width"] * 0.92 if k in leaves.PINNATE else 0.52 for k in kinds])[L["kind"].astype(int)]
    pts = []
    for u in (0.35, 0.65, 1.0):
        for t in (-1, 1):
            a = L["ang"] + L["bend"] * u * 0.5
            side = t * half * (1 - L["roll"] * 0.7) * (u < 1)
            pts.append(np.stack([L["x"] + L["size"] * (np.cos(a) * u - np.sin(a) * side), L["y"] + L["size"] * (np.sin(a) * u + np.cos(a) * side)], 1))
    pts = np.concatenate(pts)
    lo, hi = pts.min(0), pts.max(0)
    mid, k = (lo + hi) / 2, float(((np.array([w, h]) - 2 * margin) / (hi - lo)).min())
    L = dict(L, x=(L["x"] - mid[0]) * k + w / 2, y=(L["y"] - mid[1]) * k + h / 2, size=L["size"] * k)
    return L, None if P is None else (np.asarray(P) - mid) * k + np.array([w / 2, h / 2])


ZERO = {q: 0 for q in ("l_asym", "l_ph", "l_n", "l_dep")}


def sticks(b, r, P, w0, w1, z, tag=9, layer=1, hue=0.0, val=None, arch=None, **kw):
    """Draw paths as round twigs or stalks. w0, w1: half width at both ends, px."""
    P = np.asarray(P)
    n, m = P.shape[:2]
    s = np.linspace(0, 1, m)
    w0, w1 = np.broadcast_to(w0, n)[:, None], np.broadcast_to(w1, n)[:, None]
    d = P[:, -1] - P[:, 0]
    b.ribbons(P, w0 + (w1 - w0) * s[None], z, arch=w0[:, 0] * 0.7 if arch is None else arch, tag=tag, ang=np.arctan2(d[:, 1], d[:, 0]), bend=0, roll=0, size=100, l_wd=1,
              val=r.normal(0, 1, n) if val is None else val, hue=hue, layer=layer, **ZERO, **kw)


def star(n, r0, r1, phase=0.0, r=None, wob=0.16, rough=0.08, cx=512, cy=512):
    """Start and end points of n twigs that leave the middle in all directions."""
    a = phase + (np.arange(n) + r.normal(0, wob, n)) / n * TAU
    q = r1 * (1 + np.clip(r.normal(0, rough, n), -1.6 * rough, 1.2 * rough))
    return cx + np.cos(a) * r0, cy + np.sin(a) * r0, cx + np.cos(a) * q, cy + np.sin(a) * q


def leafy(name, kinds, L, P, r, size_tw=(6, 2.4), stops=PALE, base=(0.25, 0.44, 0.60, 0.72), stalk=0.12, stalk_w=0.013, thick=0.024, strength=0.45, dome=170, veins=1.0,
          smoothness=0.36, z_tw=None, hue=1.0, **kw):
    """Finish a cluster whose leaves L sit on twigs P."""
    b = Buf()
    stamp_all(b, r, kinds, L, stalk, stalk_w, thick)
    if P is not None:
        sticks(b, r, P, size_tw[0], size_tw[1], np.zeros(len(P)) + 6 if z_tw is None else z_tw)
    f = leaves.paint_field(b, {k: n for k, n in enumerate(kinds)})
    leaf = b.at("tag", -1) < 9
    z = np.where(b.hit, b.z + np.where(leaf, leaves.relief(b, f), 0), 0)
    b_ = np.array(base, F)[np.clip(b.at("layer", 0), 0, len(base) - 1).astype(int)]
    lab = bark_paint(b, leaf_paint(b, f, b_, stops=stops, veins=veins, hue=hue))
    finish(name, lab, z, b.hit, b.at("ang") + b.at("bend") * b.s, dome=dome, strength=strength, smoothness=smoothness, **kw)


# ------------------------------------------------------------------ crowns
def leaves_oak(ss=3):
    canvas(1024, ss=ss, tile=False)
    r = rng("oakspray")
    C = ring(r, 8, 236, 3, 0.80, 0, 0, 1.0, 0.2, more=0.25)
    C += ring(r, 5, 150, 4, 1.65, 18, 1, 0.97, 0.75, more=0.2)
    C += ring(r, 2, 74, 4, 1.7, 36, 2, 0.90, 0.9, cx=488, cy=528, more=0, turn=0.5)
    C += [dict(x=548, y=478, dir=-0.7, k=3, spread=1.5, z=52, layer=3, scale=0.86, tone=0.2, hue=0.3)]
    spray("leaves_oak", ("oak",), C, 236, "oakspray2", cover=dict(gap=15, reach=270))


def leaves_birch(ss=3):
    canvas(1024, ss=ss, tile=False)
    r = rng("birchspray")
    P0 = curves(r, *star(9, 60, 330, 0.3, r), bend=0.22)
    P1 = curves(r, *star(5, 24, 215, 0.9, r, cx=525, cy=505, rough=0.14), bend=0.3)
    P2 = curves(r, np.array([560.0]), np.array([590.0]), np.array([470.0]), np.array([430.0]), bend=0.2)
    L = join(alternate(r, P0, 172, 4, r.random(9) * 6, 0, start=0.34, wide=0.95, close=0.5), alternate(r, P1, 170, 4, 20 + r.random(5) * 8, 1, start=0.12),
             alternate(r, P2, 160, 5, 40, 2, start=0.05))
    L["layer"] = np.minimum(L["layer"] + (L["val"] > 0.7), 3)
    L, P = fit(("birch",), L, np.concatenate([P0, P1, P2]))
    leafy("leaves_birch", ("birch",), L, P, r, (5, 2.2), stalk=0.20, stalk_w=0.012, base=(0.30, 0.48, 0.61, 0.72), hue=1.2)


def leaves_maple(ss=3):
    canvas(1024, ss=ss, tile=False)
    r = rng("maplespray")
    C = ring(r, 11, 268, 1, 0, 0, 0, 1.0, 0.1, more=0, turn=0.30, rough=0.07)
    C += ring(r, 8, 168, 1, 0, 18, 1, 1.0, 0.45, more=0, turn=0.55, rough=0.14)
    C += ring(r, 5, 74, 1, 0, 34, 2, 0.92, 0.2, more=0, turn=0.6, rough=0.15, cx=520, cy=500)
    C += ring(r, 2, 34, 1, 0, 50, 3, 0.84, 1.2, more=0, turn=0.5, cx=500, cy=530)
    for i, c in enumerate(C):
        c["z"] += (i * 5) % 17
    spray("leaves_maple", ("maple",), C, 222, "maplespray2", stalk=0.30, stalk_w=0.013, off=0.0, tilt=0.14, thick=0.018, base=(0.27, 0.46, 0.60, 0.70))


def leaves_bush(ss=3):
    canvas(1024, ss=ss, tile=False)
    r = rng("bushspray")
    C = ring(r, 9, 288, 3, 0.85, 0, 0, 1.0, 0.0, more=0.2)
    C += ring(r, 6, 180, 4, 1.8, 16, 1, 1.0, 0.5, more=0)
    C += ring(r, 2, 74, 4, 2.3, 32, 2, 0.95, 0.4, more=0, cx=520, cy=498, turn=0.6)
    spray("leaves_bush", ("bush",), C, 196, "bushspray2", cover=dict(gap=17, reach=330, most=14, scale=0.92), stalk=0.06, base=(0.25, 0.44, 0.61, 0.72))


def leaves_giant(ss=3):
    canvas(1024, ss=ss, tile=False)
    r = rng("giantspray")
    C = ring(r, 11, 196, 1, 0, 0, 0, 1.0, 0.1, more=0, turn=0.20, rough=0.07)
    C += ring(r, 8, 108, 1, 0, 20, 1, 0.96, 0.35, more=0, turn=0.36, rough=0.16)
    C += ring(r, 5, 40, 1, 0, 40, 2, 0.84, 0.8, more=0, turn=0.5, cx=530, cy=500)
    C += ring(r, 2, 20, 1, 0, 60, 3, 0.70, 2.2, more=0, turn=0.5, cx=496, cy=528)
    for i, c in enumerate(C):
        c["z"] += (i * 7) % 17
    glow = [(0.0, "#66764F"), (0.25, "#93A874"), (0.5, "#BDD19A"), (0.75, "#E0EFBF"), (1.0, "#FCFFE8")]
    spray("leaves_giant", ("giant",), C, 286, "giantspray2", cover=dict(gap=8, reach=200, scale=0.70, z=24, layer=2), stalk=0.10, stalk_w=0.018, off=0.02, tilt=0.12, thick=0.018, veins=1.7, stops=glow, base=(0.28, 0.47, 0.62, 0.72), smoothness=0.46)


def ivy(ss=3):
    canvas(1024, ss=ss, tile=False)
    r = rng("ivyspray")
    # creepers wander across the card, the leaves lie over each other like tiles and point outwards
    P0 = curves(r, *star(8, 60, 330, 0.15, r, rough=0.10), bend=0.5, wob=5)
    P1 = curves(r, *star(5, 20, 205, 0.6, r, cx=505, cy=505, rough=0.15), bend=0.6, wob=5)
    P2 = curves(r, np.array([450.0]), np.array([560.0]), np.array([570.0]), np.array([450.0]), bend=0.4, wob=4)
    L = join(alternate(r, P0, 168, 4, r.random(8) * 7, 0, start=0.36, wide=1.25, close=0.8, turn=0.12), alternate(r, P1, 172, 4, 18 + r.random(5) * 9, 1, start=0.12, wide=1.3, close=0.7, turn=0.12),
             alternate(r, P2, 160, 4, 40, 2, start=0.05, wide=1.3, turn=0.12))
    L["layer"] = np.minimum(L["layer"] + (L["val"] > 0.8), 3)
    dark = [(0.0, "#46543F"), (0.25, "#6F8064"), (0.5, "#9AAA88"), (0.75, "#C6D3AF"), (1.0, "#F0F4DC")]
    L, P = fit(("ivy",), L, np.concatenate([P0, P1, P2]))
    leafy("ivy", ("ivy",), L, P, r, (6, 2.6), stops=dark, stalk=0.30, stalk_w=0.013, thick=0.016, veins=1.5, base=(0.27, 0.46, 0.60, 0.72), smoothness=0.50)


# ------------------------------------------------------------------ blossom
def blossoms(b, r, x, y, rad, z, lean, tilt, tag=1, **attrs):
    """Five notched petals each; tilt 0..0.5 turns a flower away towards the direction `lean`."""
    n = len(x)
    rot, ph = r.random(n) * TAU, r.normal(0, 0.05, (n, 5)).astype(F)
    ca, sa, sq = np.cos(lean), np.sin(lean), 1 - tilt

    def local(i, dx, dy):
        u, v = (dx * ca[i] + dy * sa[i]) / sq[i], -dx * sa[i] + dy * ca[i]
        rr = np.hypot(u, v) / rad[i]
        return rr < 1.08, rr, np.mod(np.arctan2(v, u) - rot[i], TAU)

    def inside(i, rr, th):
        p = th / TAU * 5
        k = np.floor(p).astype(int) % 5
        d = (p - np.floor(p) - 0.5) * 2
        R = (0.42 + 0.58 * np.maximum(1 - np.abs(d) ** 2.8, 0) ** 0.5) * (1 + ph[i, k]) - 0.10 * np.exp(-(d / 0.12) ** 2)
        return np.where(rr < R, z[i], -np.inf)
    T.shapes(b, x, y, rad * 1.1, local, inside, tag=tag, ang=0, bend=0, roll=0, size=100, l_wd=1, layer=1, **ZERO, **attrs)


def leaves_cherry(ss=3):
    canvas(1024, ss=ss, tile=False)
    r = rng("cherryspray")
    b = Buf()
    # round puffs of blossom sitting on short twigs, with a few young leaves looking out between them
    pc = [(cx, cy, 0.0, z0, big, n) for cx, cy, z0, big, n in (
        (470, 470, 34, 150, 10), (690, 610, 26, 128, 8), (330, 690, 22, 132, 8), (560, 800, 14, 118, 7), (770, 360, 16, 122, 7),
        (560, 215, 12, 116, 7), (230, 400, 14, 116, 7), (845, 545, 6, 84, 4), (330, 205, 4, 78, 4), (185, 610, 5, 72, 3), (775, 775, 6, 76, 3))]
    X, Y, R, Z, LE, TI, VA, HU = [], [], [], [], [], [], [], []
    for i, (cx, cy, a, z0, big, n) in enumerate(pc):
        k = np.arange(n)
        rho = np.sqrt((k + 0.35) / n)
        th = k * 2.39996 + r.random() * TAU
        X.append(cx + np.cos(th) * rho * big + r.normal(0, 5, n))
        Y.append(cy + np.sin(th) * rho * big + r.normal(0, 5, n))
        R.append(np.exp(r.normal(np.log(72), 0.08, n)) * (1 - 0.10 * rho))
        Z.append(z0 + 24 * (1 - rho ** 2) + r.random(n) * 3)
        LE.append(th)
        TI.append(0.05 + 0.40 * rho ** 1.5)
        VA.append(np.full(n, r.normal(0, 0.6)) + r.normal(0, 0.5, n) + 0.9 * (0.55 - rho))
        HU.append(np.full(n, r.normal(0, 0.7)) + r.normal(0, 0.5, n))
    X, Y, R, Z, LE, TI, VA, HU = (np.concatenate(v) for v in (X, Y, R, Z, LE, TI, VA, HU))
    blossoms(b, r, X, Y, R, Z, LE, TI, val=VA, hue=HU)
    n = 11
    a = np.arange(n) / n * TAU + r.normal(0, 0.16, n) + 0.42
    q = 262 + r.normal(0, 26, n)
    leaves.stamp(b, "cherry", 512 + np.cos(a) * q, 512 + np.sin(a) * q, a + r.normal(0, 0.35, n), r.uniform(190, 226, n), r.random(n) * 5, r, bend=r.normal(0, 0.3, n), roll=r.uniform(0, 0.3, n), fold=0.06,
                 curl=-0.5, lift=6, thick=0.022, stalk=0.12, tag=0, val=r.normal(0, 0.8, n), hue=r.normal(0, 0.8, n), layer=0)
    x1, y1 = np.array([p[0] for p in pc[1:]], float), np.array([p[1] for p in pc[1:]], float)
    x0, y0 = 500 + r.normal(0, 60, len(x1)), 520 + r.normal(0, 60, len(x1))
    sticks(b, r, curves(r, x0, y0, x1, y1), 7, 4, 3.0)
    f = leaves.paint_field(b, {0: "cherry"})
    tag = b.at("tag", -1)
    leaf, flo = tag == 0, tag == 1
    # petals: deeper pink heart, pale rims, one petal edge over the next
    rr, p = b.s, b.t / TAU * 5
    d = (p - np.floor(p) - 0.5) * 2
    pid = np.floor(p) + b.id * 5
    tone = np.modf(np.abs(np.sin(pid * 12.9898)) * 43758.547)[0].astype(F) - 0.5
    fold_ = np.exp(-((1 - np.abs(d)) / 0.13) ** 2) * smooth(0.10, 0.35, rr)
    lab_l = leaf_paint(b, f, 0.42, stops=[(0.0, "#6B5E48"), (0.3, "#9C9470"), (0.6, "#C3C393"), (1.0, "#EBEFCB")])
    v = 0.60 + 0.055 * b.at("val") + 0.30 * smooth(0.12, 0.75, rr) + 0.07 * tone - 0.10 * fold_ * (d < 0) + 0.05 * fold_ * (d > 0) + 0.03 * np.cos(d * 11) * smooth(0.2, 0.5, rr) * (1 - np.abs(d))
    lab_f = ramp(v, [(0.0, "#B06E7E"), (0.3, "#CB93A0"), (0.55, "#E3BDC4"), (0.78, "#F5E0E2"), (1.0, "#FFFAF8")])
    lab_f = shift(lab_f, da=0.004 * b.at("hue"), db=0.004 * b.at("hue"))
    star_ = smooth(0.32, 0.10, rr)
    lab_f = lerp(lab_f, hx("#B75A73"), 0.55 * star_)
    th = b.t
    fil = np.exp(-((np.mod(th / TAU * 13 + b.id * 0.37, 1) - 0.5) / 0.10) ** 2) * smooth(0.06, 0.12, rr) * smooth(0.40, 0.33, rr)
    dot = np.exp(-((np.mod(th / TAU * 13 + b.id * 0.37, 1) - 0.5) * rr * 2.6 / 0.11) ** 2 - ((rr - 0.38 - 0.03 * np.sin(b.id * 1.7 + np.floor(th / TAU * 13) * 2.1)) / 0.055) ** 2)
    lab_f = lerp(lab_f, hx("#F6DDE0"), 0.60 * fil)
    lab_f = lerp(lab_f, hx("#F0C878"), 0.95 * np.minimum(dot * 1.6, 1))
    lab = np.where(flo[..., None], lab_f, lab_l)
    lab = bark_paint(b, lab)
    z = np.where(leaf, b.z + leaves.relief(b, f), b.z)
    z = np.where(flo, b.z + 11 * rr ** 1.6 - 4.0 * fold_ + 1.5 * np.sign(d) * fold_ + 3 * dot, z)
    z = np.where(b.hit, z, 0)
    ang = np.where(flo, b.t, b.at("ang") + b.at("bend") * b.s)
    finish("leaves_cherry", lab, z, b.hit, ang, dome=170, strength=0.42, smoothness=0.28, stroke=(20, 7), amount=0.40, shade=0.20)


# ------------------------------------------------------------------ needles
PINE = [(0.0, "#3C4A40"), (0.25, "#637667"), (0.5, "#90A591"), (0.75, "#C0D1B8"), (1.0, "#EDF5E0")]


def needles_pine(ss=3):
    canvas(1024, ss=ss, tile=False)
    r = rng("pinebranch")
    b = Buf()
    u = np.linspace(0, 1, 9)
    stem = np.stack([-14 + 968 * u, 512 + 10 * np.sin(u * 5.0) * u], 1)
    paths, z0, w0 = [stem], [14.0], [9.0]
    n = 24
    for i in range(n):
        t = 0.03 + 0.90 * (i + r.uniform(-0.2, 0.2)) / (n - 1)
        side = 1 if i % 2 else -1
        a = side * (np.deg2rad(62 - 24 * t) + r.normal(0, 0.05))
        reach = np.interp(t, (0, 0.10, 0.28, 0.60, 0.85, 1.0), (240, 350, 402, 320, 170, 70)) * np.exp(np.clip(r.normal(0, 0.05), -0.08, 0.05))
        x0, y0 = -14 + 968 * t, np.interp(t, u, stem[:, 1])
        # the branch ends in a point: twigs stop at a slanted line that starts at the tip
        L = min(reach / abs(np.sin(a)), (952 - x0) / (np.cos(a) + 0.62 * abs(np.sin(a))) * r.uniform(0.88, 1.0))
        L = max(L, 26)
        q = curves(r, [x0], [y0], [x0 + np.cos(a) * L], [y0 + np.sin(a) * L], bend=np.array([-side * r.uniform(0.10, 0.26)]), wob=1.5)[0]
        zz = r.uniform(0, 24)
        paths.append(q)
        z0.append(zz)
        w0.append(3.2 + L / 160)
        for k in range(2 if L > 330 else 1 if L > 200 else 0):
            s = 0.42 + 0.24 * k + r.uniform(-0.05, 0.05)
            sd = 1 if (k + i // 2) % 2 else -1
            j = int(s * 8)
            d = q[min(j + 1, 8)] - q[j]
            a2 = np.arctan2(d[1], d[0]) + sd * r.uniform(0.50, 0.68)
            l2 = L * r.uniform(0.26, 0.36)
            paths.append(curves(r, [q[j, 0]], [q[j, 1]], [q[j, 0] + np.cos(a2) * l2], [q[j, 1] + np.sin(a2) * l2], bend=np.array([-sd * 0.15]), wob=1.0)[0])
            z0.append(zz + r.uniform(-6, 5))
            w0.append(2.8)
    P, z0, w0 = np.array(paths), np.array(z0), np.array(w0)
    Ls = np.hypot(*np.diff(P, axis=1).transpose(2, 0, 1)).sum(1)
    tone, hue = r.normal(0, 1, len(P)), r.normal(0, 1, len(P))
    sticks(b, r, P, w0, 2.0, z0 + 5, layer=1)
    # needles: a dark fan to both sides, a shorter lighter comb on top, and a tuft at every tip
    w = np.linspace(0, 1, 7)
    for layer, (gap, ln, half, lo, hi, dz) in enumerate(((2.7, 86, 3.6, 0.42, 0.86, 0), (4.4, 66, 3.3, 0.06, 0.52, 8))):
        i = np.repeat(np.arange(len(P)), np.maximum((Ls / gap).astype(int), 6))
        m = len(i)
        s = np.where(i == 0, 0.10 + 0.90 * r.random(m), 0.03 + 0.97 * r.random(m) ** 0.92)
        q = s * 8
        j = np.minimum(q.astype(int), 7)
        f = (q - j)[:, None]
        base = P[i, j] * (1 - f) + P[i, j + 1] * f
        d = P[i, j + 1] - P[i, j]
        sd = r.choice([-1.0, 1.0], m)
        open_ = r.uniform(lo, hi, m) * (1 - 0.45 * s ** 3)
        a = np.arctan2(d[:, 1], d[:, 0]) + sd * open_
        L = ln * np.exp(r.normal(0, 0.13, m)) * (1 - 0.18 * s ** 2)
        W = half * np.exp(r.normal(0, 0.12, m))[:, None] * (np.minimum(1, w * 5 + 0.55) * (1 - w ** 2.6) ** 0.6)[None] + 0.15
        b.ribbons(arc_spines(base[:, 0], base[:, 1], a, L, -sd * r.uniform(0.05, 0.42, m), 7), W, (z0[i] + dz + r.random(m) * 4)[:, None] + 5 * w[None], arch=2.4, tag=0, ang=a, bend=0, roll=0, size=100,
                  l_wd=1, val=1.15 * tone[i] + r.normal(0, 0.7, m), hue=0.8 * hue[i] + r.normal(0, 0.6, m), layer=layer, **ZERO, tip=s)
    b.attr["tip"][0][:] = 0.5
    s, t = b.s, b.t
    v = np.where(b.at("layer") > 0.5, 0.50, 0.25) + 0.058 * b.at("val") + 0.20 * s ** 1.2 + 0.06 * (1 - t * t) + 0.05 * b.at("tip") + 0.10 * streaks(b.id, s, t, 5)
    lab = ramp(v, PINE)
    lab = shift(lab, da=-0.004 * b.at("hue"), db=0.010 * b.at("hue"))
    lab = bark_paint(b, lab, stops=[(0.0, "#4A3E33"), (0.5, "#7E6C5A"), (1.0, "#B5A28A")])
    z = np.where(b.hit, b.z, 0)
    finish("needles_pine", lab, z, b.hit, b.at("ang"), dome=90, strength=0.42, smoothness=0.32, stroke=(34, 5), amount=0.30, ao_power=0.42, shade=0.30)


# ------------------------------------------------------------------ fronds
def along(P, s):
    """Points and headings on one path at s (0..1)."""
    q = np.clip(s, 0, 1) * (len(P) - 1)
    j = np.minimum(q.astype(int), len(P) - 2)
    f = (q - j)[:, None]
    d = P[j + 1] - P[j]
    return P[j] * (1 - f) + P[j + 1] * f, np.arctan2(d[:, 1], d[:, 0])


def frond(name, w, h, kind, pairs, first, open_, length, broad, droop, stem_w, seed, base=0.50, stops=PALE, thick=0.020, veins=1.0, wave=7, jitter=0.03, z_step=0.5, **kw):
    """One feathered leaf. open_, length, broad, droop: functions of s along the stem (0 root .. 1 tip)."""
    r = rng(seed)
    b = Buf()
    u = np.linspace(0, 1, 17)
    top = 22 + float(length(np.array([0.985]))[0]) * 1.15              # the last leaflet still fits below the border
    stem = np.stack([w / 2 + wave * np.sin(u * 4.6 + 0.4) * u * (1 - u) * 3, h + 12 - (h + 12 - top) * u], 1)
    s = first + (1 - first) * (np.arange(pairs) + 0.5) / pairs
    s = np.concatenate([s + r.normal(0, 0.14 / pairs, pairs), s + 0.45 / pairs + r.normal(0, 0.14 / pairs, pairs)]).clip(first, 0.995)
    sd = np.repeat([1.0, -1.0], pairs)
    L = length(s) * np.exp(r.normal(0, 0.035, len(s)))
    pos, head = along(stem, s)
    a = head + sd * (open_(s) + r.normal(0, jitter, len(s)))
    # leaflets close to the tip lie on top; every second one dips a little
    z = 10 + s * pairs * z_step + (np.arange(len(s)) % 2) * 3 + r.random(len(s)) * 2
    val = r.normal(0, 0.8, len(s)) + (np.arange(len(s)) % 2 - 0.5) * 0.8
    leaves.stamp(b, kind, pos[:, 0], pos[:, 1], a, L, z, r, bend=sd * droop(s) + r.normal(0, 0.05, len(s)), roll=0, fold=r.uniform(0.0, 0.10, len(s)), curl=-0.4, lift=4, thick=thick, stalk=0.0,
                 broad=broad(s, L), tag=0, val=val, hue=r.normal(0, 0.8, len(s)), layer=0, along=s)
    _, h1 = along(stem, np.array([1.0]))
    leaves.stamp(b, kind, stem[-1:, 0], stem[-1:, 1], h1, length(np.array([0.985])) * 1.15, 10 + pairs * z_step + 6, r, broad=broad(np.array([1.0]), length(np.array([1.0]))), thick=thick, stalk=0.0,
                 tag=0, val=0.4, hue=0, layer=0, along=1.0)
    sticks(b, r, stem[None], stem_w[0], stem_w[1], 16 + pairs * z_step, along=0.5, val=np.zeros(1))
    f = leaves.paint_field(b, {0: kind})
    leaf = b.at("tag", -1) == 0
    z = np.where(b.hit, b.z + np.where(leaf, leaves.relief(b, f), 0), 0)
    lab = leaf_paint(b, f, base + 0.07 * (b.at("along") - 0.5), stops=stops, veins=veins, tipglow=0.14)
    lab = bark_paint(b, lab, stops=[(0.0, "#6B6C4C"), (0.5, "#A8AA80"), (1.0, "#DDDFB8")])
    finish(name, lab, z, b.hit, b.at("ang") + b.at("bend") * b.s, **kw)


def palm_frond(ss=3):
    canvas(512, 1024, ss=ss, tile=False)
    frond("palm_frond", 512, 1024, "blade", 31, 0.13, lambda s: np.interp(s, (0, 0.5, 0.85, 1), (1.24, 1.05, 0.70, 0.26)), lambda s: np.interp(s, (0, 0.13, 0.30, 0.55, 0.85, 1), (130, 170, 232, 240, 196, 112)),
          lambda s, L: np.clip(12.5 / (L * 0.075), 0.5, 1.3), lambda s: 0.42 - 0.12 * s, (9, 2.4), "palm", base=0.50, thick=0.007, veins=0.9, jitter=0.055, z_step=0.6, stroke=(44, 6), amount=0.45, smoothness=0.45, dome=0, strength=0.45)


def fern(ss=3):
    canvas(1024, ss=ss, tile=False)
    # frond cards are about 2.8 times longer than wide, so the picture is kept wide: the leaflets stand almost straight out
    frond("fern", 1024, 1024, "fern", 23, 0.07, lambda s: np.interp(s, (0, 0.5, 0.85, 1), (1.50, 1.34, 1.05, 0.40)), lambda s: np.interp(s, (0, 0.07, 0.22, 0.40, 0.70, 0.90, 1), (240, 300, 462, 476, 330, 160, 64)),
          lambda s, L: np.clip(27 / (L * 0.060), 0.9, 2.6), lambda s: -0.20 + 0.10 * s, (10, 2.6), "fern", base=0.50, thick=0.014, veins=1.0, z_step=0.7, stroke=(30, 6), amount=0.45, smoothness=0.32, dome=0, strength=0.45)


# ------------------------------------------------------------------ stalks
def stalk_paths(r, x0, y0, length, lean, nod, m=17):
    """Stalks that rise from (x0, y0), lean by `lean` radians and nod at the top by `nod` radians."""
    u = np.linspace(0, 1, m)
    ang = -np.pi / 2 + np.asarray(lean)[:, None] * (0.35 + 0.65 * u)[None] + np.asarray(nod)[:, None] * smooth(0.55, 1.0, u)[None]
    st = np.stack([np.cos(ang), np.sin(ang)], -1) * (np.asarray(length) / (m - 1))[:, None, None]
    P = np.concatenate([np.zeros((len(ang), 1, 2)), np.cumsum(st[:, :-1], 1)], 1)
    return P + np.stack([x0, np.broadcast_to(y0, len(ang))], 1)[:, None]


def blades(b, r, P, half, z, tag=0, layer=0, **kw):
    n, m = P.shape[:2]
    u = np.linspace(0, 1, m)
    d = P[:, -1] - P[:, 0]
    W = np.broadcast_to(half, n)[:, None] * (np.minimum(1, 0.55 + u * 2.5) * (1 - u ** 2.4) ** 0.9)[None] + 0.2
    b.ribbons(P, W, z, arch=2.0, tz=r.normal(0, 2.5, n), tag=tag, ang=np.arctan2(d[:, 1], d[:, 0]), bend=0, roll=0, size=100, l_wd=1, val=r.normal(0, 1, n), hue=r.normal(0, 1, n), layer=layer, **ZERO, **kw)


def grass_paint(b, base, stops, grow=0.26):
    s, t = b.s, b.t
    v = base + 0.06 * b.at("val") + grow * (s - 0.35) + 0.07 * np.exp(-(t / 0.10) ** 2) - 0.03 * (t > 0) + 0.18 * streaks(b.id, s, t, 5)
    return shift(ramp(v, stops), da=-0.005 * b.at("hue"), db=0.010 * b.at("hue"))


def reeds(ss=3):
    canvas(512, 1024, ss=ss, tile=False)
    r = rng("reeds")
    b = Buf()
    n = 17
    x0 = 256 + np.linspace(-1, 1, n) * 92 + r.normal(0, 10, n)
    lean = (x0 - 256) / 92 * 0.13 + r.normal(0, 0.05, n)
    order = r.permutation(n)
    P = stalk_paths(r, x0, 1034, r.uniform(470, 900, n), lean, np.sign(lean) * np.abs(r.normal(0.10, 0.55, n)))
    P[..., 0] = np.clip(P[..., 0], 20, 492)
    blades(b, r, P, r.uniform(8.5, 13.0, n), order * 2.2, layer=order > n // 2)
    m = 7
    x1 = 256 + np.linspace(-1, 1, m) * 78 + r.normal(0, 8, m)
    ln = np.array([0.80, 0.93, 0.86, 0.985, 0.90, 0.82, 0.74])[r.permutation(m)] * 985
    ln[r.integers(2, 5)] = 0.985 * 985
    Q = stalk_paths(r, x1, 1034, ln, (x1 - 256) / 78 * 0.12 + r.normal(0, 0.03, m), r.normal(0, 0.10, m))
    zq = 6 + r.permutation(m) * 5.0
    sticks(b, r, Q, 5.2, 2.6, zq, tag=1, layer=1, hue=r.normal(0, 1, m))
    # velvet heads near the top of each stalk
    k = np.linspace(0, 1, 13)
    H = np.stack([along(q, 0.80 + 0.145 * k)[0] for q in Q])
    b.ribbons(H, (15.5 * np.exp(r.normal(0, 0.06, m)))[:, None] * (np.minimum(1, np.minimum(k, 1 - k) * 9 + 0.12) ** 0.55)[None], zq + 6, arch=11, tag=2, ang=-np.pi / 2, bend=0, roll=0, size=100, l_wd=1,
              val=r.normal(0, 1, m), hue=r.normal(0, 1, m), layer=1, **ZERO)
    tag, s, t = b.at("tag", -1), b.s, b.t
    green = [(0.0, "#4C563E"), (0.25, "#77845E"), (0.5, "#A5B183"), (0.75, "#CFD8AA"), (1.0, "#F2F5DA")]
    lab = grass_paint(b, 0.40 + 0.10 * b.at("layer"), green)
    lab = np.where((tag == 1)[..., None], ramp(0.42 + 0.25 * s + 0.20 * (1 - t * t) + 0.04 * b.at("val"), green), lab)
    fuzz = T.white("reedfuzz", 0.7)
    fuzz = fuzz / fuzz.std()
    head = ramp(0.40 + 0.34 * (1 - t * t) - 0.05 * t + 0.05 * b.at("val") + 0.05 * fuzz + 0.10 * s, [(0.0, "#54412F"), (0.35, "#82694F"), (0.65, "#AB9072"), (1.0, "#D9C19D")])
    lab = np.where((tag == 2)[..., None], head, lab)
    z = np.where(b.hit, b.z + np.where(tag == 2, 0.8 * fuzz, 0), 0)
    finish("reeds", lab, z, b.hit, np.full(b.hit.shape, -np.pi / 2, F), dome=0, strength=0.50, smoothness=np.where(tag == 2, 0.12, 0.40), stroke=(56, 5), amount=0.40, sky=0.03)


def wheat(ss=3):
    canvas(512, 1024, ss=ss, tile=False)
    r = rng("wheat")
    b = Buf()
    gold = [(0.0, "#7E6A45"), (0.25, "#AB9566"), (0.5, "#CFBB8A"), (0.75, "#E9DCB4"), (1.0, "#FBF5DD")]
    n = 9
    x0 = 256 + np.linspace(-1, 1, n) * 80 + r.normal(0, 8, n)
    lean = (x0 - 256) / 80 * 0.16 + r.normal(0, 0.05, n)
    P = stalk_paths(r, x0, 1034, r.uniform(330, 640, n), lean, np.sign(lean + 1e-3) * r.uniform(0.3, 1.3, n))
    P[..., 0] = np.clip(P[..., 0], 20, 492)
    blades(b, r, P, r.uniform(6.0, 9.0, n), r.random(n) * 8, tag=0, layer=0)
    m = 12
    x1 = 256 + np.linspace(-1, 1, m) * 74 + r.normal(0, 6, m)
    lean = (x1 - 256) / 74 * 0.10 + r.normal(0, 0.025, m)
    ln = np.exp(r.normal(0, 0.05, m)) * np.interp(np.abs(np.linspace(-1, 1, m)), (0, 1), (915, 720))
    Q = stalk_paths(r, x1, 1034, ln, lean, np.sign(lean) * r.uniform(0.10, 0.42, m))
    zq = 10 + r.permutation(m) * 16.0
    sticks(b, r, Q, 3.8, 2.6, zq, tag=1, layer=1, hue=r.normal(0, 1, m))
    # ears: two side rows of plump grains, one row in front, and a whisker on every grain
    k = 8
    w = np.linspace(0, 1, 9)
    ear = {q: [] for q in ("x", "y", "a", "L", "z", "val", "e", "row")}
    for i in range(m):
        for row, (off, cnt, dz) in enumerate(((0.46, k, 0), (-0.46, k, 1), (0.0, k, 5))):
            s = 0.80 + 0.185 * (np.arange(cnt) + (0.5 if row == 2 else 0.0)) / cnt
            pos, head = along(Q[i], s)
            size = 46 * (1 - 0.30 * np.abs(np.arange(cnt) / (cnt - 1) - 0.40) * 1.4)
            ear["x"].append(pos[:, 0])
            ear["y"].append(pos[:, 1])
            ear["a"].append(head + off * (1 - 0.35 * np.arange(cnt) / cnt) + r.normal(0, 0.04, cnt))
            ear["L"].append(size)
            ear["z"].append(zq[i] + 3 + dz + np.arange(cnt) * 0.30)
            ear["val"].append(np.full(cnt, r.normal(0, 0.4)) + r.normal(0, 0.5, cnt))
            ear["e"].append(np.arange(cnt) / cnt)
            ear["row"].append(np.full(cnt, row))
    E = {q: np.concatenate(v) for q, v in ear.items()}
    c = len(E["x"])
    G = arc_spines(E["x"], E["y"], E["a"], E["L"], r.normal(0, 0.12, c), 9)
    tips = G[:, -2]
    A = arc_spines(tips[:, 0], tips[:, 1], E["a"] * 0.75 + 0.25 * (-np.pi / 2) + r.normal(0, 0.06, c), r.uniform(74, 118, c) * (1 - 0.25 * E["e"]), r.normal(0, 0.16, c), 9)
    b.ribbons(A, (1.9 * (1 - 0.55 * w))[None], E["z"] - 2.5, arch=1.0, tag=3, ang=E["a"], bend=0, roll=0, size=100, l_wd=1, val=E["val"], hue=0, layer=1, **ZERO)
    b.ribbons(G, 9.6 * (np.sin(np.pi * np.clip(w * 0.88 + 0.10, 0, 1)) ** 0.75)[None], E["z"], arch=5.5, tag=2, ang=E["a"], bend=0, roll=0, size=100, l_wd=1, val=E["val"], hue=r.normal(0, 1, c), layer=1, **ZERO)
    tag, s, t = b.at("tag", -1), b.s, b.t
    lab = grass_paint(b, 0.40, gold, 0.20)
    lab = np.where((tag == 1)[..., None], ramp(0.40 + 0.22 * s + 0.18 * (1 - t * t) + 0.04 * b.at("val"), gold), lab)
    grain = ramp(0.44 + 0.22 * s + 0.16 * (1 - t * t) - 0.12 * np.exp(-(t / 0.13) ** 2) * (s > 0.15) + 0.06 * b.at("val") + 0.10 * streaks(b.id, s, t, 3), gold)
    lab = np.where((tag == 2)[..., None], shift(grain, da=0.003 * b.at("hue"), db=0.006 * b.at("hue")), lab)
    lab = np.where((tag == 3)[..., None], ramp(0.60 + 0.25 * s + 0.05 * b.at("val"), gold), lab)
    z = np.where(b.hit, b.z, 0)
    finish("wheat", lab, z, b.hit, b.at("ang"), dome=0, strength=0.50, smoothness=0.34, stroke=(22, 4), amount=0.30, sky=0.03, ao_power=0.30)


BUILD = {f.__name__: f for f in (leaves_oak, leaves_birch, leaves_maple, leaves_bush, leaves_giant, ivy, leaves_cherry, needles_pine, palm_frond, fern, reeds, wheat)}

TINT = {"leaves_oak": "#7FB23A", "leaves_birch": "#A6C84B", "leaves_maple": "#E8703A", "leaves_cherry": "#F7B4C8", "leaves_bush": "#6E9E3C", "needles_pine": "#3F7A4E",
        "palm_frond": "#6DAA45", "fern": "#6FA83F", "leaves_giant": "#8FD05A", "ivy": "#5E9A3E", "reeds": "#A8B45A", "wheat": "#E3BC5A"}
PREVIEW = {k: (lambda name, pv: pv.over(name, tint=TINT[name])) for k in TINT}
