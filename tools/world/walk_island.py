"""Walks the main ways of the finished island in numbers: what comes into reach, what is in view, and where nothing happens.

    python3 tools/world/walk_island.py                  # one line for every way, then the dull stretches
    python3 tools/world/walk_island.py --all            # every sample
    python3 tools/world/walk_island.py --world FOLDER   # the same for other world files, to compare before and after

Something new is a scene (built things that stand together), water, a clearing, a flower drift, a lone giant tree or a big group of rocks that
comes within reach and in sight for the first time on this walk. Lanterns, fences, bushes, trunks and stumps do not count: they repeat.
"""
import json
import math
import os
import sys

import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
N, SIZE, HALF, BASE_Y, RANGE = 1025, 768.0, 384.0, -32.0, 208.0
REACH, STEP, EYE = 25.0, 10.0, 1.7
WALKS = [  # name, legs: a path, or a path with "-" in front to walk it the other way
    ("pier to village", ["harbour"]), ("village to windmill", ["windmill_road"]), ("windmill to pasture", ["pasture_path"]), ("village to stones", ["north_road"]),
    ("stones to lake gate", ["lake_road"]), ("stones to giant tree", ["forest_road"]), ("giant tree to ruins", ["ruins_path"]), ("giant tree to cherry grove", ["cherry_path"]),
    ("cherry grove to camp", ["ridge_path"]), ("stones to camp", ["mountain_road"]), ("camp to hot spring and summit", ["mountain_trail"]), ("lake to viewpoint", ["lake_shore"]),
    ("village to beach and lighthouse", ["beach_road"]), ("north road to mill", ["mill_road"]), ("mill to beach", ["mill_lane"]),
]
PLAIN = {"lantern_stone", "lantern_post", "fence", "stone_wall", "bunting", "stepping_stone", "pier_straight", ""}
MARKS = {"windmill": 16, "lighthouse": 24, "summit": 6, "giant_tree": 22, "plaza": 7, "sluice": 6, "stones": 3}  # what one steers by, and how high it is


class World:
    def __init__(self, folder):
        self.island = json.load(open(os.path.join(folder, "island.json")))
        self.dress = json.load(open(os.path.join(folder, "dressing.json")))
        self.h = np.fromfile(os.path.join(folder, "height.bytes"), "<u2").reshape(N, N) / 65535 * RANGE + BASE_Y
        self.place = {p["name"]: np.array([p["x"], p["y"], p["z"]]) for p in self.island["places"]}
        self.path = {p["name"]: np.array([[q["x"], q["y"], q["z"]] for q in p["points"]]) for p in self.island["paths"]}
        self.river = np.array([[q["x"], q["y"], q["z"], q["w"]] for q in self.island["river"]])
        from PIL import Image
        self.flowers = np.asarray(Image.open(os.path.join(folder, "grass.png")))[::-1, :, 3] / 255.0
        self.nature = self.island["items"] + self.dress["plants"]
        self.at = np.array([[i["x"], i["y"], i["z"]] for i in self.nature])
        self.name = np.array([i["n"] for i in self.nature])
        self.big = np.array([i["s"] for i in self.nature])
        self.tree = np.char.startswith(self.name, "tree_")
        self.scenes = self._scenes()

    def ground(self, x, z):
        gx, gz = np.clip((np.asarray(x, float) + HALF) / SIZE * (N - 1), 0, N - 1.001), np.clip((np.asarray(z, float) + HALF) / SIZE * (N - 1), 0, N - 1.001)
        i, j = gx.astype(int), gz.astype(int)
        u, v = gx - i, gz - j
        return (self.h[j, i] * (1 - u) + self.h[j, i + 1] * u) * (1 - v) + (self.h[j + 1, i] * (1 - u) + self.h[j + 1, i + 1] * u) * v

    def _scenes(self):
        """Built things that stand within 7 m of each other are one scene. So are giant trees on their own and big groups of rocks."""
        p = [q for q in self.dress["props"] if q["n"] not in PLAIN or q["use"]]
        at = np.array([[q["x"], q["y"], q["z"]] for q in p])
        own = list(range(len(p)))

        def top(i):
            while own[i] != i:
                own[i] = own[own[i]]
                i = own[i]
            return i

        for i in range(len(p)):
            for j in np.flatnonzero(np.hypot(at[i + 1:, 0] - at[i, 0], at[i + 1:, 2] - at[i, 2]) < 7.0) + i + 1:
                own[top(int(j))] = top(i)
        groups = {}
        for i in range(len(p)):
            groups.setdefault(top(i), []).append(i)
        out = []
        for g in groups.values():
            names = [p[i]["n"] or p[i]["use"] for i in g]
            out.append(("scene", max(set(names), key=lambda n: (n in ("windmill", "lighthouse", "gazebo", "watermill", "heart_tree"), -names.count(n), n)) + (f" +{len(g) - 1}" if len(g) > 1 else ""), at[g]))
        trees = self.at[self.tree]
        for i in np.flatnonzero((self.name == "tree_oak_big") & (self.big > 1.0)):
            if (np.hypot(trees[:, 0] - self.at[i, 0], trees[:, 2] - self.at[i, 2]) < 13).sum() <= 2:
                out.append(("tree", "lone oak", self.at[i][None]))
        for i in np.flatnonzero((self.name == "boulder_c") & (self.big > 1.0)):
            out.append(("rock", "great boulder", self.at[i][None]))
        return out

    def sees(self, a, b, lift=1.0):
        """No hill between eye a and point b."""
        t = np.linspace(0.04, 0.96, 24)
        x, y, z = (a[k] + (b[k] - a[k]) * t for k in range(3))
        return bool((self.ground(x, z) < y + lift * t).all())

    def flower(self, x, z):
        i = np.clip(((np.asarray(x) + HALF) / SIZE * 1024).astype(int), 0, 1023)
        j = np.clip(((np.asarray(z) + HALF) / SIZE * 1024).astype(int), 0, 1023)
        return self.flowers[j, i]


def steps(world, legs, every=STEP):
    p = np.vstack([world.path[leg.lstrip("-")][::-1 if leg[0] == "-" else 1] for leg in legs])
    run = np.concatenate([[0], np.cumsum(np.hypot(np.diff(p[:, 0]), np.diff(p[:, 2])))])
    m = np.arange(0, run[-1], every)
    return m, np.stack([np.interp(m, run, p[:, k]) for k in range(3)], 1), run[-1]


def walk(world, legs):
    """For every sample: what is new, how much is in reach, and how full the view ahead and the view back are."""
    m, at, length = steps(world, legs)
    seen, rows = set(), []
    calm = 9
    for k, p in enumerate(at):
        ahead = at[min(k + 1, len(at) - 1)] - at[max(k - 1, 0)]
        yaw = math.atan2(ahead[0], ahead[2])
        eye = np.array([p[0], world.ground(p[0], p[2]) + EYE, p[2]])
        new, reach = [], 0
        for s, (kind, name, pts) in enumerate(world.scenes):
            d = np.hypot(pts[:, 0] - p[0], pts[:, 2] - p[2])
            i = int(d.argmin())
            if d[i] > REACH or not world.sees(eye, pts[i] + [0, 1.0, 0]):
                continue
            reach += 1
            if s not in seen:
                seen.add(s)
                new.append(name)
        a = np.linspace(0, 2 * math.pi, 16, endpoint=False)
        ring = np.array([(p[0] + math.cos(t) * r, p[2] + math.sin(t) * r) for t in a for r in (6, 12, 18)])
        bloom = float(world.flower(ring[:, 0], ring[:, 1]).mean())
        if bloom > 0.30 and calm > 3:
            new.append("flower drift")
        calm = 0 if bloom > 0.30 else calm + 1
        river = np.hypot(world.river[:, 0] - p[0], world.river[:, 2] - p[2]).min() < 16
        lake = np.hypot((p[0] - 166) / 72, (p[2] - 32) / 58) < 1.12
        for wet, word in ((river, "river"), (lake, "lake")):
            if wet and word not in seen:
                seen.add(word)
                new.append(word)
        views = [view(world, eye, yaw + turn) for turn in (0, math.pi)]
        rows.append(dict(m=float(m[k]), x=float(p[0]), z=float(p[2]), new=new, reach=reach, ahead=views[0], back=views[1]))
    return rows, length


def view(world, eye, yaw):
    """Things a camera of the game sees that way within 70 m, in groups, and which landmarks stand over the horizon."""
    def inside(pts, far):
        d = np.hypot(pts[..., 0] - eye[0], pts[..., 2] - eye[2])
        a = np.abs((np.arctan2(pts[..., 0] - eye[0], pts[..., 2] - eye[2]) - yaw + math.pi) % (2 * math.pi) - math.pi)
        return (d > 1.5) & (d < far) & (a < math.radians(38))
    scenes = [name for kind, name, pts in world.scenes if inside(pts, 70).any() and world.sees(eye, pts[inside(pts, 70)][0] + [0, 1.2, 0])]
    trees = world.at[world.tree][inside(world.at[world.tree], 70)]
    trees = trees[[world.sees(eye, t + [0, 4, 0]) for t in trees[:60]] + [True] * max(len(trees) - 60, 0)] if len(trees) else trees
    marks = [k for k, up in MARKS.items() if inside(world.place[k][None], 420)[0] and world.sees(eye, world.place[k] + [0, up, 0])]
    d = np.hypot(trees[:, 0] - eye[0], trees[:, 2] - eye[2]) if len(trees) else np.zeros(0)
    layers = len({int(v > 12) + int(v > 30) for v in d}) + (len(marks) > 0)
    return dict(scenes=scenes, trees=len(trees), marks=marks, layers=layers)


# share of the screen height at which a model changes to its next level, as ImportRules sets them
SWITCH = (("tree_", (0.30, 0.105, 0.009)), ("bush", (0.16, 0.06, 0.011)), ("fern", (0.10, 0.045, 0.013)), ("heart_", (0.45, 0.18, 0.004)))
WHERE = {"plaza": (0, -196), "stones": (0, -28), "north road and mill road": (8, -112), "windmill": (-88, -183), "forest road and cherry path": (-203, 46), "lake gate": (112, -20), "mill": (94, -111), "camp": (2, 90),
         "cherry grove": (-140, 184), "beach road and mill lane": (134.5, -212.5), "forest gate": (-128, -8), "viewpoint": (232, 174)}


def load(world, spots):
    """Triangles of the heaviest view from every spot (eight directions). An estimate to compare two islands with, not a measurement: plants use their own levels
    of detail, for all other models Unity makes levels at import, and here they simply lose triangles in step with their size on the screen (a far cliff has about
    100 instead of 4,000, see ImportRules). Grass, people, shadows and what hides behind a hill are not taken into account."""
    from models import model
    things = world.nature + [p for p in world.dress["props"] if p["n"]]
    kinds = sorted({t["n"] for t in things})
    size, tris, at_share, made = np.zeros(len(kinds)), np.zeros((len(kinds), 4)), np.zeros((len(kinds), 3)), np.zeros(len(kinds), bool)
    for k, n in enumerate(kinds):
        m = model(n)
        size[k] = (m.hi - m.lo).max()
        last = max(m.triangles)
        made[k] = last == 0
        tris[k, :3] = [m.triangles.get(min(q, last), 0) for q in range(3)]
        at_share[k] = next((v for start, v in SWITCH if n.startswith(start)), None) or ((0.0075,) * 3 if last == 0 else (0.2, 0.07, 0.009))
    kind = np.array([kinds.index(t["n"]) for t in things])
    built = np.arange(len(things)) >= len(world.nature)  # props vanish by their own rule, those longer than 6 m never
    p, s = np.array([[t["x"], t["y"], t["z"]] for t in things]), np.array([t["s"] or 1 for t in things])
    out = []
    for x, z in spots:
        dx, dz = p[:, 0] - x, p[:, 2] - z
        d = np.sqrt(dx * dx + dz * dz + (p[:, 1] - world.ground(x, z) - EYE) ** 2) + 0.5
        share = size[kind] * s / (2 * d * math.tan(math.radians(30)))
        level = (share[:, None] < at_share[kind]).sum(1)
        long = size[kind] * s
        level = np.where(built, np.where((share < np.clip(0.0132 / long, 0.006, 0.02)) & (long < 6), 3, np.minimum(level, 2)), level)
        t, a = tris[kind, level] * np.where(made[kind], np.clip(share / 0.5, 0.025, 1), 1), np.arctan2(dx, dz)
        out.append(max(float(t[np.abs((a - h + math.pi) % (2 * math.pi) - math.pi) < math.radians(48)].sum()) for h in np.arange(8) * math.pi / 4))
    return np.array(out)


def dull(rows, length, most=40.0):
    """Stretches in which nothing new comes within reach."""
    at = [0.0] + [r["m"] for r in rows if r["new"]] + [length]
    pos = {r["m"]: (round(r["x"]), round(r["z"])) for r in rows}
    return [(a, b, pos.get(a), pos.get(b)) for a, b in zip(at, at[1:]) if b - a > most]


def evenness(world, mask, box):
    """Clark and Evans: 1 is pure chance, above 1 is spread evenly, below 1 stands in groups."""
    from scipy.spatial import cKDTree
    x0, x1, z0, z1 = box
    p = world.at[mask][:, [0, 2]]
    p = p[(p[:, 0] > x0) & (p[:, 0] < x1) & (p[:, 1] > z0) & (p[:, 1] < z1)]
    if len(p) < 8:
        return len(p), float("nan")
    d = cKDTree(p).query(p, 2)[0][:, 1].mean()
    return len(p), float(d / (0.5 / math.sqrt(len(p) / ((x1 - x0) * (z1 - z0)))))


def report(world, every=False):
    total = dict(m=0.0, news=0, dull=0.0, thin=0, views=0, blind=0)
    print(f"{'way':34s}{'metres':>7s}{'new':>5s}{'per 100 m':>10s}{'longest gap':>12s}{'in reach':>9s}{'thin views':>11s}{'no landmark':>12s}{'heaviest view':>15s}")
    gaps = []
    for name, legs in WALKS:
        rows, length = walk(world, legs)
        news = sum(len(r["new"]) for r in rows)
        marks = [0.0] + [r["m"] for r in rows if r["new"]] + [length]
        thin = sum(len(r[k]["scenes"]) + (r[k]["trees"] > 0) + (r[k]["trees"] > 8) + len(r[k]["marks"]) < 3 for r in rows for k in ("ahead", "back"))
        blind = sum(not r["ahead"]["marks"] and not r["back"]["marks"] for r in rows)
        longest = max(b - a for a, b in zip(marks, marks[1:]))
        heavy = load(world, [(r["x"], r["z"]) for r in rows[::2]])
        print(f"{name:34s}{length:7.0f}{news:5d}{news / length * 100:10.1f}{longest:12.0f}{np.mean([r['reach'] for r in rows]):9.1f}{thin:6d} / {2 * len(rows):<3d}{blind:7d} / {len(rows):<3d}{heavy.max() / 1000:9.0f} k tris")
        total["heavy"] = max(total.get("heavy", 0), heavy.max())
        total["m"] += length; total["news"] += news; total["thin"] += thin; total["views"] += 2 * len(rows); total["blind"] += blind
        for a, b, p, q in dull(rows, length):
            total["dull"] += b - a
            gaps.append(f"  {name}: nothing new for {b - a:.0f} m, from {a:.0f} m {p or ''} to {b:.0f} m {q or ''}")
        if every:
            for r in rows:
                print(f"    {r['m']:4.0f} m ({r['x']:5.0f},{r['z']:5.0f}) reach {r['reach']} | ahead {len(r['ahead']['scenes'])} scenes {r['ahead']['trees']:3d} trees {','.join(r['ahead']['marks'])} | back {len(r['back']['scenes'])} scenes {r['back']['trees']:3d} trees {','.join(r['back']['marks'])} | new: {', '.join(r['new'])}")
    print(f"all ways: {total['m']:.0f} m, {total['news']} new things ({total['news'] / total['m'] * 100:.1f} per 100 m), {total['dull']:.0f} m of dull stretches, {total['thin']} of {total['views']} views thin, {total['blind']} samples without any landmark")
    print("\n".join(gaps) or "  no stretch longer than 40 m without something new")
    print("landmarks in sight at the crossings (hills count, trees do not):")
    for name, (x, z) in WHERE.items():
        eye = np.array([x, float(world.ground(x, z)) + EYE, z])
        seen = [k for k, up in MARKS.items() if math.hypot(world.place[k][0] - x, world.place[k][2] - z) > 14 and world.sees(eye, world.place[k] + [0, up, 0])]
        print(f"  {name:30s}{', '.join(seen) or 'none'}")
    print("spread (1 = chance, more = even, less = groups):")
    for label, mask, box in (("trees in the meadow", world.tree, (-110, 95, -110, 80)), ("bushes in the meadow", np.char.startswith(world.name, "bush"), (-110, 95, -110, 80)), ("rocks in the meadow", np.char.startswith(world.name, "rock_"), (-110, 95, -110, 80)),
                             ("trees in the west forest", world.tree, (-270, -150, -40, 110)), ("pines", world.tree, (-70, 90, 110, 170)), ("trees at the beach", world.tree, (90, 200, -225, -180))):
        n, r = evenness(world, mask, box)
        print(f"  {label:26s}{n:5d} things, {r:.2f}")
    return total


if __name__ == "__main__":
    folder = sys.argv[sys.argv.index("--world") + 1] if "--world" in sys.argv else os.path.join(ROOT, "Assets", "Art", "World")
    report(World(folder), "--all" in sys.argv)
