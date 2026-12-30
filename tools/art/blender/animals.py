"""Every living thing in Stillwind except the whale (see whale.py).

    blender -b --factory-startup -t 4 -P tools/art/blender/animals.py -- fox deer
"""
import math
import os
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import swlib as sw  # noqa: E402
import creature as cr  # noqa: E402
from creature import Field, Paint, V, smax, smin, step, tri  # noqa: E402

sw.PALETTE.update({
    "fur_fox": "#DD7A36", "iris_amber": "#9A5A24", "iris_green": "#8FA84A", "iris_gold": "#E8A93A",
    "fur_rabbit": "#BF9F7E", "fur_umber": "#8E5C3E", "fleece": "#F6EFE0", "fur_ginger": "#E39A50", "tongue": "#E88A8A",
    "feather_teal": "#2F8577", "feather_brown": "#9A6A48", "feather_cream": "#F1E2C2", "feather_grey": "#B4C0C9", "feather_blue": "#5C9AD2", "feather_coral": "#EE8A62",
    "frog_green": "#8CC24F", "crab_red": "#E2603F", "turtle_shell": "#6E8248", "turtle_skin": "#8DBBA0",
    "fish_orange": "#F08A3E", "fish_cream": "#FFF1DA", "fish_silver": "#C6D8DD", "fish_teal": "#2F8C97", "manta_back": "#3F5C6E",
    "dolphin_back": "#4A6885", "dolphin_side": "#86A5BC", "dolphin_belly": "#F3EFE4",
})


def quad_bones(hips, spine, chest, neck, head, ear, tail, front, back):
    """Standard quadruped skeleton. front/back = three joints of the left leg, mirrored for the right."""
    b = [("root", None, (0, 0, 0)), ("hips", "root", hips), ("spine", "hips", spine), ("chest", "spine", chest),
         ("neck", "chest", neck), ("head", "neck", head)]
    for s, m in (("l", 1), ("r", -1)):
        b.append((f"ear_{s}", "head", (ear[0] * m, ear[1], ear[2])))
    for i, t in enumerate(tail):
        b.append((f"tail_{i + 1}", f"tail_{i}" if i else "hips", t))
    for tag, joints, parent in (("f", front, "chest"), ("b", back, "hips")):
        for s, m in (("l", 1), ("r", -1)):
            for i, j in enumerate(joints):
                b.append((f"leg_{tag}{s}_{i + 1}", f"leg_{tag}{s}_{i}" if i else parent, (j[0] * m, j[1], j[2])))
    return b


def angle_about(P, c, axis=2):
    """Angle around a vertical (axis 2) or lengthwise (axis 1) line through c, in turns."""
    a, b = [(1, 2), (0, 2), (0, 1)][axis]
    return np.arctan2(P[:, b] - c[b], P[:, a] - c[a]) / (2 * math.pi)


def stride(angle=26):
    """Mid-stride pose used to check the skinning."""
    a = angle
    return {
        "leg_fl_1": (a, 0, 0), "leg_fl_2": (-8, 0, 0), "leg_fl_3": (-8, 0, 0),
        "leg_fr_1": (-a * 0.7, 0, 0), "leg_fr_2": (48, 0, 0), "leg_fr_3": (22, 0, 0),
        "leg_bl_1": (-a * 0.9, 0, 0), "leg_bl_2": (30, 0, 0), "leg_bl_3": (-24, 0, 0),
        "leg_br_1": (a * 0.9, 0, 0), "leg_br_2": (6, 0, 0), "leg_br_3": (6, 0, 0),
        "neck": (-6, 0, 12), "head": (8, 6, 26), "ear_l": (30, 0, 0), "ear_r": (30, 0, 0),
        "tail_1": (-24, 0, 6), "tail_2": (-20, 0, 8), "tail_3": (-16, 0, 10), "spine": (0, 0, 4), "chest": (0, 0, 4)}


def review(name, parts, bones, face, face_r, mid, r, pose=None, pose2=None, **kw):
    """Export, then the preview sheet, a face sheet and the mid-stride pose test."""
    shots = [dict(at=face, r=face_r, yaw=y, pitch=p) for y, p in ((0, 2), (-38, 8), (90, 0), (150, 20))]
    a, b = pose or stride(), pose2 or stride(38)
    poses = [dict(at=mid, r=r, yaw=y, pitch=p, pose=q) for y, p, q in ((-90, 4, a), (-35, 10, a), (35, 14, b), (140, 20, b))]
    return cr.finish_rig(name, parts, bones, shots=shots, poses=poses, **kw)


# ------------------------------------------------------------------ fox
def fox():
    f = Field()
    h = cr.shifted((0, -0.012, -0.024))
    # trunk
    f.ball((0, 0.030, 0.328), (0.073, 0.170, 0.084), bone="spine")
    f.ball((0, -0.115, 0.335), (0.084, 0.105, 0.110), 0.08, "chest")
    f.ball((0, 0.155, 0.337), (0.080, 0.105, 0.098), 0.08, "hips")
    f.chain([(0, -0.135, 0.378), (0, -0.200, 0.445), h(0, -0.255, 0.525)], [0.081, 0.069, 0.058], 0.07, ["neck", "neck"])
    f.ball((0, -0.205, 0.365), (0.066, 0.055, 0.090), 0.05, "chest")
    # head
    f.ball(h(0, -0.300, 0.580), (0.110, 0.106, 0.096), 0.05, "head")
    f.ball(h(0.062, -0.318, 0.548), 0.062, 0.05, "head", mirror=True)
    f.cone(h(0, -0.375, 0.546), h(0, -0.465, 0.533), 0.050, 0.024, 0.045, "head")
    # the cheeks are the only pointed tufts, they belong to a fox; chest, elbow and thigh carry round clumps, or it shows torn corners when it walks
    ruff = f.lobes([(h(0.086, -0.292, 0.574), h(0.150, -0.240, 0.596), 0.037, 0.0065), (h(0.086, -0.296, 0.545), h(0.168, -0.242, 0.528), 0.038, 0.0070),
                    (h(0.078, -0.296, 0.518), h(0.137, -0.253, 0.460), 0.035, 0.0070)], 0.022, "head")
    bib = f.lobes([((0, -0.232, 0.405), (0, -0.276, 0.286), 0.047, 0.015), ((0.036, -0.222, 0.405), (0.050, -0.254, 0.300), 0.041, 0.015),
                   ((0.058, -0.182, 0.395), (0.080, -0.202, 0.314), 0.036, 0.015)], 0.030, "chest")
    # legs
    fl = [(0.050, -0.125, 0.300), (0.055, -0.135, 0.160), (0.054, -0.133, 0.048)]
    f.chain(fl, [0.050, 0.030, 0.0245], 0.045, ["leg_fl_1", "leg_fl_2"], mirror=True)
    f.ball((0.054, -0.153, 0.027), (0.033, 0.045, 0.027), 0.02, "leg_fl_3", mirror=True)
    bl = [(0.052, 0.165, 0.300), (0.064, 0.110, 0.200), (0.060, 0.205, 0.125), (0.058, 0.188, 0.040)]
    f.ball((0.050, 0.155, 0.285), (0.050, 0.078, 0.096), 0.04, "leg_bl_1", mirror=True)
    f.chain(bl, [0.060, 0.044, 0.0255, 0.0235], 0.035, ["leg_bl_1", "leg_bl_2", "leg_bl_3"], mirror=True)
    f.ball((0.058, 0.170, 0.027), (0.033, 0.046, 0.027), 0.02, "leg_bl_3", mirror=True)
    back = f.lobes([((0.055, -0.108, 0.250), (0.059, -0.084, 0.228), 0.032, 0.018)], 0.030, "leg_fl_1") + f.lobes([((0.050, 0.180, 0.300), (0.060, 0.212, 0.232), 0.050, 0.026)], 0.045, ("leg_bl_1", "hips"))
    # tail
    tail = [(0, 0.225, 0.380), (0, 0.330, 0.360), (0, 0.460, 0.355), (0, 0.590, 0.415), (0, 0.695, 0.530), (0, 0.750, 0.650), (0, 0.755, 0.750)]
    trad = [0.034, 0.060, 0.100, 0.124, 0.108, 0.062, 0.014]
    brush = cr.d_fluff(tail, trad, lobes=5, amp=0.16, twist=0.30, hems=[(0.665, 6, 0.10, 0.16)])
    f.add(brush, 0.04)
    for i, g in enumerate(brush.segs):
        f.parts.append((f"tail_{1 + i // 8}", g))
    f.chain([(0, 0.748, 0.640), (0, 0.752, 0.726), (0, 0.730, 0.800), (0, 0.688, 0.852)], [0.064, 0.047, 0.026, 0.005], 0.03, ["tail_3"] * 3)      # the tip curls forward
    flame = [(0, 0.682, 0.858)] + f.locks([((0, 0.700, 0.480), (0, 0.852, 0.665), 0.080), ((0, 0.560, 0.350), (0, 0.765, 0.420), 0.070), ((0.060, 0.560, 0.390), (0.130, 0.725, 0.505), 0.060)], 0.03, "tail_3", 0.005)

    def cream(P):
        ax = np.abs(P[:, 0])
        face = np.maximum(P[:, 2] - (0.519 + 0.22 * np.maximum(ax - 0.035, 0)), P[:, 1] + 0.236)
        bib_ = cr.d_ball((0, -0.240, 0.360), (0.062, 0.085, 0.125))(P)
        belly = cr.d_ball((0, 0.02, 0.240), (0.040, 0.20, 0.035))(P)
        return smin(smin(face, bib_, 0.04), belly, 0.04)

    def socks(P):
        c = np.where(P[:, 1] < 0, -0.135, 0.195)
        a = np.arctan2(np.abs(P[:, 0]) - 0.055, P[:, 1] - c) / (2 * math.pi)
        return P[:, 2] - (0.128 + 0.020 * tri(a * 3))
    paints = [Paint("fur_light", cream), Paint("fur_light", brush.hem(0), 0.024, 0.02), Paint("fur_dark", socks, 0.018, 0.016)]
    body = cr.skin("fox", f, ((-0.2, -0.55, -0.02), (0.2, 0.90, 0.85)), 0.0062, 3400, "fur_fox", paints, lmin=0.013, lmax=0.060, round_=1.25, pins=ruff + flame,
                   zones=[(lambda P: P[:, 2] - 0.125, 0.015, 0.021), (cr.near([h(0, -0.200, 0.590), h(0, -0.215, 0.500), (0, -0.150, 0.440)], 0.085), 0.022, 0.029), (cr.near([h(0, -0.470, 0.530)], 0.055), 0.012, 0.016), (lambda P: 0.36 - P[:, 1], 0.032, 0.052), (cr.near(flame, 0.045), 0.013, 0.024), (cr.near([h(0.055, -0.39, 0.58)], 0.045), 0.013, 0.017),
                          (cr.near(ruff, 0.050), 0.011, 0.018), (cr.near(bib + back, 0.05), 0.014, 0.024)])

    bones = quad_bones((0, 0.155, 0.365), (0, 0.030, 0.375), (0, -0.100, 0.370), (0, -0.165, 0.405), h(0, -0.245, 0.518), h(0.070, -0.272, 0.655),
                       [(0, 0.225, 0.380), (0, 0.430, 0.352), (0, 0.620, 0.440)], fl, bl[:3])
    trunk = lambda P: step(0.19, 0.27, P[:, 2]) * step(-0.260, -0.200, P[:, 1]) * (1 - step(0.200, 0.250, P[:, 1]))
    cr.weights(body, f, bones, {"*": 0.016, "spine": 0.028, "chest": 0.026, "hips": 0.028}, soft=(trunk, 10))
    cr.soft_uv(body, None, lambda C: np.where(C[:, 2] < 0.22, 2, 1))
    parts = [body]
    for o in cr.tufts(f, [(h(0, -0.335, 0.674), (0, 1, 0), 0.080, 0.016), (h(0.014, -0.325, 0.674), (0.25, 1, 0), 0.066, 0.015)], material="fur_fox", lift=0.16, curl=0.12, soft=0.7):
        parts.append(cr.hold(o, "head"))
    for s, b in ((1, "ear_l"), (-1, "ear_r")):
        e = cr.ear(h(0.070 * s, -0.262, 0.630), h(0.134 * s, -0.232, 0.826), (0.38 * s, -1, 0.05), 0.064, mats=("fur_fox", "inner_ear"), tipmat="fur_dark", tipfrom=0.55, bend=0.03)
        parts.append(cr.hold(e, b))
        for o in cr.eye(f, h(0.056, -0.392, 0.578), (0.46, -1, 0.05), (0.0265, 0.0300), side=s, wing=0.22, iris="iris_amber", top=0.17, top_mat="fur_fox", slant=0.03):
            parts.append(cr.hold(o, "head"))
    nf = Field().ball(h(0, -0.4855, 0.545), (0.0165, 0.013, 0.012)).ball(h(0, -0.484, 0.536), (0.009, 0.012, 0.011), 0.008)
    parts.append(cr.hold(cr.pod(nf, (h(-0.03, -0.51, 0.51), h(0.03, -0.46, 0.57)), 0.0025, 80, "nose_dark"), "head"))
    for o in cr.line_on(f, [h(0, -0.483, 0.516), h(0.010, -0.465, 0.509), h(0.027, -0.432, 0.512), h(0.038, -0.408, 0.522)], 0.0022, "nose_dark", mirror=True, n=3, sides=4):
        parts.append(cr.hold(o, "head"))
    review("fox", parts, bones, h(0, -0.31, 0.62), 0.17, (0, 0.08, 0.36), 0.52)


# ------------------------------------------------------------------ helpers for the other quadrupeds
def legs(f, fl, fr, bl, br, k=0.05, thigh=None):
    """Front and back leg chains with bone names. fr / br are the radii."""
    f.chain(fl, fr, k, [f"leg_fl_{min(i + 1, 3)}" for i in range(len(fl) - 1)], mirror=True)
    if thigh:
        f.ball(thigh[0], thigh[1], k, "leg_bl_1", rot=thigh[2] if len(thigh) > 2 else None, mirror=True)
    f.chain(bl, br, k * 0.8, [f"leg_bl_{min(i + 1, 3)}" for i in range(len(bl) - 1)], mirror=True)


def nose(c, w, material="nose_dark", tris=80):
    """Soft triangular nose, w = half width."""
    c = V(*c)
    n = Field().ball(c, (w, w * 0.80, w * 0.72)).ball(c + V(0, w * 0.10, -w * 0.55), (w * 0.52, w * 0.72, w * 0.62), w * 0.5)
    return cr.pod(n, (c - w * 1.7, c + w * 1.7), w * 0.16, tris, material)


def toe_lines(f, paws, material="fur_dark", r=0.0022, body=None):
    """Two short lines on the front of every paw, so it reads as toes and not as a boot. paws = [(x, y in front, height, gap, bone)].
    With body they lie on its triangles instead of the finer sculpt, so that they cannot stand off like claws."""
    out = []
    for x, y, h, gap, b in paws:
        for s in (1, -1):
            for k in (-1, 1):
                pts = [(x * s + k * gap * 0.8, y + h * 0.55, h * 1.05), (x * s + k * gap, y + h * 0.10, h * 0.66), (x * s + k * gap * 1.08, y, h * 0.24)]
                out += [cr.hold(o, b if s > 0 else cr.flip_name(b)) for o in cr.line_on(f, pts, r, material, n=1 if body is None else 2, sides=4, h=4e-4)]
    return out if body is None else [cr.settle(o, f, body) for o in out]


def neckerchief(f, body, c, d, reach, tip, wide, material="cloth_teal", w=0.036, thick=0.007, n=14, clear=0.0):
    """Cloth tied round the neck with a corner hanging down the chest. c, d: middle of the neck and where it leads,
    reach: a radius that is surely outside, tip: lowest point of the corner, wide: half its width at the band.
    clear: the least distance between the corner and the triangles of the fur, everywhere and not only at its points."""
    c, d = V(*c), cr.unit(d)
    x = V(1, 0, 0)
    y = cr.unit(np.cross(d, x))
    y = y if y[1] < 0 else -y
    a = 2 * math.pi * np.arange(n) / n
    dirs = np.outer(np.sin(a), x) + np.outer(np.cos(a), y)  # 0 = throat
    fold = 0.0022 * np.cos(a * 5 + 0.6)

    def girth(k):
        """How far out the fur reaches at height k of the band: the widest spot around each of its points, evened out along the ring."""
        turn = [np.outer(np.sin(a + e * math.pi / n), x) + np.outer(np.cos(a + e * math.pi / n), y) for e in (-0.6, 0, 0.6)]
        r = np.max([[np.linalg.norm(f.hit(c + d * k + q * reach, -q) - c - d * k) for q in t] for t in turn], axis=0)
        return np.maximum((np.roll(r, 1) + 2 * r + np.roll(r, -1)) / 4, r)
    lower, middle, upper = girth(-w * 0.5), girth(0), girth(w * 0.5)
    rows = []
    for k, up in ((-0.55, 1.2), (-0.62, 0.2), (-0.42, -0.9), (0.10, -1.35), (0.48, -0.7), (0.52, 0.8)):
        rad = lower + (middle - lower) * np.clip(k * 2 + 1, 0, 1) if k < 0 else middle + (upper - middle) * np.clip(k * 2, 0, 1)
        rows.append(c + d * w * k + dirs * (rad - up * thick * 0.9 + fold)[:, None])
    faces = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(len(rows) - 1) for i in range(n)]
    band = sw.from_mesh("band", [tuple(q) for q in np.concatenate(rows)], faces, material)
    # the corner: rows get shorter towards the tip, every point rests on the fur
    throat = rows[2][0]
    zt, zb, m, cols = throat[2] + 0.010, tip[2], 5, 7
    front = float(tip[1]) - 0.25
    V_, F_ = [], []
    for j in range(m):
        t = j / (m - 1)
        half = wide * (1 - t) ** 0.85 + 0.004 * t
        for i in range(cols):
            u = 2 * i / (cols - 1) - 1
            z = zt + (zb - zt) * t + 0.026 * u * u * (1 - t)
            px = u * half
            ys = [f.hit((px + ox, front, z + oz), (0, 1, 0), 0.8)[1] for ox, oz in ((0, 0), (0.016, 0), (-0.016, 0), (0, -0.016))]
            yy = 0.8 * min(ys) + 0.2 * ys[0] - thick * (1.10 + 0.35 * math.sin(3.0 * u + 0.5))
            V_.append((px, yy, z))
    for j in range(m - 1):
        for i in range(cols - 1):
            k = j * cols + i
            F_.append((k, k + 1, k + cols + 1, k + cols))
    if clear:
        cr.keep_clear(V_, F_, body, (0, -1, 0), clear)
    corner = sw.from_mesh("corner", V_, F_, material)
    if sum(q.normal.y for q in corner.data.polygons) > 0:
        corner.data.flip_normals()
    if sum((V(*q.center) - c) @ V(*q.normal) for q in band.data.polygons) < 0:
        band.data.flip_normals()
    out = []
    for o in (band, corner):
        sw._face_attr(o.data, "rnd", 0.5)
        sw.metric_uv(o)
        me = o.data
        set_ = np.array([v.normal[:] for v in me.vertices])
        cr.set_vec(o, set_)
        out.append(cr.follow(o, body))
    return out


def smile(f, pts, r, mirror=True):
    return cr.line_on(f, pts, r, "nose_dark", mirror=mirror, n=3, sides=4)


# ------------------------------------------------------------------ deer and stag
def cervid(name, stag):
    f = Field()
    h = cr.shifted((0, -0.015, 0.055) if stag else (0, 0, 0))
    f.ball((0, 0.02, 0.805), (0.135, 0.30, 0.158), bone="spine")
    f.ball((0, -0.260, 0.800), (0.142, 0.185, 0.185), 0.14, "chest")
    f.ball((0, 0.290, 0.815), (0.138, 0.180, 0.162), 0.14, "hips")
    neck = [(0, -0.320, 0.890), (0, -0.460, 1.075), h(0, -0.560, 1.230)]
    if stag:
        mane = cr.d_fluff([(0, -0.250, 0.740), (0, -0.340, 0.880), (0, -0.460, 1.060), h(0, -0.545, 1.215)], [0.120, 0.150, 0.125, 0.078], lobes=8, amp=0.20, twist=0.0, fade=(0.0, 0.05))
        f.add(mane, 0.06, "neck")
    else:
        f.chain(neck, [0.106, 0.070, 0.055], 0.12, ["neck", "neck"])
    # head
    f.ball(h(0, -0.590, 1.298), (0.103, 0.118, 0.102), 0.06, "head")
    f.ball(h(0.047, -0.630, 1.262), 0.060, 0.06, "head", mirror=True)
    f.cone(h(0, -0.675, 1.262), h(0, -0.790, 1.226), 0.066, 0.045, 0.06, "head")
    f.ball(h(0.019, -0.800, 1.214), 0.033, 0.03, "head", mirror=True)
    # legs
    fl = [(0.085, -0.265, 0.720), (0.082, -0.285, 0.405), (0.080, -0.272, 0.125)]
    bl = [(0.085, 0.300, 0.800), (0.104, 0.205, 0.585), (0.092, 0.378, 0.385), (0.086, 0.335, 0.125)]
    legs(f, fl, [0.075, 0.038, 0.029], bl, [0.095, 0.064, 0.035, 0.029], 0.09, ((0.080, 0.285, 0.735), (0.070, 0.125, 0.150)))
    f.ball((0.082, -0.288, 0.402), (0.041, 0.041, 0.050), 0.03, "leg_fl_2", mirror=True)
    f.cone((0.080, -0.272, 0.125), (0.080, -0.292, 0.072), 0.031, 0.033, 0.02, "leg_fl_3", mirror=True)
    f.cone((0.086, 0.335, 0.125), (0.086, 0.315, 0.072), 0.031, 0.033, 0.02, "leg_bl_3", mirror=True)
    tail = [(0, 0.450, 0.900), (0, 0.525, 0.865), (0, 0.560, 0.780)]
    f.chain(tail, [0.036, 0.048, 0.012], 0.04, ["tail_1", "tail_2"], n=4)
    pins = [tail[-1]]
    if stag:
        pins += f.locks([((0, -0.375, 0.870), (0, -0.485, 0.635), 0.085), ((0.060, -0.355, 0.870), (0.100, -0.450, 0.665), 0.075), ((0.105, -0.285, 0.870), (0.165, -0.350, 0.715), 0.065),
                         ((0, -0.470, 1.020), (0, -0.590, 0.850), 0.070), ((0.065, -0.440, 1.020), (0.120, -0.530, 0.870), 0.060)], 0.030, "chest", 0.008)

    def cream(P):
        chin = np.maximum(P[:, 2] - (h(0, 0, 1.232)[2] - 0.32 * (P[:, 1] + 0.80)), P[:, 1] + 0.640)
        throat = cr.d_chain([(0, -0.700, 1.190), (0, -0.605, 1.155), (0, -0.545, 1.070), (0, -0.490, 0.970)], [0.046, 0.050, 0.040, 0.014])(P)
        belly = cr.d_ball((0, 0.03, 0.630), (0.075, 0.32, 0.055))(P)
        rump = cr.d_ball((0, 0.500, 0.790), (0.080, 0.075, 0.125))(P)
        under = cr.d_chain([(0, 0.50, 0.835), (0, 0.555, 0.77)], [0.040, 0.030])(P)
        return smin(smin(chin if stag else smin(chin, throat, 0.05), belly, 0.03), smin(rump, under, 0.02), 0.03)
    paints = [Paint("fur_light", cream)]
    if stag:
        c, back = V(0, -0.205, 1.000), V(0, 0.925, -0.380)

        def coat(P):
            along = (P - c) @ V(0, -0.380, -0.925)
            behind = (P - c) @ back + 0.055 * (tri(along * 9 + np.abs(P[:, 0]) * 3) - 0.5)
            return smax(behind, 0.150 - np.linalg.norm(P - V(*h(0, -0.615, 1.300)), axis=1), 0.02)
        paints.insert(0, Paint("fur_umber", coat, 0.034, 0.03))
        paints.append(Paint("fur_umber", lambda P: P[:, 2] - (0.36 + 0.05 * tri(P[:, 1] * 14))))
    body = cr.skin(name, f, ((-0.3, -0.95, -0.02), (0.3, 0.65, 1.60)), 0.0115, 2900 if stag else 2600, "fur_main", paints, lmin=0.019, lmax=0.110, round_=1.15, pins=pins,
                   zones=[(cr.near([h(0, -0.80, 1.22)], 0.09), 0.018, 0.026), (cr.near([h(0.08, -0.665, 1.30)], 0.06), 0.018, 0.026), (lambda P: P[:, 2] - 0.60, 0.024, 0.055)])
    bones = quad_bones((0, 0.290, 0.850), (0, 0.040, 0.870), (0, -0.230, 0.870), (0, -0.330, 0.930), h(0, -0.540, 1.215), h(0.075, -0.565, 1.350),
                       tail[:2], fl, bl[:3])
    cr.weights(body, f, bones, 0.035)
    cr.soft_uv(body, None, lambda C: np.where(C[:, 2] < 0.62, 2, 1))
    parts = [body]
    if not stag:
        rows = [(-0.300, 28, 0.024), (-0.215, 22, 0.021), (-0.120, 25, 0.025), (-0.020, 21, 0.022), (0.075, 25, 0.025), (0.170, 21, 0.022), (0.265, 25, 0.025), (0.350, 30, 0.021),
                (-0.255, 52, 0.022), (-0.160, 50, 0.026), (-0.060, 53, 0.022), (0.030, 49, 0.026), (0.125, 52, 0.023), (0.225, 50, 0.026), (0.315, 55, 0.022),
                (0.180, 78, 0.020), (0.275, 76, 0.022), (-0.105, 78, 0.020), (-0.010, 76, 0.021)]
        c = []
        for y, a, r in rows:
            d = V(math.sin(math.radians(a)), 0, math.cos(math.radians(a)))
            q = f.hit(V(0, y, 0.80) + d * 0.5, -d)
            c += [(q, r, 1.12, y * 40), (q * cr.FLIP, r, 1.12, -y * 40)]
        parts += [cr.follow(o, body) for o in cr.spots(body, f, c, "fur_light")]
    for j, b in (((0.080, -0.296), "leg_fl_3"), ((0.086, 0.311), "leg_bl_3")):
        for s in (1, -1):
            parts += [cr.hold(o, b if s > 0 else cr.flip_name(b)) for o in cr.hoof((j[0] * s, j[1]), 0.036, 0.084, 0.074)]
    for s, b in ((1, "ear_l"), (-1, "ear_r")):
        e = cr.ear(h(0.070 * s, -0.560, 1.352), h(0.275 * s, -0.520, 1.450), (0.18 * s, -1, -0.10), 0.066, mats=("fur_main", "inner_ear"), tipmat="fur_dark", tipfrom=0.72,
                   shape=(0.55, 0.88, 1.0, 0.94, 0.74, 0.42), cup=0.35)
        parts.append(cr.hold(e, b))
        for o in cr.eye(f, h(0.085, -0.672, 1.304), (0.70, -0.78, 0.06), (0.0320, 0.0360), side=s, wing=0.45, iris="iris_amber", pupil=0.80, top=0.18, top_mat="fur_main", slant=0.03):
            parts.append(cr.hold(o, "head"))
    parts.append(cr.hold(nose(h(0, -0.833, 1.245), 0.0270), "head"))
    for o in smile(f, [h(0, -0.833, 1.208), h(0.016, -0.822, 1.194), h(0.040, -0.785, 1.199), h(0.054, -0.745, 1.216)], 0.0026):
        parts.append(cr.hold(o, "head"))
    if stag:
        beam = [h(0.042, -0.555, 1.355), h(0.100, -0.505, 1.460), h(0.210, -0.445, 1.590), h(0.262, -0.455, 1.745), h(0.215, -0.530, 1.885)]
        tines = [([h(0.062, -0.538, 1.400), h(0.088, -0.620, 1.440), h(0.108, -0.700, 1.520)], [0.021, 0.019, 0.007]),
                 ([h(0.185, -0.460, 1.560), h(0.250, -0.530, 1.620), h(0.290, -0.575, 1.710)], [0.020, 0.017, 0.007]),
                 ([h(0.262, -0.452, 1.715), h(0.330, -0.440, 1.775), h(0.378, -0.445, 1.865)], [0.019, 0.016, 0.007])]
        for pts, rad, n in [(beam, [0.034, 0.028, 0.025, 0.021, 0.008], 2)] + [(t, r, 2) for t, r in tines]:
            P2, R2, _ = cr.resample(pts, rad, n)
            for s, m in ((1, V(1, 1, 1)), (-1, cr.FLIP)):
                parts.append(cr.hold(sw.tube([tuple(p * m) for p in P2], R2, 6, "horn"), "head"))
        for s in (1, -1):
            o = sw.lathe([(0, 0), (0.044, 0.0), (0.046, 0.014), (0.032, 0.030), (0, 0.032)], 7, "horn", at=h(0.040 * s, -0.557, 1.352), rot=(0.35, 0.45 * s, 0))
            parts.append(cr.hold(o, "head"))
    S = 1.17 if stag else 1.0
    if stag:
        for o in parts:
            sw.apply(o)
            o.data.transform(sw.Matrix.Scale(S, 4))
        bones = [(n, p, tuple(x * S for x in q)) for n, p, q in bones]
    face = V(*h(0, -0.66, 1.31)) * S
    review(name, parts, bones, tuple(face), 0.25 * S * (1.35 if stag else 1), (0, -0.05, 0.75 * S * (1.12 if stag else 1)), 0.86 * S * (1.15 if stag else 1))


def deer():
    cervid("deer", False)


def stag():
    cervid("stag", True)


# ------------------------------------------------------------------ rabbit
def rabbit():
    f = Field()
    f.ball((0, 0.005, 0.125), (0.064, 0.090, 0.076), bone="spine")
    f.ball((0, -0.072, 0.118), (0.055, 0.060, 0.070), 0.05, "chest")
    f.ball((0, 0.062, 0.128), (0.074, 0.090, 0.092), 0.05, "hips")
    f.chain([(0, -0.080, 0.145), (0, -0.115, 0.185)], [0.048, 0.044], 0.04, "neck")
    f.ball((0, -0.135, 0.212), (0.060, 0.062, 0.056), 0.03, "head")
    f.ball((0.030, -0.152, 0.196), 0.035, 0.03, "head", mirror=True)
    f.ball((0.0125, -0.190, 0.192), (0.0175, 0.019, 0.0165), 0.018, "head", mirror=True)
    f.ball((0, -0.182, 0.182), (0.016, 0.018, 0.013), 0.014, "head")
    fl = [(0.032, -0.085, 0.100), (0.033, -0.092, 0.055), (0.032, -0.096, 0.022)]
    bl = [(0.048, 0.070, 0.115), (0.062, 0.015, 0.068), (0.060, 0.098, 0.030)]
    f.chain(fl, [0.026, 0.0165, 0.0145], 0.03, ["leg_fl_1", "leg_fl_2"], mirror=True)
    f.ball((0.032, -0.106, 0.013), (0.0160, 0.0235, 0.013), 0.01, "leg_fl_3", mirror=True)
    f.ball((0.050, 0.052, 0.090), (0.034, 0.064, 0.062), 0.022, "leg_bl_1", mirror=True)
    f.chain(bl, [0.036, 0.030, 0.018], 0.018, ["leg_bl_1", "leg_bl_2"], mirror=True)
    f.chain([(0.060, 0.098, 0.022), (0.061, 0.050, 0.016), (0.061, 0.000, 0.016)], [0.016, 0.0155, 0.0165], 0.014, "leg_bl_3", mirror=True)
    f.ball((0, 0.160, 0.150), (0.030, 0.030, 0.031), 0.012, "tail_1")
    puff = f.lobes([((0, 0.160, 0.155), (0, 0.186, 0.174), 0.020, 0.013), ((0.010, 0.160, 0.146), (0.024, 0.180, 0.156), 0.018, 0.013), ((0, 0.165, 0.142), (0, 0.189, 0.144), 0.020, 0.014)], 0.010, "tail_1")
    bib = f.locks([((0, -0.108, 0.155), (0, -0.140, 0.102), 0.024), ((0.022, -0.102, 0.155), (0.040, -0.124, 0.110), 0.020)], 0.012, "chest", 0.003)

    def cream(P):
        muz = cr.d_ball((0, -0.200, 0.186), (0.034, 0.034, 0.020))(P)
        bib_ = cr.d_ball((0, -0.125, 0.130), (0.038, 0.034, 0.042))(P)
        belly = cr.d_ball((0, 0.0, 0.050), (0.040, 0.10, 0.020))(P)
        tl = cr.d_ball((0, 0.172, 0.152), 0.046)(P)
        ring = cr.near([(0.049, -0.172, 0.221)], 0.0245)(P)
        return np.minimum(smin(smin(muz, bib_, 0.02), belly, 0.02), np.minimum(tl, ring))

    def feet(P):
        return P[:, 2] - (0.019 + 0.004 * tri(P[:, 1] * 40))
    body = cr.skin("rabbit", f, ((-0.12, -0.25, -0.01), (0.12, 0.23, 0.30)), 0.0032, 2500, "fur_rabbit", [Paint("fur_light", cream), Paint("fur_light", feet)],
                   lmin=0.0062, lmax=0.028, round_=1.2, pins=bib,
                   zones=[(cr.near([(0, -0.195, 0.19)], 0.032), 0.006, 0.0085), (cr.near([(0.047, -0.172, 0.22)], 0.028), 0.006, 0.009), (lambda P: P[:, 2] - 0.045, 0.0075, 0.012),
                          (cr.near(puff + bib, 0.02), 0.006, 0.011)])
    bones = quad_bones((0, 0.062, 0.150), (0, 0.005, 0.155), (0, -0.062, 0.145), (0, -0.085, 0.160), (0, -0.115, 0.188), (0.024, -0.118, 0.258), [(0, 0.140, 0.148)], fl, bl)
    cr.weights(body, f, bones, 0.009)
    cr.soft_uv(body, None, lambda C: np.where(C[:, 2] < 0.05, 1, 1))
    parts = [body]
    for s, b in ((1, "ear_l"), (-1, "ear_r")):
        e = cr.ear((0.024 * s, -0.122, 0.250), (0.047 * s, -0.078, 0.408), (0.30 * s, -1, 0.0), 0.0250, mats=("fur_rabbit", "inner_ear"), tipmat="fur_dark", tipfrom=0.80,
                   shape=(0.62, 0.86, 1.0, 1.0, 0.93, 0.74, 0.42), cup=0.45, bend=0.08, thick=0.36)
        parts.append(cr.hold(e, b))
        for o in cr.eye(f, (0.046, -0.171, 0.222), (0.66, -0.80, 0.06), (0.0162, 0.0185), side=s, wing=0.12, iris="iris_amber", pupil=0.82, top=0.22, top_mat="fur_rabbit", show=0.56, h=3e-4):
            parts.append(cr.hold(o, "head"))
    parts.append(cr.hold(nose((0, -0.2085, 0.2005), 0.0075, "tongue", 60), "head"))
    for o in cr.line_on(f, [(0, -0.2085, 0.192), (0, -0.206, 0.186), (0.008, -0.201, 0.180), (0.018, -0.190, 0.181)], 0.0011, "nose_dark", mirror=True, n=3, sides=4, h=3e-4):
        parts.append(cr.hold(o, "head"))
    a, b = stride(30), stride(44)
    for q in (a, b):
        q.update({"tail_1": (-25, 0, 0), "neck": (0, 0, 6), "head": (4, 6, 26)})
    review("rabbit", parts, bones, (0, -0.135, 0.25), 0.115, (0, 0, 0.18), 0.215, a, b)


# ------------------------------------------------------------------ sheep
def sheep():
    f = Field()
    rng = np.random.RandomState(11)
    f.ball((0, 0.040, 0.490), (0.150, 0.250, 0.145), bone="spine")
    # fleece: chunky puffs spread evenly over an egg, so the outline is a cloud from every side
    n = 40
    for i in range(n):
        z = 1 - 2 * (i + 0.5) / n
        a = i * 2.399963 + 0.6
        d = V(math.sqrt(1 - z * z) * math.cos(a), z, math.sqrt(1 - z * z) * math.sin(a))
        if d[0] < -0.02:
            continue
        if d[0] < 0.22:
            d[0] = 0
            d = cr.unit(d)
        c = V(0, 0.040, 0.490) + d * V(0.150, 0.255, 0.142)
        b = "chest" if c[1] < -0.10 else "hips" if c[1] > 0.16 else "spine"
        f.ball(c, rng.uniform(0.080, 0.098) * (0.88 if d[2] < -0.5 else 1.0), 0.010, b, mirror=c[0] > 1e-6)
    f.ball((0, -0.262, 0.605), 0.085, 0.010, "neck")
    f.ball((0.055, -0.285, 0.555), 0.076, 0.010, "neck", mirror=True)
    f.ball((0, -0.310, 0.510), 0.070, 0.010, "neck")
    f.ball((0, 0.395, 0.520), (0.050, 0.060, 0.052), 0.010, "tail_1")
    # face
    g = Field()
    g.chain([(0, -0.260, 0.580), (0, -0.335, 0.610)], [0.060, 0.062], 0.02, "neck")
    g.ball((0, -0.360, 0.615), (0.074, 0.085, 0.078), 0.02, "head")
    g.cone((0, -0.400, 0.595), (0, -0.485, 0.558), 0.060, 0.047, 0.05, "head")
    fl = [(0.085, -0.150, 0.360), (0.085, -0.158, 0.205), (0.083, -0.152, 0.075)]
    bl = [(0.088, 0.200, 0.380), (0.094, 0.165, 0.270), (0.088, 0.222, 0.175), (0.085, 0.206, 0.075)]
    g.chain(fl, [0.050, 0.034, 0.031], 0.03, ["leg_fl_1", "leg_fl_2"], mirror=True)
    g.cone((0.083, -0.152, 0.075), (0.083, -0.160, 0.050), 0.032, 0.034, 0.01, "leg_fl_3", mirror=True)
    g.chain(bl, [0.060, 0.046, 0.034, 0.031], 0.03, ["leg_bl_1", "leg_bl_2", "leg_bl_3"], mirror=True)
    g.cone((0.085, 0.206, 0.075), (0.085, 0.198, 0.050), 0.032, 0.034, 0.01, "leg_bl_3", mirror=True)
    top = Field()
    for c, r in (((0, -0.330, 0.712), 0.050), ((0.048, -0.322, 0.692), 0.044), ((0, -0.392, 0.692), 0.038), ((0.036, -0.375, 0.688), 0.036), ((0, -0.272, 0.692), 0.052)):
        top.ball(c, r, 0.007, "head", mirror=c[0] > 0)
    f.group(top, 0.010)
    woolly = Field()
    woolly.items = list(f.items)
    f.group(g, 0.018)
    body = cr.skin("sheep", f, ((-0.36, -0.58, -0.02), (0.36, 0.50, 0.82)), 0.0085, 3000, "fur_dark", [Paint("fleece", lambda P: woolly(P) - g(P))],
                   lmin=0.016, lmax=0.060, round_=1.0, zones=[(cr.near([(0.0, -0.48, 0.56), (0.055, -0.42, 0.625)], 0.06), 0.015, 0.024), (cr.near([(0, -0.33, 0.70)], 0.10), 0.015, 0.020), (lambda P: P[:, 2] - 0.30, 0.020, 0.034),
                          (lambda P: -0.20 - P[:, 1], 0.026, 0.036)])
    bones = quad_bones((0, 0.200, 0.500), (0, 0.050, 0.510), (0, -0.130, 0.510), (0, -0.230, 0.560), (0, -0.310, 0.600), (0.058, -0.335, 0.650), [(0, 0.360, 0.510)], fl, bl[:3])
    cr.weights(body, f, bones, 0.020)
    cr.soft_uv(body, None, lambda C: np.where(C[:, 2] < 0.36, 2, 1))
    parts = [body]
    for j, b in (((0.083, -0.160), "leg_fl_3"), ((0.085, 0.198), "leg_bl_3")):
        for s in (1, -1):
            parts += [cr.hold(o, b if s > 0 else cr.flip_name(b)) for o in cr.hoof((j[0] * s, j[1]), 0.034, 0.074, 0.055)]
    for s, b in ((1, "ear_l"), (-1, "ear_r")):
        e = cr.ear((0.055 * s, -0.335, 0.652), (0.190 * s, -0.330, 0.612), (0.10 * s, -1, 0.10), 0.036, mats=("fur_dark", "inner_ear"), shape=(0.60, 0.92, 1.0, 0.94, 0.76, 0.46), cup=0.4, bend=0.05)
        parts.append(cr.hold(e, b))
        for o in cr.eye(f, (0.058, -0.418, 0.632), (0.62, -0.80, 0.10), (0.0215, 0.0240), side=s, liner_mat="fur_light", liner=0.075, under=1.0, lash=None, iris="iris_amber", pupil=0.80, top=0.27, top_mat="fur_dark", show=0.60, slant=0.05):
            parts.append(cr.hold(o, "head"))
    # a flat, broad nose with the split below it that runs into the smile
    q = f.snap([(0, -0.530, 0.577)])[0]
    nf = Field().ball(q + V(0, 0.0035, 0.002), (0.0225, 0.0085, 0.0105)).ball(q + V(0, 0.0030, -0.008), (0.0085, 0.0080, 0.0105), 0.008)
    parts.append(cr.hold(cr.pod(nf, (q - 0.034, q + 0.034), 0.0028, 70, "inner_ear"), "head"))
    for o in cr.line_on(f, [(0, -0.530, 0.562), (0, -0.528, 0.551), (0.013, -0.521, 0.542), (0.030, -0.505, 0.544), (0.037, -0.494, 0.550)], 0.0019, "eye_dark", mirror=True, n=2, sides=4):
        parts.append(cr.hold(o, "head"))
    review("sheep", parts, bones, (0, -0.38, 0.63), 0.17, (0, -0.03, 0.40), 0.52)


# ------------------------------------------------------------------ cat
def cat():
    f = Field()
    f.ball((0, 0.025, 0.205), (0.088, 0.135, 0.090), bone="spine")
    f.ball((0, -0.095, 0.215), (0.078, 0.082, 0.086), 0.05, "chest")
    f.ball((0, 0.115, 0.212), (0.086, 0.085, 0.090), 0.05, "hips")
    f.chain([(0, -0.115, 0.245), (0, -0.165, 0.290)], [0.066, 0.064], 0.05, "neck")
    f.ball((0, -0.205, 0.338), (0.094, 0.080, 0.078), 0.03, "head")
    f.ball((0.046, -0.225, 0.316), 0.052, 0.04, "head", mirror=True)
    f.ball((0.0170, -0.280, 0.306), (0.0240, 0.0220, 0.0190), 0.018, "head", mirror=True)
    f.ball((0, -0.270, 0.292), (0.022, 0.020, 0.016), 0.016, "head")
    fl = [(0.046, -0.110, 0.170), (0.050, -0.118, 0.095), (0.049, -0.116, 0.036)]
    bl = [(0.052, 0.115, 0.185), (0.064, 0.078, 0.120), (0.060, 0.142, 0.075), (0.057, 0.130, 0.034)]
    legs(f, fl, [0.040, 0.028, 0.0245], bl, [0.054, 0.040, 0.0250, 0.0235], 0.03, ((0.052, 0.108, 0.165), (0.042, 0.062, 0.066)))
    for y, x, b in ((-0.133, 0.049, "leg_fl_3"), (0.115, 0.057, "leg_bl_3")):
        f.ball((x, y, 0.021), (0.0295, 0.036, 0.021), 0.014, b, mirror=True)
    tail = [(0, 0.185, 0.245), (0, 0.255, 0.262), (0, 0.312, 0.325), (0, 0.322, 0.405), (0, 0.288, 0.468), (0, 0.240, 0.468)]
    f.chain(tail, [0.026, 0.0255, 0.026, 0.0265, 0.027, 0.025], 0.025, ["tail_1", "tail_1", "tail_2", "tail_3", "tail_3"], n=4)
    ruff = f.lobes([((0.078, -0.205, 0.318), (0.113, -0.183, 0.308), 0.028, 0.007), ((0.070, -0.205, 0.298), (0.098, -0.183, 0.275), 0.026, 0.008)], 0.014, "head")
    bib = f.lobes([((0, -0.160, 0.245), (0, -0.178, 0.196), 0.034, 0.020), ((0.028, -0.150, 0.245), (0.042, -0.160, 0.202), 0.031, 0.019)], 0.030, "chest")

    def wave(P, k, s):
        return np.array([cr.sw.noise.noise(cr.Vector(p * k) + cr.Vector((s, s * 0.7, -s))) for p in P])

    def ginger(P):
        # cap with a cream blaze, saddle on the back, tail
        ax = np.abs(P[:, 0])
        cap = np.maximum(0.336 - P[:, 2] + 0.10 * np.maximum(ax - 0.05, 0), 0.0105 + 0.35 * np.maximum(0.372 - P[:, 2], 0) - ax)
        cap = np.maximum(cap, P[:, 1] + 0.115)
        cap = np.where(P[:, 1] > -0.19, np.maximum(0.322 - P[:, 2], P[:, 1] + 0.130), cap)
        sad = cr.d_ball((0.03, 0.055, 0.285), (0.085, 0.110, 0.062), (0, 0.35, 0.15))(P) + 0.012 * wave(P, 22, 3.0)
        tl = 0.200 - P[:, 1]
        return np.minimum(np.minimum(cap, sad), np.maximum(tl, 0.215 - P[:, 2]))

    def dark(P):
        a = cr.d_ball((-0.075, 0.120, 0.235), (0.045, 0.062, 0.055))(P) + 0.010 * wave(P, 26, 8.0)
        c = cr.d_ball((-0.065, -0.190, 0.392), (0.046, 0.055, 0.036))(P)
        d = cr.d_ball((0.080, -0.085, 0.245), (0.032, 0.045, 0.040))(P) + 0.008 * wave(P, 26, 5.0)
        return np.minimum(np.minimum(a, np.maximum(c, 0.012 - np.abs(P[:, 0]))), d)

    def rings(P):
        q = np.stack([P[:, 1], P[:, 2]], 1)
        out = np.full(len(P), 1.0)
        for t in (0.34, 0.58, 0.88):
            c, g = cr.along(tail, 0.02, t, 0, 0.0)
            s = (P - c) @ g
            near = np.linalg.norm(P - c, axis=1) - 0.045
            out = np.minimum(out, np.maximum(np.abs(s) - (0.0125 if t < 0.8 else 0.034), near))
        return out
    body = cr.skin("cat", f, ((-0.14, -0.33, -0.01), (0.14, 0.38, 0.52)), 0.0044, 2900, "fur_light", [Paint("fur_ginger", ginger, 0.017, 0.012), Paint("fur_dark", dark, 0.015, 0.012), Paint("fur_dark", rings)],
                   lmin=0.0088, lmax=0.036, round_=1.25,
                   zones=[(lambda P: 0.235 - P[:, 1], 0.012, 0.0145), (cr.near([(0, -0.285, 0.305)], 0.04), 0.0085, 0.012), (cr.near([(0.044, -0.27, 0.342)], 0.038), 0.009, 0.013), (lambda P: P[:, 2] - 0.05, 0.011, 0.016),
                          (cr.near(ruff + bib, 0.025), 0.0085, 0.015)])
    bones = quad_bones((0, 0.115, 0.235), (0, 0.020, 0.240), (0, -0.080, 0.240), (0, -0.115, 0.250), (0, -0.165, 0.300), (0.055, -0.195, 0.400),
                       [(0, 0.185, 0.245), (0, 0.300, 0.305), (0, 0.322, 0.405)], fl, bl[:3])
    trunk = lambda P: step(0.115, 0.170, P[:, 2]) * step(-0.200, -0.150, P[:, 1]) * (1 - step(0.165, 0.200, P[:, 1]))
    cr.weights(body, f, bones, {"*": 0.013, "spine": 0.022, "chest": 0.020, "hips": 0.022}, soft=(trunk, 10),
               firm=[(lambda P: step(0.048, 0.030, P[:, 2]) * (P[:, 1] < 0), "leg_fl_3"), (lambda P: step(0.068, 0.048, P[:, 2]) * (P[:, 1] > 0), "leg_bl_3")])
    cr.soft_uv(body, None, lambda C: np.where((C[:, 2] < 0.12) | (C[:, 1] > 0.29), 2, 1))
    parts = [body]
    for s, b in ((1, "ear_l"), (-1, "ear_r")):
        e = cr.ear((0.054 * s, -0.198, 0.388), (0.083 * s, -0.186, 0.486), (0.30 * s, -1, 0.05), 0.041, mats=("fur_ginger" if s > 0 else "fur_dark", "inner_ear"),
                   shape=(0.92, 1.0, 0.86, 0.62, 0.34), cup=0.35, thick=0.34)
        parts.append(cr.hold(e, b))
        for o in cr.eye(f, (0.041, -0.272, 0.341), (0.42, -1, 0.04), (0.0215, 0.0235), side=s, wing=0.10, liner=0.10, iris="iris_green", pupil=0.70, top=0.215, top_mat="fur_ginger", show=0.48, slant=-0.015, h=4e-4):
            parts.append(cr.hold(o, "head"))
    parts.append(cr.hold(nose((0, -0.3015, 0.3165), 0.0080, "tongue", 60), "head"))
    for o in cr.line_on(f, [(0, -0.301, 0.307), (0, -0.297, 0.300), (0.011, -0.297, 0.291), (0.026, -0.286, 0.293), (0.034, -0.275, 0.299)], 0.0014, "nose_dark", mirror=True, n=3, sides=4, h=4e-4):
        parts.append(cr.hold(o, "head"))
    parts += toe_lines(f, [(0.049, -0.167, 0.034, 0.0095, "leg_fl_3"), (0.057, 0.081, 0.034, 0.0095, "leg_bl_3")], "fur_dark", 0.0015, body)
    review("cat", parts, bones, (0, -0.21, 0.365), 0.135, (0, 0.02, 0.24), 0.30)


# ------------------------------------------------------------------ dog
def dog():
    f = Field()
    f.ball((0, 0.045, 0.375), (0.108, 0.190, 0.118), bone="spine")
    f.ball((0, -0.135, 0.385), (0.120, 0.125, 0.140), 0.07, "chest")
    f.ball((0, 0.185, 0.385), (0.112, 0.115, 0.122), 0.07, "hips")
    f.chain([(0, -0.170, 0.440), (0, -0.240, 0.520), (0, -0.290, 0.580)], [0.108, 0.092, 0.080], 0.07, "neck")
    f.ball((0, -0.330, 0.622), (0.106, 0.098, 0.092), 0.04, "head")
    f.ball((0.054, -0.350, 0.588), 0.060, 0.05, "head", mirror=True)
    f.cone((0, -0.400, 0.585), (0, -0.478, 0.572), 0.056, 0.043, 0.045, "head")
    f.ball((0.018, -0.488, 0.560), 0.030, 0.025, "head", mirror=True)
    f.ball((0, -0.440, 0.538), (0.034, 0.046, 0.024), 0.022, "head")
    fl = [(0.068, -0.135, 0.330), (0.072, -0.145, 0.185), (0.070, -0.142, 0.060)]
    bl = [(0.070, 0.190, 0.330), (0.084, 0.135, 0.225), (0.078, 0.232, 0.145), (0.075, 0.212, 0.050)]
    legs(f, fl, [0.066, 0.046, 0.036], bl, [0.078, 0.060, 0.037, 0.034], 0.05, ((0.068, 0.180, 0.310), (0.062, 0.090, 0.105)))
    for y, x, b in ((-0.166, 0.070, "leg_fl_3"), (0.192, 0.075, "leg_bl_3")):
        f.ball((x, y, 0.031), (0.042, 0.054, 0.031), 0.022, b, mirror=True)
    # coat: broad round lobes that lie close to the body. No lobe ends in a point, so nothing can stick out when a leg pulls at it.
    ruff = f.lobes([((0.086, -0.300, 0.598), (0.126, -0.250, 0.562), 0.044, 0.024)], 0.026, "head")
    ruff += f.lobes([((0.082, -0.290, 0.556), (0.118, -0.242, 0.500), 0.045, 0.026), ((0.085, -0.225, 0.500), (0.124, -0.182, 0.430), 0.052, 0.032)], 0.026, "neck")
    bib = f.lobes([((0, -0.235, 0.475), (0, -0.286, 0.368), 0.066, 0.038), ((0.050, -0.220, 0.465), (0.076, -0.258, 0.362), 0.056, 0.032), ((0.088, -0.165, 0.435), (0.116, -0.182, 0.340), 0.050, 0.030)], 0.024, "chest")
    # the skirt: one full, softly waved fringe from elbow to flank
    skirt = f.lobes([((0.058, -0.060, 0.330), (0.076, -0.035, 0.288), 0.056, 0.040), ((0.060, 0.015, 0.330), (0.078, 0.040, 0.284), 0.056, 0.040), ((0.062, 0.085, 0.335), (0.080, 0.110, 0.290), 0.058, 0.044)], 0.045, "spine")
    # trousers: clumps that hang down the back of the thigh, half on the thigh, half on the rump
    f.ball((0, 0.252, 0.352), (0.055, 0.050, 0.075), 0.045, "hips")
    trous = f.lobes([((0.076, 0.215, 0.345), (0.094, 0.268, 0.246), 0.060, 0.030), ((0.040, 0.238, 0.365), (0.052, 0.288, 0.284), 0.054, 0.030)], 0.036, ("leg_bl_1", "hips"))
    trous += f.lobes([((0.082, 0.185, 0.270), (0.083, 0.232, 0.198), 0.052, 0.026)], 0.045, "leg_bl_1")
    tail = [(0, 0.280, 0.445), (0, 0.350, 0.500), (0, 0.378, 0.590), (0, 0.326, 0.668), (0, 0.232, 0.690), (0, 0.158, 0.655)]
    plume = cr.d_fluff(tail, [0.036, 0.058, 0.075, 0.077, 0.060, 0.026], lobes=4, amp=0.12, twist=0.45)
    f.add(plume, 0.03)
    for i, g in enumerate(plume.segs):
        f.parts.append((f"tail_{1 + min(i // 7, 2)}", g))

    def cream(P):
        ax = np.abs(P[:, 0])
        muz = np.maximum(P[:, 2] - (0.590 + 0.22 * np.maximum(ax - 0.05, 0)), P[:, 1] + 0.330)
        blaze = np.maximum(ax - (0.016 + 0.20 * np.maximum(0.625 - P[:, 2], 0)), P[:, 1] + 0.32)
        bib_ = cr.d_ball((0, -0.250, 0.420), (0.125, 0.125, 0.160))(P)
        belly = cr.d_ball((0, 0.01, 0.245), (0.046, 0.15, 0.040))(P)
        return smin(smin(np.minimum(muz, blaze), bib_, 0.07), belly, 0.03)

    def socks(P):
        return P[:, 2] - (0.115 + 0.028 * tri(P[:, 1] * 17 + 0.2))

    def tip(P):
        return cr.d_ball((0, 0.170, 0.680), (0.085, 0.105, 0.100))(P)
    body = cr.skin("dog", f, ((-0.2, -0.56, -0.02), (0.2, 0.48, 0.80)), 0.0068, 3230, "fur_ginger", [Paint("fur_light", cream), Paint("fur_light", socks), Paint("fur_light", tip)],
                   lmin=0.014, lmax=0.050, round_=1.35,
                   zones=[(lambda P: P[:, 2] - 0.09, 0.019, 0.025), (cr.near([(0, -0.48, 0.565)], 0.06), 0.013, 0.018), (cr.near([(0.05, -0.41, 0.625)], 0.045), 0.013, 0.018),
                          (cr.near(ruff + bib + trous, 0.050), 0.018, 0.028), (lambda P: 0.40 - P[:, 2] - 2 * np.maximum(P[:, 1] - 0.25, 0), 0.020, 0.030)])
    bones = quad_bones((0, 0.185, 0.420), (0, 0.040, 0.420), (0, -0.115, 0.420), (0, -0.180, 0.460), (0, -0.280, 0.575), (0.080, -0.325, 0.680),
                       [(0, 0.280, 0.445), (0, 0.368, 0.540), (0, 0.320, 0.665)], fl, bl[:3])
    # flank, rump and shoulders give way over a hand's breadth, paws and head keep their crisp joints
    trunk = lambda P: step(0.20, 0.30, P[:, 2]) * step(-0.300, -0.230, P[:, 1]) * (1 - step(0.40, 0.50, P[:, 2]) * step(0.26, 0.32, P[:, 1]))
    cr.weights(body, f, bones, {"*": 0.018, "spine": 0.034, "chest": 0.030, "hips": 0.034, "neck": 0.026}, soft=(trunk, 12),
               firm=[(lambda P: step(0.080, 0.052, P[:, 2]) * (P[:, 1] < 0), "leg_fl_3"), (lambda P: step(0.130, 0.095, P[:, 2]) * (P[:, 1] > 0), "leg_bl_3")])
    cr.soft_uv(body, None, lambda C: np.where(C[:, 2] < 0.24, 2, 1))
    parts = [body]
    for s, b in ((1, "ear_l"), (-1, "ear_r")):
        e = cr.ear((0.072 * s, -0.325, 0.690), (0.150 * s, -0.375, 0.568), (-0.55 * s, 0.35, -0.25), 0.050, mats=("fur_umber", "fur_umber"),
                   shape=(0.62, 0.90, 1.02, 1.05, 0.98, 0.80, 0.50), cup=0.34, thick=0.30, bend=-0.16)
        parts.append(cr.hold(e, b))
        for o in cr.eye(f, (0.050, -0.412, 0.628), (0.42, -1, 0.04), (0.0230, 0.0255), side=s, wing=0.15, iris="iris_amber", pupil=0.80, top=0.19, top_mat="fur_ginger", slant=0.01):
            parts.append(cr.hold(o, "head"))
        q = f.snap([(0.047 * s, -0.395, 0.672)])[0]
        parts += [cr.hold(o, "head") for o in cr.spots(body, f, [(q, 0.0125, 1.25, 0.3 * s)], "fur_light")]
    parts.append(cr.hold(nose((0, -0.5185, 0.5905), 0.0215), "head"))
    for o in cr.line_on(f, [(0, -0.520, 0.566), (0, -0.516, 0.552), (0.016, -0.512, 0.540), (0.040, -0.488, 0.544), (0.056, -0.455, 0.560)], 0.0030, "nose_dark", mirror=True, n=3, sides=4):
        parts.append(cr.hold(o, "head"))
    tg = sw.tube([(0, -0.470, 0.543), (0, -0.495, 0.536), (0, -0.511, 0.520), (0, -0.517, 0.500), (0, -0.516, 0.488)], [0.016, 0.018, 0.0185, 0.016, 0.009], 8, "tongue", flat=0.40)
    parts.append(cr.hold(tg, "head"))
    parts += toe_lines(f, [(0.070, -0.220, 0.050, 0.0140, "leg_fl_3"), (0.075, 0.138, 0.050, 0.0140, "leg_bl_3")], "fur_umber", 0.0027, body)
    parts += neckerchief(f, body, (0, -0.210, 0.487), (0, -0.55, 0.83), 0.30, (0, -0.330, 0.292), 0.084, clear=0.004)
    review("dog", parts, bones, (0, -0.34, 0.63), 0.18, (0, -0.03, 0.40), 0.49)


# ------------------------------------------------------------------ birds
def bird_bones(body, neck, head, beak, tail, hip, ankle, wing):
    b = [("root", None, (0, 0, 0)), ("body", "root", body), ("neck", "body", neck), ("head", "neck", head), ("beak", "head", beak), ("tail", "body", tail)]
    b += wing.bones()
    for s, m in (("l", 1), ("r", -1)):
        b += [(f"leg_{s}_1", "body", (hip[0] * m, hip[1], hip[2])), (f"leg_{s}_2", f"leg_{s}_1", (ankle[0] * m, ankle[1], ankle[2]))]
    return b


def flap(up, up2=0, open_=0):
    """Wings raised by `up` degrees (negative = down stroke), the hand opened forward by `open_`."""
    out = {}
    for s, m in (("l", 1), ("r", -1)):
        out[f"wing_{s}_1"] = (0, -up * m, 0)
        q = sw.Matrix.Rotation(math.radians(-up2 * m), 3, "Y") @ sw.Matrix.Rotation(math.radians(-open_ * m), 3, "Z")
        out[f"wing_{s}_2"] = tuple(math.degrees(x) for x in q.to_euler("XYZ"))
    return out


def web_foot(at, ankle, size, r, material="beak", bone="leg_l", toes=3, web=True):
    """Leg and foot of a bird, left side plus mirror. at = foot on the ground."""
    parts = []
    a, g = V(*ankle), V(*at)
    if web:
        verts = [(0, 0.10, 0.10), (-0.52, -0.80, 0.03), (0, -1.0, 0.04), (0.52, -0.80, 0.03), (-0.26, -0.70, 0.05), (0.26, -0.70, 0.05), (0, -0.45, 0.20),
                 (0, 0.10, 0.0), (-0.52, -0.80, 0.0), (0, -1.0, 0.0), (0.52, -0.80, 0.0), (-0.26, -0.70, 0.0), (0.26, -0.70, 0.0)]
        verts = [tuple(g + V(*v) * size) for v in verts]
        faces = [(0, 1, 6), (1, 4, 6), (4, 2, 6), (2, 5, 6), (5, 3, 6), (3, 0, 6), (7, 11, 8), (7, 9, 11), (7, 12, 9), (7, 10, 12),
                 (0, 7, 8, 1), (1, 8, 11, 4), (4, 11, 9, 2), (2, 9, 12, 5), (5, 12, 10, 3), (3, 10, 7, 0)]
        f = sw.from_mesh("foot", verts, faces, material)
        sw._fix_normals(f)
        sw.metric_uv(f)
        parts.append((f, 2))
    else:
        for ang, ln in ((-32, 0.92), (0, 1.0), (32, 0.92), (180, 0.55))[:toes + 1]:
            d = cr.rot_about((0, -1, 0), (0, 0, 1), ang)
            t = sw.tube([tuple(g + V(0, 0, r * 1.5)), tuple(g + d * size * ln * 0.45 + V(0, 0, r * 1.9)), tuple(g + d * size * ln * 0.85 + V(0, 0, r * 0.9)), tuple(g + d * size * ln + V(0, 0, r * 0.25))],
                        [r * 1.05, r * 1.15, r * 1.0, r * 0.25], 5, material)
            parts.append((t, 2))
    shin = sw.tube([tuple(a), tuple((a + g) / 2 + V(0, 0, 0)), tuple(g + V(0, 0, r * 0.8))], [r, r * 0.92, r * 1.15], 6, material)
    parts.append((shin, 2))
    out = []
    for o, k in parts:
        out += [cr.hold(o, f"leg_l_{k}"), cr.hold(cr.mirrored(o), f"leg_r_{k}")]
    return out


def thigh(hip, ankle, r, r2, material):
    o = sw.tube([hip, tuple((V(*hip) * 0.45 + V(*ankle) * 0.55)), ankle], [r, (r + r2) * 0.52, r2], 7, material)
    return [cr.hold(o, "leg_l_1"), cr.hold(cr.mirrored(o), "leg_r_1")]


def review_bird(name, parts, bones, face, face_r, mid, r, folded, up=38, down=-30, open_=25):
    print(f"BONES {name} fold in Unity: " + ", ".join(f"{k} Euler{cr.unity_euler(v)}" for k, v in folded.items()))
    shots = [dict(at=face, r=face_r, yaw=y, pitch=p) for y, p in ((0, 2), (-38, 8), (90, 0), (150, 20))]
    walk = {"leg_l_1": (24, 0, 0), "leg_r_1": (-24, 0, 0), "leg_l_2": (-10, 0, 0), "leg_r_2": (30, 0, 0), "neck": (4, 0, 10), "head": (0, 0, 24), "beak": (14, 0, 0), "tail": (-14, 0, 0)}
    a = {**walk, **folded}
    b = {**flap(up, 14, open_), "leg_l_1": (62, 0, 0), "leg_r_1": (62, 0, 0), "neck": (8, 0, 0), "head": (-6, 0, 0)}
    c = {**flap(down, -10, open_), "leg_l_1": (62, 0, 0), "leg_r_1": (62, 0, 0)}
    P = [(-90, 4, a, 1.0), (-35, 10, a, 1.0), (150, 28, a, 1.0), (180, 60, a, 1.0), (0, 6, b, 1.5), (-40, 20, b, 1.5), (0, 80, {**c, **flap(0, 0, open_)}, 1.5), (35, 14, c, 1.5)]
    poses = [dict(at=mid, r=r * k, yaw=y, pitch=p, pose=q) for y, p, q, k in P]
    return cr.finish_rig(name, parts, bones, shots=shots, poses=poses)


def duck():
    f = Field()
    f.ball((0, 0.015, 0.150), (0.082, 0.130, 0.070), bone="body")
    f.ball((0, -0.070, 0.152), (0.072, 0.072, 0.074), 0.05, "body")
    f.cone((0, 0.080, 0.158), (0, 0.170, 0.205), 0.055, 0.018, 0.05, "tail")
    f.chain([(0, -0.095, 0.185), (0, -0.125, 0.235), (0, -0.130, 0.280)], [0.050, 0.036, 0.036], 0.04, ["neck", "neck"])
    f.ball((0, -0.142, 0.300), (0.045, 0.051, 0.044), 0.02, "head")
    f.ball((0.020, -0.158, 0.290), 0.029, 0.02, "head", mirror=True)
    crest = f.locks([((0, -0.110, 0.318), (0, -0.068, 0.322), 0.018)], 0.012, "head", 0.003)

    def teal(P):
        return np.maximum(0.236 + 0.15 * (P[:, 1] + 0.125) - P[:, 2], P[:, 1] + 0.05)

    def collar(P):
        return np.abs(P[:, 2] - (0.2285 + 0.15 * (P[:, 1] + 0.125))) - 0.0085 + 1.0 * np.maximum(P[:, 1] + 0.05, 0)

    def breast(P):
        return smax(cr.d_ball((0, -0.120, 0.150), (0.095, 0.080, 0.082))(P), -np.minimum(teal(P), collar(P)), 0.0)

    def rump(P):
        return cr.d_ball((0, 0.185, 0.215), (0.060, 0.085, 0.045))(P)
    body = cr.skin("duck", f, ((-0.12, -0.25, 0.0), (0.12, 0.24, 0.37)), 0.0044, 1250, "feather_cream",
                   [Paint("fur_umber", breast), Paint("feather_teal", teal), Paint("feather_main", collar), Paint("feather_dark", rump)],
                   lmin=0.010, lmax=0.034, round_=1.2, pins=crest, zones=[(cr.near([(0.030, -0.17, 0.305)], 0.03), 0.009, 0.013)])
    w = cr.Wing((0.077, -0.058, 0.194), 0.082, 0.128, 44, 0.092, dihedral=6).fit(f, 20, 6)
    hip, ankle = (0.036, 0.010, 0.105), (0.038, 0.022, 0.052)
    bones = bird_bones((0, 0.010, 0.150), (0, -0.090, 0.185), (0, -0.130, 0.275), (0, -0.176, 0.284), (0, 0.105, 0.170), hip, ankle, w)
    cr.weights(body, f, bones, 0.012)
    cr.soft_uv(body, None)
    parts = [body] + w.build(dict(pad="feather_grey", sec="feather_teal", prim="feather_brown", tip="feather_dark", cov="feather_grey"), 5, 5, 0, sec_tip="feather_main", tipfrom=0.78)
    parts += thigh(hip, ankle, 0.024, 0.0085, "feather_cream") + web_foot((0.040, 0.012, 0), ankle, 0.062, 0.0068)
    for i, a in enumerate((-34, -12, 12, 34)):
        d = cr.rot_about((0, 1, 0.42), (0, 0, 1), -a)
        parts.append(cr.hold(cr.blade((a * 0.0005, 0.135, 0.186 - abs(a) * 0.0002), d, (0, -0.4, 1), 0.085, 0.020, "feather_main", "feather_main"), "tail"))
    cp, cw, _ = cr.resample([(0, 0.150, 0.205), (0, 0.186, 0.226), (0, 0.196, 0.254), (0, 0.178, 0.270), (0, 0.160, 0.260), (0, 0.166, 0.248)], [0.012, 0.0115, 0.0105, 0.009, 0.0065, 0.002], 2)
    parts.append(cr.hold(sw.tube([tuple(q) for q in cp], cw, 6, "feather_dark"), "tail"))
    # bill: broad, dished and slightly smiling
    parts.append(cr.hold(cr.loft([((0, -0.170, 0.297), 0.0200, 0.0175, 0.0090), ((0, -0.192, 0.2905), 0.0185, 0.0120, 0.0060), ((0, -0.214, 0.2860), 0.0205, 0.0080, 0.0045),
                                  ((0, -0.236, 0.2850), 0.0235, 0.0065, 0.0040), ((0, -0.251, 0.2860), 0.0180, 0.0045, 0.0035), ((0, -0.2565, 0.2865), 0, 0, 0)], "beak", 10), "head"))
    parts.append(cr.hold(cr.loft([((0, -0.166, 0.2850), 0.0170, 0.0050, 0.0095), ((0, -0.200, 0.2795), 0.0165, 0.0030, 0.0062), ((0, -0.230, 0.2785), 0.0200, 0.0030, 0.0045),
                                  ((0, -0.2430, 0.2800), 0.0150, 0.0020, 0.0030), ((0, -0.2480, 0.2805), 0, 0, 0)], "beak", 8), "beak"))
    for s in (1, -1):
        parts.append(cr.hold(sw.lathe([(0, 0), (0.0026, 0), (0, 0.0016)], 6, "nose_dark", at=(0.0085 * s, -0.203, 0.2955), rot=(0.25, 0.5 * s, 0)), "head"))
        for o in cr.eye(f, (0.034, -0.166, 0.308), (0.86, -0.62, 0.08), (0.0115, 0.0130), side=s, liner_mat="eye_dark", liner=0.10, top=0.17, top_mat="feather_teal", sides=10, h=4e-4, iris="iris_amber", pupil=0.84):
            parts.append(cr.hold(o, "head"))
    review_bird("duck", parts, bones, (0, -0.16, 0.29), 0.085, (0, 0.0, 0.175), 0.20, w.rest)


def gull():
    f = Field()
    f.ball((0, 0.020, 0.205), (0.068, 0.145, 0.064), bone="body")
    f.ball((0, -0.070, 0.208), (0.063, 0.070, 0.066), 0.05, "body")
    f.cone((0, 0.090, 0.208), (0, 0.185, 0.216), 0.046, 0.016, 0.05, "tail")
    f.chain([(0, -0.100, 0.238), (0, -0.132, 0.278), (0, -0.142, 0.302)], [0.046, 0.039, 0.039], 0.04, ["neck", "neck"])
    f.ball((0, -0.150, 0.314), (0.043, 0.050, 0.041), 0.02, "head")
    f.ball((0.018, -0.168, 0.306), 0.027, 0.02, "head", mirror=True)
    body = cr.skin("gull", f, ((-0.12, -0.26, 0.08), (0.12, 0.24, 0.38)), 0.0044, 1000, "feather_main", [], lmin=0.010, lmax=0.036, round_=1.2,
                   zones=[(cr.near([(0.030, -0.18, 0.32)], 0.03), 0.009, 0.013)])
    w = cr.Wing((0.064, -0.072, 0.240), 0.150, 0.315, 34, 0.125, dihedral=8, forward=12).fit(f, 24, 7)
    hip, ankle = (0.030, 0.015, 0.165), (0.032, 0.028, 0.092)
    bones = bird_bones((0, 0.010, 0.205), (0, -0.095, 0.240), (0, -0.140, 0.292), (0, -0.184, 0.302), (0, 0.115, 0.212), hip, ankle, w)
    cr.weights(body, f, bones, 0.012)
    cr.soft_uv(body, None)
    parts = [body] + w.build(dict(pad="feather_grey", sec="feather_grey", prim="feather_grey", tip="feather_dark", cov="feather_grey"), 6, 6, 6, sec_tip="feather_main", tipfrom=0.66)
    parts += thigh(hip, ankle, 0.022, 0.0070, "feather_main") + web_foot((0.034, 0.016, 0), ankle, 0.064, 0.0062)
    for a in (-30, -15, 0, 15, 30):
        d = cr.rot_about((0, 1, 0.02), (0, 0, 1), -a)
        parts.append(cr.hold(cr.blade((a * 0.0006, 0.130, 0.214 - abs(a) * 0.0002), d, (0, 0, 1), 0.112, 0.022, "feather_main", "feather_main"), "tail"))
    parts.append(cr.hold(cr.loft([((0, -0.180, 0.3150), 0.0140, 0.0140, 0.0070), ((0, -0.207, 0.3135), 0.0120, 0.0112, 0.0060), ((0, -0.232, 0.3105), 0.0092, 0.0092, 0.0060),
                                  ((0, -0.2490, 0.3040), 0.0062, 0.0068, 0.0060), ((0, -0.2540, 0.2935), 0, 0, 0)], "beak", 8), "head"))
    parts.append(cr.hold(cr.loft([((0, -0.178, 0.3040), 0.0120, 0.0040, 0.0085), ((0, -0.205, 0.3010), 0.0100, 0.0030, 0.0070), ((0, -0.220, 0.2995), 0.0085, 0.0030, 0.0078),
                                  ((0, -0.2330, 0.2985), 0.0060, 0.0020, 0.0062), ((0, -0.2440, 0.3000), 0, 0, 0)], "beak", 8, other={1: "cloth_coral", 2: "cloth_coral"}), "beak"))
    for s in (1, -1):
        for o in cr.eye(f, (0.031, -0.180, 0.322), (0.82, -0.66, 0.06), (0.0110, 0.0122), side=s, liner_mat="feather_dark", liner=0.14, under=0.7, top=0.20, top_mat="feather_main", sides=10, h=4e-4, iris="iris_amber", pupil=0.80):
            parts.append(cr.hold(o, "head"))
    review_bird("gull", parts, bones, (0, -0.17, 0.305), 0.09, (0, 0.05, 0.19), 0.26, w.rest)


def songbird():
    f = Field()
    f.ball((0, 0.004, 0.060), (0.0345, 0.0400, 0.0345), bone="body")
    f.ball((0, -0.014, 0.090), (0.0285, 0.0290, 0.0265), 0.022, "head")
    f.ball((0.0115, -0.024, 0.086), 0.0165, 0.012, "head", mirror=True)
    f.cone((0, 0.028, 0.058), (0, 0.052, 0.062), 0.018, 0.0075, 0.02, "tail")
    tuft_ = f.locks([((0, -0.010, 0.108), (0, 0.012, 0.126), 0.0085)], 0.008, "head", 0.0016)

    def coral(P):
        g = cr.d_ball((0, -0.034, 0.068), (0.034, 0.030, 0.034))(P)
        return np.maximum(g, P[:, 2] - (0.0905 + 0.12 * np.abs(P[:, 0])))

    def belly(P):
        return cr.d_ball((0, 0.010, 0.032), (0.030, 0.040, 0.0150))(P)
    body = cr.skin("songbird", f, ((-0.05, -0.06, 0.01), (0.05, 0.075, 0.14)), 0.0016, 900, "feather_blue", [Paint("feather_coral", coral), Paint("feather_cream", belly)],
                   lmin=0.0036, lmax=0.013, round_=1.2, pins=tuft_, zones=[(cr.near([(0.018, -0.034, 0.093)], 0.012), 0.0034, 0.0048)])
    w = cr.Wing((0.0330, -0.012, 0.0700), 0.025, 0.043, 46, 0.036, dihedral=6).fit(f, 24, -2, out=0.3)
    hip, ankle = (0.0125, 0.006, 0.034), (0.0135, 0.010, 0.0170)
    bones = bird_bones((0, 0.004, 0.058), (0, -0.006, 0.076), (0, -0.010, 0.084), (0, -0.040, 0.085), (0, 0.036, 0.060), hip, ankle, w)
    cr.weights(body, f, bones, 0.005)
    cr.soft_uv(body, None)
    parts = [body] + w.build(dict(pad="feather_blue", sec="feather_blue", prim="feather_dark", tip="feather_dark", cov="feather_blue"), 4, 4, 0, sec_tip="feather_main", tipfrom=0.74, thick=0.22, root=0.62)
    parts += thigh(hip, ankle, 0.0085, 0.0026, "feather_cream") + web_foot((0.0140, 0.004, 0), ankle, 0.0175, 0.0020, "hoof", web=False)
    for a in (-12, 0, 12):
        d = cr.rot_about((0, 1, 0.14), (0, 0, 1), -a)
        parts.append(cr.hold(cr.blade((a * 0.0002, 0.040, 0.0615 - abs(a) * 0.0001), d, (0, 0, 1), 0.052, 0.0088, "feather_blue" if a else "feather_dark", "feather_dark", 0.7), "tail"))
    parts.append(cr.hold(cr.loft([((0, -0.0370, 0.0885), 0.0068, 0.0052, 0.0030), ((0, -0.0450, 0.0880), 0.0050, 0.0036, 0.0024), ((0, -0.0520, 0.0866), 0.0022, 0.0018, 0.0014), ((0, -0.0560, 0.0850), 0, 0, 0)], "hoof", 8), "head"))
    parts.append(cr.hold(cr.loft([((0, -0.0365, 0.0852), 0.0056, 0.0012, 0.0036), ((0, -0.0440, 0.0848), 0.0038, 0.0010, 0.0024), ((0, -0.0515, 0.0842), 0, 0, 0)], "hoof", 8), "beak"))
    for s in (1, -1):
        for o in cr.eye(f, (0.0185, -0.0345, 0.0945), (0.80, -0.70, 0.10), (0.0062, 0.0068), side=s, liner_mat="feather_main", liner=0.18, under=0.8, lash=None, top=None, sides=10, h=2e-4):
            parts.append(cr.hold(o, "head"))
    review_bird("songbird", parts, bones, (0, -0.02, 0.088), 0.045, (0, 0.012, 0.068), 0.085, w.rest)


def owl():
    f = Field()
    f.ball((0, 0.010, 0.170), (0.094, 0.082, 0.135), bone="body")
    f.ball((0, -0.012, 0.140), (0.082, 0.076, 0.095), 0.04, "body")
    f.ball((0, -0.004, 0.315), (0.104, 0.086, 0.078), 0.035, "head")
    f.ball((0.044, -0.034, 0.312), (0.056, 0.054, 0.056), 0.02, "head", mirror=True)
    f.cone((0, 0.060, 0.095), (0, 0.105, 0.055), 0.040, 0.020, 0.04, "tail")
    horns = f.locks([((0.056, -0.022, 0.372), (0.098, -0.010, 0.428), 0.026)], 0.018, "head", 0.004)
    skirt = f.locks([((0.030, -0.030, 0.085), (0.040, -0.040, 0.030), 0.032)], 0.02, None, 0.012)
    for m, b in ((1, "leg_l_1"), (-1, "leg_r_1")):
        f.parts.append((b, cr.d_cone((0.030 * m, -0.030, 0.085), (0.040 * m, -0.040, 0.030), 0.032, 0.012)))

    def disc(P):
        Q = P * V(1, 1, 1)
        ax = np.abs(Q[:, 0])
        d = np.sqrt(((ax - 0.042) / 0.049) ** 2 + ((P[:, 2] - 0.312) / 0.052) ** 2) - 1
        d = d * 0.05
        return np.maximum(np.minimum(d, np.maximum(ax - 0.020, np.abs(P[:, 2] - 0.300) - 0.036)), P[:, 1] + 0.035)

    def rim(P):
        ax = np.abs(P[:, 0])
        d = np.sqrt(((ax - 0.042) / 0.058) ** 2 + ((P[:, 2] - 0.312) / 0.061) ** 2) - 1
        return np.maximum(d * 0.06, P[:, 1] + 0.024)

    def chest(P):
        return cr.d_ball((0, -0.070, 0.150), (0.066, 0.050, 0.104))(P)
    body = cr.skin("owl", f, ((-0.13, -0.12, -0.01), (0.13, 0.15, 0.46)), 0.0052, 1500, "feather_brown",
                   [Paint("feather_cream", chest), Paint("fur_dark", rim, 0.014, 0.006), Paint("feather_cream", disc, 0.014, 0.006)],
                   lmin=0.011, lmax=0.040, round_=1.2, pins=horns, zones=[(cr.near([(0.045, -0.08, 0.315)], 0.045), 0.010, 0.016), (cr.near(horns, 0.05), 0.011, 0.018)])
    w = cr.Wing((0.092, 0.000, 0.240), 0.085, 0.140, 42, 0.118, dihedral=4).fit(f, 74, -62, tilt=4)
    hip, ankle = (0.036, -0.028, 0.080), (0.040, -0.036, 0.034)
    bones = bird_bones((0, 0.008, 0.150), (0, 0.000, 0.250), (0, 0.000, 0.275), (0, -0.090, 0.290), (0, 0.062, 0.095), hip, ankle, w)
    cr.weights(body, f, bones, 0.014)
    cr.soft_uv(body, None, lambda C: np.full(len(C), 2))
    parts = [body] + w.build(dict(pad="feather_brown", sec="feather_brown", prim="feather_brown", tip="fur_dark", cov="fur_umber"), 5, 5, 5, sec_tip="feather_cream", tipfrom=0.74, round_tip=0.10, width=1.08, root=0.50)
    parts += web_foot((0.041, -0.040, 0), ankle, 0.044, 0.0068, "beak", web=False)
    # breast flecks: small heart-like marks in rows
    marks = []
    for z, xs in ((0.215, (0.0, 0.034)), (0.180, (0.018, 0.050)), (0.145, (0.0, 0.036)), (0.110, (0.018, 0.048)), (0.078, (0.0,))):
        for x in xs:
            for s in ((1, -1) if x else (1,)):
                q = f.hit((x * s, -0.4, z), (0, 1, 0))
                marks.append((q, 0.0078, 0.62, 0.0))
    parts += [cr.follow(o, body) for o in cr.spots(body, f, marks, "feather_brown", sides=6)]
    for a in (-24, 0, 24):
        d = cr.rot_about((0, 0.75, -0.66), (0, 0, 1), -a)
        parts.append(cr.hold(cr.blade((a * 0.0007, 0.070, 0.092), d, (0, 0.66, 0.75), 0.092, 0.024, "feather_brown", "fur_dark", 0.7), "tail"))
    parts.append(cr.hold(cr.loft([((0, -0.080, 0.314), 0.0115, 0.0110, 0.0090), ((0, -0.099, 0.307), 0.0118, 0.0100, 0.0085), ((0, -0.111, 0.293), 0.0095, 0.0080, 0.0075),
                                  ((0, -0.112, 0.278), 0.0055, 0.0050, 0.0050), ((0, -0.106, 0.268), 0, 0, 0)], "beak", 8), "head"))
    parts.append(cr.hold(cr.loft([((0, -0.076, 0.293), 0.0095, 0.0040, 0.0080), ((0, -0.092, 0.288), 0.0085, 0.0030, 0.0065), ((0, -0.102, 0.280), 0, 0, 0)], "beak", 6), "beak"))
    for s in (1, -1):
        for o in cr.eye(f, (0.041, -0.090, 0.316), (0.20, -1, 0.02), (0.0270, 0.0275), side=s, liner_mat="fur_dark", liner=0.13, under=0.7, top=0.22, top_mat="feather_brown", sides=14, h=5e-4, iris="iris_gold", pupil=0.68, slant=-0.03, depth=0.62):
            parts.append(cr.hold(o, "head"))
    review_bird("owl", parts, bones, (0, -0.03, 0.315), 0.13, (0, 0.0, 0.205), 0.235, w.rest)


# ------------------------------------------------------------------ frog, crab, turtle
def toes(at, heading, spread, length, r, bone, material, count=3, pad=1.6):
    """Round toe pads of a frog, left foot and its mirror."""
    out = []
    g = V(*at)
    for i in range(count):
        a = heading + spread * (i - (count - 1) / 2)
        d = V(math.sin(math.radians(a)), -math.cos(math.radians(a)), 0)
        ln = length * (1.0 if count % 2 and i == count // 2 else 0.9)
        t = sw.tube([tuple(g + V(0, 0, r * 0.8)), tuple(g + d * ln * 0.62 + V(0, 0, r * 0.75)), tuple(g + d * ln * 0.90 + V(0, 0, r * 0.80)), tuple(g + d * ln * 1.06 + V(0, 0, r * 0.45))],
                    [r * 1.1, r * 0.85, r * pad, r * 0.55], 6, material, flat=0.62)
        out += [cr.hold(t, bone), cr.hold(cr.mirrored(t), cr.flip_name(bone))]
    return out


def frog():
    f = Field()
    f.ball((0, 0.016, 0.040), (0.043, 0.050, 0.032), bone="body", rot=(-0.28, 0, 0))
    f.ball((0, -0.032, 0.058), (0.046, 0.037, 0.027), 0.022, "head")
    f.ball((0.0265, -0.034, 0.080), 0.0172, 0.007, "head", mirror=True)
    f.ball((0.047, 0.026, 0.027), (0.0155, 0.031, 0.0215), 0.006, "leg_bl_1", rot=(0.35, 0, -0.22), mirror=True)
    f.chain([(0.050, 0.050, 0.011), (0.062, 0.022, 0.0065), (0.070, -0.004, 0.0055)], [0.0095, 0.0070, 0.0062], 0.004, "leg_bl_2", mirror=True)
    f.chain([(0.032, -0.022, 0.036), (0.046, -0.018, 0.021)], [0.0125, 0.0095], 0.008, "leg_fl_1", mirror=True, n=1)
    f.chain([(0.046, -0.018, 0.021), (0.045, -0.036, 0.0065)], [0.0090, 0.0062], 0.004, "leg_fl_2", mirror=True, n=1)

    arms = [cr.d_cone((0.037, -0.020, 0.036), (0.047, -0.018, 0.021), 0.0110, 0.0110), cr.d_cone((0.047, -0.018, 0.021), (0.045, -0.036, 0.0065), 0.0110, 0.0085),
            cr.d_cone((0.052, 0.054, 0.014), (0.064, 0.022, 0.0085), 0.0110, 0.0085), cr.d_cone((0.064, 0.022, 0.0085), (0.071, -0.006, 0.0070), 0.0085, 0.0080)]

    def limbs(P):
        Q = np.abs(P * V(1, 0, 0)) + P * V(0, 1, 1)
        return np.minimum(cr.d_ball((0.049, 0.026, 0.027), (0.0165, 0.036, 0.0240), (0.35, 0, -0.22))(Q),
                          np.min([g(Q) for g in arms], axis=0))

    def pale(P):
        mouth = 0.0505 + 5.5 * P[:, 0] ** 2
        back = 0.030 + 0.012 * step(0.03, -0.01, P[:, 1])
        k = step(-0.012, -0.030, P[:, 1])
        return smax(P[:, 2] - (back * (1 - k) + mouth * k), -limbs(P), 0.004)
    body = cr.skin("frog", f, ((-0.09, -0.08, -0.002), (0.09, 0.075, 0.105)), 0.0021, 1700, "frog_green", [Paint("feather_cream", pale)], lmin=0.0045, lmax=0.015, round_=1.15,
                   zones=[(cr.near([(0.030, -0.045, 0.080)], 0.016), 0.0040, 0.0058)])
    legs_ = {"fl_1": (0.032, -0.022, 0.037), "fl_2": (0.046, -0.018, 0.021), "bl_1": (0.034, 0.030, 0.036), "bl_2": (0.050, 0.048, 0.013)}
    bones = [("root", None, (0, 0, 0)), ("body", "root", (0, 0.020, 0.036)), ("head", "body", (0, -0.012, 0.054))]
    for t in ("fl", "bl"):
        for sd, m in (("l", 1), ("r", -1)):
            for i in (1, 2):
                q = legs_[f"{t}_{i}"]
                bones.append((f"leg_{t[0]}{sd}_{i}", "body" if i == 1 else f"leg_{t[0]}{sd}_1", (q[0] * m, q[1], q[2])))
    cr.weights(body, f, bones, 0.005)
    cr.soft_uv(body, None)
    parts = [body]
    parts += toes((0.045, -0.036, 0), 12, 42, 0.0185, 0.0030, "leg_fl_2", "frog_green")
    parts += toes((0.070, -0.002, 0), 16, 36, 0.0230, 0.0034, "leg_bl_2", "frog_green")
    pts = [f.hit((x, y - 0.2, z), (0, 1, 0)) for x, y, z in ((0, 0, 0.0505), (0.014, 0, 0.0515), (0.028, 0, 0.0548), (0.038, 0, 0.0588))]
    for o in smile(f, pts, 0.0011):
        parts.append(cr.hold(o, "head"))
    for s in (1, -1):
        parts.append(cr.hold(sw.lathe([(0, 0), (0.0011, 0), (0, 0.0007)], 6, "nose_dark", at=f.hit((0.0065 * s, -0.2, 0.0655), (0, 1, 0)), rot=(1.2, 0, 0)), "head"))
        for o in cr.eye(f, (0.0300, -0.0500, 0.0815), (0.62, -0.78, 0.06), (0.0122, 0.0126), side=s, liner_mat="frog_green", liner=0.16, under=1.0, lash=None, top=0.17, top_mat="frog_green", sides=12, h=2e-4, iris="iris_gold", pupil=0.74):
            parts.append(cr.hold(o, "head"))
    blush = cr.spots(body, f, [(f.hit((0.0350 * s, -0.2, 0.0655), (0, 1, 0)), 0.0056, 1.25, 0) for s in (1, -1)], "feather_coral", h=2e-4)
    back = [((x * s, y, 0.2), r) for x, y, r in ((0.014, 0.012, 0.0072), (0.026, 0.032, 0.0056), (0.006, 0.040, 0.0052), (0.026, -0.002, 0.0044)) for s in (1, -1)]
    dots = cr.spots(body, f, [(f.hit(q, (0, 0, -1)), r, 1.2, 0.5) for q, r in back], "leaf_prop", h=2e-4)
    parts += [cr.follow(o, body) for o in blush + dots]
    leap = {"body": (-24, 0, 0), "head": (10, 0, 14)}
    for sd in "lr":
        leap.update({f"leg_b{sd}_1": (52, 0, 0), f"leg_b{sd}_2": (96, 0, 0), f"leg_f{sd}_1": (58, 0, 0), f"leg_f{sd}_2": (30, 0, 0)})
    leap = {k: ((*v, 0, 0, 0.05) if k == "body" else v) for k, v in leap.items()}
    shots = [dict(at=(0, -0.02, 0.055), r=0.062, yaw=y, pitch=p) for y, p in ((0, 4), (-38, 14), (90, 6), (150, 30))]
    poses = [dict(at=(0, 0.02, 0.085), r=0.11, yaw=y, pitch=p, pose=leap) for y, p in ((-90, 4), (-35, 10), (0, 4), (140, 24))]
    cr.finish_rig("frog", parts, bones, shots=shots, poses=poses)


def crab():
    f = Field()
    f.ball((0, 0.010, 0.060), (0.076, 0.054, 0.034), bone="body")
    f.ball((0, 0.004, 0.074), (0.058, 0.044, 0.028), 0.03, "body")
    f.ball((0.034, -0.016, 0.062), (0.038, 0.034, 0.026), 0.02, "body", mirror=True)
    f.cone((0.021, -0.030, 0.088), (0.026, -0.040, 0.116), 0.0085, 0.0075, 0.010, "body", mirror=True)
    f.ball((0.027, -0.042, 0.123), 0.0158, 0.005, "body", mirror=True)

    def pale(P):
        return P[:, 2] - (0.0545 - 0.006 * step(0.0, 0.06, P[:, 1]) + 0.008 * step(0.03, 0.08, np.abs(P[:, 0])))
    body = cr.skin("crab", f, ((-0.10, -0.08, 0.01), (0.10, 0.09, 0.15)), 0.0028, 1100, "crab_red", [Paint("feather_cream", pale)], lmin=0.0055, lmax=0.022, round_=1.2,
                   zones=[(cr.near([(0.028, -0.052, 0.123)], 0.016), 0.0045, 0.0060)])
    roots = [(0.060, -0.010, 0.050), (0.064, 0.014, 0.050), (0.056, 0.036, 0.050)]
    bones = [("root", None, (0, 0, 0)), ("body", "root", (0, 0.008, 0.058)), ("claw_l", "body", (0.058, -0.032, 0.056)), ("claw_r", "body", (-0.058, -0.032, 0.056))]
    for sd, m in (("l", 1), ("r", -1)):
        bones += [(f"leg_{sd}_{i + 1}", "body", (q[0] * m, q[1], q[2])) for i, q in enumerate(roots)]
    cr.weights(body, f, bones, 0.01)
    cr.soft_uv(body, None)
    parts = [body]
    for i, (q, out, back) in enumerate(zip(roots, (0.060, 0.064, 0.056), (-0.030, 0.006, 0.040))):
        a = V(*q)
        path = [a - V(0.012, 0, 0), a + V(out * 0.58, back * 0.50, 0.020), a + V(out * 0.90, back * 0.86, -0.012), a + V(out, back, -0.050)]
        P2, R2, _ = cr.resample(path, [0.0100, 0.0098, 0.0070, 0.0022], 2)
        o = sw.tube([tuple(p) for p in P2], R2, 6, "crab_red")
        parts += [cr.hold(o, f"leg_l_{i + 1}"), cr.hold(cr.mirrored(o), f"leg_r_{i + 1}")]
    # claws: the left one is a little bigger
    c = Field()
    c.chain([(0.052, -0.026, 0.056), (0.086, -0.044, 0.050), (0.098, -0.066, 0.058)], [0.0105, 0.0110, 0.0115], n=2)
    c.ball((0.095, -0.090, 0.067), (0.0235, 0.0290, 0.0215), 0.008, rot=(0, 0, 0.15))
    c.chain([(0.103, -0.106, 0.077), (0.100, -0.132, 0.084), (0.082, -0.150, 0.077)], [0.0130, 0.0105, 0.0030], 0.008, n=2)
    c.chain([(0.085, -0.104, 0.054), (0.074, -0.122, 0.048), (0.066, -0.138, 0.055)], [0.0110, 0.0080, 0.0026], 0.006, n=2)
    c.cone((0.086, -0.108, 0.067), (0.066, -0.150, 0.066), 0.0030, 0.0125, op="sub", k=0.004)

    def tips(P):
        return P[:, 1] + 0.124 + 0.3 * (P[:, 0] - 0.085)
    claw = cr.skin("claw", c, ((0.03, -0.17, 0.02), (0.135, -0.005, 0.11)), 0.0024, 520, "crab_red", [Paint("feather_cream", tips)], lmin=0.0050, lmax=0.017, half=False, round_=1.2)
    cr.soft_uv(claw, None)
    other = cr.mirrored(claw)
    J = sw.Vector((-0.058, -0.032, 0.056))
    other.data.transform(sw.Matrix.Translation(J) @ sw.Matrix.Scale(0.86, 4) @ sw.Matrix.Translation(-J))
    parts += [cr.hold(claw, "claw_l"), cr.hold(other, "claw_r")]
    pts = [f.hit((x, -0.2, z), (0, 1, 0)) for x, z in ((0, 0.0660), (0.0065, 0.0668), (0.0125, 0.0700))]
    for o in smile(f, pts, 0.0015):
        parts.append(cr.hold(o, "body"))
    for s in (1, -1):
        for o in cr.eye(f, (0.0290, -0.057, 0.1235), (0.24, -0.96, 0.04), (0.0128, 0.0134), side=s, liner_mat="crab_red", liner=0.12, under=1.0, lash=None, top=0.13, top_mat="crab_red", sides=12, h=2e-4):
            parts.append(cr.hold(o, "body"))
    marks = [((0.0, 0.034), 0.0085), ((0.030, 0.026), 0.0070), ((-0.030, 0.026), 0.0070), ((0.016, 0.006), 0.0046), ((-0.016, 0.006), 0.0046), ((0.050, 0.008), 0.0044), ((-0.050, 0.008), 0.0044)]
    parts += [cr.follow(o, body) for o in cr.spots(body, f, [(f.hit((x, y, 0.3), (0, 0, -1)), r, 1.15, 0) for (x, y), r in marks], "feather_cream", h=2e-4)]
    parts += [cr.follow(o, body) for o in cr.spots(body, f, [(f.hit((0.0380 * s, -0.2, 0.0705), (0, 1, 0)), 0.0068, 1.3, 0) for s in (1, -1)], "feather_coral", h=2e-4)]
    wave = {"claw_l": (-52, 0, 0), "claw_r": (-16, 0, 20), "leg_l_1": (0, -16, 0), "leg_l_2": (0, 8, 14), "leg_l_3": (0, -14, 0), "leg_r_1": (0, -8, 10), "leg_r_2": (0, 16, 0), "leg_r_3": (0, -8, 8)}
    shots = [dict(at=(0, -0.02, 0.085), r=0.085, yaw=y, pitch=p) for y, p in ((0, 6), (-38, 16), (90, 6), (150, 40))]
    poses = [dict(at=(0, -0.02, 0.070), r=0.14, yaw=y, pitch=p, pose=wave) for y, p in ((0, 6), (-35, 16), (60, 20), (180, 60))]
    cr.finish_rig("crab", parts, bones, shots=shots, poses=poses)


def paddle(path, widths, bone, top, under, patch, patches, thick=(0.24, 0.15)):
    """Flipper: a flat tapered blade with rounded patches (t along, u across, radius, stretch). Returns both sides, bound."""
    P2, W2, _ = cr.resample(path, widths, 2)
    rings = [(tuple(p), w, w * thick[0] + 0.004, w * thick[1] + 0.003) for p, w in zip(P2, W2)]
    rings.append((tuple(P2[-1] + (P2[-1] - P2[-2]) * 0.35), 0, 0, 0))
    o = cr.loft(rings, top, 8, 0.9, under=under)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(P2, axis=0), axis=1))])
    tree = sw.BVHTree.FromPolygons([v.co for v in o.data.vertices], [tuple(p.vertices) for p in o.data.polygons])
    out = [o]
    for t, u, r, st in patches:
        x = t * L[-1]
        c = V(*[np.interp(x, L, np.array(P2)[:, k]) for k in range(3)])
        d = cr.unit(V(*[np.interp(x + 0.01, L, np.array(P2)[:, k]) - np.interp(x - 0.01, L, np.array(P2)[:, k]) for k in range(3)]))
        side = cr.unit(np.cross(d, V(0, 0, 1)))
        c = c + side * u * float(np.interp(x, L, W2))
        n = 7
        V3, N3 = [], []
        for k in [None] + list(range(n)):
            q = c if k is None else c + (d * st * math.cos(2 * math.pi * k / n) + side * math.sin(2 * math.pi * k / n)) * r
            h, nn, _, _ = tree.ray_cast(sw.Vector(q) + sw.Vector((0, 0, 0.2)), sw.Vector((0, 0, -1)))
            if h is None:
                break
            V3.append(h + nn * (r * 0.10 if k is None else r * 0.05))
            N3.append(nn[:])
        if len(V3) == n + 1:
            s_ = sw.from_mesh("patch", V3, [(0, 1 + k, 1 + (k + 1) % n) for k in range(n)], patch)
            if s_.data.polygons[0].normal.z < 0:
                s_.data.flip_normals()
            cr.set_vec(s_, np.array(N3))
            sw.metric_uv(s_)
            out.append(s_)
    return [cr.hold(q, bone) for q in out] + [cr.hold(cr.mirrored(q), cr.flip_name(bone)) for q in out]


def turtle():
    f = Field()
    f.ball((0, -0.030, 0.112), (0.205, 0.215, 0.092))
    f.ball((0, 0.110, 0.104), (0.150, 0.180, 0.074), 0.09)
    f.ball((0, 0.000, 0.088), (0.226, 0.262, 0.024), 0.028)
    f.cone((0, 0.180, 0.088), (0, 0.288, 0.080), 0.085, 0.020, 0.05, flat=((0, 0, 1), 0.30))
    shell = cr.skin("shell", f, ((-0.25, -0.29, 0.04), (0.25, 0.33, 0.23)), 0.0085, 420, "sand", [Paint("feather_cream", lambda P: P[:, 2] - 0.078)], lmin=0.022, lmax=0.070, round_=1.5)
    cr.soft_uv(shell, None)
    parts = [cr.hold(shell, "body")]
    seeds = np.array([(0, -0.172), (0, -0.064), (0, 0.048), (0, 0.150)] + [(x * s, y) for x, y in ((0.112, -0.135), (0.132, -0.020), (0.118, 0.092), (0.066, 0.196)) for s in (1, -1)])

    ring = [np.linalg.norm(f.hit((0.6 * math.cos(a), 0.6 * math.sin(a), 0.088), (-math.cos(a), -math.sin(a), 0))[:2]) for a in np.linspace(0, 2 * math.pi, 96, endpoint=False)]

    def edge(k, a):
        r = k * np.interp(a % (2 * math.pi), np.linspace(0, 2 * math.pi, 97), ring + ring[:1])
        return V(r * math.cos(a), r * math.sin(a))
    line = [edge(0.80, 2 * math.pi * i / 48) for i in range(48)]
    tone = np.random.RandomState(4).uniform(0.05, 0.95, 64)
    for i in range(len(seeds)):
        poly = cr.round_poly(cr.cell(i, seeds, line, 0.0062), 12)
        parts.append(cr.hold(cr.plate(f, poly, "turtle_shell", 0.0065, 0.0050, rings=(1.0, 0.93, 0.55), top=0.5, rnd=tone[i if i < 4 else 4 + (i - 4) // 2]), "body"))
    m = 22
    for i in range(m):
        a0, a1 = 2 * math.pi * (i + 0.12) / m, 2 * math.pi * (i + 0.88) / m
        quad = [edge(0.855, a0), edge(0.975, a0), edge(0.985, (a0 + a1) / 2), edge(0.975, a1), edge(0.855, a1)]
        parts.append(cr.hold(cr.plate(f, cr.round_poly(quad, 7, 1), "turtle_shell", 0.0055, 0.0015, rings=(1.0, 0.84), top=0.5, rnd=0.62 + 0.3 * (min(i, m - 1 - i) % 2)), "body"))

    b = Field()
    b.ball((0, 0.010, 0.078), (0.186, 0.232, 0.050), bone="body")
    b.chain([(0, -0.170, 0.092), (0, -0.265, 0.110), (0, -0.320, 0.130)], [0.076, 0.064, 0.060], 0.04, ["body", "head"])
    b.ball((0, -0.355, 0.146), (0.070, 0.076, 0.066), 0.03, "head")
    b.ball((0.030, -0.385, 0.128), (0.040, 0.044, 0.036), 0.02, "head", mirror=True)
    b.ball((0, -0.420, 0.126), (0.034, 0.030, 0.032), 0.03, "head")
    b.cone((0, 0.240, 0.070), (0, 0.330, 0.052), 0.030, 0.007, 0.02, "body")
    b.cone((0.070, -0.100, 0.085), (0.135, -0.145, 0.082), 0.050, 0.040, 0.03, "body", mirror=True, flat=((0, 0, 1), 0.42))

    def pale(P):
        return smax(P[:, 2] - (0.066 + 0.044 * step(-0.18, -0.36, P[:, 1])), np.abs(P[:, 0]) - 0.150, 0.01)
    skin_ = cr.skin("turtle", b, ((-0.22, -0.48, 0.01), (0.22, 0.36, 0.24)), 0.0072, 950, "turtle_skin", [Paint("feather_cream", pale)], lmin=0.014, lmax=0.070, round_=1.25,
                    zones=[(cr.near([(0.055, -0.390, 0.160)], 0.036), 0.012, 0.018)])
    bones = [("root", None, (0, 0, 0)), ("body", "root", (0, 0.010, 0.090)), ("head", "body", (0, -0.235, 0.105)),
             ("flip_fl", "body", (0.145, -0.150, 0.084)), ("flip_fr", "body", (-0.145, -0.150, 0.084)), ("flip_bl", "body", (0.110, 0.195, 0.070)), ("flip_br", "body", (-0.110, 0.195, 0.070))]
    cr.weights(skin_, b, bones, 0.020)
    cr.soft_uv(skin_, None)
    parts += [skin_]
    parts += paddle([(0.095, -0.112, 0.086), (0.165, -0.168, 0.080), (0.250, -0.206, 0.070), (0.335, -0.178, 0.052), (0.393, -0.085, 0.030), (0.410, 0.015, 0.010)], [0.026, 0.050, 0.065, 0.060, 0.041, 0.010], "flip_fl", "turtle_skin", "feather_cream", "turtle_shell",
                    [(0.30, 0.30, 0.0185, 1.5), (0.36, -0.40, 0.0165, 1.4), (0.42, 0.34, 0.0190, 1.5), (0.53, -0.36, 0.0180, 1.5), (0.62, 0.36, 0.0165, 1.5), (0.72, -0.22, 0.0140, 1.6), (0.83, 0.10, 0.0110, 1.7)])
    parts += paddle([(0.095, 0.180, 0.070), (0.150, 0.248, 0.050), (0.184, 0.318, 0.028), (0.186, 0.365, 0.012)], [0.036, 0.050, 0.040, 0.010], "flip_bl", "turtle_skin", "feather_cream", "turtle_shell",
                    [(0.42, 0.25, 0.0170, 1.3), (0.60, -0.30, 0.0130, 1.3), (0.74, 0.20, 0.0110, 1.4)])
    pts = [b.hit((x, -0.8, z), (0, 1, 0)) for x, z in ((0, 0.1140), (0.014, 0.1145), (0.028, 0.1180), (0.044, 0.1270))]
    for o in smile(b, pts, 0.0022):
        parts.append(cr.hold(o, "head"))
    for s in (1, -1):
        parts.append(cr.hold(sw.lathe([(0, 0), (0.0026, 0), (0, 0.0016)], 6, "nose_dark", at=b.hit((0.010 * s, -0.8, 0.1380), (0, 1, 0)), rot=(1.2, 0, 0)), "head"))
        for o in cr.eye(b, (0.0600, -0.3920, 0.1580), (0.76, -0.64, 0.06), (0.0225, 0.0235), side=s, liner_mat="fur_dark", liner=0.10, under=0.7, top=0.23, top_mat="turtle_skin", sides=12, h=5e-4, iris="iris_amber", pupil=0.80, slant=0.03):
            parts.append(cr.hold(o, "head"))
    m = [((0, -0.318), 0.0190, 1.0, 0), ((0.027, -0.300), 0.0135, 1.2, 0.6), ((-0.027, -0.300), 0.0135, 1.2, -0.6), ((0.0, -0.362), 0.0110, 1.3, 0), ((0.027, -0.340), 0.0100, 1.0, 0), ((-0.027, -0.340), 0.0100, 1.0, 0)]
    parts += [cr.follow(o, skin_) for o in cr.spots(skin_, b, [(b.hit((x, y, 0.6), (0, 0, -1)), r, st, an) for (x, y), r, st, an in m], "turtle_shell", sides=7, puff=0.09)]
    swim = {"flip_fl": (0, -34, -14), "flip_fr": (0, 34, 14), "flip_bl": (18, 10, 0), "flip_br": (-14, 0, 0), "head": (-12, 0, 16)}
    down = {"flip_fl": (0, 38, 20), "flip_fr": (0, -38, -20), "flip_bl": (-10, 0, 0), "flip_br": (16, 0, 0), "head": (6, 0, -10)}
    shots = [dict(at=(0, -0.34, 0.135), r=0.13, yaw=y, pitch=p) for y, p in ((0, 4), (-38, 12), (90, 4), (150, 34))]
    poses = [dict(at=(0, -0.03, 0.11), r=0.42, yaw=y, pitch=p, pose=q) for y, p, q in ((-35, 16, swim), (0, 4, swim), (-40, 34, down), (0, 88, swim))]
    cr.finish_rig("turtle", parts, bones, shots=shots, poses=poses)


# ------------------------------------------------------------------ dolphin
def curve_of(rows, n=400):
    """Smooth curves through rows of (y, a, b, ..): returns fn(y) -> one array per column."""
    R = np.array(rows, float)
    y = R[:, 0]
    m = np.gradient(R[:, 1:], y, axis=0)
    t = np.linspace(y[0], y[-1], n)
    i = np.clip(np.searchsorted(y, t, "right") - 1, 0, len(y) - 2)
    w = (y[i + 1] - y[i])[:, None]
    u = ((t - y[i])[:, None]) / w
    A, B = R[i, 1:], R[i + 1, 1:]
    T = A * (2 * u ** 3 - 3 * u ** 2 + 1) + B * (3 * u ** 2 - 2 * u ** 3) + m[i] * w * (u ** 3 - 2 * u ** 2 + u) + m[i + 1] * w * (u ** 3 - u ** 2)
    return lambda q: [np.interp(q, t, T[:, k]) for k in range(T.shape[1])]


def d_sections(rows):
    """A body from oval sections: rows of (y, middle height, half height, half width). Round at both ends."""
    c, y0, y1 = curve_of(rows), rows[0][0], rows[-1][0]

    def f(P):
        y = np.clip(P[:, 1], y0, y1)
        zc, h, w = c(y)
        r = np.stack([w, np.minimum(w, h), h], 1)
        q = np.stack([P[:, 0], P[:, 1] - y, P[:, 2] - zc], 1)
        k0 = np.sqrt(((q / r) ** 2).sum(1))
        k1 = np.sqrt(((q / (r * r)) ** 2).sum(1))
        return np.where(k0 < 1e-6, -r.min(1), k0 * (k0 - 1) / np.maximum(k1, 1e-9))
    return f


def d_plate(poly, at, u, v, thick, rim, taper=0.35, bend=None):
    """A fin: the outline `poly` in the plane (u, v) through `at`, thickest `rim` metres inside the edge and thinner toward the far end of v."""
    Q = np.array(poly, float)
    A, B = Q, np.roll(Q, -1, 0)
    u, v = cr.unit(u), cr.unit(v)
    n = np.cross(u, v)
    top = Q[:, 1].max()

    def f(P):
        p = P - V(*at)
        a, b, c = p @ u, p @ v, p @ n
        if bend is not None:
            c = c - bend(a, b)
        p2 = np.stack([a, b], 1)
        best = np.full(len(P), 1e9)
        inside = np.zeros(len(P), bool)
        for s, e in zip(A, B):
            d = e - s
            t = np.clip(((p2 - s) @ d) / max(d @ d, 1e-12), 0, 1)
            best = np.minimum(best, np.linalg.norm(p2 - s - t[:, None] * d, axis=1))
            cross = ((s[1] > b) != (e[1] > b)) & (a < (e[0] - s[0]) * (b - s[1]) / ((e[1] - s[1]) or 1e-12) + s[0])
            inside ^= cross
        k = np.clip(best / rim, 0, 1)
        half = thick * (1 - (1 - taper) * np.clip(b / top, 0, 1)) * np.sqrt(np.maximum(1 - (1 - k) ** 2, 0))
        return np.where(inside, np.maximum((np.abs(c) - half) * 0.8, -thick), np.hypot(best, c) * 0.9)
    return f


def blade_of(rows, at, along, back, material, n=9, mirror=False, droop=0.0):
    """A smooth flipper or fluke. rows = (metres along, front edge, back edge, half thickness), the last row is the tip. `along` points outward, `back` to the back edge.
    mirror = one piece from tip to tip, with row 0 in the middle."""
    along, back = cr.unit(along), cr.unit(back)
    c = curve_of(rows)
    t = np.linspace(0, 1, n) ** 0.92 * (rows[-1][0] - rows[0][0]) + rows[0][0]
    spans = [(x, 1) for x in t] if not mirror else [(x, -1) for x in t[:0:-1]] + [(x, 1) for x in t]
    shape = ((0.0, 0.0), (0.07, 0.62), (0.30, 1.0), (0.66, 0.62), (1.0, 0.0), (0.66, -0.52), (0.30, -0.85), (0.07, -0.55))
    verts, faces, k = [], [], len(shape)
    for x, side in spans:
        a, b, h = (float(v[0]) for v in c(np.array([x])))
        h = max(h, 0.0025)
        w = along * V(side, 1, 1) if mirror else along
        up = np.cross(back, along)
        up = up if up[2] > 0 else -up
        o = V(*at) + w * x - V(0, 0, 1) * droop * x * x
        for u, z in shape:
            verts.append(o + back * (a + (b - a) * u) + up * h * z)
    m = len(spans)
    for j in range(m - 1):
        for i in range(k):
            a, b = j * k + i, j * k + (i + 1) % k
            faces.append((a, b, b + k, a + k))
    faces += [tuple(range(k)), tuple(range((m - 1) * k, m * k))]
    ob = sw.from_mesh("blade", [tuple(v) for v in verts], faces, material)
    sw._fix_normals(ob)
    sw._face_attr(ob.data, "rnd", 0.5)
    sw.metric_uv(ob)
    ob.data.shade_smooth()
    cr.set_vec(ob, np.array([v.normal[:] for v in ob.data.vertices]))
    return ob


def dolphin():
    """2.4 m from the beak to the flukes. The hands of a rider hold the back fin, which belongs to the bone "body"."""
    f = Field()
    trunk = d_sections([(-0.64, 0.000, 0.176, 0.170), (-0.45, -0.004, 0.226, 0.215), (-0.22, -0.004, 0.252, 0.236), (0.02, 0.002, 0.246, 0.222), (0.28, 0.010, 0.204, 0.172),
                        (0.52, 0.014, 0.148, 0.112), (0.74, 0.012, 0.100, 0.066), (0.92, 0.006, 0.066, 0.044), (1.06, 0.000, 0.030, 0.040)])
    f.add(trunk, 0, "body")
    f.ball((0, -0.700, 0.006), (0.170, 0.215, 0.168), 0.10, "head")
    f.ball((0, -0.812, 0.030), (0.122, 0.112, 0.112), 0.07, "head")
    f.ball((0.082, -0.735, -0.060), (0.080, 0.110, 0.072), 0.06, "head", mirror=True)
    f.cone((0, -0.860, -0.056), (0, -1.055, -0.070), 0.094, 0.060, 0.045, "head", flat=((0, 0, 1), 0.74))
    f.ball((0, -1.066, -0.070), (0.062, 0.056, 0.045), 0.03, "head")
    # back fin, flippers, flukes
    back = cr.round_poly([(-0.265, 0.120), (-0.205, 0.236), (-0.110, 0.345), (0.000, 0.448), (0.120, 0.512), (0.196, 0.520), (0.172, 0.462), (0.146, 0.390), (0.150, 0.300), (0.196, 0.225), (0.225, 0.120)], 40, 2)
    fin = d_plate(back, (0, 0, 0), (0, 1, 0), (0, 0, 1), 0.036, 0.085, 0.42)
    f.add(fin, 0.055, "body")
    span, chord = cr.unit(V(0.66, 0.46, -0.60)), V(-0.30, 0.95, 0.02)
    chord = cr.unit(chord - span * (chord @ span))
    shoulder = V(0.140, -0.415, -0.120)

    line = curve_of([(-1.20, -0.084), (-1.00, -0.090), (-0.86, -0.094), (-0.74, -0.112), (-0.62, -0.118), (-0.45, -0.100), (-0.25, -0.085), (0.00, -0.090), (0.25, -0.082), (0.48, -0.075), (0.66, -0.082), (0.80, -0.160)])
    cape = curve_of([(-1.20, 0.060), (-0.98, 0.030), (-0.90, 0.045), (-0.80, 0.072), (-0.62, 0.095), (-0.42, 0.105), (-0.20, 0.070), (0.02, 0.028), (0.22, 0.030), (0.40, 0.040), (0.58, 0.010), (0.74, -0.060), (0.86, -0.200)])
    skin_ = cr.skin("dolphin", f, ((-0.30, -1.20, -0.32), (0.30, 1.16, 0.56)), 0.0105, 2900, "dolphin_side",
                    [Paint("dolphin_belly", lambda P: P[:, 2] - line(P[:, 1])[0], 0.030, 0.03),
                     Paint("dolphin_back", lambda P: cape(P[:, 1])[0] - P[:, 2], 0.030, 0.03)],
                    lmin=0.016, lmax=0.115, round_=1.3,
                    zones=[(cr.near([(0.150, -0.740, -0.030)], 0.060), 0.014, 0.026), (lambda P: P[:, 1] + 0.86, 0.016, 0.050), (lambda P: np.maximum(fin(P) - 0.010, 0.30 - P[:, 2]), 0.018, 0.055)])
    bones = [("root", None, (0, 0, 0)), ("body", "root", (0, -0.150, 0.0)), ("head", "body", (0, -0.500, 0.0)), ("tail_1", "body", (0, 0.300, 0.005)), ("tail_2", "tail_1", (0, 0.540, 0.012)),
             ("tail_3", "tail_2", (0, 0.760, 0.010)), ("fluke", "tail_3", (0, 0.965, 0.003)), ("flip_l", "body", (0.165, -0.405, -0.140)), ("flip_r", "body", (-0.165, -0.405, -0.140))]
    names = [b[0] for b in bones]

    def bind(ob):
        P = cr.verts_of(ob)
        W = np.zeros((len(P), len(names)))
        y = P[:, 1]
        on = {"head": 1 - step(-0.66, -0.36, y), "tail_1": step(0.14, 0.44, y), "tail_2": step(0.42, 0.66, y), "tail_3": step(0.65, 0.87, y), "fluke": step(0.91, 1.02, y)}
        stiff = step(0.215, 0.275, P[:, 2]) * step(0.34, 0.24, y)      # the back fin does not bend with the back under it
        for k in ("tail_1",):
            on[k] = on[k] * (1 - stiff)
        W[:, names.index("head")] = on["head"]
        chain_ = ["body", "tail_1", "tail_2", "tail_3", "fluke"]
        for i, b in enumerate(chain_):
            own = on[b] if i else 1 - on["head"]
            W[:, names.index(b)] = own - (on[chain_[i + 1]] if i + 1 < len(chain_) else 0)
        W = np.maximum(W, 0)
        return cr.put_weights(ob, names, W / np.maximum(W.sum(1, keepdims=True), 1e-9))
    bind(skin_)
    cr.soft_uv(skin_, None)
    parts = [skin_]
    flip = blade_of([(-0.06, -0.080, 0.080, 0.040), (0.06, -0.100, 0.092, 0.034), (0.19, -0.088, 0.104, 0.027), (0.31, -0.036, 0.126, 0.020), (0.41, 0.040, 0.150, 0.013), (0.47, 0.108, 0.164, 0.007), (0.495, 0.156, 0.166, 0.002)],
                    shoulder, span, chord, "dolphin_back", 10)
    parts += [cr.hold(flip, "flip_l"), cr.hold(cr.mirrored(flip), "flip_r")]
    parts.append(bind(blade_of([(0.0, 0.880, 1.128, 0.050), (0.045, 0.915, 1.168, 0.040), (0.10, 0.955, 1.186, 0.031), (0.18, 1.018, 1.200, 0.024), (0.26, 1.095, 1.226, 0.018), (0.33, 1.178, 1.264, 0.012), (0.375, 1.252, 1.298, 0.007), (0.392, 1.302, 1.312, 0.002)],
                               (0, 0, 0.002), (1, 0, 0), (0, 1, 0), "dolphin_back", 9, mirror=True, droop=0.12)))
    grin = [f.hit((x, y - 0.0, z), d) for x, y, z, d in ((0, -1.6, -0.079, (0, 1, 0)), (0.030, -1.6, -0.079, (0, 1, 0)), (0.6, -1.060, -0.080, (-1, 0, 0)), (0.6, -0.980, -0.084, (-1, 0, 0)), (0.6, -0.900, -0.088, (-1, 0, 0)),
                                                         (0.6, -0.840, -0.084, (-1, 0, 0)), (0.6, -0.795, -0.070, (-1, 0, 0)), (0.6, -0.765, -0.048, (-1, 0, 0)))]
    for o in cr.line_on(f, grin, 0.0050, "nose_dark", mirror=True, n=2, sides=4):
        parts.append(cr.hold(o, "head"))
    for o in cr.line_on(f, [f.hit((x, y, 0.8), (0, 0, -1)) for x, y in ((-0.026, -0.585), (-0.014, -0.602), (0, -0.608), (0.014, -0.602), (0.026, -0.585))], 0.0055, "nose_dark", n=2, sides=4):
        parts.append(cr.hold(o, "head"))
    for s in (1, -1):
        for o in cr.eye(f, (0.170, -0.722, -0.020), (0.92, -0.38, 0.06), (0.0345, 0.0360), side=s, liner_mat="dolphin_back", liner=0.24, under=0.6, top=0.12, top_mat="dolphin_side", sides=12, slant=0.02, h=1e-3):
            parts.append(cr.hold(o, "head"))
    wave = {"head": (6, 0, 0), "tail_1": (-10, 0, 0), "tail_2": (-14, 0, 0), "tail_3": (-12, 0, 0), "fluke": (26, 0, 0), "flip_l": (0, 14, 0), "flip_r": (0, -14, 0)}
    arc = {"head": (14, 0, 0), "tail_1": (14, 0, 0), "tail_2": (18, 0, 0), "tail_3": (18, 0, 0), "fluke": (16, 0, 0), "flip_l": (0, -20, -10), "flip_r": (0, 20, 10)}
    shots = [dict(at=(0, -0.86, -0.02), r=0.33, yaw=y, pitch=p) for y, p in ((0, 4), (-38, 10), (90, 2), (-60, -18))]
    poses = [dict(at=(0, 0.02, 0.0), r=1.28, yaw=y, pitch=p, pose=q) for y, p, q in ((90, 4, wave), (-50, 18, wave), (90, 4, arc), (-125, 24, arc))]
    poses += [dict(at=(0, 1.02, 0.0), r=0.45, yaw=y, pitch=p) for y, p in ((0, 88), (150, 30))] + [dict(at=(0.28, -0.25, -0.2), r=0.40, yaw=y, pitch=p) for y, p in ((90, 10), (0, 60))]
    cr.finish_rig("dolphin", parts, bones, ground=False, shots=shots, poses=poses)


# ------------------------------------------------------------------ fish: no bones, the shader waves them by vertex colour alpha
def tail_sway(head, tip, power=1.5):
    return lambda P: np.clip((P[:, 1] - head) / (tip - head), 0, 1) ** power


def side_eyes(f, at, look, r, rim, **kw):
    out = []
    for s in (1, -1):
        out += cr.eye(f, at, look, r, side=s, liner_mat=rim, lash=None, h=3e-4, sides=12, **kw)
    return out


def both(o):
    return [o, cr.mirrored(o)]


def fish_a():
    f = Field()
    f.ball((0, -0.015, 0.002), (0.050, 0.098, 0.074))
    f.ball((0, -0.080, -0.004), (0.043, 0.054, 0.054), 0.04)
    f.cone((0, 0.050, 0.006), (0, 0.128, 0.010), 0.040, 0.016, 0.05, flat=((1, 0, 0), 0.62))
    f.ball((0, -0.128, -0.010), (0.014, 0.012, 0.010), 0.02)

    def cream(P):
        return P[:, 2] + 0.018 + 0.010 * np.sin(P[:, 1] * 42 + 0.6) - 0.030 * step(-0.02, -0.12, P[:, 1])
    body = cr.skin("fish_a", f, ((-0.07, -0.16, -0.09), (0.07, 0.16, 0.10)), 0.0040, 900, "fish_orange", [Paint("fish_cream", cream)], lmin=0.008, lmax=0.030, round_=1.2,
                   zones=[(cr.near([(0.040, -0.095, 0.012)], 0.020), 0.007, 0.010)])
    cr.soft_uv(body, None)
    parts = [body]
    parts.append(cr.fin([(0, 0.112, 0.026), (0, 0.120, 0.008), (0, 0.112, -0.010)], [(0.012, 0.222, 0.098), (0.004, 0.226, 0.052), (0, 0.190, 0.010), (-0.004, 0.220, -0.036), (-0.012, 0.212, -0.080)], "fish_orange", 0.009, 10, 4, "fish_cream", 0.62, 0.07))
    parts.append(cr.fin([(0, -0.050, 0.060), (0, 0.010, 0.066), (0, 0.075, 0.036)], [(0, -0.026, 0.104), (0, 0.030, 0.124), (0, 0.108, 0.082)], "fish_orange", 0.009, 8, 3, "fish_cream", 0.62, 0.08, fan=0.22))
    parts.append(cr.fin([(0, 0.048, -0.046), (0, 0.090, -0.020)], [(0, 0.075, -0.088), (0, 0.128, -0.050)], "fish_orange", 0.007, 6, 3, "fish_cream", 0.6, 0.08, fan=0.32))
    parts += both(cr.fin([(0.044, -0.052, -0.012), (0.045, -0.040, -0.034)], [(0.092, -0.004, 0.000), (0.098, 0.012, -0.030), (0.070, 0.012, -0.056)], "fish_orange", 0.007, 6, 3, "fish_cream", 0.6, 0.08, cup=0.004, fan=0.30))
    parts += both(cr.fin([(0.018, -0.030, -0.066), (0.016, 0.000, -0.064)], [(0.036, 0.008, -0.106), (0.022, 0.040, -0.096)], "fish_orange", 0.006, 6, 3, "fish_cream", 0.6, 0.08, fan=0.30))
    parts += side_eyes(f, (0.040, -0.096, 0.014), (0.90, -0.42, 0.06), (0.0165, 0.0170), "fish_cream", liner=0.16, under=1.0, iris="iris_amber", pupil=0.82, top=None)
    parts += smile(f, [f.hit((x, -0.4, z), (0, 1, 0)) for x, z in ((0, -0.0140), (0.007, -0.0135), (0.014, -0.0095))], 0.0016)
    parts += cr.spots(body, f, [((0.034 * s, -0.114, -0.0085), 0.0066, 1.25, 0) for s in (1, -1)], "feather_coral", h=3e-4)
    shots = [dict(at=(0, -0.05, 0), r=0.10, yaw=y, pitch=p) for y, p in ((0, 4), (-42, 10), (90, 0), (150, 24))]
    cr.finish_still("fish_a", parts, tail_sway(-0.10, 0.225), shots=shots)


def fish_b():
    f = Field()
    f.chain([(0, -0.142, -0.002), (0, -0.085, 0.002), (0, 0.010, 0.002), (0, 0.120, 0.002)], [0.017, 0.033, 0.035, 0.0100], n=3, flat=((1, 0, 0), 0.70))

    def teal(P):
        return 0.004 + 0.0035 * np.sin(P[:, 1] * 55) - P[:, 2] - 0.05 * np.maximum(-0.105 - P[:, 1], 0)

    def white(P):
        return P[:, 2] + 0.015
    body = cr.skin("fish_b", f, ((-0.045, -0.18, -0.05), (0.045, 0.15, 0.05)), 0.0030, 760, "fish_silver", [Paint("fish_teal", teal), Paint("fish_cream", white)], lmin=0.0065, lmax=0.026, round_=1.25,
                   zones=[(cr.near([(0.020, -0.118, 0.006)], 0.013), 0.0050, 0.0072)])
    cr.soft_uv(body, None)
    parts = [body]
    parts.append(cr.fin([(0, 0.108, 0.013), (0, 0.114, 0.002), (0, 0.108, -0.009)], [(0, 0.196, 0.062), (0, 0.168, 0.026), (0, 0.150, 0.002), (0, 0.166, -0.022), (0, 0.192, -0.056)], "fish_teal", 0.006, 8, 3, None, 0.7, 0.05))
    parts.append(cr.fin([(0, -0.022, 0.034), (0, 0.032, 0.030)], [(0, 0.006, 0.066), (0, 0.030, 0.056), (0, 0.054, 0.040)], "fish_teal", 0.006, 6, 2, None, 0.5, 0.06, fan=0.25))
    parts.append(cr.fin([(0, 0.052, -0.022), (0, 0.086, -0.012)], [(0, 0.070, -0.046), (0, 0.104, -0.026)], "fish_silver", 0.005, 5, 2, fan=0.3))
    parts += both(cr.fin([(0.022, -0.074, -0.006), (0.022, -0.068, -0.018)], [(0.050, -0.030, -0.004), (0.046, -0.022, -0.022)], "fish_teal", 0.005, 6, 2, cup=0.002, fan=0.35))
    parts += both(cr.fin([(0.010, -0.018, -0.030), (0.009, 0.002, -0.030)], [(0.018, 0.006, -0.052), (0.012, 0.024, -0.046)], "fish_silver", 0.004, 5, 2, fan=0.3))
    parts += side_eyes(f, (0.021, -0.118, 0.006), (0.94, -0.32, 0.05), (0.0112, 0.0114), "feather_main", liner=0.20, under=1.0, iris=None, top=None)
    parts += smile(f, [f.hit((x, -0.4, z), (0, 1, 0)) for x, z in ((0, -0.0065), (0.0050, -0.0060), (0.0095, -0.0035))], 0.0011)
    # gill line and a row of bright scales
    for s in (1, -1):
        parts += cr.line_on(f, [(0.03 * s, -0.090, 0.012), (0.034 * s, -0.082, 0.002), (0.03 * s, -0.088, -0.012)], 0.0010, "fish_teal", n=3, sides=4, h=3e-4)
    parts += cr.spots(body, f, [((0.03 * s, y, -0.002), r, 1.3, 0) for y, r in ((-0.060, 0.0052), (-0.036, 0.0048), (-0.012, 0.0044), (0.012, 0.0040), (0.034, 0.0034)) for s in (1, -1)], "cloth_mustard", sides=6, h=3e-4)
    shots = [dict(at=(0, -0.07, 0), r=0.085, yaw=y, pitch=p) for y, p in ((0, 4), (-42, 10), (90, 0), (150, 24))]
    cr.finish_still("fish_b", parts, tail_sway(-0.11, 0.196), shots=shots)


def fish_c():
    f = Field()
    f.chain([(0, -0.232, -0.004), (0, -0.165, 0.000), (0, -0.030, 0.004), (0, 0.100, 0.004), (0, 0.190, 0.006)], [0.036, 0.057, 0.066, 0.043, 0.0175], n=3, flat=((1, 0, 0), 0.82))
    f.ball((0, -0.262, -0.014), (0.021, 0.018, 0.013), 0.02)

    def blobs(rows, k=0.03):
        g = Field()
        for c, r in rows:
            g.ball(c, r, k)
        return g
    red = blobs([((0.004, -0.205, 0.062), 0.042), ((-0.020, -0.070, 0.062), (0.058, 0.050, 0.055)), ((0.030, -0.030, 0.060), (0.040, 0.034, 0.050)), ((0.030, 0.095, 0.036), (0.040, 0.048, 0.040)), ((-0.012, 0.165, 0.020), (0.03, 0.026, 0.03))], 0.012)
    ink = blobs([((0.040, -0.128, 0.046), 0.022), ((-0.040, 0.030, 0.046), (0.026, 0.030, 0.026)), ((-0.030, 0.052, 0.040), 0.020), ((0.020, 0.030, 0.066), 0.015), ((0.035, 0.150, 0.010), 0.015)], 0.008)
    body = cr.skin("fish_c", f, ((-0.075, -0.30, -0.08), (0.075, 0.22, 0.085)), 0.0052, 1250, "fish_cream", [Paint("cloth_coral", red), Paint("eye_dark", ink)], lmin=0.010, lmax=0.036, half=False, round_=1.2,
                   zones=[(cr.near([(0.038, -0.215, 0.010)], 0.020), 0.0085, 0.012)])
    cr.soft_uv(body, None)
    parts = [body]
    parts.append(cr.fin([(0, 0.178, 0.022), (0, 0.186, 0.006), (0, 0.178, -0.010)], [(0.014, 0.320, 0.092), (0.006, 0.318, 0.044), (0, 0.262, 0.004), (-0.006, 0.312, -0.040), (-0.014, 0.306, -0.082)], "fish_cream", 0.011, 10, 4, "cloth_coral", 0.55, 0.06))
    parts.append(cr.fin([(0, -0.080, 0.062), (0, 0.010, 0.064), (0, 0.085, 0.046)], [(0, -0.040, 0.112), (0, 0.040, 0.106), (0, 0.128, 0.078)], "fish_cream", 0.010, 8, 3, "eye_dark", 0.72, 0.08, fan=0.2))
    parts.append(cr.fin([(0, 0.105, -0.034), (0, 0.140, -0.020)], [(0, 0.150, -0.082), (0, 0.186, -0.050)], "fish_cream", 0.008, 6, 2, None, 0.4, 0.08, fan=0.3))
    parts += both(cr.fin([(0.044, -0.158, -0.026), (0.042, -0.132, -0.040)], [(0.128, -0.118, -0.036), (0.142, -0.078, -0.050), (0.100, -0.056, -0.064)], "fish_cream", 0.009, 6, 3, "cloth_coral", 0.62, 0.08, cup=0.006, fan=0.25))
    parts += both(cr.fin([(0.024, 0.000, -0.056), (0.020, 0.028, -0.052)], [(0.064, 0.036, -0.092), (0.036, 0.074, -0.086)], "fish_cream", 0.007, 6, 2, None, 0.4, 0.08, fan=0.3))
    parts += side_eyes(f, (0.040, -0.214, 0.008), (0.92, -0.38, 0.06), (0.0135, 0.0138), "feather_main", liner=0.14, under=1.0, iris="iris_gold", pupil=0.78, top=None)
    parts += smile(f, [f.hit((x, -0.5, z), (0, 1, 0)) for x, z in ((0, -0.0195), (0.009, -0.0185), (0.018, -0.0145))], 0.0017)
    for s in (1, -1):
        a = f.hit((0.018 * s, -0.5, -0.019), (0, 1, 0))
        parts.append(sw.tube([tuple(a + V(0, 0.004, 0.002)), tuple(a + V(0.012 * s, -0.004, -0.010)), tuple(a + V(0.018 * s, 0.010, -0.024)), tuple(a + V(0.018 * s, 0.022, -0.030))], [0.0034, 0.0030, 0.0022, 0.0008], 5, "fish_orange"))
    shots = [dict(at=(0, -0.16, 0), r=0.13, yaw=y, pitch=p) for y, p in ((0, 4), (-42, 10), (90, 0), (150, 34))]
    cr.finish_still("fish_c", parts, tail_sway(-0.17, 0.32), shots=shots)


# ------------------------------------------------------------------ small flyers
def butterfly():
    lift = math.tan(math.radians(17))

    def on(s, dz=0.0):
        return lambda x, y, z: (s * x, y, z + dz + abs(x) * lift + 0.010 * math.sin(min(abs(x) / 0.06, 1) * math.pi) * 0.25)
    fore = [(0.002, -0.010), (0.016, -0.026), (0.036, -0.041), (0.054, -0.046), (0.0605, -0.038), (0.058, -0.022), (0.050, -0.008), (0.036, 0.003), (0.016, 0.004), (0.002, 0.000)]
    hind = [(0.002, -0.002), (0.018, -0.002), (0.036, 0.002), (0.045, 0.012), (0.044, 0.025), (0.036, 0.034), (0.030, 0.046), (0.024, 0.035), (0.013, 0.028), (0.004, 0.014)]

    def inset(poly, d):
        c = np.mean(poly, axis=0)
        P = [np.asarray(q, float) for q in poly]
        n = len(P)
        out = []
        for i in range(n):
            e1, e2 = cr.unit(np.append(P[i] - P[i - 1], 0)), cr.unit(np.append(P[(i + 1) % n] - P[i], 0))
            m = np.array([-(e1[1] + e2[1]), e1[0] + e2[0]])
            m /= max(np.linalg.norm(m), 1e-9)
            m = m if m @ (c - P[i]) > 0 else -m
            out.append(P[i] + m * d)
        return out
    parts = []
    for s in (1, -1):
        for poly, nn, w, dz in ((hind, 18, 0.0046, 0.0), (fore, 18, 0.0050, 0.0010)):
            rim = cr.round_poly(poly, nn, 2)
            parts.append(cr.flat(rim, 0.0012, "fur_dark", on(s, dz)))
            parts.append(cr.flat(cr.round_poly(inset(poly, w), nn - 4, 2), 0.0021, "paper", on(s, dz), 0.55))
        ring = lambda x, y, r, k=1.25: [(x + r * k * math.cos(2 * math.pi * i / 8), y + r * math.sin(2 * math.pi * i / 8)) for i in range(8)]
        for x, y, r, m, dz in ((0.0440, -0.0300, 0.0056, "cloth_coral", 0.0010), (0.0440, -0.0300, 0.0025, "feather_main", 0.0010), (0.0270, -0.0140, 0.0030, "fur_dark", 0.0010), (0.0300, 0.0170, 0.0058, "cloth_coral", 0.0), (0.0300, 0.0170, 0.0026, "feather_main", 0.0)):
            parts.append(cr.flat(ring(x, y, r), 0.0030 if r > 0.004 else 0.0036, m, on(s, dz)))
        for x, y in ((0.0545, -0.0200), (0.0480, -0.0075), (0.0410, 0.0275), (0.0335, 0.0360)):
            parts.append(cr.flat(ring(x, y, 0.0016), 0.0030, "feather_main", on(s, 0.0010 if y < 0 else 0)))
        ant = [(0.0012 * s, -0.0225, 0.0030), (0.0060 * s, -0.0330, 0.0090), (0.0125 * s, -0.0400, 0.0115)]
        parts.append(sw.tube(ant, [0.0005, 0.00045, 0.0004], 4, "fur_dark"))
        parts.append(sw.lathe([(0, -0.0013), (0.0012, 0), (0, 0.0013)], 6, "fur_dark", at=ant[-1]))
    P2, R2, _ = cr.resample([(0, -0.0245, 0.0022), (0, -0.0190, 0.0024), (0, -0.0140, 0.0020), (0, -0.0060, 0.0022), (0, 0.0030, 0.0014), (0, 0.0170, 0.0004), (0, 0.0270, -0.0008)], [0.0012, 0.0036, 0.0026, 0.0042, 0.0034, 0.0028, 0.0008], 2)
    parts.append(sw.tube([tuple(p) for p in P2], R2, 7, "fur_dark"))
    for s in (1, -1):
        parts.append(sw.lathe([(0, 0.0010), (0.0014, 0.0005), (0, -0.0008)], 7, "eye_white", at=(0.0026 * s, -0.0207, 0.0040), rot=(0.9, 0.7 * s, 0)))
    shots = [dict(at=(0, 0, 0.004), r=0.058, yaw=y, pitch=p) for y, p in ((0, 84), (-35, 28), (0, 6), (180, -60))]
    cr.finish_still("butterfly", parts, lambda P: np.abs(P[:, 0]) / 0.0605, shots=shots, reach=0.02)


def dragonfly():
    parts = []
    P2, R2 = [], []
    for i in range(9):                                    # beaded abdomen
        y = -0.010 + 0.0075 * i
        r = 0.0036 - 0.00012 * i + (0.0008 if i == 8 else 0)
        P2 += [(0, y, 0.0005 - 0.00006 * i * i), (0, y + 0.0058, 0.0005 - 0.00006 * (i + 0.8) ** 2)]
        R2 += [r * 0.74, r]
    P2.append((0, 0.0560, -0.0040))
    R2.append(0.0006)
    ab = sw.tube(P2, R2, 7, "fish_teal")
    parts.append(ab)
    f = Field()
    f.ball((0, -0.0185, 0.0010), (0.0070, 0.0110, 0.0076))
    f.ball((0, -0.0335, 0.0006), (0.0060, 0.0048, 0.0050), 0.004)
    f.ball((0.0046, -0.0345, 0.0022), 0.0046, 0.001, mirror=True)
    body = cr.skin("dragonfly", f, ((-0.012, -0.042, -0.009), (0.012, -0.004, 0.012)), 0.00075, 320, "fish_teal", [Paint("feather_cream", lambda P: P[:, 2] + 0.0026)], lmin=0.0016, lmax=0.0060, round_=1.3)
    cr.soft_uv(body, None)
    parts.append(body)
    for s in (1, -1):
        for o in cr.eye(f, (0.0062, -0.0370, 0.0030), (0.72, -0.66, 0.20), (0.0036, 0.0038), side=s, liner=None, glint2=None, sides=10, h=5e-5, show=0.25, top=None):
            parts.append(o)
        for (rx, ry), (tx, ty), w, z in (((0.003, -0.0235), (0.0560, -0.0330), 0.0058, 0.0074), ((0.003, -0.0140), (0.0520, -0.0010), 0.0070, 0.0066)):
            a, b = np.array([rx, ry]), np.array([tx, ty])
            d = (b - a) / np.linalg.norm(b - a)
            q = np.array([-d[1], d[0]])
            L = np.linalg.norm(b - a)
            prof = [(0, 0.22), (0.12, 0.50), (0.35, 0.86), (0.62, 1.0), (0.84, 0.88), (0.96, 0.52)]
            poly = [a + d * L * t - q * w * k * 0.62 for t, k in prof] + [b] + [a + d * L * t + q * w * k * 1.05 for t, k in prof[::-1]]
            place = lambda x, y, h, s=s, z=z: (s * x, y, z + h + abs(x) * 0.10)
            parts.append(cr.flat([tuple(p) for p in poly], 0.0008, "feather_main", place))
            spot = [a + d * L * t - q * w * k for t, k in ((0.80, 0.56), (0.92, 0.42), (0.92, 0.18), (0.80, 0.24))]
            parts.append(cr.flat([tuple(p) for p in spot], 0.0014, "fish_teal", place))
    shots = [dict(at=(0, 0.002, 0.002), r=0.056, yaw=y, pitch=p) for y, p in ((0, 80), (-35, 26), (0, 6), (90, 4))]
    cr.finish_still("dragonfly", parts, lambda P: np.where(P[:, 2] > 0.0062, np.clip((np.abs(P[:, 0]) - 0.004) / 0.052, 0, 1), 0), shots=shots, reach=0.02)


def bird_far():
    P = [(0, -0.21, 0.010), (0.035, -0.09, 0.0), (0, -0.09, 0.040), (0, -0.09, -0.035), (0.030, 0.07, 0.004), (0, 0.07, 0.030), (0, 0.07, -0.018), (0.055, 0.23, 0.006), (0, 0.19, 0.016), (0, 0.19, 0.002)]
    F = [(0, 1, 2), (0, 3, 1), (1, 4, 5, 2), (1, 3, 6, 4), (4, 7, 8, 5), (4, 6, 9, 7), (7, 9, 8)]
    w = [(0.020, -0.075, 0.014), (0.020, 0.060, 0.010), (0.225, -0.125, 0.085), (0.235, 0.020, 0.075), (0.500, 0.045, 0.040), (0.020, -0.010, 0.030), (0.230, -0.055, 0.098)]
    G = [(0, 2, 6, 5), (5, 6, 3, 1), (2, 4, 6), (6, 4, 3), (0, 1, 3, 2), (2, 3, 4)]
    parts = []
    for s in (1, -1):
        b = sw.from_mesh("b", [(x * s, y, z) for x, y, z in P], F, "feather_main")
        sw._fix_normals(b)
        o = sw.from_mesh("w", [(x * s, y, z) for x, y, z in w], G, "feather_main")
        o.data.materials.append(sw.mat("feather_dark"))
        o.data.polygons.foreach_set("material_index", [0, 0, 1, 1, 0, 1])
        sw._fix_normals(o)
        parts += [b, o]
    for o in parts:
        sw._face_attr(o.data, "rnd", 0.5)
        sw.metric_uv(o)
    shots = [dict(at=(0, 0, 0.03), r=0.50, yaw=y, pitch=p) for y, p in ((0, 80), (-35, 26), (0, 4), (30, -40))]
    cr.finish_still("bird_far", parts, lambda P: np.abs(P[:, 0]) / 0.5, shots=shots)


def manta():
    X = [0.0, 0.09, 0.18, 0.27, 0.40, 0.58, 0.78, 1.00, 1.20, 1.37, 1.47, 1.505]
    yl = lambda x: np.interp(x, [0, 0.12, 0.22, 0.30, 0.45, 0.70, 1.0, 1.25, 1.42, 1.505], [-0.60, -0.61, -0.585, -0.53, -0.455, -0.33, -0.150, 0.045, 0.225, 0.40])
    yt = lambda x: np.interp(x, [0, 0.07, 0.20, 0.45, 0.80, 1.10, 1.32, 1.46, 1.505], [0.64, 0.60, 0.46, 0.365, 0.315, 0.315, 0.355, 0.425, 0.43])
    top = lambda x: 0.150 * np.exp(-(x / 0.44) ** 2) + 0.026 * (1 - x / 1.505) + 0.004
    low = lambda x: 0.095 * np.exp(-(x / 0.40) ** 2) + 0.018 * (1 - x / 1.505) + 0.003
    mid = lambda x: 0.13 * (x / 1.5) ** 2 - 0.02 * np.sin(x / 1.5 * math.pi)
    prof = [(0.0, 0.0), (0.035, 0.46), (0.13, 0.82), (0.30, 1.0), (0.52, 0.86), (0.76, 0.46), (1.0, 0.0)]
    n = len(prof)
    verts, ft, fb = [], [], []
    for x in X:
        a, b = yl(x), yt(x)
        for t, h in prof:
            verts.append((x, a + (b - a) * t, mid(x) + top(x) * h))
        for t, h in prof[1:-1]:
            verts.append((x, a + (b - a) * t, mid(x) - low(x) * h))
    k = n + n - 2
    T = lambda i, j: i * k + j
    B = lambda i, j: i * k + (j if j in (0, n - 1) else n + j - 1)
    for i in range(len(X) - 1):
        for j in range(n - 1):
            ft.append((T(i, j), T(i + 1, j), T(i + 1, j + 1), T(i, j + 1)))
            fb.append((B(i, j), B(i, j + 1), B(i + 1, j + 1), B(i + 1, j)))
    m = len(verts)
    M = verts + [(-x, y, z) for x, y, z in verts]
    F = ft + fb + [tuple(m + q for q in f[::-1]) for f in ft + fb]
    body = sw.from_mesh("manta", M, F, "manta_back")
    body.data.materials.append(sw.mat("feather_main"))
    body.data.polygons.foreach_set("material_index", ([0] * len(ft) + [1] * len(fb)) * 2)
    bm = sw.bmesh.new()
    bm.from_mesh(body.data)
    sw.bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
    sw.bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=1e-4)
    sw.bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    sw.bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.normal_update()
    if sum(q.normal.z * q.calc_area() for q in bm.faces if q.material_index == 0) < 0:
        sw.bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bm.to_mesh(body.data)
    bm.free()
    body.data.shade_smooth()
    cr.set_vec(body, np.array([v.normal[:] for v in body.data.vertices]))
    sw._face_attr(body.data, "rnd", 0.5)
    sw.metric_uv(body)
    parts = [body]
    tree = sw.BVHTree.FromPolygons([v.co for v in body.data.vertices], [tuple(p.vertices) for p in body.data.polygons])

    def lay(poly, material, up=1, lift=0.007):
        """Flat marking laid on the back (up = 1) or belly (up = -1)."""
        c = np.mean(poly, axis=0)
        n = len(poly)
        V3, N3 = [], []
        for ring in (1.0, 0.72, 0.38):
            for q in poly:
                r = c + (np.asarray(q) - c) * ring
                h, nn, _, _ = tree.ray_cast(sw.Vector((r[0], r[1], up)), sw.Vector((0, 0, -up)))
                V3.append(h + nn * (0.0 if ring == 1.0 else lift))
                N3.append(nn[:])
        h, nn, _, _ = tree.ray_cast(sw.Vector((c[0], c[1], up)), sw.Vector((0, 0, -up)))
        V3.append(h + nn * lift)
        N3.append(nn[:])
        o = sw.from_mesh("mark", V3, [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n, (k + 1) * n + i) for k in (0, 1) for i in range(n)] + [(2 * n + i, 2 * n + (i + 1) % n, 3 * n) for i in range(n)], material)
        if o.data.polygons[0].normal.z * up < 0:
            o.data.flip_normals()
        cr.set_vec(o, np.array(N3))
        sw.metric_uv(o)
        return o
    comma = [(0.13, -0.40), (0.27, -0.42), (0.42, -0.355), (0.56, -0.26), (0.50, -0.235), (0.36, -0.275), (0.25, -0.265), (0.17, -0.29)]
    for s in (1, -1):
        parts.append(lay([(x * s, y) for x, y in cr.round_poly(comma, 12, 2)], "feather_main"))
        for i in range(4):
            y = -0.27 + 0.085 * i
            parts.append(lay([(x * s, yy) for x, yy in cr.round_poly([(0.115 - 0.006 * i, y), (0.215 - 0.012 * i, y - 0.024), (0.222 - 0.012 * i, y - 0.004), (0.118 - 0.006 * i, y + 0.022)], 6, 1)], "feather_grey", -1, 0.003))
        for x, y, r in ((0.62, 0.02, 0.040), (0.74, -0.06, 0.028), (0.50, 0.12, 0.030), (0.86, 0.06, 0.022), (0.36, 0.20, 0.026)):
            parts.append(lay([(s * (x + r * 1.2 * math.cos(a)), y + r * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 7, endpoint=False)], "feather_grey"))
        lobe = [((0.215 * s, -0.520, 0.004), 0.030, 0.062, 0.050), ((0.232 * s, -0.620, -0.004), 0.026, 0.058, 0.046), ((0.225 * s, -0.715, -0.018), 0.022, 0.050, 0.040), ((0.196 * s, -0.795, -0.034), 0.017, 0.034, 0.028), ((0.170 * s, -0.830, -0.042), 0, 0, 0)]
        parts.append(cr.loft(lobe, "manta_back", 8, 0.9))
    P2, R2, _ = cr.resample([(0, 0.560, 0.012), (0, 0.720, 0.012), (0, 1.000, 0.020), (0, 1.320, 0.035)], [0.040, 0.021, 0.012, 0.004], 2)
    parts.append(sw.tube([tuple(p) for p in P2], R2, 6, "manta_back"))
    f = Field()
    f.ball((0.215, -0.555, 0.004), (0.055, 0.075, 0.062), mirror=True)
    e = cr.skin("brow", f, ((-0.30, -0.66, -0.09), (0.30, -0.45, 0.09)), 0.0080, 220, "manta_back", [], lmin=0.018, lmax=0.050, round_=1.4)
    cr.soft_uv(e, None)
    parts.append(e)
    parts += side_eyes(f, (0.262, -0.572, 0.010), (0.90, -0.42, 0.04), (0.0330, 0.0340), "manta_back", liner=0.12, under=1.0, iris="iris_amber", pupil=0.82, top=0.14, top_mat="manta_back")
    grin = [(-0.150, -0.5985, -0.030), (-0.075, -0.6120, -0.048), (0, -0.6120, -0.054), (0.075, -0.6120, -0.048), (0.150, -0.5985, -0.030)]
    g2 = []
    for x, y, z in cr.resample(grin, 1.0, 3)[0]:
        h, nn, _, _ = tree.ray_cast(sw.Vector((x, -1.5, z)), sw.Vector((0, 1, 0)))
        g2.append(tuple(h + nn * 0.002) if h else (x, y, z))
    parts.append(sw.tube(g2, [0.0045] + [0.0075] * (len(g2) - 2) + [0.0045], 5, "nose_dark"))
    shots = [dict(at=(0, -0.45, 0.0), r=0.55, yaw=y, pitch=p) for y, p in ((0, 8), (-42, 18), (90, 4), (20, -40))]
    views = None
    cr.finish_still("manta", parts, lambda P: np.clip((np.abs(P[:, 0]) - 0.32) / 1.18, 0, 1) ** 1.35, shots=shots)


REGISTRY = {"fox": fox, "deer": deer, "stag": stag, "rabbit": rabbit, "sheep": sheep, "cat": cat, "dog": dog,
            "duck": duck, "gull": gull, "songbird": songbird, "owl": owl,
            "frog": frog, "crab": crab, "turtle": turtle, "dolphin": dolphin,
            "fish_a": fish_a, "fish_b": fish_b, "fish_c": fish_c, "butterfly": butterfly, "dragonfly": dragonfly, "bird_far": bird_far, "manta": manta}

if __name__ == "__main__":
    sw.build(REGISTRY)
