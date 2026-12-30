"""Bodies, clothes and gear for people.py. Every garment is a skinned loft with loops placed at the joints.

There is no body under the clothes: only the neck, face, forearms, hands and shins that can be seen are built, so nothing
can poke through in a pose.
"""
import math
import random

import numpy as np

import swlib as sw
from people_kit import (FRONT, LEFT, UP, Piece, ball, circle, curve, face_area, gauss, hring, lerp, limb_rings, loft, merge, rounded_box, smooth, spline, spow,
                        strip, tangents, torus, trim, unit, vec)
from people_head import lock

rad = math.radians
FLIP = np.array([-1.0, 1, 1])


class Rig:
    """Joint positions and body girth. All lengths in metres."""

    def __init__(self, hip_z=0.565, hip_x=0.078, knee_z=0.325, ankle_z=0.098, waist=0.70, chest=0.84, neck=1.078, head=1.135, shoulder=(0.150, 0.004, 0.985), drop=40,
                 upper=0.190, fore=0.172, toe_out=7, torso=None, foot=1.0, hand=1.0, hair=None, hem=None, pack=(0, 0.115, 0.92)):
        self.hip_z, self.hip_x, self.waist, self.chest, self.neck, self.head = hip_z, hip_x, waist, chest, neck, head
        self.upper, self.fore, self.toe_out, self.foot, self.hand = upper, fore, toe_out, foot, hand
        a = vec(math.cos(rad(drop)), 0, -math.sin(rad(drop)))
        self.arm_dir, self.arm_up = a, vec(math.sin(rad(drop)), 0, math.cos(rad(drop)))
        self.S = np.asarray(shoulder, dtype=float)
        self.E = self.S + a * upper + vec(0, 0.007, 0)  # middle of the elbow
        self.fore_dir = unit(a + vec(0, -0.17, 0.02))
        self.W = self.E + self.fore_dir * fore
        self.hand_dir = unit(self.fore_dir + vec(-0.05, 0, -0.10))
        self.hip = vec(hip_x, 0.0, hip_z)
        self.knee = vec(hip_x + 0.008, -0.010, knee_z)
        self.ankle = vec(hip_x + 0.014, 0.014, ankle_z)
        # half width, front depth, back depth, centre y of the clothed trunk by height
        self.profile = torso or [(0.50, (0.150, 0.112, 0.118, 0.0)), (0.60, (0.150, 0.112, 0.118, 0.0)), (0.70, (0.134, 0.100, 0.098, 0.0)), (0.78, (0.137, 0.103, 0.098, 0.0)),
                                 (0.88, (0.148, 0.112, 0.104, 0.0)), (0.96, (0.150, 0.108, 0.104, 0.002)), (1.02, (0.132, 0.092, 0.092, 0.004)), (1.055, (0.094, 0.074, 0.076, 0.004)),
                                 (1.08, (0.066, 0.062, 0.062, 0.002)), (1.12, (0.060, 0.058, 0.058, 0.0))]
        self.hair, self.hem, self.pack = hair, hem, pack

    def girth(self, z, grow=0.0):
        rx, f, b, cy = curve(self.profile, np.array(float(z)))
        return rx + grow, f + grow, b + grow, cy

    def leg_c(self, z):
        """Middle of the left leg at height z."""
        return curve([(self.ankle[2], tuple(self.ankle[:2])), (self.knee[2], tuple(self.knee[:2])), (self.hip_z - 0.06, (self.hip_x + 0.001, 0.002))], np.array(float(z)))

    def ring(self, z, grow=0.0, n=16, p=2.2, dz=0.0, angles=None, wide=1.0):
        rx, f, b, cy = self.girth(z, grow)
        return hring(z, rx * wide, f, b, cy=cy, n=n, p=p, dz=dz, angles=angles)

    def joints(self):
        """Elbow and knee pivots sit towards the outside of the bend, so the joint keeps its volume when it folds."""
        S, E, W = self.S, self.E + vec(0, 0.015, 0), self.W
        toe = self.foot_point(-0.082, 0.034)
        b = [("root", None, (0, 0, 0)), ("hips", "root", (0, 0, self.hip_z + 0.04)), ("spine", "hips", (0, 0.004, self.waist)), ("chest", "spine", (0, 0.006, self.chest)),
             ("neck", "chest", (0, 0.006, self.neck)), ("head", "neck", (0, 0.0, self.head))]
        for s, k in (("_l", 1), ("_r", -1)):
            m = vec(k, 1, 1)
            b += [("shoulder" + s, "chest", m * vec(0.045, S[1], S[2] + 0.022)), ("arm" + s, "shoulder" + s, m * S), ("forearm" + s, "arm" + s, m * E), ("hand" + s, "forearm" + s, m * W)]
            b.append(("fingers" + s, "hand" + s, m * (W + self.hand_dir * 0.056 * self.hand)))  # one joint closes the hand around things
        for s, k in (("_l", 1), ("_r", -1)):
            m = vec(k, 1, 1)
            b += [("thigh" + s, "hips", m * self.hip), ("shin" + s, "thigh" + s, m * (self.knee + vec(0, -0.018, 0))), ("foot" + s, "shin" + s, m * self.ankle), ("toe" + s, "foot" + s, m * toe)]
        b.append(("pack", "chest", self.pack))
        for i, p in enumerate(self.hair or []):
            b.append((f"hair_{i + 1}", "head" if i == 0 else f"hair_{i}", p))
        if self.hem:
            b += [("hem_f", "hips", (0, -self.hem[0], self.hem[1])), ("hem_b", "hips", (0, self.hem[0], self.hem[1]))]
        return b

    # ---- weights
    def trunk(self, z, low=None):
        """Spine weights by height."""
        a, b, c = smooth(self.waist - 0.055, self.waist + 0.045, z), smooth(self.chest - 0.065, self.chest + 0.055, z), smooth(self.neck - 0.012, self.neck + 0.030, z)
        d = smooth(self.head - 0.022, self.head + 0.012, z)
        return {"hips": 1 - a, "spine": a - np.minimum(a, b), "chest": np.minimum(a, b) * (1 - c), "neck": np.minimum(a, b) * c * (1 - d), "head": np.minimum(a, b) * c * d}

    def arm(self, s, side="_l", be=0.040, bw=0.022):
        """Weights along the arm: s = distance from the shoulder joint."""
        e, w = smooth(self.upper - be, self.upper + be, s), smooth(self.upper + self.fore - bw, self.upper + self.fore + bw, s)
        return {"arm" + side: 1 - e, "forearm" + side: e * (1 - w), "hand" + side: e * w}

    def upper_body(self, P, al, ar, s):
        """Trunk, collar bone and arm weights. al/ar: 0..1 how much a vertex belongs to the left/right sleeve."""
        w = {k: v.copy() for k, v in self.trunk(P[:, 2]).items()}
        x, z = P[:, 0], P[:, 2]
        for side, k, a in (("_l", 1, al), ("_r", -1, ar)):
            clav = smooth(0.045, 0.135, x * k) * smooth(self.S[2] - 0.075, self.S[2] + 0.02, z) * 0.65 * (1 - a)
            for b in list(w):
                w[b] = w[b] * (1 - a - clav * (1 - a))
            w["shoulder" + side] = clav * (1 - a)
            for b, v in self.arm(s, side).items():
                w[b] = v * a
        return w

    def leg_split(self, x, soft=0.028):
        return smooth(-soft, soft, x)

    def leg(self, z, side="_l", bk=0.045):
        """Weights down the leg by rest height."""
        k = smooth(self.knee[2] + bk, self.knee[2] - bk, z)
        a = smooth(self.ankle[2] + 0.030, self.ankle[2] - 0.012, z)
        return {"thigh" + side: 1 - k, "shin" + side: k * (1 - a), "foot" + side: k * a}

    def thigh_share(self, P):
        """How much the trousers follow the thighs. The seat follows later than the front, otherwise it folds flat when somebody sits down."""
        y, z = P[:, 1], P[:, 2]
        return lerp(smooth(self.hip_z + 0.050, self.hip_z - 0.060, z), smooth(self.hip_z + 0.025, self.hip_z - 0.125, z), smooth(-0.010, 0.060, y))

    def lower_body(self, P, hem=0.0, front=0.55, back=0.30, deep=0.92, shin=0.0, soft=0.035, hug=0.0, hug_b=0.0):
        """Weights for skirts and coat tails. Near the hip they follow the legs only a little (front, back), because a raised
        thigh turns on the spot there; further down they must follow almost fully (deep). shin: how much long cloth follows
        the shins below the knee. hem: share of the hem bones, or (front, back). soft: half width of the blend between the two legs.
        hug, hug_b: how much front and back move exactly like the trousers below them, so a raised thigh lifts the cloth instead of piercing it."""
        x, y, z = P.T
        h = smooth(self.hip_z + 0.075, self.hip_z - 0.015, z)
        side = lerp(front, back, smooth(-0.045, 0.045, y))
        h = h * lerp(side, deep, smooth(self.hip_z - 0.045, self.hip_z - 0.20, z))
        h = lerp(h, self.thigh_share(P), hug * smooth(0.02, -0.05, y) + hug_b * smooth(-0.05, 0.02, y))
        l = self.leg_split(x, soft)
        w = {k: v * (1 - h) for k, v in self.trunk(z).items()}
        w["thigh_l"], w["thigh_r"] = h * l, h * (1 - l)
        if shin:
            k = shin * smooth(self.knee[2] + 0.07, self.knee[2] - 0.07, z)
            for side in ("_l", "_r"):
                w["shin" + side] = w["thigh" + side] * k
                w["thigh" + side] = w["thigh" + side] * (1 - k)
        if hem and self.hem:
            f = smooth(0.02, -0.05, y)
            hf, hb = (hem, hem) if np.isscalar(hem) else hem
            t = lerp(hb, hf, f) * smooth(self.hem[1] + 0.02, self.hem[1] - 0.10, z)
            for k in w:
                w[k] = w[k] * (1 - t)
            w["hem_f"], w["hem_b"] = t * f, t * (1 - f)
        return w

    # ---- feet live in their own space: y forward is negative, turned out a little
    def foot_point(self, y, z, x=0.0):
        a = rad(self.toe_out)
        p = vec(x * self.foot, (y - self.ankle[1]) * self.foot, 0)
        return vec(self.ankle[0] + p[0] * math.cos(a) - p[1] * math.sin(a), self.ankle[1] + p[0] * math.sin(a) + p[1] * math.cos(a), z)

    def place_foot(self, piece):
        a = rad(self.toe_out)
        v = piece.v.copy()
        x, y = v[:, 0] * self.foot, (v[:, 1] - self.ankle[1]) * self.foot
        piece.v = np.stack([self.ankle[0] + x * math.cos(a) - y * math.sin(a), self.ankle[1] + x * math.sin(a) + y * math.cos(a), v[:, 2]], axis=1)
        return piece


# ------------------------------------------------------------------ tops
TOP_ANGLES = np.radians([0, 25, 47, 64, 90, 116, 133, 155, 180, 205, 227, 244, 270, 296, 313, 335])


def cloth_tone(depth, amount=0.22):
    """Painted shade for folds: depth is -1 in a valley and 1 on a ridge."""
    return 1 - amount * np.clip(0.35 - 0.65 * np.asarray(depth), 0, 1)


def top(rig, rows, mat, hole=None, sleeve=None, grow=0.0, lip=0.010, p=2.25, relax=5, opening=None, hem=None, flare=None, folds=0.0):
    """Jacket, shirt or tunic with real armholes and sleeves grown out of them.

    rows: heights from hem to neck. hole: index of the first of the five rows around the armhole.
    sleeve: [(distance along the arm, radius or (up, front))] measured from the shoulder joint, last one is the cuff edge.
    opening: [(height, half width)] leaves the front open along that line. hem(angle) lifts or lowers the lowest rows.
    flare: [(height, extra)] added to the trunk's girth. folds: how far creases at the elbows and the waist stand out in
    metres; their shade is painted in any case. The result has .edge (border vertices for trim) and .hem."""
    n = 16
    rings = []
    for i, z in enumerate(rows):
        g = grow + (float(curve(flare, np.array(z))) if flare else 0.0)
        ang = TOP_ANGLES.copy()
        if opening:
            x = float(curve(opening, np.array(z)))
            t1 = math.asin(min(0.98, (x / rig.girth(z, g)[0]) ** (p / 2)))
            ang[1], ang[2] = t1, lerp(t1, ang[3], 0.52)
            ang[15], ang[14] = 2 * math.pi - ang[1], 2 * math.pi - ang[2]
        fade = max(0.0, 1 - i / 2.0)
        rings.append(rig.ring(z, g, n, p, angles=ang, dz=(lambda t, f=fade: hem(t) * f) if hem else 0.0))
    r0 = rings[0]
    c0 = r0.mean(0) * vec(1, 1, 0)
    k = 1 - lip / 0.13
    tuck = lambda up: np.stack([r0[:, 0] * k, (r0[:, 1] - c0[1]) * k + c0[1], r0[:, 2] + up], axis=1)  # hem turned in, so the cloth has thickness
    inner = [tuck(0.012)]
    all_rings = inner + rings
    off = len(inner)
    V = [q for r in all_rings for q in r]
    F, row, sec = [], [], []
    a0 = None if hole is None else hole + off
    for i in range(len(all_rings) - 1):
        for k in range(n):
            if a0 is not None and a0 <= i < a0 + 4 and k in (3, 4, 11, 12) or opening and k in (0, 15):
                continue
            k2 = (k + 1) % n
            F.append((i * n + k, i * n + k2, (i + 1) * n + k2, (i + 1) * n + k))
            row.append(i)
            sec.append(-1)
    side_faces = len(F)
    arm_l, arm_r, dist = [0.0] * len(V), [0.0] * len(V), [0.0] * len(V)
    # drag lines that run from the armpits down to the belt
    body = np.array(V)
    turn = np.arctan2(body[:, 0], -body[:, 1])
    slack = np.sin(5 * np.abs(turn) + 34 * (body[:, 2] - rig.waist)) * smooth(rig.S[2] - 0.02, rig.S[2] - 0.12, body[:, 2]) * smooth(0.35, 0.9, np.abs(turn))
    if folds:
        out_ = unit(body * vec(1, 1, 0))
        V = list(body + out_ * (slack * smooth(rig.waist - 0.005, rig.waist + 0.06, body[:, 2]) * folds)[:, None])
    wave = [slack]
    if a0 is not None:
        for side in (1, -1):
            m = vec(side, 1, 1)
            at = lambda i, k: (a0 + i) * n + (k if side > 0 else (n - k) % n)
            loop = [at(4, 4), at(4, 3), at(3, 3), at(2, 3), at(1, 3), at(0, 3), at(0, 4), at(0, 5), at(1, 5), at(2, 5), at(3, 5), at(4, 5)]
            mine, other = (arm_l, arm_r) if side > 0 else (arm_r, arm_l)
            for j, i in enumerate(loop):
                mine[i] = 0.30 if j in (0, 1, 11) else 0.34 if j in (5, 6, 7) else 0.42
            prev = loop
            for j, (s, r) in enumerate(sleeve):
                ru, rf = (r, r) if np.isscalar(r) else r
                bent = float(gauss(s - rig.upper, 0.052)) * (0 < j < len(sleeve) - 1)
                T = arm_axis(rig, s)
                if s < 0.05:
                    T = unit(lerp(LEFT, T, 0.45 + 0.55 * smooth(0.0, 0.05, s)))
                u = unit(np.cross(np.cross(T, UP), T))
                f = unit(np.cross(u, T))
                f = f if f @ FRONT > 0 else -f
                c, sn = circle(12)
                c, sn = spow(c, 2 / 2.1), spow(sn, 2 / 2.1)
                base = len(V)
                crease = np.sin(2 * math.pi * np.arange(12) / 12 * 2 + j * 2.5 + 0.8) * bent
                wave.append(crease)
                c, sn = c * (1 + crease * folds / ru), sn * (1 + crease * folds / rf)
                V += [q * m for q in arm_point(rig, s) + np.outer(c * ru, u) + np.outer(sn * rf, f)]
                cur = [base + i for i in range(12)]
                mine += [1.0 if j else 0.86] * 12
                other += [0.0] * 12
                dist += [max(s, 0.0)] * 12
                for i in range(12):
                    i2 = (i + 1) % 12
                    F.append((prev[i], prev[i2], cur[i2], cur[i]) if side > 0 else (prev[i2], prev[i], cur[i], cur[i2]))
                    row.append(-1)
                    sec.append(j)
                prev = cur
    V = np.array(V)
    piece = Piece(V, F, mat)
    piece.row, piece.sec = row, sec  # per face: trunk row (0 = the turned-in hem) and sleeve section (0 = around the armhole), or -1
    out = sum(face_area(V, q) @ (V[list(q)].mean(0) * vec(1, 1, 0)) for q in F[side_faces // 4:side_faces])
    if out < 0:
        piece.flip()
    al, ar, s = np.array(arm_l), np.array(arm_r), np.array(dist)
    if a0 is not None and relax:
        near = np.zeros(len(V))
        for S in (rig.S, rig.S * FLIP):
            near = np.maximum(near, 1 - smooth(0.060, 0.115, np.linalg.norm(V - S - vec(np.sign(S[0]) * 0.01, 0, 0), axis=1)))
        piece.relax(near, relax, 0.5, keep=0.6)
    piece.skin(rig.upper_body(piece.v, al, ar, s))
    piece.relax_weights(2, 0.5)
    piece.tone = cloth_tone(np.concatenate(wave))
    piece.hide = 0
    m = len(all_rings)
    front = list(range(off, m))
    if opening:
        edge = [i * n + 1 for i in front[::-1]] + [off * n + k for k in range(2, 15)] + [i * n + 15 for i in front]
        used = {o: i for i, o in enumerate(sorted({i for q in piece.f for i in q}))}
        piece.only(range(len(piece.f)))
        piece.edge = [used[i] for i in edge]
    else:
        piece.edge = [off * n + k for k in range(n)]
    return piece


def under_front(rig, rows, mat, opening, grow=-0.004, cols=6, p=2.25, margin=0.030):
    """The part of a shirt that shows in an open jacket. It ends just behind the edges, so it can never poke out at the armpit,
    and reaches further round at the waist, where the jacket stands off."""
    rings = []
    for z in rows:
        x = float(curve(opening, np.array(z))) + lerp(margin + 0.045, margin, float(smooth(0.76, 0.88, z)))
        a = math.asin(min(0.985, (x / rig.girth(z, grow)[0]) ** (p / 2)))
        rings.append(rig.ring(z, grow, p=p, angles=np.linspace(-a, a, cols + 1)))
    q = loft(rings, mat, loop=False, out=FRONT)
    zero = np.zeros(len(q.v))
    return q.skin(rig.upper_body(q.v, zero, zero, zero))


def band(rig, z0, z1, mat, grow=0.010, thick=0.010, n=20, p=2.25, lower=None, dz=0.0, angles=None, weights=None, rnd=None):
    """Belt, hem or waistband that follows the trunk: a soft-edged ring from z0 to z1."""
    zs = [(z0 - 0.001, grow - thick * 0.6), (z0 + 0.005, grow + thick), (z1 - 0.005, grow + thick), (z1 + 0.001, grow - thick * 0.6)]
    rings = [rig.ring(z, g, n, p, dz=dz, angles=angles) for z, g in zs]
    pc = loft(rings, mat, rnd=rnd)
    return pc.skin(weights or (lambda P: rig.trunk(P[:, 2])))


def collar(rig, mat, z=1.064, grow=0.012, top=1.106, r=0.066, thick=0.009, p=2.25):
    """Clean stand collar. Its lower edge lies outside the garment, so there is no ragged seam."""
    rings = [rig.ring(z - 0.002, grow - 0.004, 16, p, angles=TOP_ANGLES), rig.ring(z, grow + 0.005, 16, p, angles=TOP_ANGLES), hring(lerp(z, top, 0.45), r + thick * 0.9, r + thick * 0.8, cy=0.003, n=16, p=2.05, angles=TOP_ANGLES),
             hring(top, r + thick * 0.55, r + thick * 0.45, cy=0.003, n=16, p=2.0, angles=TOP_ANGLES), hring(top - 0.002, r - thick * 0.5, r - thick * 0.6, cy=0.003, n=16, p=2.0, angles=TOP_ANGLES),
             hring(z + 0.012, r - 0.019, r - 0.019, cy=0.003, n=16, p=2.0, angles=TOP_ANGLES)]
    q = loft(rings, mat)
    q.crease = (180, 70)
    return q.skin(lambda P: rig.trunk(P[:, 2] - 0.03))


def cuff(rig, s, r, mat, h=0.040, thick=0.012, n=12, flare=0.004, slim=False, side="_l", inner=0.012):
    """Turned-back sleeve cuff around the arm at distance s from the shoulder. slim: a narrow rounded border. Both close the sleeve towards the arm."""
    c, d = arm_point(rig, s), arm_axis(rig, s)
    u = unit(np.cross(np.cross(d, UP), d))
    f = unit(np.cross(u, d))
    ru, rf = (r, r) if np.isscalar(r) else r
    prof = [(-h / 2 + 0.004, -0.002), (-h / 2, thick * 0.85), (h / 2 - 0.003, thick + flare), (h / 2 - 0.012, -inner)]
    if slim:
        prof = [(-h / 2, -0.002), (0, thick), (h / 2, thick * 0.3), (h / 2 - 0.006, -inner)]
    cs, sn = circle(n)
    rings = [c + d * o + np.outer(cs * (ru + g), u) + np.outer(sn * (rf + g), f) for o, g in prof]
    pc = loft(rings, mat)
    return pc.skin(rig.arm(np.full(len(pc.v), s), side))


def arm_point(rig, s):
    q = spline([rig.S - rig.arm_dir * 0.02, rig.S + rig.arm_dir * rig.upper * 0.5, rig.E, rig.E + rig.fore_dir * rig.fore * 0.5, rig.W, rig.W + rig.fore_dir * 0.10], 70)
    L = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(q, axis=0), axis=1))]) - 0.02
    return np.array([np.interp(s, L, q[:, j]) for j in range(3)])


def arm_axis(rig, s):
    return unit(arm_point(rig, s + 0.008) - arm_point(rig, s - 0.008))


def arm_tube(rig, keys, mat, n=10, cap1=None, side="_l"):
    """Bare forearm, glove shaft, wrist wrap: keys = [(distance, radius or (up, front))]."""
    rings = []
    for s, r in keys:
        ru, rf = (r, r) if np.isscalar(r) else r
        c, d = arm_point(rig, s), arm_axis(rig, s)
        u = unit(np.cross(np.cross(d, UP), d))
        f = unit(np.cross(u, d))
        cs, sn = circle(n)
        rings.append(c + np.outer(cs * ru, u) + np.outer(sn * rf, f))
    pc = loft(rings, mat, cap1=cap1)
    s = np.repeat([k[0] for k in keys], n)
    if cap1 is not None:
        s = np.append(s, keys[-1][0])
    return pc.skin(rig.arm(s, side))


# ------------------------------------------------------------------ hands
def hand(rig, skin, glove=None, size=1.0, curl=1.0, cuff_mat=None, wrap=None):
    """Left hand, relaxed: three soft fingers and a thumb. glove: slot for a fingerless glove."""
    k = size * rig.hand
    d = rig.hand_dir
    f = unit(FRONT - d * (FRONT @ d))  # towards the thumb
    b = unit(np.cross(d, f))  # back of the hand
    if b[2] < 0:
        b = -b
    W = arm_point(rig, rig.upper + rig.fore)
    P = lambda a, y, z: W + (d * a + f * y + b * z) * k
    parts = []
    # palm
    prof = [(-0.012, 0.021, 0.018, 0), (0.008, 0.025, 0.020, 0.0), (0.032, 0.036, 0.021, 0.001), (0.062, 0.0400, 0.0195, 0.001), (0.069, 0.0365, 0.0150, 0.000)]
    c, s = circle(10)
    cc, ss = spow(c, 0.85), spow(s, 0.85)
    rings = [np.array([P(a, cc[i] * w, z + ss[i] * t) for i in range(10)]) for a, w, t, z in prof]
    palm = loft(rings, glove or skin, cap1=0.004 * k)
    parts.append(palm.rigid("hand_l"))
    # fingers, index to little: base, spread, length
    c, s = circle(6, math.pi / 6)
    for y, ln, r, sp in ((0.0245, 0.050, 0.0128, 0.10), (0.0005, 0.054, 0.0132, 0.0), (-0.0230, 0.045, 0.0122, -0.12)):
        ang = 0.0
        q = vec(0.054, y, 0.000)
        cen, dirs = [q], []
        for bend, st in ((14 * curl, 0.36), (24 * curl, 0.34), (20 * curl, 0.30)):
            ang += rad(bend)
            v = vec(math.cos(ang) * math.cos(sp), math.sin(sp), -math.sin(ang))
            dirs.append(v)
            q = q + v * ln * st
            cen.append(q)
        cen.append(q + dirs[-1] * r * 0.46)
        rr = [r * 1.0, r * (1.10 if glove else 1.05), r * 1.0, r * 0.78]
        rings = []
        for i in (0, 1, 3):
            v = unit(dirs[max(i - 1, 0)] + dirs[min(i, 2)])
            yy = unit(vec(0, 1, 0) - v * v[1])
            zz = np.cross(v, yy)
            rings.append(np.array([P(*(cen[i] + (yy * c[j] + zz * s[j]) * rr[i])) for j in range(6)]))
        fg = loft(rings, skin, cap1=P(*(cen[4])), rnd=0.5)
        near = (np.arange(len(fg.v)) < 6).astype(float)  # the knuckles stay in the palm when the fingers close
        fg.skin({"hand_l": near, "fingers_l": 1 - near})
        fg.mat = [glove if glove and j < 6 else skin for j in range(len(fg.f))]  # the glove ends at the first knuckle
        fg.tone = np.append((np.array([[0.80], [0.97], [1.0]]) * (1 - 0.16 * np.abs(c))).ravel(), 1.0)
        parts.append(fg)
    # thumb
    q = [vec(0.010, 0.018, -0.006), vec(0.026, 0.036, -0.012), vec(0.044, 0.044, -0.017), vec(0.058, 0.046, -0.021)]
    rings = []
    T = tangents(q)
    for i, r in enumerate((0.0135, 0.0148 if glove else 0.0142, 0.0132, 0.0100)):
        yy = unit(vec(0, 0, 1) - T[i] * T[i][2])
        zz = np.cross(T[i], yy)
        rings.append(np.array([P(*(q[i] + (yy * c[j] + zz * s[j]) * r)) for j in range(6)]))
    th = loft(rings, skin, cap1=P(*(q[3] + T[3] * 0.0060)), rnd=0.5).rigid("hand_l")
    th.mat = [glove if glove and j < 6 else skin for j in range(len(th.f))]
    th.tone = np.append(np.repeat([0.84, 1.0, 1.0, 1.0], 6), 1.0)
    parts.append(th)
    for p_ in parts:
        p_.keep = 0.75
    return parts


# ------------------------------------------------------------------ legs
def trousers(rig, mat, legs, top_z=0.605, grow=0.004, lip=True, crotch=None, seat=0.0, p=2.15, gather=None):
    """Trousers with a proper crotch: the pelvis splits into two 12-sided legs.

    legs: [(height, radius or (across, deep) or (across, front, back))] from thigh to ankle, one loop each.
    gather: [(height, share)] pleats that pull the cloth together, as a share of the radius. Creases are painted anyway."""
    n = 16
    crotch = rig.hip_z - 0.072 if crotch is None else crotch
    tones = {}
    zs = [top_z, crotch + 0.045]
    if top_z > rig.hip_z + 0.070:
        zs.insert(1, rig.hip_z + 0.035)
    V, F = [], []
    for z in zs:
        V += list(rig.ring(z, grow + seat * float(gauss(z - rig.hip_z, 0.05)), n, 2.3))
    for i in range(len(zs) - 1):
        for k in range(n):
            k2 = (k + 1) % n
            F.append((i * n + k, i * n + k2, (i + 1) * n + k2, (i + 1) * n + k))
    last = (len(zs) - 1) * n
    f_y, b_y = V[last][1], V[last + 8][1]
    cr = [len(V), len(V) + 1, len(V) + 2]  # back, middle, front of the crotch seam
    V += [vec(0, b_y * 0.52, crotch + 0.012), vec(0, 0.004, crotch), vec(0, f_y * 0.52, crotch + 0.010)]
    for side in (1, -1):
        ring0 = [last + (k if side > 0 else (n - k) % n) for k in range(9)] + cr
        prev = ring0
        a0 = np.unwrap([math.atan2(abs(V[i][0]) - rig.hip_x, -V[i][1]) for i in ring0])
        uni = np.radians(-30 + 30 * np.arange(12))
        for j, (z, r) in enumerate(legs):
            rx, rf, rb = (r, r, r) if np.isscalar(r) else (r[0], r[1], r[1]) if len(r) == 2 else r
            cx, cy = rig.leg_c(z)
            ang = lerp(a0, uni, smooth(0, 2, j + 0.6))
            sn, cs = spow(np.sin(ang), 2 / p), spow(np.cos(ang), 2 / p)
            pleat = np.where(np.arange(12) % 2, 1.0, -1.0) * (float(curve(gather, np.array(float(z)))) if gather else 0.0)
            sn, cs = sn * (1 + pleat), cs * (1 + pleat)
            knee = float(gauss(z - rig.knee[2], 0.050)) * smooth(0.2, -0.8, np.cos(ang)) * np.sin(j * 2.6 + 2.0 * ang)
            tones[len(V)] = np.clip(np.sign(pleat) * np.minimum(np.abs(pleat) * 14, 1) + knee * 0.9, -1, 1)
            x = cx + rx * sn
            if j == 0:
                x = np.maximum(x, 0.006)
            y = cy - np.where(cs > 0, rf, rb) * cs
            zz = np.full(12, z) + (0.014 * np.clip(sn, 0, 1) if j == 0 else 0)
            base = len(V)
            V += [vec(side * x[k], y[k], zz[k]) for k in range(12)]
            cur = [base + k for k in range(12)]
            for k in range(12):
                k2 = (k + 1) % 12
                F.append((prev[k], prev[k2], cur[k2], cur[k]) if side > 0 else (prev[k2], prev[k], cur[k], cur[k2]))
            prev = cur
        if lip:
            pts = np.array([V[i] for i in prev])
            c = pts.mean(0)
            base = len(V)
            V += list(c + (pts - c) * 0.70 + vec(0, 0, 0.006))
            cur = [base + k for k in range(12)]
            for k in range(12):
                k2 = (k + 1) % 12
                F.append((prev[k], prev[k2], cur[k2], cur[k]) if side > 0 else (prev[k2], prev[k], cur[k], cur[k2]))
    V = np.array(V)
    q = Piece(V, F, mat)
    if sum(face_area(V, f) @ (V[list(f)].mean(0) * vec(1, 1, 0)) for f in F[:n]) < 0:
        q.flip()
    q.relax(smooth(crotch + 0.05, crotch - 0.005, V[:, 2]) * smooth(crotch - 0.075, crotch - 0.02, V[:, 2]), 3, 0.5, keep=0.5)
    q.skin(trouser_weights(rig, q.v))
    waist = {k: a[:n].copy() for k, a in q.w.items()}
    q.relax_weights(1, 0.5)
    for k, a in waist.items():
        q.w[k][:n] = a
    deep = np.full(len(q.v), 0.55)
    for i, d in tones.items():
        deep[i:i + 12] = d + 0.55 * (d == 0)
    # creases that fan out from the crotch
    x, z = np.abs(q.v[:, 0]), q.v[:, 2]
    fan = gauss(np.hypot(x, z - crotch), 0.075) * np.sin(np.arctan2(z - crotch, x + 0.012) * 7.0)
    q.tone = cloth_tone(np.clip(deep + fan * 1.1, -1, 1), 0.24)
    q.hide = 0
    return q


def trouser_weights(rig, P):
    x, y, z = P.T
    l = np.where(z < rig.hip_z - 0.085, (x > 0).astype(float), smooth(-0.030, 0.030, x))
    h = rig.thigh_share(P) * (1 - 0.35 * gauss(x, 0.018) * smooth(rig.hip_z - 0.10, rig.hip_z - 0.06, z))
    w = {k: v * (1 - h) for k, v in rig.trunk(z).items()}
    for side, share in (("_l", l), ("_r", 1 - l)):
        for b, v in rig.leg(z, side).items():
            w[b] = v * h * share
    return w


def leg_ring(rig, z, r, n=12, squash=1.03, dy=0.0, dx=0.0):
    c = rig.leg_c(z)
    return hring(z, r, r * squash, cx=c[0] + dx, cy=c[1] + dy, n=n, p=2.1)


def leg_tube(rig, keys, mat, n=12, rnd=None):
    """Sock, rolled cuff, bare shin: keys = [(z, radius)] on the left leg."""
    p = loft([leg_ring(rig, z, r, n) for z, r in keys], mat, rnd=rnd)
    return p.skin(lambda P: rig.leg(P[:, 2], "_l"))


def roll(rig, z, r, mat, h=0.050, thick=0.014, n=11):
    """Rolled-up trouser end: a fat soft ring with a crease."""
    keys = [(z + h * 0.52, r - 0.004), (z + h * 0.34, r + thick), (z - h * 0.03, r + thick * 0.45), (z - h * 0.24, r + thick * 1.05), (z - h * 0.50, r + thick * 0.3), (z - h * 0.40, r - 0.012)]
    p = leg_tube(rig, keys, mat, n)
    p.w = {k: np.full(len(p.v), float(a.mean())) for k, a in p.w.items()}
    p.crease = (24, 180)
    return p


def boot(rig, upper, sole, top_z=0.205, cuff_mat=None, shaft=0.056, lace=None, cuff_h=0.045, n=10, cap_mat=None, tab=None):
    """Chunky left boot: sock-shaped loft for the leather, a thick rounded sole and a turned-down cuff.
    cap_mat: leather of the toe cap and the heel. tab: slot for the loop one pulls it on with."""
    sh = shaft
    spec = [(-0.166, 0.050, 0, 0.026, 0.018, 0.012), (-0.150, 0.051, 0, 0.044, 0.033, 0.016), (-0.116, 0.051, 2, 0.0545, 0.044, 0.018), (-0.072, 0.054, 10, 0.0545, 0.048, 0.022),
            (-0.034, 0.063, 27, 0.0500, 0.050, 0.044), (-0.004, 0.078, 50, 0.0490, 0.050, 0.076), (0.010, 0.104, 72, 0.0500, 0.053, 0.066), (0.014, 0.136, 89, sh * 0.95, sh, sh)]
    spec.append((0.012, top_z, 90, sh * 1.06, sh * 1.12, sh * 1.08))
    c, s = circle(n)
    c, s = spow(c, 2 / 2.35), spow(s, 2 / 2.35)
    rings = []
    for y, z, al, w, hu, hd in spec:
        a = rad(al)
        u = vec(0, -math.sin(a), math.cos(a))
        r = vec(0, y, z) + np.outer(np.where(c > 0, c * hu, c * hd), u) + np.outer(s * w, LEFT)
        r[:, 2] = np.maximum(r[:, 2], 0.026)
        rings.append(r)
    up = loft(rings, upper, cap0=vec(0, -0.172, 0.047))
    if cap_mat:
        side = len(rings) - 1
        heel = {k for k in range(n) if math.cos(2 * math.pi * (k + 0.5) / n) < -0.3}
        up.mat = [cap_mat if j >= side * n or j // n < 2 or j // n in (4, 5) and j % n in heel else upper for j in range(len(up.f))]
    up.tone = np.append(np.repeat([0.92, 1.0, 1.0, 0.94, 0.84, 0.94, 0.88, 1.0, 1.0][:len(rings)], n), 0.95)
    spring = lambda V: np.stack([V[:, 0], V[:, 1], V[:, 2] + 0.013 * smooth(-0.095, -0.175, V[:, 1])], axis=1)
    up.map(spring)
    parts = [up]

    t = np.radians([0, 17, 37.8, 58.9, 81.8, 106.5, 126.4, 145.3, 165])  # under the rows of the leather, so that both bend at the same places
    t = np.concatenate([t, 2 * math.pi - t[:0:-1]])
    m = len(t)
    yy = -0.050 - 0.1265 * np.cos(t)
    wid = curve([(-0.1765, 0.036), (-0.150, 0.050), (-0.110, 0.0595), (-0.065, 0.0565), (-0.015, 0.0455), (0.030, 0.0465), (0.0765, 0.040)], yy)
    xx = wid * spow(np.sin(t), 0.72)
    arch = 0.011 * gauss(yy + 0.012, 0.020)
    rg = []
    for z, k in ((0.0, 0.965), (0.030, 1.0), (0.040, 0.80), (0.054, 0.76)):  # goes on inside the boot: no light gets between the two when the toes bend
        rg.append(np.stack([xx * k, -0.050 + (yy + 0.050) * (k if k < 1 else 1.0), np.full(m, z) + (arch if z < 0.01 else 0)], axis=1))
    so = loft(rg, sole, cap0=vec(0, -0.050, 0.004))
    so.hide = 0
    so.map(spring)
    parts.append(so)
    if cuff_mat:
        r = sh * 1.09
        ck = [(top_z - cuff_h + 0.004, r - 0.013), (top_z - cuff_h, r + 0.011), (top_z - 0.003, r + 0.013), (top_z + 0.007, r + 0.004), (top_z - 0.012, r - 0.022)]
        cu = loft([hring(z, q, q * 1.04, cy=0.012, n=n, p=2.1) for z, q in ck], cuff_mat)
        parts.append(cu)
    if tab:
        back = [vec(0, 0.012 + sh * 1.12 + 0.010, top_z - cuff_h * 0.95), vec(0, 0.012 + sh * 1.12 + 0.016, top_z - cuff_h * 0.45), vec(0, 0.012 + sh * 1.10 + 0.009, top_z + 0.012), vec(0, 0.012 + sh * 0.94, top_z + 0.010), vec(0, 0.012 + sh * 0.84, top_z - 0.006)]
        tb = loft(limb_rings(back, [(0.0042, 0.0115)] * 5, 4, vec(0, 1, 0.4), p=3.0), tab, cap0=0.0)
        tb.is_tab = True
        parts.append(tb)
    if lace:
        tree, _ = up.bvh()
        for y, z, tilt, w in ((-0.078, 0.095, 24, 0.022), (-0.058, 0.112, 36, 0.0235), (-0.044, 0.136, 58, 0.025)):
            u, d = vec(0, -math.sin(rad(tilt)), math.cos(rad(tilt))), vec(0, math.cos(rad(tilt)), math.sin(rad(tilt)))
            y, z = y + u[1] * 0.07, z + u[2] * 0.07
            rr = []
            for x in (-w, -w * 0.72, 0, w * 0.72, w):  # the leather has an edge along x = 0
                loc = np.array(tree.ray_cast(vec(x + 1e-4, y, z), -u)[0])
                nor = unit(u + LEFT * 0.5 * x / w)
                e = 0.0055 if abs(x) < w else -0.001
                rr.append(np.array([loc - d * 0.0070 - nor * 0.003, loc + nor * e, loc + d * 0.0070 - nor * 0.003]))
            q = loft(rr, lace, loop=False, out=u)
            parts.append(q)
    out = []
    for q in parts:
        yv, zv = q.v[:, 1].copy(), q.v[:, 2].copy()
        toe = smooth(-0.062, -0.104, yv) * smooth(0.12, 0.09, zv)
        ank = smooth(rig.ankle[2] + 0.055, rig.ankle[2] - 0.010, zv - np.clip(-yv - 0.03, 0, 1))  # instep and toe cap belong to the foot, as the sole does
        if q is so:
            ank = np.ones(len(zv))
        if len(parts) > 2 and cuff_mat and q is parts[2] or getattr(q, "is_tab", False):
            ank = np.zeros(len(zv))
        rig.place_foot(q)
        q.skin({"shin_l": 1 - ank, "foot_l": ank * (1 - toe), "toe_l": ank * toe})
        q.wear = 0.5
        out.append(q)
    return out


# ------------------------------------------------------------------ skirts and capes
def skirt(rig, z0, z1, mat, grow0=0.006, flare=0.030, n=20, rows=4, thick=0.008, p=2.2, waves=0, wave=0.006, dz=None, hem=0.0, train=1.0, seed=0, follow=None, border=None, border_at=(0.70, 0.86), lining=0.055, ceiling=False, **weights):
    """Tunic hem, coat tail or skirt from height z1 down to z0. dz(angle) shapes the hem line. border: slot for a woven stripe near the hem."""
    rng = random.Random(seed)
    ph = rng.random() * 6
    t = 2 * math.pi * np.arange(n) / n
    rings = []
    steps = [i / rows for i in range(rows + 1)]
    if border:
        steps = [i / (rows - 1) * border_at[0] for i in range(rows)] + [border_at[1], 1.0]
    for q in steps:
        z = lerp(z1, z0, q)
        rx, f, b, cy = rig.girth(max(z, rig.hip_z), grow0)
        g = flare * q ** 1.2 + (wave * np.sin(waves * t + ph) * q ** 1.5 if waves else 0)
        s, c = spow(np.sin(t), 2 / p), spow(np.cos(t), 2 / p)
        zz = z + (dz(t) * q ** 1.5 if dz else 0)
        rings.append(np.stack([(rx + g) * s, cy - np.where(c > 0, f + g, (b + g) * train) * c, np.broadcast_to(zz, t.shape)], axis=1))
    last = rings[-1]
    c = last.mean(0) * vec(1, 1, 0)
    k = 1 - thick / 0.13
    rings.append(np.stack([last[:, 0] * k, (last[:, 1] - c[1]) * k + c[1], last[:, 2] + 0.010], axis=1))
    if lining:  # closes the skirt towards the trousers, so nobody looks through it from below
        z = max(z0 + lining, rig.hip_z - 0.03)
        rx, f, b, cy = rig.girth(z, -0.006)
        rings.append(hring(z, rx, f, b, cy=cy, n=n, p=p))
    pc = loft(rings, mat, cap1=0.0 if ceiling else None)
    if waves:
        fall = np.array([q ** 0.8 for q in steps] + [1.0] * (len(rings) - len(steps)))
        pc.tone = cloth_tone((np.sin(waves * t + ph)[None, :] * fall[:, None]).ravel(), 0.30)
        if ceiling:
            pc.tone = np.append(pc.tone, 1.0)
    if border:
        pc.mat = [border if i // n == rows - 1 else mat for i in range(len(pc.f))]
    pc.skin(rig.lower_body(pc.v, hem=hem, **weights))
    pc.hide = 0
    if follow:
        pc.weights_from(follow)
    pc.sway = 0.18 * smooth(z1, z0, pc.v[:, 2])
    return pc


# ------------------------------------------------------------------ gear
def pouch(rig, src, at, size=(0.070, 0.036, 0.070), mat="leather_tan", flap="leather_dark", button="metal_brass", rnd=None):
    """Belt pouch sitting on the surface of src at angle `at` (degrees, + = left) and height."""
    ang, z = rad(at[0]), at[1]
    rx, f, b, cy = rig.girth(z, 0.018)
    out = unit(vec(math.sin(ang) / rx, -math.cos(ang) / f, 0))
    o = vec(rx * math.sin(ang), cy - (f if math.cos(ang) > 0 else b) * math.cos(ang), z)
    side = unit(np.cross(UP, out))
    w, d, h = size
    bag = rounded_box((w, d, h), mat, 0.012, 1)
    bag.map(lambda V: np.stack([V[:, 0] * (1 - 0.10 * V[:, 2] / h), V[:, 1] * (1 - 0.25 * V[:, 2] / h), V[:, 2]], axis=1))
    lid = rounded_box((w * 1.10, d * 1.15, h * 0.46), flap, 0.011, 1)
    lid.map(lambda V: V + vec(0, -d * 0.03, h * 0.33) + np.stack([np.zeros(len(V)), np.zeros(len(V)), -0.010 * (1 - (V[:, 0] / (w * 0.55)) ** 2) * (V[:, 2] < 0)], axis=1))
    but = ball((0, -d * 0.63, h * 0.16), (0.008, 0.005, 0.008), button, 6, 4)
    parts = [bag, lid, but]
    for q in parts:
        q.frame(o + out * (d / 2 - 0.004), side, -out, UP)
        q.weights_from(src)
        w0 = {k: np.full(len(q.v), float(a.mean())) for k, a in q.w.items()}
        q.w = w0
        q.wear = 0.4
    return parts


def buckle(o, side, out, up, w, h, mat="metal_brass", t=0.006):
    """Square ring buckle."""
    c = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    rings = []
    for kx, kz in c + c[:1]:
        p = o + side * kx * w / 2 + up * kz * h / 2
        d = unit(side * kx + up * kz)
        rings.append(np.array([p - d * t, p + out * t * 0.9, p + d * t, p - out * t * 0.5]))
    pc = loft(rings, mat)
    n = 16
    pc.f = [tuple(i % n for i in q) for q in pc.f]
    pc.v, pc.sway, pc.ring = pc.v[:n], pc.sway[:n], pc.ring[:n]
    pc.crease = (180, 60)
    return pc


def bedroll(at, length, r, mat, inner, strap, n=10, axis=LEFT):
    """Rolled blanket with a visible spiral end and two straps."""
    ax = unit(axis)
    u = unit(np.cross(ax, UP))
    w = np.cross(u, ax)
    cs, sn = circle(n)
    def ring(x, k):
        return np.asarray(at) + ax * x + np.outer(cs * k, u) + np.outer(sn * k, w)
    L = length / 2
    parts = []
    body = [(-L, r * 0.80), (-L + 0.006, r), (-L * 0.55, r * 0.92), (0, r * 1.03), (L * 0.55, r * 0.92), (L - 0.006, r), (L, r * 0.80)]
    parts.append(loft([ring(x, k) for x, k in body], mat))
    for s in (-1, 1):
        q = loft([ring(s * x, k) for x, k in ((L, r * 0.80), (L - 0.013, r * 0.60), (L - 0.002, r * 0.46))], inner, cap1=-0.010)
        if (unit(np.cross(q.v[q.f[0][1]] - q.v[q.f[0][0]], q.v[q.f[0][2]] - q.v[q.f[0][0]])) @ ax) * s < 0:
            q.flip()
        parts.append(q)
        m = s * L * 0.55
        parts.append(loft([ring(m - 0.014, r * 0.88), ring(m - 0.011, r * 1.02), ring(m + 0.011, r * 1.02), ring(m + 0.014, r * 0.88)], strap))
    return parts


def backpack(rig, mat, flap, strap, metal="metal_brass", w=0.250, h=0.285, d=0.125, z=0.715, y=None, pocket=None, side_items=True):
    """Compact canvas pack on the `pack` bone. Origin of the pack is the back of the jacket."""
    y0 = (rig.girth(z + h * 0.5)[2] + 0.002) if y is None else y
    cy = y0 + d / 2
    n = 16
    keys = [(0.000, 0.80), (0.014, 0.94), (0.060, 1.01), (0.160, 1.015), (h - 0.030, 0.955), (h - 0.012, 0.86)]
    rings = [hring(z + a, w / 2 * k, d / 2 * k, d / 2 * (k + 0.05 * gauss(a - 0.09, 0.06)), cy=cy, n=n, p=3.4) for a, k in keys]
    bag = loft(rings, mat, cap0=0.004, cap1=0.002)
    parts = [bag]
    # flap: over the top and down the outside, with a rounded lower edge
    top = z + h
    path = [(cy - d * 0.52, top - 0.034), (cy - d * 0.42, top - 0.004), (cy - d * 0.08, top + 0.012), (cy + d * 0.32, top + 0.005), (cy + d * 0.60, top - 0.030), (cy + d * 0.675, top - 0.085), (cy + d * 0.685, top - 0.134)]
    pts = np.array([vec(0, a, b) for a, b in path])
    T = tangents(pts)
    N = np.array([unit(np.cross(T[i], LEFT)) for i in range(len(pts))])
    N *= np.where((N * np.array([vec(0, a - cy, 0.06) for a, _ in path])).sum(1) < 0, -1, 1)[:, None]
    hw = w / 2 + 0.009
    xs = np.array([-0.97, -1.0, -0.90, -0.48, 0, 0.48, 0.90, 1.0, 0.97])
    sink = np.array([0.026, 0.014, 0.003, 0.0, -0.001, 0.0, 0.003, 0.014, 0.026])
    back = np.array([0.040, 0.038, 0.020, 0.003, 0, 0.003, 0.020, 0.038, 0.040])
    rings = []
    for i in range(len(pts)):
        e = 1.0 if i == len(pts) - 1 else 0.25 if i == len(pts) - 2 else 0.0
        r = pts[i] + np.outer(xs * hw * (1 - 0.05 * e), LEFT) - np.outer(sink, N[i]) - np.outer(back * e, T[i])
        low = 0.012 if i >= len(pts) - 2 else 0.026
        rings.append(np.concatenate([r, [pts[i] + LEFT * x * hw - N[i] * low - T[i] * b * e for x, b in ((0.80, 0.030), (-0.80, 0.030))]]))
    fl = loft(rings, flap, cap1=0.0, out=vec(0, 0.4, 1))
    if unit(face_area(fl.v, fl.f[11 * 2 + 4])) @ N[2] < 0:
        fl.flip()
    fl.crease = (180, 70)
    parts.append(fl)
    e, dn = pts[-1], T[-1]
    hem = [e + LEFT * x * hw * 0.95 - N[-1] * k - dn * b for x, k, b in zip(xs, sink, back)]
    bind_ = loft([np.array([q - dn * 0.013 + N[-1] * 0.0022, q - dn * 0.003 + N[-1] * 0.0050, q + dn * 0.0045 - N[-1] * 0.004]) for q in hem], strap, loop=False, out=N[-1])
    parts.append(bind_)
    # closing straps with buckles
    for sx in (-1, 1):
        g = [vec(sx * w * 0.24, a, b) + vec(0, 0, 0) for a, b in path[2:]] + [vec(sx * w * 0.24, cy + d * 0.60, top - 0.165), vec(sx * w * 0.24, cy + d * 0.56, top - 0.200)]
        g = np.array(g)
        q = spline(g, 8)
        Tn = tangents(q)
        rr = []
        for i in range(len(q)):
            N = unit(np.cross(LEFT, Tn[i]))
            if N[1] + N[2] < 0:
                N = -N
            o = q[i] + N * 0.004
            rr.append(np.array([o - LEFT * 0.012 - N * 0.006, o - LEFT * 0.010 + N * 0.004, o + LEFT * 0.010 + N * 0.004, o + LEFT * 0.012 - N * 0.006]))
        st = loft(rr, strap, loop=False, out=vec(0, 1, 1))
        st.crease = (180, 50)
        parts.append(st)
        parts.append(buckle(vec(sx * w * 0.24, cy + d * 0.655 + 0.011, top - 0.112), LEFT, vec(0, 1, 0.05), UP, 0.030, 0.026, metal, 0.0045))
    if pocket:
        pk = rounded_box((w * 0.62, 0.060, h * 0.34), pocket, 0.020, 1)
        pk.move((0, cy + d * 0.50, z + h * 0.235))
        parts.append(pk)
    for q in parts:
        q.rigid("pack")
        q.wear = 0.35
    return parts, dict(cy=cy, y0=y0, back=cy + d / 2, top=top, z=z, w=w, d=d, h=h)


def pack_extras(info, flap, strap, bag, button="metal_brass", pockets=(1,), ribbon=None, ribbon_at=None):
    """What a pack collects over the years: a flap and a button on the pocket, a carrying loop, side pockets and a strip of
    cloth that shows the wind. Its sway weight does the fluttering in the game."""
    cy, w, d, h, z, t = info["cy"], info["w"], info["d"], info["h"], info["z"], info["top"]
    out = []
    pz = z + h * 0.235 + h * 0.17
    lid = rounded_box((w * 0.67, 0.069, h * 0.150), flap, 0.017, 1)
    lid.map(lambda V: V + np.stack([0 * V[:, 0], 0 * V[:, 0], -0.013 * (1 - (V[:, 0] / (w * 0.34)) ** 2) * (V[:, 2] < 0)], axis=1))
    out.append(lid.move((0, cy + d * 0.5 + 0.0005, pz - 0.018)))
    out.append(ball((0, cy + d * 0.5 + 0.036, pz - 0.034), (0.0085, 0.006, 0.0085), button, 6, 4, rnd=0.6))
    for s in pockets:
        pk = rounded_box((0.060, d * 0.74, h * 0.40), bag, 0.016, 1, taper=1.05)
        out.append(pk.move((s * (w / 2 + 0.009), cy + 0.002, z + h * 0.24)))
        rim = rounded_box((0.067, d * 0.80, 0.016), strap, 0.007, 1)
        out.append(rim.move((s * (w / 2 + 0.009), cy + 0.002, z + h * 0.43)))
    g = [vec(-0.036, cy - d * 0.36, t - 0.004), vec(-0.031, cy - d * 0.37, t + 0.026), vec(0, cy - d * 0.38, t + 0.040), vec(0.031, cy - d * 0.37, t + 0.026), vec(0.036, cy - d * 0.36, t - 0.004)]
    out.append(loft(limb_rings(spline(g, 7), [(0.0052, 0.0095)] * 7, 4, vec(0, 0.3, 1)), strap))
    for q in out:
        q.rigid("pack")
        q.wear = 0.35
    if ribbon:
        o = np.asarray(ribbon_at, dtype=float)
        for s, ln, lean in ((1, 0.150, 0.030), (-1, 0.112, 0.012)):
            q = lock([o, o + vec(s * 0.012, 0.014, -ln * 0.30), o + vec(s * 0.010 + lean * 0.3, 0.020, -ln * 0.66), o + vec(s * 0.020 + lean * 0.6, 0.012, -ln)], 0.030, 0.0045, ribbon, up=(0.15 * s, 1, 0.25), segs=6, sides=4,
                     profile=((0, 0.45), (0.3, 0.9), (1, 1.05)), rnd=0.6)
            q.rigid("pack")
            q.sway = 0.28 * smooth(0.0, ln, np.linalg.norm(q.v - o, axis=1)) ** 1.3
            q.hide = 0
            out.append(q)
        out.append(ball(o + vec(0, 0.006, 0), (0.012, 0.010, 0.011), ribbon, 5, 3, rnd=0.6).rigid("pack"))
    return out


def map_tube(info, mat="paper", tie="leather_dark", side=1, length=0.20, r=0.017):
    """Rolled map tucked beside the pack."""
    a = vec(side * (info["w"] / 2 + r * 0.7), info["cy"] + 0.004, info["z"] + 0.055)
    d = unit(vec(side * 0.10, 0.06, 1))
    n = 8
    rings = [limb_rings([a + d * q, a + d * (q + 0.01)], [k, k], n, vec(0, 1, 0))[0] for q, k in ((0, r * 0.8), (0.004, r), (length - 0.004, r), (length, r * 0.86), (length - 0.008, r * 0.62))]
    tube = loft(rings, mat, cap0=0.0, cap1=a + d * (length - 0.010))
    loop = torus(a + d * length * 0.62, r * 1.02, (0.004, 0.008), tie, n=n, m=3, axis=d)
    return [q.rigid("pack") for q in (tube, loop)]


def canteen(at, out, body="metal_iron", cover="canvas", tie="leather_dark", r=0.050, d=0.040):
    """Round felt-covered water bottle hanging at the side of the pack."""
    out = unit(out)
    side = unit(np.cross(UP, out))
    n = 11
    c, s = circle(n, math.pi / 2)
    ring = lambda q, h: np.asarray(at) + np.outer(c * q, side) + np.outer(s * q, UP) + out * h
    bot = loft([ring(r * 0.72, -d / 2), ring(r, -d * 0.18), ring(r, d * 0.18), ring(r * 0.72, d / 2)], cover, cap1=0.003)
    belt = loft([ring(r * 0.96, -0.010), ring(r * 1.07, 0), ring(r * 0.96, 0.010)], tie)
    top_ = np.asarray(at) + UP * r
    neck = loft([hring(top_[2] + z, k, k, cx=top_[0], cy=top_[1], n=7, p=2) for z, k in ((-0.004, .013), (0.010, .012), (0.011, .016), (0.026, .015))], body, cap1=0.002)
    return [q.rigid("pack") for q in (bot, belt, neck)]


def tin_cup(at, out, mat="metal_iron", r=0.026, h=0.040, tilt=14):
    """Camping cup dangling from the pack."""
    n = 9
    cup = loft([hring(z, k, k, n=n, p=2.0) for z, k in ((0.0, r * 0.84), (h * 0.12, r * 0.95), (h, r * 1.02), (h - 0.003, r * 0.90), (h * 0.35, r * 0.82))], mat, cap0=0.0, cap1=0.0)
    q = [vec(r * 0.96, 0, h * 0.80), vec(r * 1.62, 0, h * 0.72), vec(r * 1.58, 0, h * 0.30), vec(r * 0.93, 0, h * 0.26)]
    ear = loft(limb_rings(spline(q, 5), [0.0042] * 5, 4, vec(0, 1, 0)), mat)
    parts = [cup, ear]
    out = unit(out)
    for p in parts:
        p.move(rot=(180 - tilt, 0, 0))
        p.frame(at, unit(np.cross(UP, out)) * -1, out, UP)
        p.rigid("pack")
        p.wear = 0.6
    return parts


def pack_straps(rig, src, info, mat, metal="metal_brass", x=0.082, width=0.032):
    """Shoulder straps that lie on the jacket and share its weights."""
    parts = []
    S = rig.S
    zt = info["top"] - 0.020
    g = [vec(x * 0.86, info["y0"] + 0.012, zt - 0.015), vec(x * 0.95, 0.085, S[2] + 0.030), vec(x, 0.030, S[2] + 0.090), vec(x * 1.03, -0.045, S[2] + 0.050), vec(x * 1.12, -0.130, S[2] - 0.050),
         vec(x * 1.25, -0.130, S[2] - 0.130), vec(x * 1.62, -0.075, S[2] - 0.195), vec(x * 1.85, 0.010, S[2] - 0.225), vec(x * 1.62, 0.075, S[2] - 0.236), vec(x * 1.30, 0.110, S[2] - 0.238), vec(x * 0.80, 0.125, S[2] - 0.238)]
    p = strip(g, src, width, 0.010, mat, n=16, lift=0.001)
    p.relax_weights(2, 0.5)
    p.w = {k: np.repeat(a.reshape(-1, 4).mean(1), 4) for k, a in p.w.items()}  # every section stays flat: no thorn on the shoulder when the arm goes up
    along = np.repeat(np.linspace(0, 1, len(p.v) // 4), 4)
    hold = np.clip(np.maximum(1 - along / 0.16, (along - 0.86) / 0.14), 0, 1)  # both ends are sewn to the pack and go where it goes
    p.w = {k: a * (1 - hold) for k, a in p.w.items()}
    p.w["pack"] = hold
    parts.append(p)
    return parts
