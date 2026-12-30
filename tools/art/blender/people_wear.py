"""Villager wardrobe for people.py: hats, beards, glasses, aprons, ponchos, shawls, long coats and small belongings."""
import math
import random

import numpy as np

from people_body import arm_axis, arm_point, arm_tube, hand
from people_head import around
from people_kit import (FRONT, LEFT, UP, Piece, ball, barycentric, box_uv, circle, curve, face_area, gauss, hring, lerp, limb_rings, loft, merge, rot_matrix, rounded_box, smooth, spline, spow,
                        strip, tangents, torus, unit, vec)
from people_head import lock

rad = math.radians


# ------------------------------------------------------------------ cloth seen from both sides
def front_of(src, x, z, lift=0.0, side=1):
    """Where the front (side=1) or back (side=-1) of a piece is at (x, z): the point, lifted off, and its outward normal."""
    from mathutils import Vector
    o, nor, _, _ = src.bvh()[0].ray_cast(Vector((float(x), -1.0 * side, float(z))), Vector((0, side, 0)))
    if o is None:
        raise ValueError(f"nothing in front at x={x:.3f} z={z:.3f}")
    nor = np.array(nor)
    nor = nor if nor[1] * side < 0 else -nor
    return np.array(o) + nor * lift, nor


def double(rings, mat, thick=0.008, step=2, ends=(True, True), center=None, rnd=None):
    """Hanging cloth with an inside: the given open rings plus a coarser inner layer, closed at the hem and the top edge.
    rings run from one side edge to the other, from the hem upwards."""
    R = np.array(rings, dtype=float)
    m, n = R.shape[:2]
    N = unit(np.cross(np.gradient(R, axis=1), np.gradient(R, axis=0)))
    c = R.mean((0, 1)) if center is None else np.asarray(center, dtype=float)
    if (N * (R - c)).sum() < 0:
        N = -N
    idx = list(range(n - 1, -1, -step))
    if idx[-1] != 0:
        idx.append(0)
    full = [np.concatenate([R[i], R[i][idx] - N[i][idx] * thick]) for i in range(m)]
    for end, i, k in ((ends[0], 0, -1), (ends[1], m - 1, 1)):
        if not end:
            continue
        d = unit(R[i] - R[i - k]) * 0.003
        e = R[i] - N[i] * thick * 0.5 + d
        cap = np.concatenate([e, e[idx]])
        full = [cap] + full if i == 0 else full + [cap]
    p = loft(full, mat, rnd=rnd)
    # loft() judges the direction from the middle of each ring, which is unreliable for a flat tube
    k = (n // 2) + (len(full[0])) * (len(full) // 2)
    q = p.f[k]
    if unit(face_area(p.v, q)) @ N[min(len(full) // 2, m - 1), n // 2] < 0:
        p.flip()
    p.cols = n + len(idx)
    if ends[0] and step > 1:  # the coarser inside leaves slivers at the hem: fill them
        F = [(b, b + j, b + j + 1) for a, b in zip(idx, idx[1:]) for j in range(1, a - b)]
        q = Piece(p.v, F, mat, rnd=p.rnd)
        if sum(face_area(p.v, f)[2] for f in F) > 0:
            q.flip()
        uv = box_uv(q)
        p.f, p.mat, p.uv = p.f + q.f, p.mat + q.mat, p.uv + uv
    return p


def paint_rows(piece, rows, mat):
    """Give whole rows of a loft another material (stripes, borders). A drape with a fine lining shows them on the inside too, like woven cloth."""
    n = piece.cols
    m = getattr(piece, "rings", 0)
    rows = set(rows) | {2 * m - 2 - r for r in rows if m and r >= m - 5}
    piece.mat = [mat if i // n in rows and i < n * (len(piece.f) // n) else m for i, m in enumerate(piece.mat)]
    return piece


def panel(rig, mat, rows, half, grow=0.012, flare=None, cols=6, p=2.25, thick=0.008, side=1, dz=None, depth=None, step=4, **weights):
    """Apron, bib or loincloth: hugs the front (side=1) or back (side=-1) of the trunk and hangs straight below the hips.
    rows: heights from the hem upwards. half: [(height, half width)]. flare: [(height, extra distance)].
    depth: [(height, distance in front)] below the hips; keep it close to the thighs, so the cloth lies on them when sitting."""
    rings = []
    for z in rows:
        g = grow + (float(curve(flare, np.array(z))) if flare else 0.0)
        rx, f, b, cy = rig.girth(max(z, rig.hip_z - 0.01), g)
        if depth and z <= depth[-1][0]:
            f = b = float(curve(depth, np.array(z)))
        x = float(curve(half, np.array(z)))
        a = math.asin(min(0.97, (x / rx) ** (p / 2)))
        ang = np.linspace(-a, a, cols + 1) + (0 if side > 0 else math.pi)
        r = hring(z, rx, f, b, cy=cy, p=p, angles=ang)
        if dz:
            r[:, 2] += dz(r[:, 0] / max(x, 1e-3), z)
        rings.append(r)
    q = double(rings, mat, thick, step=step, center=(0, 0.3 * side, float(np.mean(rows))))
    q.skin(rig.lower_body(q.v, **weights))
    q.sway = 0.14 * smooth(rig.hip_z, rows[0], q.v[:, 2])
    q.hide = 0.05
    return q


def split_apron(rig, mat, rows, half, slit, grow=0.012, flare=None, cols=4, p=2.25, thick=0.008, depth=None, gap=0.005, corner=(0.045, 0.030), spread=0.0, **weights):
    """Apron that is slit between the legs, the way potters and painters wear them: each flap follows its own thigh, so a
    raised knee never tears it. Above the slit the two halves meet in the middle. Arguments as for panel().
    spread: how much flatter the flaps get towards the hem, so their outer corners lie on the thighs and not inside them."""
    rings = []
    u = np.linspace(0, 1, cols + 1)
    for z in rows:
        rx, f, b, cy = rig.girth(max(z, rig.hip_z - 0.01), grow + (float(curve(flare, np.array(z))) if flare else 0.0))
        if depth and z <= depth[-1][0]:
            f = b = float(curve(depth, np.array(z)))
        low = float(smooth(slit, rows[0], z))
        rx += spread * float(smooth(rig.hip_z + 0.03, slit - 0.06, z))
        x0, x1 = gap * (0.6 + low) if z < slit - 1e-6 else 0.0, float(curve(half, np.array(z)))
        a0, a1 = (math.asin(min(0.97, (x / rx) ** (p / 2))) for x in (x0, x1))
        r = hring(z, rx, f, b, cy=cy, p=p, angles=lerp(a0, a1, u))
        r[:, 2] += low ** 1.5 * (corner[0] * u ** 3 + corner[1] * (1 - u) ** 4)
        rings.append(r)
    q = double(rings, mat, thick, step=2, center=(0, 0.3, float(np.mean(rows))))
    w = rig.lower_body(q.v, **weights)
    own = smooth(slit + 0.015, slit - 0.030, q.v[:, 2])
    for b in ("thigh", "shin"):
        if b + "_r" in w:
            w[b + "_l"], w[b + "_r"] = w[b + "_l"] + w[b + "_r"] * own, w[b + "_r"] * (1 - own)
    q.skin(w)
    q.sway = 0.14 * smooth(rig.hip_z, rows[0], q.v[:, 2])
    q.nrm = np.where(np.abs(q.v[:, :1]) < 1e-5, unit(q.normals() * vec(0, 1, 1)), 0.0)  # no visible seam in the middle
    out = merge(q.both())
    out.hide = 0.05
    return out


# ------------------------------------------------------------------ poncho, cape, shawl
def drape(rig, mat, reach, front, back, side_s, neck=(1.084, 0.080), ts=(0, .16, .30, .44, .58, .72, .86, 1.0), n=24, lift=0.012, point=0.0, wave=0.005, fringe=None, fringe_len=0.030,
          seed=1, side_drop=0.0, front_point=None, tilt=0.0, thick=0.009, fine=False):
    """Cloth with a hole for the head that lies on shoulders and upper arms.

    reach: (front, back) depth at the hem. front, back: hem heights. side_s: how far down the arm the cloth goes.
    point: how much lower the middle of front and back hang (a square cloth worn cornerwise), front_point: only the front.
    tilt: how much lower the front hem hangs on the character's left than on the right (a shawl that is wrapped over).
    fine: the lining gets every column and row of the lower half instead of every second one, for a cloth that folds deeply:
    a coarse lining cuts across the fold and shows on the outside as a dark slit."""
    rng = random.Random(seed)
    S = rig.S
    ph = rng.random() * 6
    a = 2 * math.pi * np.arange(n) / n
    s, c = np.sin(a), np.cos(a)
    peak = smooth(0.80, 1.0, np.abs(s))  # 1 right above the arm
    e = 2 / 2.2

    def ring(x, yf, yb, zf, zb, zs):
        zz = np.where(c > 0, zf, zb)
        return np.stack([x * spow(s, e), 0.003 - np.where(c > 0, yf, yb) * spow(c, e), lerp(zz, zs, peak)], axis=1)

    def arm_top(q, up=0.0):
        o = arm_point(rig, q) + rig.arm_up * (0.062 + lift + up)
        return o[0], o[2]
    x1, z1 = arm_top(0.030)
    x2, z2 = arm_top(side_s * 0.62)
    x3, z3 = arm_top(side_s)
    nz, nr = neck
    f0, b0 = rig.girth(0.98, 0.020 + lift)[1:3]
    pt = np.where(c > 0, point if front_point is None else front_point, point) * np.clip(1 - np.abs(s) / 0.86, 0, 1)
    pt = pt + np.where(c > 0, tilt * np.clip(s / 0.7, -1, 1) * (1 - peak), 0)
    keys = [(0.0, ring(nr, nr, nr, nz, nz + 0.004, nz)), (0.20, ring(S[0] * 0.80, f0 * 0.86, b0 * 0.90, 1.034, 1.046, S[2] + 0.078 + lift)), (0.40, ring(x1 + 0.018, f0 * 1.06, b0 * 1.06, 0.965, 0.970, z1)),
            (0.72, ring(x2 + 0.012, lerp(f0, reach[0], 0.62) * 1.02, lerp(b0, reach[1], 0.62) * 1.02, lerp(0.965, front, 0.55), lerp(0.970, back, 0.55), z2)),
            (1.0, ring(x3 + 0.004, reach[0], reach[1], front, back, z3 - side_drop))]
    K = np.array([k[1] for k in keys])
    K[3, :, 2] -= pt * 0.45
    K[4, :, 2] -= pt
    folds = np.sin(6 * a + ph) * 0.7 + np.sin(4 * a + ph * 2) * 0.5
    rad_dir = unit(np.stack([s, -c, np.zeros(n)], axis=1))
    rings = []
    for t in ts:
        r = np.stack([curve([(k[0], tuple(K[i, j])) for i, k in enumerate(keys)], np.array(t)) for j in range(n)])
        rings.append(r + rad_dir * (folds * wave * t ** 2 * (1 - peak))[:, None])
    low = rings[-1]
    if fringe:
        rings.append(low + unit(low - rings[-2]) * fringe_len)
    p = loft(rings, mat)
    p.cols = n
    if fringe:
        paint_rows(p, {len(ts) - 1}, fringe)
    m, outer = len(rings), len(p.v)
    # the inside: every second column, a little deeper, up to the shoulders. It takes its weights from the outside.
    N = p.normals().reshape(m, n, 3)
    rows = [m - 1] + [j for j in ((m - 2, m - 3, m - 4, m - 5) if fine else (m - 3, m - 5, m - 7)) if j >= 1]
    e = 1 if fine else 2
    half = n // e
    src = list(range((m - 1) * n, m * n)) + [j * n + e * k for j in rows for k in range(half)]
    V = np.concatenate([rings[-1]] + [rings[j][::e] - N[j][::e] * (thick if i else thick * 0.8) + vec(0, 0, 0.004 if i == 0 else 0) for i, j in enumerate(rows)])
    F = []
    for k in range(half):
        if fine:
            F.append((k, n + k, n + (k + 1) % n, (k + 1) % n))
            continue
        a, b, c, i0, i1 = 2 * k, 2 * k + 1, (2 * k + 2) % n, n + k, n + (k + 1) % half
        F += [(a, i0, b), (b, i0, i1), (b, i1, c)]
    for j in range(len(rows) - 1):
        for k in range(half):
            a, b = n + j * half + k, n + j * half + (k + 1) % half
            F.append((a, a + half, b + half, b))
    inside = Piece(V, F, mat, rnd=p.rnd)
    if sum(face_area(V, f) @ (V[list(f)].mean(0) * vec(1, 1, 0)) for f in F[(1 if fine else 3) * half:]) > 0:
        inside.flip()
    # weights
    V = p.v
    share = []
    for k in (1, -1):
        q = V * vec(k, 1, 1)
        along = (q - S) @ rig.arm_dir
        d = np.linalg.norm(q - S - np.outer(along, rig.arm_dir), axis=1)
        near = smooth(0.24, 0.08, d)
        behind = smooth(0.045, 0.125, q[:, 1])  # an arm that reaches forward must not pull the back of the cloth into the body
        share.append(smooth(S[0] - 0.060, S[0] + 0.050, q[:, 0]) * lerp(0.40, 1.0, near) * (1 - 0.5 * behind))
    p.skin(rig.upper_body(V, share[0], share[1], np.zeros(len(V))))
    p.relax_weights(2, 0.5)
    p.sway = 0.22 * smooth(1.0, 0.70, V[:, 2])
    inside.w = {k: a[src] for k, a in p.w.items()}
    inside.sway = p.sway[src]
    p.hide = 0
    out = merge([p, inside])
    out.cols, out.outer, out.src = n, p, src  # .outer: the visible side, for things that are pinned to it; .src: where the inside takes its weights from
    if fine:
        out.rings = m
        if fringe:
            paint_rows(out, {len(ts) - 1}, fringe)
            out.mat = [fringe if (m - 1) * n <= i < m * n else a for i, a in enumerate(out.mat)]
    return out


# ------------------------------------------------------------------ long coat
def coat_tails(rig, mat, z0, z1, grow0=0.012, flare=0.050, gap=(7, 9), n=17, rows=6, thick=0.010, wave=0.006, waves=5, seed=2, trim_mat=None, dz=None, **weights):
    """The skirt of an open coat: from one front edge around the back to the other. gap: degrees left open at the front."""
    ph = random.Random(seed).random() * 6
    t = np.radians(np.linspace(gap[0], 360 - gap[1], n))
    e = 2 / 2.2
    rings = []
    for i in range(rows + 1):
        q = 1 - i / rows  # from the hem upwards
        z = lerp(z1, z0, q)
        rx, f, b, cy = rig.girth(max(z, rig.hip_z), grow0)
        g = flare * q ** 1.1 + wave * np.sin(waves * t + ph) * q ** 1.5
        s, c = spow(np.sin(t), e), spow(np.cos(t), e)
        zz = z + (dz(t) * q ** 1.5 if dz else 0)
        rings.append(np.stack([(rx + g) * s, cy - np.where(c > 0, f + g, b + g) * c, np.broadcast_to(zz, t.shape)], axis=1))
    p = double(rings, mat, thick, step=2, ends=(True, False), center=(0, 0, (z0 + z1) / 2))
    p.skin(rig.lower_body(p.v, **weights))
    p.sway = 0.16 * smooth(z1, z0, p.v[:, 2])
    p.hide = 0.05
    return p


def buttons(src, at, r=0.010, mat="metal_brass", lift=0.003):
    """Row of domed buttons on the front of src. at: [(x, z)]."""
    tree, _ = src.bvh()
    out = []
    from mathutils import Vector
    for x, z in at:
        hit = tree.ray_cast(Vector((x, -1.0, z)), Vector((0, 1, 0)))
        if hit[0] is None:
            continue
        o, nor = np.array(hit[0]), np.array(hit[1])
        nor = nor if nor[1] < 0 else -nor
        u = unit(np.cross(UP, nor))
        w = np.cross(nor, u)
        c, s = circle(6)
        ring = lambda k, h: o + np.outer(c * k, u) + np.outer(s * k, w) + nor * h
        b = loft([ring(r, -0.002), ring(r * 0.92, lift)], mat, cap1=o + nor * (lift + r * 0.35), rnd=0.5)
        out.append(b.weights_from(src))
    return out


# ------------------------------------------------------------------ hats
def place(head, parts, at, tilt=0, roll=0, turn=0):
    """Hats are modelled around 0 and then set on the head. tilt > 0 lowers the front, roll > 0 lowers the left side."""
    for q in parts:
        q.move(rot=(tilt, 0, 0)).move(rot=(0, roll, 0)).move(rot=(0, 0, turn))
        q.move(by=head.c + np.asarray(at, dtype=float))
        q.rigid("head")
    return parts


def under_hat(head, at, tilt=0, roll=0, edge=-0.012, soft=0.030):
    """For cap(press=...): 0 for hair inside a hat set with the same at, tilt and roll, 1 for hair that shows."""
    R = rot_matrix((0, roll, 0)) @ rot_matrix((tilt, 0, 0))
    o = head.c + np.asarray(at, dtype=float)
    return lambda d: 1 - float(smooth(edge - soft, edge, (R.T @ (head.radial(d) - o))[2]))


def ring_at(z, a, b, n=18, dx=0.0, dy=0.0, dz=0.0, p=2.1):
    return hring(z, a, b, b, cx=dx, cy=dy, n=n, p=p, dz=dz)


def straw_hat(head, at=(0, 0.012, 0.098), r=0.305, tilt=-11, roll=5, mat="straw", band="cloth_coral", a=0.158, b=0.166, h=0.098, n=18, droop=0.030, lure=True):
    """Wide sun hat with a soft wavy brim."""
    wav = lambda k: (lambda t: k * (0.013 * np.sin(3 * t + 0.9) + 0.009 * np.sin(2 * t + 2.0)))
    out = [(h + 0.010, 0.42, None), (h, 0.80, None), (h - 0.030, 0.965, None), (0.012, 1.0, None)]
    rings = [ring_at(z, a * k, b * k, n) for z, k, _ in out]
    for q in (0.10, 0.52, 1.0):
        rings.append(ring_at(0.004 - droop * q ** 2, lerp(a, r, q), lerp(b, r * 1.02, q), n, dz=wav(q)))
    rings.append(ring_at(-0.012 - droop, r - 0.006, r * 1.02 - 0.006, n, dz=wav(1.0)))
    rings.append(ring_at(-0.010, a + 0.004, b + 0.004, n))
    rings.append(ring_at(0.030, a - 0.040, b - 0.040, n))
    hat = loft(rings, mat, cap0=0.004)
    tint = [0.35, 0.65, 0.42, 0.55, 0.30, 0.72, 0.45, 0.40, 0.40]
    hat.rnd = [tint[min(j // n, 8)] for j in range(len(hat.f))]
    hat.crease = (60, 180)
    bd = loft([ring_at(0.008, a + 0.002, b + 0.002, n), ring_at(0.012, a + 0.009, b + 0.009, n), ring_at(0.040, a * 0.985 + 0.009, b * 0.985 + 0.009, n), ring_at(0.045, a * 0.98 + 0.001, b * 0.98 + 0.001, n)], band)
    parts = [hat, bd]
    if lure:  # a fishing float tucked into the band
        o = vec(a * 0.74, -b * 0.78, 0.036)
        d = unit(vec(0.30, -0.10, 1.0))
        q = [loft(limb_rings([o - d * 0.016, o - d * 0.004, o + d * 0.012], [0.010, 0.019, 0.020], 8, FRONT), "cloth_cream", cap0=0.004), loft(limb_rings([o + d * 0.012, o + d * 0.026, o + d * 0.036], [0.020, 0.016, 0.007], 8, FRONT), "cloth_coral", cap1=0.003),
             loft(limb_rings([o + d * 0.036, o + d * 0.070], [0.0035, 0.0030], 4, FRONT), "wood", cap1=0.001)]
        parts += q
    return place(head, parts, at, tilt, roll)


def beret(head, at=(0, 0.020, 0.112), tilt=-12, roll=-13, mat="cloth_coral", band="cloth_coral", a=0.146, b=0.152, r=0.205, n=16, flop=(-0.030, 0.012)):
    """Soft round cap that flops to one side, with its little stalk."""
    fx, fy = flop
    rings = [ring_at(-0.004, a * 0.93, b * 0.93, n), ring_at(-0.004, a + 0.006, b + 0.006, n), ring_at(0.018, a + 0.008, b + 0.008, n), ring_at(0.030, r * 0.93, r * 0.94, n, fx * 0.5, fy * 0.5, dz=lambda t: 0.004 * np.sin(5 * t)),
             ring_at(0.056, r, r, n, fx, fy, dz=lambda t: 0.004 * np.sin(4 * t + 1)), ring_at(0.086, r * 0.86, r * 0.86, n, fx, fy), ring_at(0.102, r * 0.50, r * 0.50, n, fx * 0.8, fy)]
    cap_ = loft(rings, mat, cap1=0.004)
    cap_.crease = (50, 180)
    stalk = loft([ring_at(z, k, k, 6, fx * 0.7, fy) for z, k in ((0.100, 0.010), (0.112, 0.007), (0.128, 0.0085))], mat, cap1=0.002)
    return place(head, [cap_, stalk], at, tilt, roll)


def sailor_cap(head, at=(0, 0.006, 0.086), tilt=-5, roll=4, mat="cloth_indigo", band="cloth_cream", peak="leather_dark", badge="metal_brass", a=0.176, b=0.184, h=0.050, n=18):
    """Harbour cap: stiff band, wider crown, a short shiny peak and a brass lamp badge."""
    rings = [ring_at(-0.006, a - 0.020, b - 0.020, n), ring_at(-0.004, a + 0.004, b + 0.004, n), ring_at(h, a + 0.006, b + 0.006, n)]
    bd = loft(rings, band)
    crown = [ring_at(h - 0.002, a + 0.002, b + 0.002, n), ring_at(h + 0.016, a + 0.030, b + 0.030, n, dz=lambda t: 0.006 * np.cos(t)), ring_at(h + 0.034, a + 0.036, b + 0.036, n, dz=lambda t: 0.010 * np.cos(t)),
             ring_at(h + 0.052, a + 0.020, b + 0.020, n, dz=lambda t: 0.012 * np.cos(t)), ring_at(h + 0.058, a * 0.55, b * 0.55, n, dz=lambda t: 0.007 * np.cos(t))]
    cr = loft(crown, mat, cap1=0.0)
    cr.crease = (60, 180)
    ang = np.radians(np.linspace(-62, 62, 10))
    k = np.cos(ang * 90 / 62 * 0.98)
    base = np.stack([np.sin(ang) * (a + 0.002), -np.cos(ang) * (b + 0.002), np.full(10, 0.010)], axis=1)
    tip = base + np.stack([np.sin(ang) * 0.020 * k, -0.052 * k ** 0.7, -0.017 * k ** 0.8], axis=1)
    mid = (base + tip) / 2 + vec(0, 0, 0.007) * k[:, None]
    pk = loft([base - vec(0, 0, 0.004), tip - vec(0, 0, 0.007), tip, mid, base + vec(0, 0, 0.004)], peak, loop=False, out=vec(0, -0.4, 1))
    top = pk.f[2 * 9 + 4]
    if unit(face_area(pk.v, top))[2] < 0:
        pk.flip()
    pk.crease = (180, 60)
    along = [vec(math.sin(q) * (a + 0.007), -math.cos(q) * (b + 0.007), 0.016) for q in np.radians(np.linspace(-64, 64, 9))]
    cord = loft(limb_rings(along, [0.0050] * 9, 4, UP), badge, cap0=0.0, cap1=0.0)
    ends = [ball(q, (0.0085, 0.0085, 0.0085), badge, 6, 4) for q in (along[0], along[-1])]
    o = vec(0, -(b + 0.005), h * 0.62)
    c, s = circle(8, math.pi / 2)
    disc = lambda q, d: o + np.outer(c * q, LEFT) + np.outer(s * q, UP) + FRONT * d
    lamp = loft([disc(0.017, -0.004), disc(0.017, 0.004), disc(0.009, 0.007)], badge, cap1=0.003)
    return place(head, [bd, cr, pk, cord, lamp] + ends, at, tilt, roll)


# ------------------------------------------------------------------ face extras that belong to the body mesh
def beard(head, slot, thick=0.026, length=0.085, line=((0, -53), (22, -47), (44, -36), (64, -20), (84, -4), (98, 4)), wide=98, clumps=9, ridge=0.012, seed=3, point=0.5, rnd=None, blunt=False):
    """Full beard: a thick sculpted shell from ear to ear that hangs in clumps below the chin and leaves the mouth free.
    blunt: clumps with a broad back and a rounded end instead of a single ridge that runs into a spike."""
    rng = random.Random(seed)
    per = 3 if blunt else 2
    n = clumps * per + 1
    la = np.linspace(-wide, wide, n)
    if blunt:
        la = np.array([-wide + 2 * wide * (k // 3 + (0.0, 0.27, 0.73)[k % 3]) / clumps for k in range(n)])
        size = [rng.uniform(0.86, 1.14) for _ in range(clumps + 1)]
        rise = np.array([(0.0, 1.0, 0.94)[k % 3] * size[k // 3] for k in range(n)])
    else:
        rise = np.array([1.0 if k % 2 else 0.0 for k in range(n)]) * np.array([rng.uniform(0.8, 1.2) for _ in range(n)])
    P = [[] for _ in range(7)]
    for k, l in enumerate(la):
        u = float(curve(list(line), np.array(abs(l))))
        q = 1 - abs(l) / wide  # 1 at the chin, 0 at the ear
        full = float(smooth(0.0, 0.35, q))
        bot = lerp(u - 5, -64, float(smooth(-0.04, 0.42, q)))
        r = ridge * (rise[k] - 0.35)
        th = thick * lerp(0.35, 1.0, full)
        ln = length * lerp(0.0, 1.0, float(smooth(0.18, 0.75, q))) * lerp(1.0, 0.55 + 0.45 * rise[k], 0.55)
        down = vec(0, 0.05, -1) * ln
        P[0].append(head.at(l, u + 1.5, -0.006))
        P[1].append(head.at(l, u - 2, th * 0.62 + r * 0.5))
        P[2].append(head.at(l, lerp(u, bot, 0.45), th + r))
        P[3].append(head.at(l, bot, th * 1.05 + r) + down * 0.42)
        P[4].append(head.at(l * 0.94, bot, th * 0.55) * 1.0 + down * (0.92 + 0.10 * rise[k]))
        P[5].append(head.at(l * 0.86, bot - 6, 0.004) + down * 0.45)
        P[6].append(head.at(l * 0.80, min(bot - 10, -70), -0.012))
    p = loft([np.array(r) for r in P], slot, loop=False, rnd=rnd)
    j = 2 * (n - 1) + n // 2
    if unit(face_area(p.v, p.f[j])) @ FRONT < 0:
        p.flip()
    p.crease = (24, 100)
    tint = [rng.uniform(0.25, 0.75) for _ in range(clumps + 1)]
    if rnd is None:
        p.rnd = [tint[(i % (n - 1)) // per] for i in range(len(p.f))]
    p.tone = np.tile(1 - 0.34 * (1 - np.clip(rise, 0, 1)), 7) * np.repeat([0.9, 0.95, 1, 1, 0.9, 0.7, 0.6], n)
    return p.rigid("head")


def side_hair(head, slot, top=((0, 0), (72, 16), (100, 22), (140, 16), (180, 12)), low=((0, 0), (72, 2), (84, -14), (96, 2), (112, -8), (140, -26), (180, -30)), start=72, thick=0.022, clumps=9, ridge=0.012, seed=5):
    """Hair for a bald crown: a sculpted band from temple to temple round the back of the head."""
    rng = random.Random(seed)
    n = clumps * 2 + 1
    la = np.linspace(start, 360 - start, n)
    rise = np.array([1.0 if k % 2 else 0.0 for k in range(n)]) * np.array([rng.uniform(0.7, 1.2) for _ in range(n)])
    P = [[] for _ in range(6)]
    for k, l in enumerate(la):
        a = l if l <= 180 else l - 360
        hi, lo = float(curve(list(top), np.array(abs(a)))), float(curve(list(low), np.array(abs(a))))
        end = min(k, n - 1 - k)
        th = thick * (0.0 if end == 0 else 0.75 if end == 1 else 1.0)
        r = ridge * (rise[k] - 0.4) * (end > 0)
        hi += 5 * (rise[k] - 0.4)
        lo -= 6 * (rise[k] - 0.4)
        for i, (q, w, x) in enumerate(((0.0, 0.0, -0.008), (0.07, 0.62, 0), (0.42, 1.0, 0), (0.80, 1.0, 0), (0.97, 0.60, 0), (1.0, 0.0, -0.010))):
            P[i].append(head.at(a, lerp(hi, lo, q), th * w + r * w + x))
    p = loft([np.array(r) for r in P], slot, loop=False)
    if unit(face_area(p.v, p.f[2 * (n - 1) + n // 2])) @ FRONT > 0:
        p.flip()
    tint = [rng.uniform(0.25, 0.75) for _ in range(clumps + 1)]
    p.rnd = [tint[(i % (n - 1)) // 2] for i in range(len(p.f))]
    p.tone = np.tile(1 - 0.34 * (1 - np.clip(rise, 0, 1)), 6)
    p.crease = (24, 180)
    return p.rigid("head")


def moustache(head, slot, w=0.082, drop=0.030, thick=0.017, width=0.036, z=-0.017, lift=0.010, curl=0.0, segs=7, rnd=0.6):
    """Two chunky halves that sweep out from under the nose. curl > 0 turns the ends up."""
    out = []
    z0 = head.c[2] + head.nose_z + z
    for s in (1, -1):
        g = [(0.003, 0.004, 0.55), (w * 0.30, 0.000, 1.15), (w * 0.66, -drop * 0.55, 1.05), (w * 0.92, -drop + curl * 0.55, 0.75), (w, -drop * 0.85 + curl, 0.5)]
        pts = [head.on_face(s * x, z0 + dz, lift * k) for x, dz, k in g]
        q = lock(pts, width, thick, slot, center=head.c, segs=segs, profile=((0, 0.55), (0.28, 1.0), (0.65, 0.78), (1, 0.0)), rnd=rnd)
        out.append(q.rigid("head"))
    return out


def glasses(head, r=0.050, rim="metal_brass", tube=0.0040, out=0.020, n=14, dz=-0.002, dx=0.002, ear=(90, -0.030)):
    """Little round spectacles: two rims, a bridge and the arms."""
    parts, ends = [], []
    ex, ez = head.eye
    for s in (1, -1):
        x, z = s * (ex + dx), head.c[2] + ez + dz
        nor = unit(lerp(FRONT, head.front_normal(x, z), 0.75))
        o = head.front(x, z) + nor * out
        parts.append(torus(o, r, (tube * 1.1, tube * 1.3), rim, n=n, m=3, axis=nor))
        side = unit(np.cross(UP, nor))
        ends.append((o - side * s * r, o + side * s * r, s))
    a, b = ends[0][0], ends[1][0]
    m = (a + b) / 2 + vec(0, -0.004, 0.010)
    parts.append(loft(limb_rings(spline([a, m, b], 5), [tube] * 5, 4, UP), rim))
    for _, e, s in ends:
        back = head.at(s * (ear[0] - 3), math.degrees(math.atan2(ear[1], 0.17)), 0.002)
        way = [e]
        for t in (0.35, 0.62, 0.84):  # the arms run along the temple, never through it
            q = lerp(e, back, t) + vec(0, 0, 0.004 * math.sin(math.pi * t))
            far = np.linalg.norm(head.radial(q - head.c) - head.c) + 0.0065
            way.append(head.c + unit(q - head.c) * max(far, np.linalg.norm(q - head.c)))
        parts.append(loft(limb_rings(way + [back], [tube * 0.9] * 5, 4, UP), rim))
    for q in parts:
        q.rigid("head")
        q.keep = 0.4
    return parts


def bun(head, at, r, slot, n=12, tie=None, seed=4, turns=1.5, axis=None):
    """Coiled bun: a squashed ball with a spiral groove."""
    c = head.at(*at)
    ax = unit(c - head.c) if axis is None else unit(axis)
    u = unit(np.cross(ax, LEFT))
    w = np.cross(ax, u)
    rings = []
    m = 7
    a = 2 * math.pi * np.arange(n) / n
    for j in range(m):
        t = j / (m - 1)
        b = lerp(-0.42 * math.pi, 0.40 * math.pi, t)
        groove = 1 + 0.085 * np.sin(turns * 2 * a + t * math.pi * 3.2)
        k = r * math.cos(b) * groove
        rings.append(c + np.outer(np.cos(a) * k, u) + np.outer(np.sin(a) * k, w) + ax * (r * 0.62 + r * 0.86 * math.sin(b)))
    p = loft(rings, slot, cap1=0.004)
    p.crease = (20, 180)
    p.tone = np.append(np.concatenate([0.78 + 0.22 * smooth(-1, 0.6, np.sin(turns * 2 * a + j / (m - 1) * math.pi * 3.2)) for j in range(m)]), 1.0)
    parts = [p.rigid("head")]
    if tie:
        parts.append(torus(c + ax * r * 0.26, r * 0.90, (0.010, 0.012), tie, n=n, m=4, axis=ax).rigid("head"))
    return parts


def braid(path, slot, r=0.027, n=7, links=6, tie="cloth_coral", at=None, plump=False):
    """Plait along a path: fat links that swing left and right, a tie and a loose tip. at(points) -> weights.
    plump: three loops per link, tilted to and fro like strands that cross, for a plait seen from close by."""
    m = links * 2 + 1
    P = spline(path, m + 3)
    T = tangents(P)
    out = unit(np.cross(T, LEFT))
    if out[len(out) // 2] @ FRONT > 0 and path[0][1] > 0:
        out = -out
    rings, tone = [], []
    a = 2 * math.pi * np.arange(n) / n
    for i in range(m):
        t = i / (m - 1)
        k = r * lerp(1.0, 0.72, t) * (1.12 if i % 2 else 0.74)
        side = unit(np.cross(out[i], T[i]))
        o = P[i] + side * r * 0.24 * (1 if (i // 2) % 2 else -1) * (i % 2)
        rings.append(o + np.outer(np.cos(a) * k * 1.12, side) + np.outer(np.sin(a) * k * 0.86, out[i]))
        tone += [1.0 if i % 2 else 0.66] * n
    if plump:
        Q, m2 = spline(path, 240), 239 * (m - 1) / (m + 2)
        TQ = tangents(Q)
        rings, tone = [], []
        for j in range(links * 3 + 1):
            g, h = divmod(j, 3)
            t = (g + (0.0, 0.30, 0.70)[h]) / links
            i = int(round(t * m2))
            sg = 1 if g % 2 else -1
            k = r * lerp(1.0, 0.72, t) * (0.80, 1.10, 1.06)[h]
            ob = unit(np.cross(TQ[i], LEFT))
            ob = ob if ob @ out[0] > 0 else -ob
            side = unit(np.cross(ob, TQ[i]))
            o = Q[i] + side * r * 0.20 * sg * (h > 0)
            lean = np.outer(np.cos(a) * k * 0.42 * (sg if h else 0.0), TQ[i])
            rings.append(o + np.outer(np.cos(a) * k * 1.12, side) + np.outer(np.sin(a) * k * 0.88, ob) + lean)
            tone += [(0.70, 0.96, 1.0)[h]] * n
    q = loft(rings, slot, cap0=0.0, cap1=0.0)
    q.tone = np.array(tone + [0.7, 0.7])
    q.crease = (24, 180)
    e = P[m - 1]
    d = T[m - 1]
    parts = [q, torus(e, r * 0.58, (r * 0.26, r * 0.36), tie, n=7, m=4, axis=d)]
    side = unit(np.cross(out[m - 1], d))
    parts.append(loft([e + np.outer(np.cos(a) * r * k * 1.1, side) + np.outer(np.sin(a) * r * k * 0.8, out[m - 1]) + d * r * h for k, h in ((0.44, 0.0), (0.80, 0.9), (0.58, 1.7))], slot, cap1=r * 0.9))
    for p in parts:
        p.loose = True
        p.skin(at(p.v))
        p.sway = 0.25 * smooth(0.0, 1.0, np.linalg.norm(p.v - P[0], axis=1) / max(np.linalg.norm(P[-1] - P[0]), 1e-3))
    parts[1].sway = np.zeros(len(parts[1].v))  # the wind blows cloth about, but not hair: the tie would drift away from the plait
    return parts


def needle(a, b, mat="wood", knob="cloth_coral", r=0.0042):
    """Knitting needle from a to b with a round knob at a."""
    a, b = np.asarray(a, dtype=float), np.asarray(b, dtype=float)
    return [loft(limb_rings([a, lerp(a, b, 0.9)], [r, r * 0.9], 5, UP), mat, cap1=b, rnd=0.5).rigid("head"), ball(a, r * 2.5, knob, 7, 5, rnd=0.6).rigid("head")]


def puff(at, r, slot, n=12, m=7, lumps=0.10, seed=5, squash=(1, 1, 1)):
    """Round cloud of curls."""
    rng = random.Random(seed)
    d = [unit(vec(rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0, 1))) for _ in range(26)]
    b = ball((0, 0, 0), 1.0, slot, n=n, m=m)
    v = unit(b.v)
    k = np.max(np.stack([smooth(0.70, 1.0, v @ q) for q in d]), axis=0)
    b.v = np.asarray(at) + v * (r * (1 - lumps + 2 * lumps * k))[:, None] * np.asarray(squash)
    b.tone = 0.74 + 0.26 * k
    b.crease = (25, 180)
    return b.rigid("head")


# ------------------------------------------------------------------ waders, dungarees
def stripes(piece, slots, body, arm):
    """Knitted stripes on a top(). body: one digit (index into slots) per row from the turned-in hem to the neck,
    arm: one per sleeve section from the armhole to the wrist."""
    piece.mat = [slots[int(body[r] if r >= 0 else arm[s])] for r, s in zip(piece.row, piece.sec)]
    return piece


def wader_top(rig, mat, z0=0.575, z1=0.815, front=0.085, back=0.035, grow=0.020, n=20, p=2.25, thick=0.010):
    """Chest part of waders or dungarees: a tube round the trunk, higher in front, low under the arms."""
    dz = lambda t: front * smooth(0.30, 0.92, np.cos(t)) + back * smooth(0.30, 0.92, -np.cos(t))
    rings = [rig.ring(z0, grow - 0.016, n, p), rig.ring(z0 + 0.022, grow - 0.001, n, p), rig.ring(lerp(z0, z1, 0.42), grow + 0.002, n, p), rig.ring(lerp(z0, z1, 0.70), grow, n, p, dz=lambda t: 0.35 * dz(t)), rig.ring(z1, grow - 0.003, n, p, dz=dz),
             rig.ring(z1 - 0.003, grow - 0.003 - thick - 0.006, n, p, dz=dz)]
    q = loft(rings, mat)
    q.crease = (180, 70)
    q.hide = 0.03
    return q.skin(lambda P: rig.trunk(P[:, 2]))


def braces(rig, src, mat, z_front, z_back, x=0.085, xb=0.060, width=0.030, button="metal_brass", n=13):
    """Left shoulder strap from the bib over the shoulder to the back (mirror it for the other side)."""
    S = rig.S
    y = lambda z, g=0.03: rig.girth(z, g)
    yf, yb = y(z_front), y(z_back)
    g = [vec(x, yf[3] - yf[1], z_front - 0.022), vec(x * 1.02, yf[3] - yf[1], z_front + 0.030), vec(x * 1.06, -0.085, S[2] + 0.030), vec(x * 1.02, 0.004, S[2] + 0.085), vec(lerp(x, xb, 0.4), 0.090, S[2] + 0.030),
         vec(lerp(x, xb, 0.8), yb[3] + yb[2], z_back + 0.040), vec(xb, yb[3] + yb[2], z_back - 0.015)]
    p = strip(g, src, width, 0.008, mat, n=n, lift=0.002)
    out = [p]
    if button:
        i = 1
        c = p.v[4 * i:4 * i + 4].mean(0)
        out.append(ball(c + vec(0, -0.009, 0), (0.011, 0.006, 0.011), button, 7, 4, rnd=0.5).weights_from(p))
    return out


def round_neck(pts):
    """Guide for a strap that goes once round the neck: the left half is given, up to the middle of the back."""
    pts = [np.asarray(q, dtype=float) for q in pts]
    return pts + [q * vec(-1, 1, 1) for q in pts[-2::-1]]


def tassels(src, ring, mat, size=(0.0065, 0.030), every=1, seed=9):
    """Little wool tassels along the hem of a drape. ring: indices of its hem vertices."""
    rng = random.Random(seed)
    parts = []
    c = src.v[ring].mean(0)
    for j, i in enumerate(ring):
        if j % every:
            continue
        o = src.v[i] + vec(0, 0, 0.004)
        out = unit((o - c) * vec(1, 1, 0))
        r, ln = size[0], size[1] * rng.uniform(0.85, 1.15)
        d = unit(vec(0, 0, -1) + out * 0.10)
        q = loft(limb_rings([o, o + d * ln * 0.45], [r * 0.60, r * 1.15], 3, out), mat, cap1=o + d * ln, rnd=rng.uniform(0.35, 0.65))
        q.w = {k: np.full(len(q.v), float(a[i])) for k, a in src.w.items()}
        q.sway = src.sway[i] + 0.35 * smooth(0, ln, (q.v - o) @ d)
        q.hide = 0
        parts.append(q)
    return merge(parts)


def thread_fringe(src, ring, mat, length=0.024, per=5, seed=9):
    """A soft, close row of short wool threads along the hem of a drape. ring: indices of its hem vertices.
    Neighbours touch at the top and part only towards their blunt ends, so the row reads as one soft edge and never as spikes."""
    rng = random.Random(seed)
    c = src.v[ring].mean(0)
    V, F, tone, rnd, sway = [], [], [], [], []
    W = {k: [] for k in src.w}
    for i, j in zip(ring, ring[1:] + ring[:1]):
        a, b = src.v[i], src.v[j]
        n = max(2, round(per * float(np.linalg.norm(b - a)) / 0.046))
        for k in range(n):
            u0, u1 = k / n, (k + 1) / n
            ln = length * rng.uniform(0.86, 1.12)
            m = lerp(a, b, (u0 + u1) / 2)
            out = unit((m - c) * vec(1, 1, 0))
            down = unit(vec(0, 0, -1) + out * 0.16) * ln
            lean = (b - a) * rng.uniform(-0.12, 0.12) / n
            base = len(V)
            for u, low in ((u0, 0), (u1, 0), (lerp(u1, (u0 + u1) / 2, 0.30), 1), (lerp(u0, (u0 + u1) / 2, 0.30), 1)):
                V.append(lerp(a, b, u) + vec(0, 0, 0.003) + (down + lean) * low)
                tone.append((0.97 if low else 0.80) * (1.0 if k % 2 else 0.93))
                sway.append(lerp(src.sway[i], src.sway[j], u) + 0.30 * low)
                for q, x in src.w.items():
                    W[q].append(lerp(float(x[i]), float(x[j]), u))
            F.append((base, base + 1, base + 2, base + 3))
            rnd.append(rng.uniform(0.35, 0.65))
    p = Piece(V, F, mat, rnd=rnd)
    f = p.f[0]
    if face_area(p.v, f) @ ((p.v[list(f)].mean(0) - c) * vec(1, 1, 0)) < 0:
        p.flip()
    p.w = {k: np.array(x) for k, x in W.items()}
    p.sway, p.tone, p.hide = np.array(sway), np.array(tone), 0
    return p


# Arms and back in the poses the game uses most, right side mirrored: (axis, degrees) in front of the parent bone
CLOTH_POSES = (
    {},
    {"arm_l": ((0.03, 0.96, -0.27), 45), "forearm_l": ((-0.65, 0.05, -0.76), 13)},  # stands, arms down
    {"spine": ((1, 0, 0), 10), "chest": ((1, 0, 0), 13), "arm_l": ((0.15, 0.31, -0.94), 54), "forearm_l": ((-0.64, 0.02, -0.77), 43)},  # sits, hands in the lap
    {"arm_l": ((-0.42, 0.78, -0.46), 56), "forearm_l": ((-0.65, 0.05, -0.76), 30)},  # walks, arm forward
    {"arm_l": ((0.42, 0.90, -0.10), 50), "forearm_l": ((-0.65, 0.05, -0.76), 12)},  # walks, arm back
    {"arm_l": ((0.0, 0.0, -1.0), 60), "forearm_l": ((-0.64, 0.02, -0.77), 40)},  # reaches forward
    ((3, 8, 10, 14), (10, 114, -86, 40)), ((3, 8, 10, 14), (14, 62, -50, 52)), ((3, 8, 10, 14), (90, 9, 2, 4)),  # waves with the right hand, on the way there, points
    (30, 20, -22, 66), (6, 134, -60, 10),  # talks with both hands, cheers
)


def turn(axis, deg):
    a, d = unit(np.array(axis, dtype=float)), rad(deg)
    K = np.array([[0, -a[2], a[1]], [a[2], 0, -a[0]], [-a[1], a[0], 0]])
    return np.eye(3) + math.sin(d) * K + (1 - math.cos(d)) * K @ K


def gesture(rig, forward, outward, inward, bend):
    """Left arm for the four numbers the game writes its gestures with (HumanRigGestures.cs): degrees from an arm that hangs
    straight down."""
    C = np.array([[-1.0, 0, 0], [0, 0, 1], [0, -1, 0]])  # these axes to Unity's
    d = C @ rig.arm_dir
    a = np.cross(d, (0, -1.0, 0))
    hang = turn(a, math.degrees(math.atan2(np.linalg.norm(a), -d[1])))
    arm = turn((1, 0, 0), -forward) @ turn((0, 0, 1), -outward) @ turn((0, 1, 0), inward) @ hang
    return {"arm_l": C.T @ arm @ C, "forearm_l": C.T @ hang.T @ turn((1, 0, 0), -bend) @ hang @ C}


def bones_in(rig, turns):
    """{bone: 4x4} for a pose: turns for the left side, which the right one mirrors; or the four numbers of a gesture for both
    arms; or (numbers for the left, numbers for the right)."""
    side = np.diag([-1.0, 1, 1])
    if isinstance(turns, dict):
        turns = {b: turn(*t) for b, t in turns.items()}
        other = turns
    else:
        left, right = turns if isinstance(turns[0], tuple) else (turns, turns)
        turns, other = gesture(rig, *left), gesture(rig, *right)
    turns = dict(turns, **{b[:-2] + "_r": side @ t @ side for b, t in other.items() if b.endswith("_l")})
    M = {}
    for b, up, at in rig.joints():
        m = np.eye(4)
        if b in turns:
            m[:3, :3] = turns[b]
            m[:3, 3] = np.asarray(at, dtype=float) - m[:3, :3] @ np.asarray(at, dtype=float)
        M[b] = (M[up] if up else np.eye(4)) @ m
    return M


def hold_out(cloth, below, rig, poses=CLOTH_POSES, gap=0.009, rounds=7, stay=6e-5, count=(1.5, 1.5, 3, 1, 1, 1, 1, 0.6, 0.6, 1, 0.4), calm=0, far=0.030):
    """Weights that keep a cloth outside the layer it lies on, in all the poses.

    A shawl that follows the arms in its own way sinks into the blouse at the armpits, and the blouse sticks out in white points.
    Here every pose is tried: where the cloth would sink in, it is pushed out (its neighbours come along a little), and then the
    weights are worked out that bring each vertex closest to those spots in all poses together, with four bones at most. What the
    weights cannot reach is made up by moving the vertex a little in the shape at rest.
    stay: how strongly the old weights are kept, count: how much each pose matters. calm: how many times sharp folds are
    smoothed in each pose before that (the cloth hangs from arm to chest in a round fold; its own lining would cut a sharp one).
    far: the most a vertex may move in the shape at rest. The best of all rounds is kept."""
    from itertools import combinations
    from mathutils import Vector
    from mathutils.bvhtree import BVHTree
    o = cloth.outer
    n = len(o.v)
    keep = [b for b in below.w if max(np.max(below.w[b]), np.max(o.w[b]) if b in o.w else 0) > 0.02]
    names = sorted(set(keep) | {b for b in o.w if np.max(o.w[b]) > 0.02})
    W = np.stack([o.w[b] if b in o.w else np.zeros(n) for b in names], axis=1)
    W = W / W.sum(1, keepdims=True)
    B = np.stack([below.w[b] if b in below.w else np.zeros(len(below.v)) for b in names], axis=1)
    B = B / np.maximum(B.sum(1, keepdims=True), 1e-9)
    Hb = np.concatenate([below.v, np.ones((len(below.v), 1))], axis=1)
    nb = o.neighbours()
    avg = lambda X: np.stack([X[k].mean(0) for k in nb])
    spots = [(i,) for i in range(n)] + sorted({tuple(sorted(e)) for q in o.f for e in zip(q, q[1:] + q[:1])}) + [tuple(q) for q in o.f]
    # only what the cloth covers counts: a forearm in the lap must not lift the hem
    tree = BVHTree.FromPolygons([tuple(q) for q in o.v], [tuple(q) for q in o.f])
    under = []
    for q in below.f:
        c, a = below.v[list(q)].mean(0), unit(face_area(below.v, q))
        if tree.ray_cast(Vector(c - a * 0.015), Vector(a), 0.12)[0] is not None:
            under.append(tuple(q))
    face = Piece(o.v, o.f, "x")
    at = [[f for f, q in enumerate(o.f) if i in q] for i in range(n)]
    Ms = [np.stack([bones_in(rig, t)[b] for b in names]) for t in poses]
    root = np.repeat(np.sqrt(np.array(count[:len(Ms)], dtype=float)), 3)
    rest = o.v.copy()
    least, kept = np.inf, None
    for step in range(rounds + 1):
        H = np.concatenate([o.v, np.ones((n, 1))], axis=1)
        A = np.concatenate([np.einsum("bij,vj->vib", M[:, :3], H) for M in Ms], axis=1) * root[None, :, None]  # vertex, 3 * pose, bone
        goal, sunk, loss = [], [], 0.0
        for M, much in zip(Ms, count):
            X = np.einsum("vb,bij,vj->vi", W, M[:, :3], H)
            Y = np.einsum("vb,bij,vj->vi", B, M[:, :3], Hb)
            tree = BVHTree.FromPolygons([tuple(q) for q in Y], under)
            if calm:
                turn = np.einsum("vb,bij->vij", W, M[:, :3, :3])
                own = np.einsum("vij,vj->vi", turn, avg(rest) - rest)
                free = smooth(0.0, 0.06, rest[:, 2].max() - rest[:, 2])[:, None]
                for _ in range(calm):
                    face.v = X
                    N, bend = face.normals(), avg(X) - X - own
                    flat = np.array([unit(face_area(X, q)) for q in o.f])
                    sharp = np.array([min(flat[f] @ N[i] for f in at[i]) for i in range(n)])
                    k = smooth(0.92, 0.70, sharp) * ((bend * N).sum(1) > 0)  # folded inwards
                    k = np.maximum(k, 0.8 * avg(k[:, None])[:, 0])
                    X = X + bend * 0.5 * free * k[:, None]
            D = np.zeros_like(X)
            for it in range(24):
                face.v = X + D
                N = face.normals()
                N = unit(N + avg(N))
                push = np.zeros(n)
                for ids in spots:
                    k = list(ids)
                    p, m = face.v[k].mean(0), unit(N[k].mean(0))
                    deep = tree.ray_cast(Vector(p + m * 0.05), Vector(-m), 0.05 + gap)[3]
                    if deep is not None:
                        need = 0.05 + gap - deep
                        push[k] = np.maximum(push[k], need * (1.0 if len(k) == 1 else 0.7))
                if it == 0:
                    sunk.append(max(0.0, float(push.max()) - gap) * 1000)
                    loss += much * float((np.maximum(push - gap * 0.7, 0) ** 2).sum()) * 1e4
                    if step == rounds:
                        break
                if it < 23:
                    D = D + N * push[:, None]
                    D = D + (avg(D) - D) * 0.30
                else:
                    D = D + N * push[:, None]
            goal.append(X + D)
        print(f"  HOLD {step}: sinks in at most, pose by pose, mm:", *(f"{x:.1f}" for x in sunk), f"| loss {loss:.2f} | shape at rest moved by {np.linalg.norm(o.v - rest, axis=1).max() * 1000:.1f} mm at most")
        if loss < least:
            least, kept = loss, (o.v.copy(), W.copy())
        if step == rounds:
            break
        T = np.concatenate(goal, axis=1) * root
        best, cost = W.copy(), np.full(n, np.inf)
        for size in (1, 2, 3, 4):
            for S in combinations(range(len(names)), size):
                a, w0 = A[:, :, S], W[:, S]
                K = np.zeros((n, size + 1, size + 1))
                K[:, :size, :size] = np.einsum("vib,vic->vbc", a, a) + np.eye(size) * stay
                K[:, :size, size] = K[:, size, :size] = 1
                r = np.concatenate([np.einsum("vib,vi->vb", a, T) + stay * w0, np.ones((n, 1))], axis=1)
                w = np.linalg.solve(K, r[..., None])[:, :size, 0]
                e = ((np.einsum("vib,vb->vi", a, w) - T) ** 2).sum(1) + stay * (((w - w0) ** 2).sum(1) + (W ** 2).sum(1) - (w0 ** 2).sum(1))
                ok = (w.min(1) >= -1e-9) & (e < cost)
                cost[ok] = e[ok]
                best[ok] = 0
                best[np.ix_(np.nonzero(ok)[0], S)] = w[ok]
        W = best if step >= rounds - 2 else best + (avg(best) - best) * 0.35
        left = (T - np.einsum("vib,vb->vi", A, W)).reshape(n, len(Ms), 3)
        R = np.stack([np.einsum("vb,bij->vij", W, M[:, :3, :3]) for M in Ms], axis=1) * root[::3][None, :, None, None]
        K = np.einsum("vpki,vpkj->vij", R, R) + np.eye(3) * 1.5
        d = np.linalg.solve(K, (np.einsum("vpki,vpk->vi", R, left) - 1.5 * (o.v - rest))[..., None])[..., 0]  # never far from the cut of the cloth
        d = o.v + d * smooth(0.0, 0.12, rest[:, 2].max() - rest[:, 2])[:, None] - rest
        o.v = rest + d * np.minimum(1.0, far / np.maximum(np.linalg.norm(d, axis=1, keepdims=True), 1e-9))
    o.v, W = kept
    o.w = {b: W[:, i].copy() for i, b in enumerate(names)}
    cloth.v = cloth.v + np.concatenate([o.v - rest, (o.v - rest)[cloth.src]])
    cloth.w = {b: np.concatenate([a, a[cloth.src]]) for b, a in o.w.items()}
    return cloth


def vee(src, tip, top, half, mat, lift=0.0015, rows=4, cols=4, rise=0.012):
    """The blouse that shows in the neckline of a wrapped shawl: a triangle from tip (x, z) up to a line at height top."""
    rings = []
    for j in range(1, rows + 1):
        t = j / rows
        rings.append(np.array([front_of(src, lerp(tip[0], 0, t) + u * half * t, lerp(tip[1], top, t), lift)[0] for u in np.linspace(-1, 1, cols + 1)]))
    rings.append(rings[-1] + vec(0, 0.004, rise))
    q = loft(rings, mat, cap0=front_of(src, tip[0], tip[1], lift)[0], loop=False, out=FRONT)
    q.hide = 0
    return q.weights_from(src)


def brooch(src, x, z, r=0.018, rim="metal_brass", gem="cloth_coral", n=8):
    """Round pin that lies flat on the cloth."""
    o, nor = front_of(src, x, z)
    u = unit(np.cross(UP, nor))
    w = np.cross(nor, u)
    c, s = circle(n)
    ring = lambda k, h: o + np.outer(c * k, u) + np.outer(s * k, w) + nor * h
    parts = [loft([ring(r, -0.003), ring(r, 0.005), ring(r * 0.70, 0.007), ring(r * 0.62, 0.005)], rim, rnd=0.5), loft([ring(r * 0.66, 0.004), ring(r * 0.46, 0.0095)], gem, cap1=o + nor * 0.0115, rnd=0.6)]
    for q in parts:
        q.w = {k: np.full(len(q.v), float(a.mean())) for k, a in q.weights_from(src).w.items()}
    return parts


# ------------------------------------------------------------------ belongings
def bow(rig, src, at, mat, size=0.050, tails=(0.13, 0.11), up=UP, seed=6, side=1):
    """Apron strings tied at the back: two loops, a knot and two tails."""
    o = np.asarray(at, dtype=float)
    out = vec(0, side, 0)
    parts = []
    for s in (1, -1):
        g = [o + out * 0.004, o + vec(s * size * 0.55, side * 0.022, size * 0.42), o + vec(s * size * 1.05, side * 0.026, size * 0.10), o + vec(s * size * 0.60, side * 0.022, -size * 0.30), o + out * 0.006]
        parts.append(loft(limb_rings(spline(g, 7), [(0.004, 0.012), (0.005, 0.015), (0.005, 0.017), (0.005, 0.018), (0.005, 0.017), (0.005, 0.014), (0.004, 0.010)], 4, out), mat, rnd=0.5))
        ln = tails[0 if s > 0 else 1]
        g = [o + out * 0.006, o + vec(s * 0.020, side * 0.016, -ln * 0.45), o + vec(s * 0.030, side * 0.010, -ln)]
        t = loft(limb_rings(spline(g, 4), [(0.004, 0.010), (0.004, 0.012), (0.004, 0.013), (0.003, 0.013)], 4, out), mat, cap1=0.0, rnd=0.5)
        t.sway = 0.35 * smooth(0, ln, o[2] - t.v[:, 2])
        parts.append(t)
    parts.append(ball(o + out * 0.010, (0.013, 0.010, 0.012), mat, 6, 4, rnd=0.5))
    for q in parts:
        q.weights_from(src)
        w = {k: np.full(len(q.v), float(a.mean())) for k, a in q.w.items()}
        q.w = w
    return parts


def spot(src, at, out, r, mat, n=7, lift=0.0022, seed=0, squash=1.0):
    """Flat splash of paint or flour on a surface: a fan with an uneven edge."""
    from mathutils import Vector
    rng = random.Random(seed)
    tree, _ = src.bvh()
    out = unit(out)
    u = unit(np.cross(UP, out))
    w = np.cross(out, u)
    P = []
    a0 = rng.random() * 6
    for k in range(n + 1):
        q = np.zeros(3)
        if k:
            a = a0 + 2 * math.pi * k / n
            rr = r * rng.uniform(0.72, 1.18)
            q = u * math.cos(a) * rr + w * math.sin(a) * rr * squash
        hit = tree.ray_cast(Vector(np.asarray(at) + q + out * 0.10), Vector(-out), 0.30)
        if hit[0] is None:
            return []
        nor = np.array(hit[1])
        nor = nor if nor @ out > 0 else -nor
        P.append(np.array(hit[0]) + nor * (lift if k == 0 else lift * 0.55))
    f = [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)]
    p = Piece(P, f, mat, rnd=0.5)
    if face_area(p.v, p.f[0]) @ out < 0:
        p.flip()
    p.weights_from(src)
    return [p]


def brush(at, d, length=0.120, mat="wood", tip="cloth_teal", r=0.0045):
    """Paint brush sticking out of a pocket."""
    d = unit(d)
    at = np.asarray(at, dtype=float)
    return [loft(limb_rings([at, at + d * length * 0.72], [r, r * 0.8], 5, FRONT), mat, rnd=0.4), loft(limb_rings([at + d * length * 0.72, at + d * length * 0.80], [r * 1.2, r * 1.3], 5, FRONT), "metal_iron", rnd=0.5),
            loft(limb_rings([at + d * length * 0.80, at + d * length * 0.90], [r * 1.4, r * 1.6], 5, FRONT), tip, cap1=0.012, rnd=0.6)]


def lantern(at, r=0.032, h=0.074, frame="metal_brass", glass="glass_warm"):
    """Small storm lantern hanging from a belt."""
    at = np.asarray(at, dtype=float)
    n = 8
    R = lambda z, k: hring(at[2] + z, k, k, cx=at[0], cy=at[1], n=n, p=2.0)
    base = loft([R(-h, r * 0.86), R(-h + 0.004, r), R(-h + 0.014, r), R(-h + 0.018, r * 0.78)], frame, cap0=0.0)
    gl = loft([R(-h + 0.016, r * 0.70), R(-h * 0.55, r * 0.92), R(-0.024, r * 0.66)], glass)
    top = loft([R(-0.026, r * 0.78), R(-0.022, r * 1.02), R(-0.010, r * 0.62), R(-0.002, r * 0.40)], frame, cap1=0.004)
    ear = torus(at + vec(0, 0, 0.010), (r * 0.42, r * 0.42), 0.0036, frame, n=8, m=3, axis=(0, 1, 0))
    for q in (base, gl, top, ear):
        q.wear = 0.4
    return [base, gl, top, ear]


def pan_flute(at, n=5, mat="straw", tie="cloth_coral", r=0.0085, sides=5):
    """Reed pipes on a cord, for the chest."""
    at = np.asarray(at, dtype=float)
    parts = []
    for i in range(n):
        x = (i - (n - 1) / 2) * r * 1.95
        ln = lerp(0.082, 0.046, i / (n - 1))
        o = at + vec(x, 0, 0)
        parts.append(loft([hring(o[2] - ln, r, r, cx=o[0], cy=o[1], n=sides, p=2), hring(o[2], r, r, cx=o[0], cy=o[1], n=sides, p=2), hring(o[2] - 0.001, r * 0.6, r * 0.6, cx=o[0], cy=o[1], n=sides, p=2)], mat, cap0=0.0, cap1=-0.010, rnd=0.3 + 0.1 * i))
    w = n * r * 0.98 + 0.004
    for z in (-0.016, -0.036):
        parts.append(loft([hring(at[2] + z + q, w + k, r + 0.0015 + k, cx=at[0], cy=at[1], n=8, p=4) for q, k in ((-0.005, -0.002), (0, 0.0025), (0.005, -0.002))], tie, rnd=0.5))
    m = merge(parts)
    m.crease = (180, 60)
    return m


def pinwheel(at, d, face, r=0.050, stick=0.150, mats=("cloth_coral", "cloth_cream", "cloth_teal", "cloth_mustard")):
    """Paper windmill on a stick. face: direction it looks to."""
    at, d, f = np.asarray(at, dtype=float), unit(d), unit(face)
    f = unit(f - d * (f @ d))
    u = np.cross(d, f)
    c = at + d * stick + f * 0.008
    parts = [loft(limb_rings([at, at + d * (stick + 0.008)], [0.0042, 0.0038], 5, f), "wood", cap1=0.001)]
    for k in range(4):
        a = math.pi / 2 * k + 0.35
        x, y = u * math.cos(a) + d * math.sin(a), -u * math.sin(a) + d * math.cos(a)
        V = [c, c + x * r, c + x * r * 0.92 + y * r * 0.72 + f * 0.003, c + x * r * 0.42 + y * r * 0.42 + f * 0.022, c + f * 0.012]
        F = [(0, 1, 2, 3), (0, 3, 4)]
        q = Piece(V + [v - f * 0.002 for v in V], F + [tuple(i + 5 for i in g[::-1]) for g in F], mats[k % len(mats)], rnd=0.5)
        if unit(face_area(q.v, q.f[0])) @ f < 0:
            q.flip()
        parts.append(q)
    parts.append(ball(c + f * 0.013, (0.007, 0.007, 0.007), "metal_brass", 6, 4))
    m = merge(parts)
    m.hide = 0
    return m


def lute(at, axis, out, length=0.225, w=0.086, d=0.036, neck=0.180, body="leather_dark", front="leather_tan", strings="cloth_cream", bone="chest"):
    """Small round-backed lute slung on the back. axis: from the belly to the pegs, out: away from the wearer."""
    at, out = np.asarray(at, dtype=float), unit(out)
    ax = unit(np.asarray(axis, dtype=float) - out * (np.asarray(axis, dtype=float) @ out))
    side = np.cross(ax, out)
    n = 14
    c, s = circle(n)
    # an egg: broad below, narrow towards the neck
    egg = np.stack([c * (length / 2) + 0.014 * c ** 2, s * w * (1 - 0.32 * c)], axis=1)
    ring = lambda k, h: at + np.outer(egg[:, 0] * k, ax) + np.outer(egg[:, 1] * k, side) + out * h
    parts = [loft([ring(0.45, -d), ring(0.86, -d * 0.60), ring(1.0, 0.0), ring(0.985, 0.009), ring(0.90, 0.010)], body, cap0=0.002),
             loft([ring(0.905, 0.0085), ring(0.45, 0.0105)], front, cap1=at + out * 0.0105, rnd=0.7)]
    k = np.arange(7) * 2 * math.pi / 7
    rose = at + ax * length * 0.13 + out * 0.0100
    parts.append(loft([rose + np.outer(np.cos(k) * q, ax) + np.outer(np.sin(k) * q, side) + out * h for q, h in ((0.024, 0.0), (0.021, 0.0022))], body, cap1=rose + out * 0.0022, rnd=0.3))
    a, b = at + ax * length * 0.40 + out * 0.006, at + ax * (length * 0.5 + neck) + out * 0.004
    parts.append(loft(limb_rings([a, b], [(0.0100, 0.0135), (0.0085, 0.0110)], 6, out, p=3.0), body, cap0=0.0, cap1=0.0, rnd=0.5))
    parts.append(loft(limb_rings([b - ax * 0.004, b + ax * 0.026 - out * 0.012, b + ax * 0.050 - out * 0.030], [(0.009, 0.013), (0.010, 0.019), (0.008, 0.016)], 6, out, p=3.0), front, cap0=0.0, cap1=0.0, rnd=0.4))
    for q in (-1, 1):
        o = b + ax * 0.024 - out * 0.010
        parts.append(loft(limb_rings([o + side * q * 0.014, o + side * q * 0.036], [0.0045, 0.0062], 4, ax), body, cap1=0.001, rnd=0.6))
    bridge = at - ax * length * 0.25 + out * 0.012
    parts.append(loft(limb_rings([bridge - side * 0.034, bridge + side * 0.034], [0.0055, 0.0055], 4, out), body, cap0=0.0, cap1=0.0, rnd=0.4))
    parts.append(loft(limb_rings([bridge + out * 0.004, b + out * 0.012], [(0.0012, 0.0090), (0.0012, 0.0060)], 4, out), strings, cap0=0.0))
    for q in parts:
        q.rigid(bone)
        q.wear = 0.45
    parts[0].crease = (180, 60)
    return parts


def creel(at, out, w=0.165, d=0.085, h=0.135, mat="straw", strap="leather_dark", bone="spine"):
    """Wicker fishing basket with a lid, for the small of the back."""
    out = unit(out)
    side = unit(np.cross(UP, out))
    zs = np.linspace(0, 1, 5)
    rings = []
    for i, t in enumerate(zs):
        k = 0.86 + 0.16 * math.sin(math.pi * (0.18 + 0.62 * t)) + (0.022 if i % 2 else -0.012)
        rings.append(hring((t - 0.5) * h, w / 2 * k, d / 2 * k, n=12, p=3.0))
    bag = loft(rings, mat, cap0=0.0)
    bag.tone = np.append(np.repeat([0.86, 1.0, 0.80, 1.0, 0.80], 12), 0.8)
    bag.crease = (12, 180)
    lid = loft([hring(h * 0.47, w * 0.52, d * 0.54, n=12, p=3.0), hring(h * 0.53, w * 0.545, d * 0.57, n=12, p=3.0), hring(h * 0.62, w * 0.47, d * 0.47, n=12, p=2.8)], mat, cap1=0.010, rnd=0.8)
    lk = loft(limb_rings([vec(0, -d * 0.50, h * 0.66), vec(0, -d * 0.62, h * 0.52), vec(0, -d * 0.60, h * 0.20)], [(0.004, 0.012)] * 3, 4, FRONT, p=3.0), strap, cap1=0.0)
    parts = [bag, lid, lk]
    for q in parts:
        q.frame(at, side, -out, UP)
        q.rigid(bone)
        q.wear = 0.35
    return parts


def feather(at, d, out, length=0.13, w=0.030, mat="cloth_teal", tip="cloth_cream", rnd=0.6):
    """One long feather with a pale tip, bent backwards at the end."""
    at, d, out = np.asarray(at, dtype=float), unit(d), unit(out)
    q = lock([at, at + d * length * 0.45 + out * 0.006, at + d * length - out * 0.016], w, 0.007, mat, up=out, segs=6, sides=4, flat=1.0, profile=((0, 0.22), (0.30, 0.90), (0.65, 1.0), (1, 0.0)), rnd=rnd)
    q.mat = [tip if q.v[list(f)].mean(0) @ d - at @ d > length * 0.70 else mat for f in q.f]
    q.crease = (180, 40)
    return q.rigid("head")


def wheat(at, d, out, length=0.13, mat="straw"):
    """Ear of wheat tucked behind an ear."""
    at, d, out = np.asarray(at, dtype=float), unit(d), unit(out)
    side = unit(np.cross(d, out))
    parts = [loft(limb_rings([at, at + d * length], [0.0032, 0.0028], 4, out), mat, rnd=0.4)]
    for i in range(7):
        o = at + d * (length * (0.50 + 0.082 * i))
        s = (-1) ** i
        q = lock([o, o + d * 0.012 + side * s * 0.010, o + d * 0.030 + side * s * 0.012], 0.013, 0.009, mat, up=out, segs=3, sides=4, flat=1.0, profile=((0, 0.7), (0.5, 1.0), (1, 0.0)), rnd=0.5 + 0.05 * i)
        parts.append(q)
    return merge(parts).rigid("head")


def bare_arm(s0=0.120, k=1.0):
    """Forearm for rolled-up sleeves, with loops around the elbow: keys for bare_hand()."""
    keys = [(s0, .047), (0.155, .046), (0.182, .0455), (0.207, .0445), (0.240, .0430), (0.290, .0375), (0.335, .0300), (0.352, .0275)]
    return [(s, r * k) for s, r in keys if s >= s0]


def soft_hand(rig, parts):
    """Rounds off what hand() returns: the back of the hand rolls over the knuckles instead of ending in an edge, and the
    fingertips are round instead of cut off."""
    k, d = rig.hand, rig.hand_dir
    f = unit(FRONT - d * (FRONT @ d))
    b = unit(np.cross(d, f))
    if b[2] < 0:
        b = -b
    W = arm_point(rig, rig.upper + rig.fore)
    palm = parts[0]
    q = (palm.v - W) @ np.stack([d, f, b]).T / k
    for i, a, w, t, dz in ((3, 0.0555, 0.985, 0.95, 0.0), (4, 0.0690, 0.94, 0.90, -0.0010)):
        r = q[i * 10:i * 10 + 10]
        r[:] = np.stack([np.full(10, a), r[:, 1] * w, r[:, 2] * t + dz], axis=1)
    q[50] = (0.0735, 0.0, -0.0020)
    palm.v = W + q @ np.stack([d, f, b]) * k
    palm.rnd = 0.5  # the same tint as the fingers
    for p in parts[1:]:
        if p is not parts[-1]:  # the fingers sit a little deeper, so they come out of the end of the palm and not through its back
            p.v = p.v - b * 0.0022 * k
        m = (len(p.v) - 1) // 6
        p.tone[:6] = np.maximum(p.tone[:6], 0.95)
        c = [p.v[i * 6:i * 6 + 6].mean(0) for i in range(m)]
        ax = unit(c[-1] - c[-2])
        last = slice((m - 1) * 6, m * 6)
        r = np.linalg.norm(p.v[last] - c[-1], axis=1).mean()
        p.v[last] = c[-1] + (p.v[last] - c[-1]) * 0.92
        p.v[-1] = c[-1] + ax * r * 0.72
        p.nrm = np.zeros_like(p.v)
        p.nrm[last] = unit(unit(p.v[last] - c[-1]) + ax * 0.75)
        p.nrm[-1] = ax
    return parts


def bare_hand(rig, skin, keys):
    """Left forearm and hand that grow out of each other: the last loop of the arm is the first one of the palm, so no edge
    runs round the wrist. keys: [(distance, radius)] as for arm_tube(), stretched so that they end at this figure's wrist."""
    end, mid, s1 = rig.upper + rig.fore - 0.012 * rig.hand, rig.upper + 0.020, keys[-1][0]
    arm = arm_tube(rig, [(s if s <= mid else mid + (s - mid) * (end - mid) / (s1 - mid), r) for s, r in keys], skin, n=10)
    parts = soft_hand(rig, hand(rig, skin))
    palm = parts[0]
    last, first = arm.v[-10:].copy(), palm.v[:10]
    _, sg, o = min((float(np.linalg.norm(last - first[[(sg * i + o) % 10 for i in range(10)]], axis=1).sum()), sg, o) for sg in (1, -1) for o in range(10))
    ids = [(sg * i + o) % 10 for i in range(10)]
    ax, c, e = unit(last.mean(0) - arm.v[-20:-10].mean(0)), last.mean(0), first.mean(0)
    u, v = unit(last - c), unit(first[ids] - e)
    turn = float(np.arctan2((np.cross(u, v) @ ax), (u * v).sum(1)).mean())
    K = np.array([[0, -ax[2], ax[1]], [ax[2], 0, -ax[0]], [-ax[1], ax[0], 0]])
    for i, share in ((2, 0.67), (3, 0.33)):  # the loops before it turn along a little, so nothing looks wrung
        r = slice(len(arm.v) - i * 10, len(arm.v) - i * 10 + 10)
        g = turn * share
        c = arm.v[r].mean(0)
        arm.v[r] = c + (arm.v[r] - c) @ (np.eye(3) + math.sin(g) * K + (1 - math.cos(g)) * K @ K).T
    arm.v[-10:] = first[ids]
    n = unit(arm.normals()[-10:] + palm.normals()[ids])
    arm.rnd = palm.rnd
    arm.nrm, palm.nrm = np.zeros_like(arm.v), np.zeros_like(palm.v)
    arm.nrm[-10:], palm.nrm[ids] = n, n
    for q, i in ((arm, np.arange(len(arm.v) - 10, len(arm.v))), (palm, np.arange(10))):
        for bone in ("arm_l", "forearm_l", "hand_l"):
            q.w.setdefault(bone, np.zeros(len(q.v)))[i] = {"arm_l": 0.0, "forearm_l": 0.5, "hand_l": 0.5}[bone]
        q.keep = 0.85
    return [arm] + parts
