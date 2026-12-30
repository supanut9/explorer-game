"""The homes of Wren, Pip and Bram, seen from inside. The shell, the furniture they share and the export live in home_shell.py.

    blender -b --factory-startup -t 4 -P tools/art/blender/homes_a.py -- home_wren home_pip home_bram
"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

from home_shell import *
from mathutils.bvhtree import BVHTree


# ------------------------------------------------------------------ shapes
def slab(k, mat, outline, t, at=(0, 0, 0), rot=(0, 0, 0), worn=0.7, rnd=None, grain=X, mirror=False):
    """Flat board of any outline (x, y), counter-clockwise, t thick, its middle on z = 0. mirror: the same on the other side of the x axis."""
    pts = [(x, -y) for x, y in outline][::-1] if mirror else list(outline)
    n = len(pts)
    vs = [Vector((x, y, z)) for z in (-t / 2, t / 2) for x, y in pts]
    fs = [tuple(range(n))[::-1], tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)]
    with k.at(at, rot):
        k.poly(mat, vs, fs, grain, rnd, [0.0, 0.0] + [worn] * n)


def carved_whale(k, mat, L, at=(0, 0, 0), rot=(0, 0, 0), sides=7, eye="metal_brass", skill=1.0):
    """Wooden whale, L long, nose toward -X, its middle on the origin. skill 0..1: from a first try to a master's work."""
    n = sides if skill > 0.5 else 5
    prof = [(-0.50, 0.040), (-0.45, 0.105), (-0.30, 0.160), (-0.06, 0.166), (0.16, 0.105), (0.37, 0.036)] if skill > 0.5 else [(-0.48, 0.09), (-0.30, 0.16), (0.08, 0.15), (0.36, 0.05)]
    lift = lambda x: 0.38 * max(0.0, x + 0.10) ** 2 * skill
    with k.at(at, rot, L):
        k.tube(mat, [(x, 0, lift(x)) for x, r in prof], [r for x, r in prof], n, up=Z)
        tail = [(0.33, -0.030), (0.45, -0.085), (0.555, -0.190), (0.500, 0.0), (0.555, 0.190), (0.45, 0.085), (0.33, 0.030)]
        slab(k, mat, tail, 0.030, (0, 0, lift(0.40)), (0, -0.25 * skill, 0))
        if skill > 0.2:
            for s in (1, -1):
                slab(k, mat, [(-0.20, -0.02), (-0.06, -0.02), (0.05, 0.17), (-0.03, 0.18)], 0.028, (-0.02, 0.10 * s, -0.09), (-0.45 * s, 0, 0), mirror=s < 0)
        if eye:
            for s in (1, -1):
                k.lathe(eye, [(0.020, 0.0), (0.0, 0.016)], 5, (-0.335, 0.143 * s, 0.022), (-math.pi / 2 * s, 0, 0))


def spline(pts, step=0.1):
    """Smooth way through all points (Catmull-Rom), cut into pieces of about `step`."""
    p = [Vector(q) for q in pts]
    p = [p[0] * 2 - p[1]] + p + [p[-1] * 2 - p[-2]]
    out = []
    for a, b, c, d in zip(p, p[1:], p[2:], p[3:]):
        n = max(1, round((c - b).length / step))
        for i in range(n):
            t = i / n
            out.append(0.5 * ((2 * b) + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out + [p[-2]]


def ribbon(k, pts, w, t, mats, start=0, sides=None, flat=True):
    """Knitted band along points, one stripe per piece; an open sheet with two turned-down edges (cloth shows both sides). Returns the number of the next stripe."""
    pts = [Vector(p) for p in pts]
    n = len(pts)
    s, rings = None, []
    for i, p in enumerate(pts):
        d = pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]
        d.normalize()
        level = Vector((d.x, d.y, 0))
        if sides:
            s = Vector(sides[i] if isinstance(sides, list) else sides).normalized()
        elif level.length > 0.25 or s is None:
            new = level.normalized().cross(Z)
            s = new if s is None else (s * 0.5 + new * 0.5).normalized()
        u = s.cross(d).normalized()
        rings.append([p + s * a + u * b for a, b in ((-w / 2, 0.0), (-w / 2 + 0.006, t), (w / 2 - 0.006, t), (w / 2, 0.0))])
    for i in range(n - 1):
        vs = rings[i] + rings[i + 1]
        k.poly(mats[(start + i) % len(mats)], vs, [(j + 1, j, 4 + j, 5 + j) for j in range(3)], pts[i + 1] - pts[i], edge=0.0)
    return start + n - 1


def stitch(along, across, lean=0.56, long=0.30, wide=0.80):
    """Where a point of knitted wool lies on the picture of cloth: its threads, drawn out and laid aslant. across is counted from the middle of a row of
    stitches to both sides, so the threads of its halves lean toward each other, as they do in real knitting."""
    c, s = math.cos(lean), math.sin(lean)
    return (along * c + across * s) * long, (across * c - along * s) * wide


def knit(k, way, w, t, mats, start=0, stripe=0.165, cols=3, seed=0, soft_end=False):
    """Thick knitted band along `way` (its underside), in one skin: rows of big stitches side by side, each a soft ridge, rounded edges, no hard corner
    from one stripe to the next. It gets a cross section at every stripe and wherever it bends. Returns the number of the next stripe."""
    rng = random.Random(seed)
    fine = spline(way, 0.02)
    ls = [0.0]
    for a, b in zip(fine, fine[1:]):
        ls.append(ls[-1] + (b - a).length)
    n = max(1, round(ls[-1] / stripe))
    dirs, across, s = [], [], None
    for i in range(len(fine)):
        d = (fine[min(i + 2, len(fine) - 1)] - fine[max(i - 2, 0)]).normalized()
        level = Vector((d.x, d.y, 0))
        if level.length > 0.25 or s is None:
            new = level.normalized().cross(Z) if level.length > 1e-3 else X
            s = new if s is None else (s * 0.86 + new * 0.14).normalized()
        dirs.append(d)
        across.append((s - d * s.dot(d)).normalized())
    cuts, last = [0], 0                                                                       # where the band gets a cross section
    marks = [min(range(len(ls)), key=lambda i: abs(ls[i] - ls[-1] * j / n)) for j in range(n + 1)]
    for i in range(1, len(fine)):
        ahead = min((m for m in marks if m >= i), default=len(fine) - 1)
        if i in marks or (dirs[i].angle(dirs[last]) > 0.47 and ls[i] - ls[last] > 0.035 and ls[ahead] - ls[i] > 0.035):
            cuts.append(i)
            last = i
    half, c = w / 2, w / cols
    prof = [(-half + 0.010, 0.0, c / 2 + t / 2, 0.60), (-half, 0.45 * t, c / 2, 0.15)]
    for i in range(cols):
        prof.append((-half + (i + 0.5) * c, t, 0.0, 0.0))
        if i < cols - 1:
            prof.append((-half + (i + 1) * c, 0.60 * t, c / 2, 0.62))
    prof += [(half, 0.45 * t, c / 2, 0.15), (half - 0.010, 0.0, c / 2 + t / 2, 0.60)]
    m = len(prof)
    verts, dusk, uv, faces, slot, tint = [], [], [], [], [], []
    tones = [rng.uniform(0.3, 0.7) for _ in range(n)]
    for j, i in enumerate(cuts):
        roll = 0.05 * math.sin(7.0 * ls[i] + seed)
        s, u = across[i], across[i].cross(dirs[i]).normalized()
        wide = 1 + 0.045 * math.sin(11.0 * ls[i] + 2 * seed)
        for a, b, f, g in prof:
            verts.append(k.M @ (fine[i] + s * a * wide + u * (b + a * roll)))
            dusk.append(g)
        if j:
            for q in range(m - 1):
                f = (q + (j - 1) * m, q + 1 + (j - 1) * m, q + 1 + j * m, q + j * m)
                faces.append(f)
                uv += [stitch(ls[cuts[v // m]], prof[v % m][2]) for v in f]
                row = min(n - 1, int((ls[i] + ls[cuts[j - 1]]) / 2 / ls[-1] * n))
                slot.append((start + row) % len(mats))
                tint.append(tones[row])
    ob = sw.from_mesh("knit", verts, faces, mats[0], uv)
    names = list(dict.fromkeys(mats))
    for name in names[1:]:
        ob.data.materials.append(sw.mat(name))
    ob.data.polygons.foreach_set("material_index", np.array([names.index(mats[i]) for i in slot], dtype=np.int32))
    ob.data.attributes["rnd"].data.foreach_set("value", np.array(tint, dtype=np.float32))
    ob.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array(dusk, dtype=np.float32))
    ob.data.attributes.new("soft", "FLOAT", "POINT").data.foreach_set("value", np.ones(len(verts), dtype=np.float32))
    k.objs.append(ob)
    return start + n


def folds(k, mats, layers, L, w, h, start=0, seed=0, ends=(True, True), sides=(True, True), under=False, top=0):
    """Knitted band laid back and forth along x on z = 0, `layers` lengths of L on top of each other. The loops show at the ends (-x, +x), the soft edges
    at the sides (-y, +y); leave out what nobody sees. top: rows of stitches in relief on the uppermost length. Returns the number of the next stripe
    and the height."""
    rng = random.Random(seed)
    n, lay = start, []
    for i in range(layers):
        lay.append(dict(a=-L / 2 + rng.uniform(-0.03, 0.03), b=L / 2 + rng.uniform(-0.03, 0.03), m=rng.uniform(-0.22, 0.22) * L, y=rng.uniform(-0.014, 0.014), z=i * h, c=(mats[n % len(mats)], mats[(n + 1) % len(mats)])))
        n += 2 + i % 2
    for i, q in enumerate(lay):
        for s in (-1, 1):
            if sides[0 if s < 0 else 1]:
                y = lambda f: q["y"] + s * (w / 2 - f)
                for x0, x1, c in ((q["a"], q["m"], q["c"][0]), (q["m"], q["b"], q["c"][1])):
                    vs = [(x, y(f), q["z"] + g * h) for g, f in ((0.0, 0.012), (0.5, 0.0), (1.0, 0.012)) for x in (x0, x1)]
                    fs = [(0, 1, 3, 2), (2, 3, 5, 4)]
                    fs = fs if s < 0 else [f[::-1] for f in fs]
                    k.poly(c, vs, fs, X, edge=0.25, dusk=[0.62, 0.62, 0.0, 0.0, 0.55, 0.55], uv=[[stitch(vs[j][0], abs(vs[j][2] - q["z"] - h / 2)) for j in f] for f in fs])
    for e in (0, 1):                                                                                      # loops join the layers in pairs, in turn at both ends
        if not ends[e]:
            continue
        d = 1 if e else -1
        i = 0 if e else -1
        while i < layers:
            pair = [j for j in (i, i + 1) if 0 <= j < layers]
            lo, hi = lay[pair[0]], lay[pair[-1]]
            x = (max if e else min)(lo["b" if e else "a"], hi["b" if e else "a"])
            z0, z1, y0, y1 = lo["z"], hi["z"] + h, (lo["y"] + hi["y"]) / 2 - w / 2 + 0.004, (lo["y"] + hi["y"]) / 2 + w / 2 - 0.004
            out = 0.62 * h * len(pair)
            line = [(x - d * 0.012, z0), (x + d * out * 0.80, lerp(z0, z1, 0.20)), (x + d * out, lerp(z0, z1, 0.5)), (x + d * out * 0.80, lerp(z0, z1, 0.80)), (x - d * 0.012, z1)]
            vs = [(px, yy, pz) for yy in (y0, y1) for px, pz in line]
            fs = [(j, j + 5, j + 6, j + 1) for j in range(4)]
            fs = fs if e else [f[::-1] for f in fs]
            far = [0.0]
            for p, r in zip(line, line[1:]):
                far.append(far[-1] + math.hypot(r[0] - p[0], r[1] - p[1]))
            dice = random.getstate()
            random.seed(i + seed)
            tone = random.random()
            k.poly(lo["c"][1 if e else 0], vs, fs, Y, tone, edge=[0.0, 0.2, 0.2, 0.0], dusk=[0.62, 0.10, 0.0, 0.10, 0.62] * 2, uv=[[stitch(far[j % 5], vs[j][1]) for j in f] for f in fs])
            slit = (z1 - z0) * 0.05
            mid = [(x - d * 0.012, (z0 + z1) / 2 - slit), (x + d * out * 0.42, (z0 + z1) / 2), (x - d * 0.012, (z0 + z1) / 2 + slit)]
            for yy, inward in ((y0, 1), (y1, -1)):
                cap = [(px, yy, pz) for px, pz in line] + [(px, yy + inward * 0.012, pz) for px, pz in mid]
                fs = [(0, 1, 6, 5), (1, 2, 6), (2, 3, 6), (3, 4, 7, 6)]
                fs = fs if (inward > 0) == (e == 1) else [f[::-1] for f in fs]
                k.poly(lo["c"][1 if e else 0], cap, fs, X, tone, edge=0.1, dusk=[0.45, 0.05, 0.0, 0.05, 0.45, 0.92, 0.92, 0.92], uv=[[stitch(cap[j][0], cap[j][2]) for j in f] for f in fs])
            random.setstate(dice)
            for _ in range(3):                                                                             # as many numbers as one piece used to take
                random.random()
            i += 2
    if under:
        q = lay[0]
        k.poly(q["c"][0], [(q["a"], q["y"] - w / 2 + 0.012, 0), (q["a"], q["y"] + w / 2 - 0.012, 0), (q["b"], q["y"] + w / 2 - 0.012, 0), (q["b"], q["y"] - w / 2 + 0.012, 0)], [(0, 1, 2, 3)], X)
    q = lay[-1]
    z = q["z"] + h
    for x0, x1, c in ((q["a"] - 0.01, q["m"], q["c"][0]), (q["m"], q["b"] + 0.01, q["c"][1])):
        if top:                                                                                          # ridges of stitches
            row, vs, us, gs = (w - 0.024) / top, [], [], []
            for x in (x0, x1):
                for j in range(2 * top + 1):
                    crest = j % 2 == 1
                    vs.append((x, q["y"] - w / 2 + 0.012 + row * j / 2, z + (0.007 if crest else -0.003) - (0.005 if x == q["m"] else 0.0)))
                    us.append(stitch(x, 0.0 if crest else row / 2))
                    gs.append(0.0 if crest else 0.55)
            r = 2 * top + 1
            fs = [(j, r + j, r + j + 1, j + 1) for j in range(2 * top)]
            k.poly(c, vs, fs, X, dusk=gs, uv=[[us[j] for j in f] for f in fs])
            continue
        k.poly(c, [(x0, q["y"] - w / 2 + 0.012, z), (x1, q["y"] - w / 2 + 0.012, z), (x1, q["y"] + w / 2 - 0.012, z), (x0, q["y"] + w / 2 - 0.012, z)], [(0, 1, 2, 3)], X)
    return n, layers * h


def yarn_ball(k, mat, r, at=(0, 0, 0), seed=0, turns=4, sides=9, rings=6):
    """Ball of wool with a few thick turns of yarn standing out."""
    rng = random.Random(seed)
    with k.at(at):
        k.ball(mat, r * 0.95, sides=sides, rings=rings, rnd=0.45)
        for i in range(turns):
            q = r * rng.uniform(0.905, 0.955)
            with k.at(rot=(rng.uniform(-1.3, 1.3), rng.uniform(-1.3, 1.3), 0)):
                h = r * rng.uniform(-0.25, 0.25)
                q = math.sqrt(max(q * q - h * h, 0.0))
                k.tube(mat, [pol(q, TAU * j / 9, h) for j in range(9)], r * 0.085, 3, closed=True, up=Z, rnd=0.75)


def small_logs(k, n, rows, r, L, at=(0, 0, 0), rot=(0, 0, 0), skin="wood_dark", cut="plank"):
    """Firewood stacked against something, cut ends toward -Y."""
    with k.at(at, rot):
        for j in range(rows):
            for i in range(n - j % 2):
                x, q, y = (i - (n - 1 - j % 2) / 2) * r * 1.98, r * rr(0.86, 1.05), rr(-0.03, 0.03)
                c, a0 = Vector((x, y, r + j * r * 1.72)), rr(0, 1)
                ring = lambda yy, s: [c + Vector((math.cos(a0 + TAU * t / 6) * q * s, yy, math.sin(a0 + TAU * t / 6) * q * s)) for t in range(6)]
                k.poly(skin, ring(-L / 2, 1) + ring(L / 2, 1), [(t, t + 6, (t + 1) % 6 + 6, (t + 1) % 6) for t in range(6)], Y)
                k.poly(cut, ring(-L / 2, 1), [tuple(range(6))], X, edge=0.3)


# ------------------------------------------------------------------ Wren, the elder
def rocking_chair(k, wood="wood", cloth="cloth_plum", R=1.10):
    """Rocking chair in its own frame: the sitter looks toward -Y, the runners touch the floor at the origin. R: radius of the runners."""
    on = lambda f, r=R: (-r * math.sin(f), R - r * math.cos(f))                                       # (y, z) on a runner, f > 0 toward the front
    for x in (-0.25, 0.25):
        pts = [Vector((x, *on(lerp(-0.43, 0.37, i / 8), R - 0.024))) for i in range(9)]
        k.sweep("wood_dark", pts, [(-0.020, -0.024), (0.020, -0.024), (0.020, 0.016), (0.012, 0.024), (-0.012, 0.024), (-0.020, 0.016)], X, [(1, 0.72)] + [(1, 1)] * 7 + [(1, 0.72)], chamfers=False)
        yf, zf = on(0.19, R - 0.05)
        yb, zb = on(-0.20, R - 0.05)
        turned(k, wood, (x, yf, zf), (x, yf - 0.035, 0.635), 0.022, 6, foot=0.9)
        k.beam(wood, (x, yb, zb), (x, yb + 0.02, 0.42), 0.042, 0.042, c=0.009, caps=False)
        k.beam(wood, (x, yb + 0.02, 0.40), (x * 0.92, yb + 0.235, 1.10), 0.042, 0.042, c=0.009, n=2, bow=-0.03, taper=0.85, caps=False)
        arm = [Vector((x * 1.10, yf - 0.115, 0.632)), Vector((x * 1.10, yf - 0.03, 0.655)), Vector((x * 1.10, 0.0, 0.645)), Vector((x * 1.0, yb + 0.085, 0.66))]
        k.sweep(wood, arm, rect(0.075, 0.032, 0.010), Z, [(1.15, 1), (1.1, 1), (0.85, 1), (0.6, 1)])
        k.tube(wood, [(x, yf + 0.01, 0.20), (x, yb + 0.0, 0.21)], 0.012, 5, caps=False)
    k.tube(wood, [(-0.25, on(0.19)[0], 0.23), (0.25, on(0.19)[0], 0.23)], 0.012, 5, caps=False)
    with k.at((0, 0.0, 0.395), (-0.085, 0, 0)):
        k.box(wood, (0.54, 0.50, 0.035), bev=0.012, jit=0.003, grain=X)
        pillow(k, cloth, (0.50, 0.46, 0.09), (0, -0.005, 0.052), cells=(3, 4, 2), dent=0.02)
    back = lambda x, t: Vector((x * lerp(0.92, 1.0, t), lerp(0.235, 0.440, t) + 0.030 * math.sin(math.pi * t) + 0.05 * (1 - (x / 0.25) ** 2), lerp(0.43, 1.06, t)))
    for i in range(4):
        x = lerp(-0.160, 0.160, i / 3)
        k.bar(wood, [back(x, t) for t in (0.0, 0.5, 1.0)], 0.036, 0.014, up=Y, caps=False)
    # the crest is the tail of a whale
    half = [(0.0, -0.045), (0.12, -0.040), (0.235, -0.010), (0.315, 0.070), (0.365, 0.165), (0.290, 0.130), (0.17, 0.110), (0.07, 0.085), (0.0, 0.045)]
    out = half + [(-x, z) for x, z in half[-2:0:-1]]
    vs = [Vector((x, 0.500 - 0.45 * x * x + y + 0.16 * z, 1.08 + z)) for y in (-0.017, 0.017) for x, z in out]
    n = len(out)
    k.poly(wood, vs, [tuple(range(n)), tuple(range(n, 2 * n))[::-1]] + [(i, n + i, n + (i + 1) % n, (i + 1) % n) for i in range(n)], X, edge=[0, 0] + [0.8] * n)


def tall_clock(k, kids, whale_kit, at):
    """Long-case clock in a wall frame, its back on y = 0. kids: Kits (pendulum, hour, minute). Returns the pivots in the frame: dial, pendulum, whale."""
    W, D = 0.48, 0.30
    k.box("wood", (W + 0.06, D + 0.04, 0.09), (0, -D / 2 - 0.01, 0.045), bev=0.016, skip=("-z", "+y"), jit=0.002, grain=X)
    k.box("wood", (W, D, 0.34), (0, -D / 2, 0.25), bev=0.012, skip=("-z", "+y"), taper=0.97, grain=Z)
    k.wplate("wood_dark", -0.15, 0.15, 0.15, 0.36, 0.016, 0.012, y=-D + 0.004)
    z0, z1, w, d = 0.41, 1.33, 0.37, 0.23
    k.box("wood", (W * 0.93, D * 0.94, 0.045), (0, -D * 0.47, z0 + 0.012), bev=0.014, skip=("+y", "-z"), grain=X)
    for s in (-1, 1):
        k.box("wood", (0.024, d, z1 - z0), (s * (w / 2 - 0.012), -d / 2, (z0 + z1) / 2), bev=0.0, skip=("-z", "+z", "+y"), grain=Z)
        k.wplate("wood", *sorted((s * w / 2, s * 0.132)), z0, z1, 0.022, 0.008, y=-d, sides=True)
    k.wplate("wood", -0.14, 0.14, z0, z0 + 0.10, 0.022, 0.008, y=-d)
    pts = [Vector((x, -d, 1.235 - 1.6 * x * x)) for x in np.linspace(-0.14, 0.14, 5)]
    k.sweep("wood", pts, [(0.06, 0), (0.06, 0.022), (-0.075, 0.022), (-0.075, 0)], FRONT, caps=False, open_back=True, chamfers=False)
    k.poly("wood_dark", [(-w / 2, -0.02, z0), (w / 2, -0.02, z0), (w / 2, -0.02, z1), (-w / 2, -0.02, z1)], [(0, 1, 2, 3)], Z)
    for x, m in ((-0.07, 0.74), (0.075, 0.95)):                                                          # two brass weights
        k.tube("metal_brass", [(x, -0.075, z1), (x, -0.075, m + 0.1)], 0.004, 3, caps=False)
        k.lathe("metal_brass", [(0, 0), (0.025, 0.002), (0.025, 0.12), (0, 0.138)], 6, (x, -0.075, m - 0.04), edge=[0.3, 0, 0.6])
    # head
    h0, h1 = 1.32, 1.86
    k.box("wood", (W + 0.03, D + 0.03, 0.05), (0, -D / 2 - 0.01, h0), bev=0.015, skip=("+y",), jit=0.002, grain=X)
    k.box("wood", (W - 0.02, D - 0.01, h1 - h0), (0, -D / 2 + 0.005, (h0 + h1) / 2), bev=0.012, skip=("+y",), grain=X)
    pts = [Vector((x, -D / 2 - 0.012, h1 + 0.012 + 0.065 * (1 - (x / 0.27) ** 2))) for x in np.linspace(-0.27, 0.27, 7)]
    k.sweep("wood", pts, rect(D + 0.05, 0.045, 0.014), Z)
    k.poly("wood", [Vector((x, -D + 0.004, z)) for x, z in [(-0.23, h1 - 0.01), (0.23, h1 - 0.01)] + [(x, h1 + 0.075 * (1 - (x / 0.27) ** 2)) for x in np.linspace(0.23, -0.23, 5)]], [tuple(range(7))], X)
    for s in (-1, 1):
        k.ball("metal_brass", 0.026, (s * 0.235, -D / 2 - 0.02, h1 + 0.058), sides=6, rings=3)
    # dial
    c, f = Vector((0, -D + 0.004, 1.60)), (math.pi / 2, 0, 0)
    with k.at(c, f):
        k.lathe("metal_brass", [(0.200, 0.0), (0.198, 0.018), (0.182, 0.024), (0.168, 0.010)], 18, edge=[0, 0.8, 0.3])
        k.poly("paper", [pol(0.172, TAU * i / 18, 0.010) for i in range(18)], [tuple(range(18))], X)
        for i in range(12):
            q = TAU * i / 12
            big = i % 3 == 0
            k.poly("wood_dark", [pol(r, q + o, 0.0112) for r, o in ((0.128 if big else 0.140, -0.035 if big else -0.02), (0.157, -0.035 if big else -0.02), (0.157, 0.035 if big else 0.02), (0.128 if big else 0.140, 0.035 if big else 0.02))], [(0, 1, 2, 3)], pol(1, q))
        k.lathe("metal_brass", [(0.013, 0.010), (0.013, 0.030), (0.0, 0.034)], 6, edge=[0, 0.5])
    dial = c + Vector((0, -0.014, 0))
    pend, hour, minute = kids
    y = dial.y
    out = [(-0.006, -0.03), (0.006, -0.03), (0.007, 0.035), (0.020, 0.062), (0.0, 0.100), (-0.020, 0.062), (-0.007, 0.035)]
    for kit, scale, yy in ((hour, (1.0, 0.88), y - 0.003), (minute, (0.72, 1.40), y - 0.009)):
        with kit.at(M=k.M @ Matrix.Translation((0, yy, dial.z))):
            slab(kit, "wood_dark", [(px * scale[0], pz * scale[1]) for px, pz in out], 0.004, rot=(math.pi / 2, 0, 0), worn=0.2)
    top = Vector((0, -0.150, 1.345))
    with pend.at(M=k.M @ Matrix.Translation(top)):
        pend.bar("metal_brass", [(0, 0, 0.0), (0, 0, -0.60)], 0.010, 0.006, up=Y)
        with pend.at((0, 0, -0.63), f):
            pend.lathe("metal_brass", [(0.0, -0.016), (0.045, -0.013), (0.062, 0.0), (0.045, 0.013), (0.0, 0.016)], 14, edge=[0, 0.6, 0.6, 0])
        pend.ball("metal_brass", 0.012, (0, 0, -0.705), sides=6, rings=3)
    tip = Vector((0, -D / 2 - 0.012, h1 + 0.100))
    k.lathe("metal_brass", [(0.030, 0.0), (0.024, 0.012), (0.008, 0.018), (0.008, 0.060)], 6, tip, edge=[0.3, 0.5, 0])
    w0 = tip + Z * 0.092
    with whale_kit.at(M=k.M @ Matrix.Translation(w0)):
        carved_whale(whale_kit, "wood", 0.27)
    return dial, top, w0


def fireplace(k, w=1.70, d=0.50, ow=0.94, oh=0.74, mantel=1.20, top=2.37):
    """Stone fireplace in a wall frame, middle of its back on the origin. The firebox is open toward -Y."""
    pier = (w - ow) / 2
    for s in (-1, 1):
        z = 0.0
        for i, hh in enumerate((0.31, 0.24, 0.27, 0.22)):
            x = s * (ow / 2 + pier / 2)
            if i % 2:
                k.box("stone", (pier + rr(-0.01, 0.03), d + rr(-0.01, 0.03), hh), (x, -d / 2, z + hh / 2), (0, 0, rr(-0.02, 0.02)), 0.042, ("+y", "-z"), jit=0.014, grain=X)
            else:
                f = rr(0.42, 0.60)
                k.box("stone", (pier * f, d + rr(0.0, 0.04), hh), (x - pier / 2 * (1 - f), -d / 2, z + hh / 2), (0, 0, rr(-0.03, 0.03)), 0.040, ("+y", "-z"), jit=0.014, grain=X)
                k.box("stone", (pier * (1 - f), d + rr(0.0, 0.04), hh), (x + pier / 2 * f, -d / 2, z + hh / 2), (0, 0, rr(-0.03, 0.03)), 0.040, ("+y", "-z"), jit=0.014, grain=X)
            z += hh - 0.004
    n = 5                                                             # arch of wedge stones, the middle one a little proud
    rise = 0.10
    arch = lambda x: oh + rise * (1 - (2 * x / ow) ** 2)
    xs = [lerp(-ow / 2 - 0.02, ow / 2 + 0.02, i / n) for i in range(n + 1)]
    for i in range(n):
        a, b, y = xs[i], xs[i + 1], -d - (0.035 if i == n // 2 else rr(0.0, 0.015))
        ta, tb = mantel - 0.05, mantel - 0.05
        k.hexa("stone", [(a * 0.985 + 0.003, y, arch(a)), (b * 0.985 - 0.003, y, arch(b)), (a * 0.985 + 0.003, -0.05, arch(a)), (b * 0.985 - 0.003, -0.05, arch(b)),
                         (a * 1.06 + 0.003, y, ta), (b * 1.06 - 0.003, y, tb), (a * 1.06 + 0.003, -0.05, ta), (b * 1.06 - 0.003, -0.05, tb)], 0.032, ("+y",), X)
    k.poly("metal_iron", [(-ow / 2, -0.03, 0), (ow / 2, -0.03, 0), (ow / 2, -0.03, oh + rise), (-ow / 2, -0.03, oh + rise)], [(0, 1, 2, 3)], X, rnd=0.1)      # soot
    k.poly("stone", [(-ow / 2 - 0.02, -d + 0.02, 0.012), (ow / 2 + 0.02, -d + 0.02, 0.012), (ow / 2 + 0.02, -0.02, 0.012), (-ow / 2 - 0.02, -0.02, 0.012)], [(0, 1, 2, 3)], X)
    k.wplate("metal_iron", -0.30, 0.30, 0.03, 0.56, 0.03, 0.02, y=-0.03)
    for i, (a, b) in enumerate(((-0.95, -0.31), (-0.30, 0.36), (0.37, 0.95))):                              # hearth slabs
        k.hexa("stone", [(x + (0.004 if x == a else -0.004), y, z) for z in (-0.06, 0.028) for y in (-d - 0.44 + rr(-0.02, 0.02), 0.0 if abs(a + b) < 0.2 else -d + 0.03) for x in (a, b)], 0.018, ("-z", "+y"), X)
    k.box("wood_dark", (w + 0.24, d + 0.16, 0.115), (0, -(d + 0.16) / 2, mantel), (0, 0.006, 0), 0.026, ("+y",), jit=0.007, grain=X)
    for s in (-1, 1):
        k.hexa("wood_dark", [(s * (w / 2 - 0.13) + x, y, z) for z, dd in ((mantel - 0.27, 0.02), (mantel - 0.05, 0.13)) for y in (-d - dd, -d + 0.06) for x in (-0.055, 0.055)], 0.016, ("+y", "+z"), Z)
    # plaster breast that leans back to the ceiling
    b0, b1, dd0, dd1 = w * 0.40, w * 0.33, d - 0.06, 0.26
    rows = [(lerp(b0, b1, f), lerp(dd0, dd1, f), lerp(mantel + 0.05, top, f)) for f in (0.0, 0.5, 1.0)]
    vs = [Vector(p) for ww, dd, z in rows for p in ((-ww, 0, z), (-ww, -dd, z), (0, -dd - 0.012, z), (ww, -dd, z), (ww, 0, z))]
    k.poly("plaster", vs, [(5 * j + i, 5 * j + i + 1, 5 * j + i + 6, 5 * j + i + 5) for j in range(2) for i in range(4)], X, 0.5)
    lean = math.atan2(dd0 - dd1, top - mantel - 0.05)
    return Vector((0, -lerp(dd0, dd1, 0.42) - 0.012, lerp(mantel + 0.05, top, 0.42))), lean


def kettle_body(k, lid, mat="metal_brass", grip="wood"):
    """Round-bellied kettle on its bottom, spout toward -X. lid: Kit for the lid. Returns spout tip, lid rim and top of the handle."""
    k.lathe(mat, [(0, 0), (0.098, 0.0), (0.134, 0.035), (0.140, 0.075), (0.112, 0.125), (0.070, 0.150), (0.064, 0.158), (0.054, 0.154), (0.054, 0.135)], 13, edge=[0, 0.4, 0, 0, 0, 0.6, 0.3, 0])
    k.poly("metal_iron", [pol(0.056, TAU * i / 10, 0.138) for i in range(10)], [tuple(range(10))], X, rnd=0.0)
    pts = [(-0.105, 0, 0.060), (-0.160, 0, 0.080), (-0.192, 0, 0.125), (-0.222, 0, 0.158)]
    k.tube(mat, pts, [0.030, 0.023, 0.016, 0.013], 7, up=Y)
    arc = [Vector((0.118 * math.cos(math.pi * i / 8), 0, 0.128 + 0.175 * math.sin(math.pi * i / 8))) for i in range(9)]
    k.tube(mat, arc[:4], 0.007, 4, up=Y, caps=False)
    k.tube(mat, arc[5:], 0.007, 4, up=Y, caps=False)
    k.tube(grip, arc[3:6], [0.013, 0.016, 0.013], 6, up=Y)
    with lid.at(M=k.M @ Matrix.Translation((0, 0, 0.157))):
        lid.lathe(mat, [(0.0, -0.004), (0.052, -0.004), (0.066, 0.000), (0.062, 0.008), (0.030, 0.026), (0.008, 0.036)], 11, edge=[0, 0.3, 0.8, 0, 0])
        lid.ball(grip, 0.016, (0, 0, 0.049), sides=6, rings=3)
    return Vector(pts[-1]), Vector((0, 0, 0.157)), Vector((0, 0, 0.303))


def home_wren():
    H = Home("home_wren", "a", curtain="cloth_plum", tie="cloth_mustard", joists=5)
    k, F = H.k, H.F
    scarf = ("cloth_plum", "cloth_mustard", "cloth_plum", "cloth_cream")
    deg = math.radians

    # ---- the fire on the chimney wall
    fm = H.wall("right", y=0.05)
    with k.at(M=fm):
        c, lean = fireplace(k)
        with k.at(c, (lean, 0, 0)):                                                                       # the whale above the mantel, cut from one plank
            body = [(-0.52, -0.02), (-0.47, -0.105), (-0.34, -0.150), (-0.12, -0.155), (0.10, -0.110), (0.30, -0.020), (0.40, 0.070), (0.455, 0.090), (0.56, 0.060), (0.525, 0.150), (0.545, 0.260), (0.460, 0.225), (0.385, 0.160),
                    (0.25, 0.115), (0.06, 0.145), (-0.18, 0.160), (-0.38, 0.120), (-0.49, 0.055)]
            slab(k, "wood", body, 0.034, (0, -0.014, 0), (math.pi / 2, 0, 0), worn=0.9)
            slab(k, "cloth_cream", [(-0.500, -0.035), (-0.455, -0.095), (-0.335, -0.135), (-0.12, -0.140), (0.08, -0.100), (-0.06, -0.075), (-0.28, -0.060)], 0.012, (0, -0.034, 0), (math.pi / 2, 0, 0), worn=0.2)
            slab(k, "wood_dark", [(-0.17, -0.055), (-0.03, -0.065), (0.08, -0.190), (-0.01, -0.200)], 0.016, (0, -0.040, 0), (math.pi / 2, 0, 0))
            k.ball("metal_brass", (0.014, 0.010, 0.014), (-0.375, -0.034, 0.000), sides=7, rings=3)
        with k.at((0, -0.26, 0.030)):                                                                     # andirons and logs
            for s in (-1, 1):
                k.tube("metal_iron", [(s * 0.20, 0.13, 0.055), (s * 0.20, -0.17, 0.055), (s * 0.20, -0.18, 0.16)], 0.015, 4, up=X)
                k.ball("metal_brass", 0.022, (s * 0.20, -0.18, 0.175), sides=6, rings=3)
            for a, b, r in (((-0.30, 0.03, 0.105), (0.30, 0.05, 0.110), 0.048), ((-0.27, -0.09, 0.105), (0.31, -0.07, 0.105), 0.043), ((-0.22, 0.00, 0.190), (0.24, -0.05, 0.180), 0.040)):
                a, b = Vector(a), Vector(b)
                k.tube("wood_dark", [a, a.lerp(b, 0.5) + Z * 0.008, b], [r, r * 1.04, r * 0.92], 7)
                for p, q in ((a, b), (b, a)):
                    d = (p - q).normalized()
                    with k.at(p + d * 0.001, d.to_track_quat("Z", "Y").to_euler()):
                        k.poly("plank", [pol(r * 0.88, TAU * i / 7, 0.0) for i in range(7)], [tuple(range(7))], X)
        # the crane is swung out over the hearth: the kettle hangs free in front of the stones, ready to pour
        px, py, kx, ky, kz = 0.575, -0.565, 0.30, -0.80, 0.665
        az = kz + 0.303 + 0.090
        k.tube("metal_iron", [(px, py, 0.60), (px, py, az + 0.035)], 0.015, 6)
        for z in (0.66, az - 0.045):
            k.box("metal_iron", (0.055, 0.075, 0.034), (px, py + 0.022, z), bev=0.0, skip=("+y",))
        out_ = Vector((kx - px, ky - py, 0)).normalized()
        k.bar("metal_iron", [Vector((px, py, az)), Vector((kx, ky, az)) + out_ * 0.03, Vector((kx, ky, az + 0.030)) + out_ * 0.055], 0.016, 0.026)
        k.tube("metal_iron", [Vector((px, py, az - 0.27)), Vector((px, py, az - 0.10)) + out_ * 0.12, Vector((px, py, az - 0.008)) + out_ * 0.27], 0.009, 4, caps=False)
        k.tube("metal_iron", [(kx, ky, az), (kx, ky, kz + 0.303 + 0.050)], 0.006, 4, caps=False)
        k.ring("metal_iron", 0.024, 0.006, (kx, ky, kz + 0.303 + 0.028), (math.pi / 2, 0, 0), 8, 3)            # sits on the grip, nothing is under it: the kettle can leave it
        bottom = Vector((kx, ky, kz))
        kp = fm @ bottom
        kettle, lid = H.part("kettle", kp), H.part("kettle_lid", kp + Z * 0.157)                      # both directly under the home: the game carries the lid along
        sp = fm @ Matrix.Translation(bottom) @ Matrix.Rotation(math.pi / 2, 4, "Z")                            # the spout looks straight into the room
        with kettle.at(M=sp):
            tip, rim, _ = kettle_body(kettle, lid)
        H.spot("kettle_spout", sp @ tip, facing=(sp.to_3x3() @ -X))
        H.spot("hearth", fm @ Vector((0, -0.28, 0.12)), facing=fm.to_3x3() @ FRONT)
        H.glows.append((fm @ Vector((0, -0.42, 0.35)), (1.0, 0.50, 0.20), 34))
        # sixty years of whittling: the mantel starts with her first whale and ends with her best
        for i, (x, L, q) in enumerate(((-0.68, 0.13, 0.1), (-0.44, 0.16, 0.4), (-0.14, 0.19, 0.8), (0.21, 0.24, 1.0))):
            carved_whale(k, "wood" if i % 2 else "wood_dark", L, (x, -0.50 + rr(-0.02, 0.02), 1.262 + L * 0.155), (rr(-0.05, 0.05) * (1 - q), 0, rr(-0.25, 0.25)), 6, skill=q, eye="metal_brass" if q > 0.7 else None)
        flame = candle(k, (0.62, -0.48, 1.258))
        H.lamp(flame, 7)
        k.tally("fire")
        # tools and wood beside it
        small_logs(k, 3, 3, 0.075, 0.36, (1.10, -0.20, 0))
        k.tube("metal_iron", [(-0.93, -0.40, 0.02), (-0.92, -0.10, 0.80)], 0.010, 5)
        k.ring("metal_iron", 0.030, 0.007, (-0.92, -0.088, 0.83), (math.pi / 2, 0, 0), 6, 3)
    H.solid((1.72, 0.52, 2.3), (0, -0.26, 0), M=fm)
    H.solid((0.50, 0.42, 0.45), (1.11, -0.21, 0), M=fm)
    H.solid((1.90, 0.42, 0.03), (0, -0.73, 0), M=fm)                                                       # the hearth slabs, a step of three centimetres
    H.solid((0.34, 0.36, 1.10), (0.30, -0.80, 0), M=fm)                                                    # crane and kettle

    # ---- rocker, small table, basket
    at, turn = Vector((0.72, 0.40, 0)), math.atan2(1.78, 0.35)
    rm = H.floor(at.x, at.y, turn)
    rocker = H.part("rocker", rm.translation)
    with rocker.at(M=rm):
        rocking_chair(rocker)
    H.spot("rocker_seat", rm @ Vector((0, -0.01, 0.468)), facing=rm.to_3x3() @ FRONT)
    H.col["col_rocker"] = Kit()
    with H.col["col_rocker"].at(M=rm):
        col_box(H.col["col_rocker"], (0.56, 0.62, 0.45), (0, 0.02, 0.225))
        col_box(H.col["col_rocker"], (0.56, 0.12, 0.65), (0, 0.38, 0.76))
    tm = H.floor(1.12, 1.13, 0.4)
    with k.at(M=tm):
        k.lathe("wood", [(0.0, 0.500), (0.225, 0.500), (0.240, 0.512), (0.236, 0.528), (0.0, 0.530)], 13, edge=[0, 0.4, 0.9, 0], grain=X)
        k.lathe("wood", [(0.045, 0.16), (0.022, 0.26), (0.036, 0.34), (0.024, 0.42), (0.040, 0.505)], 7)
        for i in range(3):
            a = TAU * i / 3
            k.tube("wood", [pol(0.03, a, 0.21), pol(0.12, a, 0.13), pol(0.195, a, 0.012)], [0.020, 0.018, 0.016], 5, up=pol(1, a + math.pi / 2))
        k.lathe("cloth_cream", [(0.150, 0.531), (0, 0.5345)], 12, edge=0.3)                                       # doily
        book(k, "cloth_mustard", (0.12, 0.028, 0.17), (-0.115, -0.09, 0.530), (0, 0, 0.5), band="wood_dark")
    cp = tm @ Vector((0.055, 0.020, 0.5345))
    kup = H.part("cup", cp)
    with kup.at(M=Matrix.Translation(cp)):
        cup(kup, "plaster", 0.043, 0.080, turn=2.3, chip=True)
    H.spot("cup", cp, facing=(-0.6, -0.8))
    H.solid((0.44, 0.44, 0.53), (1.12, 1.13, 0))
    lampc = hanging_lamp(k, (1.12, 1.17, H.T), 0.56, "cloth_mustard", "metal_brass")
    H.lamp(lampc, 26)
    k.tally("table")

    # the basket with needles as long as oars, because the whale is large
    bm = H.floor(0.52, 1.14)
    with k.at(M=bm):
        basket(k, 0.235, 0.27, mat="rope")
        for x, y, r, m in ((-0.09, 0.03, 0.095, "cloth_plum"), (0.10, 0.00, 0.088, "cloth_cream"), (0.00, -0.12, 0.092, "cloth_mustard")):
            yarn_ball(k, m, r, (x, y, 0.215), seed=int(r * 1000), turns=1, sides=7, rings=5)
        for a, b in (((0.08, -0.12, 0.10), (-0.30, 0.10, 0.92)), ((0.44, 0.13, 0.335), (-0.40, 0.155, 0.312))):
            k.tube("wood", [a, b], [0.016, 0.014], 6, caps=False)
            k.ball("metal_brass", 0.032, b, sides=7, rings=4)
    wp = Vector((0.14, 0.98, F + 0.11))
    wool = H.part("wool", wp)
    yarn_ball(wool, "cloth_mustard", 0.11, wp, seed=5, turns=3, sides=8, rings=6)
    k.tube("cloth_mustard", [Vector((0.14, 1.03, F + 0.010)), Vector((0.05, 1.16, F + 0.007)), Vector((0.16, 1.27, F + 0.007)), Vector((0.27, 1.17, F + 0.02)), Vector((0.31, 1.15, F + 0.20)), Vector((0.38, 1.14, F + 0.285))], 0.006, 3, rnd=0.7, caps=False)
    H.solid((0.46, 0.46, 0.45), (0.52, 1.14, 0))
    k.tally("basket")

    # ---- the low bookcase along the back wall
    sx, sw_, sh = -0.32, 1.62, 0.96
    bmx = H.wall("back", x=sx)
    levels = (0.09, 0.52)
    with k.at(M=bmx):
        shelf(k, sw_, sh, 0.31, levels, crown=False, sag=0.008)
        k.box("wood", (sw_ + 0.09, 0.36, 0.045), (0, -0.175, sh + 0.018), (0, 0.004, 0), 0.014, ("+y",), jit=0.003, grain=X)
        k.box("wood", (0.030, 0.29, sh - 0.05), (0.14, -0.150, sh / 2), bev=0.0, skip=("+y", "-z", "+z"), grain=Z)
        mats = ("cloth_plum", "cloth_mustard", "wood_dark", "cloth_cream", "cloth_plum", "wood")
        gap = (-0.300, -0.236)
        books(k, -0.775, gap[0] - 0.045, levels[1], 0.31, mats, seed=4, lean=0.0)
        books(k, gap[0] - 0.045, gap[0] - 0.003, levels[1], 0.31, ("cloth_cream",), seed=2, lean=0.0, bands=None)
        books(k, gap[1] + 0.003, gap[1] + 0.045, levels[1], 0.31, ("cloth_mustard",), seed=3, lean=0.0)
        books(k, gap[1] + 0.047, 0.12, levels[1], 0.31, mats, seed=5, lean=0.0)
        books(k, 0.165, 0.50, levels[1], 0.31, mats, seed=6, lean=0.5)
        books(k, -0.775, -0.36, levels[0], 0.31, mats, seed=9, lean=0.25, size=(0.20, 0.30))
        z = levels[0]                                                                                   # a stack, a box of letters, a jar of feathers
        for i, (m, w_, t_) in enumerate((("wood_dark", 0.19, 0.045), ("cloth_mustard", 0.17, 0.035), ("cloth_plum", 0.18, 0.050), ("cloth_cream", 0.15, 0.030))):
            book(k, m, (w_, t_, 0.24), (-0.08 + rr(-0.01, 0.01), -0.17, z), (0, 0, math.pi / 2 + rr(-0.2, 0.2)))
            z += t_
        k.box("wood", (0.32, 0.22, 0.17), (0.42, -0.165, levels[0] + 0.085), (0, 0, 0.05), 0.012, ("-z",), grain=X)
        k.box("wood_dark", (0.335, 0.235, 0.035), (0.42, -0.165, levels[0] + 0.180), (0, 0, 0.05), 0.010, grain=X)
        k.wplate("metal_brass", 0.395, 0.445, levels[0] + 0.12, levels[0] + 0.175, 0.012, 0.004, y=-0.282)
        k.lathe("plaster", [(0.045, 0), (0.058, 0.05), (0.050, 0.11), (0.036, 0.13), (0.042, 0.145), (0.032, 0.143), (0.030, 0.11)], 9, (0.63, -0.17, levels[1]), edge=[0, 0, 0, 0, 0.8, 0])
        for i in range(4):
            a = i * 1.7
            k.leaf(("cloth_cream", "wood", "cloth_mustard", "cloth_cream")[i], (0.63 + 0.01 * math.cos(a), -0.17, levels[1] + 0.13), pol(0.28, a, 1), pol(1, a + 1), rr(0.17, 0.24), 0.035, (0, 0.05))
    pull = 0.17 / 3
    bsize = (0.055, 0.17, 0.295)
    by = -0.075 - pull
    bp = bmx @ Vector((sum(gap) / 2, by, levels[1]))
    bookk = H.part("book", bp)
    with bookk.at(M=bmx @ Matrix.Translation((sum(gap) / 2, by, levels[1]))):                              # spine toward the room
        t_, d_, h_ = bsize
        bookk.hexa("paper", [(x, y, z) for z in (0.004, h_ - 0.006) for y in (-d_ + 0.01, -0.006) for x in (-t_ / 2 + 0.005, t_ / 2 - 0.005)], 0.0, ("-y",), Z, worn=0)
        for x in (-t_ / 2, t_ / 2 - 0.006):
            bookk.hexa("cloth_plum", [(xx, y, z) for z in (0, h_) for y in (-d_, 0) for xx in (x, x + 0.006)], 0.002, (), Z, worn=0.8)
        pts = [Vector((t_ / 2 * math.cos(a), -d_ - 0.008 * math.sin(a), 0)) for a in np.linspace(math.pi, 0, 5)]
        bookk.poly("cloth_plum", pts + [p + Z * h_ for p in pts], [(i, i + 1, i + 6, i + 5) for i in range(4)] + [(0, 5, 9, 4)[::-1]], Z, 0.8, 0.2)
        for z in (0.045, 0.23):
            bookk.poly("metal_brass", [p * 1.03 + Z * (z + o) for o in (0, 0.014) for p in pts], [(i, i + 1, i + 6, i + 5) for i in range(4)], X)
        bookk.poly("cloth_mustard", [(0.004, -d_ - 0.004, -0.0), (0.012, -d_ - 0.004, -0.0), (0.012, -d_ - 0.012, -0.07), (0.004, -d_ - 0.012, -0.07)], [(0, 1, 2, 3)], Z)      # ribbon
    H.spot("books", bmx @ Vector((sum(gap) / 2, by - bsize[1] / 2 + pull, levels[1] + bsize[2] / 2)), facing=(0, -1))
    H.solid((sw_ + 0.08, 0.36, 1.0), (0, -0.18, 0), M=bmx)
    k.tally("bookcase")

    # the whale among the stars, brass nails on cloth
    with k.at(M=H.wall("back", x=-0.33, z=1.62)):
        framed(k, 1.20, 0.60, "wood", 0.055, 0.034, back="cloth_plum", turn=-0.012)
        star = [(-0.44, 0.02), (-0.34, 0.14), (-0.12, 0.19), (0.10, 0.13), (0.27, 0.05), (0.40, 0.14), (0.50, 0.25), (0.43, 0.05), (0.47, -0.08), (0.27, 0.00), (0.02, -0.12), (-0.22, -0.13), (-0.38, -0.08)]
        line = [Vector((x, -0.0125, z)) for x, z in star]
        for a, b in list(zip(line, line[1:])) + [(line[-1], line[0])]:
            n_ = (b - a).normalized().cross(FRONT) * 0.0035
            k.poly("cloth_cream", [a - n_, a + n_, b + n_, b - n_], [(0, 1, 2, 3)], b - a)
        for i, (x, z) in enumerate(star + [(-0.30, 0.03), (0.02, 0.24), (-0.52, 0.22), (0.20, -0.21), (-0.50, -0.20), (0.53, -0.22)]):
            q = 0.027 if i in (0, 2, 6, 13) else 0.017
            k.lathe("metal_brass", [(q * 1.08, 0.0), (0, 0.012)], 4, (x, -0.010, z), (math.pi / 2, 0, i * 0.7), edge=0.4)
    k.tally("stars")

    # ---- the scarf
    ch = H.floor(0.93, 1.86, 0.10)
    with k.at(M=ch):
        chair(k, "wood", mended="cloth_mustard", back=0.94)
        with k.at((0.02, -0.02, 0.45), (0, 0, 0.3)):
            book(k, "wood_dark", (0.16, 0.04, 0.22), (0, 0, 0), (0, 0, 0.2))
            book(k, "cloth_plum", (0.15, 0.03, 0.20), (0.01, 0.01, 0.04), (0, 0, -0.25))
    H.solid((0.46, 0.52, 0.95), (0.93, 1.90, 0), 0.10)
    over = ch @ Vector((0.0, 0.285, 1.022))
    top = F + sh + 0.044
    way = [(0.53, 1.262, F + 0.300), (0.53, 1.288, F + 0.348), (0.53, 1.36, F + 0.270), (0.55, 1.50, F + 0.215), (0.63, 1.68, F + 0.34), (0.75, 1.87, F + 0.66), (0.86, 2.04, F + 0.95), over, (0.74, 2.185, F + 0.925), (0.60, 2.17, F + 0.900), (0.47, 2.15, F + 0.985),
           (0.34, 2.12, top), (0.20, 2.04, top), (0.09, 1.95, top - 0.015), (-0.02, 1.915, top - 0.10), (-0.13, 1.94, top - 0.02), (-0.26, 2.04, top), (-0.44, 2.13, top), (-0.64, 2.08, top), (-0.84, 2.13, top), (-1.01, 2.10, top), (-1.12, 2.07, top),
           (-1.215, 2.05, top - 0.06), (-1.285, 2.03, top - 0.22), (-1.345, 2.00, F + 0.67), (-1.43, 1.965, F + 0.572), (-1.56, 1.94, F + 0.556), (-1.70, 1.93, F + 0.556)]
    ribbon(Kit(), spline(way, 0.12), 0.20, 0.012, scarf)                                                   # the old flat one, thrown away: whatever comes after it keeps its random numbers
    way[4:7] = [(0.63, 1.68, F + 0.285), (0.755, 1.875, F + 0.555), (0.855, 2.035, F + 0.885)]             # wool is heavy: it hangs down between the things it lies on
    way[8:11] = [(0.895, 2.196, F + 0.940), (0.868, 2.200, F + 0.810), (0.735, 2.182, F + 0.735), (0.585, 2.165, F + 0.820), (0.475, 2.15, F + 0.955)]   # it climbs up behind the chair
    dice = random.getstate()
    cn = knit(k, way, 0.215, 0.036, scarf, seed=1)
    random.setstate(dice)
    hx, hy, hh = -1.67, 1.85, 0.042                                                                       # the finished end, folded: two stacks, one across, and the fold on top
    with k.at(M=H.floor(hx - 0.155, hy, deg(90 + 7))):
        cn, za = folds(k, scarf, 11, 0.50, 0.27, hh, cn, 3, ends=(True, False), sides=(False, True))
    with k.at(M=H.floor(hx + 0.155, hy + 0.01, deg(90 - 8))):
        cn, za = folds(k, scarf, 11, 0.47, 0.27, hh, cn + 1, 5, ends=(True, False), sides=(True, False))
    dice = random.getstate()
    q = [(x, y) for x, y in ((-0.245, -0.20), (0.245, -0.20), (0.245, 0.20), (-0.245, 0.20))]
    with k.at(M=H.floor(hx, hy + 0.005, 0)):                                                             # dark wool inside, or one sees the floor between the lengths
        k.poly("cloth_plum", [(x, y, z) for z in (0.0, za - 0.012) for x, y in q], [(i, (i + 1) % 4, (i + 1) % 4 + 4, i + 4) for i in range(4)] + [(4, 5, 6, 7)], X, 0.1, dusk=[0.9] * 8)
    with k.at(M=H.floor(hx + 0.01, hy + 0.03, deg(8), z=za - 0.002)):
        k.poly("cloth_plum", [(x * 0.92, y * 0.52, z) for z in (0.0, 2 * hh - 0.012) for x, y in q], [(i, (i + 1) % 4, (i + 1) % 4 + 4, i + 4) for i in range(4)], X, 0.1, dusk=[0.9] * 8)
    random.setstate(dice)
    with k.at(M=H.floor(hx + 0.01, hy + 0.03, deg(8), z=za - 0.002)):
        cn, zc = folds(k, scarf, 2, 0.50, 0.26, hh, cn, 8)
    zf = za + zc + 0.016
    fold = H.part("scarf_fold", (hx - 0.01, hy + 0.13, F + zf))
    with fold.at(M=H.floor(hx - 0.01, hy, 0, z=zf)):
        _, zt = folds(fold, scarf, 2, 0.47, 0.25, hh, cn + 1, 11, under=True, top=4)
    H.spot("scarf", (hx - 0.01, hy, F + zf + zt), facing=(0, -1))
    tail = [Vector(q) for q in ((-1.80, 1.66, F + 0.030), (-1.785, 1.55, F + 0.018), (-1.72, 1.45, F + 0.014), (-1.61, 1.385, F + 0.014), (-1.48, 1.37, F + 0.014), (-1.36, 1.39, F + 0.014))]
    ribbon(Kit(), tail, 0.20, 0.012, scarf, 1)
    dice = random.getstate()
    knit(k, [Vector((q.x, q.y, F + 0.003 + 0.4 * max(0.0, q.z - F - 0.014))) for q in tail], 0.215, 0.034, scarf, 1, 0.13, seed=4)
    random.setstate(dice)
    for i in range(5):                                                                                   # tassels of the end she began with
        p = tail[-1] + Vector((0.0, lerp(-0.082, 0.082, i / 4), 0.006))
        d = Vector((rr(0.085, 0.11), rr(-0.03, 0.03), 0.002))
        k.tube("cloth_cream" if i % 2 else "cloth_mustard", [p, p + d * 0.30 + Z * 0.004, p + d], [0.007, 0.013, 0.017], 4)
    H.solid((0.68, 0.74, 0.64), (-1.67, 1.89, 0))
    k.tally("scarf")

    # ---- the clock across the corner
    cm = Matrix.Translation((-2.655, 2.135, F)) @ Matrix.Rotation(deg(45), 4, "Z")
    pend, hour, minute, cw = Kit(), Kit(), Kit(), Kit()
    with k.at(M=cm):
        dial, hang, whale_at = tall_clock(k, (pend, hour, minute), cw, None)
    for name, kit, p in (("clock_pendulum", pend, hang), ("clock_hour", hour, dial), ("clock_minute", minute, dial), ("clock_whale", cw, whale_at)):
        H.kids[name] = (kit, cm @ p, None)
    H.spot("clock", cm @ dial, facing=cm.to_3x3() @ FRONT)
    H.solid((0.54, 0.36, 2.0), (0, -0.17, 0), M=cm)
    H.solid((0.62, 0.62, 2.0), (-2.62, 2.10, 0))
    k.tally("clock")

    # ---- the desk under the left window: tonight's story
    dm = H.wall("left", y=0.02)
    with k.at(M=dm):
        with k.at((0, -0.29, 0)):
            table(k, 1.06, 0.52, 0.72, "wood", boards=2, leg=0.032)
        z = 0.722
        with k.at((-0.03, -0.31, z), (0, 0, 0.12)):                                                         # open book, reading glasses, pencil
            for s in (-1, 1):
                k.grid("paper", lambda u, v: Vector(((u if s > 0 else u - 1) * 0.155, (v - 0.5) * 0.22, 0.012 + 0.020 * math.sin(math.pi * min(1, (u if s > 0 else 1 - u) * 1.15)) ** 1.0 * 0.8)), 4, 1, Y)
                k.box("cloth_plum", (0.165, 0.235, 0.008), (s * 0.083, 0, 0.004), (0, 0, 0), 0.0, ("-z",))
            for s in (-1, 1):
                k.ring("metal_brass", 0.024, 0.0034, (0.075 + s * 0.029, -0.02, 0.036), (0.18, 0, 0), 7, 3)
            k.bar("metal_brass", [(0.071, -0.02, 0.040), (0.079, -0.02, 0.040)], 0.004)
            k.tube("wood_dark", [(-0.13, -0.06, 0.036), (-0.02, 0.03, 0.032)], 0.005, 5)
        flame = candle(k, (0.36, -0.20, z), h=0.13)
        H.lamp(flame, 9)
        for i in range(3):
            k.poly("paper", [(-0.33 + x * c_ - y * s_ + i * 0.012, -0.30 + x * s_ + y * c_, z + 0.003 + i * 0.002) for c_, s_ in ((math.cos(0.3 * i - 0.2), math.sin(0.3 * i - 0.2)),) for x, y in ((-0.07, -0.10), (0.07, -0.10), (0.07, 0.10), (-0.07, 0.10))], [(0, 1, 2, 3)], X)
        k.lathe("plaster", [(0.036, 0), (0.044, 0.05), (0.034, 0.10), (0.039, 0.115), (0.030, 0.112), (0.028, 0.06)], 8, (0.22, -0.12, z), edge=[0, 0, 0, 0.8, 0])
        for a in (0.4, 2.2, 4.3):
            k.tube("wood", [(0.22, -0.12, z + 0.05), Vector((0.22, -0.12, z + 0.05)) + pol(0.045, a, 0.16)], 0.005, 4)
    H.solid((1.06, 0.55, 0.74), (0, -0.285, 0), M=dm)
    with k.at(M=H.floor(-1.98, -0.10, 0.2)):
        stool(k, 0.43, 0.17, "wood", "cloth_plum")
    H.solid((0.34, 0.34, 0.45), (-1.98, -0.10, 0))
    k.tally("desk")

    with k.at(M=H.wall("left", y=-1.12, z=1.55)):                                                      # two leaves she pressed long ago
        for x, z, w_, h_, t_, m in ((-0.17, 0.02, 0.24, 0.32, 0.035, "cloth_mustard"), (0.17, -0.07, 0.20, 0.26, -0.05, "wood_dark")):
            with k.at((x, 0, z)):
                framed(k, w_, h_, "wood", 0.030, 0.022, turn=t_)
                k.poly("wood_dark", [(-0.004, -0.009, -h_ * 0.42), (0.004, -0.009, -h_ * 0.42), (0.003, -0.009, h_ * 0.1), (-0.003, -0.009, h_ * 0.1)], [(0, 1, 2, 3)], Z)
                for i, (a_, l_) in enumerate(((0.0, 0.42), (0.85, 0.32), (-0.85, 0.32), (1.65, 0.24), (-1.65, 0.24))):
                    d_ = Vector((math.sin(a_), 0, math.cos(a_)))
                    n_ = Vector((d_.z, 0, -d_.x))
                    o_, l_ = Vector((0, -0.010 - i * 0.0004, -h_ * 0.10)), l_ * h_
                    k.poly(m, [o_, o_ + d_ * l_ * 0.55 + n_ * l_ * 0.24, o_ + d_ * l_, o_ + d_ * l_ * 0.55 - n_ * l_ * 0.24], [(0, 1, 2, 3)], d_)

    # ---- bed under the front window
    bed_m = H.floor(1.83, -1.80, -math.pi / 2)                                                            # head at the right wall
    with k.at(M=bed_m):
        bed(k, 0.92, 1.88, 0.48, "wood", "cloth_plum", "cloth_cream", "cloth_mustard", head=0.94, foot=0.62, cover=0.66)
        for i, (x, y) in enumerate(((-0.24, -0.62), (0.05, -0.38), (0.27, -0.66), (-0.12, -0.12), (0.26, -0.14))):                      # patches
            m = ("cloth_mustard", "cloth_cream", "wood_dark")[i % 2]
            k.poly(m, [(x + px * c_ - py * s_, y + px * s_ + py * c_, 0.524) for c_, s_ in ((math.cos(rr(-0.3, 0.3)), math.sin(rr(-0.3, 0.3))),) for px, py in ((-0.07, -0.07), (0.07, -0.075), (0.075, 0.07), (-0.07, 0.07))], [(0, 1, 2, 3)], X)
    H.solid((0.98, 1.94, 0.50), (0, 0, 0), M=bed_m)
    H.solid((0.98, 0.10, 0.95), (0, 0.94, 0), M=bed_m)
    k.tally("bed")

    # ---- the way in: hooks, boots of two sizes, and a rug
    with k.at(M=H.wall("front", x=-0.02, z=1.42)):
        k.box("wood", (0.78, 0.028, 0.10), (0, -0.014, 0), (0, 0.02, 0), 0.010, ("+y",), grain=X)
        for x in (-0.28, 0.0, 0.28):
            k.tube("wood_dark", [(x, -0.02, 0.0), (x, -0.075, 0.012), (x, -0.095, 0.040)], [0.012, 0.011, 0.014], 5, up=X)
        pts = [Vector((-0.28 + dx, -0.075 + dy, z)) for dx, dy, z in ((0, -0.03, 0.04), (0, -0.03, -0.10), (0, -0.02, -0.40), (0, -0.02, -0.72))]
        cape = lambda u, v: Vector((-0.28 + (u - 0.5) * lerp(0.42, 0.10, v ** 0.6), -0.085 - 0.030 * math.cos(u * 5 * math.pi) * (1.15 - v) - 0.02 * v, lerp(-0.80, 0.045, v)))
        k.grid("cloth_mustard", cape, 10, 4, Z, sway=lambda u, v: 0.10 * (1 - v) ** 1.5)
        with k.at((0.28, -0.085, 0.045), (0.25, 0, 0)):                                                      # a knitted hat
            k.lathe("cloth_plum", [(0.090, -0.115), (0.098, -0.10), (0.100, -0.07), (0.086, -0.062), (0.080, -0.02), (0.0, 0.032)], 8, edge=[0, 0.4, 0.4, 0, 0])
            k.ball("cloth_cream", 0.029, (0, 0, 0.045), sides=6, rings=3)
    boots(k, (-0.42, -2.08, F), math.pi + 0.10, 0.92, "wood_dark", cuff="cloth_plum")
    boots(k, (-0.02, -2.10, F), math.pi - 0.25, 0.62, "wood", cuff="cloth_mustard", fallen=True)
    k.tally("hall")
    with k.at(M=H.floor(-0.40, 0.02, 0.06)):
        rug(k, 2.45, 1.75, ("cloth_plum", "cloth_mustard", "cloth_plum", "cloth_cream", "cloth_mustard", "cloth_plum"), "oval", bands=(1.0, 0.86, 0.78, 0.52, 0.46, 0.24), sides=21)
    k.tally("rug")

    H.done(lean=True, eyes={"back": (-0.9, -1.75), "right": (-2.0, -0.7), "front": (0.35, 1.35), "left": (1.9, -0.65)},
           views=[("fire", (0.55, -0.95, F + 1.45), (2.45, 0.25, F + 0.75), 22), ("clock", (-0.95, 0.35, F + 1.5), (-2.45, 1.95, F + 1.15), 24), ("scarf", (-0.55, 0.15, F + 1.55), (-0.45, 2.1, F + 0.62), 20),
                  ("rocker", (-0.25, -0.55, F + 1.35), (1.05, 0.65, F + 0.55), 30), ("desk", (-1.05, -0.95, F + 1.5), (-2.6, 0.1, F + 0.75), 26), ("door", (-1.375, -2.45, F + 1.6), (0.2, 1.4, F + 0.75), 17)])


# ------------------------------------------------------------------ Pip, for whom everything is a toy
MARBLE = 0.045
GUTTER = [(-0.044, -0.066), (0.044, -0.066), (0.064, -0.050), (0.064, -0.004), (0.050, -0.004), (0.040, -0.032), (0.018, -0.0465), (-0.018, -0.0465), (-0.040, -0.032), (-0.050, -0.004), (-0.064, -0.004), (-0.064, -0.050)]
RUN = dict(x=0.19, y=3.01, start=(0.55, 1.75), funnel=(1.42, 2.87), wheel=1.20, tip=0.110, cup=0.53)


def marble_run():
    """Where the middle of the marble goes, from the hand that lets it go to the cup, as points every few millimetres; heights from the floor.
    Returns the points and the places of everything the wood is built round."""
    x0, y1, (ys, zs), (fx, fy), yw, tip = RUN["x"], RUN["y"], RUN["start"], RUN["funnel"], RUN["wheel"], RUN["tip"]
    R, P, mark = 0.24, [], {}

    def go(f, length, drop):
        """Follow f(t) -> (x, y) for t in 0..1 while losing `drop` of height."""
        n, z = max(2, round(length / 0.004)), P[-1].z if P else zs
        for i in range(0 if not P else 1, n + 1):
            t = i / n
            P.append(Vector((*f(t), z - drop * t)))

    def through(pts):
        P.extend(spline([P[-1]] + [Vector(p) for p in pts], 0.004)[1:])
    here = lambda name: mark.__setitem__(name, len(P) - 1)
    bend = lambda cx, cy, r, a0, a1: lambda t: (cx + r * math.cos(lerp(a0, a1, t)), cy + r * math.sin(lerp(a0, a1, t)))
    # along the left wall with one swing into the room, round the corner, along the back wall
    ya, yb = 1.05, 2.35
    swing = lambda y: x0 + 0.085 * math.sin(math.pi * clamp((y - ya) / (yb - ya))) ** 2
    go(lambda t: (swing(lerp(ys, y1 - R, t)), lerp(ys, y1 - R, t)), 2.23, 0.092)
    go(bend(x0 + R, y1 - R, R, math.pi, math.pi / 2), 0.377, 0.016)
    go(lambda t: (lerp(x0 + R, fx - 0.13, t), y1), fx - 0.13 - x0 - R, 0.034)
    here("rim")
    # over the rim into the funnel, two turns and a bit, and down through its neck
    r0, zn = y1 - fy, P[-1].z - 0.163
    n = 34
    for i in range(1, n + 1):
        d = 0.13 * (1 - i / n)
        P.append(Vector((fx - d, y1, zn + 0.132 + 0.031 * (d / 0.13) ** 1.35)))
    here("funnel")
    slope, turns = math.tan(math.radians(38)), 2.15
    n = 420
    for i in range(1, n + 1):
        t = i / n
        a, r = math.pi / 2 - TAU * turns * t, r0 - (r0 - 0.026) * t ** 1.5
        P.append(Vector((fx + r * math.cos(a), fy + r * math.sin(a), zn + 0.042 + (r - 0.025) * slope)))
    a1, z1 = math.pi / 2 - TAU * turns, P[-1].z
    n = 24
    for i in range(1, n + 1):
        t = i / n
        r = 0.026 * (1 - t) ** 1.3
        P.append(Vector((fx + r * math.cos(a1 - 2.6 * t), fy + r * math.sin(a1 - 2.6 * t), z1 - (z1 - zn + 0.035) * t ** 1.3)))
    za = zn - 0.080
    while P[-1].z > za + 0.004:
        P.append(P[-1] - Z * 0.004)
    q = 0.075
    for i in range(1, 31):
        a = math.pi / 2 * i / 30
        P.append(Vector((fx - q * (1 - math.cos(a)), fy, za - q * math.sin(a))))
    here("landed")
    # back along the wall, once round in a circle, round the corner again
    xa, xb = fx - q, 1.03
    go(lambda t: (lerp(xa, xb, t), lerp(fy, y1, smooth(0, 1, t))), 0.36, 0.016)
    xl, rl = 0.87, 0.165
    go(lambda t: (lerp(xb, xl, t), y1), xb - xl, 0.007)
    here("loop")
    go(bend(xl, y1 - rl, rl, math.pi / 2, math.pi / 2 + TAU), TAU * rl, 0.148)
    here("looped")
    go(lambda t: (lerp(xl, x0 + R, t), y1), xl - x0 - R, 0.018)
    go(bend(x0 + R, y1 - R, R, math.pi / 2, math.pi), 0.377, 0.015)
    here("bridge")
    go(lambda t: (x0, lerp(y1 - R, yw - 0.004, t)), y1 - R - yw, 0.064)
    here("wheel")
    zw = P[-1].z - tip - 0.078                                                                            # over the wheel, down with its paddle
    through([(x0, yw - dy, zw + dz) for dy, dz in ((0.050, tip + 0.066), (0.098, 0.134), (0.123, 0.066), (0.129, -0.004), (0.147, -0.052), (0.195, -0.080), (0.270, -0.089))])
    here("under")
    y2 = RUN["cup"] + 0.13
    go(lambda t: (x0, lerp(P[mark["under"]].y, y2, t)), P[-1].y - y2, 0.013)
    here("last")
    ze = P[-1].z
    through([(x0, y2 - dy, ze - dz) for dy, dz in ((0.052, 0.010), (0.090, 0.031), (0.115, 0.055), (0.130, 0.076))])
    # one gentle hand over all of it: corners of the drawing become curves
    w = 5
    S = [sum((P[clamp_i(i + j, len(P))] for j in range(-w, w + 1)), Vector()) / (2 * w + 1) for i in range(len(P))]
    S[0], S[-1] = P[0], P[-1]
    return S, mark, dict(zn=zn, zw=zw)


def clamp_i(i, n):
    return max(0, min(n - 1, i))


def even(P, step):
    """Points of the line P at even distances of about `step`, first and last included."""
    s = [0.0]
    for a, b in zip(P, P[1:]):
        s.append(s[-1] + (b - a).length)
    n = round(s[-1] / step)
    out, j = [], 0
    for i in range(n + 1):
        t = s[-1] * i / n
        while j < len(s) - 2 and s[j + 1] < t:
            j += 1
        out.append(P[j].lerp(P[j + 1], (t - s[j]) / max(s[j + 1] - s[j], 1e-9)))
    return out, s[-1]


def sparse(P, tol=0.0016, longest=0.42):
    """As few points of the line P as the wood needs to follow it."""
    out, i = [P[0]], 0
    while i < len(P) - 1:
        j, best = i + 1, i + 1
        while j < len(P) and (P[j] - P[i]).length < longest:
            d = P[j] - P[i]
            if d.length > 1e-6 and max((((P[m] - P[i]).cross(d)).length / d.length for m in range(i, j, max(1, (j - i) // 8))), default=0) > tol:
                break
            best = j
            j += 1
        i = best
        out.append(P[i])
    return out


def paper_whale(k, mat, s=1.0, eye="stone_dark"):
    """Whale folded from one sheet, nose toward -X. Paper is drawn from the front only, so every sheet has two."""
    v = [Vector(p) * s for p in ((-0.125, 0, 0.005), (-0.02, 0, 0.062), (-0.03, 0.050, -0.018), (-0.03, -0.050, -0.018), (0.085, 0, 0.012), (-0.03, 0, -0.045), (0.140, 0.062, 0.052), (0.140, -0.062, 0.052), (0.118, 0, 0.022), (0.075, 0, 0.022))]
    k.poly(mat, v, [(0, 1, 3), (1, 0, 2), (1, 4, 3), (4, 1, 2), (0, 3, 5), (2, 0, 5), (3, 4, 5), (4, 2, 5), (9, 8, 6), (9, 6, 8), (9, 7, 8), (9, 8, 7)], X, edge=0.4)
    for y in (1, -1):
        c = Vector((-0.078, 0.0265 * y, 0.012)) * s
        a, b = Vector((0.010, 0.0045 * y, -0.001)) * s, Vector((0.002, -0.0045 * y, 0.010)) * s
        k.poly(eye, [c - a, c - b, c + a, c + b], [(0, 1, 2, 3) if y < 0 else (3, 2, 1, 0)], X, edge=0)


def paper_gull(k, mat, s=1.0, lift=0.05):
    v = [Vector(p) * s for p in ((-0.095, 0, 0.0), (0.085, 0, 0.012), (0.0, 0, -0.028), (-0.035, 0, 0.012), (0.040, 0, 0.012), (0.012, 0.105, 0.030 + lift), (0.055, 0.205, lift * 0.7), (0.012, -0.105, 0.030 + lift), (0.055, -0.205, lift * 0.7))]
    fs = [(0, 3, 2), (3, 4, 2), (4, 1, 2), (3, 5, 4), (4, 5, 6), (3, 4, 7), (4, 8, 7)]
    k.poly(mat, v, fs + [f[::-1] for f in fs], X, edge=0.4)


def paper_boat(k, mat, s=1.0):
    v = [Vector(p) * s for p in ((-0.125, 0, 0.045), (0.125, 0, 0.045), (0, 0.052, 0.012), (0, -0.052, 0.012), (-0.055, 0, -0.030), (0.055, 0, -0.030), (-0.050, 0, 0.0), (0.050, 0, 0.0), (0, 0, 0.098))]
    fs = [(0, 4, 5, 1, 3), (1, 5, 4, 0, 2), (6, 7, 8)]
    k.poly(mat, v, [(0, 4, 3), (4, 5, 3), (5, 1, 3), (0, 2, 4), (4, 2, 5), (5, 2, 1), (4, 0, 3), (5, 4, 3), (1, 5, 3), (2, 0, 4), (2, 4, 5), (2, 5, 1), (6, 7, 8), (7, 6, 8)], X, edge=0.4)


def bracket(k, dist, z, paint, plate=0.17, wide=0.150):
    """Carries a track whose underside is at height z, dist away from the wall (wall frame)."""
    k.box("wood", (0.046, 0.018, plate), (0, -0.009, z - plate / 2 + 0.012), bev=0.0, skip=("+y",))
    k.bar("wood", [(0, -0.010, z - 0.024), (0, -dist - 0.052, z - 0.024)], 0.030, 0.020, caps=True)
    k.bar("wood", [(0, -0.014, z - plate + 0.022), (0, -dist * 0.94, z - 0.033)], 0.022, 0.018, up=X, caps=False)
    with k.at((0, -dist, z)):
        k.box(paint, (0.052, wide, 0.016), (0, 0, -0.007), bev=0.0)
        for s in (1, -1):
            k.box(paint, (0.052, 0.011, 0.050), (0, s * (wide / 2 - 0.0055), 0.023), bev=0.0, skip=("-z",))


def toy_block(k, mat, size, at, turn=0.0):
    k.box(mat, size, at, (0, 0, turn), 0.008, ("-z",), grain=X)


def home_pip():
    H = Home("home_pip", "b", timber="wood", frame="wood", curtain="cloth_coral", tie="cloth_sky", rod="metal_brass", dado=("paint_sky", 0.60), rail="wood", joists=4, girder=False,
             curtains={1: "tied", 2: "tied", 3: "short"})
    k, F = H.k, H.F
    deg = math.radians
    up = lambda p, dz=0.0: Vector((p[0], p[1], p[2] + F + dz))

    # ---- the marble run: first the line, then the wood round it
    P, mark, at_ = marble_run()
    line = [up(p) for p in P]
    x0, y1, (fx, fy), yw, tip = RUN["x"], RUN["y"], RUN["funnel"], RUN["wheel"], RUN["tip"]
    zn, zw = at_["zn"] + F, at_["zw"] + F
    path, length = even(line, 0.060)
    lead = [line[0] - (line[12] - line[0]).normalized() * 0.075]
    first = next(i for i in range(mark["funnel"], mark["landed"]) if line[i].z < zn - 0.05 and (line[i + 1] - line[i]).normalized().z > -0.80)
    again = next(i for i in range(mark["wheel"], mark["under"]) if line[i].z < zw - 0.045 and (line[i + 1] - line[i]).normalized().z > -0.72)
    count = 0
    for a, b, head in ((0, mark["rim"] - 6, lead), (first, mark["wheel"], []), (again, mark["last"], [])):
        pts = head + sparse(line[a:b + 1])
        cut, run = [0], 0.0                                                                                # pieces of about half a metre, each from another board
        for i in range(1, len(pts)):
            run += (pts[i] - pts[i - 1]).length
            if run > 0.50 and i < len(pts) - 2:
                cut.append(i)
                run = 0.0
        cut.append(len(pts) - 1)
        for i, (p, q) in enumerate(zip(cut, cut[1:])):
            piece = pts[p:q + 1]
            # neighbours give the piece its direction at both ends
            before, after = pts[p - 1] if p else pts[0] * 2 - pts[1], pts[q + 1] if q < len(pts) - 1 else pts[-1] * 2 - pts[-2]
            track(k, ("paint_coral", "plank", "paint_sky", "plank")[count % 4], [before] + piece + [after], caps=(p == 0, q == len(pts) - 1))
            count += 1
    k.tally("track")
    paints = ("paint_coral", "paint_sky")
    n = 0

    def hold(wall, i, plate=0.17):
        nonlocal n
        p = line[i]
        f = H.wall(wall, x=p.x if wall == "back" else None, y=p.y if wall == "left" else None)
        with k.at(M=f):
            bracket(k, -(f.inverted() @ p).y, p.z - F - 0.066, "metal_brass", plate)
        n += 1
    near = lambda a, b, key: min(range(mark.get(a, 0), mark[b] + 1), key=key)
    for y in (0.62, 1.22, 1.72, 2.20, 2.68):
        hold("left", min(range(0, mark["rim"]), key=lambda i: abs(line[i].y - y) + (9 if line[i].x > 0.40 else 0)), 0.17 if y < 1 or y > 2.3 else 0.22)
    for x in (0.56, 1.02):
        hold("back", min(range(0, mark["rim"]), key=lambda i: abs(line[i].x - x) + (9 if line[i].y < 2.9 else 0)))
    hold("back", near("landed", "loop", lambda i: abs(line[i].x - 1.27)), 0.22)
    hold("back", near("looped", "bridge", lambda i: abs(line[i].x - 0.55)))
    hold("left", near("bridge", "wheel", lambda i: abs(line[i].y - 2.60)))
    hold("left", near("bridge", "wheel", lambda i: abs(line[i].y - 1.34)))
    hold("left", near("under", "last", lambda i: abs(line[i].y - 0.80)))
    with k.at(line[0] + Vector((0, -0.084, -0.012)), (math.pi / 2, 0, 0)):                                 # the start: a round board with a flag
        k.lathe("paint_coral", [(0.0, -0.010), (0.078, -0.010), (0.078, 0.010), (0.0, 0.010)], 12, edge=[0, 0.7, 0])
    k.tube("wood", [line[0] + Vector((-0.045, -0.084, 0.05)), line[0] + Vector((-0.045, -0.084, 0.27))], 0.006, 4)
    a = line[0] + Vector((-0.045, -0.084, 0.265))
    for f in ((0, 1, 2), (2, 1, 0)):
        k.poly("paint_sky", [a, a - Z * 0.085, a + Vector((0.03, 0.125, -0.050))], [f], Y, edge=0.2)
    # the funnel
    prof = [(0.059, -0.052), (0.059, 0.005 * math.tan(deg(38))), (0.190, 0.136 * math.tan(deg(38)))]
    with k.at((fx, fy, zn)):
        k.lathe("wood", prof[::-1], 18, rnd=0.7)
        k.lathe("paint_coral", [(0.059, -0.052), (0.070, -0.052), (0.070, 0.004), (0.200, prof[2][1] - 0.006), (0.200, prof[2][1] + 0.006), (0.190, prof[2][1])], 18, edge=[0.6, 0, 0, 0.6, 0.9])
        k.lathe("paint_sky", [(0.071, -0.046), (0.081, -0.040), (0.081, -0.020), (0.071, -0.014)], 12, edge=[0.6, 0.3, 0.6])
    with k.at(M=H.wall("back", x=fx)):
        z, dist = zn - F - 0.030, 3.12 - fy - 0.066
        k.box("wood", (0.050, 0.018, 0.24), (0, -0.009, z - 0.09), bev=0.0, skip=("+y",))
        k.bar("wood", [(0, -0.01, z), (0, -dist, z)], 0.030, 0.022)
        k.bar("wood", [(0, -0.014, z - 0.19), (0, -dist * 0.86, z - 0.010)], 0.022, 0.018, up=X, caps=False)
    # the circle and its mast
    lp, lq = line[mark["loop"]], line[mark["looped"]]
    c = Vector((lp.x, lp.y - 0.165, 0))
    k.tube("wood", [c + Z * (lq.z - 0.150), c + Z * (lp.z + 0.115)], 0.014, 6)
    k.ball("paint_coral", 0.030, c + Z * (lp.z + 0.135), sides=8, rings=5)
    for z in (lq.z - 0.120, lp.z + 0.085):
        k.bar("wood", [(c.x, 3.115, z), (c.x, c.y, z)], 0.026, 0.020)
        with k.at(M=H.wall("back", x=c.x, z=z - F)):
            k.box("wood", (0.10, 0.018, 0.060), (0, -0.009, 0), bev=0.0, skip=("+y",))
    for a in (150, 235, 320):
        i = min(range(mark["loop"], mark["looped"]), key=lambda i: ((line[i] - c).xy - Vector((math.cos(deg(a)), math.sin(deg(a)))) * 0.165).length)
        p = line[i] - Z * 0.076
        k.bar("paint_sky", [Vector((c.x, c.y, p.z)), p + (p - Vector((c.x, c.y, p.z))).normalized() * 0.045], 0.024, 0.020)
    # the bridge over a river that is a scarf
    ym, zb = 1.93, 0.735
    ib = near("bridge", "wheel", lambda i: abs(line[i].y - ym))
    under = lambda y: line[near("bridge", "wheel", lambda i: abs(line[i].y - y))]
    with k.at(M=H.wall("left", y=ym, z=zb)):
        board_on_wall(k, 0.96, 0.255, "wood", brackets="wood")
    for s in (-1, 1):
        pts = []
        for i in range(9):
            t = -1 + 2 * i / 8
            y = ym + t * 0.36
            pts.append(Vector((x0 + s * 0.050, y, F + zb + (under(y).z - F - zb - 0.066 - 0.018) * math.sqrt(max(0.0, 1 - (abs(t) ** 2.4))))))
        k.bar("paint_coral", pts, 0.026, 0.034, up=[Vector((1, 0, 0))] * 9, caps=False)
        for i in range(5):
            p = under(ym + lerp(-0.34, 0.34, i / 4)) + X * s * 0.0735
            k.bar("wood", [p - Z * 0.068, p + Z * 0.062], 0.015, up=X)
        a, b = under(ym - 0.40) + Vector((s * 0.0735, 0, 0.066)), under(ym + 0.40) + Vector((s * 0.0735, 0, 0.066))
        k.bar("paint_coral", [a, a.lerp(b, 0.5) + Z * 0.012, b], 0.019, 0.014)
    river = lambda u, v: Vector((0.085 + min(v, 0.62) / 0.62 * 0.262 + 0.012 * smooth(0.6, 0.7, v), ym - 0.05 + (u - 0.5) * (0.25 + 0.04 * math.sin(v * 9)) + 0.03 * math.sin(v * 5), F + zb + 0.006 + 0.012 * math.sin(v * 21 + u * 2) * (1 if v < 0.6 else 0.3) - max(0.0, v - 0.62) * 0.72))
    k.grid("cloth_sky", river, 4, 11, X, sway=lambda u, v: 0.10 * max(0.0, (v - 0.66) / 0.34))
    with k.at((0.285, ym + 0.03, F + zb + 0.048), (0.05, 0, 1.9)):
        paper_boat(k, "paper", 0.62)
    # the wheel
    axle = Vector((x0, yw, zw))
    wheel = H.part("run_wheel", axle)
    with wheel.at(axle, (0, math.pi / 2, 0)):                                                             # z runs along the axle
        wheel.lathe("wood", [(0.0, -0.058), (0.030, -0.058), (0.030, 0.058), (0.0, 0.058)], 8, edge=[0, 0.4, 0])
        for i in range(6):
            a = TAU * i / 6 + deg(-15)
            d, s = pol(1, a), pol(1, a + math.pi / 2)
            wheel.hexa(paints[i % 2], [d * r + s * t + Z * z for z in (-0.050, 0.050) for t in (-0.0055, 0.0055) for r in (0.024, tip)], 0.0, (), X)
        for z in (-0.056, 0.056):
            wheel.bar("wood", [pol(0.078, TAU * i / 12, z) for i in range(12)], 0.018, 0.011, closed=True)
    k.tube("metal_brass", [(0.082, yw, zw), (0.285, yw, zw)], 0.0085, 6)
    k.ball("metal_brass", 0.016, (0.287, yw, zw), sides=7, rings=4)
    with k.at(M=H.wall("left", y=yw, z=zw - F)):
        k.lathe("paint_coral", [(0.055, 0.0), (0.055, 0.014), (0.045, 0.020), (0.0, 0.020)], 12, rot=(math.pi / 2, 0, 0), edge=[0, 0.8, 0])
    tips = [axle + Vector((0, math.sin(TAU * i / 6 - deg(15)), -math.cos(TAU * i / 6 - deg(15)))) * tip for i in range(6)]
    ih = next(i for i in range(mark["wheel"], mark["under"]) if min((line[i] - q).length for q in tips) < MARBLE)
    H.spot("run_wheel_at", line[ih])
    # bell and cup
    ic = near("under", "last", lambda i: abs(line[i].y - 0.735))
    bl = line[ic] + Z * 0.110
    bell = H.part("run_bell", bl)
    with bell.at(bl):
        bell.ring("metal_brass", 0.009, 0.0028, (0, 0, -0.006), (0, math.pi / 2, 0), 7, 3)
        bell.lathe("metal_brass", [(0.036, -0.072), (0.030, -0.062), (0.024, -0.040), (0.020, -0.022), (0.0, -0.013)], 11, edge=[0.8, 0, 0, 0.3])
        bell.lathe("metal_brass", [(0.0, -0.020), (0.022, -0.040), (0.036, -0.072)], 11)
        bell.ball("metal_brass", 0.009, (0, 0, -0.066), sides=6, rings=4)
    k.tube("metal_brass", [(0.082, bl.y, bl.z - 0.06), (0.100, bl.y, bl.z + 0.020), (0.150, bl.y, bl.z + 0.030), (x0, bl.y, bl.z + 0.006)], 0.006, 4, up=Y)
    H.spot("run_bell_at", line[near("under", "last", lambda i: abs(line[i].y - 0.795))])
    end = line[-1]
    with k.at(end - Z * MARBLE):
        k.lathe("paint_sky", [(0.0, -0.012), (0.045, -0.012), (0.070, 0.012), (0.080, 0.052), (0.076, 0.056), (0.070, 0.052), (0.058, 0.014), (0.022, -0.001), (0.0, -0.001)], 14, edge=[0, 0.3, 0, 0.8, 0.8, 0, 0, 0])
    with k.at(M=H.wall("left", y=end.y, z=end.z - F - MARBLE - 0.012)):
        k.box("wood", (0.20, 0.215, 0.022), (0, -0.1075, -0.011), bev=0.005, skip=("+y",), grain=X)
        k.bar("wood", [(0, -0.012, -0.15), (0, -0.16, -0.022)], 0.026, 0.022, up=X, caps=False)
        k.box("wood", (0.046, 0.018, 0.17), (0, -0.009, -0.085), bev=0.0, skip=("+y",))
    marble = H.part("marble", end)
    with marble.at(end):
        marble.ball("glass_clear", MARBLE, sides=12, rings=8)
        for j, m in enumerate(paints):                                                                    # two twisted ribbons inside
            t = lambda a, r: Vector((r * math.cos(a), r * math.sin(a), 0))
            pts = [t(j * math.pi + i * 0.8, 0.010 + 0.012 * math.sin(math.pi * i / 5)) + Z * lerp(-0.030, 0.030, i / 5) for i in range(6)]
            marble.tube(m, pts, [0.003, 0.009, 0.012, 0.012, 0.009, 0.003], 4, up=X)
    for i, p in enumerate(path):
        H.spot(f"run_{i:03d}", p, 0)
    H.spot("run_start", path[0])
    H.run = dict(line=line, path=path, length=length)
    steps = [(b - a).length for a, b in zip(path, path[1:])]
    climb = max(b.z - a.z for a, b in zip(path, path[1:]))
    print(f"RUN length={length:.2f} m, {len(path)} points, step {min(steps):.4f}..{max(steps):.4f}, start {path[0].z - F:.3f}, end {path[-1].z - F:.3f}, steepest rise between two points {climb:.5f}")
    H.solid((2.74, 0.30, 1.95), (0, -0.15, 0), M=H.wall("left", y=1.75))
    H.solid((1.60, 0.50, 1.95), (0, -0.25, 0), M=H.wall("back", x=0.86))
    k.tally("run")

    # ---- the bed
    bed_m = H.floor(2.985, 2.10)
    mat_, pil = Kit(), Kit()
    with k.at(M=bed_m), mat_.at(M=bed_m), pil.at(M=bed_m):
        where = bed(k, 0.95, 1.90, 0.45, "wood", "cloth_coral", "paper", "cloth_sky", head=0.84, foot=0.56, mattress=mat_, cushion=pil, blanket=mat_)
    H.kids["bed_mattress"] = (mat_, bed_m @ where["mattress"], None)
    H.kids["bed_pillow"] = (pil, bed_m @ where["pillow"], None)
    H.spot("rest", (2.655, 1.72, F + 0.476), facing=(-1, 0))
    H.solid((0.98, 1.98, 0.45), (0, 0, 0), M=bed_m)
    k.tally("bed")

    # ---- paper animals over its foot
    hang = H.hook(2, x=2.90)
    k.tube("metal_brass", [hang + Z * 0.02, hang - Z * 0.02, hang + Vector((0.012, 0, -0.034)), hang + Vector((0, 0, -0.044)), hang + Vector((-0.012, 0, -0.030))], 0.0045, 4, up=Y)
    hang = hang - Z * 0.040
    mob = H.part("mobile", hang)
    mid = hang - Z * 0.20
    mob.tube("paper", [hang, mid + Z * 0.02], 0.0028, 3, caps=False)
    arms = (0.36, 0.30)
    turn = 0.45
    ax = [Vector((math.cos(turn + i * math.pi / 2), math.sin(turn + i * math.pi / 2), 0)) for i in range(2)]
    for i, (a, L) in enumerate(zip(ax, arms)):
        mob.tube("wood", [mid - a * L + Z * (0.018 - i * 0.016), mid + Z * (0.014 - i * 0.016), mid + a * L + Z * (0.010 - i * 0.016)], [0.007, 0.009, 0.007], 5)
    mob.ball("paint_coral", 0.020, mid + Z * 0.012, sides=7, rings=4)
    ends = [mid + ax[0] * arms[0], mid + ax[1] * arms[1], mid - ax[0] * arms[0], mid - ax[1] * arms[1], mid + ax[0] * 0.17, mid - ax[0] * 0.17]
    for i, (p, drop, kind, m, a, s) in enumerate(((ends[0], 0.24, paper_whale, "paint_sky", 0.6, 1.0), (ends[1], 0.17, paper_gull, "paper", 2.2, 0.85), (ends[2], 0.27, paper_whale, "paper", -1.0, 1.1), (ends[3], 0.20, paper_boat, "paint_coral", 0.2, 0.95),
                                                   (ends[4], 0.36, paper_gull, "paper", -0.6, 0.72), (ends[5], 0.13, paper_whale, "paint_coral", 1.9, 0.72))):
        p = p - Z * 0.008
        kit = H.part(f"mobile_{i + 1}", p, "mobile")
        kit.tube("paper", [p, p - Z * (drop - 0.05 * s)], 0.0025, 3, caps=False)
        with kit.at(p - Z * drop, (0, 0, a)):
            kind(kit, m, s)
    k.tally("mobile")

    # ---- eight drawings, because one cannot choose
    def pin(wall, x, y, z, w, col, row, turn, curl=0.012):
        with k.at(M=H.wall(wall, x=x, y=y, z=z)):
            with k.at((0, -0.012, 0), (0, turn, 0)):
                sheet_part(k, "drawings_kid", field(col, row), w, w, curl=curl, n=3)
                k.lathe(paints[(col + row) % 2], [(0.011, 0.0), (0.011, 0.006), (0.0, 0.010)], 6, (0, -0.002, w / 2 - 0.022), (math.pi / 2, 0, 0), edge=0.5)
    pin("right", None, 2.18, 1.40, 0.42, 0, 0, 0.05)
    pin("right", None, 2.63, 1.52, 0.38, 1, 1, -0.07)
    pin("right", None, 2.70, 1.08, 0.36, 2, 1, 0.09)
    pin("left", None, -0.52, 1.44, 0.44, 3, 1, -0.05)
    pin("left", None, 0.00, 1.52, 0.40, 1, 0, 0.06)
    pin("left", None, -0.16, 1.02, 0.36, 2, 0, -0.09)
    pin("left", None, 1.72, 2.10, 0.46, 0, 1, 0.05)
    pin("back", 1.02, None, 2.06, 0.44, 3, 0, -0.06)
    k.tally("drawings")

    # ---- slate
    with k.at(M=H.wall("right", y=-0.125, z=0.985)):
        framed(k, 0.75, 0.50, "wood", 0.045, 0.030, back="stone_dark", turn=0.008)
        k.box("wood", (0.80, 0.060, 0.016), (0, -0.030, -0.302), bev=0.004, skip=("+y",), grain=X)
        k.tube("paper", [(-0.20, -0.035, -0.288), (-0.13, -0.038, -0.288)], 0.007, 5)
        k.tube("paint_coral", [(-0.06, -0.042, -0.288), (-0.015, -0.030, -0.288)], 0.007, 5)
        soft(k, "cloth_sky", (0.10, 0.045, 0.04), (0.24, -0.034, -0.274), (0, 0, 0.1), (2, 1, 1), 6)
        sl = k.M @ Vector((0, -0.007, 0))
    H.spot("slate", sl, 0, 0.75, 0.5, facing=(-1, 0))
    k.tally("slate")

    # ---- the spinning top
    sm = H.floor(3.02, 0.70)
    with k.at(M=sm):
        stool(k, 0.40, 0.18, "wood")
        k.lathe("paint_sky", [(0.182, 0.352), (0.186, 0.358), (0.186, 0.382), (0.182, 0.388)], 11, edge=[0.4, 0, 0.4])
    tp = sm @ Vector((0, 0, 0.397))
    spin = H.part("top", tp)
    with spin.at(tp):
        spin.lathe("metal_brass", [(0.0, 0.0), (0.006, 0.006), (0.010, 0.022)], 10)
        spin.lathe("paint_coral", [(0.010, 0.020), (0.048, 0.056)], 14, edge=0.0)
        spin.lathe("paint_sky", [(0.048, 0.056), (0.063, 0.076), (0.063, 0.086)], 14, edge=[0.1, 0.5])
        spin.lathe("paper", [(0.063, 0.086), (0.046, 0.096)], 14, edge=0.3)
        spin.lathe("paint_coral", [(0.046, 0.096), (0.016, 0.106), (0.009, 0.112)], 14, edge=[0.1, 0.1])
        spin.lathe("wood", [(0.009, 0.110), (0.0075, 0.146), (0.012, 0.150), (0.011, 0.160), (0.0, 0.161)], 9, edge=[0, 0.4, 0.4, 0])
    H.spot("top", tp, facing=(-1, 0))
    H.solid((0.32, 0.32, 0.42), (3.02, 0.70, 0))

    # ---- a chest that does not close any more
    with k.at(M=H.wall("front", x=2.80)):
        w, d, h = 0.78, 0.38, 0.36
        with k.at((0, -0.035 - d / 2, 0)):
            for s in (-1, 1):
                k.wplate("paint_coral", *sorted((s * 0.005, s * (w / 2 - 0.02))), 0.03, h, 0.018, 0.010, y=-d / 2 + 0.012)
                k.box("paint_coral", (0.022, d, h - 0.03), (s * (w / 2 - 0.011), 0, h / 2 + 0.015), bev=0.006, skip=("-z",), grain=Z)
                for y in (-1, 1):
                    k.box("metal_brass", (0.060, 0.050, 0.052), (s * (w / 2 - 0.018), y * (d / 2 - 0.012), 0.048), bev=0.008, skip=("-z",))
            k.poly("wood", [(-w / 2, -d / 2, h - 0.05), (w / 2, -d / 2, h - 0.05), (w / 2, d / 2, h - 0.05), (-w / 2, d / 2, h - 0.05)], [(0, 1, 2, 3)], X)
            k.poly("paint_coral", [(w / 2, d / 2, 0.03), (-w / 2, d / 2, 0.03), (-w / 2, d / 2, h), (w / 2, d / 2, h)], [(0, 1, 2, 3)], X)
            with k.at((0, d / 2, h), (-0.36, 0, 0)):                                                       # the lid
                k.box("paint_sky", (w + 0.03, d + 0.02, 0.030), (0, -(d + 0.02) / 2, 0.015), bev=0.010, grain=X)
                for x in (-0.24, 0.24):
                    k.box("metal_brass", (0.040, d + 0.030, 0.008), (x, -(d + 0.02) / 2, 0.033), bev=0.0, skip=("-z",))
            with k.at((-0.12, -0.095, h - 0.005), (0, 0.42, math.pi * 0.60)):                                 # who is inside there?
                carved_whale(k, "paint_sky", 0.50, sides=8, eye="stone_dark")
            k.ball("paint_coral", 0.075, (0.13, 0.02, h - 0.015), sides=8, rings=6)
            toy_block(k, "plank", (0.09, 0.09, 0.09), (0.02, 0.08, h - 0.02), 0.5)
            k.tube("paper", [(0.29, 0.13, h - 0.04), (0.33, -0.10, h + 0.055)], 0.020, 7)
            tongue = lambda u, v: Vector((0.23 + (u - 0.5) * 0.13 + 0.012 * math.sin(v * 6), -d / 2 + 0.03 - 0.045 * smooth(0, 0.35, v), h + 0.012 - 0.27 * max(0.0, v - 0.22)))
            k.grid("cloth_coral", tongue, 2, 5, X, sway=lambda u, v: 0.05 * v)
            for i in range(3):
                x = 0.23 + (i - 1) * 0.045
                k.poly("cloth_sky", [(x - 0.014, -d / 2 - 0.022, h - 0.10 - 0.0), (x + 0.014, -d / 2 - 0.022, h - 0.10), (x + 0.016, -d / 2 - 0.021, h - 0.135), (x - 0.016, -d / 2 - 0.021, h - 0.135)], [(0, 1, 2, 3)], X)
    H.solid((0.80, 0.42, 0.50), (0, -0.22, 0), M=H.wall("front", x=2.80))
    k.tally("chest")

    # ---- the castle of all blocks
    with k.at(M=H.floor(2.02, -0.60, 0.12)):
        for mat, size, at, t in (("wood", (0.13, 0.13, 0.13), (-0.19, 0.02, 0.065), 0.05), ("paint_sky", (0.13, 0.13, 0.13), (-0.19, 0.02, 0.195), -0.10), ("plank", (0.12, 0.12, 0.12), (-0.185, 0.025, 0.320), 0.12),
                                 ("paint_coral", (0.13, 0.13, 0.13), (0.17, 0.0, 0.065), -0.06), ("plank", (0.13, 0.13, 0.13), (0.17, 0.0, 0.195), 0.08), ("wood", (0.36, 0.10, 0.055), (-0.01, 0.01, 0.288), 0.02),
                                 ("paint_sky", (0.12, 0.12, 0.10), (0.165, 0.0, 0.365), 0.2), ("paint_coral", (0.10, 0.10, 0.10), (0.36, -0.12, 0.050), 0.7), ("plank", (0.10, 0.10, 0.10), (-0.02, -0.20, 0.050), 0.35)):
            toy_block(k, mat, size, at, t)
        for x, y, z in ((-0.185, 0.025, 0.380), (0.165, 0.0, 0.415)):
            k.lathe("paint_coral", [(0.085, 0.0), (0.0, 0.135)], 8, (x, y, z), edge=0.4)
        carved_whale(k, "wood", 0.17, (-0.01, 0.01, 0.342), (0, 0, 0.3), 6, eye=None)                       # the king of it
    H.solid((0.56, 0.30, 0.55), (2.02, -0.60, 0))
    k.tally("castle")

    # ---- beside the bed the lighthouse stays on all night
    with k.at(M=H.floor(2.20, 2.905, 0.04)):
        k.box("wood", (0.36, 0.34, 0.36), (0, 0, 0.18), bev=0.012, skip=("-z", "+y"), jit=0.003, grain=X)
        k.wplate("paint_coral", -0.135, 0.135, 0.06, 0.30, 0.012, 0.008, y=-0.168)
        k.ball("metal_brass", 0.013, (0, -0.19, 0.18), sides=6, rings=4)
        with k.at((-0.02, 0.01, 0.36)):
            for i in range(4):
                a, b = i / 4, (i + 1) / 4
                k.lathe(("paint_coral", "paper")[i % 2], [(lerp(0.062, 0.042, a), a * 0.22), (lerp(0.062, 0.042, b), b * 0.22)], 10, edge=0.1)
            k.lathe("wood", [(0.042, 0.216), (0.056, 0.222), (0.056, 0.232), (0.0, 0.234)], 10, edge=[0, 0.6, 0])
            k.lathe("lamp_glow", [(0.030, 0.234), (0.030, 0.282)], 8)
            k.lathe("paint_coral", [(0.046, 0.280), (0.0, 0.330)], 10, edge=0.4)
            glow = k.M @ Vector((0, 0, 0.258))
        k.box("paint_sky", (0.13, 0.17, 0.028), (0.10, -0.06, 0.374), (0, 0, 0.3), 0.004, ("-z",))
    H.lamp(glow, 7)
    H.solid((0.38, 0.38, 0.60), (2.20, 2.93, 0))
    lamp = hanging_lamp(k, H.hook(1, x=1.72) + Z * 0.02, 0.26, "cloth_coral", "metal_brass", cord="paper")
    H.lamp(lamp, 30)
    k.tally("lamps")

    a, b = Vector((0.085, -0.25, F + 2.44)), Vector((3.515, 0.28, F + 2.40))
    at = lambda t: a.lerp(b, t) - Z * 0.27 * 4 * t * (1 - t)
    k.tube("paper", [at(i / 14) for i in range(15)], 0.0035, 3, caps=False)
    for i in range(13):
        t = (i + 0.9) / 14.6
        p, q = at(t), at(t + 0.044)
        c = (p + q) / 2
        k.poly(("cloth_coral", "paper", "cloth_sky")[i % 3], [p, q, c - Z * 0.155 + Vector((0, rr(-0.02, 0.02), 0))], [(0, 2, 1)], X, sway=[0.0, 0.0, 0.30])
        if i % 3 == 1:
            k.poly("paper", [p, q, c - Z * 0.155], [(0, 1, 2)], X)
    k.tally("flags")

    # ---- the low shelf under the run
    with k.at(M=H.wall("left", y=1.83)):
        shelf(k, 1.62, 0.42, 0.25, (0.07,), "wood", back=None, crown=False, sag=0.0)
        k.box("wood", (1.68, 0.27, 0.030), (0, -0.135, 0.430), bev=0.010, skip=("+y",), grain=X)
        books(k, -0.76, -0.42, 0.07, 0.25, ("cloth_coral", "cloth_sky", "paint_sky", "wood"), size=(0.17, 0.25), seed=3, bands=None)
        k.ball("cloth_coral", 0.105, (-0.26, -0.135, 0.176), sides=9, rings=6)
        for i, (m, x) in enumerate((("paint_sky", 0.00), ("wood", 0.12), ("paint_coral", 0.24))):
            toy_block(k, m, (0.10, 0.10, 0.10), (x, -0.14 + 0.01 * i, 0.120), 0.2 * i - 0.2)
        toy_block(k, "plank", (0.10, 0.10, 0.10), (0.07, -0.135, 0.220), 0.4)
        with k.at((0.52, -0.13, 0.07)):
            k.lathe("cloth_sky", [(0.10, 0.0), (0.125, 0.12), (0.115, 0.20), (0.105, 0.195), (0.10, 0.10), (0.0, 0.08)], 10, edge=[0, 0, 0.6, 0, 0])
            for a, m, l in ((0.3, "paint_coral", 0.24), (2.2, "wood", 0.21), (4.0, "paper", 0.23)):
                k.tube(m, [(0.02 * math.cos(a), 0.02 * math.sin(a), 0.09), pol(0.075, a, l)], 0.013, 5)
    k.tally("shelf")

    # ---- how tall one gets: notches on a board beside the door
    with k.at(M=H.wall("front", x=1.92)):
        k.wplate("wood", -0.055, 0.055, 0.66, 1.62, 0.018, 0.006, sides=True)
        for i, z in enumerate((0.74, 0.80, 0.88, 0.94, 1.03, 1.09, 1.13)):
            w = 0.034 if i % 2 else 0.046
            k.poly(paints[i % 2], [(-w, -0.0190, z - 0.004), (w, -0.0190, z - 0.004), (w, -0.0190, z + 0.004), (-w, -0.0190, z + 0.004)], [(0, 1, 2, 3)], X)
        k.lathe("paint_coral", [(0.017, 0.0), (0.0, 0.010)], 5, (0, -0.018, 1.185), (math.pi / 2, 0, 0), edge=0.5)
    # ---- a whale on wheels, parked at the foot of the bed
    with k.at(M=H.floor(2.75, 1.02, 0.12)):
        k.box("wood", (0.24, 0.11, 0.022), (0, 0, 0.055), bev=0.006, skip=("-z",), grain=X)
        for x in (-0.08, 0.08):
            for s in (-1, 1):
                k.lathe("paint_coral", [(0.0, -0.010), (0.036, -0.010), (0.036, 0.010), (0.0, 0.010)], 9, (x, s * 0.066, 0.036), (math.pi / 2, 0, 0), edge=[0, 0.6, 0])
        carved_whale(k, "paint_sky", 0.34, (0, 0, 0.122), (0, 0, 0), 7, eye="stone_dark")
        cord = [(-0.12, 0, 0.055), (-0.20, 0.02, 0.008), (-0.30, 0.10, 0.006), (-0.42, 0.06, 0.006), (-0.48, -0.06, 0.006), (-0.40, -0.13, 0.006)]
        k.tube("paper", cord, 0.004, 3, up=Z)
        k.ball("paint_coral", 0.016, cord[-1], sides=6, rings=4)
    H.solid((0.36, 0.18, 0.38), (2.75, 1.02, 0), 0.12)   # higher than it looks: nobody climbs over it onto the bed
    boots(k, (0.215, 0.12, F), math.pi / 2 + 0.2, 0.66, "paint_coral", sole="wood", cuff="paint_sky", fallen=True)
    k.tally("toys")
    with k.at(M=H.floor(1.62, 1.22, 0.1)):
        rug(k, 1.55, 1.55, ("cloth_sky", "cloth_coral", "paper", "cloth_sky", "cloth_coral"), "round", bands=(1.0, 0.84, 0.64, 0.56, 0.26), sides=22, fringe=False)
    k.tally("rug")

    H.done(eyes={"back": (2.35, -0.55), "right": (0.62, 0.55), "front": (1.55, 2.45), "left": (3.15, 0.35)},
           views=[("run", (2.75, 0.62, F + 1.50), (0.42, 2.20, F + 1.10), 19), ("runside", (1.55, 0.70, F + 1.35), (0.15, 2.0, F + 1.18), 20), ("loop", (1.30, 1.55, F + 1.62), (0.95, 3.0, F + 1.22), 26), ("end", (0.98, 0.42, F + 1.25), (0.15, 0.92, F + 0.88), 24),
                  ("mobile", (1.85, 0.75, F + 1.35), (2.90, 1.62, F + 2.05), 34), ("bed", (1.45, 0.75, F + 1.55), (3.10, 2.35, F + 1.05), 20), ("toys", (1.75, 1.05, F + 1.45), (2.60, -0.70, F + 0.45), 22), ("door", (0.975, -1.05, F + 1.6), (1.9, 2.3, F + 0.95), 16)])
    return H


def track(k, mat, pts, caps=(True, True)):
    """Gutter for the marble along pts, which are the middle of the marble. The first and last point only give the direction."""
    body = pts[1:-1]
    m, vs = len(GUTTER), []
    for a, p, b in zip(pts, body, pts[2:]):
        t = ((p - a).normalized() + (b - p).normalized()).normalized()
        s = t.cross(Z).normalized()
        u = s.cross(t)
        vs += [p + s * x + u * z for x, z in GUTTER]
    n = len(body)
    face = lambda i, j: (i * m + j, (i + 1) * m + j, (i + 1) * m + (j + 1) % m, i * m + (j + 1) % m)
    out, groove = (10, 11, 0, 1, 2), (3, 4, 5, 6, 7, 8, 9)
    light = [0.0, 0.5, 0.15, 0.95, 0.1, 0.0, 0.0, 0.0, 0.1, 0.95, 0.15, 0.5]
    ends = [tuple(range(m))] * caps[0] + [tuple(range((n - 1) * m, n * m))[::-1]] * caps[1]
    k.poly(mat, vs, [face(i, j) for i in range(n - 1) for j in out] + ends, body[-1] - body[0], None, [light[j] for j in out] * (n - 1) + [0.3] * len(ends))
    k.poly("plank", vs, [face(i, j) for i in range(n - 1) for j in groove], body[-1] - body[0], None, [light[j] for j in groove] * (n - 1))



# ------------------------------------------------------------------ Bram, who has flour in the beard
def raised(k, mat, P, u0, u1, v0, v1, lift=0.014, c=0.010, rnd=None):
    """Brick that stands out of a surface. P(u, v, d): place on the surface, u to the right and v up as seen from outside, lifted by d."""
    cu = min(0.4, c / max((P(u1, v0, 0) - P(u0, v0, 0)).length, 1e-6)) * (u1 - u0)
    cv = min(0.4, c / max((P(u0, v1, 0) - P(u0, v0, 0)).length, 1e-6)) * (v1 - v0)
    vs = [P(u, v, 0.0) for u, v in ((u0, v0), (u1, v0), (u1, v1), (u0, v1))] + [P(u, v, lift) for u, v in ((u0 + cu, v0 + cv), (u1 - cu, v0 + cv), (u1 - cu, v1 - cv), (u0 + cu, v1 - cv))]
    k.poly(mat, vs, [(4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], P(u1, v0, 0) - P(u0, v0, 0), rnd, [0.0, 0.4, 0.7, 0.9, 0.7])


def arch_wall(k, mat, w, h, a, spring, rise, y, back, n=8, dark=None):
    """Wall from x = -w to w and z = 0 to h in the plane y, seen from -Y, with an arched opening of half width a that goes back to y = back."""
    arc = [(a * math.cos(math.pi * (1 - i / n)), spring + rise * math.sin(math.pi * i / n)) for i in range(n + 1)]
    inner = [(-a, 0.0)] + arc + [(a, 0.0)]
    outer = [(-w, 0.0), (-w, spring)] + [(lerp(-w, w, i / (n - 2)), h) for i in range(n - 1)] + [(w, spring), (w, 0.0)]
    m = len(inner)
    vs = [(x, y, z) for x, z in outer] + [(x, y, z) for x, z in inner]
    k.poly(mat, vs, [(j, m + j, m + j + 1, j + 1) for j in range(m - 1)], X)
    vs = [(x, y, z) for x, z in inner] + [(x, back, z) for x, z in inner]
    k.poly(mat, vs, [(j, m + j, m + j + 1, j + 1) for j in range(m - 1)], Y, edge=0.0)
    if dark:
        k.poly(dark, [(x, back, z) for x, z in inner], [tuple(range(m))[::-1]], X)


def hand(k, mat, at=(0, 0, 0), rot=(0, 0, 0), s=1.0):
    """Print of a hand, flat in the plane z = 0, fingers toward +Y."""
    with k.at(at, rot, s):
        k.poly(mat, [(-0.018, -0.050, 0), (0.016, -0.050, 0), (0.034, -0.030, 0), (0.041, 0.005, 0), (0.038, 0.030, 0), (-0.036, 0.034, 0), (-0.040, 0.004, 0), (-0.034, -0.030, 0)], [tuple(range(8))], Y)
        for x, y, l, a, w in ((-0.028, 0.034, 0.050, 0.15, 0.0085), (-0.0095, 0.036, 0.066, 0.04, 0.0088), (0.0105, 0.034, 0.061, -0.07, 0.0088), (0.0290, 0.030, 0.044, -0.24, 0.0078), (-0.034, -0.024, 0.052, 0.95, 0.0098)):
            d = Vector((-math.sin(a), math.cos(a), 0))
            q, p = Vector((d.y, -d.x, 0)) * w, Vector((x, y, 0))
            k.poly(mat, [p - q * 0.8, p + q * 0.8, p + d * l * 0.92 + q, p + d * (l + w * 0.6) + q * 0.4, p + d * (l + w * 0.6) - q * 0.4, p + d * l * 0.92 - q], [(0, 1, 2, 3, 4, 5)], Y)


BISCUIT = [(-0.036, -0.002), (-0.030, -0.016), (-0.010, -0.021), (0.012, -0.014), (0.026, -0.006), (0.040, -0.018), (0.037, 0.001), (0.041, 0.018), (0.025, 0.006), (0.010, 0.013), (-0.012, 0.019), (-0.030, 0.014)]


def biscuit(k, at, turn, bitten=False, s=1.0, t=0.009):
    """Biscuit in the shape of a whale. bitten: somebody could not wait."""
    pts = BISCUIT if not bitten else [(-0.008, -0.004), (-0.001, -0.017)] + BISCUIT[3:10] + [(0.004, 0.014), (0.002, 0.005)]
    n = len(pts)
    vs = [(x * s, y * s, z) for z in (0.0, t) for x, y in pts]
    with k.at(at, (0, 0, turn)):
        k.poly("bread", vs, [tuple(range(n, 2 * n))] + [(i, (i + 1) % n, n + (i + 1) % n, n + i) for i in range(n)], X, edge=[0.0] + [0.5] * n)


def loaf(k, kind, at=(0, 0, 0), turn=0.0, s=1.0, cells=(4, 4, 3), cut="dough"):
    """Round bread on z = 0. 0: the proud one with a cross, 1: the lazy one with three cuts, 2: the curious one, a brioche with a head."""
    w, d, h = ((0.205, 0.200, 0.130), (0.235, 0.200, 0.090), (0.190, 0.190, 0.100))[kind]
    with k.at(at, (0, 0, turn), s):
        if kind == 2:
            n, rings = 14, ((0.054, 0.0), (0.066, 0.012), (0.094, 0.056), (0.092, 0.074), (0.070, 0.094), (0.034, 0.100))
            flute = (0.03, 0.05, 0.07, 0.05, 0.02, 0.0)
            vs = [pol(r * (1 + (flute[j] if i % 2 else -flute[j])), TAU * i / n, z) for j, (r, z) in enumerate(rings) for i in range(n)]
            fs = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(5) for i in range(n)] + [tuple(range(n))[::-1], tuple(range(5 * n, 6 * n))]
            k.poly("bread", vs, fs, X, edge=[e for e in (0.0, 0.0, 0.4, 0.2, 0.0) for _ in range(n)] + [0.0, 0.0])
            k.ball("bread", (0.041, 0.041, 0.035), (0.010, -0.006, 0.112), (0.22, 0.15, 0), 9, 5)
            return
        b = k.bag.setdefault("bread", dict(v=[], f=[], uv=[], rnd=[], edge=[], sway=[]))
        n0, f0, back = len(b["v"]), len(b["f"]), k.M.inverted()
        soft(k, "bread", (w, d, 1.4 * h), (0, 0, 0.3 * h), cells=cells, e=2.25, shape=lambda p: (p.x + (0.10 * p.z if kind == 1 else 0), p.y, max(p.z, -0.3 * h)))
        crust = BVHTree.FromPolygons([back @ v for v in b["v"][n0:]], [[i - n0 for i in f] for f in b["f"][f0:]])
        top = lambda x, y: (crust.ray_cast(Vector((x, y, 1)), Vector((0, 0, -1)))[0] or Vector((x, y, 0))).z
        lines = [((-0.062, 0.0), (0.062, 0.004), 0.012), ((0.003, -0.062), (-0.002, 0.062), 0.012)] if kind == 0 else [((x - 0.020, -0.050), (x + 0.020, 0.050), 0.011) for x in (-0.052, 0.004, 0.058)] if kind == 1 else []
        for (xa, ya), (xb, yb), wide in lines:
            q = Vector((yb - ya, xa - xb, 0)).normalized()
            vs = []
            for i in range(6):
                t = i / 5
                x, y, g = lerp(xa, xb, t), lerp(ya, yb, t), wide * (0.15 + 0.85 * math.sin(math.pi * t))
                vs += [Vector((x + q.x * g * m, y + q.y * g * m, top(x + q.x * g * m, y + q.y * g * m) + 0.0025)) for m in (-1, 1)]
            k.poly(cut, vs, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(5)], Y, edge=0.0)


def spill(k, mat, pts, z=0.0, at=(0, 0, 0), turn=0.0):
    """Flat patch with a wandering outline: flour on a table or on the floor."""
    with k.at(at, (0, 0, turn)):
        k.poly(mat, [(x, y, z) for x, y in pts], [tuple(range(len(pts)))], X, rnd=0.5)


def patch_of(rx, ry, n=12, seed=0, rough=0.22):
    rng = random.Random(seed)
    f1, f2 = rng.uniform(0, 6), rng.uniform(0, 6)
    wave = lambda a: 1 + rough * (0.55 * math.sin(2 * a + f1) + 0.45 * math.sin(5 * a + f2)) + rng.uniform(-0.03, 0.03)
    return [(rx * wave(a) * math.cos(a), ry * wave(a) * math.sin(a)) for a in (TAU * i / n for i in range(n))]


def sole_print(k, mat, x, y, turn, left, z, s=1.0):
    """Print of a boot that walked through flour, toe toward -Y."""
    m = -1 if left else 1
    with k.at((x, y, z), (0, 0, turn), (s, s, 1)):
        for pts in ([(-0.030, 0.012), (-0.036, -0.045), (-0.030, -0.092), (0.004, -0.112), (0.036, -0.092), (0.040, -0.045), (0.028, 0.010)], [(-0.026, 0.078), (-0.029, 0.040), (0.026, 0.038), (0.026, 0.074), (0.0, 0.094)]):
            q = [(px * m, py, 0) for px, py in pts]
            k.poly(mat, q if m > 0 else q[::-1], [tuple(range(len(q)))], Y, rnd=0.5)


def sheaf(k, at, s=1.0, tie="cloth_mustard"):
    """Bunch of wheat hanging head down from `at`."""
    n = 8
    with k.at(at, (rr(-0.05, 0.05), rr(-0.05, 0.05), rr(0, 6)), s):
        rings = [(0.040, 0.0), (0.017, -0.085), (0.046, -0.185), (0.030, -0.225)]                         # stalks, tied
        vs = [pol(q * rr(0.93, 1.07), TAU * i / n, z + rr(-0.008, 0.008)) for q, z in rings for i in range(n)]
        k.poly("straw", vs, [(j * n + i, (j + 1) * n + i, (j + 1) * n + (i + 1) % n, j * n + (i + 1) % n) for j in range(3) for i in range(n)], Z, edge=[0.0] * n + [0.1] * n + [0.4] * n)
        k.ring(tie, 0.022, 0.008, (0, 0, -0.085), n=5, sides=3)
        for i in range(11):                                                                               # ears: eight around, three in the middle that hang lower
            out = i < 8
            a = TAU * i / (8 if out else 3) + rr(-0.12, 0.12)
            lean, q, z, long = (rr(0.34, 0.52), 0.040, rr(-0.178, -0.160), rr(0.115, 0.135)) if out else (rr(0.08, 0.20), 0.016, rr(-0.215, -0.200), rr(0.125, 0.145))
            way = Vector((math.cos(a) * math.sin(lean), math.sin(a) * math.sin(lean), -math.cos(lean)))
            side, over = way.cross(Z).normalized(), way.cross(way.cross(Z)).normalized()
            top = pol(q, a, z)
            mid = [top + way * long * 0.42 + side * 0.0165 * u + over * 0.0135 * v for u, v in ((1, 0), (0, 1), (-1, 0), (0, -1))]
            k.poly("straw", [top] + mid + [top + way * long], [f for m in range(4) for f in ((0, 1 + (m + 1) % 4, 1 + m), (5, 1 + m, 1 + (m + 1) % 4))], Z, edge=[0.5, 0.2, 0.1, 0.6] * 2)


def home_bram():
    r = 1.94
    H = Home("home_bram", "d", curtain="cloth_mustard", tie="cloth_cream", curtains={1: "short", 2: "tied", 3: "tied"}, posts=(0.56, 2.95, 4.05, 5.72))
    k, F, deg = H.k, H.F, math.radians
    place = lambda a, q=0.0, z=0.0: H.floor(*pol(q, deg(a)).xy, deg(a) - math.pi / 2, z)                 # stands on the floor, its back (+Y) toward the wall

    # ---- the oven: a white foot, a beehive of bricks, an iron door
    oc = pol(1.27, math.pi / 2 - 0.75)
    om = H.floor(oc.x, oc.y, deg(-33))
    zt, spring, a, b = 0.80, 0.985, 0.235, 0.235                                                             # hearth, height where the arch of the mouth starts, half its width, its rise
    front = -0.70
    with k.at(M=om):
        k.lathe("plaster", [(0.645, 0.0), (0.625, 0.10), (0.610, 0.75)], 16, a0=deg(-90 + 38), a1=deg(270 - 38), edge=[0.3, 0.0])
        arch_wall(k, "plaster", 0.42, 0.75, 0.235, 0.20, 0.22, -0.755, -0.32, dark="wood_dark")
        for s in (-1, 1):
            q = [(s * 0.42, -0.755, 0), (s * 0.42, -0.40, 0), (s * 0.42, -0.40, 0.75), (s * 0.42, -0.755, 0.75)]
            k.poly("plaster", q if s > 0 else q[::-1], [(0, 1, 2, 3)], Y)
        P = lambda u, v, d: Vector(((0.235 + v) * math.cos(math.pi * (1 - u)), -0.755 - d, 0.20 + (0.22 + v) * math.sin(math.pi * u)))
        for i in range(9):
            raised(k, "clay", P, i / 9 + 0.004, (i + 1) / 9 - 0.004, 0.0, 0.095, 0.012, 0.009)
        J = lambda u, v, d: Vector((u, -0.755 - d, v))
        for s in (-1, 1):
            for z in (0.0, 0.10):
                raised(k, "clay", J, min(s * 0.235, s * 0.33), max(s * 0.235, s * 0.33), z + 0.004, z + 0.098, 0.012, 0.009)
        R0 = lambda u, v, d: pol(lerp(0.625, 0.610, v / 0.75) + 0.003 + d, u, v)
        for ang, z in ((-20, 0.13), (-1, 0.13), (-30, 0.23), (-11, 0.23), (8, 0.23), (-20, 0.33), (205, 0.42), (224, 0.42), (214, 0.52)):                    # where the plaster has come off
            raised(k, "clay", R0, deg(ang - 9), deg(ang + 9), z, z + 0.095, 0.007, 0.012)
        small_logs(k, 4, 3, 0.056, 0.36, (0, -0.53, 0.0))
        out = [(-0.46, -0.83), (0.46, -0.83), (0.46, -0.49)] + [tuple(pol(0.672, deg(t)).xy) for t in range(-30, 211, 24)] + [(-0.46, -0.49)]                 # the hearth
        n = len(out)
        vs = [Vector((x, y, z)) for q, z in ((1.0, 0.745), (1.0, zt - 0.012), (0.982, zt)) for x, y in ((x * q, y * q) for x, y in out)]
        k.poly("clay", vs, [tuple(range(n))[::-1]] + [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(2) for i in range(n)] + [tuple(range(2 * n, 3 * n))], X, edge=[0.0] + [0.1] * n + [0.9] * n + [0.0])
        # the dome
        prof = [(0.590, zt), (0.608, 0.92), (0.598, 1.05), (0.556, 1.19), (0.480, 1.32), (0.372, 1.43), (0.245, 1.51), (0.130, 1.555)]
        low = [(q - 0.006, z) for q, z in prof if z < 1.2]
        k.lathe("plaster", low, 15, a0=deg(-90 + 30), a1=deg(270 - 30), rnd=0.35)
        k.lathe("plaster", low[-1:] + [(q - 0.006, z) for q, z in prof if z > 1.2], 18, rnd=0.35)
        S = [0.0]
        for p, q in zip(prof, prof[1:]):
            S.append(S[-1] + math.hypot(q[0] - p[0], q[1] - p[1]))

        def dome(u, v, d):
            f = lambda t: (float(np.interp(t, S, [p[0] for p in prof])), float(np.interp(t, S, [p[1] for p in prof])))
            (r0, z0), (r1, z1), (q, z) = f(max(v - 0.03, 0)), f(min(v + 0.03, S[-1])), f(v)
            t = Vector((r1 - r0, z1 - z0)).normalized()
            return pol(q + d * t.y, u, z - d * t.x)
        rows = 9
        for j in range(rows):
            v0, v1 = S[-1] * j / rows, S[-1] * (j + 1) / rows
            q = float(np.interp((v0 + v1) / 2, S, [p[0] for p in prof]))
            m = max(6, round(TAU * q / 0.205))
            for i in range(m):
                u = TAU * (i + 0.5 * (j % 2) + rr(-0.05, 0.05)) / m
                x, y, z = q * math.cos(u), q * math.sin(u), float(np.interp((v0 + v1) / 2, S, [p[1] for p in prof]))
                if y > (0.70 if x > 0 else 0.55) * q or (y < 0 and (abs(x) < 0.33 if z < spring else (x / 0.34) ** 2 + ((z - spring) / 0.345) ** 2 < 1)):
                    continue
                h = TAU / m / 2 - 0.006 / q
                raised(k, "clay", dome, u - h, u + h, v0 + 0.005, v1 - 0.005, rr(0.012, 0.020), 0.011)
        # the mouth: two bricks on each side and an arch of nine
        T = lambda t, v, y: Vector(((a + v) * math.cos(t), y, spring + (b + v) * math.sin(t)))
        for i in range(9):
            t0, t1 = math.pi * (1 - i / 9), math.pi * (1 - (i + 1) / 9)
            yy = front + rr(-0.006, 0.006)
            k.hexa("clay", [T(t, v, y) for v in (0.0, 0.112) for y in (yy, -0.355) for t in (t0, t1)], 0.010, ("+y",), X)
        for s in (-1, 1):
            for j in range(2):
                z0, z1 = zt + (spring - zt) * j / 2, zt + (spring - zt) * (j + 1) / 2
                x0, x1 = sorted((s * a, s * (a + 0.112)))
                k.hexa("clay", [(x, y, z) for z in (z0, z1) for y in (front, -0.355) for x in (x0, x1)], 0.010, ("+y",), X)
        k.lathe("clay", [(0.0, 1.290), (0.22, 1.245), (0.385, 1.08), (0.445, zt)], 13, a0=deg(-90 + 31), a1=deg(270 - 31), rnd=0.2)                               # the chamber, seen through the mouth
        state = random.getstate()                                                                            # what is built after it must not move
        # from the arch back to the edge of the chamber: who looked in from the side saw the wall of the room through the gap
        arch = [(-a, zt), (-a, (zt + spring) / 2), (-a, spring)] + [(a * math.cos(math.pi * (1 - i / 10)), spring + b * math.sin(math.pi * i / 10)) for i in range(1, 10)] + [(a, spring), (a, (zt + spring) / 2), (a, zt)]
        edge_ = [(0.445, zt), (0.423, 0.90), (0.401, 1.0), (0.385, 1.08), (0.33, 1.135), (0.22, 1.245), (0.11, 1.268), (0.0, 1.290)]
        side = lambda s, q: Vector((s * q[0] * math.sin(deg(31)), -q[0] * math.cos(deg(31)), q[1]))
        far = [side(-1, q) for q in edge_] + [side(1, q) for q in edge_[-2::-1]]
        near = [Vector((x * 1.012, -0.362, spring + (z - spring) * 1.012 if z > spring else z)) for x, z in arch]
        assert len(far) == len(near), (len(far), len(near))
        collar, inside = [], Vector((0.0, -0.25, 0.97))
        for i in range(len(near) - 1):
            q = (i, i + 1, len(near) + i + 1, len(near) + i)
            c = [(near + far)[j] for j in q]
            turn = (c[1] - c[0]).cross(c[2] - c[0]).dot(inside - sum(c, Vector()) / 4)
            collar.append(q if turn > 0 else q[::-1])
        k.poly("clay", near + far, collar, X, 0.2)
        random.setstate(state)
        k.lathe("lamp_glow", [(0.20, zt), (0.165, zt + 0.050), (0.07, zt + 0.085), (0.0, zt + 0.080)], 9, (0.01, 0.24, 0), wob=0.5)
        for x, y, t in ((-0.13, 0.20, 0.5), (0.12, 0.19, -0.45), (0.0, 0.27, 1.5)):
            d = Vector((math.cos(t), math.sin(t), 0.12)) * 0.13
            c = Vector((x, y, zt + 0.075))
            k.tube("wood_dark", [c - d, c + d], 0.028, 6)
        # the pipe, crooked inside as well as outside
        k.lathe("metal_iron", [(0.165, 1.535), (0.160, 1.575), (0.105, 1.60)], 10, edge=[0.4, 0.9])
        k.tube("metal_iron", [(0, 0, 1.56), (-0.01, 0.0, 1.98), (0.045, 0.04, 2.22), (0.013, 0.074, 2.75)], [0.098, 0.098, 0.096, 0.092], 9, caps=False)
        for c, q in (((-0.008, 0.0, 1.95), 0.108), ((0.040, 0.038, 2.24), 0.106)):
            k.ring("metal_iron", q - 0.004, 0.015, c, n=9, sides=3)
        # three loaves, and at the front right room for one more: the loaf the player makes
        for i, (x, y, t) in enumerate(((-0.122, -0.215, 0.3), (0.108, -0.215, -0.35), (-0.122, -0.480, 0.5))):
            at = om @ Vector((x, y, zt + 0.001))
            part = H.part(f"loaf_{i + 1}", at)
            with part.at(M=om @ Matrix.Translation((x, y, zt + 0.001))):
                loaf(part, i, turn=t)
        # the door
        hinge = Vector((-0.262, front - 0.016, spring))
        door = H.part("oven_door", om @ hinge)
        w, low, up_ = 0.252, zt + 0.006, 0.024
        rim = [(-w, low), (-0.09, low), (0.09, low), (w, low), (w, spring)] + [(w * math.cos(math.pi * i / 8), spring + (b + up_) * math.sin(math.pi * i / 8)) for i in range(1, 8)] + [(-w, spring)]
        n, hole = len(rim), Vector((0.0, spring + 0.045))
        eye = [hole + (Vector(p) - hole).normalized() * 0.052 for p in rim]
        inset = [hole + (Vector(p) - hole) * 0.965 for p in rim]
        with door.at(M=om @ Matrix.Translation((0, front - 0.004, 0))):
            ring = lambda pts, y: [Vector((p[0], y, p[1])) for p in pts]
            vs = ring(rim, 0.0) + ring(rim, -0.018) + ring(inset, -0.025) + ring(eye, -0.025) + ring(eye, 0.0)
            strip = lambda p, q: [(p * n + i, p * n + (i + 1) % n, q * n + (i + 1) % n, q * n + i) for i in range(n)]
            with own_dice(9, 12):                                                                        # the side one sees when it stands open: a lining of fire clay, black with soot, held by four bolts
                lining = [(-0.215, zt + 0.022), (-0.08, zt + 0.022), (0.08, zt + 0.022), (0.215, zt + 0.022), (0.215, spring)] + [(0.215 * math.cos(math.pi * i / 8), spring + 0.212 * math.sin(math.pi * i / 8)) for i in range(1, 8)] + [(-0.215, spring)]
                shrunk = lambda f: [hole + (Vector(p) - hole) * f for p in lining]
                tile = ring(lining, 0.0) + ring(lining, 0.017) + ring(shrunk(0.93), 0.026) + ring(shrunk(0.60), 0.026) + ring([hole + (Vector(p) - hole).normalized() * 0.060 for p in lining], 0.026) + ring([hole + (Vector(p) - hole).normalized() * 0.054 for p in lining], 0.0)
                black = [0.5] * n + [0.30] * n + [0.10 + 0.35 * max(0.0, (p[1] - spring) / 0.21) for p in lining] + [0.30 + 0.35 * max(0.0, (p[1] - spring) / 0.21) for p in lining] + [0.80] * n + [0.95] * n
                door.poly("plaster", tile, [f[::-1] for q in range(5) for f in strip(q, q + 1)], X, 0.35, edge=[0.0] * n + [0.8] * n + [0.0] * 3 * n, dusk=black)
                for x, z in ((-0.165, zt + 0.065), (0.165, zt + 0.065), (-0.135, spring + 0.105), (0.135, spring + 0.105)):
                    door.lathe("metal_iron", [(0.017, 0.0), (0.014, 0.007), (0.0, 0.010)], 6, (x, 0.0255, z), (-math.pi / 2, 0, 0), edge=0.8)
            door.poly("metal_iron", vs, strip(0, 1) + strip(1, 2) + strip(2, 3) + strip(3, 4) + strip(4, 0), X, edge=[0.2] * n + [0.9] * n + [0.0] * n + [0.8] * n + [0.0] * n)
            for x in (-0.017, 0.017):
                door.box("metal_iron", (0.007, 0.007, 0.104), (x, -0.012, hole.y), bev=0.0, skip=("-z", "+z"))
            door.ring("metal_iron", 0.060, 0.010, (0, -0.026, hole.y), (math.pi / 2, 0, 0), 10, 3)
            for z in (low + 0.055, spring + 0.10):
                door.box("metal_iron", (0.27, 0.010, 0.034), (-w + 0.120, -0.029, z), bev=0.004, skip=("+y",), grain=X)
                door.tube("metal_iron", [(-0.262, -0.012, z - 0.030), (-0.262, -0.012, z + 0.030)], 0.013, 6)
                for x in (-0.20, -0.06):
                    door.lathe("metal_iron", [(0.010, 0.0), (0.0, 0.008)], 5, (x, -0.034, z), (math.pi / 2, 0, 0), edge=0.8)
            for z in (0.90, 1.02):
                door.bar("metal_iron", [(0.185, -0.022, z), (0.185, -0.062, z)], 0.012)
            door.tube("wood", [(0.185, -0.062, 0.875), (0.185, -0.064, 0.96), (0.185, -0.062, 1.045)], [0.013, 0.018, 0.013], 6)
        for z in (low + 0.055, spring + 0.10):
            k.box("metal_iron", (0.075, 0.012, 0.050), (-0.300, front - 0.005, z), bev=0.004, skip=("+y",))
        # bricks in the floor where the embers fall
        G = lambda u, v, d: Vector((u, v, 0.001 + d))
        for j, y in enumerate((-1.18, -1.04, -0.90)):
            for i in range(4 + j % 2):
                x = (i - (3 + j % 2) / 2) * 0.24
                raised(k, "clay", G, max(x - 0.117, -0.50), min(x + 0.117, 0.50), y + 0.003, y + 0.137, 0.006, 0.010)
    mouth = om.to_3x3() @ Vector((0, -1, 0))
    H.spot("oven", om @ Vector((0, 0.02, zt + 0.16)), facing=mouth)
    H.spot("loaf_own", om @ Vector((0.118, -0.465, zt + 0.001)), facing=mouth)
    H.glows.append((om @ Vector((0, 0.02, zt + 0.22)), (1.0, 0.50, 0.18), 9))
    for turn in (0, math.pi / 4, -math.pi / 4):
        H.solid((1.28, 0.53, 1.70), (0, 0, 0), turn, M=om)
    H.solid((0.86, 1.42, 1.70), (0, -0.12, 0), M=om)
    k.tally("oven")

    # ---- the table under the loft
    tm = place(157, 1.56)
    th = 0.74
    with k.at(M=tm):
        table(k, 1.10, 0.58, th, "wood", thick=0.070, boards=3, leg=0.046)
        spill(k, "flour", patch_of(0.315, 0.200, 20, 3), th + 0.0025, (0.010, -0.060, 0))
        hand(k, "wood", (-0.165, -0.115, th + 0.0042), (0, 0, 0.30), 1.12)
        with k.at((0.330, -0.070, th + 0.030), (0, 0, 1.25)):                                              # rolling pin
            k.lathe("wood_dark", [(0.0, -0.115), (0.027, -0.115), (0.030, -0.105), (0.030, 0.105), (0.027, 0.115), (0.0, 0.115)], 9, rot=(0, math.pi / 2, 0), edge=[0, 0.8, 0, 0.8, 0], grain=Z)
            for s in (-1, 1):
                k.tube("wood_dark", [(s * 0.112, 0, 0), (s * 0.140, 0, 0), (s * 0.182, 0, 0)], [0.009, 0.013, 0.010], 6)
        with k.at((-0.395, 0.055, th), (0, 0, 0.10)):                                                    # biscuits for the children: one has been tested
            k.box("metal_iron", (0.235, 0.330, 0.010), (0, 0, 0.007), bev=0.0, skip=("-z",))
            for s in (-1, 1):
                k.box("metal_iron", (0.007, 0.330, 0.018), (s * 0.115, 0, 0.012), bev=0.0, skip=("-z",))
                k.box("metal_iron", (0.235, 0.007, 0.018), (0, s * 0.162, 0.012), bev=0.0, skip=("-z",))
            for i in range(6):
                biscuit(k, ((i % 2 - 0.5) * 0.105, (i // 2 - 1) * 0.098, 0.012), 0.25 * math.sin(i * 2.3) + (math.pi if i % 2 else 0), bitten=i == 1, s=1.08)
        jug(k, "clay", 0.95, (0.445, 0.200, th), 0.6)
        flame = candle(k, (0.215, 0.215, th), "metal_iron", "cloth_cream", h=0.085)
    H.lamp(flame, 7)
    at = tm @ Vector((0.085, -0.045, th + 0.001))
    dough = H.part("dough", at)
    with dough.at(M=tm @ Matrix.Translation((0.085, -0.045, th + 0.001))):
        def sag(p):                                                                                       # rests heavily and spreads at the foot
            z = max(p.z, -0.040)
            q = 1 + 0.12 * smooth(0.045, -0.040, p.z)
            return p.x * q, p.y * q, z - (0.35 * p.x * max(z, 0) if z > 0 else 0)

        def fold(p):                                                                                      # the flap that was folded over lies on it and hangs down at its edges
            return p.x, p.y, p.z - 2.1 * (p.x + 0.035) ** 2 - 2.6 * p.y ** 2 + 0.10 * p.x
        soft(dough, "dough", (0.325, 0.285, 0.190), (0, 0, 0.040), cells=(5, 4, 2), e=2.15, wob=0.08, seed=9, shape=sag)
        soft(dough, "dough", (0.250, 0.200, 0.070), (0.034, 0.022, 0.128), (0, 0, 0.50), cells=(5, 3, 2), e=2.6, wob=0.10, seed=4, shape=fold)
    H.spot("dough", at, facing=tm.to_3x3() @ Vector((0, -1, 0)))
    H.solid((1.12, 0.60, th), (0, 0, 0), M=tm)
    k.tally("table")

    # ---- the stool at its end
    sx, sy = -1.42, -0.37
    with k.at(M=H.floor(sx, sy, 0.3)):
        stool(k, 0.42, 0.205, "wood", "cloth_mustard", legs=4)
    H.spot("rest", (sx, sy, F + 0.47), facing=(0.95, 0.31))
    H.solid((0.36, 0.36, 0.46), (sx, sy, 0))

    # ---- shelves that follow the wall
    def curved(a0, a1, z, d=0.23):
        n = max(3, round(abs(a0 - a1) / 9))
        pts = [pol(r - d / 2 - 0.002, deg(lerp(a0, a1, i / n)), F + z - 0.017) for i in range(n + 1)]
        k.sweep("wood", pts, [(-d / 2, -0.017), (d / 2 - 0.010, -0.017), (d / 2, -0.008), (d / 2, 0.008), (d / 2 - 0.010, 0.017), (-d / 2, 0.017)], Z, open_back=True)
        for i in range(max(2, n // 2)):
            with k.at(M=H.wall(a=deg(lerp(a0, a1, (i + 0.5) / max(2, n // 2))), z=z)):
                k.bar("wood_dark", [(0, -0.008, -0.17), (0, -d * 0.50, -0.085), (0, -d * 0.88, -0.032)], 0.026, 0.028, up=X, caps=False)
                k.bar("wood_dark", [(0, -0.010, -0.20), (0, -0.010, -0.034)], 0.028, 0.022, up=X)

    def jar(z, ang, h, q, mat="clay", lid="wood", cap=None, y=-0.12):
        with k.at(M=H.wall(a=deg(ang), z=z)):
            k.lathe(mat, [(q * 0.80, 0.0), (q, h * 0.16), (q * 1.02, h * 0.62), (q * 0.74, h * 0.86), (q * 0.78, h)], 8, (0, y, 0), edge=[0.2, 0.0, 0.0, 0.5])
            if cap:                                                                                      # cloth tied over it
                k.lathe(cap, [(q * 1.02, h * 0.86), (q * 0.86, h * 0.95), (q * 0.80, h * 1.05), (0.0, h * 1.07)], 8, (0, y, 0), wob=0.2, edge=[0.8, 0, 0])
            else:
                k.lathe(lid, [(q * 0.86, h - 0.002), (q * 0.86, h + 0.014), (0.0, h + 0.018)], 8, (0, y, 0), edge=[0.8, 0])
                k.ball(lid, 0.012, (0, y, h + 0.024), sides=5, rings=3)
    z1, z2 = 1.17, 1.56
    curved(187, 129, z1)
    curved(184, 131, z2)
    jar(z1, 183.5, 0.20, 0.066, cap="cloth_mustard")
    jar(z1, 177.5, 0.155, 0.060)
    with k.at(M=H.wall(a=deg(169.5), z=z1)):
        loaf(k, 1, (0, -0.12, 0), 0.4, 0.95, (4, 3, 2))
    with k.at(M=H.wall(a=deg(161.5), z=z1)):
        loaf(k, 0, (0, -0.115, 0), 0.9, 0.95, (4, 4, 2))
    with k.at(M=H.wall(a=deg(152.5), z=z1)):                                                             # bowls
        for i in range(3):
            q = 0.088 - 0.007 * i
            k.lathe("clay" if i % 2 else "wood", [(q * 0.5, 0.0), (q * 0.92, 0.036), (q, 0.066), (q * 0.93, 0.064), (q * 0.55, 0.020), (0.0, 0.016)][:6 if i == 2 else 3], 9, (0, -0.12, i * 0.030), edge=[0, 0.4, 0.9, 0, 0][:5 if i == 2 else 2])
    jar(z1, 136.0, 0.215, 0.070)
    for ang, h, q, cap in ((180, 0.15, 0.056, None), (174.5, 0.18, 0.060, "cloth_cream"), (169, 0.13, 0.052, None)):
        jar(z2, ang, h, q, cap=cap)
    with k.at(M=H.wall(a=deg(158.5), z=z2)):                                                             # the mill, whittled for Pip
        k.lathe("plaster", [(0.062, 0.0), (0.044, 0.150), (0.046, 0.152)], 8, (0, -0.12, 0), edge=0.0)
        k.lathe("wood_dark", [(0.056, 0.148), (0.050, 0.156), (0.0, 0.215)], 8, (0, -0.12, 0), edge=[0.6, 0.3])
        k.poly("wood_dark", [(-0.014, -0.181, 0.0), (0.014, -0.181, 0.0), (0.013, -0.176, 0.050), (0, -0.175, 0.060), (-0.013, -0.176, 0.050)], [(0, 1, 2, 3, 4)], Z)
        with k.at((0, -0.185, 0.150), (-0.10, 0.45, 0)):
            k.tube("wood_dark", [(0, 0.03, 0), (0, -0.012, 0)], 0.009, 5)
            for i in range(4):
                with k.at(rot=(0, math.pi / 2 * i, 0)):
                    k.bar("wood", [(0, -0.004, 0.0), (0, -0.004, 0.125)], 0.007)
                    k.poly("cloth_cream", [(0.003, -0.006, 0.030), (0.036, -0.002, 0.030), (0.036, -0.002, 0.120), (0.003, -0.006, 0.120)], [(0, 1, 2, 3)], Z)
    with k.at(M=H.wall(a=deg(147.5), z=z2)):
        for i, x in enumerate((-0.085, 0.085)):
            k.lathe(("cloth_cream", "cloth_mustard")[i], [(0.062, 0.0), (0.082, 0.045), (0.070, 0.115), (0.022, 0.160), (0.044, 0.205), (0.0, 0.190)], 8, (x, -0.12, 0), wob=0.35, edge=[0, 0, 0, 0.2, 0.8])
    jar(z2, 135.0, 0.17, 0.062, cap="cloth_mustard")
    k.tally("shelves")

    # ---- the bed under the thatch, where the warm air gathers
    d0, zl = 1.10, 2.045
    lm = Matrix.Translation((0, 0, F)) @ Matrix.Rotation(deg(174) - math.pi / 2, 4, "Z")                 # x along the edge toward the oven, y outward to the wall
    half = math.sqrt(r * r - d0 * d0)
    end = lambda x: math.sqrt(max((r + 0.03) ** 2 - x * x, d0 * d0))
    with k.at(M=lm):
        m = 8
        for i in range(m):
            x0, x1 = lerp(-half, half, i / m) + 0.003, lerp(-half, half, (i + 1) / m) - 0.003
            k.poly("plank", [(x0, d0 - 0.02, zl - 0.03), (x0, end(x0), zl - 0.03), (x1, end(x1), zl - 0.03), (x1, d0 - 0.02, zl - 0.03)], [(0, 1, 2, 3)], Y)
            k.poly("plank", [(x0, d0 - 0.02, zl), (x1, d0 - 0.02, zl), (x1, end(x1), zl), (x0, end(x0), zl)], [(0, 1, 2, 3)], Y)
        k.beam("wood_dark", (-half - 0.10, d0 - 0.01, zl - 0.055), (half + 0.10, d0 - 0.01, zl - 0.055), 0.115, 0.125, n=4, bow=0.012, wob=0.006, caps=False)
        for x in (-0.62, 0.62):
            k.beam("wood_dark", (x, d0, zl - 0.075), (x, end(x), zl - 0.075), 0.085, 0.085, caps=False)
        # mattress that follows the wall, a blanket that slipped, a pillow that saw many a morning
        soft(k, "cloth_cream", (1.70, 0.62, 0.15), (0, d0 + 0.37, zl), cells=(6, 2, 1), e=8, base=True, wob=0.02,
             shape=lambda p: (p.x, lerp(d0 + 0.05, math.sqrt(1.82 ** 2 - p.x ** 2), p.y / 0.62 + 0.5) - d0 - 0.37, p.z))
        pillow(k, "cloth_mustard", (0.36, 0.44, 0.15), (0.62, d0 + 0.31, zl + 0.205), (0, 0.10, 0.10), dent=0.025)
        way = [(d0 + 0.60, 0.155), (d0 + 0.40, 0.180), (d0 + 0.18, 0.185), (d0 - 0.01, 0.150), (d0 - 0.085, 0.070), (d0 - 0.092, -0.09), (d0 - 0.088, -0.25)]

        def slipped(u, v):
            t = v * (len(way) - 1)
            i = min(int(t), len(way) - 2)
            y, z = lerp(way[i][0], way[i + 1][0], t - i), lerp(way[i][1], way[i + 1][1], t - i)
            fall = smooth(0.55, 1.0, v)
            x = lerp(-0.72, 0.30, u) + 0.10 * fall * (u - 0.3)
            return x, y - 0.026 * fall * math.sin(u * 17), zl + z + 0.014 * math.sin(u * 9 + v * 5) * (1 - fall) + fall * 0.06 * math.sin(u * 3.1 + 0.4)
        k.grid("cloth_mustard", lambda u, v: slipped(u, 1 - v), 9, 7, X, sway=lambda u, v: 0.14 * max(0.0, 1 - v * 3.2))
        # the ladder
        x0, foot, top = -0.86, d0 - 0.44, zl + 0.16
        rail = lambda s, t: Vector((x0 + s * lerp(0.19, 0.165, t), lerp(foot, d0 - 0.075, t), lerp(0.0, top, t)))
        for s in (-1, 1):
            k.beam("wood", rail(s, 0), rail(s, 1), 0.040, 0.055, c=0.009, n=2, bow=0.008 * s, taper=0.92, ends=0.008)
        for i in range(6):
            t = (i + 0.75) / 7.1
            k.tube("wood", [rail(-1, t) - X * 0.02, rail(1, t) + X * 0.02], 0.015, 6)
    H.solid((2 * half, 0.80, 0.24), (0, d0 + 0.36, zl - 0.13), M=lm)
    H.solid((0.44, 0.10, 2.10), (-0.86, d0 - 0.24, 0), M=lm, tilt=(-0.18, 0))
    H.solid((0.40, 0.55, 1.90), (-0.87, 1.24, 0), M=lm)                                                   # nobody squeezes in between ladder and wall
    k.tally("loft")

    # ---- five ladles, from the soup for the village to the honey for the tea
    with k.at(M=H.wall(a=deg(13.5), z=1.60)):
        rail = -0.127
        k.tube("metal_iron", [(-0.38, rail, 0), (0.38, rail, 0)], 0.010, 6)
        for x in (-0.345, 0.345):
            k.bar("metal_iron", [(x, 0.03, 0.045), (x, rail, 0.030), (x, rail - 0.005, -0.006)], 0.018, 0.014, up=X)
            k.ball("metal_iron", 0.019, (x * 1.12, rail, 0), sides=4, rings=2)
        H.spot("ladles", k.M @ Vector((0, rail, 0)), facing=-pol(1, deg(13.5)))
        for i, (L, q) in enumerate(((0.52, 0.064), (0.44, 0.057), (0.365, 0.051), (0.30, 0.045), (0.24, 0.040))):
            hook = Vector(((i - 2) * 0.140, rail, 0))
            part, mat = H.part(f"ladle_{i + 1}", k.M @ hook), ("metal_iron", "wood")[i % 2]
            with part.at(M=k.M @ Matrix.Translation(hook)):
                part.ring("metal_iron", 0.015, 0.0035, (0, 0, -0.004), (0, math.pi / 2, 0), 5, 3)
                part.tube(mat, [(0, 0, -0.018), (0, -0.003, -L * 0.5), (0, 0.004, -L + q * 0.10)], [0.007, 0.0075, 0.010], 5)
                with part.at((0, -q * 0.90, -L), (0.24, 0, 0)):
                    part.lathe(mat, [(0.0, -q * 0.80), (q * 0.66, -q * 0.60), (q, 0.0), (q * 0.90, 0.0), (q * 0.56, -q * 0.46), (0.0, -q * 0.60)], 8, edge=[0, 0, 0.9, 0, 0])
    k.tally("ladles")

    # ---- flour: sacks under the window, one open
    for ang, q, s, mat, t in ((94, 1.68, 0.92, "cloth_cream", 0.3), (108, 1.66, 1.02, "cloth_cream", 1.9), (123, 1.68, 0.90, "cloth_mustard", 0.8)):
        with k.at(M=place(ang, q)):
            sack(k, (0, 0, 0), s, mat, t, rr(-0.06, 0.02), tie=False)
            k.ring("straw", 0.066 * s, 0.018, (0, 0, 0.485 * s), n=7, sides=3)
    fs = pol(1.27, deg(117), F)
    fl = H.part("flour_sack", fs)
    with fl.at(fs, (0, 0, 0.4)):
        fl.lathe("cloth_cream", [(0.0, 0.0), (0.175, 0.0), (0.225, 0.08), (0.228, 0.22), (0.200, 0.36), (0.216, 0.405), (0.222, 0.435), (0.196, 0.452), (0.182, 0.425)], 12, wob=0.20, edge=[0, 0.3, 0, 0, 0, 0.4, 0.9, 0.4])
        fl.lathe("flour", [(0.196, 0.405), (0.150, 0.440), (0.080, 0.492), (0.0, 0.512)], 12, wob=0.20)
        with fl.at((0.055, -0.045, 0.485), (0.55, -0.35, 0.4)):                                           # its scoop
            fl.tube("wood", [(0, 0, 0.05), (0, 0, 0.165)], [0.012, 0.015], 6)
            fl.lathe("wood", [(0.040, -0.05), (0.044, 0.03), (0.020, 0.055), (0.0, 0.058)], 8, edge=[0, 0.6, 0])
    for size, x, y, t, seed in ((0.17, -0.38, 0.92, 0.3, 8), (0.30, -0.60, 1.10, 1.0, 7), (0.10, -0.80, 0.62, 0.0, 9), (0.07, -0.63, 0.33, 0.0, 11)):
        spill(k, "flour", patch_of(size, size * 0.72, 18 if size > 0.1 else 10, seed, 0.24), F + 0.003, (x, y, 0), t)
    for i, (x, y) in enumerate(((-0.44, 0.66), (-0.36, 0.36), (-0.50, 0.08), (-0.39, -0.24), (-0.49, -0.55), (-0.31, -0.84), (-0.33, -1.16), (-0.13, -1.42))):
        sole_print(k, "flour", x, y, 0.10 * math.sin(i * 1.7) + 0.12, i % 2 == 0, F + 0.0035 , 1.0 - 0.02 * i)
    H.solid((1.15, 0.42, 0.60), (0, 0, 0), M=place(108, 1.70))
    H.solid((0.40, 0.40, 0.48), (fs.x, fs.y, 0), 0.4)
    H.solid((0.38, 0.36, 0.60), (-0.03, 1.23, 0), 0.2)                                                    # nor between the sacks and the oven
    k.tally("flour")

    # ---- the peel beside the oven
    with k.at(M=H.wall(a=deg(83.5))):
        a_, b_ = Vector((0.03, -0.30, 0.0)), Vector((-0.05, -0.075, 1.86))
        d = (b_ - a_).normalized()
        k.tube("wood", [a_, a_.lerp(b_, 0.4), a_.lerp(b_, 0.80)], [0.016, 0.017, 0.015], 6)
        x = X - d * X.dot(d)
        x.normalize()
        M = Matrix((x, d.cross(x), d)).transposed().to_4x4()                                              # z along the handle, -y into the room
        M.translation = a_.lerp(b_, 0.76)
        with k.at(M=M):
            slab(k, "wood", [(-0.03, 0.0), (0.03, 0.0), (0.13, 0.09), (0.135, 0.34), (0.11, 0.39), (-0.11, 0.39), (-0.135, 0.34), (-0.13, 0.09)], 0.016, rot=(math.pi / 2, 0, 0), grain=Y)
    H.solid((0.30, 0.34, 1.70), (0, -0.17, 0), M=H.wall(a=deg(84)))

    # ---- the bin under the right window
    with k.at(M=H.wall(a=deg(-35))):                                                                      # a little toward the door: the way to the ladles stays open
        w, y0, y1, h0, h1 = 0.34, -0.49, -0.07, 0.42, 0.53
        k.hexa("wood", [(x, y, z) for z, zz in ((0.05, 0), (0, 1)) for y in (y0, y1) for x in (-w, w) for z in ((0.05,) if zz == 0 else ((h0 if y == y0 else h1),))], 0.012, ("-z", "+y"), X)
        for s in (-1, 1):
            for y in (y0 + 0.05, y1 - 0.05):
                k.box("wood_dark", (0.07, 0.07, 0.055), (s * (w - 0.05), y, 0.0275), bev=0.0, skip=("-z", "+z"))
            k.poly("metal_iron", [(s * 0.24 - 0.022, y0 - 0.003, 0.06), (s * 0.24 + 0.022, y0 - 0.003, 0.06), (s * 0.24 + 0.022, y0 - 0.003, h0), (s * 0.24 - 0.022, y0 - 0.003, h0)], [(0, 1, 2, 3)], Z, edge=0.2)
        k.poly("wood_dark", [(-w + 0.02, y0 - 0.002, 0.233), (w - 0.02, y0 - 0.002, 0.231), (w - 0.02, y0 - 0.002, 0.240), (-w + 0.02, y0 - 0.002, 0.241)], [(0, 1, 2, 3)], X, edge=0.0)
        tilt = math.atan2(h1 - h0, y1 - y0)
        with k.at((0, y0 - 0.025, h0 + 0.002), (tilt, 0, 0)):
            k.box("wood", (2 * w + 0.05, y1 - y0 + 0.045, 0.034), (0, (y1 - y0 + 0.045) / 2, 0.017), bev=0.011, skip=("-z",), jit=0.003, grain=X)
            for s in (-1, 1):
                k.box("metal_iron", (0.044, y1 - y0 + 0.050, 0.008), (s * 0.24, (y1 - y0 + 0.04) / 2, 0.035), bev=0.0, skip=("-z",))
            spill(k, "flour", patch_of(0.13, 0.08, 10, 21), 0.0352, (0.05, 0.16, 0))
            with k.at((-0.02, 0.17, 0.037), (0, 0, 0.5)):                                                # a sieve
                k.lathe("wood", [(0.125, 0.0), (0.128, 0.075), (0.121, 0.075), (0.118, 0.012)], 13, edge=[0, 0.9, 0])
                k.lathe("cloth_cream", [(0.119, 0.020), (0.0, 0.015)], 13)
    H.solid((0.74, 0.44, 0.58), (0, -0.28, 0), M=H.wall(a=deg(-35)))
    k.tally("bin")

    # ---- apron, cap and boots beside the door
    with k.at(M=H.wall(a=0.56 - math.pi / 2, z=1.62, d=0.075)):
        k.tube("wood", [(0, 0.02, 0.0), (0, -0.075, 0.018)], [0.011, 0.014], 6)
        def apron(u, v):
            g = smooth(0.0, 0.5, v)
            w = lerp(0.035, 0.21, g)
            x = lerp(-w, w, u)
            return Vector((x, -0.040 - 0.030 * math.cos((u - 0.5) * math.pi) * (1 - 0.4 * v) - 0.020 * math.sin(u * 15.7) * (0.25 + 0.75 * v), 0.010 - 0.84 * v - 0.03 * abs(u - 0.5) * (1 - g)))
        k.grid("cloth_mustard", lambda u, v: apron(u, 1 - v), 8, 6, Z, sway=lambda u, v: 0.16 * (1 - v) ** 1.4)
        p = apron(0.5, 0.60)
        hand(k, "flour", (p.x + 0.03, p.y - 0.022, p.z), (math.pi / 2, 0.25, 0), 0.95)
    boots(k, tuple(pol(1.66, 0.56 - math.pi / 2, F)), 0.56 - math.pi + 0.10, 0.98, "wood_dark", sole="metal_iron", cuff="cloth_mustard")
    k.tally("clothes")

    # ---- small things: a mouse lives here too, wheat dries, socks as well
    with k.at(M=H.wall(a=deg(3))):
        door_ = [(-0.045, 0.0), (0.045, 0.0), (0.045, 0.075), (0.030, 0.108), (0.0, 0.122), (-0.030, 0.108), (-0.045, 0.075)]
        k.poly("wood", [(x, -0.056, z) for x, z in door_], [tuple(range(7))], Z)
        k.sweep("wood_dark", [Vector((x * 1.15, -0.040, z * 1.06)) for x, z in (door_[1:] + door_[:1])], [(0.010, 0.0), (0.010, 0.030), (-0.010, 0.030), (-0.010, 0.0)], FRONT, open_back=True, chamfers=False)
        k.ball("metal_iron", 0.007, (0.028, -0.060, 0.055), sides=5, rings=3)
        k.poly("cloth_mustard", [(-0.055, -0.145, 0.004), (0.055, -0.150, 0.004), (0.052, -0.080, 0.004), (-0.050, -0.078, 0.004)], [(0, 1, 2, 3)], X)
        for i in range(9):                                                                                # it has been to the flour, of course
            y, x = -0.19 - 0.052 * i, 0.05 * math.sin(i * 0.55) + (0.012 if i % 2 else -0.012)
            k.poly("flour", [(x - 0.007, y, 0.003), (x, y - 0.012, 0.003), (x + 0.007, y, 0.003), (x, y + 0.010, 0.003)], [(0, 1, 2, 3)], X)
    for ang in (30, -3, 89):
        sheaf(k, pol(1.80, deg(ang), F + 2.09), 0.88)
    p, q = pol(1.60, deg(112.5), F + 2.27), om @ Vector((0.02, 0.02, 2.17))
    line = lambda t: p.lerp(q, t) - Z * 0.055 * 4 * t * (1 - t)
    k.tube("cloth_cream", [line(i / 8) for i in range(9)], 0.005, 4, caps=False)
    along = math.atan2(q.y - p.y, q.x - p.x)
    for t, mat, s, m in ((0.27, "cloth_mustard", 1.0, 1), (0.40, "cloth_mustard", 1.0, 1), (0.60, "cloth_cream", 0.92, -1)):
        sock = [(-0.036, 0.004), (-0.036, -0.120), (-0.028, -0.158), (0.004, -0.176), (0.058, -0.180), (0.082, -0.163), (0.076, -0.138), (0.036, -0.122), (0.035, 0.004)]
        with k.at(line(t), (0, 0, along), s):
            vs = [(x * m, -0.008 * math.sin(z * 14), z) for x, z in sock]
            k.poly(mat, vs if m > 0 else vs[::-1], [tuple(range(9))], Z, sway=[0.25 * min(1, -z * 5) if z < 0 else 0.0 for x, y, z in (vs if m > 0 else vs[::-1])])
    k.tally("small")
    with k.at(M=H.floor(0.28, -0.42, 0.4)):
        rug(k, 1.22, 1.22, ("cloth_mustard", "cloth_cream", "cloth_mustard", "cloth_cream", "cloth_mustard"), "round", bands=(1.0, 0.80, 0.70, 0.42, 0.30), sides=22, fringe=False)
    k.tally("rug")
    H.lamp(hanging_lamp(k, (0, 0, 3.55 - 0.23), 0.72, "cloth_mustard", "metal_iron", r=0.22, cord="cloth_cream"), 34)

    see = lambda x, y, z: om @ Vector((x, y, z))
    opened = {"oven_door": (0, 0, -2.88)}                                                                 # 165 degrees: it lies back beside the mouth
    H.done(cut=1.86, views=[("oven", see(-0.35, -2.05, 1.55), see(0.0, -0.3, 1.05), 24), ("open", see(0.18, -1.45, 1.50), see(0.0, -0.35, 0.92), 28, opened), ("loaves", see(0.12, -1.55, 1.75), see(0.0, -0.38, 0.88), 38, opened),
                            ("table", (0.05, 0.15, F + 1.55), tm @ Vector((0, 0.05, 1.0)), 20), ("hands", tm @ Vector((0.0, -0.62, 1.45)), tm @ Vector((0.0, 0.0, 0.76)), 24), ("loft", (1.45, -0.55, F + 1.45), (-1.3, 0.25, F + 1.85), 20),
                            ("ladles", (0.35, -0.45, F + 1.50), (1.85, 0.20, F + 1.15), 24), ("sacks", (0.05, -0.35, F + 1.55), (-0.52, 1.60, F + 0.60), 24), ("door", (0.0, -1.80, F + 1.6), (0.0, 1.6, F + 1.05), 16), ("bin", (-0.45, 0.35, F + 1.5), (1.45, -1.20, F + 0.75), 22), ("mouse", (0.85, -0.25, F + 0.75), (1.94, 0.10, F + 0.06), 28), ("peel", (-0.35, 0.55, F + 1.5), (0.22, 1.90, F + 1.25), 24)])
    return H


REGISTRY = {f.__name__: f for f in (home_wren, home_pip, home_bram)}

if __name__ == "__main__":
    sw.build(REGISTRY)
