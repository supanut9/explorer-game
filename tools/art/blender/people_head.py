"""Heads for people.py: skull surface, eyes, brows, mouth with shape keys, ears, hair caps and hair locks."""
import math
import random

import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

import swlib as sw
from people_kit import (FRONT, UP, Piece, circle, curve, face_area, gauss, lerp, limb_rings, loft, merge, smooth, spline,
                        spow, tangents, thin, unit, vec)

rad = math.radians


class Head:
    """Smooth head surface around a centre. All face parts, hair and hats are projected onto it.

    Lengths in metres, positions of features relative to the centre. bumps: (x, z, sx, sz up, sz down, amount, forward)
    in the front view; forward=1 pushes straight ahead, 0 pushes along the surface normal."""

    def __init__(self, at, w=0.176, d=0.170, up=0.190, dn=0.190, box=2.2, box_dn=2.55, jaw=0.20, chin=0.014, nape=0.050, flat=0.5,
                 cheek=0.008, cheek_at=(0.098, -0.092), eye=(0.076, -0.056), socket=0.005, nose=0.019, nose_w=0.0115, nose_z=-0.098,
                 mouth_z=-0.136, extra=()):
        self.c, self.w, self.d, self.up, self.dn = np.asarray(at, dtype=float), w, d, up, dn
        self.box, self.box_dn, self.jaw, self.chin, self.nape, self.flat = box, box_dn, jaw, chin, nape, flat
        self.eye, self.nose_z, self.mouth_z = eye, nose_z, mouth_z
        self.real = None  # the skin mesh, once it is built: coarser than the ideal surface
        ex, ez = eye
        self.bumps = [
            (cheek_at[0], cheek_at[1], 0.034, 0.030, 0.036, cheek, 0.2), (-cheek_at[0], cheek_at[1], 0.034, 0.030, 0.036, cheek, 0.2),
            (ex, ez, 0.034, 0.034, 0.030, -socket, 0.6), (-ex, ez, 0.034, 0.034, 0.030, -socket, 0.6),
            (0, nose_z, nose_w, nose_w * 1.55, nose_w * 0.80, nose, 1.0),
            (0, nose_z + 0.030, nose_w * 1.1, 0.020, 0.018, nose * 0.16, 1.0),
            (0, mouth_z, 0.034, 0.020, 0.018, 0.0035, 1.0),
            (0, mouth_z - 0.022, 0.020, 0.007, 0.007, -0.0025, 1.0),
            (0, -dn + 0.024, 0.026, 0.015, 0.016, 0.008, 0.8)] + list(extra)
        la, ph = np.meshgrid(np.linspace(-math.pi, math.pi, 161), np.linspace(-math.pi / 2, math.pi / 2, 111))
        P = self.sphere(la, ph)
        n = la.shape[1]
        f = [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(la.shape[0] - 1) for i in range(n - 1)]
        self.tree = BVHTree.FromPolygons([tuple(p) for p in P.reshape(-1, 3)], f)
        self.flat_p, self.flat_n, self.flat_f = P.reshape(-1, 3), self.normal_at(la, ph).reshape(-1, 3), f

    def shape(self, d):
        d = unit(d)
        q = lerp(self.box, self.box_dn, smooth(0.05, 0.6, -d[..., 2]))[..., None]
        r = 1 / (np.abs(d) ** q).sum(-1) ** (1 / q[..., 0])
        h = np.where(d[..., 2] > 0, self.up, self.dn)
        x, y, z = d[..., 0] * r * self.w, d[..., 1] * r * self.d, d[..., 2] * r * h
        t = np.clip(-z / self.dn, 0, 1)
        x = x * (1 - self.jaw * smooth(0.05, 1.05, t))
        y = y - smooth(-0.1, 0.9, y / self.d) * t ** 1.3 * self.nape
        y = y - smooth(0.0, 0.8, -y / self.d) * smooth(0.45, 1.0, t) * self.chin
        lim = -self.d * 0.90
        y = np.where(y < lim, lim + (y - lim) * self.flat, y)
        p = np.stack([x, y, z], axis=-1)
        nor = unit(p / np.array([self.w ** 2, self.d ** 2, self.up ** 2]))
        front = smooth(0.15, 0.55, -y / self.d)
        for bx, bz, sx, su, sd, amt, fwd in self.bumps:
            dz = z - bz
            g = gauss(x - bx, sx) * np.where(dz > 0, gauss(dz, su), gauss(dz, sd)) * front * amt
            p = p + (nor * (1 - fwd) + FRONT * fwd) * g[..., None]
        return p + self.c

    def sphere(self, lam, phi):
        """Surface point for longitude (0 = front, + = left) and elevation, in radians."""
        return self.shape(np.stack([np.cos(phi) * np.sin(lam), -np.cos(phi) * np.cos(lam), np.sin(phi)], axis=-1))

    def normal_at(self, lam, phi, e=0.02):
        a = self.sphere(lam + e, phi) - self.sphere(lam - e, phi)
        b = self.sphere(lam, np.clip(phi + e, -math.pi / 2, math.pi / 2)) - self.sphere(lam, np.clip(phi - e, -math.pi / 2, math.pi / 2))
        return unit(np.cross(a, b))

    def normals_near(self, pts, soften=0.25):
        """Smooth head normals at points close to the surface. soften blends towards a plain ball for calm light."""
        out = []
        for q in pts:
            loc, _, i, _ = self.tree.find_nearest(Vector(q))
            k = list(self.flat_f[i])
            w = 1 / np.maximum(np.linalg.norm(self.flat_p[k] - np.array(loc), axis=1), 1e-5)
            out.append(unit((self.flat_n[k] * w[:, None]).sum(0)))
        ball = unit((np.asarray(pts) - self.c) / np.array([self.w ** 2, self.d ** 2, self.dn ** 2]))
        return unit(lerp(np.array(out), ball, soften))

    def front(self, x, z):
        """Point on the face at front-view position (x, z), given in model space."""
        hit = self.tree.ray_cast(Vector((float(x), self.c[1] - 1, float(z))), Vector((0, 1, 0)))[0]
        if hit is None:
            raise ValueError(f"no face at x={x:.3f} z={z:.3f}")
        return np.array(hit)

    def front_normal(self, x, z, e=0.004):
        gx = (self.front(x + e, z) - self.front(x - e, z))[1] / (2 * e)
        gz = (self.front(x, z + e) - self.front(x, z - e))[1] / (2 * e)
        return unit(vec(gx, -1, gz))

    def on_face(self, x, z, lift=0.0):
        return self.front(x, z) + self.front_normal(x, z) * lift

    def radial(self, d, lift=0.0):
        """Point where a ray from the centre leaves the head, pushed out by lift."""
        d = unit(d)
        for nudge in (0, 1e-4, -1e-4, 1e-3):  # a ray can slip through exactly on a seam
            hit = self.tree.ray_cast(Vector(self.c), Vector(unit(d + nudge)))[0]
            if hit is not None:
                return np.array(hit) + d * lift
        raise ValueError(f"no head surface towards {d}")

    def at(self, lam, phi, lift=0.0):
        """Same with longitude and elevation in degrees."""
        a, b = rad(lam), rad(phi)
        return self.radial(vec(math.cos(b) * math.sin(a), -math.cos(b) * math.cos(a), math.sin(b)), lift)

    def skin(self, slot, soften=0.25, keep=0.55, tris=680, bald=False):
        """The head mesh: dense around nose and mouth, thinned out everywhere else. bald keeps the crown round."""
        half = [0, 3.2, 6.6, 10.5, 15.5, 22, 30, 39, 49, 60, 72, 86, 102, 122, 150]
        lam = np.radians([-a for a in half[:0:-1]] + half + [180])
        nz, mz = self.nose_z, self.mouth_z
        r = 0.165
        nose, mouth = math.degrees(math.atan2(nz, r)), math.degrees(math.atan2(mz, r - 0.012))
        phi = sorted({-78, -66, -57, (mouth - 57) / 2 - 1.5, mouth, (mouth + nose) / 2 - 1.2, nose - 2.6, nose, nose + 3.2, nose + 7, nose + 12, nose + 18, -5, 4, 14, 26, 40, 56, 73})
        rows = [self.sphere(lam, np.full(lam.shape, rad(a))) for a in phi]
        p = loft(rows, slot, cap0=self.sphere(np.array(0.0), np.array(-math.pi / 2)), cap1=self.sphere(np.array(0.0), np.array(math.pi / 2))).rigid("head")
        nc = self.c + vec(0, -self.d, nz)
        p = thin(p, tris, lambda v: gauss(np.linalg.norm((v - nc) * vec(1, 0.6, 1), axis=1), 0.045) + 0.45 * smooth(0.06, -0.06, v[:, 1]) * smooth(self.c[2] + 0.06, self.c[2] + 0.01, v[:, 2]) + 0.25
                 + (0.45 * smooth(self.c[2] - 0.02, self.c[2] + 0.06, v[:, 2]) if bald else 0))
        p.nrm = self.normals_near(p.v, soften)
        x, z, face = np.abs(p.v[:, 0]), p.v[:, 2] - self.c[2], smooth(0.02, -0.08, p.v[:, 1])
        p.tone = 1 - face * (0.24 * gauss(x, 0.012) * gauss(z - self.nose_z + 0.019, 0.008) + 0.08 * gauss(x - self.eye[0] + 0.040, 0.013) * gauss(z - self.eye[1] - 0.006, 0.022))
        p.keep, p.hide = keep, 0.16
        # the skin has few vertices around the ear: a contact shade on one of them would smear over half the cheek
        e = self.radial(vec(1.0, 0.05, -0.045 / 0.17))
        p.calm = lerp(0.15, 1.0, smooth(0.035, 0.090, np.linalg.norm(np.abs(p.v * vec(1, 0, 0)) + p.v * vec(0, 1, 1) - e, axis=1)))
        self.real = p.bvh()[0]
        return p

    def ear(self, slot, lam=93, z=-0.045, h=0.034, w=0.022, out=0.020, tilt=12, inner=None, shade=0.80):
        """Left ear: a soft shell with a hollow. inner: slot for the hollow, the blush makes it look alive."""
        c = self.radial(vec(math.sin(rad(lam)), -math.cos(rad(lam)), z / 0.17))
        side = unit(vec(1.0, -0.30, 0.0))
        up = unit(vec(0.10, math.tan(rad(tilt)), 1.0))
        back = unit(np.cross(side, up)) * -1
        if back[1] < 0:
            back = -back
        n = 8
        a = 2 * math.pi * np.arange(n) / n
        lobe = 1 - 0.20 * smooth(0.2, 1.0, -np.sin(a))
        px, pz = np.cos(a) * w * lobe, np.sin(a) * h
        def ring(s, o, shift=0.0):
            return c + np.outer(px * s + shift, back) + np.outer(pz * s, up) + np.outer(o + 0.45 * np.maximum(px * s + shift, 0) * (o > 0), side)
        rings = [ring(0.72, -0.014), ring(0.98, out * 0.45), ring(1.0, out * 0.85), ring(0.72, out * 0.95, 0.001), ring(0.46, out * 0.45, -0.002)]
        p = loft(rings, slot, cap1=c + side * out * 0.30 - back * 0.003)
        p.keep = 0.8
        p.mat = [inner if inner and j >= 3 * n else slot for j in range(len(p.f))]
        p.tone = np.append(np.repeat([0.88, 1.0, 1.0, lerp(1.0, shade, 0.4), shade], n), shade - 0.08)
        return p.rigid("head")


# ------------------------------------------------------------------ face
class Face:
    """Collects the face pieces with their shape keys. Every vertex is a front-view point plus a lift off the skin."""
    KEYS = ("blink", "smile", "open", "brow_up", "look_l", "look_r", "look_u", "look_d")

    def __init__(self, head):
        self.h, self.parts = head, []

    def add(self, uv, lift, faces, mats, shade=None, keys=None, rnd=0.5, skin=False):
        """uv: (n, 2) model-space x, z. keys: {name: (uv, lift)}. shade: array per vertex or list of lists per face corner.
        skin: flat detail that takes the light like the skin below it (lash line, lips, blush, freckles)."""
        self.parts.append(dict(uv=np.asarray(uv, dtype=float), lift=np.broadcast_to(np.asarray(lift, dtype=float), (len(uv),)).copy(),
                               f=faces, m=mats, shade=shade, keys=keys or {}, rnd=rnd, skin=skin))

    def points(self, uv, lift):
        """Lay points on the ideal head, but never below the coarser skin mesh, or it would swallow an open mouth."""
        out = []
        for (x, z), l in zip(uv, lift):
            q = self.h.on_face(x, z, l)
            if self.h.real is not None and l > 0:
                hit = self.h.real.ray_cast(Vector((float(q[0]), self.h.c[1] - 1, float(q[2]))), Vector((0, 1, 0)))[0]
                if hit is not None:
                    q[1] = min(q[1], hit.y - max(l * 0.85, 0.0006))
            out.append(q)
        return np.array(out)

    def build(self, name="face"):
        V, F, M, S, R, base = [], [], [], [], [], 0
        NV, flat = [], []
        K = {k: [] for k in self.KEYS}
        for p in self.parts:
            v = self.points(p["uv"], p["lift"])
            V.append(v)
            NV.append(self.h.normals_near(v) if p["skin"] else np.zeros((len(v), 3)))
            forms = [v]
            for k in self.KEYS:
                if k in p["keys"]:
                    uv, lift = p["keys"][k]
                    forms.append(self.points(np.asarray(uv), np.broadcast_to(np.asarray(lift, dtype=float), (len(v),))))
                    K[k].append(forms[-1])
                else:
                    K[k].append(v)
            for i, q in enumerate(p["f"]):
                # teeth and tongue have no area until the mouth opens, so look at the shape in which the face is largest
                if max((face_area(s, q)[1] for s in forms), key=abs) > 0:
                    q = q[::-1]
                F.append(tuple(j + base for j in q))
                flat += [p["skin"]] * len(q)
                M.append(p["m"][i] if not isinstance(p["m"], str) else p["m"])
                sh = p["shade"]
                S.append([1.0] * len(q) if sh is None else [float(sh[j]) for j in q] if isinstance(sh, np.ndarray) else [float(sh[i][list(p["f"][i]).index(j)]) for j in q])
                R.append(p["rnd"])
            base += len(v)
        V = np.concatenate(V)
        me = bpy.data.meshes.new(name)
        me.from_pydata([tuple(v) for v in V], [], F)
        slots = sorted(set(M))
        for s in slots:
            me.materials.append(sw.mat(s))
        me.polygons.foreach_set("material_index", np.array([slots.index(m) for m in M], dtype=np.int32))
        me.update()
        uvl = me.uv_layers.new(name="UVMap")
        uvl.data.foreach_set("uv", np.array([(V[i][0], V[i][2]) for q in F for i in q], dtype=np.float32).ravel())
        me.shade_smooth()
        nrm = np.zeros(len(me.loops) * 3, dtype=np.float32)
        me.corner_normals.foreach_get("vector", nrm)
        nrm = np.where(np.array(flat)[:, None], np.concatenate(NV)[[i for q in F for i in q]], nrm.reshape(-1, 3))
        me.normals_split_custom_set([tuple(n) for n in nrm])
        col = np.ones((len(me.loops), 4), dtype=np.float32)
        col[:, 0] = np.array([s for q in S for s in q])
        col[:, 1] = np.array([r for q, r in zip(F, R) for _ in q])
        col[:, 2] = 0
        col[:, 3] = 0
        a = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        a.data.foreach_set("color", col.ravel())
        me.color_attributes.active_color = a
        ob = bpy.data.objects.new(name, me)
        bpy.context.collection.objects.link(ob)
        ob.shape_key_add(name="Basis", from_mix=False)
        for k in self.KEYS:
            sk = ob.shape_key_add(name=k, from_mix=False)
            sk.data.foreach_set("co", np.concatenate(K[k]).astype(np.float32).ravel())
            sk.value = 0.0
        ob["tris"] = sum(len(q) - 2 for q in F)
        return ob

    # ---- eyes
    def eyes(self, iris="eye_iris_green", w=0.0375, up=0.045, dn=0.041, p=2.35, tilt=5, iris_r=(0.0332, 0.0418), pupil=0.62, look=(-0.0018, 0.0008),
             lash=0.0062, wing=0.012, lash_slot="eye_dark", lid=0.0, dome=0.0042, bottom=0.0, shine=1.0, detail=24, fold=None, fold_shade=1.0):
        """Two big glossy eyes. lid lowers the upper edge (sleepy, old), bottom raises the lower one (smiling).
        fold: slot for the crease above the upper lid and the rim of the lower one, which seat the eye in the face.
        fold_shade: painted shade of that slot, low on dark skin."""
        for side in (1, -1):
            self._eye(side, iris, w, up, dn, p, tilt, iris_r, pupil, look, lash, wing, lash_slot, lid, dome, bottom, shine, detail, fold, fold_shade)

    def _eye(self, side, iris, w, up, dn, p, tilt, iris_r, pupil, look, lash, wing, lash_slot, lid, dome, bottom, shine, detail, fold_slot, fold_shade):
        h = self.h
        cx, cz = h.eye[0], h.c[2] + h.eye[1]
        ct, st = math.cos(rad(tilt)), math.sin(rad(tilt))
        K = detail
        top, bot = up * (1 - lid), dn * (1 - bottom)

        def to_model(uv):
            uv = np.asarray(uv, dtype=float)
            x = uv[:, 0] * ct - uv[:, 1] * st
            z = uv[:, 0] * st + uv[:, 1] * ct
            return np.stack([side * (cx + x), cz + z], axis=1)

        def outline(theta):
            """Edge of the opening as seen from the eye centre."""
            c, s = np.cos(theta), np.sin(theta)
            hh = np.where(s > 0, top, bot)
            r = (np.abs(c / w) ** p + np.abs(s / hh) ** p) ** (-1 / p)
            return np.stack([c * r, s * r], axis=-1)

        def edge_from(c0, theta):
            d = vec(math.cos(theta), math.sin(theta))
            lo, hi = 0.0, 0.2
            for _ in range(30):
                m = (lo + hi) / 2
                q = c0 + d * m
                hh = top if q[1] > 0 else bot
                lo, hi = (m, hi) if (abs(q[0]) / w) ** p + (abs(q[1]) / hh) ** p < 1 else (lo, m)
            return lo

        c0 = vec(*look)
        th = 2 * math.pi * (np.arange(K) + 0.5) / K
        dirs = np.stack([np.cos(th), np.sin(th)], axis=1)

        def disc(c, size=1.0):
            """Pupil, iris and white around the point the eye looks through. The rim of the iris hides behind the lids."""
            ro = np.array([edge_from(c, t) for t in th])
            ri = np.minimum(size / np.sqrt((np.cos(th) / iris_r[0]) ** 2 + (np.sin(th) / iris_r[1]) ** 2), ro * 0.965)
            uv = np.concatenate([[c]] + [c + dirs * r[:, None] for r in (np.minimum(ri * pupil, ri), ri * 0.88, ri, ro)])
            rel = np.sqrt((uv[:, 0] / w) ** 2 + (uv[:, 1] / np.where(uv[:, 1] > 0, top, bot)) ** 2)
            return uv, lerp(dome, -0.0012, np.clip(rel, 0, 1) ** 3.2)
        uv, lift = disc(c0)
        # the eye turned to the character's own left and right, up and down
        aside = {"look_l": vec(0.27 * w * side, 0), "look_r": vec(-0.27 * w * side, 0), "look_u": vec(0, 0.17 * up), "look_d": vec(0, -0.17 * dn)}
        turned = {k: disc(c0 + d, 0.94) for k, d in aside.items()}
        f, m, sh = [], [], []
        fall = lambda q, a, b: float(lerp(a, b, smooth(-0.75, 0.75, q[1] / top)))
        for k in range(K):
            k2 = (k + 1) % K
            f.append((0, 1 + k, 1 + k2))
            m.append("eye_dark")
            sh.append([1.0, 1.0, 1.0])
            for j in range(3):
                q = (1 + j * K + k, 1 + (j + 1) * K + k, 1 + (j + 1) * K + k2, 1 + j * K + k2)
                f.append(q)
                m.append(iris if j < 2 else "eye_white")
                if j == 0:
                    sh.append([fall(uv[i], 1.0, 0.02) for i in q])
                elif j == 1:
                    sh.append([fall(uv[i], 0.30, 0.0) for i in q])
                else:
                    sh.append([fall(uv[i], 1.0, 0.60) for i in q])

        # the closed eye: everything folds onto one soft curve
        def closed(u):
            t = np.clip(u / w, -1.15, 1.15)
            return -0.30 * bot - 0.26 * bot * (1 - t ** 2)

        def fold(q, k=1.0):
            q = np.asarray(q, dtype=float)
            return np.stack([q[:, 0], closed(q[:, 0])], axis=1)
        blink = (to_model(fold(uv)), -0.0025)
        up_uv = uv.copy()
        up_uv[:, 1] = np.where(uv[:, 1] < 0, uv[:, 1] * (1 - 0.22 * smooth(0, bot, -uv[:, 1])), uv[:, 1])
        smile = (to_model(up_uv), lift)
        wide = uv.copy()
        wide[:, 1] = np.where(uv[:, 1] > 0, uv[:, 1] * (1 + 0.05 * smooth(0, top, uv[:, 1])), uv[:, 1])
        self.add(to_model(uv), lift, f, m, sh, dict(blink=blink, smile=smile, brow_up=(to_model(wide), lift), **{k: (to_model(q), l) for k, (q, l) in turned.items()}))

        # glints: one big, one small, on the same side in both eyes because the light is the same
        for (gx, gz), (gw, gh), n in (((-0.0100, 0.0165), (0.0092, 0.0108), 12), ((0.0110, -0.0150), (0.0046, 0.0052), 8)):
            c, s = circle(n)
            at = vec(gx * side + look[0], gz + look[1])
            q = np.concatenate([[[0, 0]], np.stack([c * gw, s * gh], axis=1) * shine]) + at
            r2 = np.sqrt((q[:, 0] / w) ** 2 + (q[:, 1] / top) ** 2)
            gl = lerp(dome, -0.0012, np.clip(r2, 0, 1) ** 3.2) + np.concatenate([[0.0022], np.full(n, 0.0009)])
            gf = [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)]
            shut = np.tile([at[0], float(closed(np.array(at[0])))], (n + 1, 1))
            self.add(to_model(q), gl, gf, "eye_shine", None, dict(blink=(to_model(shut), -0.0025), brow_up=(to_model(q + vec(0, 0.0008)), gl), **{k: (to_model(q + d * 0.45), gl) for k, d in aside.items()}))

        # upper lid line: thin at the nose, thick outside, ending in a small wing
        n = 13
        a = np.linspace(rad(172), rad(-4), n)
        o = outline(a)
        t = np.linspace(0, 1, n)
        nrm2 = unit(np.stack([np.cos(a) / w, np.sin(a) / top], axis=1))
        th2 = lash * curve([(0, 0.06), (0.25, 0.60), (0.55, 0.95), (0.8, 1.15), (0.93, 0.85), (1, 0.12)], t)
        push = np.zeros((n, 2))
        push[-1] = vec(wing * 0.95, wing * 0.62)
        push[-2] = vec(wing * 0.40, wing * 0.18)
        inner = o * curve([(0, 1.0), (0.18, 0.93), (1, 0.93)], t)[:, None] + push
        outer = o + nrm2 * th2[:, None] + push * vec(1.0, 1.25)
        mid = (inner + outer) / 2
        luv = np.concatenate([inner, mid, outer])
        ll = np.concatenate([np.full(n, 0.0012), np.full(n, 0.0042), np.full(n, 0.0004)])
        ll[[0, n - 1, 2 * n - 1, n]] = 0.001
        lf = [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(2) for i in range(n - 1)]
        base = np.stack([o[:, 0], closed(o[:, 0])], axis=1)
        wingc = push * vec(0.7, -0.10)
        half = np.maximum(th2, lash * 0.35) * 0.55
        cl = np.concatenate([base + wingc + vec(0, 1) * half[:, None], base + wingc, base + wingc - vec(0, 1) * half[:, None]])
        cl = np.concatenate([base + wingc - vec(0, 1) * half[:, None], base + wingc, base + wingc + vec(0, 1) * half[:, None]])
        wl = luv.copy()
        wl[:, 1] = luv[:, 1] * (1 + 0.05 * smooth(0, top, luv[:, 1]))
        self.add(to_model(luv), ll, lf, lash_slot, None, dict(blink=(to_model(cl), np.maximum(ll, 0.0016)), brow_up=(to_model(wl), ll)), skin=True)
        if not fold_slot:
            return
        n = 8
        t = np.linspace(0, 1, n)
        for a0, a1, gap, thick, top_side in ((150, 14, lash + 0.0058, 0.0030, True), (-146, -26, 0.0012, 0.0030, False)):
            a = np.linspace(rad(a0), rad(a1), n)
            o = outline(a)
            nn = unit(np.stack([np.cos(a) / w, np.sin(a) / (top if top_side else bot)], axis=1))
            th3 = thick * curve([(0, 0.10), (0.45, 1.0), (0.80, 0.85), (1, 0.10)], t)[:, None]
            q = np.concatenate([o + nn * gap, o + nn * (gap + th3)])
            f3 = [(i, i + 1, n + i + 1, n + i) for i in range(n - 1)]
            shut = q * vec(1, 0.66) if top_side else fold(q)
            keys = dict(blink=(to_model(shut), 0.0010 if top_side else -0.0025), brow_up=(to_model(q + vec(0, 0.0035 if top_side else 0)), 0.0010))
            if not top_side:
                keys["smile"] = (to_model(np.stack([q[:, 0], q[:, 1] * (1 - 0.20 * smooth(0, bot, -q[:, 1]))], axis=1)), 0.0010)
            self.add(to_model(q), 0.0010, f3, fold_slot, np.full(len(q), fold_shade), keys, skin=True)

    # ---- brows
    def brows(self, slot, at=(0.078, 0.028), w=0.030, thick=0.0085, arch=0.007, slant=-3, lift=0.0045, taper=(0.75, 1.0, 0.45), skew=0.0):
        """Two soft wedges. at: centre relative to the head centre. slant>0 raises the outer end."""
        n = 7
        for side in (1, -1):
            t = np.linspace(-1, 1, n)
            x = at[0] + t * w
            z = self.h.c[2] + at[1] + arch * (1 - (t - 0.15) ** 2) + math.tan(rad(slant)) * t * w + (skew if side > 0 else 0)
            hh = thick / 2 * curve([(-1, taper[0]), (0, taper[1]), (1, taper[2])], t)
            hh[0] *= 0.55
            hh[-1] *= 0.35
            rows = [np.stack([side * x, z + hh * k], axis=1) for k in (-1, -0.45, 0.45, 1)]
            uv = np.concatenate(rows)
            l = np.concatenate([np.full(n, -0.0005), np.full(n, lift), np.full(n, lift), np.full(n, -0.0005)])
            for j in range(4):
                l[j * n] *= 0.4
                l[j * n + n - 1] *= 0.4
            f = [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(3) for i in range(n - 1)]
            T = np.tile(t, 4)
            raised = uv + np.stack([np.zeros(4 * n), 0.015 + 0.003 * (1 - T ** 2)], axis=1)
            happy = uv + np.stack([np.zeros(4 * n), 0.003 + 0.002 * (1 - T ** 2)], axis=1)
            shut = uv - np.stack([np.zeros(4 * n), 0.0025 * np.ones(4 * n)], axis=1)
            self.add(uv, l, f, slot, None, dict(brow_up=(raised, l), smile=(happy, l), blink=(shut, l)), rnd=0.35)

    # ---- mouth
    def mouth(self, w=0.0235, curve_up=0.0060, thick=0.0042, z=0.0, tilt=0.0, line="mouth_line", open_h=0.028, smile_w=1.55):
        """A drawn smile that can open into a real mouth shape with teeth and tongue."""
        n = 11
        t = np.linspace(-1, 1, n)
        zc = self.h.c[2] + self.h.mouth_z + z
        ends = np.sqrt(np.clip(1 - np.abs(t) ** 3.2, 0, 1))

        def rows(ww, cu, th, op, up_curve):
            """op: opening height, up_curve: how much the top edge keeps the smile."""
            x = t * ww
            mid = cu * (t ** 2 - 0.35) + tilt * t
            topz = mid + (up_curve * (1 - t ** 2))
            hh = op * np.clip(1 - np.abs(t) ** 2.4, 0, 1) ** 0.62
            o = th / 2 * (0.35 + 0.65 * ends)
            line_top = topz + o
            in_top = topz + (o * (1 if op == 0 else -0.1)) * (0 if op == 0 else 1)
            in_bot = topz - hh
            line_bot = in_bot - (o if op == 0 else o * 0.9)
            teeth = in_top - np.minimum(hh * 0.26, hh)
            tongue = in_bot + hh * 0.42 * np.clip(1 - (t / 0.86) ** 2, 0, 1)
            return np.concatenate([np.stack([x, zc + r], axis=1) for r in (line_top, in_top, teeth, tongue, in_bot, line_bot)])
        rest = rows(w, curve_up, thick, 0.0, 0.0)
        ll = np.concatenate([np.full(n, 0.0005), np.full(4 * n, 0.0020), np.full(n, 0.0005)])  # one lift for all inner rows, so nothing shows between closed lips
        f, m = [], []
        for j, s in enumerate((line, "tooth", "mouth_dark", "tongue", line)):
            for i in range(n - 1):
                f.append((j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i))
                m.append(s)
        shade = np.concatenate([np.ones(n), np.full(n, 0.75), np.ones(n), np.full(n, 0.9), np.ones(n), np.ones(n)])
        self.add(rest, ll, f, m, shade, dict(smile=(rows(w * smile_w, curve_up * 2.6, thick * 1.10, 0.0, 0.0), ll),
                                             open=(rows(w * 0.98, curve_up * 0.25, thick * 0.8, open_h, 0.004), ll)), skin=True)

    def lip(self, slot, w=0.0105, drop=0.0125, open_h=0.028, thick=0.0040, shade=0.9):
        """The soft shadow under the lower lip. It goes down with the chin when the mouth opens."""
        n = 6
        t = np.linspace(-1, 1, n)
        hh = thick / 2 * np.sqrt(np.clip(1 - t ** 2, 0, 1))
        z = self.h.c[2] + self.h.mouth_z - drop - 0.0022 * (1 - t ** 2)
        uv = np.concatenate([np.stack([t * w, z - hh], axis=1), np.stack([t * w, z + hh], axis=1)])
        self.add(uv, 0.0009, [(i, i + 1, n + i + 1, n + i) for i in range(n - 1)], slot, np.full(2 * n, shade),
                 dict(open=(uv - vec(0, open_h * 0.92), 0.0009), smile=(uv * vec(1.25, 1) - vec(0, 0.0035), 0.0009)), skin=True)

    def blush(self, slot, at=(0.104, -0.104), r=(0.020, 0.0125), tilt=0, fade=(1.0, 1.0)):
        """fade: painted shade in the middle and at the edge. On dark skin a darker edge melts into the cheek."""
        n = 12
        for side in (1, -1):
            c, s = circle(n)
            q = np.concatenate([[[0, 0]], np.stack([c * r[0], s * r[1]], axis=1) * 0.6, np.stack([c * r[0], s * r[1]], axis=1)])
            a = rad(tilt)
            q = np.stack([q[:, 0] * math.cos(a) - q[:, 1] * math.sin(a), q[:, 0] * math.sin(a) + q[:, 1] * math.cos(a)], axis=1)
            uv = np.stack([side * (at[0] + q[:, 0]), self.h.c[2] + at[1] + q[:, 1]], axis=1)
            f = [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)] + [(1 + i, 1 + n + i, 1 + n + (i + 1) % n, 1 + (i + 1) % n) for i in range(n)]
            l = np.concatenate([[0.0012], np.full(n, 0.0012), np.full(n, 0.0003)])
            sh = np.concatenate([[fade[0]], np.full(n, lerp(fade[0], fade[1], 0.45)), np.full(n, fade[1])])
            self.add(uv, l, f, slot, sh, dict(smile=(uv + vec(0, 0.004), l + 0.0006)), skin=True)

    def spots(self, slot, pts, r=0.0028, n=6):
        """Freckles, moles: small discs, mirrored positions are up to the caller."""
        for x, z, k in pts:
            c, s = circle(n)
            uv = np.concatenate([[[0, 0]], np.stack([c, s], axis=1) * r * k]) + vec(x, self.h.c[2] + z)
            self.add(uv, np.concatenate([[0.0014], np.full(n, 0.0006)]), [(0, 1 + i, 1 + (i + 1) % n) for i in range(n)], slot, skin=True)

    def wrinkles(self, slot, lines, length=0.012, thick=0.0026):
        """Laughter lines beside the eyes: (x, z, angle in degrees), mirrored."""
        t = np.linspace(-1, 1, 4)
        for side in (1, -1):
            for x, z, a in lines:
                c, s = math.cos(rad(a)), math.sin(rad(a))
                u, v = t * length / 2, 0.0012 * (1 - t ** 2)
                hh = thick / 2 * (1 - 0.85 * np.abs(t))
                rows = [np.stack([side * (x + u * c - (v + k * hh) * s), self.h.c[2] + z + u * s + (v + k * hh) * c], axis=1) for k in (-1, 1)]
                self.add(np.concatenate(rows), 0.0011, [(i, i + 1, 5 + i, 4 + i) for i in range(3)], slot, skin=True)

    def plaster(self, slot, at, w=0.030, h=0.011, tilt=0):
        """Small sticking plaster."""
        a = rad(tilt)
        q = np.array([(-1, -1), (-0.4, -1), (0.4, -1), (1, -1), (1, 1), (0.4, 1), (-0.4, 1), (-1, 1)]) * vec(w / 2, h / 2)
        q[[0, 3, 4, 7], 1] *= 0.7
        q = np.stack([q[:, 0] * math.cos(a) - q[:, 1] * math.sin(a), q[:, 0] * math.sin(a) + q[:, 1] * math.cos(a)], axis=1)
        self.add(q + vec(at[0], self.h.c[2] + at[1]), 0.0022, [(0, 1, 6, 7), (1, 2, 5, 6), (2, 3, 4, 5)], slot)


# ------------------------------------------------------------------ headwear
def around(head, front, back, lift, n=20, shift=0.0):
    """Ring of points round the head: elevation goes from `front` to `back` degrees. lift: number or function(longitude)."""
    la = np.linspace(0, 360, n, endpoint=False)
    return np.array([head.at(a if a <= 180 else a - 360, lerp(front, back, (1 - math.cos(rad(a))) / 2) + shift, lift(a) if callable(lift) else lift) for a in la])


def headband(head, front, back, slot, width=0.030, lift=0.030, thick=0.006, n=20):
    """Strap or band around the head, above the hair."""
    lo, hi = around(head, front, back, lift, n, -math.degrees(width / 0.19) / 2), around(head, front, back, lift, n, math.degrees(width / 0.19) / 2)
    mid = (lo + hi) / 2
    out = unit(mid - head.c)
    rings = [lo - out * 0.012, lo * 0.86 + hi * 0.14 + out * thick, hi * 0.86 + lo * 0.14 + out * thick, hi - out * 0.012]
    p = loft(rings, slot)
    p.crease = (180, 60)
    return p.rigid("head")


def goggles(head, front=36, back=6, lift=0.034, rim="metal_brass", glass="lens", strap="leather_dark", r=0.036, apart=0.043, n=11):
    """Round flying goggles pushed up on the forehead."""
    parts = [headband(head, front, back, strap, 0.026, lift, 0.005)]
    for s in (1, -1):
        la = math.degrees(math.asin(s * apart / 0.172))
        o = head.at(la, front, lift + 0.004)
        out = unit(o - head.c + vec(0, 0, -0.01))
        side = unit(np.cross(UP, out))
        up = np.cross(out, side)
        c, k = circle(n, math.pi / 2)
        ring = lambda q, h: o + np.outer(c * q, side) + np.outer(k * q, up) + out * h
        parts.append(loft([ring(r * 0.92, -0.016), ring(r * 1.04, 0.004), ring(r * 1.02, 0.014), ring(r * 0.80, 0.015), ring(r * 0.74, 0.009)], rim).rigid("head"))
        parts.append(loft([ring(r * 0.76, 0.009), ring(r * 0.42, 0.0125)], glass, cap1=o + out * 0.0135).rigid("head"))
    b = [head.at(a, front, lift + 0.012) for a in (4.5, 0, -4.5)]
    parts.append(loft(limb_rings(b, [0.006, 0.007, 0.006], 5, UP), rim).rigid("head"))
    parts[0].wear = 0.4
    return parts


# ------------------------------------------------------------------ hair
def hairline(keys):
    """keys: [(longitude 0..180, elevation)] in degrees -> function of longitude (radians). Use negative longitudes for an uneven line."""
    if min(k[0] for k in keys) < 0:
        ks = sorted(keys)
        return lambda la: np.radians(curve(ks, np.degrees(la)))
    ks = sorted(keys)
    return lambda la: np.radians(curve(ks, np.abs(np.degrees(la))))


def cap(head, line, pole=(0, 0, 1), slot="hair_brown", thick=0.022, clumps=14, per=2, rings=7, ridge=0.006, twist=0.0, volume=None, tuck=0.015, ragged=0.10,
        seed=1, end=0.80, rnd=None, spread=None, even=1, groove=0.38, press=None):
    """Sculpted hair shell that grows from a pole (whorl, bun or ponytail) to the hairline, in soft clumps.

    line: function longitude -> elevation of the hairline. volume(d) -> extra thickness for unit direction d.
    press(d) -> 0..1 flattens the hair under a hat."""
    rng = random.Random(seed)
    P = unit(np.asarray(pole, dtype=float))
    A = unit(np.cross(P, vec(1, 0, 0)))
    if A @ FRONT < 0:
        A = -A
    B = np.cross(P, A)
    n = clumps * per
    jit = [rng.uniform(-0.28, 0.28) * 2 * math.pi / clumps for _ in range(clumps)]
    size = [rng.uniform(0.75, 1.25) for _ in range(clumps)]
    al, rise, reach = [], [], []
    for c in range(clumps):
        a0 = 2 * math.pi * c / clumps + jit[c]
        a1 = 2 * math.pi * (c + 1) / clumps + jit[(c + 1) % clumps]
        for k in range(per):
            u = k / per
            al.append(a0 + (a1 - a0) * u)
            h = math.sin(math.pi * u)
            rise.append(h * size[c])
            reach.append((h - 0.5) * ragged * size[c])
    al, rise, reach = np.array(al), np.array(rise), np.array(reach)
    if spread is not None:
        al = np.array([spread(a) for a in al])

    def direction(a, b):
        return math.cos(b) * P + math.sin(b) * (math.cos(a) * A + math.sin(a) * B)

    def limit(a):
        lo, hi = 0.05, math.pi
        for b in np.linspace(0.1, math.pi, 90):
            d = direction(a, b)
            if math.asin(max(-1, min(1, d[2]))) < line(math.atan2(d[0], -d[1])):
                hi = b
                break
            lo = b
        for _ in range(16):
            m = (lo + hi) / 2
            d = direction(a, m)
            lo, hi = (lo, m) if math.asin(max(-1, min(1, d[2]))) < line(math.atan2(d[0], -d[1])) else (m, hi)
        return lo
    lim = np.array([limit(a) for a in al])
    for _ in range(even):
        lim = (np.roll(lim, 1) + 2 * lim + np.roll(lim, -1)) / 4
    lim = lim * (1 + reach)
    ts = [0.12, 0.32, 0.54, 0.75, 0.90, 0.98, 1.0][-rings:] if rings <= 7 else list(np.linspace(0.08, 0.84, rings - 3)) + [0.93, 0.985, 1.0]
    R = []
    for t in ts:
        pr = 1.0 if t < end else math.sqrt(max(0.0, 1 - ((t - end) / (1 - end)) ** 2))
        ring = []
        for i in range(n):
            b = lim[i] * t
            d = direction(al[i] + twist * t * (1 - t), b)
            th = thick + (volume(d) if volume else 0.0)
            hgt = (th + ridge * (rise[i] - 0.4) * smooth(0.05, 0.45, t)) * pr - tuck * (1 - pr)
            if press:
                hgt = lerp(min(hgt, 0.006), hgt, press(d))
            ring.append(head.radial(d, hgt))
        R.append(np.array(ring))
    tip = head.radial(P, (thick + (volume(P) if volume else 0.0)) * (press(P) if press else 1.0))
    p = loft(R, slot, cap0=tip, rnd=rnd)
    if rnd is None:
        tint = [rng.uniform(0.25, 0.75) for _ in range(clumps)]
        faces = len(p.f)
        side = n * (len(R) - 1)
        p.rnd = [tint[(j % n) // per] for j in range(side)] + [tint[j // per] for j in range(faces - side)]
    p.crease = (22, 180)
    t = np.repeat(ts, n)
    p.tone = np.append(1 - groove * (1 - np.tile(np.clip(rise, 0, 1), len(ts))) * smooth(0.15, 0.55, t), 1.0)
    return p.rigid("head")


def settle(head, line, q, split=0.0, under=0.012):
    """A strand that lies on other hair must not hover above it: from behind one looks into the dark gap, and at some distance the
    gap turns into black dots along the outline. Both edges and the underside sink into the hair; where the strand leaves the
    hairline they come up again. line: the same function that cap() got."""
    n, low = (8, (0, 6, 7)) if split else (6, (0, 4, 5))
    rings = (len(q.v) - 2) // n
    for i in [k * n + j for k in range(rings) for j in low] + [rings * n]:
        d = q.v[i] - head.c
        far = float(np.linalg.norm(d))
        d = d / far
        skull = float(np.linalg.norm(head.radial(d) - head.c))
        above = math.degrees(math.asin(max(-1.0, min(1.0, d[2]))) - line(math.atan2(d[0], -d[1])))
        deep = under - (0.004 if i % n == n - 1 else 0.0)
        q.v[i] = head.c + d * (skull + lerp(far - skull, min(far - skull, deep), float(smooth(-1.0, 7.0, above))))
    return q


def wisps(head, line, slot, rows, width=0.046, thick=0.014, segs=5):
    """Short strands over the nape. rows: [(longitude, elevation) from the root to the tip, tint]. The root starts inside the hair and
    comes out slowly, the tip runs out long and thin and turns back towards the neck, so it slips behind a scarf."""
    out = []
    for i, (path, rnd) in enumerate(rows):
        lift = np.interp(np.linspace(0, 1, len(path)), [0, 0.45, 0.8, 1], [0.002, 0.014, 0.012, 0.007])
        q = lock([head.at(a, b, h) for (a, b), h in zip(path, lift)], width * (1.0 if i % 2 == 0 else 0.86), thick, slot, center=head.c, segs=segs,
                 profile=((0, 0.14), (0.34, 1.0), (0.64, 0.74), (0.84, 0.40), (1, 0.0)), rnd=rnd)
        out.append(settle(head, line, q).rigid("head"))
    return out


def nape_hair(head, rig, line, slot, neck=0.053, cy=0.005, tip=0.012, side=62, clumps=6, lift=0.009, ridge=0.006, ragged=0.012, bow=0.0, seed=3):
    """The hair between the cap and the collar. The skull ends about 5 cm above the collar; a hairline that stops on the skull leaves
    a bare ball of skin under a cap. This layer comes out from under the cap, runs down the back of the neck and ends in short points
    that lie on the skin. It bends with the neck, so nothing opens when the head looks down.

    line: the function that cap() got. tip: height of the points above the neck joint. side: how far it reaches around the neck, in
    degrees from the back. bow: lifts the points towards the ears, for people who wear no collar. Few big uneven points look like
    strands, many small ones like a saw."""
    rng = random.Random(seed)
    n = clumps * 2 + 1
    size = [rng.uniform(0.75, 1.25) for _ in range(n)]
    reach = [rng.uniform(0.35, 1.5) for _ in range(n)]
    rows = [[] for _ in range(5)]
    # where the hairline comes down behind the ear: there the outer edge of this layer leaves the cap, without a corner in front of it
    ear = next((l for l in range(96, 180) if math.degrees(float(line(rad(l)))) < -43), 124)
    rise = np.array([size[k] if k % 2 else 0.0 for k in range(n)])
    for k, u in enumerate(np.linspace(-1, 1, n)):
        shift = rng.uniform(-2.5, 2.5) if 0 < k < n - 1 else 0.0
        a, b, c = (180 + u * q + shift for q in (side, 181 - ear, 177 - ear))
        way = vec(math.sin(rad(a)), -math.cos(rad(a)), 0)
        on = lambda z, r: vec(0, cy, z) + way * r
        rim = k in (0, n - 1)  # the two outer edges sink into the skin
        up = -0.004 if rim else lift + ridge * (rise[k] - 0.4)
        foot = head.at(a, -66)[2] - 0.010
        end = rig.neck + tip + bow * u * u + ragged * (0.5 if k % 2 == 0 else 0.5 - reach[k])
        start = math.degrees(float(line(rad(c if c <= 180 else c - 360)))) + 18  # well under the ragged edge of the cap
        rows[0].append(head.at(c, start, 0.003))
        rows[1].append(head.at(b, (start - 66) / 2 - 2, up))
        rows[2].append(on(foot, neck + up + (0.0 if rim else 0.003)))
        rows[3].append(on(lerp(foot, end, 0.55), neck + up * 0.85))
        rows[4].append(on(end, neck + (0.0015 if k % 2 else -0.003)))
    p = loft([np.array(r) for r in rows], slot, loop=False, out=-FRONT)
    tint = [rng.uniform(0.25, 0.75) for _ in range(clumps)]
    p.rnd = [tint[(i % (n - 1)) // 2] for i in range(len(p.f))]
    p.tone = np.tile(1 - 0.34 * (1 - np.clip(rise, 0, 1)), 5)
    p.crease = (24, 180)
    p.hide = 0.03

    def bend(P):
        w = {k: np.asarray(v, dtype=float) for k, v in rig.trunk(P[:, 2]).items()}
        k = smooth(neck + 0.012, neck + 0.026, np.hypot(P[:, 0], P[:, 1] - cy))  # what lies on the skull stays with the skull
        w = {b: v * (1 - k) for b, v in w.items()}
        w["head"] = w["head"] + k
        return w
    return p.skin(bend)


def lock(pts, width, thick, slot, up=None, segs=7, sides=0, profile=((0, 0.55), (0.35, 1.0), (0.7, 0.72), (1, 0.0)), rnd=None, round_=0.9, center=None, tip=0.0, twist=0.0,
         flat=0.35, split=0.0, ridges=0, depth=0.10):
    """Chunky tapered hair strand along a curve. up: outward direction (array) or None to point away from center.
    The underside is flatter than the top, so strands lie on the head like modelled clay. sides=0 puts five points on
    top and one below; give a number for strands that are seen from all around.
    split: a groove along the top, that far from the middle (-1..1), so one strand reads as two. ridges: grooves all around."""
    P = spline(pts, segs)
    T = tangents(P)
    out = unit(P - np.asarray(center)) if up is None else np.broadcast_to(np.asarray(up, dtype=float), P.shape)
    N = unit(out - T * (out * T).sum(1)[:, None])
    B = np.cross(T, N)
    if twist:
        a = np.radians(np.linspace(0, twist, segs))[:, None]
        N, B = N * np.cos(a) + B * np.sin(a), B * np.cos(a) - N * np.sin(a)
    t = np.linspace(0, 1, segs)
    pr = curve(list(profile), t)
    a = 2 * math.pi * np.arange(sides) / sides if sides else np.radians([0, 45, 90, 135, 180, 270])
    dent = np.ones(len(a))
    if split and not sides:
        g = math.degrees(math.acos(max(-0.6, min(0.6, split))))
        a = np.radians([0, g * 0.42, g - 17, g, g + 17, 180 - (180 - g) * 0.42, 180, 270])
        dent = np.array([1, 1, 1.03, 0.78, 1.03, 1, 1, 1])
    elif ridges:
        dent = 1 + depth * np.cos(ridges * a)
    c, s = np.cos(a) * dent, np.sin(a) * dent
    s = np.where(s < 0, s * flat, s)
    rings = []
    last = segs if pr[-1] > 0.02 else segs - 1
    for i in range(last):
        w = width / 2 * pr[i]
        h = thick * pr[i] ** 0.8
        rings.append(P[i] + np.outer(c * w, B[i]) + np.outer(s * h, N[i]))
    p = loft(rings, slot, cap0=0.0, cap1=P[-1] if last < segs else tip, rnd=rnd)
    p.crease = (30, 95)
    # painted shade: darker roots and undersides, light along the crest
    side = 1 - 0.36 * (1 - np.clip(np.sin(a) * 1.4, 0, 1)) if not ridges else 1 - 0.16 * (1 - np.sin(a)) - 0.20 * (dent < 1)
    if split and not sides:
        side = side - 0.34 * (dent < 0.9)
    k = np.tile(side, last)
    k = k * lerp(0.74, 1.0, smooth(0.0, 0.40, np.repeat(t[:last], len(a))))
    p.tone = np.concatenate([k, [k[0], 1.0]])
    return p
