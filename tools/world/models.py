"""The true shape of every model that can be placed, read straight from its FBX file. Used by the checks in dress_island.py.

All numbers are in the model's own axes as Unity shows them: x right, y up, z forward, metres.
"""
import functools
import glob
import math
import os
import re
import struct
import zlib

import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
FILES = {os.path.basename(f)[:-4]: f for f in glob.glob(os.path.join(ROOT, "Assets", "Art", "Models", "**", "*.fbx"), recursive=True)}
TYPES = {"f": "<f4", "d": "<f8", "l": "<i8", "i": "<i4", "b": "u1", "c": "u1"}
PLAIN = {"Y": "<h", "C": "<?", "I": "<i", "F": "<f", "D": "<d", "L": "<q"}


def _nodes(d):
    head = ("<QQQ", 24) if struct.unpack_from("<I", d, 23)[0] >= 7500 else ("<III", 12)

    def node(p):
        end, count, size = struct.unpack_from(head[0], d, p)
        p += head[1]
        name = d[p + 1:p + 1 + d[p]].decode("latin1")
        p += 1 + d[p]
        if end == 0:
            return None, p
        values, q = [], p
        for _ in range(count):
            t = chr(d[q])
            q += 1
            if t in PLAIN:
                values.append(struct.unpack_from(PLAIN[t], d, q)[0])
                q += struct.calcsize(PLAIN[t])
            elif t in "SR":
                n = struct.unpack_from("<I", d, q)[0]
                values.append(d[q + 4:q + 4 + n])
                q += 4 + n
            else:
                _, packed, n = struct.unpack_from("<III", d, q)
                raw = d[q + 12:q + 12 + n]
                values.append(np.frombuffer(zlib.decompress(raw) if packed else raw, TYPES[t]))
                q += 12 + n
        p += size
        kids = []
        while p < end:
            k, p = node(p)
            if k is None:
                break
            kids.append(k)
        return (name, values, kids), end

    p, out = 27, []
    while p < len(d):
        k, p = node(p)
        if k is None:
            break
        out.append(k)
    return out


def _kid(n, name):
    return next((k for k in n[2] if k[0] == name), None)


def _numbers(n):
    p = _kid(n, "Properties70")
    return {q[1][0].decode(): q[1][4:] for q in p[2]} if p else {}


def _turn(r):
    out = np.eye(3)
    for k, a in enumerate(math.radians(v) for v in r):
        c, s = math.cos(a), math.sin(a)
        m = np.eye(3)
        i, j = (k + 1) % 3, (k + 2) % 3
        m[i, i] = m[j, j] = c
        m[j, i], m[i, j] = s, -s
        out = m @ out
    return out


class Model:
    """points and corners (three per triangle) of the finest level, low and high end of the box, triangles per level."""

    def __init__(self, name):
        top = _nodes(open(FILES[name], "rb").read())
        objects, links = (next(n for n in top if n[0] == k) for k in ("Objects", "Connections"))
        unit = _numbers(next(n for n in top if n[0] == "GlobalSettings"))["UnitScaleFactor"][0] / 100.0
        nodes, shapes = {}, {}
        for n in objects[2]:
            if n[0] == "Model":
                q, m = _numbers(n), np.eye(4)
                m[:3, :3] = _turn(q.get("PreRotation", (0, 0, 0))) @ _turn(q.get("Lcl Rotation", (0, 0, 0))) @ np.diag(q.get("Lcl Scaling", (1, 1, 1)))
                m[:3, 3] = q.get("Lcl Translation", (0, 0, 0))
                nodes[n[1][0]] = (n[1][1].split(b"\0")[0].decode(), m)
            elif n[0] == "Geometry" and _kid(n, "Vertices"):
                shapes[n[1][0]] = (np.asarray(_kid(n, "Vertices")[1][0], float).reshape(-1, 3), np.asarray(_kid(n, "PolygonVertexIndex")[1][0]))
        parent, owner = {}, {}
        for c in links[2]:
            if c[1][0] == b"OO" and c[1][1] in nodes:
                parent[c[1][1]] = c[1][2]
            elif c[1][0] == b"OO" and c[1][1] in shapes and c[1][2] in nodes:
                owner.setdefault(c[1][1], []).append(c[1][2])
        self.triangles, points, corners = {}, [], []
        for g, who in owner.items():
            for i in who:
                name_, m = nodes[i]
                if name_.startswith("col_"):
                    continue
                up = i
                while parent.get(up) in nodes:
                    up = parent[up]
                    m = nodes[up][1] @ m
                level = int((re.search(r"_LOD(\d)$", name_) or [0, 0])[1])
                v, index = shapes[g]
                ends = np.flatnonzero(index < 0)
                self.triangles[level] = self.triangles.get(level, 0) + len(index) - 2 * len(ends)
                if level:
                    continue
                p = (v @ m[:3, :3].T + m[:3, 3]) * unit * (-1, 1, 1)  # Unity mirrors x
                index = np.where(index < 0, -index - 1, index)
                first = np.concatenate([[0], ends[:-1] + 1])
                fan = [(a, a + k, a + k + 1) for a, b in zip(first, ends) for k in range(1, b - a)]
                points.append(p)
                corners.append(p[index[np.array(fan)]])
        self.points, self.corners = np.vstack(points), np.vstack(corners)
        self.lo, self.hi = self.points.min(0), self.points.max(0)

    @functools.cached_property
    def faces(self):
        """Middle, outward direction and area of every triangle."""
        c = self.corners
        n, mid = np.cross(c[:, 1] - c[:, 0], c[:, 2] - c[:, 0]), c.mean(1)
        twice = np.linalg.norm(n, axis=1)
        n = n / np.maximum(twice, 1e-12)[:, None]
        if ((mid - mid.mean(0)) * n * twice[:, None]).sum() < 0:
            n = -n
        return mid, n, twice / 2

    def foot(self, high=0.12):
        """Points of its underside: what should touch the ground."""
        return self.points[self.points[:, 1] < max(high, self.lo[1] + 0.1)]

    def top(self, x, z):
        """Highest surface over a point, and how steep it is there (1 is level). None beside the model."""
        a, b, c = self.corners[:, 0], self.corners[:, 1], self.corners[:, 2]
        d = (b[:, 2] - c[:, 2]) * (a[:, 0] - c[:, 0]) + (c[:, 0] - b[:, 0]) * (a[:, 2] - c[:, 2])
        d = np.where(np.abs(d) < 1e-9, np.nan, d)
        u = ((b[:, 2] - c[:, 2]) * (x - c[:, 0]) + (c[:, 0] - b[:, 0]) * (z - c[:, 2])) / d
        v = ((c[:, 2] - a[:, 2]) * (x - c[:, 0]) + (a[:, 0] - c[:, 0]) * (z - c[:, 2])) / d
        with np.errstate(invalid="ignore"):
            hit = np.flatnonzero((u >= 0) & (v >= 0) & (u + v <= 1))
        if not len(hit):
            return None
        y = u[hit] * a[hit, 1] + v[hit] * b[hit, 1] + (1 - u[hit] - v[hit]) * c[hit, 1]
        k = hit[int(y.argmax())]
        n = np.cross(b[k] - a[k], c[k] - a[k])
        return float(y.max()), float(abs(n[1]) / max(np.linalg.norm(n), 1e-9))


@functools.lru_cache(None)
def model(name):
    return Model(name)
