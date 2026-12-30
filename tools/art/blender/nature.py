"""Nature: rocks, cliffs, sea stacks, floating rocks, mushrooms, crystals, shells, produce and the heart tree.

    blender -b --factory-startup -t 4 -P tools/art/blender/nature.py -- rock_a cliff_b

Rocks are not noise balls. Every rock is a handful of convex chunks cut out by planes ("chisel strokes"), each edge
gets its own chamfer, and faces buried inside a neighbour are thrown away. See chunk() and block().
"""
import itertools
import json
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from mathutils.bvhtree import BVHTree
from mathutils.kdtree import KDTree
from swlib import *  # noqa: F401,F403
from swlib import _face_attr, _fix_normals, _tag  # noqa: F401
import swlib

G = "Nature"
swlib.PALETTE.update({"rock": "#A9A399", "cliff": "#A9A399", "cliff_dark": "#85878A", "nest_moss": "#5E7D34"})  # wild stone. Its cracks, moss and snow are painted by SwRock.shader
TWO_SIDED = ("cloth_", "leaf_", "petal_", "ground")  # Unity draws these slots from both sides, all others from the front only


# ================================================================== no holes
def _inside(tree, p):
    """Is this point in the middle of something solid? Count the skins on the way up."""
    depth, up = 0, Vector((0, 0, 1))
    for _ in range(24):
        hit = tree.ray_cast(p, up)
        if hit[0] is None:
            break
        depth += 1 if hit[1].z > 0 else -1
        p = hit[0] + up * 1e-4
    return depth > 0


def _open_air(tree, p, d, reach, ground):
    """True when a ray leaves the asset: somebody standing out there can see this spot."""
    if ground and d.z < 0 and p.z + d.z * reach < 0:
        reach = max(0.0, p.z / -d.z)
        if reach < 0.9:  # it goes into the grass right here
            return False
        return tree.ray_cast(p, d, reach)[0] is None and not _inside(tree, p + d * reach)  # it may land on the ground inside a hollow rock
    return tree.ray_cast(p, d, reach)[0] is None


def airtight(parts, ground=True, rays=20, behind=()):
    """Back faces are not drawn in the game, so a shell that shows its back is a hole. Turn a shell round when only its
    back can be seen, and line it with a second skin where both sides can be seen. Everything leaves here as triangles, so
    the importer has nothing left to guess. `behind` = parts of another object that always cover an opening of this one.
    Returns {slot: lined triangles}."""
    lined = {}
    for o in parts:
        apply(o)
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
        bm.to_mesh(o.data)
        bm.free()
    tree = tree_of(list(parts) + list(behind))
    lo, hi = swlib.bounds(parts)
    size = (hi - lo).length
    reach = max(1.2, size * 1.1)
    dirs = swlib._hemisphere(rays)
    for o in parts:
        me = o.data
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        bm.normal_update()
        slots = [m.name for m in me.materials]
        seen, turn, skin = set(), [], []
        for f0 in bm.faces:
            if f0 in seen:
                continue
            shell, todo = [], [f0]
            seen.add(f0)
            while todo:
                f = todo.pop()
                shell.append(f)
                for e in f.edges:
                    for g in e.link_faces:
                        if g not in seen:
                            seen.add(g)
                            todo.append(g)
            if all(len(e.link_faces) == 2 or (ground and max(v.co.z for v in e.verts) < 0.0) for f in shell for e in f.edges):
                c = shell[0].verts[0].co
                if sum((f.verts[0].co - c).dot((f.verts[1].co - c).cross(f.verts[2].co - c)) for f in shell) < 0:
                    turn += shell
                continue
            view = {}
            for f in shell:
                if f.calc_area() < 1e-9:
                    view[f] = (0, 0)
                    continue
                c, score = f.calc_center_median(), []
                for s in (1, -1):
                    q = Vector((0, 0, 1)).rotation_difference(f.normal * s)
                    score.append(sum(_open_air(tree, c + f.normal * s * 1e-4 * max(1, size), q @ d, reach, ground) for d in dirs) / rays)
                view[f] = tuple(score)
            front, back = (sum(view[f][k] * f.calc_area() for f in shell) for k in (0, 1))
            if back > front * 3:
                turn += shell
                view = {f: (b, a) for f, (a, b) in view.items()}
            for f in shell:
                if view[f][1] > 0.08 and not slots[f.material_index].startswith(TWO_SIDED):
                    skin.append(f)
        if turn:
            bmesh.ops.reverse_faces(bm, faces=turn)
        if skin:
            for f in skin:
                k = slots[f.material_index]
                lined[k] = lined.get(k, 0) + 1
            new = [g for g in bmesh.ops.duplicate(bm, geom=skin)["geom"] if isinstance(g, bmesh.types.BMFace)]
            bmesh.ops.reverse_faces(bm, faces=new)
            bm.normal_update()
            gap = max(0.0012, size * 0.0004)
            for v in {v for f in new for v in f.verts}:
                v.co += v.normal * gap
        if turn or skin:
            bm.to_mesh(me)
        bm.free()
    return lined


def finish(name, group, parts, children=None, ground=True, **kw):
    """swlib.finish(), but nothing leaves with a hole in it."""
    lined = airtight(parts, ground)
    for c, spec in (children or {}).items():
        if c.startswith("col_"):
            continue
        for k, n in airtight(spec["parts"], False, behind=spec.get("behind", ())).items():
            lined[f"{c}:{k}"] = n
    if lined:
        print(f"LINED {name} {lined}")
    return swlib.finish(name, group, parts, children=children, ground=ground, **kw)


# ================================================================== chiselled stone
def _poly_faces(planes):
    """Corners of the convex solid {p : n.p <= d for every plane}, as [(plane index, [ordered points])]."""
    N = np.array([p[0] for p in planes], dtype=float)
    D = np.array([p[1] for p in planes], dtype=float)
    tri = np.array(list(itertools.combinations(range(len(N)), 3)))
    M = N[tri]
    ok = np.abs(np.linalg.det(M)) > 1e-4
    tri, M = tri[ok], M[ok]
    P = np.linalg.solve(M, D[tri][..., None])[..., 0]
    P = P[np.all(P @ N.T <= D[None] + 1e-6, axis=1)]
    out = []
    for i in range(len(N)):
        q = P[np.abs(P @ N[i] - D[i]) < 1e-5]
        if len(q) < 3:
            continue
        c = q.mean(0)
        a = np.cross(N[i], [0.31, 0.17, 0.93] if abs(N[i][2]) < 0.8 else [0.93, 0.31, 0.17])
        a /= np.linalg.norm(a)
        b = np.cross(N[i], a)
        uv = np.stack([(q - c) @ a, (q - c) @ b], 1)
        q, uv = q[np.argsort(np.arctan2(uv[:, 1], uv[:, 0]))], uv
        keep = [q[0]]
        for p in q[1:]:
            if np.linalg.norm(p - keep[-1]) > 1e-4 and np.linalg.norm(p - keep[0]) > 1e-4:
                keep.append(p)
        if len(keep) >= 3:
            out.append((i, np.array(keep)))
    return out


def _area(q):
    c = q.mean(0)
    return sum(np.linalg.norm(np.cross(q[i] - c, q[(i + 1) % len(q)] - c)) for i in range(len(q))) / 2


def _inset(q, n, widths):
    """Shrink a convex polygon by its own width on every side. Returns None when nothing is left."""
    poly = [p for p in q]
    m = len(q)
    for k in range(m):
        a, b = q[k], q[(k + 1) % m]
        e = (b - a) / max(np.linalg.norm(b - a), 1e-9)
        inward = np.cross(n, e)
        base = a + inward * widths[k]
        new = []
        for i in range(len(poly)):
            p, r = poly[i], poly[(i + 1) % len(poly)]
            dp, dr = (p - base) @ inward, (r - base) @ inward
            if dp >= 0:
                new.append(p)
            if dp * dr < 0:
                new.append(p + (r - p) * (dp / (dp - dr)))
        poly = new
        if len(poly) < 3:
            return None
    keep = []
    for p in poly:
        if not keep or np.linalg.norm(p - keep[-1]) > 2e-3:
            keep.append(p)
    if len(keep) > 1 and np.linalg.norm(keep[0] - keep[-1]) < 2e-3:
        keep.pop()
    return np.array(keep) if len(keep) >= 3 else None


SOLID = {}  # object name -> planes, used to cull faces buried inside a neighbour


def chunk(planes, w=0.04, material="stone", seed=0, rnd=None, wear=1.0, min_face=0.02):
    """One convex stone: `planes` = [(normal, distance)]. Every edge gets its own chamfer of about `w`, wide and pale on
    hard corners, thin and faint between planes that nearly agree, like strokes of a flat brush."""
    rng = random.Random(seed * 7919 + 13)
    planes = [(np.array(n, float) / np.linalg.norm(n), float(d) / np.linalg.norm(n)) for n, d in planes]
    faces = _poly_faces(planes)
    total = sum(_area(q) for _, q in faces)
    while len(faces) > 6:  # throw away cuts that only leave a sliver
        i, q = min(faces, key=lambda f: _area(f[1]))
        if _area(q) > total * min_face / 2:
            break
        planes.pop(i)
        faces = _poly_faces(planes)
    N = np.array([n for n, _ in planes])
    D = np.array([d for _, d in planes])
    bend = np.degrees(np.arccos(np.clip(N @ N.T, -1, 1)))
    luck = {}

    def width(i, a, b):
        near = np.maximum(np.abs(N @ a - D), np.abs(N @ b - D))
        near[i] = 9e9
        j = int(np.argmin(near))
        key = (min(i, j), max(i, j))
        k = luck.setdefault(key, rng.uniform(0.6, 1.4))
        return w * k * min(1.15, max(0.30, bend[i, j] / 62))

    pts, owner = [], []
    for i, q in faces:
        r = _inset(q, planes[i][0], [width(i, q[k], q[(k + 1) % len(q)]) for k in range(len(q))])
        if r is None:
            continue
        pts += list(r)
        owner += [i] * len(r)
    bm = bmesh.new()
    lay = bm.faces.layers.int.new("lab")
    vs = [bm.verts.new(p) for p in pts]
    own = {v: o for v, o in zip(vs, owner)}
    res = bmesh.ops.convex_hull(bm, input=vs, use_existing_faces=False)
    junk = [g for g in res["geom_interior"] + res["geom_unused"] if isinstance(g, bmesh.types.BMVert)]
    if junk:
        bmesh.ops.delete(bm, geom=list(set(junk)), context="VERTS")
    ids = {}
    for f in bm.faces:
        f[lay] = ids.setdefault(frozenset(own[v] for v in f.verts), len(ids))
    shine = {}
    for s, k in ids.items():
        s = list(s)
        turn = 0 if len(s) == 1 else max(bend[x, y] for x in s for y in s)
        shine[k] = 0.0 if len(s) == 1 else wear * rng.uniform(0.6, 1.0) * min(1.0, max(0.12, (turn - 8) / 55))
    diss = [e for e in bm.edges if len(e.link_faces) == 2 and e.link_faces[0][lay] == e.link_faces[1][lay]]
    bmesh.ops.dissolve_edges(bm, edges=diss, use_verts=False)
    mid = Vector(np.mean(pts, 0))
    bm.normal_update()
    for f in bm.faces:
        if f.normal.dot(f.calc_center_median() - mid) < 0:
            f.normal_flip()
    edge = [shine[f[lay]] for f in bm.faces]
    me = bpy.data.meshes.new("chunk")
    bm.to_mesh(me)
    bm.free()
    me.attributes.remove(me.attributes["lab"])
    ob = bpy.data.objects.new("chunk", me)
    bpy.context.collection.objects.link(ob)
    _face_attr(me, "edge", 0.0).data.foreach_set("value", np.array(edge, dtype=np.float32))
    _tag(ob, material, rnd)
    metric_uv(ob)
    SOLID[ob.name] = planes
    return ob


def block(c, size, rng, yaw=None, sides=4, jit=14, lean=(0.0, 0.25), tilt=0.10, crown=2, chips=3, chip=0.16, under=0.0,
          corner=0.8, facet=0.0, steep=(32, 62), bed=(0, 0)):
    """Planes of a quarried-looking boulder standing on c. size = full x, y, z.
    sides: main walls. corner: chance of a wall across each corner. facet: chance that a wall is broken into two slightly
    different planes. crown: slanted cuts at the top. chips: knocked off corners. under: how far the foot is cut back.
    bed: slope of the top along x and y, the same for a whole cliff so its layers dip together."""
    c = np.array(c, float)
    hx, hy, hz = size[0] / 2, size[1] / 2, size[2]
    yaw = rng.uniform(0, 2 * math.pi) if yaw is None else yaw
    cy, sy = math.cos(yaw), math.sin(yaw)
    R = np.array([[cy, -sy, 0], [sy, cy, 0], [0, 0, 1]])
    P = []

    def add(n, p):
        n = np.array(n, float)
        n /= np.linalg.norm(n)
        n = R @ n
        P.append((n, float(n @ (c + R @ np.array(p, float)))))

    def reach(a):
        ca, sa = math.cos(a), math.sin(a)
        return 1 / ((abs(ca) / hx) ** 3 + (abs(sa) / hy) ** 3) ** (1 / 3)

    def wall(a, r, t):
        add((math.cos(a), math.sin(a), t), (math.cos(a) * r, math.sin(a) * r, 0))
        if rng.random() < facet:
            s = rng.choice((-1, 1))
            b = a + s * math.radians(rng.uniform(9, 17))
            t2 = t + rng.uniform(-0.10, 0.16) * min(1.0, 2.6 / hz)
            side = s * rng.uniform(0.10, 0.45) * min(hx, hy)
            z = hz * rng.uniform(0.2, 0.8)
            add((math.cos(b), math.sin(b), t2), (math.cos(a) * (r - t * z) - math.sin(a) * side, math.sin(a) * (r - t * z) + math.cos(a) * side, z))

    for k in range(sides):
        a = 2 * math.pi * k / sides + math.radians(rng.uniform(-jit, jit))
        wall(a, reach(a) * rng.uniform(0.92, 1.0), rng.uniform(*lean))
        if rng.random() < corner:
            b = a + math.pi / sides + math.radians(rng.uniform(-jit, jit) * 0.8)
            wall(b, reach(b) * rng.uniform(0.80, 0.98), rng.uniform(*lean) * 1.3)
    n = np.array([rng.uniform(-tilt, tilt) - bed[0], rng.uniform(-tilt, tilt) - bed[1], 1.0])
    n /= np.linalg.norm(n)
    P.append((n, float(n @ (c + np.array([0, 0, hz])))))
    for _ in range(crown):
        a = rng.uniform(0, 2 * math.pi)
        e = math.radians(rng.uniform(*steep))
        r = reach(a) - max(lean) * hz * 0.4
        k = rng.uniform(0.62, 0.88)
        add((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)),
            (math.cos(a) * r * k, math.sin(a) * r * k, hz * rng.uniform(0.90, 1.0)))
    add((0, 0, -1), (0, 0, 0))
    if under > 0:
        for k in range(5):
            a = 2 * math.pi * (k + rng.uniform(-0.3, 0.3)) / 5
            r = reach(a)
            add((math.cos(a) * 0.72, math.sin(a) * 0.72, -0.7), (math.cos(a) * r * (1 - under), math.sin(a) * r * (1 - under), 0))
    corners = np.concatenate([q for _, q in _poly_faces(P)])
    mid = c + np.array([0, 0, hz * 0.45])
    high = [p for p in corners if p[2] > c[2] + hz * 0.25]
    for _ in range(chips):
        v = high[rng.randrange(len(high))]
        n = v - mid
        n = n / np.linalg.norm(n) + np.array([rng.uniform(-0.35, 0.35) for _ in range(3)])
        n /= np.linalg.norm(n)
        P.append((n, float(n @ v) - chip * min(size) * rng.uniform(0.5, 1.2)))
    return P


def cut(planes, n, p):
    """Slice a stone: keep the side of the plane through p that n points away from."""
    n = np.array(n, float)
    n /= np.linalg.norm(n)
    return planes + [(n, float(n @ np.array(p, float)))]


def shift(planes, by=(0, 0, 0), rot=(0, 0, 0), about=(0, 0, 0)):
    """Rigid move of a plane list (turn about a point, then slide)."""
    R = np.array(Euler(rot).to_matrix())
    a, b = np.array(about, float), np.array(by, float)
    out = []
    for n, d in planes:
        n = np.array(n, float)
        m = R @ n
        out.append((m, float(d - n @ a + m @ (a + b))))
    return out


def squeeze(planes, k, about):
    """Grow or shrink a stone sideways round a vertical axis."""
    c = np.array([about[0], about[1], 0.0])
    out = []
    for n, d in planes:
        n = np.array(n, float)
        m = np.array([n[0] / k, n[1] / k, n[2]])
        out.append((m, float(d - n @ c + m @ c)))
    return out


def knock(planes, rng, count, depth, zlo=-1e9, zhi=1e9):
    """Break some of the corners between two heights."""
    pts = [q for _, q in _poly_faces(planes)]
    if not pts:
        return planes
    pts = np.concatenate(pts)
    mid = pts.mean(0)
    pts = [p for p in pts if zlo < p[2] < zhi]
    out = list(planes)
    for _ in range(count if pts else 0):
        v = pts[rng.randrange(len(pts))]
        n = (v - mid) / np.linalg.norm(v - mid) + np.array([rng.uniform(-0.4, 0.4) for _ in range(3)])
        n /= np.linalg.norm(n)
        out.append((n, float(n @ v) - depth * rng.uniform(0.5, 1.3)))
    return out


def blunt(planes, z0, thin):
    """A slanted cut that meets the bedding plane leaves a knife edge: break it off where the stone is thinner than `thin`."""
    out = list(planes)
    for i, q in _poly_faces(planes):
        n, d = planes[i]
        h = math.hypot(n[0], n[1])
        if 0.2 < n[2] < 0.97 and q[:, 2].min() < z0 + thin * 0.9:
            u = np.array([n[0] / h, n[1] / h, 0.12])
            u /= np.linalg.norm(u)
            j = int(q[:, 2].argmin())
            p = q[j] + (np.array([n[0], n[1], 0]) / h) * (-(z0 + thin - q[j][2]) * n[2] / h)
            out.append((u, float(u @ np.array([p[0], p[1], z0 + thin]))))
    return out


def beds(planes, levels, normal, axis, rng, grow, chip=0.0, overlap=0.0):
    """Slice one stone along bedding planes. levels = heights on the axis, grow = sideways scale of every layer.
    Walls run on through the layers, so the result reads as one cracked cliff and not as a pile of boxes."""
    n = np.array(normal, float)
    n /= np.linalg.norm(n)
    out = []
    for j, (z0, z1) in enumerate(zip(levels, levels[1:])):
        P = squeeze(planes, grow[j], axis)
        if j < len(levels) - 2:
            P = cut(P, n, (axis[0], axis[1], z1 + overlap))
        if j:
            P = cut(P, -n, (axis[0], axis[1], z0))
            P = blunt(P, z0, 0.10 * (levels[-1] - levels[0]) ** 0.7)
        if chip:
            P = knock(P, rng, 3, chip, z0 + 0.1)
        if len(_poly_faces(P)) > 3:
            out.append(P)
    return out


def nugget(c, size, rng, n=15, flat=0.0):
    """Planes of a round, tumbled pebble."""
    c, r = np.array(c, float), np.array(size, float) / 2
    out = []
    spin = rng.uniform(0, 6.28)
    for i in range(n):
        z = 1 - 2 * (i + 0.5) / n
        a = i * 2.39996 + spin
        v = np.array([math.cos(a) * math.sqrt(1 - z * z), math.sin(a) * math.sqrt(1 - z * z), z]) + np.array([rng.uniform(-0.18, 0.18) for _ in range(3)])
        v /= np.linalg.norm(v)
        out.append((v, float(v @ c + np.linalg.norm(v * r) * rng.uniform(0.86, 1.0))))
    if flat:
        out.append((np.array([0, 0, 1.0]), float(c[2] + r[2] * flat)))
    return out


def around(planes, hole):
    """A stone with a convex opening taken out of it, as overlapping convex pieces (one per side of the opening)."""
    pts = np.concatenate([q for _, q in _poly_faces(planes)])
    side = [(np.array(n, float) / np.linalg.norm(n), d / np.linalg.norm(n)) for n, d in hole]
    if any((pts @ n > d - 1e-6).all() for n, d in side):
        return [planes]
    out = []
    for n, d in side:
        if (pts @ n > d + 0.12).any():
            P = planes + [(-n, -d)]
            if len(_poly_faces(P)) > 3:
                out.append(P)
    return out


def tidy(bm, dist):
    """Collapse edges shorter than `dist`, but never when that would turn a triangle over or tear the rim."""
    def flat(v, at):
        for f in v.link_faces:
            if any(w.co is at or w.co == at for w in f.verts if w is not v):
                continue
            a, b, c = (at if w is v else w.co for w in f.verts)
            n = (b - a).cross(c - a)
            if n.length < 1e-10 or (f.normal.length > 0.5 and n.normalized().dot(f.normal) < 0.5):
                return False
        return True

    for _ in range(6):
        bm.normal_update()
        busy, pairs = set(), {}
        for e in sorted((e for e in bm.edges if e.calc_length() < dist), key=lambda e: e.calc_length()):
            a, b = e.verts
            if a in busy or b in busy or len({w for x in a.link_edges for w in x.verts} & {w for x in b.link_edges for w in x.verts}) - 2 > len(e.link_faces):
                continue
            for keep, lose in ((a, b), (b, a)):
                if lose.is_boundary and not e.is_boundary:
                    continue
                if flat(lose, keep.co):
                    pairs[lose] = keep
                    for v in (a, b):
                        busy.add(v)
                        busy.update(w for x in v.link_edges for w in x.verts)
                    break
        if not pairs:
            return
        bmesh.ops.weld_verts(bm, targetmap=pairs)


def nudge(bm, move, keep=0.75):
    """Move every vertex by move(v), and take back as much as needed where a triangle would tip too far. A splinter, long and hardly wider
    than the step itself, may hardly tip at all: it would catch the light differently from everything around it and show as a dotted line."""
    bm.normal_update()
    thin = lambda f: 2 * f.calc_area() / max(e.calc_length() for e in f.edges) < 0.03
    was = {f: (f.normal.copy(), max(keep, 0.99) if thin(f) else keep) for f in bm.faces if f.calc_area() > 1e-9}
    home = {v: v.co.copy() for v in bm.verts}
    step = {v: move(v) for v in bm.verts}
    for v in bm.verts:
        v.co = home[v] + step[v]
    for turn in range(7):
        bad = set()
        for f, (n0, least) in was.items():
            a, b, c = (v.co for v in f.verts)
            n = (b - a).cross(c - a)
            if n.length < 1e-12 or n.normalized().dot(n0) < least:
                bad.update(f.verts)
        if not bad:
            return
        for v in bad:
            step[v] = step[v] * (0.45 if turn < 5 else 0.0)
            v.co = home[v] + step[v]


def fuse(stones, w=0.04, cell=0.0, rough=0.0, seed=0, floor=None):
    """Union of overlapping stones: no hidden faces, clean creases that can hold baked shade. Then cut long faces into
    cells and give the whole thing a slight hand-cut unevenness. Stones keep their own tint, slot and worn edges."""
    rng = random.Random(seed + 77)
    a = stones[0]
    for b in stones[1:]:
        m = a.modifiers.new("u", "BOOLEAN")
        m.object, m.operation, m.solver, m.material_mode = b, "UNION", "MANIFOLD", "TRANSFER"
        apply(a)
        b.hide_render = True
    for b in stones[1:]:
        bpy.data.objects.remove(b, do_unlink=True)
    me = a.data
    bm = bmesh.new()
    bm.from_mesh(me)
    if floor is not None:
        bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=1e-4, plane_co=(0, 0, floor), plane_no=(0, 0, -1), clear_outer=True)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(0.6), use_dissolve_boundaries=False, verts=bm.verts, edges=bm.edges, delimit={"MATERIAL"})
    if cell > 0:
        co = np.array([v.co for v in bm.verts])
        lo, hi = co.min(0), co.max(0)
        for ax in range(3):
            k = max(1, int(round((hi[ax] - lo[ax]) / cell)))
            step = (hi[ax] - lo[ax]) / k
            for j in range(1, k):
                nrm = [rng.uniform(-0.10, 0.10) for _ in range(3)]
                nrm[ax] = 1
                c = (lo + hi) / 2
                c[ax] = lo[ax] + step * (j + rng.uniform(-0.15, 0.15))
                bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=1e-4, plane_co=c, plane_no=nrm)
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
    tidy(bm, w * 0.35)
    # Where two stones almost lie in one plane, splinters stay between them. Taking them out can leave a fold, then the stone stays as it is
    opened = lambda m: sum(1 for e in m.edges if len(e.link_faces) != 2)
    for dist in (0.012, 0.006, 0.003):
        clean = bm.copy()
        bmesh.ops.dissolve_degenerate(clean, dist=min(dist, w * 0.3), edges=clean.edges)
        bmesh.ops.triangulate(clean, faces=[f for f in clean.faces if len(f.verts) > 3], quad_method="BEAUTY", ngon_method="BEAUTY")
        if opened(clean) <= opened(bm):
            bm.free()
            bm = clean
            break
        clean.free()
    level = [e for e in bm.edges if len(e.link_faces) == 2 and e.link_faces[0].material_index == e.link_faces[1].material_index and e.calc_face_angle(9) < 0.02]
    bmesh.ops.beautify_fill(bm, faces=bm.faces, edges=level, method="ANGLE")
    leaks = sum(1 for e in bm.edges if len(e.link_faces) != 2 and (floor is None or max(v.co.z for v in e.verts) > floor + 0.02))
    if leaks:
        print(f"LEAK {leaks} open edges in a fused stone")
    off = Vector((rng.random() * 60, rng.random() * 60, rng.random() * 60))
    f = 0.75 / max(cell, 0.4)
    nudge(bm, lambda v: noise.noise_vector(v.co * f + off) * rough + Vector([rng.uniform(-1, 1) for _ in range(3)]) * w * 0.18)
    bm.to_mesh(me)
    bm.free()
    metric_uv(a)
    return a


def trim(ob, solids, eps=0.012):
    """Drop the faces of a blanket that sit completely inside a stone."""
    me = ob.data
    co = np.zeros(len(me.vertices) * 3, dtype=np.float32)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    inside = [np.all(co @ np.array([n for n, _ in s]).T <= np.array([d for _, d in s])[None] - eps, axis=1) for s in solids]
    kill = [p.index for p in me.polygons if any(all(s[i] for i in p.vertices) for s in inside)]
    if kill:
        bm = bmesh.new()
        bm.from_mesh(me)
        bm.faces.ensure_lookup_table()
        bmesh.ops.delete(bm, geom=[bm.faces[i] for i in kill], context="FACES")
        bm.to_mesh(me)
        bm.free()
    return ob


def moss(planes, thick=0.10, drop=(0.10, 0.55), wave=1.0, seed=0, material="moss", up=0.45, dome=1.3, cell=0.95):
    """A soft green blanket over the top of a convex stone. The stone is grown by the thickness of the moss, its top faces
    become the blanket, and the border hangs down the walls in rounded tongues about `wave` metres wide."""
    rng = random.Random(seed * 31 + 5)
    N = np.array([n for n, _ in planes])
    D = np.array([d for _, d in planes])
    t = thick * 0.9
    zed = np.array([0, 0, 1.0])
    bm = bmesh.new()
    cover = set()
    for i, q in _poly_faces([(n, d + t) for n, d in planes]):
        if N[i][2] > up:
            cover.add(i)
            f = bm.faces.new([bm.verts.new(p) for p in q])
            f.normal_update()
            if f.normal.z < 0:
                f.normal_flip()
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=3e-3)
    co = np.array([v.co for v in bm.verts])
    lo, hi = co.min(0), co.max(0)
    for ax in (0, 1):
        k = max(1, int(round((hi[ax] - lo[ax]) / (wave * cell))))
        for j in range(1, k):
            at = (lo + hi) / 2
            at[ax] = lo[ax] + (hi[ax] - lo[ax]) * (j + rng.uniform(-0.18, 0.18)) / k
            nrm = [rng.uniform(-0.25, 0.25) for _ in range(3)]
            nrm[ax], nrm[2] = 1, 0
            bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], dist=1e-3, plane_co=at, plane_no=nrm)
    bmesh.ops.triangulate(bm, faces=bm.faces, quad_method="BEAUTY", ngon_method="BEAUTY")
    tidy(bm, wave * 0.07)
    bm.verts.index_update()
    near = {}
    for e in bm.edges:
        if e.is_boundary:
            a, b = e.verts
            near.setdefault(a, []).append(b)
            near.setdefault(b, []).append(a)
    left = sorted(near, key=lambda v: v.index)
    loops, seen = [], set()
    for v0 in left:
        if v0 in seen:
            continue
        loop, cur, prev = [], v0, None
        while cur not in seen:
            seen.add(cur)
            loop.append(cur)
            step = [w for w in near[cur] if w is not prev and w not in seen]
            if not step:
                break
            prev, cur = cur, step[0]
        if len(loop) > 2:
            if sum(a.co.x * b.co.y - b.co.x * a.co.y for a, b in zip(loop, loop[1:] + loop[:1])) < 0:
                loop.reverse()
            loops.append(loop)

    def hug(q, off):  # slide a point onto the stone, `off` above its skin
        for _ in range(6):
            g = N @ q - D
            j = int(g.argmax())
            q = q + N[j] * (off - g[j])
        return q

    off = Vector((rng.random() * 90, rng.random() * 90, rng.random() * 90))
    rims = []
    for loop in loops:
        def arc():
            return np.cumsum([0] + [(b.co - a.co).length for a, b in zip(loop, loop[1:] + loop[:1])])
        total = arc()[-1]
        count = max(3, int(round(total / wave)))
        widths = [rng.uniform(0.6, 1.5) for _ in range(count)]
        widths = [w * total / sum(widths) for w in widths]
        marks, x = [], rng.uniform(0, 0.3) * wave
        for w in widths:
            d = drop[0] + (drop[1] - drop[0]) * rng.random() ** 1.8
            marks += [(x % total, d * 0.10), ((x + w * 0.30) % total, d), ((x + w * 0.70) % total, d * rng.uniform(0.72, 1.0))]
            x += w
        marks.sort()
        for x, _ in reversed(marks):  # every bend of the hem gets a vertex of its own
            L = arc()
            k = min(int(np.searchsorted(L, x, side="right")) - 1, len(loop) - 1)
            a, b = loop[k], loop[(k + 1) % len(loop)]
            if min(x - L[k], L[k + 1] - x) > wave * 0.09:
                e = bm.edges.get((a, b))
                if e:
                    loop.insert(k + 1, bmesh.utils.edge_split(e, a, (x - L[k]) / (L[k + 1] - L[k]))[1])
        L = arc()
        deep = np.interp(L[:-1], [m[0] for m in marks], [m[1] for m in marks], period=total)
        rims.append((loop, deep))
    edge = np.array([v.co for loop, _ in rims for v in loop])
    inner = [v for v in bm.verts if not v.is_boundary]
    bm.normal_update()
    lift = []
    for v in inner:
        far = np.linalg.norm(edge - np.array(v.co), axis=1).min()
        lift.append(v.normal * thick * (dome * 0.55 * min(1.0, far / (0.8 * wave)) + 0.45 * noise.noise(v.co * 0.9 / wave + off)))
    for v, d in zip(inner, lift):
        v.co += d
    for loop, deep in rims:
        rows = []
        for v, long in zip(loop, deep):
            p = np.array(v.co)
            g = np.abs(N @ p - D - t)
            side = [N[j] for j in range(len(N)) if j not in cover and g[j] < 0.02 + 0.1 * t]
            n = sum(side) if side else np.array([p[0] - co[:, 0].mean(), p[1] - co[:, 1].mean(), 0])
            n = n / np.linalg.norm(n)
            down = -zed + n * n[2]
            down /= np.linalg.norm(down)
            fat = 1 + 0.5 * noise.noise(Vector(p) * 1.4 / wave + off)
            rows.append([bm.verts.new(hug(p + down * (0.40 * t + 0.42 * long), t * fat)), bm.verts.new(hug(p + down * (0.25 * t + long * 0.93), t * 0.55)), bm.verts.new(hug(p + down * (long + 0.45 * t), -0.25 * thick))])
            v.co = Vector(p - (n * 0.24 + zed * 0.20) * t)
        m = len(loop)
        for i in range(m):
            j = (i + 1) % m
            A, B = [loop[i]] + rows[i], [loop[j]] + rows[j]
            for k in range(3):
                bm.faces.new((A[k], A[k + 1], B[k + 1], B[k]))
    me = bpy.data.meshes.new("moss")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("moss", me)
    bpy.context.collection.objects.link(ob)
    _tag(ob, material)
    metric_uv(ob)
    ob["convex_edge"] = True
    return ob


def tree_of(obs):
    """Ray casting tree over several meshes in world space."""
    verts, polys = [], []
    for o in obs:
        base = len(verts)
        verts += [o.matrix_world @ v.co for v in o.data.vertices]
        polys += [tuple(base + i for i in p.vertices) for p in o.data.polygons]
    return BVHTree.FromPolygons(verts, polys, epsilon=0.0)


def settle(stone, greens, limit):
    """Corners of a neighbour that just prick through a moss blanket look like dirt: push such little peaks back under."""
    if not greens:
        return
    t = tree_of(greens)
    me = stone.data
    above = {}
    for v in me.vertices:
        hit = t.ray_cast(v.co, Vector((0, 0, -1)), limit)
        if hit[0] is not None:
            above[v.index] = hit[3]
    link = {}
    for e in me.edges:
        a, b = e.vertices
        link.setdefault(a, []).append(b)
        link.setdefault(b, []).append(a)
    done = set()
    for i in above:
        if i in done:
            continue
        group, todo, lone = [], [i], True
        done.add(i)
        while todo:
            k = todo.pop()
            group.append(k)
            for j in link.get(k, ()):
                if j in above:
                    if j not in done:
                        done.add(j)
                        todo.append(j)
                elif t.ray_cast(me.vertices[j].co, Vector((0, 0, 1)), limit * 6)[0] is None:
                    lone = False  # this one is part of a wall that rises out of the moss
        for k in group:
            if lone or me.vertices[k].normal.z > 0.35:
                me.vertices[k].co.z -= above[k] + limit * 0.25


# ------------------------------------------------------------------ small rocks
def rocks(name, stones, w=0.045, greens=(), smooth=48, cell=0.0, rough=0.0, floor=None, grass=None, hole=None, wild="rock", **kw):
    """Fuse the stones, lay the moss blankets on, plant grass = (density, seed, size), export. wild: material slot of stones without a blanket."""
    solids = [SOLID[o.name] for o in stones] + ([hole] if hole else [])
    greens = [trim(g, solids) for g in greens]
    body = fuse(stones, w, cell, rough, floor=floor)
    settle(body, greens, w * 2.2)
    if wild and not greens:
        for i, m in enumerate(body.data.materials):
            body.data.materials[i] = mat(wild + ("_dark" if m.name == "stone_dark" and wild == "cliff" else ""))
    extra = []
    if grass:
        lid = tree_of([body] + greens)
        spots = [p for p in on_top(greens or [body], grass[0], grass[1]) if lid.ray_cast(Vector(p[:3]) + Vector((0, 0, 0.06)), Vector((0, 0, 1)), 3.0)[0] is None]
        extra.append(tufts(spots, grass[1], grass[2]))
    finish(name, G, [body] + greens + extra, smooth=smooth, **kw)


def rock_a():  # round
    rng = random.Random(4)
    a = chunk(block((0, 0, -0.08), (1.05, 0.95, 0.80), rng, yaw=0.3, sides=6, lean=(0.05, 0.4), crown=3, chips=4), 0.05, seed=1)
    b = chunk(block((0.46, -0.30, -0.06), (0.50, 0.44, 0.34), rng, crown=2, chips=2), 0.035, seed=2)
    rocks("rock_a", [a, b])


def rock_b():  # flat, layered
    rng = random.Random(21)
    a = chunk(block((0, 0, -0.08), (1.60, 1.15, 0.33), rng, yaw=0.15, sides=5, lean=(0.05, 0.5), crown=1, chips=3, tilt=0.05), 0.04, seed=3)
    b = chunk(block((-0.16, 0.10, 0.18), (1.10, 0.80, 0.24), rng, yaw=0.5, sides=5, lean=(0.05, 0.5), crown=1, chips=3, tilt=0.08), 0.035, seed=4)
    rocks("rock_b", [a, b])


def rock_c():  # tall: two slabs of one pillar, both broken off along the same slanting bed, leaning the same way
    rng = random.Random(36)
    bed, lean = (0.46, -0.14, 0.88), (0.05, -0.15, 0)
    P = block((-0.06, 0, -0.16), (1.04, 0.84, 2.10), rng, yaw=0.35, sides=5, jit=12, lean=(0.04, 0.12), crown=0, chips=3, facet=0.35, chip=0.16)
    a = chunk(shift(cut(P, bed, (0.05, 0, 1.56)), rot=lean), 0.055, seed=5)
    P = block((0.34, -0.10, -0.12), (0.62, 0.68, 1.40), rng, yaw=0.5, sides=4, lean=(0.02, 0.12), crown=0, chips=2, corner=0.7, chip=0.16)
    b = chunk(shift(cut(P, bed, (0.38, 0, 0.84)), rot=lean), 0.045, seed=6)
    c = chunk(block((-0.32, -0.40, -0.06), (0.44, 0.38, 0.27), rng, crown=1, chips=2), 0.03, seed=7)
    rocks("rock_c", [a, b, c])


def rock_d():  # split by frost: one stone, a wedge shaped crack, the smaller half has slumped a little
    rng = random.Random(58)
    P = block((0, 0, -0.1), (1.55, 1.20, 1.12), rng, yaw=0.1, sides=5, lean=(0.02, 0.22), crown=2, chips=4, facet=0.5)
    n = np.array([0.93, -0.30, 0.10])
    p = np.array([0.12, 0, 0.0])
    a = chunk(cut(P, n, p), 0.045, seed=8)
    b = chunk(shift(cut(P, -n, p), by=(0.035, 0.05, -0.06), rot=(0.03, 0.13, 0.05), about=(0.12, 0, 0)), 0.045, seed=9)
    c = chunk(block((-0.30, -0.66, -0.05), (0.36, 0.30, 0.24), rng, crown=1, chips=2), 0.028, seed=10)
    rocks("rock_d", [a, b, c])


def rock_e():  # two that lean on each other, with a small one between their feet
    rng = random.Random(64)
    a = chunk(shift(block((-0.24, 0, -0.14), (1.10, 1.00, 0.98), rng, yaw=0.1, sides=6, lean=(0.04, 0.34), crown=3, chips=4, tilt=0.12), rot=(0.04, 0.10, 0)), 0.05, seed=11)
    b = chunk(shift(block((0.42, 0.10, -0.16), (0.78, 0.82, 0.80), rng, yaw=0.9, sides=5, lean=(0.0, 0.30), crown=2, chips=3, chip=0.2), rot=(0.05, -0.36, 0), about=(0.4, 0, 0)), 0.045, seed=12)
    c = chunk(block((0.20, -0.56, -0.08), (0.42, 0.36, 0.30), rng, crown=1, chips=2), 0.03, seed=13)
    rocks("rock_e", [a, b, c])


def rock_f():  # shards of slate
    rng = random.Random(75)
    parts = []
    for i, (x, y, w, d, h, ry, rx) in enumerate([(0.10, 0.08, 0.66, 0.56, 1.58, 0.26, 0.05), (-0.24, -0.12, 0.52, 0.46, 1.05, 0.34, 0.12),
                                                 (0.44, -0.10, 0.44, 0.42, 0.74, 0.18, 0.20), (-0.54, 0.14, 0.40, 0.38, 0.55, 0.50, -0.05)]):
        P = block((x, y, -0.18), (w, d, h), rng, yaw=rng.uniform(-0.2, 0.2), lean=(0.02, 0.12), crown=0, chips=2, corner=0.6)
        P = cut(P, (0.66, rng.uniform(-0.3, 0.1), 0.58), (x - w * 0.10, y, h * 0.93))
        parts.append(chunk(shift(P, rot=(rx, ry, 0), about=(x, y, 0)), 0.045, seed=20 + i))
    rocks("rock_f", parts)


# ------------------------------------------------------------------ boulders and cliffs
def crag(cols, strata, seed, w=0.15, wander=0.035, deep=1.0, dark=(), lean=(-0.01, 0.06), jit=7,
         bed=(0.0, 0.0), keep=0.7, wet=None, facet=0.9, crown=2, chips=4, scatter=0.3, hole=None, leans=None, crack=None):
    """A rock wall made of leaning columns. cols = [(x, y, width, depth, top)], strata = heights of the bedding planes that
    run through all of them, so ledges line up like real layered stone. keep = chance that a column really breaks there.
    dark = columns of cooler stone, wet = height below which stone is dark and cut back by waves,
    hole = planes of a convex opening to leave free, leans = {column: (min, max)} for walls that differ from `lean`,
    crack = slope of the cracks where they do not follow the ledges."""
    rng = random.Random(seed)
    stones = []
    k = 0
    for ci, (x, y, sx, sy, top) in enumerate(cols):
        dip = bed[0] * x + bed[1] * y
        cuts = [z + dip + rng.uniform(-scatter, scatter) for z in strata if z + dip < top - 1.1]
        cuts = [z for i, z in enumerate(cuts) if rng.random() < keep or (wet and i == 0)]
        lv = [-deep]
        for z in cuts:
            if z > lv[-1] + 1.0 and z < top - 1.0:
                lv.append(z)
        lv.append(top)
        P = block((x, y, -deep), (sx, sy, top + deep), rng, yaw=rng.uniform(-0.14, 0.14), sides=4, jit=jit, lean=(leans or {}).get(ci, lean), tilt=0.03, crown=crown, chips=chips, chip=0.11,
                  corner=0.85, facet=facet, steep=(28, 50), bed=bed)
        grow = [1.0 + rng.uniform(-wander, wander) - 0.012 * j - (0.09 if wet is not None and lv[j + 1] < wet else 0) for j in range(len(lv) - 1)]
        run = crack or bed
        layers = beds(P, lv, (-run[0], -run[1], 1), (x, y), rng, grow, chip=0.10 * min(sx, sy) ** 0.7, overlap=0.05)
        for j, L in enumerate(layers):
            k += 1
            tide = wet is not None and lv[j + 1] < wet
            tint = rng.random()
            for piece in around(L, hole) if hole else [L]:
                k += 1
                stones.append(chunk(piece, w, "stone_dark" if ci in dark or tide else "stone", seed=seed * 100 + k, rnd=tint))
    return stones


def boulder_a():
    rng = random.Random(15)
    P = block((0, 0, -0.2), (2.7, 2.4, 2.05), rng, yaw=0.3, sides=5, lean=(0.10, 0.30), crown=2, chips=5, facet=0.8, tilt=0.12)
    a = chunk(P, 0.09, seed=31)
    b = chunk(block((1.05, -0.85, -0.15), (1.15, 1.0, 0.85), rng, crown=2, chips=3), 0.06, seed=32)
    c = chunk(block((-1.15, -0.55, -0.12), (0.8, 0.7, 0.5), rng, crown=1, chips=3), 0.05, seed=33)
    rocks("boulder_a", [a, b, c], 0.08, cell=1.2, rough=0.03, ao_dist=2, wild="cliff")


def boulder_b():  # one leaning stone, cracked along two beds, with a slab that has slid off its back
    rng = random.Random(29)
    P = block((0, 0, -0.9), (3.4, 2.7, 4.0), rng, yaw=0.12, sides=5, jit=12, lean=(0.10, 0.24), crown=3, chips=5, facet=0.9, tilt=0.10, chip=0.13)
    layers = beds(P, [-0.9, 1.0, 2.1, 3.1], (0.10, 0.06, 1), (0, 0), rng, [1.0, 0.985, 0.955], chip=0.12, overlap=0.05)
    parts = [chunk(shift(L, rot=(0.08, -0.14, 0)), 0.07, rnd=0.45 + 0.12 * i, seed=40 + i) for i, L in enumerate(layers)]
    b = chunk(shift(block((1.35, -0.55, -0.5), (1.5, 1.7, 1.75), rng, yaw=0.4, sides=4, jit=12, crown=2, chips=4, facet=0.8), rot=(0.10, 0.34, 0)), 0.07, seed=46)
    c = chunk(block((-1.55, -0.95, -0.3), (1.0, 0.9, 0.85), rng, crown=2, chips=3), 0.06, seed=47)
    rocks("boulder_b", parts + [b, c], 0.08, cell=1.3, rough=0.03, floor=-0.35, ao_dist=2, wild="cliff")


def boulder_c():  # big climbable group, ledges at 0.6, 1.3, 1.9, 2.5 and 3.9 m
    cols = [(0.2, 0.5, 3.2, 2.8, 3.9), (-1.6, 0.2, 2.2, 2.4, 2.5), (1.7, -0.3, 2.0, 2.2, 1.9), (-0.3, -1.2, 2.2, 1.7, 1.3), (1.2, -1.7, 1.2, 1.0, 0.6)]
    st = crag(cols, (2.0,), 9, w=0.10, deep=0.4, lean=(0.0, 0.12), jit=10, bed=(0.05, 0.0), keep=0.5, crack=(0.26, -0.16))
    rocks("boulder_c", st, 0.09, cell=1.5, rough=0.03, floor=-0.3, ao_dist=2.2, wild="cliff")


def cliff(name, seed, cols, strata, **kw):
    rocks(name, crag(cols, strata, seed, **kw), 0.15, cell=2.0, rough=0.05, floor=-0.9, ao_dist=3.0, smooth=46, wild="cliff")


def cliff_a():
    cliff("cliff_a", 1, [(-3.2, 0.5, 4.8, 4.6, 7.0), (0.4, 1.0, 5.6, 5.0, 10.0), (3.7, 0.6, 4.6, 4.4, 8.1),
                         (-1.4, -1.5, 3.4, 2.8, 4.6), (2.3, -1.7, 3.0, 2.6, 3.0), (-4.4, -1.6, 2.6, 2.4, 2.1)], (4.4, 7.4), bed=(0.06, 0.0))


def cliff_b():  # long and level, for runs
    cliff("cliff_b", 2, [(-4.2, 0.4, 4.6, 4.4, 6.8), (-0.9, 0.8, 4.8, 4.8, 8.2), (2.7, 0.5, 4.8, 4.6, 7.4), (5.2, 0.2, 3.4, 3.8, 5.3),
                         (-2.8, -1.7, 3.2, 2.6, 3.5), (0.9, -1.8, 3.6, 2.8, 4.9), (4.0, -1.7, 2.6, 2.4, 2.2)], (3.9, 6.0), dark=(3,), bed=(-0.05, 0.0))


def cliff_c():  # tall corner
    cliff("cliff_c", 3, [(0.2, 0.7, 5.6, 5.2, 12.0), (-2.5, 0.2, 4.0, 4.4, 9.1), (2.7, 0.1, 3.8, 4.2, 7.3),
                         (-0.7, -1.9, 3.4, 2.8, 5.6), (1.9, -2.0, 2.8, 2.6, 3.1), (-3.1, -1.9, 2.4, 2.4, 1.9)], (4.0, 6.8, 9.6), dark=(1,), bed=(0.08, 0.0), keep=0.6)


def cliff_d():  # with a broad terrace
    cliff("cliff_d", 4, [(-2.9, 1.3, 4.9, 4.2, 9.6), (1.2, 1.5, 5.0, 4.0, 8.2), (4.2, 1.0, 3.6, 4.0, 6.3),
                         (0.7, -1.5, 6.0, 3.8, 4.1), (-3.5, -1.5, 3.4, 3.2, 5.3), (4.2, -1.7, 2.8, 2.8, 2.3), (-1.2, -3.2, 2.2, 1.8, 1.6)], (4.0, 7.0), dark=(2,), bed=(-0.04, 0.0))


# ------------------------------------------------------------------ sea and sky
def tufts(spots, seed=0, size=0.3, blades=6, material="leaf_prop"):
    """Chunky blades of grass that sway. spots = [(x, y, z)] or [(x, y, z, scale)]."""
    rng = random.Random(seed * 17 + 3)
    verts, faces, sway = [], [], []
    for spot in spots:
        x, y, z = spot[:3]
        k = size * (spot[3] if len(spot) > 3 else 1)
        for b in range(blades):
            a = 2 * math.pi * (b + rng.uniform(-0.3, 0.3)) / blades
            h = k * rng.uniform(0.7, 1.25)
            out = k * rng.uniform(0.25, 0.75)
            r = k * rng.uniform(0.10, 0.15)
            d, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
            root = Vector((x, y, z)) + d * k * 0.10
            base = len(verts)
            for t, wd in ((0.0, 1.0), (0.5, 0.85)):
                c = root + d * out * t * t + Vector((0, 0, h * t - 0.12 * k * (t == 0)))
                verts += [c + side * r * wd, c - side * r * wd, c + d * r * 0.55 * wd + Vector((0, 0, -0.2 * r))]
                sway += [t * 0.55] * 3
            verts.append(root + d * out + Vector((0, 0, h)))
            sway.append(1.0)
            for i in range(3):
                j = (i + 1) % 3
                faces += [(base + i, base + j, base + 3 + j, base + 3 + i), (base + 3 + i, base + 3 + j, base + 6)]
    ob = from_mesh("tuft", verts, faces, material)
    _fix_normals(ob)
    metric_uv(ob)
    ob.data.attributes["sway"].data.foreach_set("value", np.array(sway, dtype=np.float32))
    _face_attr(ob.data, "rnd", 0.0).data.foreach_set("value", np.repeat([rng.random() for _ in range(len(faces) // 6)], 6).astype(np.float32))
    return ob


def on_top(blankets, count, seed=0, margin=0.65):
    """Random points on the upper side of moss blankets, for tufts."""
    rng = random.Random(seed + 41)
    out = []
    for g in blankets:
        me = g.data
        flat = [p for p in me.polygons if p.normal.z > 0.86 and p.area > 0.02]
        if not flat:
            continue
        lo = min(v.co.z for v in me.vertices)
        for _ in range(max(1, int(round(count * sum(p.area for p in flat) ** 0.5)))):
            p = rng.choices(flat, [q.area for q in flat])[0]
            v = [me.vertices[i].co for i in p.vertices]
            k = [rng.random() + 0.25 for _ in v]
            c = sum((a * b for a, b in zip(v, k)), Vector()) / sum(k)
            out.append((c.x, c.y, c.z - 0.02, rng.uniform(0.75, 1.3)))
    return out


def sea_stack_a():  # narrow waist where the waves gnaw, broad shoulders
    cols = [(0.0, 0.0, 4.6, 4.4, 16.2), (-1.7, 0.5, 3.6, 3.8, 11.6), (1.8, -0.5, 3.4, 3.6, 8.6), (0.1, -1.9, 3.0, 2.4, 5.2), (0.7, 1.7, 3.6, 2.8, 12.6),
            (-1.9, -1.6, 2.2, 2.2, 3.0), (2.5, 1.3, 2.4, 2.4, 4.4)]
    st = crag(cols, (1.4, 5.2, 8.4, 12.2), 11, wet=2.6, bed=(0.09, 0.04), lean=(0.0, 0.06), keep=0.6, scatter=0.75, jit=11,
                  leans={0: (-0.075, -0.02), 1: (-0.05, 0.02), 4: (-0.06, 0.02)})
    rocks("sea_stack_a", st, 0.15, cell=2.2, rough=0.06, floor=-0.95, ao_dist=3.0, smooth=46, grass=(1.6, 1, 0.55), wild="cliff")


def sea_stack_b():  # broad twin tower
    cols = [(-1.6, 0.2, 5.2, 5.0, 14.4), (2.8, -0.2, 4.2, 4.4, 10.6), (-3.9, -0.7, 3.0, 3.4, 7.4), (0.7, -2.2, 3.6, 2.8, 5.8), (4.7, 0.7, 2.8, 3.2, 5.0),
            (0.4, 2.2, 4.0, 3.0, 8.6), (-2.4, -2.6, 2.6, 2.2, 3.4), (3.4, -2.4, 2.2, 2.0, 2.0)]
    st = crag(cols, (1.4, 4.4, 7.8, 10.8), 12, wet=2.6, bed=(-0.08, 0.03), lean=(-0.01, 0.07), keep=0.55, scatter=0.7, jit=11,
                  leans={0: (-0.04, 0.05)})
    rocks("sea_stack_b", st, 0.15, cell=2.6, rough=0.06, floor=-0.95, ao_dist=3.0, smooth=46, grass=(1.5, 2, 0.55), wild="cliff")


def sea_arch():  # 18 m wide, the opening is about 8.5 m wide and 9 m high
    rim = [(-4.1, -2.0), (-4.5, 4.2), (-3.4, 7.3), (-1.0, 9.0), (1.9, 8.8), (4.0, 6.8), (4.7, 3.8), (4.3, -2.0)]
    hole = []
    for (x0, z0), (x1, z1) in zip(rim, rim[1:]):
        n = np.array([-(z1 - z0), 0.0, x1 - x0])
        n /= np.linalg.norm(n)
        hole.append((n, float(n @ np.array([x0, 0, z0]))))
    cols = [(-7.1, 0.0, 4.4, 5.4, 11.4), (-4.2, 0.2, 4.6, 5.0, 13.0), (-0.9, 0.0, 4.8, 4.5, 13.8), (2.2, 0.1, 4.6, 4.4, 13.0), (5.1, 0.0, 4.2, 4.8, 11.3), (7.3, 0.1, 3.4, 4.6, 8.4),
            (-8.3, -1.4, 2.8, 3.2, 6.2), (-5.9, -2.3, 2.8, 2.2, 4.0), (8.2, -1.2, 2.4, 2.8, 4.4), (6.1, -2.2, 2.6, 2.0, 2.9), (-6.8, 2.3, 3.2, 2.4, 7.2), (6.7, 2.1, 3.0, 2.4, 5.4)]
    st = crag(cols, (1.4, 4.8, 8.3, 11.0), 113, wet=2.6, bed=(-0.05, 0.0), lean=(-0.01, 0.06), keep=0.55, scatter=0.5, jit=9, hole=hole, crown=1)
    rocks("sea_arch", st, 0.15, cell=2.9, rough=0.06, floor=-0.95, ao_dist=3.0, smooth=46, hole=hole, grass=(1.4, 3, 0.55), wild="cliff")


def flip(planes):
    """Turn a stone standing on z = 0 upside down, so it hangs from z = 0."""
    return [(np.array([n[0], n[1], -n[2]]), d) for n, d in planes]


def floating(name, seed, size, slabs, spikes, thick, drop, wave, w, cell):
    """slabs = [(x, y, width, depth, thickness)] make the flat top, spikes = [(x, y, width, depth, length)] hang below."""
    rng = random.Random(seed)
    st, gr = [], []
    lid = -thick * 1.35
    for i, (x, y, sx, sy, h) in enumerate(slabs):
        P = flip(block((x, y, 0), (sx, sy, h), rng, yaw=rng.uniform(-0.3, 0.3), sides=5, jit=10, lean=(0.10, 0.42), crown=0, chips=3, chip=0.08, corner=0.9, facet=0.6, tilt=0.05))
        P = shift(P, by=(0, 0, lid - 0.02 * i))
        st.append(chunk(P, w, "stone", seed=seed * 100 + i))
        gr.append(moss(P, thick, drop, wave=wave, seed=seed * 10 + i, dome=1.0))
    for i, (x, y, sx, sy, h) in enumerate(spikes):
        P = flip(block((x, y, 0), (sx, sy, h), rng, yaw=rng.uniform(-0.5, 0.5), sides=4, jit=12, lean=(0.10, 0.34), crown=2, chips=3, chip=0.12, corner=0.9, facet=0.7, steep=(20, 55)))
        P = shift(P, by=(0, 0, lid - size * 0.05))
        lv = -h * rng.uniform(0.42, 0.62)
        if h > size * 0.4:  # a worn band half way down
            top, low = cut(P, (0, 0, -1), (x, y, lv)), squeeze(cut(P, (0, 0, 1), (x, y, lv)), 0.93, (x, y))
            st += [chunk(top, w, "stone", seed=seed * 100 + 20 + i), chunk(low, w, "stone_dark" if i % 2 == 0 else "stone", seed=seed * 100 + 40 + i)]
        else:
            st.append(chunk(P, w, "stone_dark" if i % 3 == 1 else "stone", seed=seed * 100 + 20 + i))
    rocks(name, st, w, gr, cell=cell, rough=w * 0.35, smooth=46, ao_dist=size * 0.3, ground=False, views=[(-32, 16), (0, 2), (90, 4), (148, 30)],
          grass=(1.7, seed, 0.22 + size * 0.03))


def floating_rock_a():
    floating("floating_rock_a", 7, 3.0, [(0, 0, 3.0, 2.7, 0.75), (0.75, -0.5, 1.7, 1.6, 0.62)], [(0.0, 0.05, 2.0, 1.9, 2.5), (0.72, -0.25, 1.2, 1.2, 1.6), (-0.72, 0.2, 1.1, 1.2, 1.35)],
             0.10, (0.05, 0.6), 0.75, 0.08, 1.1)


def floating_rock_b():
    floating("floating_rock_b", 8, 6.0, [(-0.4, 0, 5.0, 4.8, 1.25), (1.7, -0.4, 2.8, 3.4, 1.0)], [(-0.4, 0.1, 3.6, 3.4, 5.0), (1.4, -0.5, 2.3, 2.3, 3.4), (-1.7, -0.3, 1.9, 2.2, 2.6), (0.3, 1.4, 2.0, 1.7, 2.9)],
             0.15, (0.08, 1.0), 1.1, 0.11, 1.6)


def floating_rock_c():
    floating("floating_rock_c", 9, 9.0, [(-1.0, 0, 6.8, 6.6, 1.7), (2.6, 0.5, 4.2, 5.2, 1.4), (0.2, -2.2, 4.8, 3.0, 1.2)],
             [(-0.6, 0.3, 4.9, 4.6, 7.2), (2.3, 0.4, 3.2, 3.2, 5.0), (-2.6, -0.4, 2.7, 3.0, 3.9), (0.6, -2.0, 3.0, 2.2, 3.4), (0.4, 2.1, 2.8, 2.2, 4.3)],
             0.2, (0.1, 1.5), 1.5, 0.14, 2.1)


def pebble_cluster():
    rng = random.Random(14)
    parts = []
    for i, (x, y, r, m) in enumerate([(0, 0.02, 0.26, "stone"), (0.33, -0.10, 0.20, "stone_dark"), (-0.32, -0.10, 0.19, "stone"), (0.04, -0.33, 0.16, "cobble"), (-0.20, 0.30, 0.16, "stone_dark"),
                                      (0.27, 0.27, 0.14, "cobble"), (-0.50, 0.14, 0.10, "cobble"), (0.55, 0.12, 0.09, "stone"), (-0.18, -0.40, 0.09, "stone_dark"), (0.27, -0.42, 0.10, "stone")]):
        P = shift(nugget((x, y, r * 0.42), (r * 2.2, r * 1.8, r * 1.35), rng), rot=(rng.uniform(-0.2, 0.2), rng.uniform(-0.2, 0.2), rng.uniform(0, 3)), about=(x, y, r * 0.42))
        parts.append(chunk(P, r * 0.24, m, seed=60 + i, wear=0.7))
    finish("pebble_cluster", G, parts, smooth=62, ao_dist=0.4)


def stepping_stone():  # worn by feet: a shallow dip on top, one corner cracked off and sunk a little
    rng = random.Random(18)
    P = block((0, 0, -0.22), (1.05, 0.92, 0.34), rng, yaw=0.3, sides=6, jit=12, lean=(0.02, 0.22), crown=0, chips=4, chip=0.07, corner=0.7, tilt=0.02)
    n, p = np.array([0.86, -0.50, 0.06]), np.array([0.27, -0.12, 0.0])
    a = chunk(cut(P, n, p), 0.045, seed=80)
    b = chunk(shift(cut(P, -n, p), by=(0.004, -0.004, -0.028), rot=(0.02, 0.035, 0.0), about=(0.3, -0.1, -0.2)), 0.040, seed=81)
    finish("stepping_stone", G, [fuse([a, b], 0.03, 0.4, 0.012)], smooth=50, ao_dist=0.6)


# ------------------------------------------------------------------ organic helpers
def loft(rings, material, caps=(True, True), closed=True, flip=False):
    """Skin over a list of point rings. U runs along the rings' direction of travel (the grain), V runs round them."""
    n = len(rings[0])
    R = [[Vector(p) for p in r] for r in rings]
    along = [0.0]
    for a, b in zip(R, R[1:]):
        along.append(along[-1] + sum((q - p).length for p, q in zip(a, b)) / n)
    turn = max(sum((r[(i + 1) % n] - r[i]).length for i in range(n if closed else n - 1)) for r in R) / n
    verts = [p for r in R for p in r]
    faces, uvs = [], []
    for j in range(len(R) - 1):
        for i in range(n if closed else n - 1):
            k = (i + 1) % n
            faces.append((j * n + i, j * n + k, (j + 1) * n + k, (j + 1) * n + i))
            uvs += [(along[j], i * turn), (along[j], (i + 1) * turn), (along[j + 1], (i + 1) * turn), (along[j + 1], i * turn)]
    for on, j in zip(caps, (0, len(R) - 1)):
        if on:
            ids = [j * n + i for i in range(n)]
            faces.append(tuple(ids if j else reversed(ids)))
            uvs += [(verts[i].x, verts[i].y) for i in faces[-1]]
    ob = from_mesh("loft", verts, faces, material, uvs)
    if caps[0] and caps[1]:
        _fix_normals(ob)
    elif flip:
        ob.data.flip_normals()
    return ob


def frame(points):
    """Tangent and two side vectors for every point of a path, without twist."""
    pts = [Vector(p) for p in points]
    n = len(pts)
    T = [(pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(n)]
    up = Vector((0, 0, 1)) if abs(T[0].z) < 0.9 else Vector((0, 1, 0))
    u = T[0].cross(up).normalized()
    out = []
    for i in range(n):
        if i:
            u = (T[i - 1].rotation_difference(T[i]) @ u).normalized()
        out.append((pts[i], T[i], u, T[i].cross(u).normalized()))
    return out


def spline(points, steps):
    """Smooth path through control points (x, y, z[, extra...])."""
    P = [np.array(p, float) for p in points]
    P = [2 * P[0] - P[1]] + P + [2 * P[-1] - P[-2]]
    out = []
    for i in range(1, len(P) - 2):
        a, b, c, d = P[i - 1:i + 3]
        for k in range(steps):
            t = k / steps
            out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    out.append(P[-2])
    return out


def ball(r, at=(0, 0, 0), scale=(1, 1, 1), material="stone", sub=2, lump=0.0, freq=2.0, seed=0, rot=(0, 0, 0)):
    """Lumpy ball for fruit, snow, dough."""
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1.0)
    off = Vector((seed * 7.3, seed * 3.1, seed * 5.7))
    for v in bm.verts:
        v.co = Vector([a * b * r for a, b in zip(v.co * (1 + lump * noise.noise(v.co * freq + off)), scale)])
    me = bpy.data.meshes.new("ball")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("ball", me)
    bpy.context.collection.objects.link(ob)
    _tag(ob, material)
    metric_uv(ob)
    ob.matrix_world = Matrix.Translation(Vector(at)) @ Euler(rot).to_matrix().to_4x4()
    return ob


def coat(ob, weight, thick=0.05, material="moss", sub=0, seed=0):
    """Moss that grows on any mesh: weight(point, normal) -> about -1..1, positive where it grows. It is clipped along the
    smooth line where the weight is zero, and that rim dives under the skin of the host, so it never looks like stairs."""
    src = apply(ob)
    bm = bmesh.new()
    bm.from_mesh(src.data)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    if sub:
        bmesh.ops.subdivide_edges(bm, edges=bm.edges, cuts=sub, use_grid_fill=True)
        bmesh.ops.triangulate(bm, faces=bm.faces)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-4)
    bm.normal_update()
    bm.verts.index_update()
    off = Vector((seed * 3.7, seed * 9.1, seed * 1.3))
    P, M = [v.co.copy() for v in bm.verts], [v.normal.copy() for v in bm.verts]
    W = [min(weight(p, m), -0.12) if v.is_boundary else weight(p, m) for v, p, m in zip(bm.verts, P, M)]  # it stops short of a sawn end
    verts, index, faces = [], {}, []

    def corner(i):
        if i not in index:
            lift = thick * (0.45 + 0.55 * min(1.0, W[i] * 2.5) ** 0.5) * (1 + 0.45 * noise.noise(P[i] * 3 / max(thick * 12, 0.3) + off))
            index[i] = len(verts)
            verts.append(P[i] + M[i] * lift)
        return index[i]

    def crossing(i, j):
        key = (min(i, j), max(i, j))
        if key not in index:
            f = min(0.92, max(0.08, W[key[0]] / (W[key[0]] - W[key[1]])))
            index[key] = len(verts)
            verts.append(P[key[0]].lerp(P[key[1]], f) - M[key[0]].lerp(M[key[1]], f).normalized() * thick * 0.30)
        return index[key]

    for f in bm.faces:
        ids = [v.index for v in f.verts]
        poly = []
        for i, j in zip(ids, ids[1:] + ids[:1]):
            if W[i] > 0:
                poly.append(corner(i))
            if (W[i] > 0) != (W[j] > 0):
                poly.append(crossing(i, j))
        if len(poly) >= 3:
            faces.append(poly)
    bm.free()
    n = from_mesh("coat", verts, faces, material)
    metric_uv(n)
    n["convex_edge"] = True
    return n


def gnarl(theta, z, ridges, seed=0, depth=1.0, twist=0.0):
    """Bark relief: chunky ridges that wander and fork a little. Returns about -1..1."""
    t = theta + twist * z
    a = math.sin(t * ridges + 1.7 * noise.noise(Vector((math.cos(t) * 1.3, math.sin(t) * 1.3, z * 0.7 + seed))))
    return depth * (0.75 * a + 0.5 * noise.noise(Vector((math.cos(t) * 2.6, math.sin(t) * 2.6, z * 1.1 + seed * 3.3))))


# ------------------------------------------------------------------ mushrooms
CAP = [(0, 1.0), (0.36, 0.95), (0.68, 0.72), (0.92, 0.34), (1.0, 0.05), (0.90, -0.10)]


def shroom_cap(at, R, H, material="mushroom_cap", under="mushroom_stem", spots=0, seed=0, tilt=(0, 0), sides=14, gills=9, profile=CAP, droop=0.06, spot=0.16,
               spot_mat="mushroom_spot", spot_sides=7, comb=((0.72, 0.02, 1.0, 0.0), (0.17, 0.12, 0.5, 0.0)), ragged=0.22):
    """A domed cap with pleated gills and raised spots, hinged at `at` (the top of the stem). comb: the rows of the gills inward from the rim:
    how far out (the first in parts of the rim), how high, how deep the pleats, how dark it is between them."""
    rng = random.Random(seed * 101 + 7)
    off = rng.random() * 40

    def dome(a, r, z):
        k = 1 + 0.10 * noise.noise(Vector((math.cos(a) * 1.2, math.sin(a) * 1.2, off)))
        return Vector((math.cos(a) * r * k, math.sin(a) * r * k, z + droop * R * noise.noise(Vector((math.cos(a) * 1.1, math.sin(a) * 1.1, off + 9))) * (r / R) ** 2 * 2))

    verts, faces = [Vector((0, 0, H))], []
    for r, z in profile[1:]:
        verts += [dome(2 * math.pi * i / sides, r * R, z * H) for i in range(sides)]
    for i in range(sides):
        j = (i + 1) % sides
        faces.append((0, 1 + i, 1 + j))
        for k in range(len(profile) - 2):
            a = 1 + k * sides
            faces.append((a + i, a + sides + i, a + sides + j, a + j))
    top = from_mesh("cap", verts, faces, material)
    metric_uv(top)
    parts = [top]
    if gills:  # the pleats share the rim of the cap, so there is no gap to see through
        m = gills * 2
        rim, mid = profile[-1], profile[-2]
        verts, faces, dark = [], [], []
        for r, z, amp, dusk in [(rim[0] * 0.98 + mid[0] * 0.02, rim[1] * H + 0.012 * R, 0.0, 0.0)] + [(f * (rim[0] if k == 0 else 1.0), z * H, amp, dusk) for k, (f, z, amp, dusk) in enumerate(comb)]:
            for i in range(m):
                verts.append(dome(2 * math.pi * i / m, r * R, z + (0.05 * R * amp if i % 2 else -0.02 * R * amp)))
                dark.append(dusk if i % 2 else dusk * 0.2)
        for k in range(len(comb)):
            for i in range(m):
                j = (i + 1) % m
                faces.append((k * m + j, (k + 1) * m + j, (k + 1) * m + i, k * m + i))
    else:
        rim = profile[-1]
        verts = [Vector((0, 0, 0.10 * H))] + [dome(2 * math.pi * i / sides, rim[0] * R, rim[1] * H) for i in range(sides)]
        faces = [(0, 1 + (i + 1) % sides, 1 + i) for i in range(sides)]
    parts.append(metric_uv(from_mesh("gills", verts, faces, under)))
    if gills and max(dark) > 0:
        parts[-1].data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array(dark, dtype=np.float32))
    # spots sit in the middle of facets, never over a corner, so baked shade stays clean
    taken = set()
    for i in range(spots):
        r = 0.88 * math.sqrt((i + 0.55) / spots)
        ring = max(2, next(k for k in range(1, len(profile)) if profile[k][0] >= r))
        (r0, z0), (r1, z1) = profile[ring - 1], profile[ring]
        r = r0 + (r1 - r0) * rng.uniform(0.40, 0.55)
        want = int(i * 2.39996 / (2 * math.pi) * sides) % sides
        while (ring, want) in taken or (ring, (want + 1) % sides) in taken:
            want = (want + 1) % sides
            if len([t for t in taken if t[0] == ring]) * 2 >= sides:
                break
        taken.add((ring, want))
        a = 2 * math.pi * (want + 0.5) / sides
        z = z0 + (z1 - z0) * (r - r0) / (r1 - r0)
        flat = math.cos(math.pi / sides)
        n = Vector((-(z1 - z0) * H * math.cos(a), -(z1 - z0) * H * math.sin(a), (r1 - r0) * R)).normalized()
        size = min(R * spot * rng.uniform(0.7, 1.25) * (1.15 - 0.4 * r), 2.2 * math.pi * r * R / sides)
        q = lathe([(0, 0.36), (0.72, 0.22), (1.0, -0.12)], spot_sides, spot_mat, wobble=ragged)
        q.data.transform(Matrix.Diagonal((size, size * rng.uniform(0.75, 1.0), size, 1)))
        q.matrix_world = Matrix.Translation(dome(a, r * R * flat, z * H)) @ Vector((0, 0, 1)).rotation_difference(n).to_matrix().to_4x4() @ Matrix.Rotation(rng.random() * 6, 4, "Z")
        parts.append(q)
    M = Matrix.Translation(Vector(at)) @ Euler((tilt[0], tilt[1], rng.random() * 6)).to_matrix().to_4x4()
    for q in parts:
        q.matrix_world = M @ q.matrix_world
        apply(q)
    return parts


def shroom_stem(base, top, r, seed=0, material="mushroom_stem", bulb=1.6, skirt=0.0, sides=8, sink=0.03):
    """A plump, slightly bent stem with a swollen foot and an optional torn skirt. Points are (x, y, z)."""
    rng = random.Random(seed * 53 + 11)
    a, b = Vector(base), Vector(top)
    h = (b - a).length
    side = Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), 0)) * h * 0.07
    pts, rad = [], []
    for t, k in ((-sink / h, 0.95), (0.09, bulb), (0.30, bulb * 0.74), (0.62, 0.96), (1.04, 1.05)):
        pts.append(a.lerp(b, t) + side * math.sin(math.pi * max(0, min(1, t))))
        rad.append(r * k)
    parts = [tube(pts, rad, sides, material)]
    if skirt:
        c = a.lerp(b, 0.70) + side * math.sin(math.pi * 0.7)
        n = 10
        rows = []
        for k, (rr, z) in enumerate(((0.92, 0.12), (1.40, -0.02), (1.95, -0.50), (0.98, -0.16))):
            rows.append([c + Vector((math.cos(2 * math.pi * i / n) * rr * r, math.sin(2 * math.pi * i / n) * rr * r, (z + (0.18 * (-1) ** i if k == 2 else 0)) * r * skirt)) for i in range(n)])
        parts.append(loft(rows, material, caps=(False, False)))
    return parts


def mushroom_a():  # red toadstools
    parts = shroom_stem((0, 0, 0), (0.03, 0.02, 0.33), 0.055, 1, skirt=1.0) + shroom_cap((0.03, 0.02, 0.32), 0.21, 0.19, spots=8, seed=1, tilt=(0.08, 0.10), sides=16, gills=10)
    parts += shroom_stem((-0.20, -0.07, 0), (-0.24, -0.09, 0.19), 0.042, 2, skirt=0.8) + shroom_cap((-0.24, -0.09, 0.185), 0.135, 0.14, spots=6, seed=2, tilt=(0.10, -0.22), sides=13, gills=8)
    parts += shroom_stem((0.17, -0.15, 0), (0.18, -0.17, 0.10), 0.036, 3, sides=7) + shroom_cap((0.18, -0.17, 0.095), 0.075, 0.105, spots=4, seed=3, sides=11, gills=0, spot=0.2, spot_sides=6)
    finish("mushroom_a", G, parts, smooth=60, ao_dist=0.35)


BUTTON = [(0, 1.0), (0.46, 0.90), (0.84, 0.54), (1.0, 0.08), (0.86, -0.14)]
BELL = [(0, 1.0), (0.24, 0.93), (0.52, 0.58), (0.78, 0.22), (1.0, 0.0), (0.86, -0.04)]


def mushroom_b():  # a crowded bunch of brown buttons
    parts = []
    for i, (x, y, h, R) in enumerate([(0, 0.02, 0.28, 0.130), (-0.12, -0.05, 0.19, 0.108), (0.13, -0.03, 0.22, 0.112), (0.02, -0.14, 0.13, 0.098), (-0.06, 0.14, 0.17, 0.09),
                                      (0.18, 0.10, 0.12, 0.075), (-0.20, 0.06, 0.09, 0.07), (0.17, -0.16, 0.06, 0.06)]):
        top = (x * 1.35, y * 1.35, h)
        parts += shroom_stem((x * 0.8, y * 0.8, 0), top, R * 0.36, 10 + i, bulb=1.25, sides=6)
        parts += shroom_cap((top[0], top[1], h * 0.97), R, R * 0.80, "clay" if i % 3 else "wood", seed=20 + i, tilt=(-y * 1.3, x * 1.3), sides=11 if i < 4 else 9, gills=7 if i < 3 else 0, profile=BUTTON)
    finish("mushroom_b", G, parts, smooth=60, ao_dist=0.3)


def mushroom_c():  # tall parasols with freckles
    parts = []
    for i, (x, y, h, R, tx, ty) in enumerate([(0, 0, 0.50, 0.165, 0.05, 0.08), (-0.18, -0.06, 0.35, 0.135, 0.12, -0.16), (0.17, -0.08, 0.28, 0.12, 0.14, 0.18), (-0.03, -0.18, 0.16, 0.08, 0.2, -0.05)]):
        parts += shroom_stem((x * 0.7, y * 0.7, 0), (x, y, h), R * 0.23, 30 + i, bulb=1.5, skirt=0.9 if i < 2 else 0, sides=7)
        parts += shroom_cap((x, y, h * 0.985), R, R * 1.1, "mushroom_stem", "petal_white", spots=(6, 5, 5, 3)[i], seed=40 + i, tilt=(tx, ty), sides=13 if i < 3 else 10, gills=8 if i < 3 else 0,
                            profile=BELL, spot=0.15, droop=0.03, spot_mat="clay", spot_sides=6)
        parts.append(ball(R * 0.17, (0, 0, 0), (1, 1, 0.6), "clay", 1))
        parts[-1].matrix_world = Matrix.Translation((x, y, h * 0.985)) @ Euler((tx, ty, 0)).to_matrix().to_4x4() @ Matrix.Translation((0, 0, R * 1.1))
    finish("mushroom_c", G, parts, smooth=60, ao_dist=0.3)


def mushroom_bounce():
    """Giant toadstool, the cap is its own object so it can squash under a landing. It stands sunk into the ground (GiantTree.cs), so that one can hop onto
    it: what is below 0.5 m is never seen. Hence the stout stem that is widest there, the frill round its neck and the gills under the thin rim."""
    top = 0.95
    n = 30
    rings, dark = [], []
    for x, y, z, r in ((0.03, -0.03, -0.12, 0.78), (0.05, -0.03, 0.38, 0.98), (0.05, -0.02, 0.56, 1.04), (0.03, 0.0, 0.70, 0.96), (0.01, 0.01, 0.83, 0.80), (0.0, 0.0, 0.93, 0.68), (0, 0, 1.10, 0.66)):
        row = []
        for i in range(n):
            a = 2 * math.pi * i / n
            k = r * (1 + 0.06 * gnarl(a, z, 6, 3) - (0.045 if i % 3 == 0 else 0.0))
            row.append((x + math.cos(a) * k, y + math.sin(a) * k, z))
            dark.append(0.60 if i % 3 == 0 else 0.0)                       # it splits lengthwise, like old stems do
        rings.append(row)
    q = loft(rings, "mushroom_stem")
    q.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array((dark + [0.0] * len(q.data.vertices))[:len(q.data.vertices)], dtype=np.float32))
    parts = [q]
    n = 40
    rows = []
    for k, (rr, z) in enumerate(((0.69, 0.895), (0.85, 0.862), (0.985, 0.760), (0.955, 0.725), (0.76, 0.805))):  # a torn frill round the neck, ten scallops
        fold = [1 + 0.02 * math.sin(i * 0.7) + (0.040 * (-1) ** i if k in (1, 2, 3) else 0) for i in range(n)]
        rows.append([(math.cos(2 * math.pi * i / n) * rr * fold[i], math.sin(2 * math.pi * i / n) * rr * fold[i],
                      z + ((0.050 if i % 4 == 0 else 0.010 if i % 2 else -0.030) + 0.018 * math.sin(i * 1.3) if k in (2, 3) else 0)) for i in range(n)])
    parts.append(loft(rows, "mushroom_stem", caps=(False, False)))
    cap = shroom_cap((0, 0, top), 1.5, 0.75, spots=13, seed=5, sides=28, gills=34, spot=0.15, spot_sides=12, ragged=0.10, droop=0.05,
                     profile=[(0, 1.0), (0.24, 0.97), (0.49, 0.86), (0.72, 0.65), (0.89, 0.37), (0.98, 0.12), (1.0, -0.02), (0.985, -0.070), (0.950, -0.075)],
                     comb=((0.93, 0.010, 0.55, 0.30), (0.68, 0.075, 1.0, 0.60), (0.40, 0.130, 0.7, 0.75)))
    for q in parts + cap[1:2]:                                                 # light comes through the cap: what is under it is pale, not grey
        q.data.attributes.new("lift", "FLOAT", "POINT").data.foreach_set("value", np.full(len(q.data.vertices), 0.45, dtype=np.float32))
    for i, (a, d, h, r) in enumerate([(-0.75, 1.22, 0.80, 0.15), (-1.05, 1.02, 0.70, 0.10), (2.85, 1.20, 0.76, 0.13)]):  # children, half under the rim
        x, y = math.cos(a) * d, math.sin(a) * d
        parts += shroom_stem((x * 0.97, y * 0.97, 0.36), (x, y, h - r * 0.8), r * 0.34, 60 + i, sides=7)
        parts += shroom_cap((x, y, h - r * 0.85), r, r * 0.95, spots=(6, 4, 5)[i], seed=60 + i, tilt=(-y * 0.25, x * 0.25), sides=12, gills=0, spot_sides=6)
    parts.append(tufts([(math.cos(a) * d, math.sin(a) * d, 0.50, k) for a, d, k in ((0.35, 1.10, 1.0), (1.9, 1.14, 1.2), (3.7, 1.08, 0.9), (4.6, 1.12, 1.1))], 5, 0.26))
    finish("mushroom_bounce", G, parts, children={"cap": dict(parts=cap, pivot=(0, 0, top), behind=parts[:1])}, smooth=55, ao_dist=0.55, rays=48)


# ------------------------------------------------------------------ crystals
def crystal(at, r, h, lean=(0, 0), seed=0, tip=0.34, sides=6):
    rng = random.Random(seed * 13 + 1)
    P = [((0, 0, -1), 0.05 + h * 0.02)]
    spin = rng.uniform(0, 6.28)
    ax, ay = rng.uniform(-0.25, 0.25) * r, rng.uniform(-0.25, 0.25) * r
    for k in range(sides):
        a = spin + 2 * math.pi * k / sides + rng.uniform(-0.10, 0.10)
        d = r * rng.uniform(0.80, 1.02)
        n = np.array([math.cos(a), math.sin(a), -0.05])
        P.append((n, d))
        e = np.array([math.cos(a), math.sin(a), r / (h * tip) * rng.uniform(0.85, 1.25)])
        P.append((e, float(e @ np.array([ax, ay, h]))))
    P = shift(P, rot=(lean[0], lean[1], 0))
    P = shift(P, by=at)
    q = chunk(P, r * 0.15, "crystal", seed=seed, min_face=0.004)
    # Light falls into every side differently, the foot is dark, the tip clear: without that all sides are one flat blue.
    me, up = q.data, Vector((0, 0, 1))
    up.rotate(Euler((lean[0], lean[1], 0)))
    dice = random.Random(seed * 31 + 5)
    tones = [0.02, 0.50, 0.18, 0.62, 0.08, 0.40, 0.26, 0.55]
    start = dice.randrange(8)
    largest, tone = {}, {}
    for f in sorted(me.polygons, key=lambda f: -f.area):
        for i in f.vertices:
            largest.setdefault(i, f.index)
    for i, k in enumerate(sorted(set(largest.values()), key=lambda k: (me.polygons[k].normal.dot(up) > 0.25, math.atan2(me.polygons[k].normal.y, me.polygons[k].normal.x)))):
        tone[k] = tones[(start + i) % 8] * (0.62 if me.polygons[k].normal.dot(up) > 0.25 else 1.0) * dice.uniform(0.85, 1.15)
    dusk = []
    for v in me.vertices:
        t = max(0.0, min(1.0, (v.co - Vector(at)).dot(up) / h))
        foot = 0.88 * max(0.0, 1 - t / 0.78) ** 1.15
        dusk.append(1 - (1 - tone[largest[v.index]]) * (1 - foot))
    me.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array(dusk, dtype=np.float32))
    mine = [1.0 - 1.3 * tone[f.index] if f.index in tone else 0.95 for f in me.polygons]
    _face_attr(me, "rnd", 0.5).data.foreach_set("value", np.array(mine, dtype=np.float32))
    return q


def crystals(name, spec, stones, w, little=()):
    """spec = [(x, y, radius, height, lean outwards)], stones = [(x, y, sx, sy, sz, slot)], little = young ones that grow out of the stones, like spec"""
    rng = random.Random(len(name) + len(spec) * 7 + ord(name[-1]))
    parts = []
    for i, (x, y, r, h, out) in enumerate(spec):
        d = math.hypot(x, y) or 1
        parts.append(crystal((x, y, 0.02), r, h, (-y / d * out, x / d * out), seed=i * 3 + ord(name[-1])))
    base = [chunk(block((x, y, -0.10 * sz - 0.03), (sx, sy, sz), rng, sides=5, lean=(0.05, 0.45), crown=2, chips=4), w, m, seed=300 + i) for i, (x, y, sx, sy, sz, m) in enumerate(stones)]
    rock = fuse(base, w)
    tree = tree_of([rock])
    for i, (x, y, r, h, out) in enumerate(little):
        d = math.hypot(x, y) or 1
        hit = tree.ray_cast(Vector((x, y, 9)), Vector((0, 0, -1)))[0]
        parts.append(crystal((x, y, (hit.z if hit else 0.02) - 0.25 * h), r, h * 1.25, (-y / d * out, x / d * out), seed=200 + i * 7 + ord(name[-1]), tip=0.42, sides=5))
    finish(name, G, parts + [rock], smooth=30, ao_dist=max(0.4, w * 14))


def crystal_a():
    crystals("crystal_a", [(0.0, 0.02, 0.085, 0.60, 0.10), (0.13, -0.05, 0.065, 0.42, 0.42), (-0.12, -0.05, 0.07, 0.36, 0.48), (0.05, 0.13, 0.055, 0.32, 0.55), (-0.02, -0.15, 0.05, 0.24, 0.60)],
             [(0, 0, 0.52, 0.46, 0.20, "stone_dark"), (0.24, -0.12, 0.26, 0.22, 0.15, "stone"), (-0.24, 0.08, 0.24, 0.24, 0.16, "stone_dark"), (-0.14, -0.22, 0.20, 0.16, 0.10, "stone")], 0.022,
             [(0.12, -0.19, 0.026, 0.13, 0.35), (0.20, 0.10, 0.030, 0.16, 0.45), (-0.10, -0.19, 0.022, 0.10, 0.5), (-0.20, 0.03, 0.028, 0.15, 0.55)])


def crystal_b():
    crystals("crystal_b", [(0.04, 0.05, 0.16, 1.25, -0.10), (0.26, -0.06, 0.12, 0.84, 0.36), (-0.22, -0.04, 0.13, 0.92, 0.30), (0.02, 0.26, 0.10, 0.62, 0.48), (-0.04, -0.27, 0.105, 0.52, 0.52), (0.36, 0.14, 0.08, 0.40, 0.62), (-0.36, 0.10, 0.075, 0.38, 0.62)],
             [(0, 0, 1.02, 0.94, 0.34, "stone_dark"), (0.48, -0.22, 0.46, 0.40, 0.28, "stone"), (-0.46, 0.20, 0.46, 0.44, 0.30, "stone_dark"), (-0.32, -0.42, 0.38, 0.32, 0.20, "stone"), (0.30, 0.46, 0.36, 0.30, 0.22, "stone")], 0.035,
             [(0.22, -0.34, 0.048, 0.25, 0.35), (0.40, -0.10, 0.036, 0.18, 0.50), (-0.24, -0.36, 0.042, 0.20, 0.45), (-0.42, -0.10, 0.050, 0.27, 0.40), (0.22, 0.38, 0.040, 0.22, 0.4)])


def crystal_c():
    crystals("crystal_c", [(0.0, 0.08, 0.27, 2.25, 0.08), (0.40, 0.0, 0.21, 1.62, 0.24), (-0.38, 0.0, 0.20, 1.44, 0.28), (0.12, -0.42, 0.18, 1.08, 0.40), (-0.10, 0.46, 0.17, 1.20, 0.34), (0.66, -0.20, 0.13, 0.80, 0.52),
                           (-0.62, -0.24, 0.14, 0.86, 0.50), (-0.24, -0.56, 0.11, 0.56, 0.58), (0.52, 0.40, 0.12, 0.70, 0.52)],
             [(0, 0, 1.75, 1.60, 0.52, "stone_dark"), (0.85, -0.34, 0.80, 0.70, 0.46, "stone"), (-0.82, 0.30, 0.82, 0.74, 0.50, "stone_dark"), (-0.55, -0.74, 0.66, 0.52, 0.32, "stone"), (0.52, 0.78, 0.62, 0.54, 0.36, "stone"), (0.34, -0.92, 0.42, 0.34, 0.20, "stone_dark")], 0.055,
             [(0.36, -0.66, 0.080, 0.44, 0.30), (0.52, -0.52, 0.056, 0.27, 0.45), (-0.46, -0.58, 0.070, 0.36, 0.40), (-0.02, -0.78, 0.060, 0.28, 0.45), (0.86, 0.10, 0.075, 0.38, 0.42), (-0.86, 0.12, 0.070, 0.36, 0.45), (-0.44, 0.62, 0.075, 0.40, 0.35)])


# ------------------------------------------------------------------ beach and pond
def paint(ob, material, test):
    """Give some faces another slot. test(face centre, index) -> bool."""
    me = ob.data
    me.materials.append(mat(material))
    k = len(me.materials) - 1
    for p in me.polygons:
        if test(p.center, p.index):
            p.material_index = k
    return ob


LOW = [(-32, 34), (0, 14), (90, 14), (148, 55)]  # preview angles for flat little things


def shell_a():  # scallop lying dome up
    ribs, rows = 8, [0.0, 0.20, 0.44, 0.67, 0.87, 1.0]
    cols = ribs * 2 + 1
    R, H = 0.150, 0.066

    def at(i, t, lift):
        f = i / (cols - 1)
        a = math.radians(-78 + 156 * f)
        rib = 1 if i % 2 else -1
        r = R * (0.10 + 0.90 * t) * (1 + (0.035 * rib if t > 0.95 else 0)) * (1 - 0.13 * abs(2 * f - 1) ** 3)
        z = H * max(0, 1 - ((t - 0.44) / (0.47 if t < 0.44 else 0.58)) ** 2) ** 0.62 * math.cos(math.radians(78) * (2 * f - 1) * 0.92) ** 0.55 + rib * 0.0032 * min(1, t * 1.6)
        return Vector((math.sin(a) * r, -math.cos(a) * r + 0.06, max(z, 0.003) + lift))

    verts = [at(i, t, 0.0) for t in rows for i in range(cols)] + [at(i, t, -0.011) for t in rows for i in range(cols)]
    faces = []
    base = len(rows) * cols
    for j in range(len(rows) - 1):
        for i in range(cols - 1):
            q = (j * cols + i, (j + 1) * cols + i, (j + 1) * cols + i + 1, j * cols + i + 1)
            faces += [q, tuple(base + k for k in reversed(q))]
    edge = [i for i in range(cols)] + [j * cols + cols - 1 for j in range(1, len(rows))] + [(len(rows) - 1) * cols + i for i in range(cols - 2, -1, -1)] + [j * cols for j in range(len(rows) - 2, 0, -1)]
    faces += [(a, b, base + b, base + a) for a, b in zip(edge, edge[1:] + edge[:1])]
    fan = from_mesh("fan", verts, faces, "shell")
    _fix_normals(fan)
    metric_uv(fan)
    fan["convex_edge"] = True
    ring = (cols - 1) * 2
    paint(fan, "petal_pink", lambda c, i: i < (len(rows) - 1) * ring and (i // ring) in (1, 3))
    ears = prism([(-0.046, -0.014), (-0.052, 0.020), (0.052, 0.020), (0.046, -0.014)], 0.016, (0, 0.052, 0.010), (math.radians(-86), 0, 0), "shell", 0.005)
    knob = ball(0.020, (0, 0.050, 0.020), (1.35, 1.15, 0.95), "shell", 1)
    parts = [fan, ears, knob]
    for q in parts:
        move(q, by=(0, 0.01, 0.006), rot=(math.radians(3), math.radians(4), 0.3), about=(0, 0, 0))
    finish("shell_a", G, parts, smooth=58, ao_dist=0.12, views=LOW)


def shell_b():  # spiral whelk lying on its side
    sides, turns, steps = 9, 3.4, 34
    grow = 2.0
    rings = []
    for k in range(steps + 1):
        t = turns * (1 - k / steps)  # turns still to go
        th = -2 * math.pi * t
        s = grow ** -t
        lip = max(0, 1 - t / 0.13)
        out = Vector((math.cos(th), math.sin(th), 0))
        c = out * 0.054 * s + Vector((0, 0, 0.175 * s))
        rx, rz = 0.056 * s * (1 + 0.16 * lip), 0.074 * s * (1 + 0.20 * lip)
        ring = []
        for i in range(sides):
            a = 2 * math.pi * i / sides
            knob = 1 + (0.16 if (k % 4 == 0 and 0.6 < a < 1.6) else 0)
            ring.append(c + out * math.cos(a) * rx * knob + Vector((0, 0, math.sin(a) * rz * knob - 0.04 * s)))
        rings.append(ring)
    body = loft(rings, "shell", caps=(True, False))
    _fix_normals(body)
    paint(body, "clay", lambda c, i: i < sides * steps and (i // sides) % 4 == 1)
    last = rings[-1]
    m = sum((Vector(p) for p in last), Vector()) / sides
    inner = [[m + (p - m) * k - Vector((0, 1, 0)) * d for p in last] for k, d in ((1.0, 0.0), (0.82, 0.002), (0.62, 0.022), (0.30, 0.04))]
    mouth = loft(inner, "petal_pink", caps=(False, True))
    parts = [body, mouth]
    for q in parts:
        q.matrix_world = Matrix.Translation((0.0, 0.10, 0.066)) @ Euler((math.radians(98), math.radians(-4), math.radians(-28)), "XYZ").to_matrix().to_4x4()
        apply(q)
    finish("shell_b", G, parts, smooth=50, ao_dist=0.12, views=LOW)


def starfish():
    arms, per = 5, 8
    sides = arms * per
    rng = random.Random(6)
    long = [rng.uniform(0.92, 1.08) for _ in range(arms)]

    def at(i, t):
        a = 2 * math.pi * i / sides
        k = (i % per) / per
        w = abs(2 * k - 1)  # 1 on the middle of an arm, 0 between arms
        arm = int((i + per / 2) // per) % arms
        w2 = min(1.0, w * 1.12) ** 1.9
        r = (0.076 + (0.175 * long[arm] - 0.076) * w2) * t
        bend = 0.26 * math.sin(arm * 2.1 + 0.4) * (r / 0.18) ** 2
        z = 0.058 * (1 - t ** 3.2) ** 0.7 * (0.55 + 0.45 * w ** 1.5) * (1 - 0.35 * r / 0.18) + 0.016 * max(0, (r - 0.12) / 0.05) ** 2
        return Vector((math.cos(a + bend) * r, math.sin(a + bend) * r, z + 0.012 * min(1, t * 1.2)))

    ts = [0.28, 0.56, 0.80, 0.95, 1.0]
    low = [at(i, 0.90) for i in range(sides)]
    verts = [Vector((0, 0, 0.056))] + [at(i, t) for t in ts for i in range(sides)] + [Vector((p.x, p.y, p.z * 0.25 - 0.008)) for p in low]
    faces = []
    for i in range(sides):
        j = (i + 1) % sides
        faces.append((0, 1 + i, 1 + j))
        for k in range(len(ts)):
            a = 1 + k * sides
            faces.append((a + i, a + sides + i, a + sides + j, a + j))
    faces.append(tuple(1 + len(ts) * sides + i for i in reversed(range(sides))))
    body = from_mesh("star", verts, faces, "fruit_orange")
    _fix_normals(body)
    metric_uv(body)
    body["convex_edge"] = True
    parts = [body]
    for arm in range(arms):
        i = arm * per
        for t, r in ((0.30, 0.0105), (0.54, 0.0095), (0.74, 0.008)):
            parts.append(ball(r, (at(i, t) + at(i, t + 0.06)) / 2, (1, 1, 0.75), "shell", 1))
    parts.append(ball(0.013, (0, 0, 0.055), (1, 1, 0.7), "shell", 1))
    finish("starfish", G, parts, smooth=62, ao_dist=0.1, views=LOW)


def pad(R, at=(0, 0, 0), turn=0.0, veins=11, seed=0, gap=0.42, curl=0.05):
    """Lily pad: a thick leathery disc with a notch, raised veins and an upturned rim."""
    rng = random.Random(seed)
    off = rng.random() * 30
    n = veins * 2
    ts = [0.12, 0.45, 0.80, 0.95, 1.0]

    def p(i, t):
        f = i / n
        a = turn + gap / 2 + (2 * math.pi - gap) * f
        k = 1 + 0.04 * noise.noise(Vector((math.cos(a) * 1.5, math.sin(a) * 1.5, off)))
        z = 0.012 + (0.022 if i % 2 == 0 else -0.008) * min(1, t * 2) * R + curl * R * max(0, (t - 0.72) / 0.28) ** 1.6 * (0.8 + 0.9 * noise.noise(Vector((math.cos(a) * 1.2, math.sin(a) * 1.2, off + 5))))
        return Vector((at[0] + math.cos(a) * R * k * t, at[1] + math.sin(a) * R * k * t, at[2] + z))

    c = Vector((at[0], at[1], at[2] + 0.004))
    verts = [c] + [p(i, t) for t in ts for i in range(n + 1)]
    low = len(verts)
    verts += [c - Vector((0, 0, 0.03))] + [p(i, 0.97) - Vector((0, 0, 0.022 + 0.012 * R)) for i in range(n + 1)] + [p(i, 0.70) - Vector((0, 0, 0.026 + 0.012 * R)) for i in range(n + 1)]
    faces = []
    m = n + 1
    for i in range(n):
        faces.append((0, 1 + i, 2 + i))
        for k in range(len(ts) - 1):
            a = 1 + k * m
            faces.append((a + i, a + m + i, a + m + i + 1, a + i + 1))
        o = 1 + (len(ts) - 1) * m
        faces += [(low, low + m + 2 + i, low + m + 1 + i), (low + m + 1 + i, low + m + 2 + i, low + 2 + i, low + 1 + i), (o + i, low + 1 + i, low + 2 + i, o + i + 1)]
    for i in (0, n):
        rim = [0] + [1 + k * m + i for k in range(len(ts))] + [low + 1 + i, low + m + 1 + i, low]
        faces.append(tuple(rim if i == 0 else reversed(rim)))
    ob = from_mesh("pad", verts, faces, "leaf_prop")
    _fix_normals(ob)
    metric_uv(ob)
    ob["convex_edge"] = True
    tint = [rng.uniform(0.15, 1.0) for _ in range(veins + 1)]
    vals = []
    for q in ob.data.polygons:
        a = (math.atan2(q.center.y - at[1], q.center.x - at[0]) - turn - gap / 2) % (2 * math.pi)
        vals.append(tint[int(min(0.999, a / (2 * math.pi - gap)) * veins)])
    _face_attr(ob.data, "rnd", 0.0).data.foreach_set("value", np.array(vals, dtype=np.float32))
    return ob


def petal(L, W, lift, curl, material, at, turn, nx=2, ny=4, thick=0.008, sway=0.0, tip=0.05):
    """Cupped petal growing out from `at` in direction `turn`; lift = start angle from the ground, curl = how far it folds up."""
    def shape(u, v):
        s = 2 * u - 1
        w = W / 2 * (math.sin(math.pi * min(1, v * 0.90 + 0.06)) ** 0.75 * (1 - tip) + tip)
        ang = lift + curl * v
        x = L * v * math.cos(lift + curl * v * 0.5)
        z = L * v * math.sin(lift + curl * v * 0.5) + 0.35 * W * (s * s) * math.sin(math.pi * min(1, v + 0.05)) ** 0.5
        y = s * w
        return (at[0] + x * math.cos(turn) - y * math.sin(turn), at[1] + x * math.sin(turn) + y * math.cos(turn), at[2] + z)

    ob = sheet(L, W, nx, ny, shape, material, thick, (lambda u, v: sway * v) if sway else None)
    ob["convex_edge"] = True
    return ob


def lily_pad_a():
    finish("lily_pad_a", G, [pad(0.40, turn=-1.2, seed=2, veins=10, curl=0.13)], smooth=75, ao_dist=0.25, ground=False, views=LOW)


def lily_pad_b():
    c = (0.06, 0.05, 0.035)
    parts = [pad(0.55, turn=2.3, seed=5, veins=12, curl=0.12)]
    for n, L, W, lift, curl, m, k in ((8, 0.215, 0.105, 0.10, 0.75, "petal_pink", 0.0), (7, 0.185, 0.095, 0.48, 0.80, "petal_pink", 0.4), (6, 0.145, 0.08, 0.88, 0.65, "petal_white", 0.1)):
        for i in range(n):
            a = 2 * math.pi * (i + k) / n
            parts.append(petal(L, W, lift, curl, m, (c[0] + math.cos(a) * 0.028, c[1] + math.sin(a) * 0.028, c[2]), a, ny=3))
    parts.append(lathe([(0, 0), (0.030, 0.0), (0.040, 0.045), (0.034, 0.058), (0, 0.052)], 9, "cloth_mustard", at=c))
    parts += [ball(0.0075, (c[0] + math.cos(a) * 0.043, c[1] + math.sin(a) * 0.043, c[2] + 0.062), (1, 1, 1), "cloth_mustard", 1) for a in [2 * math.pi * i / 7 for i in range(7)]]
    finish("lily_pad_b", G, parts, smooth=75, ao_dist=0.25, ground=False, views=LOW)


# ------------------------------------------------------------------ orchard and garden
def leaf(L, W, at=(0, 0, 0), turn=0.0, lift=0.4, droop=0.8, fold=0.25, nx=2, ny=4, material="leaf_prop", thick=0.006, ruffle=0.0, sway=0.0, seed=0, point=1.0):
    """A broad leaf growing from `at` toward `turn`; it starts at angle `lift` and bends down by `droop`."""
    def shape(u, v):
        s = 2 * u - 1
        w = W / 2 * (math.sin(math.pi * min(1.0, 0.10 + v * 0.90)) ** (0.8 * point) * 0.96 + 0.04)
        a = lift - droop * v * 0.5
        x, z = L * v * math.cos(a), L * v * math.sin(a)
        z += fold * abs(s) * w + ruffle * math.sin(v * 9 + (2 if s > 0 else 0) + seed) * abs(s) * W
        y = s * w * math.cos(fold)
        return (at[0] + x * math.cos(turn) - y * math.sin(turn), at[1] + x * math.sin(turn) + y * math.cos(turn), at[2] + z)

    ob = sheet(L, W, nx, ny, shape, material, thick, (lambda u, v: sway * v) if sway else None)
    ob["convex_edge"] = True
    return ob


def acorn():
    nut = lathe([(0, 0), (0.012, 0.004), (0.034, 0.022), (0.043, 0.050), (0.041, 0.078), (0, 0.090)], 12, "plank")
    cup = [lathe([(0.040, 0.066), (0.0505, 0.070), (0.049, 0.084), (0.040, 0.088)], 12, "wood_dark", wobble=0.10),
           lathe([(0.030, 0.080), (0.0475, 0.083), (0.043, 0.098), (0.030, 0.100)], 12, "wood_dark", rot=(0, 0, 0.26), wobble=0.10),
           lathe([(0.0, 0.094), (0.038, 0.096), (0.030, 0.109), (0.0, 0.114)], 12, "wood_dark", wobble=0.10)]
    stem = tube([(0, 0, 0.108), (0.002, 0, 0.122), (0.010, 0.002, 0.136)], [0.008, 0.0065, 0.008], 6, "wood")
    parts = [nut, stem] + cup
    for q in parts:
        move(q, rot=(0.12, 0.30, 0), about=(0, 0, 0), by=(-0.012, 0.004, 0.002))
    finish("acorn", G, parts, smooth=50, ao_dist=0.08)


def apple():
    """The one the player holds and eats: five knobs above and below, a deep dimple, a stem and one leaf."""
    n = 14
    prof = [(0.0, 0.021), (0.030, 0.0055), (0.054, 0.0155), (0.0705, 0.045), (0.0755, 0.080), (0.0705, 0.109), (0.053, 0.1295), (0.030, 0.1295), (0.013, 0.112), (0.0, 0.104)]
    body = lathe(prof, n, "fruit_red")

    def lobes(p):
        a, q = math.atan2(p.y, p.x), math.hypot(p.x, p.y) / 0.0755
        low, high = max(0, 1 - p.z / 0.045), max(0, (p.z - 0.095) / 0.035)
        knob = math.cos(5 * a + 0.6)
        k = 1 + knob * (0.012 + 0.045 * low + 0.040 * high)
        return Vector((p.x * k + 0.12 * p.z * p.z, p.y * k, p.z - 0.0030 * knob * low * q + 0.0034 * knob * high * q))

    deform(body, lobes)
    body["convex_edge"] = True
    deep = body.data.attributes.new("dusk", "FLOAT", "POINT").data        # the dimples stay dark, wherever the light comes from
    for v in body.data.vertices:
        q = math.hypot(v.co.x, v.co.y)
        deep[v.index].value = max(0.0, 1 - q / 0.032) * (0.60 if v.co.z > 0.07 else 0.45) + 0.18 * max(0, 1 - v.co.z / 0.05)
    stem = tube([(0.001, 0, 0.100), (0.003, 0, 0.130), (0.012, 0.002, 0.158)], [0.0050, 0.0042, 0.0062], 6, "wood_dark")
    lf = leaf(0.074, 0.040, (0.006, 0, 0.140), 0.5, 0.45, 0.8, 0.40, thick=0.0022)
    finish("apple", G, [body, stem, lf], smooth=62, ao_dist=0.1)


def pumpkin():
    lobes, per, rows = 9, 4, 8
    n = lobes * per
    rings = []
    for k in range(rows + 1):
        t = k / rows
        a = math.pi * (0.04 + 0.92 * t)
        r, z = 0.255 * math.sin(a) ** 0.72, 0.185 - 0.180 * math.cos(a)
        ring = []
        for i in range(n):
            th = 2 * math.pi * i / n
            f = abs(math.sin(th * lobes / 2 + 0.0))
            groove = 0.80 + 0.20 * f ** 0.55
            dip = -0.05 * (1 - f) * max(0, t - 0.6) - 0.045 * max(0, t - 0.86) / 0.14
            big = 1 + 0.05 * noise.noise(Vector((math.cos(th) * 1.4, math.sin(th) * 1.4, 3.0)))
            ring.append((math.cos(th) * r * groove * big, math.sin(th) * r * groove * big, z + dip))
        rings.append(ring)
    body = loft(rings, "fruit_orange")
    body["convex_edge"] = True
    vals = [((i % n) // per * 0.37 + 0.15) % 1.0 for i in range(len(body.data.polygons))]
    _face_attr(body.data, "rnd", 0.0).data.foreach_set("value", np.array(vals, dtype=np.float32))
    top = 0.315
    st = []
    for (x, y, z, r) in [(0, 0, top - 0.02, 0.060), (0.0, 0, top + 0.018, 0.036), (0.012, 0.004, top + 0.060, 0.029), (0.040, 0.010, top + 0.095, 0.030), (0.062, 0.014, top + 0.104, 0.034)]:
        ax = Vector((0.7 if z > top + 0.05 else 0.1, 0.1, 1 if z < top + 0.09 else 0.4)).normalized()
        q = Vector((0, 0, 1)).rotation_difference(ax)
        st.append([Vector((x, y, z)) + q @ Vector((math.cos(a) * r * (1 + 0.22 * (i % 2)), math.sin(a) * r * (1 + 0.22 * (i % 2)), 0)) for i, a in enumerate([2 * math.pi * i / 10 for i in range(10)])])
    stem = loft(st, "cloth_moss")
    vine = []
    for k in range(15):
        t = k / 14
        a = t * 11
        r = 0.026 + 0.012 * t
        vine.append((-0.03 - 0.15 * t + math.cos(a) * r * (t > 0.2), -0.03 - 0.10 * t + math.sin(a) * r * (t > 0.2), top + 0.020 + 0.030 * math.sin(t * 3) - 0.06 * t * t))
    curl = tube(vine, [0.009 - 0.004 * k / 14 for k in range(15)], 5, "leaf_prop")
    lf = leaf(0.20, 0.19, (0.01, 0.02, top + 0.012), 2.2, 0.45, 1.5, 0.25, 4, 4, thick=0.008, ruffle=0.06)
    lf2 = leaf(0.15, 0.14, (0.0, -0.01, top + 0.012), -0.6, 0.40, 1.5, 0.25, 4, 4, thick=0.008, ruffle=0.06, seed=2)
    bvh = tree_of([body])
    for q in (lf, lf2):  # the leaves lie on the ribs instead of cutting through them
        for v in q.data.vertices:
            hit = bvh.ray_cast(Vector((v.co.x, v.co.y, 1.0)), Vector((0, 0, -1)))[0]
            if hit:
                v.co.z = max(v.co.z, hit.z + (0.024 if v.normal.z > 0 else 0.015))
    finish("pumpkin", G, [body, stem, curl, lf, lf2], smooth=55, ao_dist=0.25)


def cabbage():
    rng = random.Random(9)
    core = ball(0.128, (0, 0, 0.150), (1, 1, 0.96), "leaf_prop", 2)
    _face_attr(core.data, "rnd", 1.0)
    parts = [core]
    #        leaves, how high they sit, half width, half length, radius, flare, ruffle, tint
    for ring, (n, up, A, B, r, flare, ruffle, tint) in enumerate(((3, 0.72, 1.15, 1.06, 0.137, 0.02, 0.004, 1.0), (4, 0.04, 1.08, 1.00, 0.148, 0.15, 0.012, 0.62), (5, -0.52, 0.92, 0.88, 0.160, 0.95, 0.020, 0.15))):
        for i in range(n):
            a = 2 * math.pi * (i + ring * 0.43) / n + rng.uniform(-0.12, 0.12)
            c = Vector((math.cos(a) * math.cos(up), math.sin(a) * math.cos(up), math.sin(up)))
            side = Vector((-math.sin(a), math.cos(a), 0))
            north = c.cross(side)
            ph = rng.uniform(0, 6)

            def shape(u, v, c=c, side=side, north=north, A=A, B=B, r=r + 0.004 * (i % 2), flare=flare, ruffle=ruffle, ph=ph):
                y = 2 * v - 1
                x = (2 * u - 1) * math.sqrt(max(0.0, 1 - (0.975 * y) ** 2))
                q = side * x * A + north * y * B
                ang = q.length
                d = c * math.cos(ang) + (q.normalized() if ang > 1e-6 else north) * math.sin(ang)
                rim = max(abs(x), abs(y)) ** 3
                rr = r * (1 + flare * v ** 2.2) + ruffle * rim * (0.5 + math.sin(5.5 * math.atan2(y, x) + ph)) + 0.010 * rim - 0.006 * (1 - abs(x)) ** 4
                p = d * rr
                return (p.x, p.y, max(p.z, -0.146) + 0.150)

            q = sheet(0.3, 0.3, 4, 5, shape, "leaf_prop", 0.010, (lambda u, v: 0.15 * v * v) if ring == 2 else None)
            _face_attr(q.data, "rnd", tint + rng.uniform(-0.15, 0.05))
            q["convex_edge"] = True
            parts.append(q)
            if ring:  # thick pale midrib
                rib = []
                for k, v in enumerate((0.0, 0.2, 0.4, 0.6, 0.8)):
                    p = Vector(shape(0.5, v))
                    rib.append(p + (p - Vector((0, 0, 0.150))).normalized() * 0.005)
                parts.append(tube(rib, [0.018, 0.014, 0.010, 0.007, 0.003], 4, "petal_white"))
    finish("cabbage", G, parts, smooth=62, ao_dist=0.2)


def carrot_tuft():
    body = lathe([(0, -0.26), (0.010, -0.24), (0.027, -0.15), (0.043, -0.05), (0.052, 0.006), (0.046, 0.030), (0.024, 0.038), (0, 0.030)], 10, "fruit_orange", wobble=0.10)
    rings = [lathe([(r - 0.004, z - 0.006), (r + 0.003, z), (r - 0.004, z + 0.006)], 10, "fruit_orange") for r, z in ((0.046, -0.028), (0.034, -0.105))]
    parts = [body] + rings
    rng = random.Random(12)
    for i in range(7):  # broad ferny plumes with a toothed outline
        a = 2 * math.pi * i / 6 + rng.uniform(-0.2, 0.2)
        L, W, lift, droop = rng.uniform(0.25, 0.32), 0.15, rng.uniform(1.12, 1.30), rng.uniform(1.0, 1.5)
        if i == 6:
            L, lift, droop = 0.33, 1.45, 0.5

        def shape(u, v, a=a, L=L, W=W, lift=lift, droop=droop):
            s = 2 * u - 1
            k = round(v * 10)
            env = math.sin(math.pi * min(1.0, max(0.0, (v - 0.12) / 0.87)) ** 0.8) ** 0.85
            w = W / 2 * (0.13 + env * (0.92 if k % 2 else 0.52)) * (1 - 0.9 * max(0, v - 0.92) / 0.08)
            t = lift - droop * v * 0.5
            r = L * v + (0.016 * abs(s) if k % 2 else 0)
            x, z = r * math.cos(t), r * math.sin(t) + 0.30 * abs(s) * w
            y = s * w
            return (x * math.cos(a) - y * math.sin(a) + 0.012 * math.cos(a), x * math.sin(a) + y * math.cos(a) + 0.012 * math.sin(a), 0.026 + z)

        q = sheet(L, W, 2, 10, shape, "leaf_prop", 0.010, lambda u, v: v ** 1.3)
        q["convex_edge"] = True
        parts.append(q)
    soil = ball(0.092, (0, 0, -0.008), (1, 1, 0.26), "dirt", 2, 0.30, 2.2, 3)
    finish("carrot_tuft", G, parts + [soil], smooth=55, ao_dist=0.2)


def coconut():
    n = 20
    rings = []
    for k in range(10):
        t = k / 9
        a = math.pi * (0.05 + 0.91 * t)
        r, z = 0.102 * math.sin(a) ** 0.80, 0.112 - 0.108 * math.cos(a) + 0.016 * t ** 4
        body = math.sin(math.pi * min(1, max(0, (0.86 - t) / 0.80))) ** 0.6 if t < 0.86 else 0.0  # fibre ridges fade toward the eyes
        ring = []
        for i in range(n):
            th = 2 * math.pi * i / n + 0.30 * t
            f = (1 + 0.05 * math.cos(3 * th)) * (1 + 0.085 * (0.5 if i % 2 else -0.5) * body + 0.03 * noise.noise(Vector((math.cos(th) * 2, math.sin(th) * 2, z * 9))))
            ring.append((math.cos(th) * r * f, math.sin(th) * r * f, z))
        rings.append(ring)
    husk = loft(rings, "bark")
    husk["convex_edge"] = True
    parts = [husk]
    for a in (0.3, 2.4, 4.5):
        d = Vector((math.cos(a) * 0.52, math.sin(a) * 0.52, 0.85)).normalized()
        parts.append(_disc(Vector((0, 0, 0.112)) + Vector((d.x * 0.108, d.y * 0.108, d.z * 0.122)), d, 0.023, 0.008, "hair_dark"))
    for i in range(5):  # a small tuft of stiff fibre between the eyes
        a = 2 * math.pi * i / 5 + 0.2
        parts.append(leaf(0.034 if i % 2 else 0.026, 0.016, (math.cos(a) * 0.004, math.sin(a) * 0.004, 0.222), a, 1.25, 0.4, 0.2, 2, 2, "bark", 0.006))
    for q in parts:
        move(q, rot=(0.85, -0.30, 0.0), about=(0, 0, 0.112), by=(0, 0, -0.004))
    finish("coconut", G, parts, smooth=50, ao_dist=0.15)


def _disc(c, n, r, h, material, sides=8):
    q = lathe([(0, h), (0.7 * r, h * 0.8), (r, -h * 0.4)], sides, material)
    q.matrix_world = Matrix.Translation(Vector(c)) @ Vector((0, 0, 1)).rotation_difference(Vector(n)).to_matrix().to_4x4()
    return apply(q)


def snowball():
    parts = [ball(0.240, (0, 0, 0), (1, 1, 0.98), "snow", 3, 0.16, 1.3, 4)]
    rng = random.Random(2)
    for i in range(9):  # flakes it picked up while rolling, pressed flat
        z = 1 - 2 * (i + 0.5) / 9
        a = i * 2.39996
        d = Vector((math.cos(a) * math.sqrt(1 - z * z), math.sin(a) * math.sqrt(1 - z * z), z))
        q = ball(rng.uniform(0.085, 0.125), (0, 0, 0), (1.0, 0.8, 0.30), "snow", 2, 0.35, 1.6, i)
        q.matrix_world = Matrix.Translation(d * 0.226) @ Vector((0, 0, 1)).rotation_difference(d).to_matrix().to_4x4() @ Matrix.Rotation(rng.random() * 6, 4, "Z")
        parts.append(q)
    skin = join(parts, "snow")
    skin = remesh(skin, 0.028, 3, 900)
    metric_uv(skin)
    finish("snowball", G, [skin], smooth=80, ao_dist=0.25, ground=False)


# ------------------------------------------------------------------ dead wood
def cut_face(outline, centre, normal, seed=0, rings=(1.0, 0.80, 0.58, 0.36, 0.17), dish=0.012, slots=("plank", "wood")):
    """Sawn end of a log: growth rings as separate pale and dark bands that follow the outline of the bark."""
    c, n = Vector(centre), Vector(normal).normalized()
    parts = []
    for k, (a, b) in enumerate(zip(rings, rings[1:] + (0.0,))):
        lift, down = (dish * (0.5 if j % 2 else 0.0) for j in (k, k + 1))
        outer = [c + (Vector(p) - c) * a + n * lift for p in outline]
        if b:
            inner = [c + (Vector(p) - c) * b + n * down for p in outline]
            verts = outer + inner
            m = len(outline)
            faces = [(i, (i + 1) % m, m + (i + 1) % m, m + i) for i in range(m)]
        else:
            verts = outer + [c + n * down]
            m = len(outline)
            faces = [(i, (i + 1) % m, m) for i in range(m)]
        q = from_mesh("ring", verts, faces, slots[k % 2])
        if sum((p.normal for p in q.data.polygons), Vector()).dot(n) < 0:
            q.data.flip_normals()
        metric_uv(q)
        parts.append(q)
    return parts


def shelf(at, turn, R, H, material="clay", rim="mushroom_stem", seed=0, sides=9, tilt=0.12):
    """Bracket fungus: a half round shelf growing out of a wall at `at` toward `turn`."""
    rng = random.Random(seed)
    verts, faces = [], []
    prof = [(0.0, 0.62), (0.45, 0.60), (0.80, 0.36), (1.0, 0.02), (0.92, -0.16), (0.0, -0.42)]
    k = [1 + rng.uniform(-0.09, 0.09) for _ in range(sides + 1)]
    for r, z in prof:
        for i in range(sides + 1):
            a = -math.pi / 2 - 0.25 + (math.pi + 0.5) * i / sides
            verts.append(Vector((math.cos(a) * r * R * k[i] - 0.18 * R, math.sin(a) * r * R * k[i], z * H + tilt * r * R * math.cos(a))))
    m = sides + 1
    for j in range(len(prof) - 1):
        for i in range(sides):
            faces.append((j * m + i, (j + 1) * m + i, (j + 1) * m + i + 1, j * m + i + 1))
    faces.append(tuple(j * m for j in range(len(prof))))
    faces.append(tuple(j * m + sides for j in reversed(range(len(prof)))))
    q = from_mesh("shelf", verts, faces, material)
    _fix_normals(q)
    metric_uv(q)
    paint(q, rim, lambda c, i: i < sides * (len(prof) - 1) and i // sides in (2, 3))
    q["convex_edge"] = True
    return move(q, by=at, rot=(0, 0, turn))


def root(points, radii, n=10, ridge=0.07, seed=0, material="bark"):
    """A thick root or limb with a few bark ridges. Pointed at the far end."""
    F = frame(points)
    rows = []
    for k, ((c, t, u, w), r) in enumerate(zip(F, radii)):
        rows.append([c + (u * math.cos(a) + w * math.sin(a)) * r * (1 + ridge * gnarl(a, k * 0.7, n // 3, seed)) for a in [2 * math.pi * i / n for i in range(n)]])
    q = loft(rows, material)
    q["convex_edge"] = True
    return q


def stump():
    n = 32
    feet = [(-1.75, 0.62), (-0.35, 0.55), (0.85, 0.50), (2.0, 0.62), (3.25, 0.52)]

    def bark(a, z, inset=0.0):
        r = 0.40 - 0.05 * min(1, z / 0.45)
        flare = 0
        for ra, reach in feet:
            d = abs((a - ra + math.pi) % (2 * math.pi) - math.pi)
            flare += reach * 0.26 * math.exp(-(d / 0.36) ** 2) * max(0, 1 - z / 0.44) ** 1.7
        r += flare + 0.024 * gnarl(a, z * 2, 11, 4) * (1.0 if z < 0.5 else 0.6)
        return Vector((math.cos(a) * (r - inset), math.sin(a) * (r - inset) * 0.95, z))

    angles = [2 * math.pi * i / n for i in range(n)]
    tops = [0.50 + 0.035 * math.sin(a * 2 + 0.6) + (0.02 if i % 3 == 0 else 0) for i, a in enumerate(angles)]
    rows = [[bark(a, z) + Vector((0, 0, (h - 0.50) * (z / 0.50) ** 3)) for a, h in zip(angles, tops)] for z in (-0.10, 0.02, 0.12, 0.24, 0.38, 0.50)]
    lip = [bark(a, 0.50, 0.045) + Vector((0, 0, h - 0.50)) for a, h in zip(angles, tops)]
    low = [Vector((p.x, p.y, 0.462)) for p in lip]
    skin = loft(rows + [lip, low], "bark", caps=(False, False))
    skin["convex_edge"] = True
    parts = [skin] + cut_face(low[::2], (0.03, 0.02, 0.462), (0, 0, 1))
    toes = []
    for i, (a, reach) in enumerate(feet):
        d, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0)) * (0.10 if i % 2 else -0.12)
        toes.append(root([d * 0.28 + Vector((0, 0, 0.24)), d * 0.40 + Vector((0, 0, 0.105)), d * (reach * 0.90 + 0.02) + side * 0.4 + Vector((0, 0, 0.022)), d * (reach + 0.10) + side * 0.8 + Vector((0, 0, 0.0)), d * (reach + 0.26) + side * 1.3 + Vector((0, 0, -0.05))],
                         [0.13, 0.125, 0.085, 0.060, 0.022], 9, seed=i))
    for a, L in [(0.4, 0.30), (2.6, 0.24), (4.3, 0.27)]:  # drying cracks
        q = prism([(0.02, 0), (L, 0.016), (L, -0.016)], 0.008, (0, 0, 0), (0, 0, 0), "wood_dark", 0)
        q.matrix_world = Matrix.Translation((0.03, 0.02, 0.468)) @ Matrix.Rotation(a, 4, "Z") @ Matrix.Rotation(math.radians(90), 4, "X")
        parts.append(q)

    def damp(p, m):
        return 0.55 * m.z + 0.9 * noise.noise(p * 2.6 + Vector((4, 1, 0))) + 0.5 * (0.5 - 0.5 * math.tanh((p.x + 0.05) * 6)) - 0.60 - 0.4 * max(0, p.z - 0.42)

    parts += toes + [coat(dup(skin), damp, 0.030, seed=2)] + [coat(dup(t), damp, 0.024, seed=3 + i) for i, t in enumerate(toes) if i in (0, 3, 4)]
    parts += [shelf((0.385, -0.13, 0.30), -0.35, 0.115, 0.055, seed=1), shelf((0.40, -0.06, 0.20), -0.10, 0.085, 0.045, seed=2), shelf((0.35, -0.20, 0.185), -0.62, 0.07, 0.04, seed=3)]
    parts += shroom_stem((-0.36, -0.42, 0), (-0.38, -0.45, 0.11), 0.018, 5, sides=6) + shroom_cap((-0.38, -0.45, 0.105), 0.062, 0.06, "clay", seed=5, tilt=(0.2, -0.1), sides=10, gills=0, profile=BUTTON)
    parts += shroom_stem((-0.27, -0.47, 0), (-0.26, -0.50, 0.075), 0.014, 6, sides=6) + shroom_cap((-0.26, -0.50, 0.072), 0.045, 0.045, "clay", seed=6, tilt=(0.25, 0.1), sides=9, gills=0, profile=BUTTON)
    finish("stump", G, parts, smooth=50, ao_dist=0.6)


def fallen_log():
    n, L = 20, 4.0
    path = spline([(-2.0, 0.03, 0.36), (-1.0, -0.03, 0.35), (0.1, 0.03, 0.33), (1.1, 0.02, 0.33), (2.0, -0.05, 0.35)], 4)

    def rad(t):
        return 0.40 - 0.05 * t + 0.05 * max(0, 1 - t * 6) ** 2

    F = frame([p[:3] for p in path])
    rows = []
    for k, (c, t, u, w) in enumerate(F):
        f = k / (len(F) - 1)
        rows.append([c + (u * math.cos(a) + w * math.sin(a)) * rad(f) * (1 + 0.075 * gnarl(a, f * 6, 7, 7, twist=0.12)) for a in [2 * math.pi * i / n for i in range(n)]])
    rng = random.Random(3)
    # broken, hollow mouth at -X: uneven rim, then a dark inside
    c0, t0 = F[0][0], F[0][1]
    rows[0] = [p - t0 * (0.10 * math.sin(i * 1.9) + 0.07 * (i % 3 == 0)) for i, p in enumerate(rows[0])]
    skin = loft(rows, "bark", caps=(False, False))
    skin["convex_edge"] = True
    inner = [[c0 + (p - c0) * 0.80 - t0 * 0.02 for p in rows[0]], [c0 + (p - c0) * 0.72 + t0 * 0.18 for p in rows[0]], [c0 + (p - c0) * 0.66 + t0 * 0.55 for p in rows[0]], [c0 + (p - c0) * 0.52 + t0 * 0.95 for p in rows[0]]]
    rim = loft([rows[0], inner[0]], "plank", caps=(False, False))
    hole = loft(inner, "wood_dark", caps=(False, True))
    for q in (rim, hole):  # both look out of the mouth
        good = sum((1 if (p.normal.dot(-t0) + p.normal.dot((c0 + t0 * 0.3 - p.center).normalized())) > 0 else -1) * p.area for p in q.data.polygons)
        if good < 0:
            q.data.flip_normals()
    cE, tE = F[-1][0], F[-1][1]
    end = [cE + (p - cE) * 0.90 + tE * 0.015 for p in rows[-1]]
    lip = loft([rows[-1], end], "bark", caps=(False, False))
    if sum((p.normal for p in lip.data.polygons), Vector()).dot(tE) < 0:
        lip.data.flip_normals()
    parts = [skin, rim, hole, lip] + cut_face(end, cE + Vector((0, 0.03, 0.02)) + tE * 0.0, tE)
    # two snapped branches
    for (x, y, z), d, r, h in (((-0.55, -0.20, 0.55), (-0.25, -0.55, 0.80), 0.105, 0.42), ((0.95, 0.20, 0.52), (0.35, 0.45, 0.85), 0.085, 0.36)):
        d = Vector(d).normalized()
        P = [Vector((x, y, z)) - d * 0.10, Vector((x, y, z)) + d * h * 0.45, Vector((x, y, z)) + d * h + Vector((0, 0, 0.03))]
        Fb = frame(P)
        rb = [[c + (u * math.cos(a) + w * math.sin(a)) * r * k * (1 + 0.05 * (i % 2)) for i, a in enumerate([2 * math.pi * i / 10 for i in range(10)])] for (c, t, u, w), k in zip(Fb, (1.35, 1.0, 0.86))]
        q = loft(rb, "bark", caps=(False, False))
        if sum((p.normal.dot((p.center - Fb[1][0]).normalized()) for p in q.data.polygons)) < 0:
            q.data.flip_normals()
        parts += [q] + cut_face(rb[-1], Fb[-1][0], Fb[-1][1], rings=(1.0, 0.62, 0.30), dish=0.006)
    green = coat(dup(skin), lambda p, m: 0.95 * m.z + 0.75 * noise.noise(Vector((p.x * 1.1, p.y * 2.2, p.z)) + Vector((2, 5, 0))) - 0.50 - 0.5 * max(0, abs(p.x + 0.1) - 1.55), 0.055, seed=6, sub=0)
    parts.append(green)
    parts += [shelf((0.32, -0.335, 0.40), -math.pi / 2 - 0.1, 0.17, 0.075, seed=4), shelf((0.55, -0.325, 0.29), -math.pi / 2 + 0.15, 0.13, 0.06, seed=5), shelf((0.12, -0.33, 0.26), -math.pi / 2 - 0.2, 0.11, 0.055, seed=6)]
    for i, (x, y, h, r) in enumerate([(-1.18, -0.05, 0.15, 0.085), (-1.32, 0.05, 0.10, 0.062), (-1.05, 0.08, 0.08, 0.052)]):
        parts += shroom_stem((x, y, 0.70), (x + 0.01, y - 0.02, 0.72 + h), r * 0.30, 70 + i, sides=6) + shroom_cap((x + 0.01, y - 0.02, 0.715 + h), r, r * 0.9, spots=(5, 4, 3)[i], seed=70 + i, sides=11, gills=0, spot_sides=6)
    parts.append(tufts([(-0.2, -0.42, 0, 1.0), (1.5, -0.40, 0, 0.9), (-1.75, 0.36, 0, 1.1), (0.7, 0.42, 0, 0.9)], 8, 0.24))
    finish("fallen_log", G, parts, smooth=50, ao_dist=0.9)


# ------------------------------------------------------------------ the heart tree
def finish_solid(name, group, parts, children, **kw):
    """finish() for assets with col_* children: collision shapes must not darken the baked shade of the visible mesh and
    must not show up in the preview."""
    import swlib
    keep = swlib.bake

    def bake_visible(objs, *a, **k):
        for o in objs:
            if o.name.startswith("col_"):
                o.hide_render = True
                for key in ("rnd", "edge", "sway"):
                    if key in o.data.attributes:
                        o.data.attributes.remove(o.data.attributes[key])
        keep([o for o in objs if not o.name.startswith("col_")], *a, **k)

    solid = sum(tri_count(spec["parts"]) for c, spec in children.items() if c.startswith("col_"))
    seen = tri_count(parts) + sum(tri_count(spec["parts"]) for c, spec in children.items() if not c.startswith("col_"))
    print(f"SOLID {name} drawn={seen} collision={solid}")
    swlib.bake = bake_visible
    try:
        return finish(name, group, parts, children=children, **kw)
    finally:
        swlib.bake = keep


class Bones:
    """The skeleton of a tree: lets every point of the skin ask for its nearest limb, how far along it sits and at which
    angle. Bark ridges, wood grain and moss all follow from that."""

    def __init__(self):
        self.a, self.b, self.ra, self.rb, self.u, self.w, self.s, self.k = [], [], [], [], [], [], [], []
        self.n = 0

    def add(self, points, radii):
        F = frame(points)
        s = 0.0
        for i in range(len(F) - 1):
            d = (F[i + 1][0] - F[i][0]).length
            self.a.append(F[i][0]), self.b.append(F[i + 1][0]), self.ra.append(radii[i]), self.rb.append(radii[i + 1])
            self.u.append(F[i][2]), self.w.append(F[i][3]), self.s.append((s, s + d)), self.k.append(self.n)
            s += d
        self.n += 1

    def freeze(self):
        for key in ("a", "b", "ra", "rb", "u", "w", "s", "k"):
            setattr(self, key, np.array(getattr(self, key), dtype=float))

    def find(self, P):
        """-> index of the nearest segment, distance along the limb, angle, local radius"""
        P = np.asarray(P, float)
        ab = self.b - self.a
        L2 = (ab ** 2).sum(1)
        t = np.clip(((P[:, None] - self.a[None]) * ab[None]).sum(2) / L2[None], 0, 1)
        q = self.a[None] + t[..., None] * ab[None]
        r = self.ra[None] * (1 - t) + self.rb[None] * t
        d = np.linalg.norm(P[:, None] - q, axis=2) / r
        i = d.argmin(1)
        j = np.arange(len(P))
        v = P - q[j, i]
        th = np.arctan2((v * self.w[i]).sum(1), (v * self.u[i]).sum(1))
        return i, self.s[i, 0] * (1 - t[j, i]) + self.s[i, 1] * t[j, i], th, r[j, i]


def bracket(cx, cy, z, turn, R, W, H, seed=0, sides=13):
    """Giant shelf fungus to stand on: level top at height z, dark near the trunk, then a warm belt and a pale lip. It grows
    from (cx, cy) toward `turn`, R long and 2 W wide. Returns (visible mesh, collision slab)."""
    rng = random.Random(seed)
    k = [1 + rng.uniform(-0.05, 0.05) + (0.05 if i % 3 == 1 else 0) for i in range(sides + 1)]
    prof = [(0.0, 0.0), (0.34, 0.0), (0.56, -0.012), (0.76, 0.0), (0.93, -0.02), (1.0, -0.17), (0.96, -0.36), (0.76, -0.50), (0.42, -0.74), (0.0, -1.15)]
    verts, faces = [], []
    for r, h in prof:
        for i in range(sides + 1):
            a = -math.pi / 2 - 0.30 + (math.pi + 0.60) * i / sides
            verts.append(Vector((math.cos(a) * r * R * k[i] - 0.18 * R, math.sin(a) * r * W * k[i], h * H + (0.02 * noise.noise(Vector((a * 2, r * 4, seed))) if 0 < r < 0.9 and h > -0.1 else 0))))
    m = sides + 1
    for j in range(len(prof) - 1):
        for i in range(sides):
            faces.append((j * m + i, (j + 1) * m + i, (j + 1) * m + i + 1, j * m + i + 1))
    faces.append(tuple(j * m for j in range(len(prof))))
    faces.append(tuple(j * m + sides for j in reversed(range(len(prof)))))
    q = from_mesh("bracket", verts, faces, "clay")
    _fix_normals(q)
    paint(q, "wood", lambda c, i: i < sides * 2)
    paint(q, "mushroom_stem", lambda c, i: i // sides in (4, 5, 6))
    tone = [0.15, 0.55, 0.95, 0.45, 0.9, 0.6, 0.3, 0.5, 0.2]
    _face_attr(q.data, "rnd", 0.5).data.foreach_set("value", np.array([tone[min(p.index // sides, 8)] for p in q.data.polygons], dtype=np.float32))
    q["convex_edge"] = True
    rim = [v for v in verts[4 * m:5 * m]]
    slab = from_mesh("slab", [Vector((v.x, v.y, 0)) for v in rim] + [Vector((v.x * 0.9, v.y * 0.9, -0.45 * H)) for v in rim],
                     [tuple(range(m)), tuple(range(2 * m - 1, m - 1, -1))] + [(i, m + i, m + (i + 1) % m, (i + 1) % m) for i in range(m)], "stone")
    _fix_normals(slab)
    M = Matrix.Translation((cx, cy, z)) @ Matrix.Rotation(turn, 4, "Z")
    for o in (q, slab):
        o.matrix_world = M
        apply(o)
        metric_uv(o)
    return q, slab


def vine(top, length, seed=0, size=0.56, drift=(0, 0)):
    """A hanging strand of ivy: a short woody cord with big folded leaves on both sides. Loose at the bottom."""
    rng = random.Random(seed * 71 + 9)
    n = 7
    ph = rng.uniform(0, 6)
    P = [Vector(top) + Vector((0.16 * math.sin(t * 5 + ph) * t + drift[0] * t, 0.16 * math.cos(t * 4 + ph) * t + drift[1] * t, 0.25 - (length + 0.25) * t)) for t in [i / (n - 1) for i in range(n)]]
    cord = tube(P, [0.085, 0.072, 0.064, 0.058, 0.052, 0.045, 0.030], 3, "cloth_moss")
    verts, faces = [], []
    count = int(length / 0.29)
    for i in range(count):
        t = (i + 0.7) / count
        j = min(int(t * (n - 1)), n - 2)
        c = P[j].lerp(P[j + 1], t * (n - 1) - j)
        a = ph + i * 2.4
        out, side = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        k = size * rng.uniform(0.75, 1.2) * (1.15 - 0.5 * t)
        b = len(verts)
        verts += [c, c + out * k * 0.45 + side * k * 0.44 - Vector((0, 0, k * 0.16)), c + out * k * 0.62 - Vector((0, 0, k * 1.0)), c + out * k * 0.45 - side * k * 0.44 - Vector((0, 0, k * 0.16)),
                  c + out * k * 0.62 - Vector((0, 0, k * 0.30))]
        faces += [(b, b + 1, b + 4), (b + 1, b + 2, b + 4), (b + 2, b + 3, b + 4), (b + 3, b, b + 4), (b + 1, b, b + 2), (b, b + 3, b + 2)]
    q = from_mesh("ivy", verts, faces, "leaf_prop")
    metric_uv(q)
    _face_attr(q.data, "rnd", 0.0).data.foreach_set("value", np.repeat([rng.random() for _ in range(count)], 6).astype(np.float32))
    for o in (cord, q):
        set_sway(o, lambda w: max(0.0, (top[2] - w.z) / length) ** 1.2 * 0.9)
    return [cord, q]


def heart_petal(a0, path, wide, slot="petal_pink", veins=(-0.68, -0.36, 0.0, 0.36, 0.68), rows=11, curl=0.0, wave=0.0, shade=(0.40, 0.0), tint=0.5, sway=0.0, seed=0, light=(), sides=(1,)):
    """One petal (or sepal) of the seed, wrapped round the middle line at angle a0. path: four points (distance from the middle, height) of a
    bent line from its foot to its tip; wide: half its width in metres; veins: where they run, from -1 to 1; curl: how far the rims turn outward.
    light: veins that glow, as [(where, how far up, half their width)], on the outside (1) and the inside (-1) as `sides` says."""
    P = [Vector((x, z)) for x, z in path]
    cols = sorted([-1.0, 1.0] + [v + d for v in veins for d in (-0.05, 0.0, 0.05)]) if veins else [-1.0, -0.5, 0.0, 0.5, 1.0]

    def at(u, v, out=0.0, rib=False):
        q = P[0] * (1 - v) ** 3 + P[1] * (3 * v * (1 - v) ** 2) + P[2] * (3 * v * v * (1 - v)) + P[3] * v ** 3
        w = wide * max(0.17 * (1 - v), 0.07 * v, max(0.0, math.sin(math.pi * min(v, 0.985) ** 1.18)) ** 0.62)
        a = a0 + u * w / max(q.x, 0.13)
        r = q.x * (1 - 0.05 * u * u) + curl * v ** 3 * u * u + (0.006 if rib else 0.0) + wave * math.sin(5.0 * u + seed) * v * v * abs(u) + out
        tip = 0.05 * wide * (1 - abs(u)) * max(0.0, v - 0.7) / 0.3                             # it ends in a soft point
        return Vector((math.cos(a) * r, math.sin(a) * r, q.y + tip - 0.05 * wide * u * u * v)), w

    def step(j):
        v = j / (rows - 1)
        return v - 0.075 * math.sin(2 * math.pi * v)                                           # more rows where it bends most, at the foot and at the tip

    verts, dusk, blow = [], [], []
    for j in range(rows):
        v = step(j)
        for u in cols:
            rib = u in veins
            verts.append(at(u, v, 0.0, rib)[0])
            dusk.append(min(0.92, shade[0] * (1 - v) ** 1.6 + shade[1] + (0.42 * (1 - 0.55 * v) if rib else 0.0)))
            blow.append(sway * v)
    n = len(cols)
    faces = [(j * n + i, j * n + i + 1, (j + 1) * n + i + 1, (j + 1) * n + i) for j in range(rows - 1) for i in range(n - 1)]
    ob = from_mesh("petal", verts, faces, slot)
    metric_uv(ob)
    if slot.startswith("leaf_"):
        for d in ob.data.uv_layers["UVMap"].data:
            d.uv = d.uv * 0.06
    _face_attr(ob.data, "rnd", tint)
    rim = [0.9 if i in (0, n - 2) or j == rows - 2 else 0.15 for j in range(rows - 1) for i in range(n - 1)]
    _face_attr(ob.data, "edge", 0.0).data.foreach_set("value", np.array(rim, dtype=np.float32))
    ob.data.attributes["sway"].data.foreach_set("value", np.array(blow, dtype=np.float32))
    ob.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array(dusk, dtype=np.float32))
    out = [ob]
    for u, far, half in light:                                                                 # a vein of light: a thin raised line that runs out before the tip
        for side in sides:
            line, tops = [], [step(j) for j in range(rows) if step(j) < far - 0.03] + [far]
            for v in tops:
                c, w = at(u, v, 0.0, u in veins)
                k = half * (1 - (v / far) ** 2.2) / max(w, 0.02)
                line.append([at(u - k, v, 0.006 * side)[0], at(u, v, 0.012 * side)[0], at(u + k, v, 0.006 * side)[0]])
            pts = [p for row in line[:-1] for p in row] + [line[-1][1]]
            m = len(line) - 1
            f = [(3 * j + i, 3 * j + i + 1, 3 * j + i + 4, 3 * j + i + 3) for j in range(m - 1) for i in range(2)] + [(3 * m - 3, 3 * m - 2, 3 * m), (3 * m - 2, 3 * m - 1, 3 * m)]
            if side < 0:
                f = [tuple(reversed(q)) for q in f]
            q = from_mesh("vein", pts, f, "rune_glow")
            metric_uv(q)
            _face_attr(q.data, "rnd", 0.5)
            out.append(q)
    return out


def heart_seed(c):
    """What sleeps in the hollow: a bud as long as an arm that begins to open. Three outer petals already lean back, three inner ones still close round
    a glowing heart; the light runs up their veins. Green sepals, a stem with two small leaves, and a few sparks of pollen that circle it.
    Only what is rune_glow lights up when the tree wakes (GiantTree.cs): the heart, the veins, the drops on the stamens and the pollen."""
    parts = []
    for k in range(3):
        a = 2 * math.pi * k / 3 - math.pi / 2 + 0.42                       # nobody looks straight at the middle of a petal
        parts += heart_petal(a, [(0.045, -0.44), (0.46, -0.40), (0.40, 0.10), (0.49, 0.35)], 0.345, curl=0.055, wave=0.012, tint=0.30 + 0.12 * k, seed=k,
                             light=((-0.36, 0.72, 0.0055), (0.0, 0.88, 0.0080), (0.36, 0.72, 0.0055)), sides=(1, -1))
        parts += heart_petal(a + math.pi / 3, [(0.040, -0.42), (0.40, -0.36), (0.37, 0.18), (0.24, 0.49)], 0.305, curl=0.030, wave=0.008, tint=0.72 + 0.1 * k, seed=k + 3,
                             light=((-0.36, 0.70, 0.0050), (0.0, 0.86, 0.0070), (0.36, 0.70, 0.0050)))
    parts.append(lathe([(0.0, -0.36), (0.085, -0.28), (0.130, -0.12), (0.115, 0.06), (0.060, 0.22), (0.0, 0.31)], 9, "rune_glow"))
    for k in range(9):                                                     # stamens: thin threads, each with a drop of light
        a, r = k * 2.39996 + 0.3, 0.050 + 0.095 * math.sqrt((k + 0.5) / 9)
        top = Vector((math.cos(a) * r, math.sin(a) * r, 0.50 - 0.75 * r + 0.03 * (k % 3)))
        parts.append(tube([(top.x * 0.4, top.y * 0.4, 0.14), (top.x * 0.8, top.y * 0.8, 0.32), top], 0.0060, 3, "petal_gold", caps=False))
        parts.append(ball(0.015, top, (0.9, 0.9, 1.3), "rune_glow", 1))
    for k in range(5):
        a = 2 * math.pi * k / 5 + 0.20
        far = 0.42 + 0.05 * (k % 2)
        parts += heart_petal(a, [(0.050, -0.47), (0.44, -0.47), (far - 0.03, -0.18), (far + 0.09, -0.02 + 0.04 * (k % 3))], 0.125, "leaf_prop", (0.0,), 8, curl=0.02, shade=(0.25, 0.0), tint=0.35 + 0.1 * k, seed=k + 11)
    q = tube([(0, 0, -0.40), (0.0, 0.0, -0.50), (0.015, 0.005, -0.60), (0.05, 0.0, -0.69), (0.10, -0.015, -0.735)], [0.055, 0.034, 0.027, 0.022, 0.013], 7, "leaf_prop")
    metric_uv(q)
    small = [q] + [leaf(L, L * 0.56, (0.018, 0.005, -0.60), turn, lift, 1.25, 0.32, 2, 5, thick=0.0, sway=0.3) for turn, L, lift in ((-0.55, 0.30, 0.55), (-0.55 + 2.75, 0.25, 0.70))]
    for q in small:
        for d in q.data.uv_layers["UVMap"].data:
            d.uv = d.uv * 0.06
    parts += small
    for k in range(5):                                                     # pollen that circles it
        a, r = 2.1 * k + 0.9, 0.57 + 0.05 * (k % 3)
        parts.append(ball(0.011 + 0.004 * (k % 2), (math.cos(a) * r, math.sin(a) * r, -0.10 + 0.13 * k), (0.8, 0.8, 1.3), "rune_glow", 1))
    for q in parts:
        q["convex_edge"] = False
        move(q, by=c)
    return parts


class Hollow:
    """The wall of the room in the great tree: ribs of old wood that run up into a dark shaft and part round the knots, where branches once began.
    Everything here lies on or behind the solid wall (`base`), never before it, so that nobody and no lens gets stuck in what they see."""
    KNOTS = [(2.62, 11.75, 0.33), (3.78, 10.35, 0.40), (2.02, 10.15, 0.27), (4.42, 11.95, 0.25), (3.28, 12.45, 0.24), (1.68, 11.55, 0.21), (4.66, 10.60, 0.22)]  # angle from the opening, height, size
    RIBS, ROUND = 20, 1.90                                                                     # ribs all round; metres per radian, on average

    def __init__(self, base):
        self.base, self.rng = base, random.Random(77)
        w = [self.rng.uniform(0.72, 1.32) for _ in range(self.RIBS)]
        at, self.cols, self.deep = 0.0, [], []
        for k in w:                                                                            # every rib: a narrow furrow, then three lines over its round back
            for f, d in ((0.0, 1.0), (0.20, 0.30), (0.50, 0.0), (0.80, 0.30)):
                self.cols.append((at + f * k) / sum(w) * 2 * math.pi)
                self.deep.append(d)
            at += k
        self.much = [self.rng.uniform(0.65, 1.25) for _ in range(self.RIBS + 1)]

    def bend(self, b, z):
        """How far a rib leaves its place: it wanders a little, and it gives way to the knots."""
        a = 0.075 * math.sin(1.15 * z + 2.0 * math.sin(b)) * min(1.0, b, 2 * math.pi - b)
        for bk, zk, r in self.KNOTS:
            A = 1.02 * r / self.ROUND
            d = b - bk
            a += math.copysign(A, d) * math.exp(-(d / (2.3 * A)) ** 2 - ((z - zk) / (1.75 * r)) ** 2)
        return a

    def sheet(self):
        """The surface that is cut out of the trunk, closed, with a groove value for every point."""
        rows = [(-1.0, 0.0)] + [(math.sin(e), math.cos(e)) for e in [math.radians(g) for g in (-62, -50, -40, -31, -22, -13, -4, 5, 14, 23, 32, 41, 50, 58)]]
        verts, groove, n = [], [], len(self.cols)
        for up, out in rows:
            z0 = up * 2.40 + 10.95
            for b, d in zip(self.cols, self.deep):
                if out == 0.0:
                    continue
                a = b + self.bend(b, z0)
                q = self.base(Vector((math.sin(a) * out, -math.cos(a) * out, up)))
                rib = self.much[self.deep_index(b)]
                far = (0.125 * d * rib + 0.035 * (0.5 + 0.5 * math.sin(5.3 * z0 + 3.1 * b))) * (1.0 if z0 > 9.1 else 0.3)
                away = Vector((math.sin(a) / 1.66, -math.cos(a) / 2.15, 0.35 * up)).normalized()
                verts.append(q + away * far)
                groove.append(0.62 * d)
        ring = [verts[-n:]]
        mid = sum(ring[0], Vector()) / n                                                       # the ribs go on into a shaft that nobody sees the end of
        for f, h, y, g in ((0.66, 0.24, 0.10, 0.45), (0.44, 0.62, 0.26, 0.75), (0.34, 1.15, 0.45, 0.92)):
            for q, d in zip(ring[0], self.deep):
                verts.append(mid + (q - mid) * f + Vector((0, y, h)))
                groove.append(max(g, 0.62 * d))
        m = len(verts) // n
        faces = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(m - 1) for i in range(n)]
        verts += [self.base(Vector((0, 0, -1.0))), mid + Vector((0, 0.50, 1.40))]
        groove += [0.0, 0.95]
        lo, hi = m * n, m * n + 1
        faces += [(lo, (i + 1) % n, i) for i in range(n)] + [(hi, (m - 1) * n + i, (m - 1) * n + (i + 1) % n) for i in range(n)]
        ob = from_mesh("hollow", verts, faces, "wood_dark")
        _fix_normals(ob)
        self.points, self.groove = verts, groove
        return ob

    def deep_index(self, b):
        return min(range(len(self.cols)), key=lambda i: abs(self.cols[i] - b)) // 4

    def flat(self, p):
        """Where a point of the wall lies on the picture of the wood: up along the ribs, and round."""
        z = (p.z - 10.95) / 2.40
        k = 1.0 - 0.20 * max(0.0, min(z, 1.0))
        x, y = p.x / (1.66 * k), (p.y + 1.05) / 2.15
        a = math.atan2(x, -y) % (2 * math.pi)
        b = a
        for _ in range(5):
            b = a - self.bend(b, p.z)
        return p.z if p.z < 12.9 else 12.9 + (p.z - 12.9) * 1.2 + max(0.0, 1.2 - math.hypot(x, y)), b * self.ROUND

    def knots(self):
        """What is left of the branches: a thick collar, and the rings of the years in it."""
        parts = []
        for i, (b, z, r) in enumerate(self.KNOTS):
            def wall(b, z):
                up = (z - 10.95) / 2.40
                out = math.sqrt(max(0.0, 1 - up * up))
                return self.base(Vector((math.sin(b) * out, -math.cos(b) * out, up)))

            c = (wall(b - 0.10, z) + wall(b + 0.10, z) + wall(b, z - 0.2) + wall(b, z + 0.2)) / 4
            inward = (wall(b + 0.10, z) - wall(b - 0.10, z)).cross(wall(b, z + 0.2) - wall(b, z - 0.2)).normalized()
            if inward.dot(Vector((0, -1.05, z)) - c) < 0:
                inward.negate()
            prof = [(1.22, -0.16, 0.6), (1.16, -0.02, 0.35), (1.02, 0.050, 0.0), (0.86, 0.040, 0.10), (0.79, -0.005, 0.60), (0.70, 0.022, 0.0), (0.58, 0.016, 0.15), (0.53, -0.018, 0.60),
                    (0.43, 0.006, 0.05), (0.31, -0.002, 0.25), (0.26, -0.040, 0.70), (0.0, -0.110, 0.92)]
            sides = 16 if r > 0.22 else 13
            q = lathe([(x * r, h * (0.6 + r)) for x, h, _ in prof], sides, "wood_dark", wobble=0.07)
            tone = [g for x, _, g in prof for _ in range(sides if x > 0 else 1)]
            q.data.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", np.array(tone, dtype=np.float32))
            layer = q.data.uv_layers.get("UVMap") or q.data.uv_layers.new(name="UVMap")
            for f in q.data.polygons:                                                          # the grain goes round, like the years
                g = math.atan2(f.center.y, f.center.x)
                for li in f.loop_indices:
                    v = q.data.vertices[q.data.loops[li].vertex_index].co
                    a = math.atan2(v.y, v.x) if v.xy.length > 1e-4 else g
                    a += 2 * math.pi * round((g - a) / (2 * math.pi))
                    layer.data[li].uv = (a * r * 0.6 + 1.7 * i, v.xy.length * 1.6)
            q["has_uv"], q["convex_edge"] = True, True
            _face_attr(q.data, "rnd", 0.62 + 0.05 * (i % 4))
            t = Vector((0, 0, 1)) - inward * inward.z
            t.normalize()
            s = t.cross(inward).normalized()
            q.matrix_world = Matrix.Translation(c + inward * 0.012) @ Matrix((s, t, inward)).transposed().to_4x4() @ Matrix.Rotation(0.5 * math.sin(3.7 * i), 4, "Z") @ Matrix.Diagonal((0.92, 1.18, 1.0, 1.0))
            apply(q)
            parts.append(q)
        return parts


def heart_tree():
    rng = random.Random(24)
    B = Bones()
    flesh = []

    def limb(ctrl, steps=3, n=12, bone=True):
        P = spline(ctrl, steps)
        pts, rad = [Vector(p[:3]) for p in P], [float(p[3]) for p in P]
        if bone:
            B.add(pts, rad)
        flesh.append(root(pts, rad, n, ridge=0.0))
        return pts, rad

    trunk = [(0, 0, -0.9, 3.15), (0, 0, 0.6, 2.72), (0.14, 0.1, 2.6, 2.34), (0.34, 0.2, 5.0, 2.20), (0.18, 0.26, 8.0, 2.40), (0.0, 0.32, 10.6, 2.60), (-0.16, 0.32, 13.4, 2.38), (0.06, 0.22, 15.8, 1.95),
             (0.40, 0.12, 18.0, 1.42), (0.60, 0.0, 20.2, 1.02), (0.42, 0.05, 22.0, 0.72), (0.80, 0.25, 23.6, 0.42), (0.74, 0.35, 24.9, 0.17)]
    T, _ = limb(trunk, 3, 20)

    def on_trunk(z):
        i = min(range(len(T)), key=lambda k: abs(T[k].z - z))
        return T[i]

    roots = []
    # ---- roots: high ones step away from the trunk and leave archways to walk through, low ones hug it
    for i, (az, z0, reach, r0, side) in enumerate([(-128, 4.9, 7.4, 0.92, 0.9), (-50, 5.3, 7.8, 0.95, -0.8), (6, 2.5, 6.2, 0.95, 0.5), (50, 4.7, 7.2, 0.88, 0.8), (97, 2.7, 6.0, 0.92, -0.6),
                                                   (143, 5.0, 7.6, 0.92, -0.9), (190, 2.4, 6.4, 0.95, 0.6), (-88, 1.35, 4.6, 0.62, 0.5)]):
        a = math.radians(az)
        d, t = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        if z0 > 4:
            path = [(1.0, z0 + 1.3, 0, 0.9), (2.3, z0 + 0.35, 0.05, 1.0), (4.0, z0 - 0.85, 0.25, 0.74), (5.5, z0 * 0.46, 0.5, 0.64), (reach * 0.90, 0.55, 0.8, 0.66), (reach * 1.10, -0.10, 1.1, 0.46), (reach * 1.36, -0.72, 1.5, 0.20)]
        else:
            path = [(1.0, z0 + 1.1, 0, 0.95), (2.2, z0 * 0.72, 0.0, 1.05), (3.4, z0 * 0.36 + 0.10, 0.2, 0.86), (reach * 0.80, 0.24, 0.6, 0.62), (reach, -0.06, 1.0, 0.44), (reach * 1.28, -0.62, 1.5, 0.18)]
        ctrl = []
        for r, z, s, k in path:
            p = d * r + t * (side * s + 0.25 * math.sin(r * 1.7 + i * 2))
            ctrl.append((p.x, p.y, z, r0 * k))
        P, R = limb(ctrl, 3, 12)
        roots.append((P, R))
        for sgn, at, L in ((1, 0.62, 2.6), (-1, 0.74, 2.0)):  # toes
            k = int(len(P) * at)
            f = (P[k + 1] - P[k])
            f.z = 0
            f = (Matrix.Rotation(sgn * rng.uniform(0.6, 0.9), 3, "Z") @ f.normalized())
            q = P[k]
            limb([(q.x, q.y, q.z, R[k] * 0.72), (q.x + f.x * L * 0.45, q.y + f.y * L * 0.45, min(q.z * 0.4, 0.22), R[k] * 0.58), (q.x + f.x * L * 0.8, q.y + f.y * L * 0.8, -0.02, R[k] * 0.42), (q.x + f.x * L * 1.2, q.y + f.y * L * 1.2, -0.55, R[k] * 0.16)], 2, 9)

    # ---- limbs: they leave low, wander, then lift at the ends. Every end carries a mass of leaves.
    tips, limbs, wood = [], [], []

    def grow(az, z0, reach, rise, r0, forks, bend, leaf_r):
        a = math.radians(az)
        d, t = Vector((math.cos(a), math.sin(a), 0)), Vector((-math.sin(a), math.cos(a), 0))
        s0 = on_trunk(z0)
        ctrl = []
        for k, f in enumerate((0.0, 0.10, 0.25, 0.42, 0.60, 0.80, 1.0)):
            out = reach * f
            z = z0 - 0.9 + rise * (0.62 * f + 0.38 * f ** 2.4) + 0.55 * math.sin(f * 7.0 + az) * (0.2 < f < 0.95) + 0.9 * min(1, f / 0.10)
            w = bend * math.sin(f * math.pi * 1.25) + 0.45 * math.sin(f * 9 + az * 0.7) * min(1, f * 3)
            p = s0 * (1 - min(1, f * 4)) + d * out + t * w
            r = r0 * (1.25 if k == 0 else 1.22 if k == 1 else 1.0 - 0.82 * f ** 0.85) if k < 6 else 0.17
            ctrl.append((p.x, p.y, z, max(0.17, r)))
        P, R = limb(ctrl, 3, 11)
        limbs.append((P, R))
        wood.append((len(flesh) - 1, 11, len(limbs) - 1, 0))
        stem = len(limbs) - 1
        tips.append((P[-1], leaf_r))
        for at, turn, L, up, lr in forks:
            k = int((len(P) - 1) * at)
            f = (P[k + 1] - P[k - 1]).normalized()
            f = Matrix.Rotation(math.radians(turn), 3, "Z") @ f
            f = Vector((f.x, f.y, 0)).normalized()
            g = Vector((-f.y, f.x, 0)) * (0.10 * L if turn > 0 else -0.10 * L)
            q, r = P[k], R[k]
            ctrl = [(q.x, q.y, q.z, r * 0.86), (*(q + f * L * 0.22 + Vector((0, 0, up * 0.10))), r * 0.74), (*(q + f * L * 0.55 + g + Vector((0, 0, up * 0.32))), r * 0.52 + 0.05), (*(q + f * L * 0.82 + g * 0.6 + Vector((0, 0, up * 0.68))), r * 0.30 + 0.07), (*(q + f * L + Vector((0, 0, up))), 0.16)]
            P2, R2 = limb(ctrl, 2, 9)
            limbs.append((P2, R2))
            wood.append((len(flesh) - 1, 9, stem, k))
            tips.append((P2[-1], lr))

    #     azimuth, height, reach, rise, radius, forks (where, turn, length, rise, leaf radius), sideways bend, leaf radius
    grow(8, 13.0, 13.6, 5.2, 1.02, [(0.40, 48, 6.0, 3.4, 3.4), (0.56, -46, 5.4, 1.6, 3.0), (0.76, 34, 4.0, 2.8, 2.8)], 0.9, 3.4)
    grow(60, 14.4, 12.8, 6.6, 0.95, [(0.44, -42, 5.4, 4.2, 3.4), (0.62, 44, 4.8, 2.2, 3.0)], -0.9, 3.5)
    grow(116, 12.9, 13.4, 5.4, 1.00, [(0.42, 44, 5.8, 3.0, 3.3), (0.60, -44, 5.0, 3.0, 3.1)], 0.9, 3.4)
    grow(173, 13.7, 14.2, 5.0, 1.05, [(0.38, -46, 6.2, 3.6, 3.5), (0.55, 46, 5.4, 2.0, 3.0), (0.76, -34, 4.0, 2.6, 2.7)], -1.0, 3.4)
    grow(-140, 15.7, 12.6, 5.6, 0.90, [(0.44, 40, 5.2, 3.6, 3.3), (0.64, -42, 4.4, 1.4, 2.7)], 0.8, 3.2)
    grow(-44, 15.9, 12.6, 5.4, 0.90, [(0.44, -40, 5.2, 3.6, 3.3), (0.64, 42, 4.4, 1.6, 2.7)], -0.8, 3.2)
    grow(-93, 17.0, 9.6, 5.4, 0.78, [(0.50, 42, 4.2, 3.0, 3.1), (0.55, -42, 4.2, 2.6, 3.0)], 0.5, 3.0)
    grow(34, 18.2, 7.8, 5.6, 0.70, [(0.52, -44, 3.8, 2.6, 3.6)], 0.5, 4.0)
    grow(146, 18.5, 7.6, 5.8, 0.70, [(0.52, 44, 3.8, 2.5, 3.6)], -0.5, 4.0)
    grow(-122, 19.4, 5.8, 5.2, 0.56, [], 0.4, 3.9)
    grow(-28, 19.8, 5.6, 5.3, 0.54, [], -0.4, 3.9)
    tips.append((T[-1], 4.5))
    main = [L for L in limbs if L[1][0] > 0.6 and abs(L[0][0].x) + abs(L[0][0].y) < 1.2]
    for (P, R), f, up, r in zip(main, (0.66, 0.70, 0.66, 0.66, 0.70, 0.70), (1.7, 1.9, 1.7, 1.7, 1.5, 1.5), (2.8, 2.9, 2.8, 2.8, 2.6, 2.6)):  # fill the crown between the ends
        q = P[int((len(P) - 1) * f)]
        tips.append((Vector((q.x, q.y, q.z + up)), r))

    # A branch that has gone well into the leaves does not come out again. From afar such a piece looked like a loose dark block between two masses of leaves.
    ends = []
    for (P, R), (at, sides, stem, fork) in zip(limbs, wood):
        inside = [i for i, q in enumerate(P) if any((c - q).length < r - 1.0 for c, r in tips)]
        end = min(inside[0] + 5, len(P)) if inside else len(P)
        if fork and fork >= ends[stem]:
            end = 0
        ends.append(end)
        if end < len(P):
            bpy.data.objects.remove(flesh[at], do_unlink=True)
            thin = [min(1.0, (end - 1 - i) / 6) for i in range(end)]  # it runs out into a twig: from the balcony one looks right up into the leaves
            flesh[at] = root(P[:end], [max(r * t ** 0.8, 0.13) for r, t in zip(R, thin)], sides, ridge=0.0) if end > 3 else None
    flesh = [f for f in flesh if f is not None]
    print("WOOD ends", [f"{e}/{len(P)}" for e, (P, R) in zip(ends, limbs)])

    # ---- swollen lip round the hollow, and struts under the balcony
    ring = []
    for i in range(17):
        a = 2 * math.pi * i / 16
        x, z = math.sin(a) * 1.70 * (1 - 0.16 * math.cos(a)), math.cos(a) * 2.42
        ring.append((x, 0.30 - math.sqrt(2.58 ** 2 - x * x), 10.88 + z, 0.44 + 0.07 * math.sin(3 * a + 0.5)))
    lip = limb(ring, 1, 9, bone=False)
    for sx in (-1, 1):
        limb([(sx * 0.55, -1.5, 5.8, 0.66), (sx * 0.95, -2.6, 6.75, 0.56), (sx * 1.45, -3.5, 7.65, 0.46), (sx * 1.80, -4.0, 8.52, 0.40)], 2, 9)

    B.freeze()
    skin = join(flesh, "skin")
    skin = remesh(skin, 0.15, 5)
    # carve the bark: rounded ridges with sharp valleys, turning slowly round the trunk
    me = skin.data
    co = np.array([v.co for v in me.vertices])
    nm = np.array([v.normal for v in me.vertices])
    seg, along, th, r = [np.concatenate(x) for x in zip(*[B.find(co[i:i + 4000]) for i in range(0, len(co), 4000)])]
    count = np.maximum(3, np.round(2 * math.pi * np.where(B.k[seg] == 0, 2.0, 0.62) / 0.80))
    wander = np.array([noise.noise(Vector((c[0] * 0.55, c[1] * 0.55, c[2] * 0.22))) for c in co])
    crease = np.abs(np.sin(0.5 * count * (th + 0.055 * along) + 2.6 * wander)) ** 0.55
    lumps = np.array([noise.noise(Vector(c) * 0.42) for c in co])
    amp = np.clip(0.115 * r ** 0.75, 0.0, 0.20)
    co += nm * (amp * (crease - 0.62) * 1.7 + 0.16 * lumps * np.clip(r, 0, 1.2))[:, None]
    me.vertices.foreach_set("co", co.astype(np.float32).ravel())
    m = skin.modifiers.new("dec", "DECIMATE")
    m.ratio = 7150 / sum(len(p.vertices) - 2 for p in me.polygons)
    apply(skin)
    _tag(skin, "bark")

    # ---- the hollow: an egg shaped room with a level floor
    egg = ball(1.0, (0, 0, 0), (1, 1, 1), "wood_dark", 3, 0.05, 2.0, 3)

    def room(p):
        x, y, z = p
        k = 1.0 - 0.20 * max(0, z)
        return Vector((x * 1.66 * k, y * 2.15 - 1.05, max(z * 2.40 + 10.95, 8.965)))

    deform(egg, room)
    _fix_normals(egg)
    core = dup(egg)  # the solid trunk gets the same room
    bpy.data.objects.remove(egg, do_unlink=True)
    lump = Vector((3 * 7.3, 3 * 3.1, 3 * 5.7))
    hollow = Hollow(lambda v: room(v * (1 + 0.05 * noise.noise(v * 2.0 + lump))))   # the same egg, for what one sees
    dice = random.getstate()   # what follows keeps its old random numbers
    egg = hollow.sheet()
    random.setstate(dice)
    cut_m = skin.modifiers.new("b", "BOOLEAN")
    cut_m.object, cut_m.operation, cut_m.solver, cut_m.material_mode = egg, "DIFFERENCE", "EXACT", "TRANSFER"
    apply(skin)
    bpy.data.objects.remove(egg, do_unlink=True)

    # ---- grain runs along every limb
    me = skin.data
    centre = np.array([p.center for p in me.polygons])
    fseg, _, fth, _ = [np.concatenate(x) for x in zip(*[B.find(centre[i:i + 4000]) for i in range(0, len(centre), 4000)])]
    co = np.array([v.co for v in me.vertices])
    layer = me.uv_layers.get("UVMap") or me.uv_layers.new(name="UVMap")
    dark = [i for i, mt in enumerate(me.materials) if mt and mt.name == "wood_dark"]
    rad = {k: float(np.mean(B.ra[B.k == k])) for k in range(B.n)}
    for p in me.polygons:
        i = fseg[p.index]
        A, D = B.a[i], B.b[i] - B.a[i]
        L = np.linalg.norm(D)
        for li in p.loop_indices:
            v = co[me.loops[li].vertex_index] - A
            s = v @ D / L
            q = v - D / L * s
            t = math.atan2(q @ B.w[i], q @ B.u[i])
            t += 2 * math.pi * round((fth[p.index] - t) / (2 * math.pi))
            layer.data[li].uv = (B.s[i, 0] + s, t * rad[int(B.k[i])])
        if p.material_index in dark:
            _, mid = hollow.flat(p.center)
            for li in p.loop_indices:
                along, across = hollow.flat(me.vertices[me.loops[li].vertex_index].co)
                whole = 2 * math.pi * hollow.ROUND
                layer.data[li].uv = (along, across + whole * round((mid - across) / whole))
    # the furrows between the ribs are dark, and so is the shaft above them
    near = KDTree(len(hollow.points))
    for i, q in enumerate(hollow.points):
        near.insert(q, i)
    near.balance()
    dusk, outer = np.zeros(len(me.vertices), np.float32), {i for p in me.polygons if p.material_index not in dark for i in p.vertices}
    for p in me.polygons:
        if p.material_index in dark:
            for i in p.vertices:
                if i not in outer:
                    dusk[i] = hollow.groove[near.find(me.vertices[i].co)[1]]
    me.attributes.new("dusk", "FLOAT", "POINT").data.foreach_set("value", dusk)
    inside = {i for p in me.polygons if p.material_index in dark for i in p.vertices} - outer
    me.attributes.new("wear", "FLOAT", "POINT").data.foreach_set("value", np.array([0.35 if i in inside else 1.0 for i in range(len(me.vertices))], dtype=np.float32))
    skin["has_uv"] = True
    skin["convex_edge"] = True

    # ---- moss on everything that faces the sky, thick on the roots, thin higher up
    def damp(p, n):
        if abs(p.x) < 1.95 and -3.2 < p.y < 1.3 and 8.7 < p.z < 13.8:
            return -1.0
        ragged = 0.34 * noise.noise(p * 2.6 + Vector((0, 7, 2))) + 0.20 * noise.noise(p * 5.1)  # it creeps along the furrows, no edge is straight
        return 0.95 * n.z + 0.62 * noise.noise(p * 0.42 + Vector((3, 1, 0))) + 0.30 * noise.noise(p * 1.3) + ragged - 0.50 - 0.20 * min(1, max(0, p.z - 3) / 9) + 0.16 * max(0, 1 - p.z / 2.5)

    parts = [skin, coat(dup(skin), damp, 0.10, "nest_moss", sub=1, seed=4)]
    kids = {}
    dice = random.getstate()
    parts += hollow.knots()
    random.setstate(dice)

    # ---- giant brackets to climb on: 3.0, 4.6 and 6.0 m, then the balcony of the hollow at 9.0 m
    for name, cx, cy, z, az, R, W, H, sd in (("col_ledge_1", 1.86, -1.42, 3.0, -36, 2.55, 1.85, 0.62, 3), ("col_ledge_2", 0.75, -1.98, 4.6, -74, 2.00, 1.45, 0.52, 8),
                                             ("col_ledge_3", -1.86, -1.22, 6.0, -150, 2.65, 1.90, 0.62, 5), ("col_balcony", 0.0, -1.75, 9.0, -90, 4.75, 3.55, 1.15, 2)):
        q, slab = bracket(cx, cy, z, math.radians(az), R, W, H, sd, 17 if R > 3 else 12)
        parts.append(q)
        kids[name] = dict(parts=[slab])
        xs = [slab.matrix_world @ v.co for v in slab.data.vertices]
        print("LEDGE", name, z, "x", round(min(v.x for v in xs), 2), round(max(v.x for v in xs), 2), "y", round(min(v.y for v in xs), 2), round(max(v.y for v in xs), 2))
    for x, y, r, sd in ((-1.75, -2.25, 0.52, 1), (1.80, -2.20, 0.46, 2), (-2.35, -2.05, 0.34, 3), (2.3, -1.95, 0.38, 4)):  # moss cushions where the balcony meets the bark
        parts.append(ball(r, (x, y, 9.0), (1.25, 1.0, 0.62), "moss", 2, 0.35, 1.5, sd))
    parts.append(tufts([(-2.6, -3.1, 9.0, 1.0), (2.75, -2.75, 9.0, 1.2), (-1.9, -2.9, 9.0, 0.8), (2.6, -2.4, 3.0, 0.8), (-2.7, -2.3, 6.0, 0.9)], 21, 0.42))

    # ---- ivy
    low = sorted(limbs, key=lambda L: L[0][0].z)
    n = 0
    for (P, R), f, L in zip([low[0], low[1], low[2], low[3], main[4], main[5], main[0], main[3]], (0.46, 0.55, 0.50, 0.58, 0.55, 0.52, 0.78, 0.74), (4.6, 3.6, 5.2, 4.0, 4.4, 5.0, 3.2, 3.6)):
        i = int((len(P) - 1) * f)
        n += 1
        parts += vine(P[i] - Vector((0, 0, R[i] * 0.72)), L, n)

    # ---- the heart
    heart = (0.0, -0.75, 10.55)
    kids["heart"] = dict(parts=heart_seed(heart), pivot=heart)

    # ---- collision: solid trunk with a room in it, roots you can walk between, limbs you can land on
    def pillar(points, sides=10):
        return loft([[(x + math.cos(2 * math.pi * i / sides) * r, y + math.sin(2 * math.pi * i / sides) * r, z) for i in range(sides)] for x, y, z, r in points], "stone")

    # The room and its lip are cut like the ones one sees. When the solid opening was wider than the bark, people stood with half their body in it
    # and the camera took the view through the wood for free.
    stem = pillar([(0.15, 0.27, 8.6, 2.50), (0.09, 0.30, 9.6, 2.60), (0.0, 0.32, 10.6, 2.68), (-0.10, 0.32, 12.2, 2.56), (-0.16, 0.32, 13.6, 2.42)], 16)
    cut_m = stem.modifiers.new("b", "BOOLEAN")
    cut_m.object, cut_m.operation, cut_m.solver = core, "DIFFERENCE", "EXACT"
    apply(stem)
    bpy.data.objects.remove(core, do_unlink=True)
    lip = loft([[c + (u * math.cos(a) + w * math.sin(a)) * r * 1.05 for a in [2 * math.pi * i / 7 for i in range(7)]] for (c, t, u, w), r in zip(frame(lip[0]), lip[1])], "stone")
    kids["col_trunk"] = dict(parts=[pillar([(0, 0, -0.9, 3.15), (0.05, 0.05, 1.0, 2.76), (0.2, 0.15, 3.0, 2.44), (0.34, 0.2, 5.0, 2.33), (0.16, 0.26, 8.95, 2.52)], 14), stem, lip,
                                    pillar([(-0.12, 0.32, 13.4, 2.4), (0.06, 0.22, 15.8, 1.95), (0.5, 0.05, 19.2, 1.2), (0.42, 0.05, 22.0, 0.7), (0.74, 0.35, 24.6, 0.25)], 8)])
    # The solid roots follow the bark and the moss that one sees. Round ones were up to twenty centimetres off, and people sank into the moss or hung beside it.
    seen = []
    for q in parts[:2]:
        q.data.calc_loop_triangles()
        seen.append(BVHTree.FromPolygons([q.matrix_world @ v.co for v in q.data.vertices], [tuple(t.vertices) for t in q.data.loop_triangles]))

    def surface(c, d, r):
        """How far from the middle of a root its outermost skin is, looking along d."""
        far = 0.0
        for tree in seen:
            at, left = c + d * r * 1.65, r * 1.35
            while left > 0:
                hit, n, _, dist = tree.ray_cast(at, -d, left)
                if hit is None:
                    break
                if n.dot(d) > 0.05:  # from outside. What is seen from behind is the wall of a neighbour
                    far = max(far, (hit - c).dot(d))
                    break
                at, left = hit - d * 0.01, left - dist - 0.01
        return min(max(far - 0.015, r * 0.80), r * 1.55) if far > 0 else r

    def bark(P, R, sides=11):
        fine, wide = [], []
        for i, (a, b) in enumerate(zip(P, P[1:])):
            n = max(1, round((b - a).length / 0.34))
            fine += [a.lerp(b, k / n) for k in range(n)]
            wide += [R[i] + (R[i + 1] - R[i]) * k / n for k in range(n)]
        fine.append(P[-1])
        wide.append(R[-1])
        rows = []
        for (c, t, u, w), r in zip(frame(fine), wide):
            ds = [u * math.cos(2 * math.pi * i / sides) + w * math.sin(2 * math.pi * i / sides) for i in range(sides)]
            out = [surface(c, d, r) for d in ds]
            rows.append([c + d * (0.7 * o + 0.15 * out[i - 1] + 0.15 * out[(i + 1) % sides]) for i, (d, o) in enumerate(zip(ds, out))])
        return loft(rows, "stone")

    kids["col_roots"] = dict(parts=[bark(P, R) for P, R in roots])
    # Nobody walks through the seed any more. The camera may look through it (col_rail), then it thins out.
    kids["col_rail_seed"] = dict(parts=[loft([[(math.cos(2 * math.pi * i / 8) * r, -0.75 + math.sin(2 * math.pi * i / 8) * r, 10.55 + h) for i in range(8)] for h, r in ((-0.62, 0.08), (-0.36, 0.34), (0.0, 0.42), (0.40, 0.22), (0.60, 0.04))], "stone")])
    kids["col_limbs"] = dict(parts=[loft([[c + (u * math.cos(a) + w * math.sin(a)) * r for a in [2 * math.pi * i / 5 for i in range(5)]] for (c, t, u, w), r in zip(frame(P[::3]), R[::3])], "stone") for P, R in main])
    out = [[round(p.x, 2), round(p.y, 2), round(p.z, 2), r] for p, r in tips]
    with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "heart_tree_tips.json"), "w") as f:
        json.dump(out, f, indent=1)
    print(f"TIPS {len(out)} -> heart_tree_tips.json")
    finish_solid("heart_tree", G, parts, kids, ao_dist=4.0, smooth=50, rays=20)


REG = {"rock_a": rock_a, "rock_b": rock_b, "rock_c": rock_c, "rock_d": rock_d, "rock_e": rock_e, "rock_f": rock_f,
       "boulder_a": boulder_a, "boulder_b": boulder_b, "boulder_c": boulder_c,
       "cliff_a": cliff_a, "cliff_b": cliff_b, "cliff_c": cliff_c, "cliff_d": cliff_d,
       "sea_stack_a": sea_stack_a, "sea_stack_b": sea_stack_b, "sea_arch": sea_arch,
       "floating_rock_a": floating_rock_a, "floating_rock_b": floating_rock_b, "floating_rock_c": floating_rock_c,
       "pebble_cluster": pebble_cluster, "stepping_stone": stepping_stone,
       "mushroom_a": mushroom_a, "mushroom_b": mushroom_b, "mushroom_c": mushroom_c, "mushroom_bounce": mushroom_bounce,
       "crystal_a": crystal_a, "crystal_b": crystal_b, "crystal_c": crystal_c,
       "shell_a": shell_a, "shell_b": shell_b, "starfish": starfish, "lily_pad_a": lily_pad_a, "lily_pad_b": lily_pad_b,
       "acorn": acorn, "apple": apple, "pumpkin": pumpkin, "cabbage": cabbage, "carrot_tuft": carrot_tuft, "coconut": coconut, "snowball": snowball,
       "stump": stump, "fallen_log": fallen_log, "heart_tree": heart_tree}

if __name__ == "__main__":
    build(REG)
