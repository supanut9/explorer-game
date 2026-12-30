"""Trees, bushes and ferns with three levels of detail each.

    blender -b --factory-startup -t 4 -P tools/art/blender/trees.py -- tree_oak_a bush_round

Leaves are small cards. What the game's leaf shader needs is baked into each vertex:
  colour  R shade, G random per card, B flutter, A sway (0 at the root, 1 at the crown top)
  UV0 leaf picture, UV1+UV2.x card centre in Unity space, UV2.y card size  (lets the shader turn cards to the camera)
  normals point out of the crown, so a pile of cards is lit like one soft volume.
"""
import json
import math
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils import Matrix, Quaternion, Vector  # noqa: E402

import swlib as sw  # noqa: E402

FOLIAGE = os.path.join(sw.ROOT, "Assets", "Art", "Textures", "Foliage")
LEAF = {  # material slot -> (texture, preview tint)
    "leaf_oak": ("leaves_oak", "#7FB23A"), "leaf_birch": ("leaves_birch", "#A6C84B"), "leaf_maple": ("leaves_maple", "#E8703A"),
    "leaf_cherry": ("leaves_cherry", "#F7B4C8"), "leaf_apple": ("leaves_oak", "#6FA63A"), "leaf_bush": ("leaves_bush", "#6E9E3C"),
    "leaf_pine": ("needles_pine", "#3F7A4E"), "leaf_palm": ("palm_frond", "#6DAA45"), "leaf_fern": ("fern", "#6FA83F"),
    "leaf_giant": ("leaves_giant", "#8FD05A"), "leaf_flower": ("leaves_bush", "#C98BD0"), "leaf_ivy": ("ivy", "#5E9A3E"),
}
BARK = {"bark_oak": "#7A5A41", "bark_birch": "#E4DED0", "bark_pine": "#8A5C40", "bark_cherry": "#6B4A40", "bark_palm": "#A08560", "fruit_red": "#D8433B", "fruit_orange": "#F0933A", "coconut": "#6B4A30"}


def U(v):
    """Blender position -> Unity position."""
    return (-v[0], v[2], -v[1])


class Buf:
    def __init__(self):
        self.v, self.f, self.uv, self.c1, self.c2, self.col, self.n, self.m, self.mats = [], [], [], [], [], [], [], [], []

    def slot(self, name):
        if name not in self.mats:
            self.mats.append(name)
        return self.mats.index(name)

    def quad(self, pts, uvs, normals, cols, centre, size, mat):
        b = len(self.v)
        self.v += [tuple(p) for p in pts]
        self.f.append(tuple(range(b, b + len(pts))))
        self.uv += uvs
        cu = U(centre)
        self.c1 += [(cu[0], cu[1])] * len(pts)
        self.c2 += [(cu[2], size)] * len(pts)
        self.col += cols
        self.n += [tuple(n) for n in normals]
        self.m.append(self.slot(mat))

    def tube(self, pts, radii, sides, mat, height, flare=0.0, rnd=0.5, shade=None):
        """Trunk or branch. U runs around, V along, both in metres."""
        n = len(pts)
        tan = [(pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(n)]
        u = tan[0].cross(Vector((0, 1, 0)) if abs(tan[0].y) < 0.9 else Vector((1, 0, 0))).normalized()
        rings, ln = [], 0.0
        circ = max(round(2 * math.pi * max(radii) / 0.6), 1) * 0.6
        for i in range(n):
            if i:
                u = (tan[i - 1].rotation_difference(tan[i]) @ u).normalized()
                ln += (pts[i] - pts[i - 1]).length
            w = tan[i].cross(u)
            ring = []
            for k in range(sides + 1):
                a = 2 * math.pi * (k % sides) / sides
                r = radii[i] * (1 + flare * math.exp(-max(pts[i].z, 0) / 0.32) * (0.7 + 0.5 * math.sin(a * 3 + 1)))
                d = u * math.cos(a) + w * math.sin(a)
                ring.append((pts[i] + d * r, d, (k / sides * circ, ln)))
            rings.append(ring)
        s = self.slot(mat)
        for i in range(n - 1):
            for k in range(sides):
                q = [rings[i][k], rings[i][k + 1], rings[i + 1][k + 1], rings[i + 1][k]]
                b = len(self.v)
                for p, d, uv in q:
                    self.v.append(tuple(p))
                    self.uv.append(uv)
                    self.n.append(tuple(d))
                    self.c1.append((0, 0))
                    self.c2.append((0, 0))
                    h = max(p.z, 0) / height
                    ao = 0.55 + 0.45 * min(p.z / 0.8, 1) if shade is None else shade(p)
                    self.col.append((ao, rnd, 0, h ** 1.6))
                self.f.append((b, b + 1, b + 2, b + 3))
                self.m.append(s)

    def ball(self, c, r, mat, height, sides=7, rings=5, stretch=1.0):
        s = self.slot(mat)
        rnd = random.random()
        for i in range(rings):
            for k in range(sides):
                b = len(self.v)
                for di, dk in ((0, 0), (0, 1), (1, 1), (1, 0)):
                    t, a = math.pi * (i + di) / rings, 2 * math.pi * (k + dk) / sides
                    d = Vector((math.sin(t) * math.cos(a), math.sin(t) * math.sin(a), -math.cos(t)))
                    p = c + Vector((d.x, d.y, d.z * stretch)) * r
                    self.v.append(tuple(p))
                    self.n.append(tuple(d))
                    self.uv.append((a * r, t * r))
                    self.c1.append((0, 0))
                    self.c2.append((0, 0))
                    self.col.append((0.75 + 0.25 * d.z, rnd, 0, (max(p.z, 0) / height) ** 1.6))
                self.f.append((b, b + 1, b + 2, b + 3))
                self.m.append(s)

    def apple(self, c, r, mat, height, bark, leaf, rng, sides=10):
        """An apple on its tree: dimple above and below, a stem that ends between leaves, no two of the same red. c: its middle, r: half its width."""
        s, rnd = self.slot(mat), random.random()                           # the one die the plain ball threw
        lean = Vector((rng.uniform(-0.20, 0.20), rng.uniform(-0.20, 0.20), 1)).normalized()
        turn = Vector((0, 0, 1)).rotation_difference(lean)
        deep, cheek, a0 = rng.choice((1.0, 0.92, 0.80)), rng.uniform(0, 2 * math.pi), rng.uniform(0, 2 * math.pi)
        sway = (max(c.z, 0) / height) ** 1.6
        rows = [(0.0, -0.64, 0.42, (0.0, -1.0)), (0.44, -0.88, 0.62, (0.36, -0.93)), (0.90, -0.36, 0.84, (0.90, -0.44)), (1.0, 0.26, 0.97, (0.98, 0.20)), (0.60, 0.82, 1.0, (0.46, 0.89)), (0.0, 0.50, 0.25, (0.0, 1.0))]
        if sides < 9:
            rows = [rows[1], rows[3], rows[4], rows[5]]                    # far away: open below
        ring = []
        for q, z, shade, (nr, nz) in rows:
            row = []
            for k in range(sides + 1):
                a = a0 + 2 * math.pi * (k % sides) / sides
                knob = 0.045 * math.cos(5 * a) if abs(z) > 0.7 else 0.0
                d = Vector((math.cos(a), math.sin(a), 0))
                blush = max(0.0, math.cos(a - cheek)) * (0.9 if z > 0 else 0.3) if q else 0.0
                row.append((tuple(c + turn @ (d * q * (1 + knob) + Vector((0, 0, z + knob * (1 if z > 0 else -1)))) * r), tuple(turn @ Vector((d.x * nr, d.y * nr, nz)).normalized()),
                            (a * r, (z + 1) * r), (shade * deep, rnd, blush, sway)))
            ring.append(row)
        for lo, hi in zip(ring, ring[1:]):
            for k in range(sides):
                face = [lo[k], lo[k + 1], hi[k + 1], hi[k]]
                if lo[k][0] == lo[k + 1][0]:
                    face = [lo[k], hi[k + 1], hi[k]]
                elif hi[k][0] == hi[k + 1][0]:
                    face = [lo[k], lo[k + 1], hi[k]]
                b = len(self.v)
                for p, n, uv, col in face:
                    self.v.append(p)
                    self.n.append(n)
                    self.uv.append(uv)
                    self.c1.append((0, 0))
                    self.c2.append((0, 0))
                    self.col.append(col)
                self.f.append(tuple(range(b, b + len(face))))
                self.m.append(s)
        foot, tip = c + turn @ Vector((0, 0, r * 0.50)), c + turn @ Vector((r * 0.10, 0, r * 1.45))
        first = len(self.col)
        self.tube([foot, tip], [r * 0.10, r * 0.07], 3, bark, height, rnd=0.4, shade=lambda p: 0.75)
        for i in range(first, len(self.col)):                              # the stem moves with its apple, not by its own height
            self.col[i] = (*self.col[i][:3], sway)
        if sides > 8:
            look = Vector((math.cos(cheek), math.sin(cheek), 0.55)).normalized()
            card(self, tip + Vector((0, 0, r * 0.35)), r * 2.3, look, (look + Vector((0, 0, 0.5))).normalized(), (0.85, rng.random(), 1.0, sway), leaf, rng)

    def obj(self, name):
        me = bpy.data.meshes.new(name)
        me.from_pydata(self.v, [], self.f)
        for i, m in enumerate(self.mats):
            me.materials.append(material(m))
        me.polygons.foreach_set("material_index", np.array(self.m, np.int32))
        for nm, d in (("UVMap", self.uv), ("Centre", self.c1), ("CentreSize", self.c2)):
            me.uv_layers.new(name=nm).data.foreach_set("uv", np.array(d, np.float32).ravel())
        a = me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        a.data.foreach_set("color", np.clip(np.array(self.col, np.float32), 0, 1).ravel())
        me.color_attributes.active_color = a
        me.shade_smooth()
        me.normals_split_custom_set([Vector(n).normalized() for n in self.n])
        me.update()
        ob = bpy.data.objects.new(name, me)
        bpy.context.collection.objects.link(ob)
        return ob

    def tris(self):
        return sum(len(f) - 2 for f in self.f)


def material(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    b = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Roughness"].default_value = 0.9
    tint = LEAF[name][1] if name in LEAF else BARK[name]
    rgb = sw._hex(tint)
    vc = nt.nodes.new("ShaderNodeVertexColor")
    vc.layer_name = "Col"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(vc.outputs[0], sep.inputs[0])
    mul = nt.nodes.new("ShaderNodeVectorMath")
    mul.operation = "SCALE"
    mul.inputs[0].default_value = rgb
    k = nt.nodes.new("ShaderNodeMath")
    k.operation = "MULTIPLY_ADD"
    k.inputs[1].default_value, k.inputs[2].default_value = 0.35, 0.80
    nt.links.new(sep.outputs[1], k.inputs[0])
    k2 = nt.nodes.new("ShaderNodeMath")
    k2.operation = "MULTIPLY"
    nt.links.new(k.outputs[0], k2.inputs[0])
    nt.links.new(sep.outputs[0], k2.inputs[1])
    nt.links.new(k2.outputs[0], mul.inputs["Scale"])
    nt.links.new(mul.outputs[0], b.inputs["Base Color"])
    if name in LEAF:
        path = os.path.join(FOLIAGE, LEAF[name][0] + "_a.png")
        im = bpy.data.images.load(path) if os.path.exists(path) else placeholder(name)
        t = nt.nodes.new("ShaderNodeTexImage")
        t.image = im
        cut = nt.nodes.new("ShaderNodeMath")
        cut.operation = "GREATER_THAN"
        cut.inputs[1].default_value = 0.4
        nt.links.new(t.outputs["Alpha"], cut.inputs[0])
        nt.links.new(cut.outputs[0], b.inputs["Alpha"])
        m.surface_render_method = "DITHERED"
    return m


def placeholder(name):
    """Stand-in leaf spray until the painted textures exist."""
    n = 128
    y, x = np.mgrid[0:n, 0:n] / (n - 1) * 2 - 1
    rng = np.random.default_rng(3)
    a = np.zeros((n, n))
    if "palm" in name or "fern" in name:
        w = 0.75 * np.sin(np.clip((y + 1) / 2, 0, 1) * math.pi) ** 0.6
        a = ((np.abs(x) < w) & ((np.mod(np.abs(x) * 0.7 - y, 0.16) < 0.11) | (np.abs(x) < 0.04))).astype(float)
    elif "pine" in name:
        w = 0.8 * (1 - (x + 1) / 2) ** 0.6
        a = ((np.abs(y) < w) & ((np.mod(np.abs(y) * 0.8 + x, 0.12) < 0.08) | (np.abs(y) < 0.05))).astype(float)
    else:
        for _ in range(46):
            r, t = 0.78 * math.sqrt(rng.random()), rng.random() * 6.28
            cx, cy, an = r * math.cos(t), r * math.sin(t), rng.random() * 6.28
            u, v = (x - cx) * math.cos(an) + (y - cy) * math.sin(an), -(x - cx) * math.sin(an) + (y - cy) * math.cos(an)
            a = np.maximum(a, ((u / 0.20) ** 2 + (v / 0.10) ** 2 < 1) * 1.0)
    im = bpy.data.images.new(name + "_ph", n, n, alpha=True)
    im.pixels.foreach_set(np.stack([np.ones_like(a)] * 3 + [a], -1).astype(np.float32).ravel())
    return im


# ------------------------------------------------------------------ growing
def grow(p, d, length, r0, r1, n, bend, lift, rng):
    pts, rad = [Vector(p)], [r0]
    d = Vector(d).normalized()
    for i in range(n):
        d = (d + Vector((rng.gauss(0, bend), rng.gauss(0, bend), rng.gauss(0, bend * 0.5) + lift))).normalized()
        pts.append(pts[-1] + d * (length / n))
        rad.append(r0 + (r1 - r0) * (i + 1) / n)
    return pts, rad


def on_sphere(rng, up_bias=0.0):
    while True:
        v = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(up_bias, 1)))
        if v.length > 1e-3:
            return v.normalized()


def card(buf, c, size, facing, normal, col, mat, rng, spread=0.45, roll=None, aspect=1.0):
    """A leaf card centred on c, looking along `facing`."""
    f = facing.normalized()
    r = f.cross(Vector((0, 0, 1)) if abs(f.z) < 0.95 else Vector((0, 1, 0))).normalized()
    u = r.cross(f).normalized()
    a = rng.uniform(0, 2 * math.pi) if roll is None else roll
    r, u = r * math.cos(a) + u * math.sin(a), u * math.cos(a) - r * math.sin(a)
    h = size / 2
    corner = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    pts = [c + r * x * h * aspect + u * y * h for x, y in corner]
    ns = [(normal + (r * x + u * y) * spread * 0.5).normalized() for x, y in corner]
    buf.quad(pts, [((x + 1) / 2, (y + 1) / 2) for x, y in corner], ns, [col] * 4, c, size, mat)


def crown(buf, blobs, centre, radius, height, mat, cards, size, rng, keep=1.0, grow_size=1.0):
    """Cover every blob (centre, r) with outward-facing cards. Returns where they are and which way they look."""
    leaves = []
    total = sum(b[1] ** 2 for b in blobs)
    for bc, br in blobs:
        n = max(3, round(cards * keep * br * br / total))
        for i in range(n):
            z = 1 - 1.75 * (i + rng.random()) / n
            a = i * 2.399963 + rng.uniform(-0.4, 0.4)
            s = math.sqrt(max(0, 1 - z * z))
            d = Vector((s * math.cos(a), s * math.sin(a), z))
            p = bc + Vector((d.x, d.y, d.z * 0.86)) * br * rng.uniform(0.72, 1.0)
            if any((p - oc).length < orad * 0.62 for oc, orad in blobs if oc is not bc):
                continue
            out = (p - centre)
            nrm = (out.normalized() * 0.50 + d * 0.62 + Vector((0, 0, 0.12))).normalized()
            depth = min(out.length / radius, 1)
            ao = (0.42 + 0.58 * sw_smooth(0.30, 0.95, depth)) * (0.74 + 0.26 * (d.z * 0.5 + 0.5))
            face = (d + on_sphere(rng) * 0.42).normalized()
            card(buf, p, size * grow_size * rng.uniform(0.82, 1.22), face, nrm, (ao, rng.random(), 1.0, min(1, max(p.z, 0) / height) ** 1.6), mat, rng)
            leaves.append((p, d))
    return leaves


def sw_smooth(a, b, x):
    t = max(0, min(1, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def simplify(pts, rad, keep):
    idx = sorted(set([0, len(pts) - 1] + [round(i * (len(pts) - 1) / max(keep - 1, 1)) for i in range(keep)]))
    return [pts[i] for i in idx], [rad[i] for i in idx]


LODS = [dict(sides=(9, 6, 4), pts=(9, 6, 3), cards=1.0, size=1.0, depth=3), dict(sides=(6, 4, 3), pts=(5, 3, 2), cards=0.46, size=1.42, depth=2), dict(sides=(4, 3, 3), pts=(3, 2, 2), cards=0.15, size=2.25, depth=1)]


def broadleaf(name, seed, height, trunk_r, trunk_h, spread, bark, leaf, cards, size, main=6, flat=0.8, lean=0.05, bend=0.10, blob=(1.15, 1.7), top=True, low=0.0, stems=1, fruit=None, curl=0.16, flare=0.55):
    """Round-crowned tree: trunk, main limbs, twigs, and a leafy blob on every tip."""
    rng = random.Random(seed)
    limbs, blobs = [], []
    crown_c = Vector((0, 0, trunk_h + (height - trunk_h) * 0.45))
    for st in range(stems):
        a0 = st / stems * 2 * math.pi + rng.random()
        base = Vector((math.cos(a0), math.sin(a0), 0)) * (0.28 if stems > 1 else 0)
        d0 = Vector((math.cos(a0) * lean, math.sin(a0) * lean, 1))
        tr = trunk_r * (0.72 if stems > 1 else 1)
        pts, rad = grow(base - Vector((0, 0, 0.35)), d0, height * 0.80 + 0.35, tr, tr * 0.22, 9, bend * 0.55, 0.05, rng)
        limbs.append((pts, rad, 0))
        for i in range(main):
            t = trunk_h / height / 0.80 + (1 - trunk_h / height / 0.80) * (i / main) * 0.86
            k = min(int(t * 9), 8)
            p = pts[k].lerp(pts[k + 1], t * 9 - k)
            a = a0 + i * 2.39996 + rng.uniform(-0.3, 0.3)
            up = 0.42 + 0.75 * i / main - low
            ln = spread * (1.0 - 0.40 * i / main) * rng.uniform(0.82, 1.1)
            bp, br = grow(p, Vector((math.cos(a), math.sin(a), up)), ln, rad[k] * 0.62, rad[k] * 0.16, 6, curl, 0.07 - low * 0.05, rng)
            limbs.append((bp, br, 1))
            blobs.append((bp[-1].copy(), rng.uniform(*blob)))
            for j in range(2):
                q = bp[3 + j]
                side = 1 if j else -1
                sd = Vector((math.cos(a + side * 0.95), math.sin(a + side * 0.95), 0.45 - low * 0.4))
                tp, trd = grow(q, sd, ln * rng.uniform(0.34, 0.52), br[3 + j] * 0.6, 0.015, 3, curl, 0.08, rng)
                limbs.append((tp, trd, 2))
                blobs.append((tp[-1].copy(), rng.uniform(*blob) * 0.80))
        if top:
            blobs.append((pts[-1].copy() + Vector((0, 0, blob[0] * 0.3)), blob[1] * 1.02))
    for i, (c, r) in enumerate(blobs):
        c.z = crown_c.z + (c.z - crown_c.z) * flat
    crown_r = max((c - crown_c).length + r for c, r in blobs) * 0.96
    out = []
    for li, L in enumerate(LODS):
        buf = Buf()
        for pts, rad, lv in limbs:
            if lv < L["depth"]:
                a, b = simplify(pts, rad, L["pts"][lv])
                buf.tube(a, b, L["sides"][lv], bark, height, flare if lv == 0 else 0, rnd=0.5)
        r2 = random.Random(seed + 77)
        leaves = crown(buf, blobs if li < 2 else merge(blobs), crown_c, crown_r, height, leaf, cards, size, r2, L["cards"], L["size"])
        if fruit and li == 0:
            # Every fruit hangs from a tuft of leaves on the outside that is really there, a hand's breadth below its middle.
            r3 = random.Random(seed + 5)
            outer = [(p, d) for p, d in leaves if d.z < 0.5 and (p - crown_c).length > crown_r * 0.55]
            hang = []
            while len(hang) < fruit[1] and outer:
                p, d = outer.pop(r3.randrange(len(outer)))
                q = p + Vector((d.x, d.y, 0)) * 0.10 + Vector((0, 0, -0.13))
                if all((q - o).length > 0.45 for o in hang):
                    hang.append(q)
        if fruit and li < 2:
            for q in hang[:fruit[1] if li == 0 else fruit[1] // 2]:
                buf.apple(q, fruit[2], fruit[0], height, bark, leaf, random.Random(round(q.x * 977 + q.y * 3301)), 10 if li == 0 else 7)
        out.append(buf)
    save(name, out, height)


def merge(blobs):
    """Fewer, bigger blobs for the far version."""
    out, used = [], set()
    for i, (c, r) in enumerate(blobs):
        if i in used:
            continue
        g = [(c, r)]
        for j in range(i + 1, len(blobs)):
            if j not in used and (blobs[j][0] - c).length < (r + blobs[j][1]) * 0.62:
                used.add(j)
                g.append(blobs[j])
        w = sum(x[1] ** 2 for x in g)
        m = sum((x[0] * x[1] ** 2 for x in g), Vector()) / w
        out.append((m, max((x[0] - m).length + x[1] for x in g) * 0.92))
    return out


def conifer(name, seed, height, trunk_r, width, layers, per, leaf="leaf_pine", bark="bark_pine", bare=0.12):
    """Layered skirts of drooping needle branches around a trunk that is never quite straight. Every skirt hangs on the line of the trunk and
    is a cone that starts under the next one, so there is no gap to look through. The trunk goes on as high as one can see when branches make way for the explorer,
    from there a dark core of needles reaches up to the tip."""
    out = []
    for li, L in enumerate(LODS):
        rng = random.Random(seed)
        buf = Buf()
        line, _ = grow((0, 0, -0.3), (0, 0, 1), height * 0.98 + 0.3, trunk_r, 0.02, 8, 0.018, 0.02, rng)

        def on_line(z):
            i = next((k for k in range(1, len(line) - 1) if line[k].z > z), len(line) - 1)
            a, b = line[i - 1], line[i]
            return a.lerp(b, (z - a.z) / (b.z - a.z))

        def reach(z):
            return width * (1 - max(0.0, min(1.0, (z / height - bare) / (0.965 - bare)))) ** 0.80 + 0.30

        foot, tip = height * bare, height * 0.985
        bole = foot + 3.2
        stem = [on_line(z) for z in ((-0.3, 0.25, foot + 0.9, bole + 0.4) if li < 2 else (-0.3, bole + 0.4))]
        buf.tube(stem, [trunk_r * (1 - 0.9 * max(p.z, 0) / height) for p in stem], (8, 5, 4)[li], bark, height, 0.5)
        sides, rows = (6, 4, 3)[li], (6, 4, 3)[li]
        ring = [(bole - 0.32 * reach(bole) * 0.42, trunk_r * 0.5)] + [(bole + (tip - bole) * (j / (rows - 1)) ** 1.15 + (0.12 if j == 0 else 0), 0.0) for j in range(rows)]
        ring = [(z, r or (0.15 * reach(z) if z < tip - 0.01 else 0.015)) for z, r in ring]
        for (z0, r0), (z1, r1) in zip(ring, ring[1:]):
            c0, c1 = on_line(z0), on_line(z1)
            for k in range(sides):
                P, N = [], []
                for c, r, m in ((c0, r0, k), (c0, r0, k + 1), (c1, r1, k + 1), (c1, r1, k)):
                    d = Vector((math.cos(2 * math.pi * m / sides), math.sin(2 * math.pi * m / sides), 0))
                    P.append(c + d * r)
                    N.append((d + Vector((0, 0, 0.15))).normalized())
                cols = [(0.26, 0.5, 0.0, min(1, max(p.z, 0) / height) ** 1.6) for p in P]
                u = 0.38 + 0.17 * (k % 2)
                buf.quad(P, [(u, 0.45), (u + 0.17, 0.45), (u + 0.17, 0.55), (u, 0.55)], N, cols, c0, 0.0, leaf)
        nl = (layers, round(layers * 0.72), round(layers * 0.55))[li]
        for i in range(nl):
            t = i / (nl - 1)
            zt = 1 - (1 - t) ** 1.42
            z = height * (bare + (0.965 - bare) * zt)
            w = width * (1 - zt) ** 0.80 * (0.94 + 0.12 * math.sin(i * 2.1)) + 0.30
            n = max(4, round((per * (1 - t * 0.45)) * (1, 0.72, 0.42)[li]))
            base = i * 1.1 + rng.random()
            mid = on_line(z)
            higher = height * (bare + (0.965 - bare) * (1 - max(0.0, 1 - (i + 1) / (nl - 1)) ** 1.42)) - z if i < nl - 1 else height * 0.02
            for k in range(n):
                an = base + 2 * math.pi * k / n + rng.uniform(-0.18, 0.18)
                d = Vector((math.cos(an), math.sin(an), 0))
                side = Vector((-d.y, d.x, 0))
                ln = w * rng.uniform(0.86, 1.12)
                droop = 0.42 + 0.30 * t + rng.uniform(-0.06, 0.08)
                hw = ln * (0.38, 0.50, 0.72)[li] * (1.05 if t < 0.7 else 1.35)
                rise = max(ln * 0.10, higher * 1.05)
                rnd = rng.random()
                segs = (2, 1, 1)[li]
                prev = None
                for s in range(segs + 1):
                    q = s / segs
                    c = Vector((mid.x, mid.y, z)) + d * ln * q + Vector((0, 0, rise * (1 - q) ** 1.5 - droop * ln * q ** 1.35))
                    fold = Vector((0, 0, -hw * 0.34))
                    edge = [(c + side * hw + fold * (0.4 + q * 0.6)), c + Vector((0, 0, hw * 0.10)), (c - side * hw + fold * (0.4 + q * 0.6))]
                    if prev:
                        for x0, x1, v0, v1 in ((0, 1, 1.0, 0.5), (1, 2, 0.5, 0.0)):
                            P = [prev[x0], edge[x0], edge[x1], prev[x1]]
                            u0, u1 = (s - 1) / segs, q
                            ns = []
                            for p in P:
                                o = Vector((p.x - mid.x, p.y - mid.y, 0))
                                ns.append((o.normalized() * 0.75 + Vector((0, 0, 0.62)) if o.length > 0.05 else Vector((0, 0, 1))).normalized())
                            cols = []
                            for p in P:
                                far = min(math.hypot(p.x - mid.x, p.y - mid.y) / max(w, 0.1), 1)
                                cols.append((0.36 + 0.64 * far ** 0.8, rnd, far * 0.8, min(1, max(p.z, 0) / height) ** 1.6))
                            buf.quad(P, [(u0, v0), (u1, v0), (u1, v1), (u0, v1)], ns, cols, c, 0.0, leaf)
                    prev = edge
        out.append(buf)
    save(name, out, height)


def frond(buf, base, d, length, width, arch, mat, height, rng, segs, rise=0.55, sway0=None, shade=1.0):
    """A bent leaf blade: V along the stem, folded along the middle."""
    d = Vector((d.x, d.y, 0)).normalized()
    side = Vector((-d.y, d.x, 0))
    rnd = rng.random()
    twist = rng.uniform(-0.25, 0.25)
    prev = None
    p, ang = Vector(base), rise
    for s in range(segs + 1):
        q = s / segs
        w = width * 0.5
        sd = (side * math.cos(twist * q) + Vector((0, 0, 1)) * math.sin(twist * q))
        n = (Vector((0, 0, 1)) * math.cos(ang) - d * math.sin(ang)).normalized()
        row = [p + sd * w - n * w * 0.30, p.copy(), p - sd * w - n * w * 0.30]
        sway = min(1, max(p.z, 0) / height) ** 1.4 if sway0 is None else sway0 + (1 - sway0) * q ** 1.5
        col = (shade * (0.5 + 0.5 * min(1, q * 1.8 + 0.1)), rnd, q, sway)
        if prev:
            r0, n0, c0, q0 = prev
            for x0, x1, u0, u1 in ((0, 1, 1.0, 0.5), (1, 2, 0.5, 0.0)):
                nn = [(m + sd * (0.35 if x == 0 else -0.35 if x == 2 else 0)).normalized() for m, x in ((n0, x0), (n0, x1), (n, x1), (n, x0))]
                buf.quad([r0[x0], r0[x1], row[x1], row[x0]], [(u0, q0), (u1, q0), (u1, q), (u0, q)], nn, [c0, c0, col, col], p, 0.0, mat)
        prev = (row, n, col, q)
        ang -= arch / segs
        p = p + (d * math.cos(ang) + Vector((0, 0, 1)) * math.sin(ang)) * (length / segs)


def palm(name, seed, height, lean, fronds):
    out = []
    for li in range(3):
        rng = random.Random(seed)
        buf = Buf()
        a = rng.random() * 6.28
        pts = [Vector((math.cos(a) * lean * (i / 8) ** 1.7, math.sin(a) * lean * (i / 8) ** 1.7, -0.4 + (height + 0.4) * i / 8)) for i in range(9)]
        rad = [0.21 - 0.09 * i / 8 + (0.012 if i % 2 else 0) for i in range(9)]
        p2, r2 = simplify(pts, rad, (9, 5, 3)[li])
        buf.tube(p2, r2, (8, 5, 3)[li], "bark_palm", height * 1.15, 0.5)
        top = pts[-1]
        n = (fronds, round(fronds * 0.75), round(fronds * 0.5))[li]
        for i in range(n):
            an = i * 2.39996
            frond(buf, top, Vector((math.cos(an), math.sin(an), 0)), rng.uniform(2.7, 3.4), 1.05 * (1, 1.2, 1.6)[li], rng.uniform(1.5, 2.0), "leaf_palm", height * 1.15, rng, (6, 4, 2)[li], rise=rng.uniform(0.45, 1.05), sway0=0.75)
        if li < 2:
            for i in range(4):
                buf.ball(top + Vector((math.cos(i * 1.7) * 0.2, math.sin(i * 1.7) * 0.2, -0.17)), 0.14, "coconut", height * 1.15, 6, 4)
        out.append(buf)
    save(name, out, height)


def bush(name, seed, w, h, blobs_n, leaf, cards, size, extra=None):
    rng = random.Random(seed)
    blobs = []
    for i in range(blobs_n):
        a = i * 2.39996 + rng.random() * 0.6
        d = (0 if i == 0 else rng.uniform(0.45, 0.75)) * w * 0.5
        r = (h * 0.56 if i == 0 else rng.uniform(0.30, 0.44) * h)
        blobs.append((Vector((math.cos(a) * d, math.sin(a) * d, r * 0.86 if i else h * 0.48)), r))
    c = Vector((0, 0, h * 0.15))
    R = max((b - c).length + r for b, r in blobs)
    out = []
    for li, L in enumerate(LODS):
        buf = Buf()
        r2 = random.Random(seed + 9)
        crown(buf, blobs, c, R, h * 1.2, leaf, cards, size, r2, (1.0, 0.5, 0.2)[li], (1.0, 1.35, 1.95)[li])
        if extra and li < 2:
            r3 = random.Random(seed + 4)
            for _ in range(extra[1] // (1 + li)):
                bc, br = blobs[r3.randrange(len(blobs))]
                d = on_sphere(r3, 0.7)
                if (bc + d * br).z > 0.1:
                    buf.ball(bc + d * br * 0.98, extra[2], extra[0], h * 1.2, 5, 3)
        out.append(buf)
    save(name, out, h)


def fern(name, seed, n, length):
    out = []
    for li in range(3):
        rng = random.Random(seed)
        buf = Buf()
        for i in range((n, round(n * 0.7), max(3, n // 2))[li]):
            a = i * 2.39996 + rng.uniform(-0.2, 0.2)
            frond(buf, Vector((math.cos(a) * 0.04, math.sin(a) * 0.04, -0.02)), Vector((math.cos(a), math.sin(a), 0)), length * rng.uniform(0.8, 1.15), 0.34 * (1, 1.15, 1.5)[li], rng.uniform(1.15, 1.6), "leaf_fern", 1.0, rng, (4, 3, 2)[li], rise=rng.uniform(1.0, 1.35), sway0=0.0)
        out.append(buf)
    save(name, out, length)


def giant_crown():
    """Leaf masses for the ancient tree, placed on the limb tips printed by nature.py."""
    tips = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "heart_tree_tips.json")))
    blobs = [(Vector(t[:3]), t[3]) for t in tips]
    c = sum((b for b, _ in blobs), Vector()) / len(blobs) - Vector((0, 0, 3))
    R = max((b - c).length + r for b, r in blobs)
    H = max(b.z + r for b, r in blobs)
    out = []
    for li in range(3):
        buf = Buf()
        crown(buf, blobs, c, R, H, "leaf_giant", 2300, 2.1, random.Random(4), (1.0, 0.45, 0.16)[li], (1.0, 1.42, 2.3)[li])
        out.append(buf)
    save("heart_crown", out, H)


SHOTS = []


def save(name, bufs, height):
    obs = [b.obj(f"{name}_LOD{i}") for i, b in enumerate(bufs)]
    root = bpy.data.objects.new(name, None)
    bpy.context.collection.objects.link(root)
    for o in obs:
        o.parent = root
    sw.export(name, "Trees", [root] + obs)
    print(f"ASSET Trees/{name} tris={[b.tris() for b in bufs]} height={height}")
    SHOTS.append((name, obs, height))


def sheet():
    """One picture with everything that was built: near, middle and far version side by side."""
    x = 0.0
    for name, obs, h in SHOTS:
        w = max(max(abs(c[0]) for c in o.bound_box) for o in obs) * 2 + 1.0
        for i, o in enumerate(obs):
            o.parent = None
            o.location = (x + w / 2, i * (w + 1), 0)
        x += w
    sc = bpy.context.scene
    gp = sw.from_mesh("g", [(-80, -80, 0), (300, -80, 0), (300, 200, 0), (-80, 200, 0)], [(0, 1, 2, 3)], None)
    gm = bpy.data.materials.new("gm")
    gm.use_nodes = True
    b = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Base Color"].default_value, b.inputs["Roughness"].default_value = (0.20, 0.33, 0.09, 1), 1
    gp.data.materials.append(gm)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy, sun.data.color, sun.rotation_euler = 3.8, (1, 0.92, 0.78), (math.radians(50), 0, math.radians(-40))
    sc.collection.objects.link(sun)
    w = bpy.data.worlds.new("w")
    sc.world = w
    w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value, bg.inputs[1].default_value = (0.55, 0.75, 0.95, 1), 0.8
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    sc.camera = cam
    hmax = max(s[2] for s in SHOTS)
    cam.data.lens = 50
    dist = max(x * 1.45, hmax * 2.6)
    cam.location = (x / 2, -dist, hmax * 0.75)
    cam.rotation_euler = (Vector((x / 2, 0, hmax * 0.48)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    cam.data.clip_end = 1000
    sc.render.engine = "BLENDER_EEVEE"
    sc.eevee.taa_render_samples = 16
    sc.view_settings.view_transform = "Standard"
    sc.render.resolution_x, sc.render.resolution_y = 1600, 620
    d = os.path.join(sw.PREVIEWS, "Trees")
    os.makedirs(d, exist_ok=True)
    sc.render.filepath = os.path.join(d, "sheet_" + SHOTS[0][0] + ".png")
    bpy.ops.render.render(write_still=True)


B = broadleaf
KINDS = {
    "tree_oak_a": lambda: B("tree_oak_a", 11, 7.6, 0.27, 2.4, 2.7, "bark_oak", "leaf_oak", 330, 1.30, 6),
    "tree_oak_b": lambda: B("tree_oak_b", 23, 9.4, 0.30, 3.2, 2.7, "bark_oak", "leaf_oak", 370, 1.35, 7, flat=0.95, lean=0.10),
    "tree_oak_big": lambda: B("tree_oak_big", 37, 11.8, 0.55, 3.0, 5.2, "bark_oak", "leaf_oak", 620, 1.75, 8, flat=0.72, blob=(1.7, 2.6), curl=0.2),
    "tree_maple": lambda: B("tree_maple", 41, 8.2, 0.26, 2.5, 2.9, "bark_oak", "leaf_maple", 350, 1.30, 7, flat=0.86),
    "tree_birch": lambda: B("tree_birch", 53, 8.8, 0.15, 3.0, 1.55, "bark_birch", "leaf_birch", 260, 1.05, 8, flat=1.0, blob=(0.72, 1.12), stems=1, lean=0.08, flare=0.25),
    "tree_cherry_a": lambda: B("tree_cherry_a", 61, 5.6, 0.27, 1.7, 3.4, "bark_cherry", "leaf_cherry", 400, 1.20, 7, flat=0.62, blob=(1.0, 1.5), low=0.12, curl=0.24, bend=0.24),
    "tree_cherry_b": lambda: B("tree_cherry_b", 67, 6.6, 0.30, 1.9, 3.7, "bark_cherry", "leaf_cherry", 430, 1.25, 7, flat=0.70, blob=(1.05, 1.6), low=0.05, curl=0.24, lean=0.25, bend=0.2),
    "tree_apple": lambda: B("tree_apple", 71, 4.7, 0.20, 1.5, 1.9, "bark_oak", "leaf_apple", 250, 1.05, 6, flat=0.8, blob=(0.85, 1.25), fruit=("fruit_red", 26, 0.085)),
    "tree_pine_a": lambda: conifer("tree_pine_a", 5, 10.5, 0.24, 2.7, 15, 10),
    "tree_pine_b": lambda: conifer("tree_pine_b", 9, 14.5, 0.28, 2.6, 20, 10, bare=0.17),
    "tree_palm_a": lambda: palm("tree_palm_a", 3, 6.8, 1.9, 15),
    "tree_palm_b": lambda: palm("tree_palm_b", 8, 8.6, 3.2, 15),
    "bush_round": lambda: bush("bush_round", 2, 1.7, 1.25, 5, "leaf_bush", 90, 0.62),
    "bush_wide": lambda: bush("bush_wide", 6, 2.7, 1.05, 7, "leaf_bush", 110, 0.62),
    "bush_flower": lambda: bush("bush_flower", 12, 1.8, 1.35, 5, "leaf_flower", 95, 0.62),
    "bush_berry": lambda: bush("bush_berry", 15, 1.6, 1.2, 5, "leaf_bush", 84, 0.60, ("fruit_red", 26, 0.04)),
    "fern_a": lambda: fern("fern_a", 1, 11, 0.95),
    "fern_b": lambda: fern("fern_b", 4, 8, 0.70),
    "heart_crown": giant_crown,
}

if __name__ == "__main__":
    want = sw.args() or [k for k in KINDS if k != "heart_crown"]
    sw.reset(1)
    for k in want:
        KINDS[k]()
    sheet()
