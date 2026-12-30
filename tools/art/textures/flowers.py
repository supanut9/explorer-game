"""flowers_atlas: sixteen painted flower heads in a 4 x 4 grid, 256 px per cell, row by row from the top left:

    daisy          poppy     bluebell   buttercup
    lavender       cornflower tulip     wild rose
    dandelion      snowdrop  cosmos     anemone
    clover         heather   sunflower  violet

Each head is composed from petals, dots and stems that share one z-buffer, so shadows and overlaps come for free.
"""
import numpy as np

import swtex as T
from foliage import finish
from swtex import F, TAU, Buf, arc_local, arc_spines, canvas, hx, lerp, normal, rng, shapes, shift, smooth, streaks

GROUP = "Foliage"
UP = -np.pi / 2
CELL = 256
GOLD = 2.399963


def L3(*c):
    """Three colours base, middle, tip as Oklab."""
    c = [hx(q) if isinstance(q, str) else np.asarray(q) for q in c]
    return np.stack([c[0], c[len(c) // 2], c[-1]])


class Kit:
    """Collects the parts of all flowers; coordinates are px inside the current cell, measured from its centre."""

    def __init__(self):
        self.p, self.d, self.s = [], [], []
        self.ox = self.oy = 0
        self.r = rng("flowers")

    def cell(self, k):
        self.ox, self.oy = (k % 4 + 0.5) * CELL, (k // 4 + 0.5) * CELL

    def petal(self, x, y, ang, length, width, c, z, belly=0.60, blunt=0.60, notch=0.0, cut=1.0, teeth=0.0, frill=0.0, bend=0.0, cup=0.5, pleat=0.0, npleat=3, streak=0.10, edge=0.05, rib=0.0, tone=None):
        """width is the half width in petal lengths. cup lifts the sides, pleat folds the petal lengthwise."""
        tone = self.r.normal(0, 0.016) if tone is None else tone
        self.p.append((x + self.ox, y + self.oy, ang, length, width, z, belly, blunt, notch, cut, teeth, frill, bend, cup, pleat, npleat, streak, edge, rib, tone, self.r.random() * TAU, L3(*c)))

    def whorl(self, n, r0, length, width, c, z, phase=0.0, jit=0.05, dz=1.2, cx=0, cy=0, vary=0.05, squash=0.0, **kw):
        """n petals round a middle; every second one lies a little lower."""
        for i in range(n):
            a = phase + i / n * TAU + self.r.normal(0, jit)
            q = 1 - squash * abs(np.sin(a))
            self.petal(cx + np.cos(a) * r0, cy + np.sin(a) * r0 * (1 - squash), a, length * q * np.exp(self.r.normal(0, vary)), width / q ** 0.5, c, z + (i % 2) * dz + self.r.random() * 0.3, **kw)

    def dot(self, x, y, rad, c0, c1, z):
        self.d.append((x + self.ox, y + self.oy, rad, z, L3(c0, c1)))

    def stick(self, path, w0, w1, c0, c1, z):
        """path: [m, 2] points, resampled to nine."""
        path = np.asarray(path, float)
        m = np.linspace(0, len(path) - 1, 9)
        j = np.minimum(m.astype(int), len(path) - 2)
        q = path[j] + (path[j + 1] - path[j]) * (m - j)[:, None]
        self.s.append((q + [self.ox, self.oy], w0, w1, z, L3(c0, c1)))

    def arc(self, x, y, ang, length, bend, w0, w1, c0, c1, z):
        self.stick(arc_spines(x, y, ang, length, bend, 9)[0], w0, w1, c0, c1, z)

    # -------------------------------------------------------------- drawing
    def render(self):
        """Returns colour (Oklab), height, coverage and stroke direction at working size."""
        b = Buf()
        zero = np.zeros((1, 3), F)
        x, y, ang, L, W, z, belly, blunt, notch, cut, teeth, frill, bend, cup, pleat, npl, stk, edge, rib, tone, ph = (np.array([q[k] for q in self.p], F) for k in range(21))
        c = np.stack([q[21] for q in self.p]).astype(F)
        a = np.log(0.5) / np.log(belly)
        ca, sa = np.cos(ang), np.sin(ang)

        def local(i, dx, dy):
            s_, v = arc_local(dx * ca[i] + dy * sa[i] + L[i] * 0.5, -dx * sa[i] + dy * ca[i], bend[i] / L[i])
            u = s_ / L[i]
            uu = np.clip(u, 0, 1)
            w = W[i] * L[i] * np.maximum(np.sin(np.pi * uu ** a[i]), 0) ** blunt[i]
            w = w * (1 + frill[i] * (np.sin(uu * 19 + ph[i]) + 0.6 * np.sin(uu * 41 + 2 * ph[i])))
            t = v / np.maximum(w, 1e-3)
            q = v / (W[i] * L[i])
            end = cut[i] - notch[i] * np.exp(-np.abs(q / 0.30) ** 1.5) - teeth[i] * np.abs(np.sin(q * np.pi * 1.6)) + frill[i] * 0.5 * np.sin(q * 8 + ph[i])
            return (np.abs(t) < 1) & (u > 0) & (u < end), u, t
        shapes(b, x + ca * L * 0.5, y + sa * L * 0.5, L * np.hypot(0.52, np.minimum(W * 1.15, 0.8)), local, lambda i, u, t: z[i], tag=0, ang=ang, bend=bend, L=L, cup=cup, pleat=pleat, npl=npl,
               stk=stk, edge=edge, rib=rib, tone=tone, c0=c[:, 0], c1=c[:, 1], c2=c[:, 2], stop=cut)
        if self.d:
            dx_, dy_, rad, zd = (np.array([q[k] for q in self.d], F) for k in range(4))
            c = np.stack([q[4] for q in self.d]).astype(F)
            b.patches(dx_, dy_, rad + 1, lambda i, dx, dy: (np.where((q := (dx * dx + dy * dy) / rad[i] ** 2) < 1, zd[i] + rad[i] * 0.8 * np.sqrt(np.maximum(1 - q, 0)), -np.inf), q, -dy / rad[i]),
                      tag=1, L=rad, c0=c[:, 0], c1=c[:, 1], c2=c[:, 2], stop=1)
        if self.s:
            P = np.stack([q[0] for q in self.s])
            w0, w1, zs = (np.array([q[k] for q in self.s], F) for k in (1, 2, 3))
            c = np.stack([q[4] for q in self.s]).astype(F)
            u = np.linspace(0, 1, 9)
            d = P[:, -1] - P[:, 0]
            b.ribbons(P, w0[:, None] + (w1 - w0)[:, None] * u[None], zs, arch=np.maximum(w0, w1) * 0.8, tag=2, ang=np.arctan2(d[:, 1], d[:, 0]), L=30, c0=c[:, 0], c1=c[:, 1], c2=c[:, 2], stop=1)
        tag, s, t = b.at("tag", -1), b.s, b.t
        pet, dot = tag == 0, tag == 1
        u = np.where(dot, s, s / np.maximum(b.at("stop", 1.0), 0.1))
        c0, c1, c2 = b.at("c0"), b.at("c1"), b.at("c2")
        lab = np.where((u < 0.5)[..., None], lerp(c0, c1, smooth(0, 0.5, u)), lerp(c1, c2, smooth(0.5, 1.0, u)))
        # petals: brush hairs along the length, a crisp lighter rim, folds and a middle rib
        at = np.abs(t)
        fold = np.cos(t * np.pi * b.at("npl"))
        dl = b.at("tone") + b.at("stk") * 1.5 * streaks(b.id, u, t * 0.92, 3) + b.at("edge") * smooth(0.80, 0.98, np.maximum(at, u)) + b.at("pleat") * 0.028 * fold * smooth(0.05, 0.3, u) + b.at("rib") * np.exp(-(t / 0.09) ** 2) * smooth(1.0, 0.6, u)
        lab = np.where(pet[..., None], shift(lab, dl=dl), lab)
        lab = np.where(dot[..., None], shift(lab, dl=0.05 * t), lab)
        z_ = np.where(b.hit, b.z, 0)
        z_ = z_ + np.where(pet, b.at("L") * (0.085 * b.at("cup") * t * t + 0.05 * np.sin(np.clip(u, 0, 1) * np.pi) + 0.010 * b.at("pleat") * fold), 0)
        n = normal(T.blur(z_, 1.0), 0.55, limit=1.0)
        lab = shift(lab, dl=0.085 * n[..., 1] * b.hit)                     # soft sky light from above
        return lab, z_, b.hit, np.where(pet, b.at("ang") + b.at("bend") * u, b.at("ang"))

    def draw(self):
        finish("flowers_atlas", *self.render(), dome=0, strength=0.5, smoothness=0.34, stroke=(16, 4), amount=0.28, sky=0.0, shade=0.30, ao_power=0.42, ao_r=((2, 0.6), (6, 1.0), (16, 0.7)))


GREEN = ("#4F7A3A", "#7FA850", "#A9C76A")


def seeds(k, n, rad, z, c_in, c_mid, c_out, size, dome=6.0, cx=0, cy=0, squash=0.0):
    """A disc of little florets in the golden spiral."""
    c = [hx(c_in), hx(c_mid), hx(c_out)]
    for i in range(n):
        q = np.sqrt((i + 0.5) / n)
        a = i * GOLD
        col = lerp(c[0], c[1], min(q * 2, 1)) if q < 0.5 else lerp(c[1], c[2], q * 2 - 1)
        col = shift(col, dl=k.r.normal(0, 0.025))
        k.dot(cx + np.cos(a) * q * rad, cy + np.sin(a) * q * rad * (1 - squash), size * (0.8 + 0.35 * q), shift(col, dl=0.05), shift(col, dl=-0.07), z + dome * (1 - q * q))


def daisy(k):
    white = ("#C9CBE0", "#F2F2F7", "#FFFFFF")
    k.whorl(15, 20, 88, 0.150, ("#A9ADC8", "#D9DBE8", "#F3F4F8"), 0, 0.1, belly=0.66, blunt=0.45, notch=0.02, pleat=1.0, npleat=2)
    k.whorl(15, 18, 85, 0.145, white, 6, 0.31, belly=0.66, blunt=0.45, notch=0.03, pleat=1.0, npleat=2)
    seeds(k, 90, 29, 14, "#F9D648", "#F6B92E", "#E08E1E", 4.0, dome=9)


def poppy(k):
    c = ("#4A1522", "#D8392B", "#F2694A")
    for a, w, z, L in ((0.15, 0.62, 0, 104), (np.pi + 0.05, 0.62, 1.0, 106), (np.pi / 2 + 0.1, 0.66, 5, 100), (-np.pi / 2 - 0.05, 0.66, 6.5, 102)):
        k.petal(np.cos(a) * 6, np.sin(a) * 6, a, L, w, c, z, belly=0.64, blunt=0.42, frill=0.022, cup=0.9, pleat=1.5, npleat=5, streak=0.14, edge=0.07)
    for i in range(46):
        a, q = i * GOLD, 20 + 13 * k.r.random()
        k.stick([(np.cos(a) * 10, np.sin(a) * 10), (np.cos(a) * q, np.sin(a) * q)], 0.9, 0.9, "#3A2233", "#3A2233", 12)
        k.dot(np.cos(a) * q, np.sin(a) * q, 2.7, "#5D4658", "#2B1826", 13 + k.r.random())
    k.dot(0, 0, 14, "#B9C98A", "#6D8A4C", 15)
    for i in range(10):
        a = i / 10 * TAU
        k.stick([(0, 0), (np.cos(a) * 12, np.sin(a) * 12)], 1.3, 1.0, "#5E4458", "#4A3048", 27)


def buttercup(k):
    c = ("#D99A12", "#F7C81F", "#FFE650")
    k.whorl(5, 10, 26, 0.30, GREEN, 0, 0.62, belly=0.4)
    k.whorl(5, 5, 100, 0.47, c, 3, -np.pi / 2, jit=0.03, dz=2.2, belly=0.66, blunt=0.40, notch=0.035, cup=1.1, streak=0.05, edge=0.06)
    for i in range(34):
        a, q = i * GOLD, 16 + 14 * k.r.random()
        k.stick([(np.cos(a) * 7, np.sin(a) * 7), (np.cos(a) * q, np.sin(a) * q)], 1.0, 0.9, "#D8A51C", "#E9BC2C", 12)
        k.dot(np.cos(a) * q, np.sin(a) * q, 3.0, "#FFE36A", "#D99718", 13 + k.r.random())
    seeds(k, 26, 11, 14, "#C5D36A", "#A9BF4C", "#8FA83C", 3.4, dome=5)


def bell(k, x, y, ang, L, z, c, flare=0.55):
    """One hanging bell seen from the side; ang points to its mouth."""
    sx, sy = np.cos(ang), np.sin(ang)
    for off, w, dz, tone, bd in ((-0.10, 0.19, 0, -0.10, -flare * 0.7), (0.10, 0.19, 0.1, -0.10, flare * 0.7), (-0.20, 0.17, 1.0, -0.025, -flare), (0.20, 0.17, 1.2, 0.0, flare), (0.0, 0.21, 2.2, 0.02, 0.0)):
        k.petal(x - np.sin(ang) * off * L * 0.10, y + np.cos(ang) * off * L * 0.10, ang + off * 0.45, L * (1 - 0.06 * abs(off) * 5), w, c, z + dz, belly=0.38, blunt=0.50, bend=bd, cup=-0.9, streak=0.07, tone=tone, rib=0.05)
    k.dot(x - sx * 1, y - sy * 1, L * 0.10, "#8FA86A", "#6A7F55", z + 3)


def bluebell(k):
    c = ("#5560B8", "#7383DC", "#AFBBF6")
    stem = np.array([(-64, 113), (-69, 66), (-66, 12), (-51, -40), (-24, -79), (12, -98), (48, -96), (72, -79)], float)
    m = np.linspace(0, 7, 57)
    q = np.minimum(m.astype(int), 6)
    stem = stem[q] + (stem[q + 1] - stem[q]) * (m - q)[:, None]
    for _ in range(12):
        stem[1:-1] = (stem[:-2] + stem[2:]) / 2
    k.stick(stem[::7], 4.6, 2.4, "#6F8A52", "#7E8FA0", 4)
    k.petal(-66, 113, UP - 0.30, 108, 0.085, ("#55803C", "#7BA552", "#A9CB78"), 0, belly=0.45, bend=-0.5, rib=0.06)
    for i, (at, dx, a, L) in enumerate(((0.40, -20, 1.78, 74), (0.53, 16, 1.62, 78), (0.66, -8, 1.66, 76), (0.79, 12, 1.52, 70), (0.90, 8, 1.42, 62), (1.0, 8, 1.24, 50))):
        p = stem[int(at * 56)]
        e = (p[0] + dx, p[1] + 17)
        k.stick([p, ((p[0] + e[0]) / 2, p[1] + 2), e], 2.0, 1.7, "#7E8FA0", "#7683B8", 6 + i * 7)
        k.petal(p[0], p[1], a + (0.8 if dx < 0 else -0.8), 22, 0.16, ("#7D86B8", "#9AA3D2", "#B7BEE4"), 5 + i * 7, belly=0.4)
        bell(k, e[0], e[1], a, L, 8 + i * 7, c)


def lavender(k):
    k.stick([(2, 113), (-3, 60), (3, 0), (0, -70)], 3.2, 1.8, "#8BA07C", "#94A58E", 0)
    for sd in (-1, 1):
        k.petal(-1, 106, UP + sd * 0.66, 72, 0.085, ("#7F967A", "#9DB295", "#BFCDB2"), -2, belly=0.5, rib=0.06)
    y = 52
    for w in range(9):
        size = 34 * (1 - 0.055 * w) * (0.86 if w == 0 else 1)
        n = 7 if w < 7 else 5
        for i in range(n):
            t = (i / (n - 1) * 2 - 1)
            a = UP + t * 1.18 + k.r.normal(0, 0.06)
            col = (("#5F4E9E", "#8571CB", "#B7A6EE"), ("#6E5AB0", "#9A84DC", "#CDBDF7"), ("#574793", "#7A67BE", "#A493E0"))[(i + w) % 3]
            k.petal(t * 10, y + abs(t) * 3, a, size * (1 - 0.10 * abs(t)), 0.29, col, w * 3 + (1 - abs(t)) * 2.4, belly=0.60, blunt=0.55, cup=-0.8, tone=k.r.normal(0, 0.03), rib=-0.03)
        for i in range(2):                                                # small open flowers with two lips
            t = k.r.uniform(-0.9, 0.9)
            fx, fy = t * 27, y - 17 - k.r.random() * 6
            for q in range(4):
                k.petal(fx, fy, q * TAU / 4 + 0.6, 10.5, 0.42, ("#8F7AD8", "#BBA9F2", "#E0D6FD"), w * 3 + 3 + q * 0.1, belly=0.62)
        y -= 18.5 - 0.35 * w


def cornflower(k):
    k.whorl(12, 6, 44, 0.16, ("#3C4C8E", "#54689F", "#7285BC"), 0, 0.2, belly=0.5)
    for ring, (n, r0, L, z, ph) in enumerate(((10, 22, 88, 2, 0.0), (8, 14, 70, 9, 0.3))):
        for i in range(n):
            a = ph + i / n * TAU + k.r.normal(0, 0.05)
            x, y = np.cos(a) * r0, np.sin(a) * r0
            zz = z + (i % 2) * 2
            for q, off in enumerate((-0.44, 0.44, -0.22, 0.22, 0.0)):       # a trumpet that opens into five points
                k.petal(x, y, a + off * 0.72, L * (1 - 0.10 * abs(off) * 2) * np.exp(k.r.normal(0, 0.03)), 0.125, ("#3148A8", "#4F70E2", "#8FB0FF"), zz + q * 0.25, belly=0.68, blunt=0.75, bend=off * 0.5, streak=0.10, rib=-0.05)
    for i in range(30):
        a, q = i * GOLD, 9 + 23 * np.sqrt((i + 0.5) / 30)
        k.arc(np.cos(a) * 4, np.sin(a) * 4, a, q, k.r.normal(0, 0.5), 2.0, 1.5, "#4A2E86", "#7A4FC0", 16 + (1 - q / 32) * 5)
        k.dot(np.cos(a) * (q + 3), np.sin(a) * (q + 3), 2.7, "#E7C3F5", "#8C5BCB", 22 + k.r.random())


def tulip(k):
    k.stick([(0, 113), (3, 84), (0, 44)], 5.2, 4.6, "#6E9A4A", "#93B765", 0)
    k.petal(4, 113, UP + 0.50, 112, 0.135, ("#55803C", "#7BA552", "#A9CB78"), 1, belly=0.45, bend=0.42, cup=0.8, rib=0.05, streak=0.12)
    back = ("#A8324A", "#CF4A54", "#EE8272")
    c = ("#F0B65A", "#EC5A5E", "#FF9A86")
    k.petal(-13, 52, UP - 0.16, 150, 0.23, back, 3, belly=0.46, blunt=0.62, bend=0.30, tone=-0.05)
    k.petal(13, 52, UP + 0.16, 150, 0.23, back, 3.4, belly=0.46, blunt=0.62, bend=-0.30, tone=-0.03)
    k.petal(0, 52, UP, 146, 0.24, back, 4, belly=0.5, blunt=0.6, tone=-0.07)
    k.petal(-15, 56, UP - 0.32, 156, 0.265, c, 8, belly=0.40, blunt=0.62, bend=0.62, cup=-1.0, streak=0.16, pleat=0.5, npleat=2)
    k.petal(15, 56, UP + 0.32, 154, 0.265, c, 9, belly=0.40, blunt=0.62, bend=-0.62, cup=-1.0, streak=0.16, pleat=0.5, npleat=2)
    k.petal(0, 60, UP + 0.02, 140, 0.30, c, 14, belly=0.42, blunt=0.60, cup=-1.0, streak=0.16, rib=0.06, pleat=0.5, npleat=2, tone=0.02)


def wild_rose(k):
    k.whorl(5, 4, 107, 0.060, GREEN, 0, 0.30, belly=0.4)
    k.whorl(5, 3, 103, 0.49, ("#FFF3E2", "#F9C3D0", "#EE8CAB"), 3, -np.pi / 2, jit=0.03, dz=2.0, belly=0.68, blunt=0.40, notch=0.11, cup=0.9, streak=0.10, edge=0.05, pleat=0.6, npleat=3)
    for i in range(44):
        a, q = i * GOLD, 15 + 21 * k.r.random()
        k.stick([(np.cos(a) * 5, np.sin(a) * 5), (np.cos(a) * q, np.sin(a) * q)], 0.95, 0.8, "#F0D27A", "#E9C25C", 11)
        k.dot(np.cos(a) * q, np.sin(a) * q, 2.9, "#FFDF6E", "#CF8F20", 12 + k.r.random())
    seeds(k, 18, 9, 13, "#DCDF8A", "#C3CC68", "#A8B650", 3.2, dome=4)


def dandelion(k):
    k.dot(0, 0, 86, "#A9ABA6", "#C2C4C0", -120)
    k.dot(0, 0, 15, "#B9975F", "#7C6240", -40)
    for i in range(120):
        a, q = i * GOLD, 84 * np.sqrt((i + 0.5) / 120)
        k.stick([(np.cos(a) * 10, np.sin(a) * 10), (np.cos(a) * max(q, 13), np.sin(a) * max(q, 13))], 0.9, 0.7, "#8F8468", "#DAD6C8", -28 + (1 - q / 84) * 4)
    for layer, (n, R, z0, c0, c1) in enumerate(((46, 92, -20, "#B4BAC0", "#DDE2E6"), (44, 90, 4, "#E6E4DA", "#FFFFFF"))):
        for i in range(n):
            q = np.sqrt((i + 0.5) / n)
            a = i * GOLD + 1.9 * layer
            x, y = np.cos(a) * q * R, np.sin(a) * q * R
            near = np.sqrt(max(1 - q * q, 0.0))
            z = z0 + 14 * near
            sun = -0.045 * (y / R + 0.3 * x / R) - 0.03 * (1 - near)        # the ball is lighter towards the sky
            lo, hi = shift(hx(c0), dl=sun), shift(hx(c1), dl=sun)
            m, rad, ph = 17, 29 * (1 - 0.16 * q), k.r.random() * TAU
            for j in range(m):
                th = ph + j / m * TAU
                ex, ey = np.cos(th) * rad, np.sin(th) * rad
                along = ex * np.cos(a) + ey * np.sin(a)
                sq = along * (1 - max(near, 0.26)) - 9 * q
                k.stick([(x, y), (x + ex - np.cos(a) * sq, y + ey - np.sin(a) * sq)], 1.0, 0.55, lo, hi, z + 2.5 * k.r.random())
            if layer:
                k.dot(x, y, 2.6, "#CDB98C", "#8E7748", z + 4)


def snowdrop(k):
    p = np.array([(-46, 113), (-50, 60), (-46, 0), (-34, -56), (-8, -96), (18, -96), (28, -78)], float)
    k.stick(p, 4.6, 2.6, "#6F9A54", "#8DB56C", 0)
    k.petal(-30, -66, UP + 0.70, 60, 0.10, ("#86A86A", "#A9C48A", "#D2DFB6"), 1, belly=0.5, bend=0.5, rib=0.05)
    k.petal(-52, 113, UP + 0.24, 170, 0.055, ("#4F7D47", "#6E9C5E", "#93BB7C"), -1, belly=0.45, bend=0.32, rib=0.06)
    k.petal(-40, 113, UP - 0.16, 120, 0.070, ("#4F7D47", "#6E9C5E", "#93BB7C"), -2, belly=0.45, bend=-0.25, rib=0.06)
    x, y = 28, -54
    inner = ("#E9F0E0", "#F6F9F0", "#FFFFFF")
    for off in (-0.16, 0.16, 0.0):
        k.petal(x + off * 40, y + 10, np.pi / 2 + off, 82, 0.27, inner, 6 + (off == 0), belly=0.62, blunt=0.5, notch=0.10, tone=-0.03)
        k.petal(x + off * 40 + off * 62, y + 62, np.pi / 2 + off, 24, 0.42, ("#8DB85E", "#7DAA52", "#A8C97E"), 7.5 + (off == 0), belly=0.5, notch=0.42)
    outer = ("#DDE6E6", "#F7FAFC", "#FFFFFF")
    k.petal(x - 5, y, np.pi / 2 + 0.52, 132, 0.225, outer, 10, belly=0.60, blunt=0.60, bend=-0.42, cup=-1.0, streak=0.08)
    k.petal(x + 5, y, np.pi / 2 - 0.52, 132, 0.225, outer, 11, belly=0.60, blunt=0.60, bend=0.42, cup=-1.0, streak=0.08)
    k.petal(x - 4, y - 2, np.pi / 2 + 0.05, 88, 0.250, outer, 14, belly=0.60, blunt=0.60, cup=-1.0, streak=0.08, tone=0.01)
    k.petal(x, y - 26, np.pi / 2, 34, 0.40, ("#5E8E48", "#7DAF5C", "#9CC878"), 20, belly=0.55, blunt=0.5, cup=-1.2)


def cosmos(k):
    c = ("#B0508E", "#E88FC2", "#F9BEDD")
    k.whorl(8, 10, 102, 0.275, c, 0, 0.12, jit=0.03, dz=2.6, belly=0.70, blunt=0.42, cut=0.94, teeth=0.045, cup=0.5, pleat=2.0, npleat=3, streak=0.12)
    seeds(k, 60, 20, 10, "#F9C93A", "#F0A928", "#B8651E", 3.6, dome=7)
    for i in range(16):
        a = i / 16 * TAU
        k.dot(np.cos(a) * 21, np.sin(a) * 21, 3.0, "#FFE07A", "#D98E22", 13)


def anemone(k):
    c = ("#EDE9FF", "#7F6FDA", "#A79BF2")
    k.whorl(6, 6, 106, 0.40, ("#D9D2F8", "#6657BE", "#8C7FDE"), 0, 0.2, jit=0.03, belly=0.62, blunt=0.46, cup=0.8, streak=0.14)
    k.whorl(6, 5, 96, 0.38, c, 5, 0.2 + TAU / 12, jit=0.04, belly=0.62, blunt=0.46, cup=0.8, streak=0.14)
    for i in range(54):
        a, q = i * GOLD, 21 + 13 * k.r.random()
        k.stick([(np.cos(a) * 10, np.sin(a) * 10), (np.cos(a) * q, np.sin(a) * q)], 0.9, 0.8, "#2C2850", "#3A3468", 12)
        k.dot(np.cos(a) * q, np.sin(a) * q, 2.8, "#6C66A8", "#262148", 13 + k.r.random())
    seeds(k, 40, 14, 15, "#5B5490", "#3B3568", "#241F48", 3.6, dome=6)


def clover(k):
    for a in (0.55, np.pi - 0.55, np.pi / 2):                             # one three-part leaf below the head
        x, y = np.cos(a) * 8, 62 + np.sin(a) * 6
        k.petal(x, y, a, 60 if a != np.pi / 2 else 47, 0.40, ("#4E8040", "#74A954", "#93C46C"), 0, belly=0.60, blunt=0.55, notch=0.07, rib=0.09, cup=0.7)
        k.petal(x + np.cos(a) * 24, y + np.sin(a) * 24, a, 26, 0.52, ("#A9CF88", "#B9DB98", "#A9CF88"), 0.6, belly=0.62, notch=0.42, tone=0.0)
    k.stick([(0, 113), (0, 40)], 3.6, 3.6, "#6A9A4C", "#8DB865", 1)
    cx, cy = 0, -26
    k.whorl(9, 12, 60, 0.13, ("#8FA86A", "#A9BF80", "#C3D29A"), 2, 0.1, cx=cx, cy=cy + 6, belly=0.5)
    for ring, (n, r0, L, z) in enumerate(((22, 24, 58, 4), (20, 17, 54, 10), (17, 11, 47, 16), (13, 6, 38, 22), (9, 2, 27, 28))):
        for i in range(n):
            a = (i + 0.5 * (ring % 2)) / n * TAU + k.r.normal(0, 0.05)
            low = 0.5 + 0.5 * np.sin(a)                                    # the lower side lies in shade
            col = (("#F6E3EE", "#DD8FC6", "#C462AC"), ("#FAECF4", "#E7A5D2", "#D27FBE"), ("#F0D3E6", "#D283BD", "#B9569F"))[(i + ring) % 3]
            k.petal(cx + np.cos(a) * r0, cy + np.sin(a) * r0 * 0.92 - ring * 1.6, a, L * np.exp(k.r.normal(0, 0.05)), 0.165, col, z + (i % 2) * 1.6 + k.r.random() * 0.4, belly=0.66, blunt=0.55, cup=-1.0,
                    tone=k.r.normal(0, 0.02) + 0.03 - 0.05 * low, rib=0.05, bend=k.r.normal(0, 0.12))


def heather(k):
    paths = []
    for x0, y0, a, L, bd in ((0, 113, UP + 0.02, 224, -0.10), (0, 70, UP - 0.55, 158, 0.42), (2, 52, UP + 0.52, 148, -0.40)):
        p = arc_spines(x0, y0, a, L, bd, 25)[0]
        k.stick(p, 2.6, 1.4, "#7A6A50", "#8C8A62", 2)
        paths.append((p, L))
    for p, L in paths:
        n = int(L / 6.2)
        for i in range(n):
            s = 0.24 + 0.75 * i / n
            j = s * 24
            q = p[int(j)] + (p[min(int(j) + 1, 24)] - p[int(j)]) * (j - int(j))
            d = p[min(int(j) + 1, 24)] - p[int(j)]
            h = np.arctan2(d[1], d[0])
            sd = (1, -1, 0.15, -0.15)[i % 4]
            big = 1 - 0.45 * max(0, (s - 0.6) / 0.4)
            if i % 3 == 0:
                k.petal(q[0], q[1], h + sd * 0.7, 17 * big, 0.12, ("#5E7F48", "#7FA25C", "#A3C078"), 3 + s * 4, belly=0.5)
            col = (("#9C3F86", "#C866AE", "#EBA3D4"), ("#AC4E94", "#D77DBE", "#F4BBE0"), ("#8A3778", "#B4569C", "#DB8CC4"))[i % 3]
            a = h + sd * 1.55 + 0.35 * np.sign(sd)
            z = 6 + s * 6 + (3 if abs(sd) < 0.5 else 0)
            x, y = q[0] + np.cos(a) * 3, q[1] + np.sin(a) * 3
            for off, dz in ((-0.34, 0), (0.34, 0.1), (0.0, 0.5)):
                k.petal(x, y, a + off, 20 * big, 0.30, col, z + dz, belly=0.52, blunt=0.55, cup=-1.0, tone=k.r.normal(0, 0.02) - 0.05 * (off != 0))


def sunflower(k):
    k.whorl(18, 38, 74, 0.160, ("#C27A12", "#E9A51C", "#F7C93A"), 0, 0.1, jit=0.05, belly=0.46, blunt=0.75, cup=0.7, pleat=1.0, npleat=1, rib=-0.05)
    k.whorl(18, 36, 71, 0.165, ("#D98A14", "#F9BE28", "#FFE05A"), 5, 0.27, jit=0.05, belly=0.46, blunt=0.75, cup=0.7, pleat=1.0, npleat=1, rib=-0.05)
    k.dot(0, 0, 49, "#5B3A20", "#4A2E1A", -30)
    seeds(k, 190, 45, 11, "#8E8A3C", "#53331C", "#A5702C", 3.5, dome=5)


def violet(k):
    c = ("#EFE7FF", "#7A55C4", "#9C7CE0")
    lines = "#3D2272"
    k.petal(-6, -8, UP - 0.48, 98, 0.39, ("#6243AC", "#6A48B8", "#8C6BD6"), 0, belly=0.62, blunt=0.45, cup=0.7, streak=0.14)
    k.petal(6, -8, UP + 0.48, 98, 0.39, ("#6243AC", "#6F4DBE", "#9272DA"), 1.2, belly=0.62, blunt=0.45, cup=0.7, streak=0.14)
    k.petal(-6, 0, np.pi - 0.16, 98, 0.35, c, 5, belly=0.62, blunt=0.45, cup=0.8, streak=0.14)
    k.petal(6, 0, 0.16, 98, 0.35, c, 5.6, belly=0.62, blunt=0.45, cup=0.8, streak=0.14)
    k.petal(0, 2, np.pi / 2, 106, 0.43, ("#FFF6DA", "#8A66D2", "#B094EC"), 10, belly=0.64, blunt=0.42, notch=0.05, cup=0.8, streak=0.12)
    for a, L in ((np.pi / 2, 54), (np.pi / 2 - 0.24, 50), (np.pi / 2 + 0.24, 50), (np.pi / 2 - 0.46, 40), (np.pi / 2 + 0.46, 40)):
        k.arc(np.cos(a) * 9, 4 + np.sin(a) * 9, a, L, (a - np.pi / 2) * 0.5, 1.5, 0.5, lines, "#6A48B0", 14)
    for sd in (-1, 1):
        for q in (-0.16, 0.06):
            a = (0.16 if sd > 0 else np.pi - 0.16) + q
            k.arc(np.cos(a) * 14, np.sin(a) * 14, a, 34, 0.0, 1.3, 0.5, lines, "#6A48B0", 13)
    k.petal(0, -6, np.pi / 2, 20, 0.36, ("#F59A1E", "#FFC23C", "#FFE27A"), 18, belly=0.5)
    k.dot(0, 0, 5, "#FFE9A0", "#E9A53A", 20)


def flowers_atlas(ss=3):
    canvas(1024, ss=ss, tile=False)
    k = Kit()
    for i, f in enumerate((daisy, poppy, bluebell, buttercup, lavender, cornflower, tulip, wild_rose, dandelion, snowdrop, cosmos, anemone, clover, heather, sunflower, violet)):
        k.cell(i)
        f(k)
    k.draw()


BUILD = {"flowers_atlas": flowers_atlas}
PREVIEW = {"flowers_atlas": lambda name, pv: pv.over(name, tint=None)}
