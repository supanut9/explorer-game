"""Pictures on the walls of the village homes.

drawings_kid    eight wax-crayon drawings by Pip, 4 x 2 fields: every line is a crayon that runs along a shaky curve and only
                leaves its colour on the raised grain of the paper
paintings_ines  oil paintings of the island by Ines, made from pictures of the game in tools/art/textures/ines (see INES below)
"""
import math
import os
from concurrent.futures import ProcessPoolExecutor
from contextlib import contextmanager

import numpy as np
from PIL import Image
from scipy.ndimage import gaussian_filter, map_coordinates
from scipy.special import erf

import swtex as T
from swtex import F, TAU, lerp, sat, smooth

GROUP = "Materials"
HERE = os.path.dirname(os.path.abspath(__file__))


def rgb(h):
    h = h.lstrip("#")
    return np.array([int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)], F)


# ------------------------------------------------------------------ wax crayons
WAX = {k: rgb(v) for k, v in dict(
    blue="#2F86C9", deep="#2B4C98", sky="#7DBBE6", teal="#17958E", green="#3C9C48", lime="#86BE3B", yellow="#F6C11F", orange="#EE8425",
    red="#DC4134", coral="#E8694A", pink="#EE86A8", purple="#7A52A3", brown="#85552F", tan="#C99A62", black="#2B2730", grey="#8D8C9A",
    white="#FFFDF6", skin="#F2B98C", dark="#7A4A30", navy="#22355F").items()}
SIDE = 512


def path(pts, closed=False, per=12):
    """Smooth curve through the points."""
    p = np.asarray(pts, float)
    p = np.vstack([p[-1], p, p[0], p[1]]) if closed else np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    t = np.linspace(0, 1, per, endpoint=False)[:, None]
    out = [0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3) for a, b, c, d in zip(p, p[1:], p[2:], p[3:])]
    return np.vstack(out + [p[-2][None]])


class Page:
    """One sheet of paper. Places are 0..1 across the sheet, y down. Widths are pixels of the finished field (512 wide)."""

    def __init__(self, name, paper, ss=2, dark=False):
        self.r, self.ss, self.n, self.dark = T.rng("page", name), ss, SIDE * ss, dark
        r, n, k = self.r, self.n, ss
        g = lambda s: (lambda a: a / a.std())(gaussian_filter(r.standard_normal((n, n)).astype(F), s * k))
        fibre = (lambda a: a / a.std())(gaussian_filter(r.standard_normal((n, n)).astype(F), (0.5 * k, 2.4 * k)))
        self.grain = 0.66 * g(0.52) + 0.52 * g(1.0) + 0.30 * fibre
        self.tooth = (0.5 * (1 + erf(self.grain / self.grain.std() / math.sqrt(2)))).astype(F)
        # crumpled once and smoothed out again: flat facets that meet in creases
        m = 34
        q = r.uniform(-0.1, 1.1, (m, 2)) * n
        tilt, lift = r.normal(0, 1, (m, 2)), r.normal(0, 0.05 * n, m)
        y, x = np.mgrid[0:n, 0:n].astype(F)
        wx, wy = x + 14 * k * g(26), y + 14 * k * g(26)
        planes = np.stack([(wx - a) * s + (wy - b) * t + h for (a, b), (s, t), h in zip(q, tilt * 0.16, lift)])
        near = np.stack([(wx - a) ** 2 + (wy - b) ** 2 for a, b in q])
        order = np.argsort(near, 0)[:3]
        d = np.sqrt(np.take_along_axis(near, order, 0))
        v = np.take_along_axis(planes, order, 0)
        w = np.exp(-(d - d[0]) / (0.012 * n))
        self.fold = ((v * w).sum(0) / w.sum(0)).astype(F)
        self.fold -= gaussian_filter(self.fold, 0.10 * n)
        crease = np.exp(-(d[1] - d[0]) / (0.0035 * n)) * sat(0.4 + 0.5 * g(30))
        c = rgb(paper)
        tone = 1 + 0.014 * g(40) + 0.010 * self.grain + 0.02 * np.tanh(fibre * 0.5)
        edge = np.minimum(np.minimum(x, n - 1 - x), np.minimum(y, n - 1 - y)) / n
        tone = tone - 0.05 * np.exp(-edge / 0.012) - crease * (0.055 if not dark else -0.10)
        self.rgb = c[None, None] * tone[..., None]
        self.wax = np.zeros((n, n), F)
        self.crease = crease.astype(F)
        self.M = (1.0, 0.0, 0.0)

    @contextmanager
    def frame(self, k=1.0, dx=0.0, dy=0.0):
        """Everything drawn inside is k times as large and moved."""
        old, self.M = self.M, (self.M[0] * k, self.M[1] + self.M[0] * dx, self.M[2] + self.M[0] * dy)
        try:
            yield self
        finally:
            self.M = old

    # -------------------------------------------------------------- one line
    def line(self, pts, col, w=8.0, press=0.78, shake=0.0035, taper=(0.10, 0.12), closed=False, straight=False, tint=0.03):
        """Draw along the points: uneven pressure, an uneven tip, wax only where the paper stands up."""
        r, k, n = self.r, self.ss, self.n
        p = np.asarray(pts, float) if straight or len(pts) < 3 else path(pts, closed)
        p = p * self.M[0] + np.array(self.M[1:])
        seg = np.hypot(*np.diff(p, axis=0).T)
        s = np.concatenate([[0], np.cumsum(seg)])
        if s[-1] < 1e-6:
            s = np.array([0, 1e-3] + list(s[2:]))
        half = w * k / 2 * r.uniform(0.9, 1.1)
        m = max(int(s[-1] * n / max(half * 0.34, 1)), 3)
        u = np.linspace(0, s[-1], m)
        q = np.stack([np.interp(u, s, p[:, 0]), np.interp(u, s, p[:, 1])], 1)

        def wander(step, amp):
            knots = max(int(s[-1] / step) + 3, 4)
            return np.interp(u, np.linspace(0, s[-1], knots), r.normal(0, amp, knots))
        q = (q + np.stack([wander(0.045, shake), wander(0.045, shake)], 1) + np.stack([wander(0.014, shake * 0.28), wander(0.014, shake * 0.28)], 1)) * n
        f = u / s[-1]
        pr = press * (1 + wander(0.07, 0.13)) * r.uniform(0.92, 1.06)
        pr = pr * (0.62 + 0.38 * np.minimum(1, f / max(taper[0], 1e-3))) * (0.50 + 0.50 * np.minimum(1, (1 - f) / max(taper[1], 1e-3)))
        d = np.gradient(q, axis=0)
        d /= np.maximum(np.hypot(d[:, 0], d[:, 1]), 1e-6)[:, None]
        R = int(math.ceil(half * 1.25)) + 1
        o = np.arange(-R, R + 1)
        ox, oy = (a.ravel() for a in np.meshgrid(o, o))
        keep = ox ** 2 + oy ** 2 <= (half * 1.25 + 0.7) ** 2
        ox, oy = ox[keep], oy[keep]
        cx, cy = np.floor(q[:, 0]).astype(int), np.floor(q[:, 1]).astype(int)
        dx, dy = (cx[:, None] + ox[None] + 0.5 - q[:, 0, None]) / half, (cy[:, None] + oy[None] + 0.5 - q[:, 1, None]) / half
        a = dx * d[:, 0, None] + dy * d[:, 1, None]
        t = -dx * d[:, 1, None] + dy * d[:, 0, None]
        tip = np.convolve(r.random(23), [0.25, 0.5, 0.25], "same")
        lane = np.clip((t + 1.3) * 8 + wander(0.12, 0.8)[:, None], 0, 21.9)
        prof = np.clip(1.16 - (t * t + a * a) ** 1.4, 0, 1)
        v = (pr[:, None] * prof * (1 - 0.42 * tip[lane.astype(int)])).astype(F)
        x0, x1, y0, y1 = max(cx.min() - R, 0), min(cx.max() + R + 1, n), max(cy.min() - R, 0), min(cy.max() + R + 1, n)
        if x1 <= x0 or y1 <= y0:
            return
        ix, iy = cx[:, None] + ox[None], cy[:, None] + oy[None]
        ok = (ix >= x0) & (ix < x1) & (iy >= y0) & (iy < y1) & (v > 0.02)
        buf = np.zeros((y1 - y0) * (x1 - x0), F)
        np.maximum.at(buf, ((iy - y0) * (x1 - x0) + ix - x0)[ok], v[ok])
        self._press(buf.reshape(y1 - y0, x1 - x0), (slice(y0, y1), slice(x0, x1)), col, tint)

    def _press(self, v, at, col, tint):
        tooth = self.tooth[at]
        cov = np.clip((v * 1.32 + tooth - 1) / 0.24, 0, 1) * np.clip(v / 0.12, 0, 1)
        c = np.clip((WAX[col] if isinstance(col, str) else col) + self.r.normal(0, tint, 3).astype(F) * 0.5 + self.r.normal(0, tint) * 0.5, 0, 1)
        under = self.rgb[at]
        mul = 0.05 if self.dark or c.min() > 0.86 else 0.30                       # white wax covers what lies below
        c = c[None, None] * (1 - 0.05 * (1 - tooth[..., None]))
        self.rgb[at] = under + (c * (1 - mul) + c * under * mul - under) * (cov * 0.94)[..., None]
        self.wax[at] = np.maximum(self.wax[at], cov * (0.35 + 0.65 * v))
        self.tooth[at] = np.minimum(1, tooth + cov * 0.10)

    # -------------------------------------------------------------- areas
    def fill(self, outline, col, ang=20.0, gap=6.6, w=9.0, press=0.60, loose=0.010, smoothed=True, chain=(4, 11)):
        """Fill a shape by going back and forth in one direction, a little over the line and with a few gaps."""
        r = self.r
        p = path(outline, True) if smoothed else np.vstack([outline, outline[:1]])
        a = math.radians(ang + r.normal(0, 2.5))
        c, s = math.cos(a), math.sin(a)
        x, y = p[:, 0] * c + p[:, 1] * s, -p[:, 0] * s + p[:, 1] * c
        rows, v = [], y.min() + gap / SIDE * 0.5
        while v < y.max():
            i = np.nonzero((y[:-1] - v) * (y[1:] - v) < 0)[0]
            cut = sorted(x[i] + (v - y[i]) / (y[i + 1] - y[i]) * (x[i + 1] - x[i]))
            rows.append((v, [(cut[j], cut[j + 1]) for j in range(0, len(cut) - 1, 2)]))
            v += gap / SIDE * r.uniform(0.72, 1.30)
        back = lambda u, v: (u * c - v * s, u * s + v * c)
        run, left, way = [], 0, 1

        def go():
            if len(run) > 1:
                self.line(np.array(run), col, w, press * r.uniform(0.88, 1.1), 0.0022, (0.03, 0.04), straight=True)
            run.clear()
        for v, spans in rows:
            for j, (u0, u1) in enumerate(spans):
                if u1 - u0 < 0.004:
                    continue
                e0, e1 = u0 + r.normal(0.001, loose), u1 + r.normal(-0.001, loose)
                if j:
                    self.line(np.array([back(e0, v), back(e1, v + 0.4 * gap / SIDE)]), col, w, press * r.uniform(0.85, 1.1), 0.0022, straight=True)
                    continue
                if left <= 0 or (run and math.hypot(run[-1][0] - back(e0 if way > 0 else e1, v)[0], run[-1][1] - back(e0 if way > 0 else e1, v)[1]) > 0.09):
                    go()
                    left = r.integers(*chain)
                ends = (e0, e1) if way > 0 else (e1, e0)
                run += [back(ends[0], v), back(ends[1], v + 0.45 * gap / SIDE)]
                way, left = -way, left - 1
        go()

    def ring(self, x, y, rx, ry=None, a0=None, over=0.5, drift=0.05, turns=1.0, m=22):
        """Points of a circle that does not quite meet itself."""
        r, ry = self.r, ry or rx
        a0 = r.uniform(0, TAU) if a0 is None else a0
        a = a0 + np.linspace(0, TAU * turns + over, m)
        k = 1 + drift * np.linspace(-0.5, 0.8, m) + r.normal(0, 0.016, m)
        return np.stack([x + np.cos(a) * rx * k, y + np.sin(a) * ry * k], 1)

    def disc(self, x, y, rx, ry=None, m=18):
        a = np.linspace(0, TAU, m, endpoint=False)
        return np.stack([x + np.cos(a) * rx, y + np.sin(a) * (ry or rx)], 1)

    def seg(self, a, b, col, w=8.0, press=0.8, over=0.012, bow=0.010):
        """A straight line as a child draws it: a bit bent and a bit too long."""
        a, b, r = np.array(a, float), np.array(b, float), self.r
        d = b - a
        L = math.hypot(*d) + 1e-6
        d /= L
        a, b = a - d * r.uniform(-0.2, 1) * over, b + d * r.uniform(-0.1, 1.2) * over
        mid = (a + b) / 2 + np.array([-d[1], d[0]]) * r.normal(0, bow)
        self.line([a, mid, b], col, w, press)

    def poly(self, pts, col, w=8.0, press=0.82, over=0.012):
        """Outline side by side, so the corners cross or stay open."""
        for a, b in zip(pts, list(pts[1:]) + [pts[0]]):
            self.seg(a, b, col, w, press, over)

    def dot(self, x, y, s, col, press=0.95):
        self.line(self.ring(x, y, s * 0.45, over=2.0, turns=1.3), col, max(s * SIDE * 0.9, 5), press, 0.001)

    # -------------------------------------------------------------- things children draw
    def smile(self, x, y, w, h, col="black", lw=7.0):
        self.line([(x - w, y - h * 0.5), (x - w * 0.45, y + h * 0.35), (x, y + h * 0.55), (x + w * 0.5, y + h * 0.3), (x + w, y - h * 0.6)], col, lw, 0.9)

    def sun(self, x, y, R, face=True, rays=13, a0=0.0, a1=TAU):
        self.fill(self.disc(x, y, R), "yellow", 35, 6, 10, 0.72)
        self.line(self.ring(x, y, R * 1.02), "orange", 8, 0.8)
        for i in range(rays):
            a = a0 + (a1 - a0) * (i + self.r.uniform(-0.2, 0.2)) / rays
            q = R * (1.28 + 0.05 * (i % 2)), R * (1.62 + 0.42 * (i % 2))
            self.seg((x + math.cos(a) * q[0], y + math.sin(a) * q[0]), (x + math.cos(a) * q[1], y + math.sin(a) * q[1]), "yellow" if i % 2 else "orange", 9, 0.85)
        if face:
            for s in (-1, 1):
                self.dot(x + s * R * 0.36, y - R * 0.18, R * 0.17, "black")
                self.fill(self.disc(x + s * R * 0.60, y + R * 0.20, R * 0.17), "coral", 10, 5, 7, 0.55)
            self.smile(x, y + R * 0.32, R * 0.46, R * 0.42, "red", 8)

    def flower(self, x, y0, h, col, eye="yellow", s=0.034, leaf=True):
        self.line([(x, y0), (x + self.r.normal(0, 0.008), y0 - h * 0.5), (x, y0 - h)], "green", 8, 0.85)
        if leaf:
            for q in (-1, 1):
                self.line([(x, y0 - h * 0.35), (x + q * s * 0.9, y0 - h * 0.35 - s * 0.6), (x + q * s * 1.4, y0 - h * 0.35 - s * 0.2), (x, y0 - h * 0.30)], "green", 7, 0.8)
        for i in range(6):
            a = TAU * i / 6 + self.r.uniform(-0.15, 0.15)
            cx, cy = x + math.cos(a) * s, y0 - h + math.sin(a) * s
            self.line(self.ring(cx, cy, s * 0.42, over=1.5, turns=1.2, m=14), col, 9, 0.85, 0.001)
        self.dot(x, y0 - h, s * 0.62, eye)

    def grass(self, x0, x1, y, h=0.035, col="green", step=0.012, w=7.0):
        n = max(int((x1 - x0) / step), 3)
        x = np.linspace(x0, x1, n) + self.r.normal(0, step * 0.25, n)
        z = np.where(np.arange(n) % 2, y - h * self.r.uniform(0.6, 1.25, n), y + self.r.normal(0, 0.004, n))
        for i in range(0, n - 1, 14):
            self.line(np.stack([x, z], 1)[i:i + 16], col, w, 0.8, 0.0015, straight=True)

    def loops(self, x, y, rx, ry, n, s, col, w=8.0, press=0.8, a0=0.0):
        """Outline of a cloud or a fleece: one long line that curls round and round."""
        t = np.linspace(0, 1, n * 12)
        a, b = a0 + t * TAU * 1.02, t * n * TAU
        self.line(np.stack([x + np.cos(a) * rx + np.cos(b) * s, y + np.sin(a) * ry + np.sin(b) * s], 1), col, w, press, 0.0025)

    def heart(self, x, y, s, col="red"):
        p = [(x, y + s), (x - s * 0.95, y - s * 0.05), (x - s * 0.55, y - s * 0.75), (x, y - s * 0.30), (x + s * 0.55, y - s * 0.78), (x + s * 0.98, y - s * 0.05)]
        self.fill(p, col, 30, 5, 8, 0.8)
        self.line(p + [p[0]], col, 7, 0.9)

    def house(self, x0, x1, y1, h, roof, door, wall=None, peak=0.16, smoke=True, side=1):
        """Front with a pointed roof, a door that is too small and a window with a cross."""
        y0, w = y1 - h, x1 - x0
        if wall:
            self.fill([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], wall, 88, 7.5, 9, 0.42, smoothed=False)
        if smoke:
            cx = (x0 + x1) / 2 + side * w * 0.27
            self.fill([(cx - 0.016, y0 - peak * 0.86), (cx + 0.016, y0 - peak * 0.86), (cx + 0.016, y0 - peak * 0.3), (cx - 0.016, y0 - peak * 0.3)], "brown", 90, 5, 8, 0.8, 0.004, False)
            t = np.linspace(0, 1, 46)
            self.line(np.stack([cx + side * t * 0.075 + np.sin(t * 21) * (0.010 + 0.022 * t), y0 - peak * 0.95 - t * 0.17 + np.cos(t * 21) * (0.010 + 0.020 * t)], 1), "grey", 7, 0.75)
        top = [(x0 - w * 0.14, y0 + 0.004), ((x0 + x1) / 2, y0 - peak), (x1 + w * 0.14, y0 + 0.004)]
        self.fill(top, roof, 8 * side, 6, 10, 0.78, smoothed=False)
        self.poly(top, "brown" if roof != "brown" else "black", 8)
        self.poly([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], "brown", 8)
        dw, dh = w * 0.25, h * 0.52
        dx = x0 + w * (0.20 if side > 0 else 0.55)
        d = [(dx, y1), (dx, y1 - dh * 0.8), (dx + dw / 2, y1 - dh), (dx + dw, y1 - dh * 0.8), (dx + dw, y1)]
        self.fill(d, door, 84, 5, 8, 0.75, 0.004, False)
        self.line(d, "brown", 7, 0.85)
        self.dot(dx + dw * 0.75, y1 - dh * 0.42, 0.012, "yellow")
        q = w * 0.34
        wx, wy = x0 + w * (0.55 if side > 0 else 0.10), y0 + h * 0.17
        self.fill([(wx, wy), (wx + q, wy), (wx + q, wy + q), (wx, wy + q)], "yellow", 40, 5, 8, 0.72, 0.004, False)
        self.poly([(wx, wy), (wx + q, wy), (wx + q, wy + q), (wx, wy + q)], "deep", 6, 0.8, 0.005)
        self.seg((wx + q / 2, wy), (wx + q / 2, wy + q), "deep", 5, 0.8, 0.004, 0.003)
        self.seg((wx, wy + q / 2), (wx + q, wy + q / 2), "deep", 5, 0.8, 0.004, 0.003)

    def face(self, x, y, R, skin="skin", mouth="red", happy=1.0, eyes="black", look=0.0):
        self.fill(self.disc(x, y, R, R * 1.04), skin, 25, 5.0, 9, 0.80, 0.004)
        self.line(self.ring(x, y, R, R * 1.05), "brown" if skin != "dark" else "black", 7, 0.85)
        for s in (-1, 1):
            self.dot(x + (s * 0.36 + look) * R, y - R * 0.05, max(R * 0.20, 0.0125), eyes, 1.0)
        self.smile(x + look * R, y + R * 0.42, R * 0.50, R * 0.42 * happy, mouth, 6.0)

    def hand(self, x, y, a, s=0.02, col="skin"):
        for i in range(-2, 3):
            q = a + i * 0.42
            self.seg((x, y), (x + math.cos(q) * s, y + math.sin(q) * s), col, 6, 0.9, 0.003, 0.001)


# ------------------------------------------------------------------ the eight drawings
def whale(p):
    """Very big and very happy, with a tree, a house and somebody who waves on its back."""
    p.sun(0.055, 0.045, 0.105, False, 9, 0.15, 1.45)
    top = [(0.05, 0.50), (0.075, 0.36), (0.19, 0.265), (0.37, 0.235), (0.55, 0.265), (0.70, 0.345), (0.80, 0.355)]
    tail = [(0.845, 0.255), (0.93, 0.205), (0.935, 0.300), (0.985, 0.385), (0.895, 0.405)]
    under = [(0.83, 0.455), (0.70, 0.590), (0.50, 0.700), (0.28, 0.715), (0.115, 0.640)]
    body = top + tail + under
    p.fill([(0.06, 0.52), (0.24, 0.57), (0.44, 0.545), (0.62, 0.56), (0.70, 0.575), (0.50, 0.695), (0.28, 0.71), (0.115, 0.635)], "sky", -8, 8.5, 9, 0.34)
    p.fill(top + tail + [(0.83, 0.455), (0.72, 0.565), (0.45, 0.535), (0.24, 0.560), (0.055, 0.505)], "blue", -24, 6.0, 10, 0.74, 0.012)
    p.line(body + [body[0], body[1]], "deep", 10, 0.90)
    for i in range(6):
        x = 0.17 + i * 0.075
        p.line([(x, 0.625 + 0.012 * math.sin(i)), (x + 0.10, 0.655), (x + 0.20, 0.635 - i * 0.006)] if i < 3 else [(x - 0.05, 0.595), (x + 0.06, 0.610), (x + 0.13, 0.575)], "deep", 6, 0.72)
    grin = [(0.075, 0.470), (0.17, 0.520), (0.29, 0.525), (0.425, 0.445), (0.375, 0.575), (0.25, 0.640), (0.13, 0.590)]
    p.fill(grin, "red", 15, 5.5, 10, 0.86, 0.006)
    p.line(grin + [grin[0]], "black", 8, 0.9)
    for x, y in ((0.205, 0.526), (0.262, 0.532)):
        p.fill([(x, y), (x + 0.036, y), (x + 0.034, y + 0.036), (x + 0.004, y + 0.036)], "white", 90, 4, 9, 0.98, 0.002, False)
        p.poly([(x, y), (x + 0.036, y), (x + 0.034, y + 0.036), (x + 0.004, y + 0.036)], "black", 4, 0.8, 0.003)
    for x, y, R in ((0.180, 0.385, 0.047), (0.325, 0.370, 0.056)):
        p.fill(p.disc(x, y, R), "white", 20, 4.5, 10, 0.98, 0.003)
        p.line(p.ring(x, y, R), "black", 7, 0.9)
        p.dot(x + 0.008, y + 0.010, R * 0.95, "black")
        p.dot(x + 0.018, y - 0.006, 0.013, "white", 1.0)
        for a in (-2.3, -1.75, -1.2):
            p.seg((x + math.cos(a) * R * 1.15, y + math.sin(a) * R * 1.15), (x + math.cos(a) * R * 1.75, y + math.sin(a) * R * 1.75), "black", 6)
    p.fill(p.disc(0.475, 0.455, 0.040, 0.032), "pink", 10, 5, 9, 0.75)
    p.line([(0.52, 0.60), (0.60, 0.74), (0.70, 0.80), (0.72, 0.73), (0.64, 0.58)], "deep", 9, 0.9)
    p.fill([(0.53, 0.60), (0.60, 0.73), (0.69, 0.785), (0.71, 0.72), (0.63, 0.59)], "blue", -50, 6, 9, 0.70)
    # the garden on its back
    p.fill([(0.20, 0.262), (0.37, 0.228), (0.56, 0.262), (0.72, 0.345), (0.66, 0.350), (0.50, 0.290), (0.36, 0.262), (0.24, 0.288)], "green", 40, 5, 9, 0.80)
    for x0, x1, y0, y1 in ((0.20, 0.36, 0.262, 0.232), (0.36, 0.55, 0.232, 0.262), (0.55, 0.72, 0.262, 0.345)):
        n = 15
        x = np.linspace(x0, x1, n)
        y = np.linspace(y0, y1, n) - np.where(np.arange(n) % 2, 0.030, 0.0) * p.r.uniform(0.7, 1.3, n)
        p.line(np.stack([x, y], 1), "green", 7, 0.85, 0.001, straight=True)
    p.seg((0.545, 0.262), (0.548, 0.160), "brown", 12, 0.9)
    p.line(p.ring(0.550, 0.105, 0.055, 0.050, turns=3.2, drift=-0.75, m=60), "lime", 11, 0.85)
    p.line(p.ring(0.550, 0.105, 0.062, 0.056), "green", 8, 0.85)
    for x, y in ((0.525, 0.090), (0.575, 0.112), (0.553, 0.075)):
        p.dot(x, y, 0.013, "red")
    p.house(0.635, 0.705, 0.315, 0.060, "red", "teal", peak=0.055, smoke=False)
    p.face(0.425, 0.128, 0.026)
    p.seg((0.425, 0.158), (0.425, 0.205), "coral", 9)
    for a, b in (((0.425, 0.175), (0.392, 0.140)), ((0.425, 0.175), (0.462, 0.150)), ((0.425, 0.205), (0.410, 0.232)), ((0.425, 0.205), (0.440, 0.233))):
        p.seg(a, b, "coral" if a[1] < 0.2 else "brown", 7)
    # it blows hearts
    for s in (-1, 0, 1):
        p.line([(0.285, 0.235), (0.285 + s * 0.022, 0.155), (0.285 + s * 0.062, 0.095 + 0.03 * abs(s)), (0.285 + s * 0.095, 0.135 + 0.02 * abs(s))], "sky", 8, 0.8)
    for x, y in ((0.18, 0.18), (0.205, 0.115), (0.375, 0.095)):
        p.line([(x, y), (x + 0.004, y + 0.018)], "blue", 9, 0.8)
    p.heart(0.270, 0.060, 0.030)
    p.heart(0.345, 0.040, 0.020, "pink")
    # far below: the village
    p.fill([(-0.02, 0.905), (0.3, 0.885), (0.6, 0.90), (1.02, 0.88), (1.02, 1.02), (-0.02, 1.02)], "lime", 6, 7, 10, 0.62, smoothed=False)
    p.grass(0.0, 1.0, 0.905, 0.026)
    for x, c, d in ((0.10, "red", "teal"), (0.22, "teal", "coral"), (0.82, "red", "blue")):
        p.house(x, x + 0.062, 0.915, 0.055, c, d, peak=0.05, smoke=False)
    for x in (0.38, 0.47, 0.93):
        p.seg((x, 0.915), (x, 0.875), "brown", 7)
        p.dot(x, 0.855, 0.034, "green", 0.8)
    for x, c in ((0.335, "coral"), (0.60, "blue"), (0.645, "yellow")):
        p.dot(x, 0.862, 0.013, "skin")
        p.seg((x, 0.872), (x, 0.900), c, 7)
        for s in (-1, 1):
            p.seg((x, 0.880), (x + s * 0.017, 0.860), c, 4.5)


def village(p):
    """Three houses, flowers as tall as they are, and a sun that looks at them."""
    p.fill([(-0.02, -0.02), (1.02, -0.02), (1.02, 0.085), (0.5, 0.065), (-0.02, 0.095)], "sky", 3, 7, 11, 0.66, 0.014, False)
    p.sun(0.790, 0.250, 0.115)
    p.fill([(-0.02, 0.845), (0.25, 0.835), (0.55, 0.850), (1.02, 0.835), (1.02, 1.02), (-0.02, 1.02)], "lime", 4, 6.5, 11, 0.70, smoothed=False)
    p.fill([(0.150, 0.850), (0.200, 0.850), (0.30, 0.930), (0.44, 1.02), (0.30, 1.02), (0.205, 0.94)], "tan", 30, 6, 10, 0.70)
    p.house(0.090, 0.330, 0.850, 0.300, "red", "teal", "yellow", 0.215)
    p.house(0.430, 0.610, 0.840, 0.360, "teal", "coral", None, 0.150, side=-1)
    # the round house of the miller, with a hat of straw
    p.line([(0.735, 0.840), (0.725, 0.710), (0.745, 0.640)], "brown", 8)
    p.line([(0.925, 0.840), (0.940, 0.710), (0.915, 0.640)], "brown", 8)
    hat = [(0.690, 0.650), (0.740, 0.560), (0.830, 0.480), (0.925, 0.560), (0.972, 0.655), (0.830, 0.640)]
    p.fill(hat, "orange", 80, 6, 9, 0.66)
    p.fill(hat, "yellow", 62, 9, 9, 0.62)
    p.line(hat + [hat[0]], "brown", 8)
    d = [(0.800, 0.842), (0.798, 0.745), (0.832, 0.715), (0.866, 0.748), (0.866, 0.842)]
    p.fill(d, "coral", 85, 5, 8, 0.8, 0.004)
    p.line(d, "brown", 7)
    p.dot(0.848, 0.785, 0.013, "yellow")
    p.line([(0.735, 0.842), (0.83, 0.848), (0.925, 0.842)], "brown", 7)
    p.grass(0.0, 1.0, 0.855, 0.030)
    p.flower(0.045, 0.930, 0.330, "pink", s=0.036)
    p.flower(0.385, 0.945, 0.300, "red", s=0.038)
    p.flower(0.660, 0.935, 0.270, "purple", s=0.036)
    p.flower(0.955, 0.960, 0.200, "coral", s=0.032)
    p.flower(0.565, 0.965, 0.085, "white", s=0.022, leaf=False)
    p.flower(0.085, 0.985, 0.075, "yellow", "orange", 0.020, False)
    for x, y, s in ((0.42, 0.20, 0.050), (0.55, 0.155, 0.036), (0.345, 0.135, 0.030)):
        p.line([(x - s, y - s * 0.25), (x - s * 0.5, y - s * 0.62), (x, y), (x + s * 0.5, y - s * 0.66), (x + s, y - s * 0.22)], "black", 6.5, 0.85)
    p.loops(0.150, 0.190, 0.085, 0.038, 11, 0.022, "sky", 8, 0.72)


def runner(p):
    """Pip runs so fast that the dog cannot keep up."""
    p.fill([(-0.02, 0.845), (1.02, 0.835), (1.02, 1.02), (-0.02, 1.02)], "lime", 3, 7, 11, 0.64, smoothed=False)
    p.grass(0.0, 1.0, 0.850, 0.026)
    # wind of the run
    for y, x0, x1, c in ((0.300, 0.10, 0.44, "sky"), (0.360, 0.03, 0.42, "blue"), (0.425, 0.12, 0.46, "sky"), (0.495, 0.05, 0.40, "sky"), (0.245, 0.24, 0.47, "blue")):
        p.line([(x0, y + 0.010), ((x0 + x1) / 2, y - 0.008), (x1, y)], c, 7, 0.72, taper=(0.3, 0.1))
    # the dog: long as a sausage, tongue out
    with p.frame(0.94, -0.012, 0.047):
        dog = [(0.075, 0.655), (0.13, 0.610), (0.25, 0.605), (0.335, 0.622), (0.345, 0.690), (0.26, 0.722), (0.13, 0.720), (0.078, 0.700)]
        p.fill(dog, "orange", 12, 5.6, 10, 0.80)
        p.line(dog + [dog[0]], "brown", 8)
        for x, s in ((0.110, -1), (0.150, -0.45), (0.285, 0.55), (0.325, 1)):
            p.line([(x, 0.710), (x + s * 0.045, 0.765), (x + s * 0.085, 0.812), (x + s * 0.085 + 0.022, 0.815)], "brown", 9, 0.88)
        p.line([(0.080, 0.655), (0.040, 0.600), (0.045, 0.540), (0.018, 0.510)], "orange", 13, 0.9)
        p.fill(p.disc(0.388, 0.572, 0.062, 0.056), "orange", 20, 5, 10, 0.80, 0.004)
        p.fill(p.disc(0.428, 0.596, 0.030, 0.026), "white", 10, 4, 9, 0.98, 0.003)
        p.line(p.ring(0.388, 0.572, 0.064, 0.058), "brown", 8)
        p.line([(0.350, 0.530), (0.300, 0.512), (0.268, 0.545), (0.290, 0.580), (0.340, 0.560)], "brown", 12, 0.9)
        p.dot(0.398, 0.556, 0.017, "black")
        p.dot(0.452, 0.578, 0.022, "black")
        p.line([(0.400, 0.610), (0.425, 0.625), (0.445, 0.612)], "black", 6, 0.9)
        p.line([(0.422, 0.622), (0.418, 0.655), (0.402, 0.678)], "pink", 13, 0.95)
        p.fill([(0.330, 0.612), (0.372, 0.630), (0.342, 0.672)], "teal", 40, 5, 9, 0.85, 0.004, False)
        for x, y in ((0.470, 0.520), (0.452, 0.482), (0.500, 0.555)):
            p.line([(x, y), (x + 0.005, y + 0.022)], "blue", 8, 0.85)
    # dust
    for x, y, s in ((0.480, 0.795, 0.024), (0.425, 0.800, 0.018), (0.535, 0.812, 0.017)):
        p.line(p.ring(x, y, s, s * 0.9, turns=1.9, drift=-0.5, m=30), "tan", 7, 0.75)
    # Pip
    cx, cy, R = 0.725, 0.265, 0.108
    p.fill([(0.672, 0.385), (0.768, 0.382), (0.752, 0.535), (0.648, 0.540)], "white", 5, 5, 10, 0.95, 0.004, False)
    for i in range(4):
        y = 0.402 + i * 0.038
        p.seg((0.668 - i * 0.004, y), (0.768 - i * 0.003, y - 0.002), "red", 11, 0.92)
    p.poly([(0.672, 0.385), (0.768, 0.382), (0.752, 0.535), (0.648, 0.540)], "brown", 7)
    p.fill([(0.648, 0.535), (0.756, 0.530), (0.760, 0.600), (0.640, 0.605)], "deep", 80, 5, 9, 0.85, 0.005, False)
    for a in ([(0.655, 0.595), (0.628, 0.655), (0.575, 0.690), (0.548, 0.665)], [(0.740, 0.595), (0.815, 0.645), (0.830, 0.735), (0.870, 0.778)]):
        p.line(a, "deep", 15, 0.92)
    for x, y, s in ((0.534, 0.640, -1), (0.893, 0.788, 1)):
        p.fill(p.disc(x, y, 0.036 if s > 0 else 0.024, 0.021 if s > 0 else 0.034), "coral", 15, 5, 9, 0.9, 0.004)
        p.line(p.ring(x, y, 0.038 if s > 0 else 0.026, 0.023 if s > 0 else 0.036), "brown", 7)
    for a in ([(0.678, 0.415), (0.610, 0.455), (0.560, 0.415)], [(0.765, 0.410), (0.835, 0.440), (0.895, 0.385)]):
        p.line(a, "red", 12, 0.9)
    p.hand(0.556, 0.408, -2.0, 0.034)
    p.hand(0.900, 0.378, -0.9, 0.034)
    p.face(cx, cy, R, happy=1.6, look=0.10)
    p.fill([(cx - 0.030, cy + 0.030), (cx + 0.070, cy + 0.022), (cx + 0.030, cy + 0.078)], "red", 10, 5, 8, 0.85, 0.003)
    for i in range(9):                                                     # hair in the wind
        a = -2.95 + i * 0.27
        b = np.array([cx + math.cos(a) * R * 0.96, cy + math.sin(a) * R * 0.98])
        p.line([b, b + (-0.045 - 0.01 * (i % 3), -0.030 - 0.006 * i * (i < 5)), b + (-0.095 - 0.02 * (i % 2), -0.030)], "orange", 12, 0.92)
    for x, y in ((cx - 0.045, cy + 0.028), (cx + 0.085, cy + 0.020)):
        p.dot(x, y, 0.014, "coral", 0.6)
    p.loops(0.300, 0.110, 0.115, 0.045, 13, 0.026, "sky", 8, 0.74)
    star = [(0.925 + math.cos(-math.pi / 2 + TAU * i * 2 / 5) * 0.062, 0.125 + math.sin(-math.pi / 2 + TAU * i * 2 / 5) * 0.062) for i in range(5)]
    p.fill(p.disc(0.925, 0.125, 0.030), "yellow", 30, 5, 9, 0.8)
    p.poly(star, "yellow", 9, 0.95)


def lighthouse(p):
    """Night on dark blue paper."""
    lamp = (0.335, 0.235)
    for x1, y0, y1, s in ((1.03, 0.015, 0.455, 1), (-0.03, 0.150, 0.330, -1)):
        n = 15 if s > 0 else 7
        for i in range(n):
            y = lerp(y0, y1, (i + p.r.uniform(-0.25, 0.25)) / (n - 1))
            d = np.array([x1 - lamp[0], y - lamp[1]])
            a = lamp + d * p.r.uniform(0.09, 0.16)
            p.line([a, a * 0.5 + (lamp + d) * 0.5, lamp + d], "yellow", 12, p.r.uniform(0.52, 0.76), 0.002, (0.02, 0.5))
    p.fill([(0.18, 0.895), (0.24, 0.820), (0.34, 0.800), (0.45, 0.815), (0.53, 0.900), (0.36, 0.935)], "grey", 20, 6, 10, 0.78)
    tower = [(0.262, 0.330), (0.408, 0.330), (0.448, 0.830), (0.222, 0.830)]
    p.fill(tower, "white", 84, 5.6, 10, 0.92, 0.004, False)
    side = lambda t: (lerp(0.262, 0.222, t), lerp(0.408, 0.448, t), lerp(0.330, 0.830, t))
    for t in (0.10, 0.46, 0.82):
        (a, b, y0), (c, d, y1) = side(t), side(t + 0.17)
        p.fill([(a, y0), (b, y0), (d, y1), (c, y1)], "red", 4, 5, 10, 0.95, 0.007, False)
    p.poly(tower, "brown", 6, 0.8)
    p.fill([(0.280, 0.190), (0.392, 0.190), (0.392, 0.285), (0.280, 0.285)], "yellow", 88, 4.5, 10, 1.0, 0.003, False)
    p.dot(lamp[0], lamp[1], 0.050, "white", 1.0)
    for x in (0.280, 0.317, 0.355, 0.392):
        p.seg((x, 0.190), (x, 0.285), "coral", 6, 0.9, 0.004, 0.002)
    p.seg((0.225, 0.300), (0.447, 0.298), "orange", 11, 0.95)
    for i in range(6):
        x = 0.232 + i * 0.041
        p.seg((x, 0.300), (x, 0.262), "white", 5, 0.9, 0.003, 0.001)
    p.seg((0.225, 0.262), (0.447, 0.260), "white", 6, 0.9)
    p.fill([(0.245, 0.192), (0.336, 0.090), (0.428, 0.192)], "red", 12, 5, 10, 0.95, 0.005, False)
    p.dot(0.336, 0.075, 0.022, "yellow")
    for x, y in ((0.335, 0.480), (0.330, 0.655)):
        p.fill(p.disc(x, y, 0.022, 0.028), "yellow", 85, 4, 8, 1.0, 0.003)
        p.line(p.ring(x, y, 0.025, 0.031), "brown", 5, 0.85)
    d = [(0.300, 0.830), (0.300, 0.760), (0.332, 0.735), (0.364, 0.760), (0.364, 0.830)]
    p.fill(d, "teal", 85, 4.5, 8, 0.95, 0.003)
    p.line(d, "brown", 6)
    # the keeper with his cap
    p.face(0.505, 0.215, 0.030, "tan", happy=1.3)
    p.fill([(0.470, 0.190), (0.542, 0.190), (0.534, 0.158), (0.478, 0.158)], "blue", 5, 4, 8, 1.0, 0.003, False)
    p.seg((0.468, 0.193), (0.552, 0.193), "white", 6, 1.0)
    p.line([(0.505, 0.248), (0.503, 0.300)], "blue", 15, 1.0)
    p.seg((0.505, 0.262), (0.462, 0.232), "blue", 7, 1.0)
    p.seg((0.505, 0.262), (0.545, 0.292), "blue", 7, 1.0)
    p.seg((0.436, 0.300), (0.560, 0.303), "orange", 10, 0.95)
    # moon and stars
    a = np.linspace(-1.9, 1.25, 12)
    moon = np.vstack([np.stack([0.105 + np.cos(a) * 0.070, 0.085 + np.sin(a) * 0.070], 1), np.stack([0.080 + np.cos(a[::-1]) * 0.052, 0.082 + np.sin(a[::-1]) * 0.060], 1)])
    p.fill(moon, "white", 40, 4, 9, 0.98, 0.003)
    p.line(np.vstack([moon, moon[:1]]), "yellow", 6, 0.9)
    for x, y, s, c in ((0.215, 0.070, 0.022, "yellow"), (0.055, 0.260, 0.018, "white"), (0.130, 0.410, 0.024, "yellow"), (0.560, 0.055, 0.018, "white"), (0.075, 0.560, 0.018, "white"),
                       (0.640, 0.545, 0.024, "yellow"), (0.880, 0.560, 0.020, "white"), (0.770, 0.640, 0.016, "white"), (0.560, 0.660, 0.016, "yellow"), (0.955, 0.690, 0.016, "yellow")):
        for i in range(3):
            q = math.pi * i / 3 + 0.3
            p.seg((x - math.cos(q) * s, y - math.sin(q) * s), (x + math.cos(q) * s, y + math.sin(q) * s), c, 6, 0.95, 0.002, 0.001)
    # the sea and a boat that finds its way
    for j in range(5):
        y = 0.872 + j * 0.034
        t = np.linspace(0, 1, 90)
        x = -0.03 + t * 1.06
        p.line(np.stack([x + np.sin(t * 95 + j) * 0.012, y + np.cos(t * 95 + j) * 0.012 + 0.006 * np.sin(t * 9 + j)], 1), ("sky", "blue", "teal", "sky", "blue")[j], 8, 0.85, 0.002)
    hull = [(0.690, 0.790), (0.905, 0.780), (0.865, 0.858), (0.735, 0.862)]
    p.fill(hull, "orange", 6, 5, 10, 0.95, 0.004, False)
    p.poly(hull, "brown", 6, 0.9)
    p.seg((0.795, 0.785), (0.795, 0.610), "tan", 8, 0.95)
    p.fill([(0.808, 0.620), (0.808, 0.755), (0.895, 0.750)], "white", 78, 5, 9, 0.98, 0.004, False)
    p.fill([(0.782, 0.650), (0.782, 0.755), (0.725, 0.752)], "coral", 100, 5, 9, 0.95, 0.004, False)
    p.face(0.846, 0.742, 0.026, happy=1.4)


def seven(p):
    """Everybody of the village, hand in hand, under a rainbow."""
    for i, c in enumerate(("red", "orange", "yellow", "green", "blue", "purple")):
        R = 0.60 - i * 0.030
        a = np.linspace(math.pi * 1.075, math.pi * 1.925, 26)
        p.line(np.stack([0.5 + np.cos(a) * R * 0.84, 0.660 + np.sin(a) * R], 1), c, 15, 0.74, 0.004)
    p.sun(0.965, 0.030, 0.085, False, 8, 1.6, 3.3)
    p.fill([(-0.02, 0.885), (1.02, 0.880), (1.02, 1.02), (-0.02, 1.02)], "lime", 4, 7, 11, 0.66, smoothed=False)
    p.grass(0, 1, 0.890, 0.028)
    y0, R = 0.905, 0.051
    who = [("skin", 0.44), ("skin", 0.53), ("dark", 0.55), ("skin", 0.345), ("skin", 0.51), ("tan", 0.46), ("dark", 0.44)]
    X = [0.088 + i * 0.1373 for i in range(7)]
    neck = [y0 - h + 2 * R for _, h in who]
    hands = [(0.012, y0 - 0.20)] + [((a + b) / 2, max(na, nb) + 0.105) for a, b, na, nb in zip(X, X[1:], neck, neck[1:])] + [(0.988, y0 - 0.20)]
    coat = ("cream", "blue", "deep", "red", "sky", "yellow", "teal")
    WAX["cream"] = rgb("#F4E3BE")
    for i, x in enumerate(X):                                              # arms first, so bodies lie on top
        skin, n = who[i][0], neck[i]
        for (hx, hy), s in ((hands[i], -1), (hands[i + 1], 1)):
            p.line([(x + s * 0.020, n + 0.030), ((x + hx) / 2 + s * 0.006, (n + hy) / 2 + 0.030), (hx, hy)], coat[i] if coat[i] != "cream" else "tan", 11, 0.92)
            p.dot(hx, hy, 0.022, skin)
    for i, x in enumerate(X):
        skin, n = who[i][0], neck[i]
        leg = n + (y0 - n) * (0.62 if i != 5 else 0.42)
        shape = [(x - 0.028, n + 0.004), (x + 0.028, n + 0.004), (x + 0.042, leg), (x - 0.042, leg)]
        if i == 0:                                                         # Wren: a long purple skirt and a green shawl
            p.fill([(x - 0.030, n + 0.07), (x + 0.030, n + 0.07), (x + 0.058, y0 - 0.030), (x - 0.058, y0 - 0.030)], "purple", 86, 5, 9, 0.85, 0.004, False)
            p.fill([(x - 0.045, n + 0.075), (x, n - 0.002), (x + 0.045, n + 0.075), (x, n + 0.115)], "green", 20, 5, 9, 0.88, 0.003, False)
        elif i == 5:                                                       # Juno: the striped poncho
            for j, c in enumerate(("yellow", "coral", "teal", "yellow", "coral")):
                t0, t1 = j / 5, (j + 1) / 5
                w0, w1 = lerp(0.016, 0.062, t0), lerp(0.016, 0.062, t1)
                a, b = lerp(n, n + 0.165, t0), lerp(n, n + 0.165, t1)
                p.fill([(x - w0, a), (x + w0, a), (x + w1, b), (x - w1, b)], c, 3, 5, 9, 0.92, 0.003, False)
        else:
            p.fill(shape, {1: "blue", 2: "deep", 3: "red", 4: "sky", 6: "teal"}[i], 84 if i != 1 else 2, 5 if i not in (1, 3) else 11, 9, 0.88, 0.004, False)
        if i in (1, 3, 4, 6):                                              # dungarees and aprons
            c = {1: "green", 3: "deep", 4: "cream", 6: "white"}[i]
            p.fill([(x - 0.026, n + 0.055), (x + 0.026, n + 0.055), (x + 0.044, leg + 0.012), (x - 0.044, leg + 0.012)], c, 80, 5, 9, 0.92, 0.003, False)
            for s in (-1, 1):
                p.seg((x + s * 0.020, n + 0.055), (x + s * 0.018, n + 0.008), c, 6, 0.9, 0.002, 0.001)
        if i == 6:
            for q, c in (((-0.012, 0.09), "red"), ((0.016, 0.115), "yellow"), ((-0.004, 0.14), "blue"), ((0.022, 0.155), "pink")):
                p.dot(x + q[0], n + q[1], 0.011, c)
        if i == 2:
            for j in range(4):
                p.dot(x, n + 0.035 + j * 0.036, 0.009, "yellow")
        if i:
            for s in (-1, 1):
                p.seg((x + s * 0.018, leg), (x + s * 0.022, y0 - 0.014), ("", "green", "deep", "deep", "brown", "green", "deep")[i], 11, 0.92)
                p.line([(x + s * 0.020, y0 - 0.010), (x + s * 0.038, y0 - 0.006)], "brown", 11, 0.95)
        hy = n - R
        p.face(x, hy, R, skin, happy=1.3)
        if i == 0:
            p.line(p.ring(x, hy - R * 0.62, R * 0.82, R * 0.42, 3.2, 0.0, turns=0.52), "grey", 14, 0.9)
            p.line(p.ring(x, hy - R * 1.28, R * 0.30, turns=2, drift=-0.6, m=26), "grey", 9, 0.9)
            for s in (-1, 1):
                p.line(p.ring(x + s * R * 0.36, hy - R * 0.05, R * 0.27), "orange", 4, 0.9, 0.001)
        elif i == 1:
            p.line([(x - R * 0.85, hy + R * 0.45), (x - R * 0.4, hy + R * 1.15), (x, hy + R * 1.35), (x + R * 0.4, hy + R * 1.15), (x + R * 0.85, hy + R * 0.45)], "orange", 14, 0.92)
            p.seg((x - R * 1.6, hy - R * 0.55), (x + R * 1.6, hy - R * 0.55), "yellow", 13, 0.95)
            p.fill([(x - R * 0.8, hy - R * 0.6), (x - R * 0.6, hy - R * 1.35), (x + R * 0.6, hy - R * 1.35), (x + R * 0.8, hy - R * 0.6)], "yellow", 4, 5, 9, 0.92, 0.003, False)
        elif i == 2:
            p.fill([(x - R * 0.95, hy - R * 0.55), (x - R * 1.05, hy - R * 1.30), (x + R * 1.05, hy - R * 1.30), (x + R * 0.95, hy - R * 0.55)], "deep", 4, 5, 9, 0.95, 0.003, False)
            p.seg((x - R * 1.1, hy - R * 0.55), (x + R * 1.25, hy - R * 0.52), "white", 7, 0.98)
        elif i == 3:
            for j in range(6):
                a = -2.75 + j * 0.44
                b = np.array([x + math.cos(a) * R * 0.95, hy + math.sin(a) * R])
                p.line([b, b + (math.cos(a) * R * 0.3, -R * 0.45), b + (math.cos(a) * R * 0.2 + R * 0.12, -R * 0.62)], "orange", 10, 0.95)
        elif i == 4:
            for s in (-1, 1):
                p.line([(x, hy + R * 0.22), (x + s * R * 0.38, hy + R * 0.34), (x + s * R * 0.62, hy + R * 0.14)], "brown", 8, 0.95)
                p.line([(x + s * R * 0.98, hy - R * 0.35), (x + s * R * 1.02, hy + R * 0.1)], "brown", 9, 0.95)
        elif i == 5:
            p.line(p.ring(x, hy - R * 0.45, R * 0.95, R * 0.62, 3.0, 0.0, turns=0.55), "black", 15, 0.92)
            for s in (-1, 1):
                p.line([(x + s * R * 0.95, hy - R * 0.4), (x + s * R * 1.12, hy + R * 0.4), (x + s * R * 0.98, hy + R * 0.95)], "black", 12, 0.92)
            p.seg((x - R * 1.0, hy - R * 0.50), (x + R * 1.0, hy - R * 0.52), "coral", 8, 0.98)
        else:
            for s in (-1, 1):
                p.dot(x + s * R * 1.25, hy - R * 0.15, R * 0.75, "black")
            p.line(p.ring(x, hy - R * 0.45, R * 0.90, R * 0.5, 3.1, 0.0, turns=0.53), "black", 11, 0.92)
            p.line(p.ring(x + R * 0.1, hy - R * 1.02, R * 1.05, R * 0.36, turns=1.6, drift=-0.4, m=30), "red", 12, 0.95)
    p.heart(0.500, 0.470, 0.034)
    p.heart(0.425, 0.520, 0.018, "pink")
    p.heart(0.580, 0.515, 0.020, "coral")


def explorer(p):
    """The explorer, and a scarf that needs a second sheet."""
    p.fill([(-0.02, 0.900), (0.35, 0.850), (0.75, 0.872), (1.02, 0.915), (1.02, 1.02), (-0.02, 1.02)], "green", 6, 6.5, 11, 0.66)
    x, y = 0.330, 0.270
    # wind
    for a, b, s in ((0.52, 0.130, 0.060), (0.70, 0.695, 0.052), (0.02, 0.620, 0.034)):
        t = np.linspace(0, 1, 30)
        q = 1 - 0.75 * t
        spiral = np.stack([a + 0.15 + np.cos(-math.pi / 2 + t * TAU * 1.3) * s * q, b - s + np.sin(math.pi / 2 - t * TAU * 1.3) * s * q], 1)
        p.line(np.vstack([[(a - 0.07, b + 0.012), (a + 0.04, b - 0.006)], spiral]), "sky", 8, 0.76)
    # the backpack looks out on both sides
    pack = [(0.190, 0.470), (0.200, 0.410), (0.460, 0.410), (0.475, 0.470), (0.470, 0.665), (0.195, 0.665)]
    p.fill(pack, "yellow", 85, 6, 10, 0.82, 0.005)
    p.line(pack + [pack[0]], "brown", 8)
    for s, cx in ((-1, 0.215), (1, 0.450)):
        p.line(p.ring(cx, 0.700, 0.028, 0.030), "coral", 11, 0.9)
    # legs and boots
    for s in (-1, 1):
        p.fill([(x + s * 0.010, 0.680), (x + s * 0.078, 0.680), (x + s * 0.088, 0.850), (x + s * 0.020, 0.850)], "brown", 84, 5, 10, 0.86, 0.004, False)
        boot = [(x + s * 0.012, 0.842), (x + s * 0.092, 0.842), (x + s * 0.140, 0.905), (x + s * 0.012, 0.912)]
        p.fill(boot, "tan", 10, 5, 9, 0.9, 0.004, False)
        p.poly(boot, "brown", 7)
    p.fill([(x + 0.030, 0.765), (x + 0.066, 0.760), (x + 0.068, 0.798), (x + 0.032, 0.802)], "yellow", 10, 4, 8, 0.98, 0.002, False)
    # jacket
    coat = [(x - 0.080, 0.430), (x + 0.080, 0.430), (x + 0.118, 0.700), (x - 0.118, 0.700)]
    p.fill(coat, "coral", 82, 5.4, 10, 0.88, 0.005, False)
    p.fill([(x - 0.024, 0.430), (x + 0.024, 0.430), (x + 0.040, 0.700), (x - 0.040, 0.700)], "white", 86, 5, 10, 0.98, 0.003, False)
    p.poly(coat, "brown", 8)
    for y0 in (0.515, 0.570, 0.625):
        p.dot(x + 0.002, y0, 0.014, "brown")
    for a in ([(x - 0.075, 0.460), (x - 0.165, 0.455), (x - 0.215, 0.345)], [(x + 0.078, 0.500), (x + 0.150, 0.575), (x + 0.190, 0.660)]):
        p.line(a, "coral", 21, 0.92)
    p.hand(x - 0.220, 0.328, -1.85, 0.050)
    p.hand(x + 0.196, 0.674, 1.1, 0.046)
    # head
    p.face(x, y, 0.128, happy=1.35, look=0.04)
    for s in (-1, 1):
        p.fill(p.disc(x + 0.006 + s * 0.076, y + 0.036, 0.024, 0.017), "pink", 10, 4.5, 8, 0.7)
    for i in range(13):
        a = math.radians(188 + i * 13.5)
        b = np.array([x + math.cos(a) * 0.128, y + math.sin(a) * 0.132])
        p.line([b * 0.90 + np.array([x, y]) * 0.10, b + (0.012, -0.030), b + (0.042 + 0.012 * (i % 2), -0.044)], "orange", 15, 0.92)
    for i in range(7):
        q = x - 0.096 + i * 0.030
        p.line([(q, y - 0.112), (q + 0.010, y - 0.066 - 0.010 * (i % 2))], "orange", 14, 0.92)
    # the scarf
    t = np.linspace(0, 1, 24)
    mid = np.stack([x + 0.085 + t * 0.68, 0.408 - 0.075 * np.sin(t * 7.2) - 0.020 * t], 1)
    wide = lerp(0.030, 0.082, t)
    up, low = mid - np.stack([0 * t, wide], 1), mid + np.stack([0 * t, wide], 1)
    p.fill(np.vstack([up, low[::-1]]), "teal", 74, 5.4, 11, 0.88, 0.006, False)
    for q in (0.20, 0.27, 0.50, 0.57, 0.80, 0.87):
        i = int(q * 23)
        p.line([up[i] + (0.004, 0.010), mid[i] + (0.012, 0), low[i] + (0.004, -0.010)], "white", 13, 1.0)
    p.line(up, "deep", 8, 0.86)
    p.line(low, "deep", 8, 0.86)
    neck = [(x - 0.105, 0.392), (x - 0.050, 0.420), (x + 0.050, 0.420), (x + 0.108, 0.388), (x + 0.112, 0.430), (x + 0.050, 0.462), (x - 0.050, 0.462), (x - 0.110, 0.432)]
    p.fill(neck, "teal", 12, 4.6, 10, 0.95, 0.004)
    p.line(neck + [neck[0]], "deep", 8, 0.88)
    p.grass(0.0, 0.33, 0.895, 0.030, "lime")
    p.grass(0.45, 1.0, 0.900, 0.030, "lime")
    p.flower(0.605, 0.930, 0.120, "red", s=0.026)
    p.flower(0.740, 0.940, 0.090, "white", s=0.024)
    p.flower(0.900, 0.950, 0.130, "pink", s=0.028)
    p.loops(0.150, 0.100, 0.080, 0.032, 10, 0.020, "sky", 8, 0.72)


def sheep(p):
    """A sheep that is mostly a cloud. Beside it a cloud that is mostly a sheep."""
    p.fill([(-0.02, 0.865), (1.02, 0.850), (1.02, 1.02), (-0.02, 1.02)], "green", 5, 6.5, 11, 0.70, smoothed=False)
    for x in (0.340, 0.430, 0.640, 0.725):
        p.line([(x, 0.700), (x + 0.004, 0.800), (x - 0.002, 0.885)], "black", 12, 0.92)
        p.line([(x - 0.004, 0.888), (x + 0.026, 0.890)], "black", 11, 0.95)
    cx, cy, rx, ry = 0.545, 0.500, 0.300, 0.205
    p.fill(p.disc(cx, cy, rx * 1.06, ry * 1.10), "white", -14, 7, 13, 0.92, 0.014)
    for i, (x, y) in enumerate(((0.36, 0.44), (0.50, 0.38), (0.66, 0.42), (0.76, 0.52), (0.64, 0.58), (0.50, 0.52), (0.40, 0.58), (0.58, 0.47), (0.72, 0.62))):
        p.line(p.ring(x, y, 0.050, 0.044, turns=1.9, drift=-0.75, m=34), "white" if i % 3 else "sky", 9, 0.9)
    p.loops(cx, cy, rx, ry, 19, 0.047, "white", 13, 0.98, 0.4)
    p.loops(cx, cy, rx * 1.02, ry * 1.03, 21, 0.044, "deep", 6.5, 0.70, 1.1)
    # face
    fx, fy = 0.225, 0.480
    p.line([(fx + 0.060, fy - 0.045), (fx + 0.130, fy - 0.080), (fx + 0.140, fy - 0.035), (fx + 0.075, fy - 0.012)], "black", 12, 0.95)
    p.line([(fx - 0.055, fy - 0.050), (fx - 0.125, fy - 0.070), (fx - 0.120, fy - 0.025), (fx - 0.060, fy - 0.012)], "black", 12, 0.95)
    p.fill(p.disc(fx, fy + 0.018, 0.074, 0.105), "black", 25, 5, 10, 0.95, 0.004)
    p.line(p.ring(fx, fy + 0.018, 0.077, 0.108), "black", 8, 0.95)
    for s in (-1, 1):
        p.dot(fx + s * 0.030, fy - 0.008, 0.034, "white", 1.0)
        p.dot(fx + s * 0.030 - 0.004, fy - 0.004, 0.014, "black", 1.0)
    p.smile(fx, fy + 0.072, 0.034, 0.034, "white", 6)
    p.loops(fx + 0.005, fy - 0.098, 0.046, 0.022, 7, 0.022, "white", 11, 1.0)
    # a daisy between its lips
    p.line([(fx - 0.030, fy + 0.095), (fx - 0.085, fy + 0.115), (fx - 0.120, fy + 0.095)], "green", 7, 0.95)
    for i in range(6):
        a = TAU * i / 6
        p.dot(fx - 0.135 + math.cos(a) * 0.022, fy + 0.085 + math.sin(a) * 0.022, 0.017, "white", 1.0)
    p.dot(fx - 0.135, fy + 0.085, 0.017, "yellow", 1.0)
    # the cloud
    p.fill(p.disc(0.790, 0.145, 0.105, 0.052), "white", -10, 7, 12, 0.92, 0.010)
    p.loops(0.790, 0.145, 0.105, 0.050, 12, 0.028, "white", 11, 0.95)
    p.loops(0.790, 0.145, 0.108, 0.052, 13, 0.026, "deep", 6, 0.62, 0.5)
    p.dot(0.752, 0.140, 0.014, "black")
    p.dot(0.798, 0.140, 0.014, "black")
    p.smile(0.775, 0.170, 0.026, 0.024, "black", 5.5)
    for i in range(5):
        x = 0.715 + i * 0.036
        p.line([(x, 0.235), (x - 0.006, 0.262)], "deep", 6, 0.75)
    p.sun(0.060, 0.050, 0.095, False, 8, 0.1, 1.5)
    p.grass(0, 1, 0.872, 0.034, "green")
    p.grass(0.02, 0.98, 0.945, 0.028, "lime", 0.03)
    p.flower(0.075, 0.960, 0.150, "coral", s=0.028)
    p.flower(0.895, 0.965, 0.165, "yellow", "orange", 0.030)
    p.flower(0.545, 0.975, 0.085, "pink", s=0.022, leaf=False)


def treasure(p):
    """A map. The cross is where the biscuits are."""
    for y, x0, x1 in ((0.075, 0.05, 0.40), (0.055, 0.62, 0.95), (0.935, 0.06, 0.42), (0.955, 0.60, 0.95), (0.42, 0.015, 0.10), (0.60, 0.90, 0.985), (0.30, 0.90, 0.985), (0.76, 0.02, 0.12)):
        n = max(int((x1 - x0) / 0.028), 3)
        x = np.linspace(x0, x1, n * 6)
        p.line(np.stack([x, y - np.abs(np.sin((x - x0) / 0.050 * math.pi)) * 0.022], 1), "blue", 8, 0.78, 0.002)
    land = [(0.130, 0.520), (0.105, 0.360), (0.190, 0.220), (0.350, 0.155), (0.480, 0.195), (0.620, 0.130), (0.790, 0.190), (0.880, 0.330), (0.850, 0.480), (0.900, 0.640),
            (0.800, 0.800), (0.620, 0.850), (0.500, 0.795), (0.350, 0.860), (0.200, 0.780), (0.190, 0.640)]
    c = np.mean(land, 0)
    p.fill(land, "yellow", 28, 8, 11, 0.62, 0.012)
    p.fill([tuple(c + (np.array(q) - c) * 0.84) for q in land], "lime", 28, 6.4, 11, 0.70, 0.012)
    p.line(land + land[:2], "brown", 10, 0.90)
    p.line([tuple(c + (np.array(q) - c) * 1.10) for q in land + land[:1]], "sky", 9, 0.72, 0.005)
    # mountain with snow
    peak = [(0.330, 0.470), (0.460, 0.235), (0.600, 0.470)]
    p.fill(peak, "grey", 62, 5.6, 10, 0.86, 0.006, False)
    p.fill([(0.418, 0.312), (0.460, 0.235), (0.508, 0.315), (0.480, 0.335), (0.462, 0.312), (0.442, 0.338)], "white", 10, 4, 10, 1.0, 0.004, False)
    p.line([peak[0], peak[1], peak[2]], "black", 8, 0.85, straight=True)
    # trees, the mill, the lighthouse
    for x, y in ((0.225, 0.330), (0.275, 0.395), (0.205, 0.445)):
        p.seg((x, y + 0.055), (x, y + 0.010), "brown", 8)
        p.fill([(x - 0.032, y + 0.018), (x, y - 0.055), (x + 0.032, y + 0.018)], "green", 15, 4.6, 9, 0.92, 0.003, False)
    m = (0.735, 0.345)
    p.fill([(m[0] - 0.026, m[1]), (m[0] + 0.026, m[1]), (m[0] + 0.040, m[1] + 0.115), (m[0] - 0.040, m[1] + 0.115)], "white", 86, 5, 9, 0.95, 0.003, False)
    p.poly([(m[0] - 0.026, m[1]), (m[0] + 0.026, m[1]), (m[0] + 0.040, m[1] + 0.115), (m[0] - 0.040, m[1] + 0.115)], "brown", 7)
    for i in range(4):
        a = 0.55 + math.pi / 2 * i
        e = (m[0] + math.cos(a) * 0.085, m[1] - 0.008 + math.sin(a) * 0.085)
        p.seg((m[0], m[1] - 0.008), e, "red", 13, 0.92, 0.003, 0.003)
    p.dot(m[0], m[1] - 0.008, 0.020, "yellow")
    x, y = 0.295, 0.700
    p.fill([(x - 0.020, y - 0.080), (x + 0.020, y - 0.080), (x + 0.030, y + 0.050), (x - 0.030, y + 0.050)], "white", 86, 5, 9, 0.95, 0.003, False)
    for q in (-0.055, 0.000):
        p.seg((x - 0.024, y + q), (x + 0.024, y + q), "red", 13, 0.95, 0.002, 0.002)
    p.dot(x, y - 0.095, 0.026, "yellow")
    # the way: from the boat over the bridge of stones to the cross
    way = path([(0.455, 0.930), (0.480, 0.790), (0.420, 0.690), (0.440, 0.590), (0.560, 0.560), (0.690, 0.545), (0.745, 0.620), (0.705, 0.690)], per=20)
    s = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(way, axis=0).T))])
    for i in range(int(s[-1] / 0.042)):
        a, b = (np.array([np.interp(i * 0.042 + q, s, way[:, 0]), np.interp(i * 0.042 + q, s, way[:, 1])]) for q in (0.004, 0.026))
        p.line([a, (a + b) / 2, b], "deep", 9, 0.95, 0.001)
    x, y = 0.688, 0.722
    for a, b in (((-0.052, -0.048), (0.052, 0.050)), ((0.050, -0.052), (-0.048, 0.050))):
        for _ in range(2):
            p.seg((x + a[0], y + a[1]), (x + b[0], y + b[1]), "red", 15, 1.0, 0.012, 0.004)
    # boat, a whale that watches, and a star that says where up is
    hull = [(0.405, 0.930), (0.530, 0.925), (0.505, 0.968), (0.430, 0.970)]
    p.fill(hull, "coral", 5, 5, 9, 0.92, 0.003, False)
    p.seg((0.465, 0.925), (0.465, 0.850), "brown", 7)
    p.fill([(0.472, 0.855), (0.472, 0.912), (0.515, 0.910)], "white", 80, 4.5, 8, 0.98, 0.003, False)
    w = [(0.030, 0.205), (0.050, 0.145), (0.115, 0.130), (0.165, 0.165), (0.205, 0.120), (0.200, 0.185), (0.150, 0.215), (0.080, 0.230)]
    p.fill(w, "blue", 15, 5, 9, 0.88, 0.004)
    p.line(w + [w[0]], "deep", 7)
    p.dot(0.070, 0.170, 0.014, "white", 1.0)
    p.smile(0.072, 0.200, 0.024, 0.018, "white", 5)
    x, y = 0.905, 0.865
    p.line(p.ring(x, y, 0.046), "brown", 5.5, 0.85)
    for i in range(4):
        a = math.pi / 2 * i - math.pi / 2
        q = [(x + math.cos(a) * 0.078, y + math.sin(a) * 0.078)] + [(x + math.cos(a + d) * 0.020, y + math.sin(a + d) * 0.020) for d in (0.9, -0.9)]
        p.fill(q, "red" if i == 0 else "brown", 40, 4, 7, 0.95, 0.002, False)


KID = (("whale", whale, "#F7F2E4"), ("village", village, "#F9EDC8"), ("runner", runner, "#EDF1EC"), ("lighthouse", lighthouse, "#2C3C63"),
       ("seven", seven, "#F6E3DC"), ("explorer", explorer, "#FAF6EC"), ("sheep", sheep, "#B9D3E4"), ("treasure", treasure, "#E3C897"))


def drawings_kid(ss=2, only=None):
    G = T.canvas(SIDE * 4, SIDE * 2, ss, tile=False)
    col, hgt, wax, crease = np.zeros((G.H, G.W, 3), F), np.zeros((G.H, G.W), F), np.zeros((G.H, G.W), F), np.zeros((G.H, G.W), F)
    for i, (name, draw, paper) in enumerate(KID):
        if only and name not in only:
            continue
        p = Page(name, paper, ss, dark=name == "lighthouse")
        draw(p)
        y, x = i // 4 * p.n, i % 4 * p.n
        at = slice(y, y + p.n), slice(x, x + p.n)
        col[at], wax[at], crease[at] = np.clip(p.rgb, 0, 1), p.wax, p.crease
        hgt[at] = p.fold / ss * 0.17 + p.grain * 0.13 + p.wax * 0.55 - p.crease * 0.55                      # in finished pixels
    lab = T.lin2lab(T.to_lin(T.down(col)))
    h = T.down(hgt)
    n = T.normal(h, 0.75, 1.6)
    for q in range(1, 4):                                                                  # no step where two sheets meet
        n[:, q * SIDE - 1:q * SIDE + 1] = (0, 0, 1)
    n[SIDE - 1:SIDE + 1] = (0, 0, 1)
    ao = sat(1 - 0.30 * T.down(crease))
    T.save(GROUP, "drawings_kid", lab, T.norm01(h) * 0.5 + 0.25, n, 0.10 + 0.30 * T.down(wax), ao)


def show(name, pv):
    a, n = pv.load(GROUP, name + "_a"), pv.load(GROUP, name + "_n")
    Image.fromarray(pv.shade(a, n)).save(pv.out_path(name))


# ------------------------------------------------------------------ oil on canvas
class Oil:
    """One canvas, painted over a real picture of the game: big flat brushes first, then smaller ones only where the picture still
    looks wrong. Every stroke runs along the edges around it, has one colour, stops where the colour ends, and leaves its ridges."""

    def __init__(self, name, w, h, ss, brush=1.0, ground="#B07C50", chroma=1.22, punch=0.55, cool=0.0, floor=0.27, focus=(), picture=None):
        self.G = T.canvas(w, h, ss, tile=False)
        self.name, self.w, self.h, self.brush, self.r = name, w, h, brush, T.rng("oil", name)
        if picture is None:
            picture = Image.open(os.path.join(HERE, "ines", name + ".jpg")).convert("RGB")
        lab = T.lin2lab(T.to_lin(np.asarray(picture.resize((self.G.W, self.G.H), Image.LANCZOS), F) / 255))
        lo, hi = np.percentile(lab[::4, ::4, 0], (0.7, 99.5))
        L = sat((lab[..., 0] - lo) / max(hi - lo, 1e-3))
        L = lerp(L, smooth(0.0, 1.0, L), punch)
        lab[..., 0] = floor + (0.975 - floor) * L
        lab[..., 1:] *= chroma
        self.focus = np.zeros(L.shape, F)
        for u, v, ru, rv, light in focus:                             # what the picture is about: (middle, half size, how much lighter)
            m = 1 - smooth(0.72, 1.12, np.hypot((self.G.x / w - u) / ru, (self.G.y / h - v) / rv))
            self.focus = np.maximum(self.focus, m)
            lab[..., 0] += light * m * (1 - L)
            lab[..., 1:] *= (1 + 0.9 * abs(light) * m)[..., None]
        lab[..., 2] += 0.030 * (L - 0.50) - cool                      # warm light, cool shade
        lab[..., 1] += 0.008 * (L - 0.40)
        self.lab = lab.astype(F)
        # which way a brush would go: along the edges; where there are none, in long lazy arcs
        g = T.blur(self.lab[..., 0], 1.4) + 0.6 * T.blur(self.lab[..., 2], 1.4)
        gx, gy = T.grad(g)
        s = 4.5 * brush
        xx, xy, yy = T.blur(gx * gx, s), T.blur(gx * gy, s), T.blur(gy * gy, s)
        lazy = 0.55 * T.fbm(2, 2, seed=(name, "lazy"))
        eps = 0.10 * float((xx + yy).mean())
        self.c2, self.s2 = (yy - xx + eps * np.cos(2 * lazy)).astype(F), (-2 * xy + eps * np.sin(2 * lazy)).astype(F)
        # plain weave
        q = 3.3
        u, v = self.G.x / q, self.G.y / q
        fu, fv = 1 - (2 * (u % 1) - 1) ** 2, 1 - (2 * (v % 1) - 1) ** 2
        over = (np.floor(u) + np.floor(v)) % 2
        thread = 1 + 0.25 * T.white((name, "warp"), sx=0.5, sy=14) * over + 0.25 * T.white((name, "weft"), sx=14, sy=0.5) * (1 - over)
        self.weave = (np.where(over > 0, fu * (0.45 + 0.55 * fv), fv * (0.45 + 0.55 * fu)) * thread).astype(F)
        self.raw = np.broadcast_to(T.hx("#EADFC8"), self.lab.shape).copy()
        self.raw[..., 0] += 0.035 * (self.weave - 0.5) + 0.012 * T.fbm(5, 3, seed=(name, "size"))
        self.cur = self.raw.copy()
        self.thick = np.zeros(self.lab.shape[:2], F)
        self.high = np.zeros(self.lab.shape[:2], F)
        self.bare = None
        tone = T.hx(ground)[None, None] + 0.0 * self.cur
        tone[..., 0] += 0.06 * T.fbm(4, 4, seed=(name, "wash")) + 0.05 * (self.weave - 0.5)
        self.tone = tone

    def leave(self, bare):
        """bare: 0..1 map of what has not been painted yet."""
        self.bare = bare
        self.wash()

    def wash(self):
        """Thin toned ground, wiped on with a rag."""
        a = 0.93 if self.bare is None else sat(0.95 - smooth(0.42, 0.80, self.bare + 0.10 * T.fbm(9, 4, seed=(self.name, "rag")))) * 0.93
        self.cur = lerp(self.cur, self.tone, a if np.ndim(a) else np.full(self.thick.shape, a, F))

    def spines(self, P, L, M=9):
        half = M // 2
        step = (L / (2 * half))[:, None]
        way = self.r.choice([-1.0, 1.0], len(P))[:, None]

        def walk(sign):
            q, last, out = P.copy(), None, []
            for _ in range(half):
                a = 0.5 * np.arctan2(T.samp(self.s2, q[:, 0], q[:, 1]), T.samp(self.c2, q[:, 0], q[:, 1]))
                d = np.stack([np.cos(a), np.sin(a)], 1)
                d = d * sign if last is None else d * np.where((d * last).sum(1) < 0, -1, 1)[:, None]
                last = d if last is None else (lambda e: e / np.maximum(np.hypot(e[:, 0], e[:, 1]), 1e-6)[:, None])(d * 0.7 + last * 0.3)
                q = q + last * step
                out.append(q)
            return out
        return np.stack(walk(-way)[::-1] + [P] + walk(way), 1)

    def layer(self, i, length, width, cover, thr=0.0, stop=0.085, body=0.5, jl=0.018, jc=0.010, dry=0.55, only=None, lift=0.0, hair=0.060):
        G, r = self.G, self.r
        length, width = length * self.brush, width * self.brush
        src = T.blur(self.lab, width * 0.30)
        n = int(cover * self.w * self.h / (length * width * 0.80))
        P = r.random((n, 2)) * [self.w, self.h]
        keep = np.ones(n, bool)
        if thr:
            d = np.sqrt(((src - T.blur(self.cur, width * 0.30)) ** 2).sum(-1))
            keep &= T.samp(d, P[:, 0], P[:, 1]) > thr * r.uniform(0.6, 1.4, n)
        if only is not None:
            keep &= r.random(n) < T.samp(only.astype(F), P[:, 0], P[:, 1])
        if self.bare is not None:
            keep &= T.samp(self.bare, P[:, 0], P[:, 1]) < (0.56, 0.44, 0.36, 0.30, 0.28)[min(i, 4)] * r.uniform(0.8, 1.15, n)
        P = P[keep]
        n = len(P)
        if n < 2:
            return
        Q = self.spines(P, length * np.exp(r.normal(0, 0.34, n)))
        C = np.stack([T.samp(src, Q[:, j, 0], Q[:, j, 1]) for j in range(9)], 1)
        far = np.sqrt(((C - C[:, 4:5]) ** 2).sum(-1)) > stop * r.uniform(0.7, 1.4, (n, 1))
        ok = np.ones((n, 9), F)                                       # lift the brush where another colour begins
        for j in (5, 6, 7, 8):
            ok[:, j] = ok[:, j - 1] * ~far[:, j]
        for j in (3, 2, 1, 0):
            ok[:, j] = ok[:, j + 1] * ~far[:, j]
        col = (C * ok[..., None]).sum(1) / ok.sum(1)[:, None]
        col[:, 0] = np.round(col[:, 0] * 17 + r.uniform(-0.5, 0.5, n) * 0.6) / 17       # few colours on the palette
        odd = (r.random(n) < 0.10)[:, None] * 2.2 + 1
        col = col + np.stack([r.normal(0, jl, n) + lift, r.normal(0, jc, n), r.normal(0, jc, n)], 1) * odd
        s = np.linspace(0, 1, 9)
        prof = np.minimum(1, s * 5 + 0.55) * (1 - 0.40 * smooth(0.55, 1.0, s))
        W = width * 0.5 * np.exp(r.normal(0, 0.24, n))
        b = T.Buf()
        b.ribbons(Q, W[:, None] * prof[None] * ok, r.random(n) + 0.35 * col[:, 0], cut=T.brush_cut(i * 11 + 3, dry), c=col, w=W)
        hit = b.hit
        bristle = T.streaks(b.id, b.s, b.t, i * 11 + 3)
        t = np.abs(b.t)
        ridge = smooth(0.50, 0.86, t) * (1 - smooth(0.90, 1.0, t))
        out = b.at("c")
        out[..., 0] += bristle * F(2 * hair) - 0.018 * smooth(0.88, 1.0, t)
        a = np.where(hit, F(0.96), 0)[..., None]
        self.cur = self.cur + (out - self.cur) * a
        load = body * (0.50 + 1.1 * bristle + 0.55 * ridge + 0.45 * smooth(0.74, 0.97, b.s)) * np.minimum(1.6, b.at("w") / 4)
        self.high = np.where(hit, 0.45 * self.high + load, self.high).astype(F)
        self.thick = np.where(hit, 1.0, self.thick).astype(F)

    def paint(self, detail=1.0):
        """From the big brush to the small one, then the light on top, thick."""
        self.layer(0, 95, 27, 2.9, 0, 0.16, 0.45, 0.022, 0.012, 0.42)
        self.layer(1, 62, 15, 2.6, 0.035, 0.10, 0.60)
        self.layer(2, 38, 8.2, 2.6, 0.045, 0.085, 0.80, dry=0.5)
        self.layer(3, 21, 4.6, 2.4 * detail, 0.060, 0.085, 1.0, 0.012, 0.008, 0.40)
        L = self.lab[..., 0]
        local = L - T.blur(L, 16)
        glow = smooth(0.05, 0.16, local) * smooth(0.60, 0.85, L)
        self.layer(4, 15, 5.4, 0.9, 0, 0.09, 1.6, 0.010, 0.006, 0.25, only=glow, lift=0.030)
        if self.focus.any():                                          # and the finest brush for the subject
            self.layer(5, 14 / self.brush, 3.0 / self.brush, 2.6, 0.034, 0.075, 1.0, 0.008, 0.006, 0.35, only=self.focus)
            self.layer(6, 8 / self.brush, 2.0 / self.brush, 2.2, 0.040, 0.070, 0.9, 0.006, 0.004, 0.25, only=self.focus)
        return self

    def pencil(self, lines, width=1.9, col="#4C4753", force=0.86):
        """Lines of a soft pencil on the bare canvas: they catch on the threads."""
        G, r = self.G, self.r
        for pts in lines:
            p = path(pts, per=16) if len(pts) > 2 else np.array([lerp(np.array(pts[0], float), np.array(pts[1], float), t) for t in np.linspace(0, 1, 24)])
            p = p + np.stack([np.interp(np.arange(len(p)), np.arange(0, len(p) + 9, 9), r.normal(0, 0.0014, len(range(0, len(p) + 9, 9)))) for _ in (0, 1)], 1)
            q = p * [G.W, G.H]
            n = max(int(np.hypot(*np.diff(q, axis=0).T).sum() / 1.2), 2)
            s = np.linspace(0, len(q) - 1, n)
            x, y = np.interp(s, np.arange(len(q)), q[:, 0]), np.interp(s, np.arange(len(q)), q[:, 1])
            w = width * G.ss * r.uniform(0.8, 1.2)
            m, R = np.zeros((G.H, G.W), F), int(w + 2)
            o = np.arange(-R, R + 1)
            fade = np.minimum(1, np.minimum(s, s[-1] - s) / 6 + 0.35) * (0.75 + 0.25 * np.sin(s * 0.31 + r.uniform(0, 6)))
            for a in o:
                for b in o:
                    ix, iy = np.floor(x).astype(int) + a, np.floor(y).astype(int) + b
                    ok = (ix >= 0) & (iy >= 0) & (ix < G.W) & (iy < G.H)
                    v = np.clip(w * 0.5 + 0.7 - np.hypot(ix + 0.5 - x, iy + 0.5 - y), 0, 1) * fade
                    np.maximum.at(m, (iy[ok], ix[ok]), v[ok].astype(F))
            a = m * force * sat(0.30 + 0.95 * self.weave) * (1 - 0.88 * self.thick)
            self.cur = lerp(self.cur, np.broadcast_to(T.hx(col), self.cur.shape), a)

    def result(self):
        """Colour, height, normal and smoothness at the finished size."""
        soft = 1 - 0.72 * self.thick
        h = self.high * 0.62 + self.weave * 0.42 * soft
        lab = self.cur.copy()
        lab[..., 0] += (self.weave - 0.5) * 0.026 * (0.35 + 0.65 * soft) * self.thick
        n = T.normal(h, 0.85, 1.4)
        return T.down(lab), T.down(h), T.down(n), T.down(0.14 + 0.30 * self.thick + 0.05 * self.high), T.down(T.occlusion(h, ((2, 0.8), (6, 0.5)), 0.6))


# the corner Ines has not painted yet: there will be a little boat, and somebody in it with a scarf in the wind
BOAT = [[(0.085, 0.868), (0.112, 0.915), (0.215, 0.918), (0.252, 0.862)], [(0.085, 0.868), (0.165, 0.880), (0.252, 0.862)], [(0.176, 0.876), (0.178, 0.690)],
        [(0.186, 0.702), (0.222, 0.775), (0.236, 0.845), (0.186, 0.852)], [(0.168, 0.722), (0.140, 0.795), (0.128, 0.850), (0.168, 0.855)],
        [(0.106, 0.795), (0.098, 0.808), (0.104, 0.824), (0.115, 0.823), (0.119, 0.807), (0.106, 0.795)], [(0.106, 0.826), (0.104, 0.868)], [(0.104, 0.838), (0.088, 0.818)],
        [(0.112, 0.828), (0.085, 0.822), (0.062, 0.834), (0.036, 0.820), (0.012, 0.830)], [(0.112, 0.834), (0.085, 0.832), (0.062, 0.845), (0.036, 0.832), (0.012, 0.842)],
        [(0.020, 0.945), (0.050, 0.932), (0.080, 0.946), (0.112, 0.932), (0.145, 0.947)], [(0.190, 0.950), (0.225, 0.936), (0.262, 0.950), (0.300, 0.936), (0.335, 0.948)],
        [(0.030, 0.985), (0.075, 0.972), (0.120, 0.986), (0.165, 0.973)], [(0.255, 0.885), (0.290, 0.875), (0.325, 0.888)], [(0.0, 0.660), (0.16, 0.655)],
        [(0.205, 0.990), (0.27, 0.955), (0.36, 0.935), (0.47, 0.955)], [(0.020, 0.870), (0.330, 0.868)]]

# field: (left, top, right, bottom) in pixels of the 2048 x 2048 sheet, about 1100 pixels to the metre for every size
_X, _S = (0, 683, 1365, 2048), (0, 341, 683, 1024, 1365, 1707, 2048)
INES = {"lanterns": (_X[0], 0, _X[1], 455), "windmill": (_X[1], 0, _X[2], 455), "lighthouse": (_X[2], 0, _X[3], 455),
        "heart_tree": (_X[0], 455, _X[1], 910), "harbour": (_X[1], 455, _X[2], 910), "falls": (_X[2], 455, _X[3], 910),
        "whale_island": (0, 910, 1365, 1820), "gate": (1365, 910, 2048, 1365), "whale_face": (1365, 1365, 2048, 1820),
        "beach": (_S[0], 1820, _S[1], 2048), "meadow": (_S[1], 1820, _S[2], 2048), "spring": (_S[2], 1820, _S[3], 2048),
        "lake": (_S[3], 1820, _S[4], 2048), "bell": (_S[4], 1820, _S[5], 2048), "colours": (_S[5], 1820, _S[6], 2048)}
MOOD = {"lanterns": dict(ground="#5A3A4A", chroma=1.30, punch=0.45, floor=0.23, focus=[(0.36, 0.56, 0.12, 0.20, 0.0), (0.60, 0.86, 0.16, 0.16, 0.05)]),
        "windmill": dict(focus=[(0.47, 0.50, 0.15, 0.32, 0.05)]),
        "lighthouse": dict(ground="#6A4250", chroma=1.35, punch=0.45, floor=0.24, focus=[(0.45, 0.70, 0.10, 0.34, 0.16)]),
        "heart_tree": dict(focus=[(0.51, 0.72, 0.08, 0.22, 0.10)]),
        "harbour": dict(ground="#C08A62", chroma=1.65, punch=0.70, floor=0.36, focus=[(0.45, 0.70, 0.13, 0.14, 0.04)]),
        "falls": dict(ground="#A9774E", chroma=1.30, floor=0.30),
        "whale_island": dict(ground="#B87F55", chroma=1.45, punch=0.62, floor=0.33, focus=[(0.74, 0.32, 0.20, 0.13, 0.13), (0.70, 0.62, 0.04, 0.05, 0.0)]),
        "gate": dict(focus=[(0.44, 0.45, 0.36, 0.24, 0.05)]),
        "whale_face": dict(ground="#A8704A", chroma=1.40, punch=0.60, floor=0.34, focus=[(0.45, 0.72, 0.24, 0.26, 0.10)]),
        "bell": dict(ground="#B98A66", chroma=1.35, focus=[(0.53, 0.34, 0.26, 0.24, 0.08)]), "beach": dict(focus=[(0.55, 0.40, 0.40, 0.30, 0.03)]),
        "spring": dict(focus=[(0.52, 0.55, 0.36, 0.28, 0.04)]), "lake": dict(focus=[(0.72, 0.62, 0.26, 0.22, 0.04)])}


# the last little field is her colour chart. Pots, puddles, palettes, splashes and the glass of her window borrow their paint from it
CHART = (("coral", "#E8694A"), ("mustard", "#E9AE3A"), ("teal", "#23807F"), ("plum", "#85466A"), ("white", "#F6EFDF"), ("turquoise", "#3FB9B4"))


def chart(w, h, ss):
    """Six colours, each stirred round and round with a stiff brush."""
    o = Oil("colours", w, h, ss, 0.62, punch=0.0, chroma=1.0, picture=Image.new("RGB", (w, h), "#808080"))
    lab, sw, sh = np.zeros_like(o.lab), w / 3, h / 2
    cx, cy = np.minimum(o.G.x // sw, 2), np.minimum(o.G.y // sh, 1)
    for i, (_, c) in enumerate(CHART):
        lab[(cy * 3 + cx) == i] = T.hx(c)
    dx, dy = o.G.x - (cx + 0.5) * sw, o.G.y - (cy + 0.5) * sh
    lab[..., 0] += 0.022 * np.sin(np.hypot(dx, dy) * 0.55 + 1.4 * T.fbm(4, 3, seed="stir")) + 0.018 * T.fbm(6, 3, seed="stir2")
    o.lab = lab.astype(F)
    a = np.arctan2(dy, dx) + math.pi / 2 + 0.5 * T.fbm(5, 2, seed="turn")
    o.c2, o.s2 = np.cos(2 * a).astype(F), np.sin(2 * a).astype(F)
    o.layer(0, 95, 27, 3.0, 0, 0.05, 0.6, 0.012, 0.004, 0.2)
    o.layer(1, 60, 15, 2.6, 0, 0.05, 1.0, 0.016, 0.005, 0.2)
    o.layer(2, 34, 9, 1.0, 0, 0.05, 1.3, 0.018, 0.005, 0.2)
    lab, high, n, gloss, ao = o.result()
    return "colours", (lab, high, n, gloss + 0.28, ao)


def canvas_of(job):
    name, ss = job
    x0, y0, x1, y1 = INES[name]
    if name == "colours":
        return chart(x1 - x0, y1 - y0, ss)
    o = Oil(name, x1 - x0, y1 - y0, ss, {True: 0.62, False: 1.0}[x1 - x0 < 400] * (1.25 if name == "whale_island" else 1.0), **MOOD.get(name, {}))
    if name == "whale_island":
        u, v = o.G.x / o.w, o.G.y / o.h
        # a corner of at least 0.42 x 0.30 m of the 1.2 x 0.8 m stays bare: there the player paints
        o.leave((0.5 + np.minimum(0.445 - u, (v - 0.535) * 0.80) * 3.6 + 0.11 * T.fbm(5, 4, seed="bare")).astype(F))
    else:
        o.wash()
    o.paint()
    if name == "whale_island":
        o.pencil(BOAT)
    return name, o.result()


def paintings_ines(ss=2, only=None):
    size = 2048
    lab, h = np.zeros((size, size, 3), F), np.zeros((size, size), F)
    n, gloss, ao = np.zeros((size, size, 3), F), np.zeros((size, size), F), np.ones((size, size), F)
    n[..., 2] = 1
    with ProcessPoolExecutor(3) as ex:
        for name, (a, b, c, d, e) in ex.map(canvas_of, [(k, ss) for k in (only or INES)]):
            x0, y0, x1, y1 = INES[name]
            at = slice(y0, y1), slice(x0, x1)
            lab[at], h[at], n[at], gloss[at], ao[at] = a, b, c, d, e
    T.canvas(size, size, 1, tile=False)
    T.save(GROUP, "paintings_ines", lab, T.norm01(h) * 0.6 + 0.2, n, gloss, ao)


BUILD = {"drawings_kid": drawings_kid, "paintings_ines": paintings_ines}
PREVIEW = {"drawings_kid": show, "paintings_ines": show}
