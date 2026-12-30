"""Set dressing: places houses, furniture, lanterns, boats and landmarks on the finished island.

    python3 tools/world/dress_island.py            # writes Assets/Art/World/dressing.json
    python3 tools/world/dress_island.py --preview  # also draws the result over the map (tools/art/previews/World/dress_*.png)
    python3 tools/world/dress_island.py --slopes   # also names everything that was turned or leaned to follow the slope it stands on

Run build_island.py first. World space is Unity's: x east, z north, metres. Yaw is a compass bearing: a model
with yaw 0 faces north, 90 east. The script complains about anything that floats, sinks, stands in water or blocks a path.
"""
import json
import math
import os
import sys

import numpy as np

from dress_play import play
from layout import *  # noqa: F403
from models import FILES, model

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "Assets", "Art", "World")
ISLAND = json.load(open(os.path.join(OUT, "island.json")))
H = np.fromfile(os.path.join(OUT, "height.bytes"), "<u2").reshape(N, N) / 65535 * HEIGHT_RANGE + BASE_Y
PLACE = {p["name"]: (p["x"], p["y"], p["z"]) for p in ISLAND["places"]}
PATH = {p["name"]: (p["width"], np.array([[q["x"], q["z"]] for q in p["points"]])) for p in ISLAND["paths"]}
RIVER_XZ = np.array([[q["x"], q["z"], q["w"], q["y"]] for q in ISLAND["river"]])

props, plants, notes = [], [], []
# how much room each solid thing takes (radius); used only for the checks
ROOM = {"house_a": 3.4, "house_b": 4.4, "house_c": 2.9, "house_d": 2.9, "boathouse": 3.2, "watermill": 3.2, "windmill": 3.4, "gazebo": 2.7, "well": 1.2, "market_stall_a": 1.5,
        "market_stall_b": 1.5, "tent": 1.5, "cart": 1.2, "haystack": 1.1, "swing": 1.4, "bell_shrine": 5.2, "heart_tree": 3.5, "ruin_tower": 3.6, "bench": 0.8, "log_seat": 0.7, "picnic_set": 0.9}
FLAT_OK = {"gate_arch", "ruin_arch", "bridge_wood", "bridge_stone", "wind_compass", "ruin_floor", "bunting", "stairs_stone", "bell_shrine", "campfire"}


def ground(x, z):
    gx, gz = (x + HALF) / SIZE * (N - 1), (z + HALF) / SIZE * (N - 1)
    i, j = int(np.clip(gx, 0, N - 2)), int(np.clip(gz, 0, N - 2))
    u, v = gx - i, gz - j
    return float((H[j, i] * (1 - u) + H[j, i + 1] * u) * (1 - v) + (H[j + 1, i] * (1 - u) + H[j + 1, i + 1] * u) * v)


def bearing(x, z, tx, tz):
    return math.degrees(math.atan2(tx - x, tz - z))


def off(x, z, deg, dist, side=0.0):
    """The point dist metres away toward a bearing, then side metres to its right."""
    a = math.radians(deg)
    return x + math.sin(a) * dist + math.cos(a) * side, z + math.cos(a) * dist - math.sin(a) * side


def put(n, x, z, yaw=0.0, id=None, dy=0.0, y=None, s=None, tilt=0.0, roll=0.0, use="", wet=False):
    s = s or SIZES.get(n, 1.0)
    gy = ground(x, z)
    if n and not wet and y is None:
        r = ROOM.get(n, 0.35)
        ring = [ground(x + math.cos(a) * r, z + math.sin(a) * r) for a in np.linspace(0, 2 * math.pi, 9)[:-1]]
        lo, hi = min(ring), max(ring)
        if hi - lo > 0.35 + r * 0.55:
            notes.append(f"steep: {n} at ({x:.0f}, {z:.0f}) ground varies {hi - lo:.1f} m")
        if r > 1:
            gy = gy * 0.5 + lo * 0.5
        if gy < 0.35:
            notes.append(f"wet: {n} at ({x:.0f}, {z:.0f}) stands at {gy:.1f} m")
        if n not in FLAT_OK and r < 6:
            for name, (w, p) in PATH.items():
                d = float(np.hypot(p[:, 0] - x, p[:, 1] - z).min())
                if d < w * 0.42 + min(r, 1.2) * 0.8:
                    notes.append(f"blocks {name}: {n} at ({x:.1f}, {z:.1f}), {d:.1f} m from its middle")
    group, _, name = (id or f"Props/{n}").partition("/")
    p = {"n": n, "id": f"{group}/{name or n}", "use": use, "x": round(x, 3), "y": (gy if y is None else y) + dy, "z": round(z, 3), "r": yaw % 360, "s": s, "tilt": tilt, "roll": roll, "abs": True}
    if n in DRAPED and y is None:
        p["y"] = ground(x, z)
    elif n and not (wet or dy or tilt or roll) and y is None and not n.startswith(AFLOAT + ROUND):
        settle(p)
    p.update({k: round(p[k], d) for k, d in (("y", 3), ("r", 2), ("tilt", 2), ("roll", 2))})
    props.append(p)


SIZES = {"signpost": 1.3}  # or nobody can read it from the path

# Nothing hangs in the air at one end. Loose things lean with the slope, up to so many degrees; wide ones turn along it, up to so many; and what then still
# has a corner over the ground is dug in.
LEANS = {"driftwood": 35, "crab_pot": 30, "crate": 22, "wheelbarrow": 20, "log_seat": 24, "crystal": 40, "pumpkin": 30, "basket_fruit": 22, "bench": 8, "beehive": 8, "picnic_set": 14, "stool": 12, "barrel": 9,
         "flower_pot": 12, "bucket": 14, "sack": 30, "haystack": 14, "chest": 14, "cart": 12, "campfire": 8, "mushroom": 25, "lantern_stone": 4, "net_rack": 8, "laundry_line": 4, "hammock": 4, "tent": 8}
TURNS = {"bench": 20, "laundry_line": 90, "hammock": 60, "net_rack": 60, "tent": 20}
ROUND = ("snowball",)  # rest on one point
follows = []  # what no longer stands exactly as its line says
DRAPED = ("picnic_set", "tent")  # stand upright at the height of the ground under their middle: Draped.cs lets the cloth follow the land. Each needs a bare spot in layout.FLOORS


def turned(yaw, tilt, roll):
    (ca, sa), (cb, sb), (cc, sc) = ((math.cos(math.radians(a)), math.sin(math.radians(a))) for a in (tilt, yaw, roll))
    return np.array([[cb, 0, sb], [0, 1, 0], [-sb, 0, cb]]) @ np.array([[1, 0, 0], [0, ca, -sa], [0, sa, ca]]) @ np.array([[cc, -sc, 0], [sc, cc, 0], [0, 0, 1]])


def settle(p):
    asked = p["r"]
    m = model(p["n"]).points * p["s"]
    low, high = m[:, 1].min(), m[:, 1].max()
    feet = m[m[:, 1] < low + (0.05 if p["n"] == "sack" else 0.12)]  # a sack has a round edge below, and that may show

    def over(yaw, tilt=0.0, roll=0.0):  # how high each foot is over the ground if the origin were at height 0
        f = feet @ turned(yaw, tilt, roll).T
        return f[:, 1] - grounds(p["x"] + f[:, 0], p["z"] + f[:, 2])

    if (over(p["r"]) + p["y"]).max() < 0.05:
        return
    way = next((v for k, v in TURNS.items() if p["n"].startswith(k)), 0)
    if way:
        p["r"] = min((p["r"] + a for a in range(-way, way + 1, 5)), key=lambda a: np.ptp(over(a)) + abs(a - p["r"]) * 0.001) % 360
    most = next((v for k, v in LEANS.items() if p["n"].startswith(k)), 0)
    if most:
        f = feet @ turned(p["r"], 0, 0).T
        kx, kz, _ = np.linalg.lstsq(np.c_[f[:, 0], f[:, 2], np.ones(len(f))], grounds(p["x"] + f[:, 0], p["z"] + f[:, 2]), rcond=None)[0]
        steep = math.hypot(kx, kz)
        k = min(1.0, math.tan(math.radians(most)) / max(steep, 1e-6))
        up = np.array([-kx * k, 1, -kz * k]) @ turned(p["r"], 0, 0)  # the way up, in the axes of the thing
        up /= np.linalg.norm(up)
        p["roll"], p["tilt"] = math.degrees(math.asin(-up[0])), math.degrees(math.atan2(up[2], up[1]))
    p["y"] = max(-over(p["r"], p["tilt"], p["roll"]).max() + 0.015, p["y"] - 0.4 * (high - low))
    round_ = (p["r"] - asked + 180) % 360 - 180
    lean = math.degrees(math.acos(min(1.0, turned(0, p["tilt"], p["roll"])[1, 1])))
    if abs(round_) > 4 or lean > 3:
        follows.append(f"{p['id']} ({p['n']}) at ({p['x']:.1f}, {p['z']:.1f}): " + ", ".join(([f"turned by {round_:.0f} degrees"] if abs(round_) > 4 else []) + ([f"leans by {lean:.0f}"] if lean > 3 else [])))


def aground(p, lean=11.0):
    """A boat on the beach: its keel follows the slope, it leans on its side, and no sand comes in."""
    m = model(p["n"]).points
    hull = m[np.abs(m[:, 0]) < 0.85]  # without the oars
    f = hull[hull[:, 1] < 0.05] @ turned(p["r"], 0, 0).T
    kx, kz, _ = np.linalg.lstsq(np.c_[f[:, 0], f[:, 2], np.ones(len(f))], grounds(p["x"] + f[:, 0], p["z"] + f[:, 2]), rcond=None)[0]
    up = np.array([-kx, 1, -kz]) @ turned(p["r"], 0, 0)
    up /= np.linalg.norm(up)
    p["roll"], p["tilt"] = round(math.degrees(math.asin(-up[0])) + lean, 2), round(math.degrees(math.atan2(up[2], up[1])), 2)
    a = hull @ turned(p["r"], p["tilt"], p["roll"]).T
    p["y"] = round(-float((a[:, 1] - grounds(p["x"] + a[:, 0], p["z"] + a[:, 2])).min()) - 0.05, 3)


def plant(n, x, z, s=1.0, yaw=None):
    plants.append({"n": n, "x": round(x, 3), "y": round(ground(x, z) - 0.12 * s, 3), "z": round(z, 3), "r": round((x * 37 + z * 91) % 360 if yaw is None else yaw, 1), "s": s, "t": 0.0})


def on_path(name, metres=None, near=None, side=0.0):
    """Point on a path, given metres from its start or the closest spot to near, with its direction."""
    w, p = PATH[name]
    if near is not None:
        i = int(np.hypot(p[:, 0] - near[0], p[:, 1] - near[1]).argmin())
    else:
        run = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(p, axis=0).T))])
        i = int(np.clip(np.searchsorted(run, metres), 0, len(p) - 1))
    a, b = p[max(i - 1, 0)], p[min(i + 1, len(p) - 1)]
    yaw = bearing(*a, *b)
    x, z = off(p[i][0], p[i][1], yaw, 0, side * (w / 2 + 0.75) if side else 0)
    return x, z, yaw


def beside(path, metres, side, extra=0.0):
    """A spot next to a path, and how uneven the ground is there."""
    x, z, yaw = on_path(path, metres, side=side)
    x, z = off(x, z, yaw, 0, side * extra)
    around = [ground(x + math.cos(a) * 0.8, z + math.sin(a) * 0.8) for a in np.linspace(0, 6, 7)]
    return x, z, yaw, max(around) - min(around)


def path_length(name):
    return float(np.hypot(*np.diff(PATH[name][1], axis=0).T).sum())


def line(n, pts, step, group, sink=0.04):
    """Repeats a piece that is step metres long along its own x axis, following the ground."""
    for (ax, az), (bx, bz) in zip(pts, pts[1:]):
        ln = math.hypot(bx - ax, bz - az)
        k = max(int(round(ln / step)), 1)
        for i in range(k):
            x0, z0, x1, z1 = (ax + (bx - ax) * i / k, az + (bz - az) * i / k, ax + (bx - ax) * (i + 1) / k, az + (bz - az) * (i + 1) / k)
            y0, y1 = ground(x0, z0), ground(x1, z1)
            yaw = math.degrees(math.atan2(-(z1 - z0), x1 - x0))
            put(n, (x0 + x1) / 2, (z0 + z1) / 2, yaw, group, y=(y0 + y1) / 2 - sink, s=round(ln / k / step, 3), roll=math.degrees(math.atan2(y1 - y0, math.hypot(x1 - x0, z1 - z0))))


def string(a, b, sag, group, step=5.0):
    """Flags hung between two points (x, y, z), sagging in the middle."""
    a, b = np.array(a, float), np.array(b, float)
    k = max(int(round(np.linalg.norm(b - a) / step)), 1)
    pts = [a + (b - a) * t - np.array([0, sag * 4 * t * (1 - t), 0]) for t in np.linspace(0, 1, k + 1)]
    for p, q in zip(pts, pts[1:]):
        d = q - p
        flat = math.hypot(d[0], d[2])
        put("bunting", (p[0] + q[0]) / 2, (p[2] + q[2]) / 2, math.degrees(math.atan2(-d[2], d[0])), group, y=float((p[1] + q[1]) / 2), s=round(float(np.linalg.norm(d)) / 5.02, 3),  # the model is 5.02 m long
            roll=math.degrees(math.atan2(d[1], flat)))


def lamps(path, first, step, last=None, kind="lantern_stone", group="Roads"):
    m, side = first, 1
    end = path_length(path) if last is None else last
    while m < end:
        x, z, yaw = on_path(path, m, side=side)
        if any(math.hypot(x - PLACE[b][0], z - PLACE[b][2]) < 9 for b in ("mill_bridge", "beach_bridge")):
            m += 3  # not in the river
            continue
        if ground(x, z) < 0.4:  # nor where the waves come
            m += 2
            continue
        put(kind, x, z, yaw + (90 if side < 0 else -90), f"{group}/{kind}")
        m, side = m + step, -side


# ---------------------------------------------------------------- village
def village():
    g, (cx, cy, cz) = "Village", PLACE["plaza"]
    put("wind_compass", cx, cz, 0, f"{g}/Wind Compass", use="WindCompass")
    homes = [("house_c", -14, -176, 170), ("house_a", 10, -174, 185), ("house_b", 33, -186, 230), ("house_a", -38, -186, 130), ("house_d", -46, -210, 90), ("house_c", 46, -211, 270)]
    for i, (n, x, z, yaw) in enumerate(homes):
        put(n, x, z, yaw, f"{g}/House {i + 1}")
        # what is inside of it: a model of its own in exactly the same place, there only while the door is open or somebody is in
        inside, whose = [("home_juno", "Home of Juno"), ("home_wren", "Home of Wren"), ("home_pip", "Home of Pip"), ("home_yours", "Home of yours"), ("home_bram", "Home of Bram"), ("home_ines", "Home of Ines")][i]
        if inside in FILES:
            props.append(dict(props[-1], n=inside, id=f"{g}/{whose}"))
        r = ROOM[n] + 0.5
        px, pz = off(x, z, yaw, r, 1.7)
        put("flower_pot_" + "abc"[i % 3], px, pz, yaw, f"{g}/pot")
        if n == "house_d":  # round: the broom leans on its wall, between the door and the window
            put("broom", *off(x, z, yaw - 42, 2.51), yaw - 42, f"{g}/doorstep", tilt=-12)
            continue
        px, pz = off(x, z, yaw, r, -1.9)
        put(["barrel", "flower_pot_c", "bench", "crate", "", "flower_pot_b"][i], px, pz, yaw, f"{g}/doorstep")
    x, z, yaw = on_path("north_road", near=(3, -162))
    put("gate_arch", x, z, yaw, f"{g}/Gate")
    put("well", -16, -198.5, bearing(-16, -198.5, cx, cz), f"{g}/Well")
    for n, x, z in (("market_stall_a", 16, -199), ("market_stall_b", -15, -217)):
        yaw = bearing(x, z, cx, cz)
        put(n, x, z, yaw, f"{g}/Stall")
        for k, (m, d, s) in enumerate((("crate", -0.4, 2.5), ("barrel", -0.9, 3.2), ("basket_fruit", 0.6, 2.4), ("sack", -0.6, -2.5))):
            px, pz = off(x, z, yaw, d, s)
            put(m, px, pz, yaw + k * 40, f"{g}/goods")
    posts = [off(cx, cz, d, 13.6) for d in (42, 132, 222, 312)]
    for x, z in posts:  # taller than the ones along the roads, they carry the flags
        put("lantern_post", x, z, bearing(x, z, cx, cz), f"{g}/lantern_post", s=1.24)
    tops = [(x, ground(x, z) + 3.12, z) for x, z in posts]
    for a, b in ((0, 1), (1, 2), (2, 3), (3, 0)):
        string(tops[a], tops[b], 0.08, f"{g}/bunting")  # low enough to see, high enough to walk under
    for d in (20, 160, 250):
        x, z = off(cx, cz, d, 11.2)
        put("bench", x, z, d + 180, f"{g}/bench")
        for s in (-1.35, 1.35):
            px, pz = off(x, z, d, 0.1, s)
            put("flower_pot_" + ("a" if s < 0 else "b"), px, pz, d, f"{g}/pot")
    put("notice_board", 6.2, -193.2, 200, f"{g}/Notice Board")
    put("mailbox", 5.3, -178.6, 270, f"{g}/mailbox")
    put("marimba", -8.6, -219.6, 28, f"{g}/Marimba")
    put("handpan", -11.6, -212.2, 80, f"{g}/Handpan")
    put("stool", -12.6, -212.4, 80, f"{g}/stool")
    put("cart", 22.5, -190.5, 200, f"{g}/cart")
    put("wheelbarrow", -34.4, -188.15, 100, f"{g}/wheelbarrow")
    put("table_round", -34.6, -217, 0, f"{g}/table")
    for d in (30, 150, 270):
        x, z = off(-34.6, -217, d, 1.15)
        put("stool", x, z, d + 180, f"{g}/stool")
    put("laundry_line", 41.5, -192.5, 215, f"{g}/laundry")
    put("bird_bath", 24.5, -214, 0, f"{g}/bird bath")
    for x, z in ((-39.5, -206), (-39.8, -213.5), (39.5, -206.5)):
        put("pinwheel", x, z, 150, f"{g}/pinwheel")
    line("stone_wall", [(-52, -203.5), (-52.5, -216), (-44, -217.6)], 3, f"{g}/wall")
    line("fence", [(27, -180.5), (31, -177.5), (39.5, -181.5), (42.5, -188)], 2, f"{g}/fence")
    for n, x, z, s in (("tree_cherry_a", 21.5, -213.5, 1.0), ("tree_cherry_b", -22.5, -208, 0.95), ("tree_oak_big", 27, -172, 1.0), ("tree_apple", -27, -178, 1.05), ("tree_birch", -54.5, -200, 1.0),
                       ("tree_apple", 54, -203, 1.0), ("bush_flower", -9, -171.5, 0.9), ("bush_flower", 16.5, -171.5, 0.9), ("bush_round", -43.5, -188.5, 0.9), ("bush_flower", 38.6, -183, 0.9), ("bush_round", 51.5, -207, 0.9)):
        plant(n, x, z, s)
    lamps("north_road", 14, 17, 62, "lantern_post", g)
    lamps("windmill_road", 10, 17, 50, "lantern_post", g)
    x, z, yaw = on_path("north_road", 6, side=-1)
    put("signpost", x, z, yaw + 180, f"{g}/signpost")


def harbour():
    g, deck = "Harbour", 1.36
    for i in range(5):
        put("pier_straight", 6, -247.4 - 4 * i, 180, f"{g}/pier", y=deck, wet=True)
    put("pier_end", 6, -267.4, 180, f"{g}/Pier End", y=deck, wet=True)
    for i, z in enumerate((-246.4, -254.4, -262.4)):
        put("lantern_post", 6 + (1.02 if i % 2 else -1.02), z, 90 if i % 2 else 270, f"{g}/lantern_post", y=deck)
    put("bell_small", 3.6, -268.7, 200, f"{g}/bell", y=deck)
    put("crate", 8.4, -265.9, 20, f"{g}/crate", y=deck)
    put("bucket", 8.3, -268.45, 0, f"{g}/bucket", y=deck)  # not behind the ladder, or nobody can step up between its rails
    put("fishing_rod", 8.0, -268.2, 180, f"{g}/fishing rod", y=deck + 0.017, tilt=56.4)  # on the bollard, out over the water
    put("stool", 7.3, -268.0, 180, f"{g}/stool", y=deck)
    put("", 5.2, -268.9, 180, f"{g}/Fish Food", y=deck, use="FishFood")
    put("", 4.5, -269.15, 180, f"{g}/Pier Edge", y=deck, use="Seat")
    put("rowboat", 9.0, -260.5, 180, f"{g}/Rowboat", y=0, wet=True)
    put("sailboat", 0.6, -258.5, 172, f"{g}/sailboat", y=0, wet=True)
    put("boathouse", 33, -230.5, 190, f"{g}/Boathouse")
    for n, x, z, yaw in (("net_rack", 14.6, -238.6, 200), ("crab_pot", 11.8, -240.2, 30), ("crab_pot", 12.7, -239.7, 80), ("barrel", 1.4, -239.4, 0), ("barrel", 0.7, -238.6, 40), ("crate", 0.2, -240.2, 15),
                         ("rowboat", 25.8, -235.6, 160), ("driftwood_a", -11, -240.6, 70), ("bench", -6, -234.5, 185), ("bench", 28.65, -229.85, 190)):
        put(n, x, z, yaw, f"{g}/{'beached boat' if n == 'rowboat' else n}", use="Still" if n == "rowboat" else "")
        if n == "rowboat":
            aground(props[-1])
    for x, z in ((2.9, -237.7), (9.3, -237.7)):
        put("lantern_post", x, z, bearing(x, z, 6, -241), f"{g}/lantern_post")
    for x, z in ((-18, -286), (30, -290), (64, -268)):
        put("buoy", x, z, 0, f"{g}/buoy", y=0, wet=True)
    put("gazebo", -26, -236, 200, f"{g}/Gazebo")
    put("wind_chime", -30.6, -233.4, 110, f"{g}/wind chime")
    for n, x, z, s in (("tree_palm_a", 20.5, -233.6, 1.0), ("tree_palm_b", 40.5, -229.6, 1.1), ("tree_palm_a", -14.5, -238.4, 1.05), ("tree_palm_b", -36.5, -235.6, 1.0), ("tree_palm_a", 47.5, -226, 0.95)):
        plant(n, x, z, s)


# ---------------------------------------------------------------- hills in the west
def windmill_hill():
    g, (cx, cy, cz) = "Windmill", PLACE["windmill"]
    put("windmill", cx, cz, 150, f"{g}/Windmill", use="Windmill")
    for n, d, r, yaw in (("sack", 95, 4.3, 0), ("sack", 104, 4.6, 60), ("crate", 205, 4.4, 20), ("barrel", 214, 4.7, 0), ("wheelbarrow", 250, 6.2, 40), ("haystack", 20, 7.6, 0), ("haystack", 42, 8.0, 70), ("cart", 330, 7.6, 60)):
        x, z = off(cx, cz, d, r)
        put(n, x, z, yaw, f"{g}/{n}")
    x, z = off(cx, cz, 165, 10.6)
    put("bench", x, z, 158, f"{g}/View Bench")
    for d, r in ((60, 11.0), (275, 11.5)):
        x, z = off(cx, cz, d, r)
        put("pinwheel_big", x, z, 150, f"{g}/pinwheel")
    x, z = off(cx, cz, 232, 12.5)
    put("kite", x, z, 330, f"{g}/Kite", use="KiteLine")
    plant("tree_oak_big", *off(cx, cz, 305, 15.5), 1.05)
    sx, _, sz = PLACE["swing"]
    put("swing", sx, sz, 330, f"{g}/Swing")  # the bay and the meadow before one, the rock behind
    put("lantern_stone", *off(sx, sz, 150, 0.6, 3.2), 150, f"{g}/lantern_stone")
    # wheat
    for x, z, yaw in ((-54, -161, 120), (-45, -123, 210)):
        put("scarecrow", x, z, yaw, f"{g}/scarecrow")
    for (_, fx, fz, rx, rz, a), gap in ((FIELDS[0], 9), (FIELDS[1], 7)):
        ca, sa = math.cos(a), math.sin(a)
        c = [(fx + u * ca - v * sa, fz + u * sa + v * ca) for u, v in ((-rx - 1.2, rz + 1.2), (rx + 1.2, rz + 1.2), (rx + 1.2, -rz - 1.2), (rx + 1.2 - gap, -rz - 1.2))]
        line("fence", c, 2, f"{g}/fence")
    for x, z, yaw in ((-24.5, -141, 20), (-24.5, -145.1, 80), (-66.5, -139.5, 10)):
        put("haystack", x, z, yaw, f"{g}/haystack")
    put("cart", -31.5, -141.2, 100, f"{g}/cart")
    for i in range(3):
        put("beehive", -76 - i * 1.9, -141.5 + i * 0.8, 160, f"{g}/beehive")


def pasture():
    g, (cx, cy, cz) = "Pasture", PLACE["pasture"]
    gate = bearing(cx, cz, -128, -146)
    k = 40
    ring = [off(cx, cz, gate + 360 / k * (i + 0.5), 12.8) for i in range(k)]
    line("fence", ring, 2, f"{g}/fence")
    x, z = off(cx, cz, gate, 12.8)
    put("fence_gate", x, z, gate, f"{g}/Gate")
    for n, d, r in (("haystack", 300, 8.5), ("haystack", 318, 9.2), ("bucket", 30, 9.5), ("barrel", 38, 10.4), ("log_seat", 200, 9.8)):
        px, pz = off(cx, cz, d, r)
        put(n, px, pz, d + 180, f"{g}/{n}")
    plant("tree_oak_big", *off(cx, cz, 350, 7.5), 1.1)


# ---------------------------------------------------------------- the middle
def meadow():
    g, (cx, cy, cz) = "Meadow", PLACE["stones"]
    put("", cx, cz, 0, f"{g}/Singing Stones", use="SingingStones")
    for x, z, yaw in ((6.4, -51.5, 190), (-14.6, -36.4, 60), (15.2, -45.4, 300)):
        put("signpost", x, z, yaw, f"{g}/signpost")
    for d in (150, 330):
        x, z = off(cx, cz, d, 14.5)
        put("bench", x, z, d + 180, f"{g}/bench")
    cx, cy, cz = PLACE["picnic"]
    put("picnic_set", cx, cz, 200, f"{g}/Picnic")
    put("log_seat", *off(cx, cz, 60, 2.9), 240, f"{g}/log_seat")
    put("kite", *off(cx, cz, 140, 9), 330, f"{g}/Kite", use="KiteLine")
    put("pinwheel", *off(cx, cz, 250, 4), 150, f"{g}/pinwheel")
    put("lantern_stone", *off(cx, cz, 320, 3.4), 140, f"{g}/lantern_stone")
    plant("tree_oak_big", *off(cx, cz, 25, 6.8), 1.3)
    plant("tree_apple", *off(cx, cz, 275, 10.5), 1.1)
    plant("tree_apple", *off(cx, cz, 235, 13), 1.0)
    lamps("north_road", 70, 26, 140)
    lamps("forest_road", 24, 30, 120)
    lamps("mountain_road", 16, 27)
    lamps("lake_road", 20, 27, 108)
    lamps("mill_road", 14, 24, 64)
    x, z, yaw = on_path("mill_road", 5, side=1)
    put("signpost", x, z, yaw + 180, "Roads/signpost")


def camp():
    g, (cx, cy, cz) = "Camp", PLACE["camp"]
    put("campfire", cx, cz, 0, f"{g}/Campfire")
    for d in (95, 185, 275):
        put("log_seat", *off(cx, cz, d, 2.5), d + 180, f"{g}/log_seat")
    for x, z in ((-8.4, 83.6), (8.8, 83.8)):
        put("tent", x, z, bearing(x, z, cx, cz), f"{g}/Tent")
    for n, x, z, yaw in (("crate", -5.6, 81.4, 30), ("barrel", -6.7, 80.9, 0), ("backpack_glider", 6.4, 81.9, 120), ("lantern_post", 4.4, 85.2, 300), ("telescope", -5.4, 93.8, 170), ("signpost", 2.2, 95.4, 200),
                         ("hammock", -13.8, 88.6, 75), ("easel", 12.87, 78.6, 354), ("stool", 12.9, 79.2, 172), ("basket_fruit", 1.7, 85.0, 0), ("wind_chime", -10.9, 79.2, 60)):
        put(n, x, z, yaw, f"{g}/{n}")
    plant("tree_birch", -11.6, 92.4, 1.1)
    plant("tree_oak_a", 13.6, 89.6, 1.15)


# ---------------------------------------------------------------- lake, river, mill
def lake():
    g, level = "Lake", LAKE_LEVEL
    deck = level + 0.78
    for x in (116.6, 120.6):
        put("pier_straight", x, 34, 90, f"{g}/pier", y=deck, wet=True)
    put("pier_end", 124.6, 34, 90, f"{g}/Dock End", y=deck, wet=True)
    put("", 126.35, 35.0, 90, f"{g}/Dock Edge", y=deck, use="Seat")
    put("lantern_post", 122.9, 35.5, 0, f"{g}/lantern_post", y=deck)
    put("fishing_rod", 125.4, 32.0, 90, f"{g}/fishing rod", y=deck + 0.017, tilt=56.4)
    put("stool", 125.4, 33.2, 90, f"{g}/stool", y=deck)
    put("bucket", 125.6, 35.3, 0, f"{g}/bucket", y=deck)
    put("rowboat", 124.2, 38.9, 20, f"{g}/Rowboat", y=level, wet=True)
    put("bench", 110.4, 39.4, 80, f"{g}/bench")
    put("signpost", 110.2, -17.6, 200, f"{g}/signpost")
    lamps("lake_shore", 22, 40, 215)
    # the dam: its deck is 5 m above its base, stairs lead up from both banks
    dx, _, dz = PLACE["sluice"]
    yaw, base = 194, 17.65
    put("sluice", dx, dz, yaw, f"{g}/Lake Gate", y=base, wet=True, use="Sluice")
    for side in (-1, 1):
        x, z = off(dx, dz, yaw, 0, side * 8.0)
        put("stairs_stone", x, z, yaw + (90 if side > 0 else -90), f"{g}/stairs", y=base + 2.95, wet=True)
    put("capstan", 137.5, -18.5, 0, f"{g}/Capstan")
    put("lantern_stone", 133.4, -17.4, 100, f"{g}/lantern_stone")
    put("bench", 134.2, -27.4, 72, f"{g}/bench")
    # mill
    mx, _, mz = PLACE["mill"]
    put("watermill", 101.9, mz, 180, f"{g}/Mill", y=8.0)
    for n, x, z, yaw in (("sack", 98.6, -124.6, 20), ("sack", 97.7, -124.3, 70), ("barrel", 97.4, -117.2, 0), ("cart", 88.6, -123.4, 20), ("lantern_post", 95.4, -114.4, 200), ("bench", 98.65, -126.05, 95)):
        put(n, x, z, yaw, f"{g}/{n}")
    x, _, z = PLACE["mill_bridge"]
    put("bridge_stone", x, z, 90, f"{g}/Stone Bridge", y=6.28, wet=True)
    x, _, z = PLACE["beach_bridge"]
    put("bridge_wood", x, z, 90, f"{g}/Wood Bridge", y=2.22, wet=True)
    # stepping stones from bank to bank, one stride apart
    x, z, wide, water, flow = across(CROSSING)
    k = int(math.ceil(wide * 1.16 / 1.12))
    for i in range(k + 1):
        sx, sz = off(x, z, flow, 0.16 * math.sin(i * 2.4), (i / k - 0.5) * wide * 1.16)
        put("stepping_stone", sx, sz, i * 67, f"{g}/stepping stone", y=water + 0.05, s=1.12 if i % 2 else 1.0, wet=True)
    # an old trunk lies across the stream where it is narrowest, between the mill and the beach
    best = None
    for r in RIVER_XZ[(RIVER_XZ[:, 1] < -146) & (RIVER_XZ[:, 1] > -194)]:
        x, z, _, water, flow = across(r[:2])
        ends = []
        for side in (-1, 1):
            d = 0.0
            while ground(*off(x, z, flow, 0, side * d)) < water + 0.25 and d < 9:
                d += 0.1
            ends.append(side * d)
        if best is None or ends[1] - ends[0] < best[0]:
            best = (ends[1] - ends[0], x, z, water, flow, sum(ends) / 2)
    wide, x, z, water, flow, mid = best
    put("fallen_log", *off(x, z, flow, 0, mid), flow, f"{g}/log bridge", y=water + 0.03, s=round((wide + 0.9) / 4.17, 2), use="Still", wet=True)


CROSSING = (123.5, -91.0)  # stepping stones over the stream, below the falls


def across(near):
    """The stream at its closest point to near: x, z, width, water level and the bearing it flows to."""
    i = int(np.hypot(RIVER_XZ[:, 0] - near[0], RIVER_XZ[:, 1] - near[1]).argmin())
    a, b = RIVER_XZ[max(i - 2, 0)], RIVER_XZ[min(i + 2, len(RIVER_XZ) - 1)]
    x, z, wide, water = (float(v) for v in RIVER_XZ[i])
    return x, z, wide, water, bearing(a[0], a[1], b[0], b[1])


# ---------------------------------------------------------------- coast
def beach():
    g = "Beach"
    put("campfire", 141, -204.6, 0, f"{g}/Beach Fire")
    put("log_seat", 143.3, -203.3, 240, f"{g}/log_seat")
    put("log_seat", 138.6, -203.4, 118, f"{g}/log_seat")
    put("hammock", 128.6, -200.6, 170, f"{g}/hammock")
    put("rowboat", 152, -221.5, 150, f"{g}/Rowboat", y=0, wet=True)
    put("net_rack", 121.4, -203.8, 190, f"{g}/net_rack")
    put("crab_pot", 124.4, -206.2, 40, f"{g}/crab_pot")
    put("driftwood_b", 129.6, -209.6, 30, f"{g}/driftwood")
    put("driftwood_a", 158.6, -203.2, 120, f"{g}/driftwood")
    put("kite", 164.5, -197.6, 330, f"{g}/Kite", use="KiteLine")
    put("chest", 187.4, -191.6, 230, f"{g}/chest")
    put("signpost", 72.4, -208.8, 80, f"{g}/signpost")
    put("buoy", 168, -246, 0, f"{g}/buoy", y=0, wet=True)
    put("pinwheel", 146.8, -199.4, 150, f"{g}/pinwheel")
    for n, x, z, s in (("tree_palm_a", 125.4, -198.6, 1.1), ("tree_palm_b", 128.8, -195.8, 1.0), ("tree_palm_b", 147.6, -196.8, 1.15), ("tree_palm_a", 156.4, -194.8, 0.95), ("tree_palm_a", 172, -195.6, 1.1), ("tree_palm_b", 113.4, -199.4, 1.0)):
        plant(n, x, z, s)
    lamps("beach_road", 26, 40, 240)
    g, (cx, cy, cz) = "Lighthouse", PLACE["lighthouse"]
    door = 294
    put("lighthouse", cx, cz, door, f"{g}/Lighthouse", use="Lighthouse")
    for n, d, r in (("barrel", 215, 5.2), ("barrel", 224, 5.6), ("crate", 206, 5.5), ("lantern_stone", 318, 8.0), ("lantern_stone", 268, 8.4), ("bucket", 232, 5.0)):
        x, z = off(cx, cz, d, r)
        put(n, x, z, d, f"{g}/{n}")
    x, z = off(cx, cz, 150, 9.2)
    put("bench", x, z, 150, f"{g}/Sea Bench")
    x, z = off(cx, cz, 178, 9.4)
    put("telescope", x, z, 178, f"{g}/telescope")


def west():
    g, (cx, cy, cz) = "Forest", PLACE["giant_tree"]
    x, z, yaw = on_path("forest_road", near=PLACE["forest_gate"][::2])
    put("ruin_arch", x, z, yaw, f"{g}/Forest Gate")
    for s in (-1, 1):
        px, pz = off(x, z, yaw, -2.4, s * 3.1)
        put("lantern_stone", px, pz, yaw + 180, f"{g}/lantern_stone")
    tree = 106
    put("heart_tree", cx, cz, tree, f"{g}/Heart Tree", use="GiantTree", dy=-0.15)
    put("heart_crown", cx, cz, tree, f"{g}/Heart Crown", y=ground(cx, cz) * 0.5 + min(ground(*off(cx, cz, d, 3.5)) for d in range(0, 360, 45)) * 0.5 - 0.15)
    for d, n in ((30, "crystal_a"), (75, "mushroom_b"), (150, "crystal_c"), (185, "mushroom_a"), (230, "crystal_b"), (290, "mushroom_c"), (330, "crystal_a")):
        x, z = off(cx, cz, d, 9.8)
        put(n, x, z, d, f"{g}/{n}")
    put("log_seat", *off(cx, cz, 128, 12.4), 308, f"{g}/log_seat")
    lamps("forest_road", 136, 24)
    lamps("cherry_path", 26, 30, 118)
    g, (cx, cy, cz) = "Ruins", PLACE["ruins"]
    way = bearing(cx, cz, *PATH["ruins_path"][1][-1])
    put("ruin_floor", cx, cz, way, f"{g}/floor")
    put("ruin_floor", *off(cx, cz, way + 180, 6), way, f"{g}/floor")
    put("ruin_arch", *off(cx, cz, way, 8.2), way, f"{g}/arch")
    put("ruin_tower", *off(cx, cz, way + 208, 10.4), way + 20, f"{g}/tower")
    for i, d in enumerate((-4.4, -0.4, 3.6)):
        for s in (-1, 1):
            x, z = off(cx, cz, way, d, s * 4.6)
            put("ruin_column_b" if (i + s) % 3 == 0 else "ruin_column_a", x, z, way + i * 90, f"{g}/column")
    put("ruin_wall_a", *off(cx, cz, way, -9.2, 3.0), way, f"{g}/wall")
    put("ruin_wall_b", *off(cx, cz, way, -1.0, 7.6), way + 90, f"{g}/wall")
    put("ruin_wall_b", *off(cx, cz, way, 1.4, -7.4), way - 90, f"{g}/wall")
    put("chest", *off(cx, cz, way + 208, 10.8), way + 28, f"{g}/chest")
    put("crystal_c", *off(cx, cz, way, -5.4, 5.6), 40, f"{g}/crystal")
    put("brazier", *off(cx, cz, way, 5.6, 2.6), 0, f"{g}/brazier")
    put("brazier", *off(cx, cz, way, 5.6, -2.6), 0, f"{g}/brazier")


# ---------------------------------------------------------------- high places
def heights():
    g, (cx, cy, cz) = "Cherry Grove", PLACE["cherry"]
    put("gazebo", cx, cz, 165, f"{g}/Gazebo")
    put("handpan", cx, cz, 165, f"{g}/Handpan", dy=0.16)
    put("bench", *off(cx, cz, 300, 15), 300, f"{g}/Lavender Bench")
    put("picnic_set", *off(cx, cz, 100, 11), 280, f"{g}/Picnic")
    put("swing", *off(cx, cz, 200, 14.5), 110, f"{g}/Swing")
    for d in (30, 230):
        put("wind_chime", *off(cx, cz, d, 6.4), d + 180, f"{g}/wind chime")
    for m in (124, 133, 142):
        for s in (-1, 1):
            if m < path_length("cherry_path"):
                x, z, yaw = on_path("cherry_path", m, side=s)
                put("lantern_stone", x, z, yaw + s * -90, f"{g}/lantern_stone")
    for x, z in ((-181, 201.5), (-198.5, 236.5)):
        put("pinwheel", x, z, 150, f"{g}/pinwheel")
    lamps("ridge_path", 24, 34, 170)

    g, (cx, cy, cz) = "Viewpoint", PLACE["viewpoint"]
    put("bench", *off(cx, cz, 205, 5.2), 205, f"{g}/Bench")
    put("telescope", *off(cx, cz, 172, 6.0), 190, f"{g}/Telescope")
    put("cairn", *off(cx, cz, 60, 6.0), 0, f"{g}/cairn")
    put("wind_chime", *off(cx, cz, 285, 6.2), 105, f"{g}/wind chime")
    put("handpan", *off(cx, cz, 20, 3.4), 200, f"{g}/Handpan")
    put("lantern_stone", *off(cx, cz, 240, 5.8), 60, f"{g}/lantern_stone")
    put("pinwheel_big", *off(cx, cz, 95, 8.4), 150, f"{g}/pinwheel")

    g, (cx, cy, cz) = "Hot Spring", PLACE["hot_spring"]
    way = bearing(cx, cz, *on_path("mountain_trail", near=(84, 142))[:2])
    put("hot_spring", cx, cz, way, f"{g}/Hot Spring", y=cy)
    for d in (55, 145, 235):
        put("lantern_stone", *off(cx, cz, way + d, 6.2), way + d + 180, f"{g}/lantern_stone")
    put("bucket", *off(cx, cz, way + 32, 5.6), 0, f"{g}/bucket")
    put("stool", *off(cx, cz, way + 24, 5.9), way + 200, f"{g}/stool")
    put("wind_chime", *off(cx, cz, way - 34, 6.2), way + 146, f"{g}/wind chime")
    plant("tree_maple", *off(cx, cz, way + 110, 8.6), 0.95)
    plant("tree_maple", *off(cx, cz, way - 120, 8.8), 0.85)

    g, (cx, cy, cz) = "Summit", PLACE["summit"]
    put("bell_shrine", cx, cz, 335, f"{g}/Bell Shrine", use="SummitBell")
    for d in (70, 175):
        put("lantern_stone", *off(cx, cz, d, 7.4), d + 180, f"{g}/lantern_stone")
    put("cairn", *off(cx, cz, 120, 8.4), 0, f"{g}/cairn")
    put("bench", *off(cx, cz, 205, 7.7), 190, f"{g}/bench")
    # a bench at the flattest spot halfway up, looking away from the mountain
    bx, bz, _, _ = min((beside("mountain_trail", m, side, 0.7) for m in range(130, 230, 3) for side in (-1, 1)), key=lambda q: q[3])
    put("bench", bx, bz, bearing(30, 240, bx, bz), "Mountain/bench")
    m = 40
    while m < path_length("mountain_trail") - 20:
        # in a tight bend, beside one part of the way is in the middle of the next
        spots = [beside("mountain_trail", m + dm, side) for dm in (-8, -4, 0, 4, 8) for side in (-1, 1)]
        free = [q for q in spots if np.hypot(*(PATH["mountain_trail"][1] - q[:2]).T).min() > PATH["mountain_trail"][0] / 2 + 0.45]
        x, z, yaw, _ = min(free or spots, key=lambda q: q[3])
        if math.hypot(x - bx, z - bz) > 4:
            put("cairn" if int(m / 44) % 3 == 1 else "lantern_stone", x, z, yaw + 90, "Mountain/marker")
        m += 44

    # floating rocks to glide to
    for n, x, y, z, yaw in (("floating_rock_c", 142, 88, 150, 20), ("floating_rock_b", 176, 78, 96, 110), ("floating_rock_a", 118, 96, 206, 60)):
        put(n, x, z, yaw, "Sky/floating rock", y=y, wet=True)
    put("chest", 142.6, 150.8, 200, "Sky/chest", y=88)
    put("lantern_stone", 139.4, 148.2, 30, "Sky/lantern_stone", y=88)


def sea():
    g, (cx, cy, cz) = "Islet", PLACE["islet"]
    put("chest", *off(cx, cz, 200, 3.2), 20, f"{g}/chest")
    put("hammock", *off(cx, cz, 95, 4.6), 5, f"{g}/hammock")
    put("campfire", *off(cx, cz, 320, 3.4), 0, f"{g}/Campfire")
    put("log_seat", *off(cx, cz, 320, 5.9), 140, f"{g}/log_seat")
    put("pinwheel_big", *off(cx, cz, 180, 7.4), 150, f"{g}/pinwheel")
    put("lantern_post", *off(cx, cz, 0, 8.6), 0, f"{g}/lantern_post")
    for d, r, n in ((60, 7.6, "tree_palm_a"), (125, 7.2, "tree_palm_b"), (245, 8.0, "tree_palm_a"), (285, 6.4, "tree_palm_b")):
        plant(n, *off(cx, cz, d, r), 1.05)
    for n, x, z, yaw, dy in (("sea_stack_a", -338, -34, 40, -0.6), ("sea_stack_b", -326, -62, 160, -0.6), ("sea_stack_a", 350, -112, 220, -0.6), ("sea_stack_b", 300, -246, 10, -0.8), ("sea_stack_a", 318, 196, 90, -0.8),
                             ("sea_arch", 292, -266, 60, -0.8), ("sea_arch", -300, -96, 20, -0.8), ("sea_stack_b", -262, 292, 200, -0.8)):
        put(n, x, z, yaw, f"Sea/{n}", dy=dy, wet=True, s=1.85 if n == "sea_arch" else 1.0)  # a rowboat fits under the arches


# ---------------------------------------------------------------- small scenes
def rock_top(x, z, s, yaw, dx=0.3, dz=0.3):
    """Height of the top of a boulder_c that stands at x, z, sunk a little into the ground."""
    return ground(x, z) - 0.3 * s + model("boulder_c").top(dx, dz)[0] * s


def snowman(x, z, yaw, size, name, hat):
    """Three balls, a carrot and perhaps a bucket. The head is what one can talk to."""
    y, whole = ground(x, z), f"Mountain/snowman {name}"  # one object: when it stands before the lens, it goes as a whole
    for k, (s, up) in enumerate(((2.9, 0.62), (2.1, 1.55), (1.45, 2.27))):
        put("snowball", x, z, yaw + k * 70, f"{whole}/statue {name}" if k == 2 else f"{whole}/snow", y=y + up * size, s=round(s * size, 3), use="Curio" if k == 2 else "Still")
    nx, nz = off(x, z, yaw, 0.30 * size)
    put("carrot_tuft", nx, nz, yaw, f"{whole}/nose", y=y + 2.29 * size, s=round(1.05 * size, 3), tilt=-90, use="Still")  # so small that its leaves stay inside the head
    if hat:
        put("bucket", x, z, yaw, f"{whole}/hat", y=y + 2.98 * size, s=round(1.3 * size, 3), tilt=180, roll=7, use="Still")  # pulled down over the head


def scenes():
    """Small places that tell something. Most lie where a walk had nothing new for a while, the last ones reward those who leave the way."""
    # an orchard by the north road: three rows, and in the middle somebody who found a hat
    g, (cx, cz), row = "Village", (21.5, -147), 12
    for i in (-1, 0, 1):
        for j in (-1, 0, 1):
            if i or j:
                plant("tree_apple", *off(cx, cz, row, i * 6.1, j * 5.9), 0.92 + 0.07 * ((i * 3 + j) % 3))
    put("scarecrow", cx, cz, 285, f"{g}/orchard scarecrow")
    for n, d, side, yaw in (("basket_fruit", -2.8, -3.3, 20), ("crate", -3.6, -2.7, 35), ("crate", 3.3, -2.6, 10), ("basket_fruit", 3.9, -3.4, 80), ("wheelbarrow", 0.4, -3.6, 200)):
        put(n, *off(cx, cz, row, d, side), yaw, f"{g}/orchard {n}")

    # the lost kite of the notice board, in the one tree that is tall enough
    g, (tx, tz) = "Meadow", (54.5, -42)
    plant("tree_oak_big", tx, tz, 1.25, 40)
    way = bearing(tx, tz, *on_path("lake_road", near=(48, -30))[:2])
    x, z = off(tx, tz, way, 6.7)
    put("kite", x, z, way + 200, f"{g}/lost kite", y=ground(tx, tz) + 8.2, tilt=-24, roll=28, use="Still")
    x, z = off(tx, tz, way, 5.0, 1.4)
    put("crate", x, z, way + 8, f"{g}/two crates/crate", use="Still")
    put("crate", x, z, way + 31, f"{g}/two crates/crate", dy=0.67, use="Still")
    put("broom", *off(tx, tz, way, 5.7, 0.7), way, f"{g}/broom", tilt=-14)
    put("stool", *off(tx, tz, way, 4.4, -0.9), way + 160, f"{g}/stool")

    # a gate that has lost its fence. It still opens
    x, z = -41, -46.5
    yaw = 184
    put("fence_gate", x, z, yaw, f"{g}/lonely gate")
    put("fence", *off(x, z, yaw, 0, 2.25), yaw, f"{g}/fence")
    put("fence", *off(x, z, yaw, 0, -2.25), yaw, f"{g}/fence")
    for i in range(4):
        px, pz = off(x, z, yaw, 2.0 + i * 1.3, 0.25 * math.sin(i * 2))
        put("stepping_stone", px, pz, i * 80, f"{g}/garden step", y=ground(px, pz) - 0.05, use="Still")
    put("bench", *off(x, z, yaw, 8.6), yaw + 180, f"{g}/bench")
    for d, side, k in ((10.4, -2.6, 1.0), (11.2, 0.4, 1.15), (10.0, 3.2, 0.9)):
        plant("tree_birch", *off(x, z, yaw, d, side), k)

    # four old columns frame the mountain
    for near, kinds in (((2, 15), ("ruin_column_a", "ruin_column_a")), ((2, 25), ("ruin_column_b", "ruin_column_a"))):
        x, z, yaw = on_path("mountain_road", near=near)
        for side, n in zip((-1, 1), kinds):
            put(n, *off(x, z, yaw, 0, side * 4.3), yaw + 90 * (side > 0) + 35 * (n == "ruin_column_b"), f"{g}/old column")
    x, z, yaw = on_path("mountain_road", 88)
    put("laundry_line", *off(x, z, yaw, 0, 8.2), yaw + 70, "Camp/laundry")
    put("bucket", *off(x, z, yaw, -1.4, 6.6), 0, "Camp/bucket")

    # what is left of a house by the lake road
    x, z, yaw = on_path("lake_road", 68)
    x, z = off(x, z, yaw, 0, -7.5)
    put("ruin_wall_b", x, z, yaw + 97, f"{g}/old wall")
    put("ruin_column_b", *off(x, z, yaw, 4.8, -0.8), yaw + 20, f"{g}/old column")
    put("bench", *off(x, z, yaw, -0.3, 1.35), yaw + 97, f"{g}/bench")

    # bees in the middle of their flowers
    x, z = -57, 32
    for i, (d, side) in enumerate(((0, 0), (1.9, 0.7), (0.5, 2.3))):
        put("beehive", *off(x, z, 90, d, side), 100 + i * 14, f"{g}/beehive")
    put("stool", *off(x, z, 90, 3.4, -1.0), 260, f"{g}/stool")
    put("bucket", *off(x, z, 90, 3.0, -2.0), 0, f"{g}/bucket")
    plant("tree_apple", *off(x, z, 90, -4.8, 2.4), 1.15)
    plant("tree_apple", *off(x, z, 90, -5.6, -3.4), 1.0)

    # vegetables by the mill road, and the cart that left without all of them
    g, (x, z), row = "Roads", (24.5, -103.6), 100
    for i, n in enumerate(("cabbage", "pumpkin", "carrot_tuft")):
        for k in range(5):
            if (i, k) != (1, 3):
                put(n, *off(x, z, row, (k - 2) * 1.05, (i - 1) * 1.5), i * 50 + k * 71, f"{g}/{n}", s=round(0.85 + 0.12 * ((k * 2 + i) % 3), 2))
    put("bucket", *off(x, z, row, -3.5, 0.6), 0, f"{g}/bucket")
    line("fence", [off(x, z, row, a, b) for a, b in ((-4.8, -1.4), (-4.8, -3.4), (5.2, -3.4))], 2, f"{g}/fence")
    x, z, yaw = on_path("mill_road", 36)
    put("cart", *off(x, z, yaw, 0, -3.6), yaw - 20, f"{g}/cart")
    for d, w, k in ((-2.3, 3.2, 1.0), (-3.1, 4.1, 0.85), (-4.2, 2.9, 1.1), (-6.0, 3.5, 0.9), (-8.6, 2.8, 0.95)):
        put("pumpkin", *off(x, z, yaw, d, -w), d * 80, f"{g}/runaway pumpkin", s=k)

    # two scarecrows at tea. Nobody has seen them arrive
    x, z = 120.5, -152.5
    put("table_round", x, z, 0, f"{g}/tea table")
    put("basket_fruit", x - 0.75, z + 0.55, 40, f"{g}/tea", s=0.8)  # beside the table: the pot has the middle of it
    for d in (80, 260):
        put("scarecrow", *off(x, z, d, 1.35), d + 180, f"{g}/guest", s=0.92)
    put("stool", *off(x, z, 350, 1.3), 170, f"{g}/free chair")
    plant("tree_birch", *off(x, z, 20, 5.2), 1.05)
    # hay further down the lane, and the broom of somebody who thought better of it
    x, z = 138.5, -161
    for d, r, k in ((0, 0, 1.15), (75, 2.7, 0.95), (150, 2.5, 0.8)):
        put("haystack", *off(x, z, d, r), d * 2, f"{g}/haystack", s=k)
    put("broom", *off(x, z, 260, 1.5), 260, f"{g}/broom", tilt=-12)

    # a woodcutter's stop. The trunks and stumps around it come from build_island.py
    g, (x, z) = "Forest", (-149.5, 0.5)
    yaw = bearing(x, z, *on_path("forest_road", near=(x, z))[:2])
    for n, d, side, r in (("wheelbarrow", 0.6, -1.7, 60), ("crate", -1.9, 1.2, 15), ("sack", -1.5, 2.1, 0), ("log_seat", 1.3, 1.5, 200), ("bucket", 0.4, 2.8, 0)):
        put(n, *off(x, z, yaw, d, side), yaw + r, f"{g}/woodcutter {n}")

    # a wayside shrine where the cherry path bends
    x, z, yaw = on_path("cherry_path", 71)
    x, z = off(x, z, yaw, 0, -4.6)
    face = yaw + 90
    put("bell_small", x, z, face, f"{g}/shrine bell")
    for side in (-1.5, 1.5):
        put("lantern_stone", *off(x, z, face, 0.3, side), face, f"{g}/shrine lantern")
    put("basket_fruit", *off(x, z, face, 0.9, -0.6), 30, f"{g}/offering")
    put("crystal_a", *off(x, z, face, 0.8, 0.8), 0, f"{g}/crystal", use="Curio", s=0.8)
    # a log to rest on where the way climbs again
    x, z, yaw, _ = min((beside("cherry_path", m, side, 2.2) for m in range(100, 122, 2) for side in (-1, 1)), key=lambda q: q[3])
    face = bearing(x, z, *on_path("cherry_path", near=(x, z))[:2])
    put("log_seat", x, z, face, f"{g}/log_seat")
    put("backpack_glider", *off(x, z, face, 0.1, 1.35), face + 20, f"{g}/forgotten backpack", dy=0.44, use="Curio")

    # along the ridge: a painter, and a hammock between the pines
    g, (x, z) = "Cherry Grove", (-97.5, 189.7)
    face = bearing(x, z, -60, 110)
    put("easel", x, z, face + 180, f"{g}/easel")
    put("stool", *off(x, z, face + 180, 1.25), face, f"{g}/stool")
    put("bucket", *off(x, z, face + 180, 0.9, 0.9), 0, f"{g}/bucket")
    x, z = -77.2, 131.8
    put("bench", x, z, bearing(x, z, -120, 60), f"{g}/ridge bench")
    put("wind_chime", *off(x, z, bearing(x, z, -120, 60), -0.4, 2.1), bearing(x, z, -120, 60), f"{g}/wind chime")
    x, z = -45.5, 106.5
    put("hammock", x, z, 65, "Camp/hammock")

    # the mountain trail
    g = "Mountain"
    for i, (x, z) in enumerate(((32.8, 104.5), (34.0, 105.9), (31.6, 106.2))):
        put("cairn", x, z, i * 100, f"{g}/three cairns", s=(1.7, 1.15, 0.8)[i])
    x, z = 95.2, 157.1
    face = bearing(x, z, 170, 100)
    put("log_seat", x, z, face, f"{g}/log_seat")
    put("backpack_glider", *off(x, z, face, 0.2, 1.35), face + 20, f"{g}/backpack", dy=0.42, use="Curio")
    x, z = 124.2, 247.0
    put("telescope", x, z, bearing(x, z, 238, 182), f"{g}/telescope")
    # the windy corner halfway up
    for i, m in enumerate((262, 266, 271)):
        x, z, _, _ = min((beside("mountain_trail", m + dm, side, extra) for dm in (-1, 0, 1) for side in (-1, 1) for extra in (0.3, 0.8)), key=lambda q: q[3])
        put("pinwheel", x, z, 150, f"{g}/pinwheel", dy=-0.15, s=(1.1, 1.35, 1.0)[i])
    # flags over the pass
    x, z, yaw = on_path("mountain_trail", near=(22, 300))
    ends = [off(x, z, yaw, 0, side * 3.1) for side in (-1, 1)]
    for a in ends:
        put("lantern_post", *a, bearing(*a, x, z), f"{g}/flag post", s=1.75)
    string(*[(p["x"], p["y"] + 4.45, p["z"]) for p in props[-2:]], 0.05, f"{g}/flags", 3.1)  # above the camera, too
    # a family that does not mind the weather, on the inner side of the way: outside of it runs the railing
    for x, z, size, name, hat in ((-13.5, 262.3, 1.0, "with a hat", True), (-13.7, 259.7, 0.86, "of snow", False), (-14.2, 261.1, 0.56, "in small", False)):
        snowman(x, z, bearing(x, z, *on_path("mountain_trail", near=(-16.5, 261))[:2]), size, name, hat)

    # the lake: a painter's place, a windy corner, and an arch on the far shore that frames the water
    g = "Lake"
    x, z = 111.4, 66.5
    face = bearing(x, z, 166, 40)
    put("easel", x, z, face + 180, f"{g}/easel")
    put("stool", *off(x, z, face + 180, 1.25), face, f"{g}/stool")
    put("basket_fruit", *off(x, z, face + 180, 1.4, 0.9), 0, f"{g}/basket_fruit")
    for i in range(5):
        x, z, _, _ = min((beside("lake_shore", 174 + i * 5 + dm, side, extra) for dm in (-1, 0, 1) for side in (-1, 1) for extra in (1.2, 2.0, 2.8)), key=lambda q: q[3])
        put("pinwheel", x, z, 150, "Viewpoint/pinwheel", s=1.0 + 0.12 * (i % 3))
    x, z = 235.5, 60
    face = bearing(x, z, 166, 34)
    put("ruin_arch", x, z, face, f"{g}/lake arch")
    put("bench", *off(x, z, face, -4.2), face, f"{g}/bench")
    put("ruin_column_b", *off(x, z, face, 1.2, 6.6), face + 60, f"{g}/old column")
    put("ruin_column_a", *off(x, z, face, -1.0, -6.4), face, f"{g}/old column")
    put("lantern_stone", *off(x, z, face, 2.4, -2.7), face, f"{g}/lantern_stone")
    put("lantern_stone", *off(x, z, face, 2.4, 2.7), face, f"{g}/lantern_stone")
    # somebody caught nothing here for hours
    x, z = 185, -16.5
    face = bearing(x, z, 172, 6)
    put("stool", x, z, face, f"{g}/fishing stool")
    put("fishing_rod", *off(x, z, face, 0.7, 0.5), face, f"{g}/fishing rod", dy=-0.1, tilt=30)  # its end stuck into the bank
    put("bucket", *off(x, z, face, 0.3, -0.7), 0, f"{g}/bucket")
    # a picnic above the falls, left in a hurry
    x, z = 157.5, -48.5
    put("picnic_set", x, z, 250, f"{g}/forgotten picnic")
    put("basket_fruit", *off(x, z, 60, 1.5), 0, f"{g}/basket_fruit")
    put("broom", *off(x, z, 170, 1.6), 30, f"{g}/broom", use="Still", tilt=82)
    # lanterns lead along the bank to the pool of Lantern Falls
    for x, z in ((117.6, -84.4), (122.2, -80.6), (126.6, -74.4), (129.2, -68.4)):
        put("lantern_stone", x, z, bearing(x, z, 140, -56), f"{g}/falls lantern")
    x, z = 128.6, -63.8
    face = bearing(x, z, 140, -56)
    put("bell_small", x, z, face, f"{g}/falls bell")
    put("crystal_b", *off(x, z, face, 0.4, 1.6), 0, f"{g}/crystal", use="Curio", s=0.8)

    # the keeper likes a walk to the mailbox
    g, (x, z) = "Lighthouse", (196, -171.5)
    face = bearing(x, z, *on_path("beach_road", near=(x, z))[:2])
    put("mailbox", x, z, face, f"{g}/mailbox")
    put("bench", *off(x, z, face, -0.4, 2.2), face, f"{g}/bench")
    put("lantern_stone", *off(x, z, face, 0, -1.5), face, f"{g}/lantern_stone")
    # and leaves the nets where the road turns uphill
    x, z, yaw, _ = min((beside("beach_road", m, side, 2.6) for m in range(198, 226, 2) for side in (-1, 1)), key=lambda q: q[3])
    face = bearing(x, z, *on_path("beach_road", near=(x, z))[:2])
    put("net_rack", x, z, face, f"{g}/net_rack")
    put("crab_pot", *off(x, z, face, 0.9, 2.2), 30, f"{g}/crab_pot")
    put("crab_pot", *off(x, z, face, 0.3, 2.9), 70, f"{g}/crab_pot")
    put("barrel", *off(x, z, face, 0.5, -2.3), 0, f"{g}/barrel")

    # ---- hidden places
    # a clearing with three springy mushrooms and a rock that is too high for ordinary legs
    g, (x, z) = "Forest", (-142, 29)
    size, turn = 0.98, 30
    bx, bz = off(x, z, 40, 4.6)
    put("boulder_c", bx, bz, 0, f"{g}/high rock", y=ground(bx, bz) - 0.3 * size, s=size)
    put("chest", bx - 0.05 * size, bz - 0.25 * size, 220, f"{g}/chest", y=rock_top(bx, bz, size, 0, -0.05, -0.25))  # where the top is flat
    for d, r in ((195, 4.6), (240, 2.6), (15, 0.9)):
        mx, mz = off(x, z, d, r)
        put("mushroom_bounce", mx, mz, d, f"{g}/bouncy mushroom", dy=-0.53, use="BounceMushroom")
    for i in range(9):
        if i != 4:
            plant("mushroom_" + "abc"[i % 3], *off(x, z, 232 + i * 13, 6.2), 1.0 + 0.15 * (i % 4))
    put("mushroom_b", *off(x, z, 284, 6.2), 0, f"{g}/mushroom", use="Curio", s=1.5)
    # a clearing that is out of tune only when nobody plays
    x, z = -187, -4
    put("marimba", x, z, 40, f"{g}/marimba")
    for i in range(5):
        put("crystal_" + "abacb"[i], *off(x, z, 40 + 180 + (i - 2) * 34, 4.6), i * 60, f"{g}/crystal", use="Curio")
    put("log_seat", *off(x, z, 40, 3.6), 220, f"{g}/log_seat")
    # a den of somebody who is not at home
    x, z = -145, 56
    put("tent", x, z, 205, f"{g}/den")
    for n, d, side, r in (("crate", 0.6, 2.3, 20), ("bucket", 1.6, 2.0, 0), ("log_seat", 3.6, -0.6, 20), ("pinwheel", 1.8, -2.2, 0), ("lantern_stone", 2.7, 2.2, 0)):
        put(n, *off(x, z, 205, d, side), 205 + r, f"{g}/den {n}")
    # a cove below the cherry path, and the camp of somebody who was in no hurry to be found
    g, (x, z) = "Beach", (-236, 136)
    put("tent", x, z, 250, f"{g}/castaway tent")
    put("campfire", *off(x, z, 250, 4.2), 0, f"{g}/castaway fire")
    put("log_seat", *off(x, z, 250, 5.2, 2.2), 20, f"{g}/log_seat")
    put("rowboat", *off(x, z, 285, 9.5), 300, f"{g}/beached boat", use="Still")
    aground(props[-1])
    put("net_rack", *off(x, z, 340, 4.8), 200, f"{g}/net_rack")
    put("crab_pot", *off(x, z, 325, 6.4), 40, f"{g}/crab_pot")
    put("chest", *off(x, z, 100, 3.0), 250, f"{g}/castaway chest")
    put("driftwood_b", *off(x, z, 215, 5.6), 80, f"{g}/driftwood", use="Curio")
    for cx, cz in ((-201.5, 113.6), (-211.5, 121.4), (-220.5, 126.0)):
        put("lantern_stone", cx, cz, bearing(cx, cz, -196, 104), f"{g}/cove lantern")
    plant("tree_palm_a", *off(x, z, 70, 5.0), 1.0)
    plant("tree_palm_b", *off(x, z, 20, 7.4), 1.1)
    # a mailbox on the western beach that nobody empties
    x, z = -188, -178
    put("mailbox", x, z, 255, f"{g}/far mailbox")
    put("stool", *off(x, z, 255, 0.4, 1.3), 255, f"{g}/stool")
    put("driftwood_a", *off(x, z, 255, 2.6, -1.8), 40, f"{g}/driftwood", use="Curio")


# ---------------------------------------------------------------- checks
OPEN = ("fence", "stone_wall", "bunting", "bridge", "pier", "stairs", "heart_", "whale", "floating", "sea_", "wind_compass", "hot_spring", "waterfall", "dam", "path", "lily", "gate_arch")  # as in WorldBuilder.Plots
AFLOAT = ("fallen_log", "mushroom_bounce", "pier_", "watermill", "handpan", "rowboat", "sailboat", "buoy", "sea_", "floating", "bunting", "heart_", "sluice", "bridge_", "stepping_stone", "hot_spring", "stairs_stone", "ruin_floor", "wind_compass", "kite", "carrot_tuft")  # hangs, floats or sinks in by design
SOFT = ("carrot_tuft", "cabbage", "basket_fruit", "bunting", "stepping_stone", "wind_compass", "ruin_floor", "bridge_", "pier_", "stairs_stone", "hot_spring", "gate_arch", "ruin_arch", "heart_crown", "kite", "sea_", "floating", "mushroom_a", "mushroom_b", "mushroom_c")
MOST_THINGS = 8286  # 7206 things before the scenes came, and 15 % more is what the pictures a second allow


def placed(p, pts):
    """Model points of a prop where they stand in the world."""
    return pts * p["s"] @ turned(p["r"], p["tilt"], p["roll"]).T + (p["x"], p["y"], p["z"])


def grounds(x, z):
    gx, gz = np.clip((x + HALF) / SIZE * (N - 1), 0, N - 1.001), np.clip((z + HALF) / SIZE * (N - 1), 0, N - 1.001)
    i, j = gx.astype(int), gz.astype(int)
    u, v = gx - i, gz - j
    return (H[j, i] * (1 - u) + H[j, i + 1] * u) * (1 - v) + (H[j + 1, i] * (1 - u) + H[j + 1, i + 1] * u) * v


def surface(n, x, z, yaw, s, at):
    """Height of the top of a model over the point at, or None beside it."""
    a = math.radians(yaw)
    dx, dz = (at[0] - x) / s, (at[1] - z) / s
    top = model(n).top(dx * math.cos(a) - dz * math.sin(a), dx * math.sin(a) + dz * math.cos(a))
    return None if top is None else top[0] * s


def check_shapes():
    """True shapes against the ground, the water, the rocks, the ways and each other."""
    things = [p for p in props if p["n"] and not p["n"].startswith("home_")]  # a room is inside of its house on purpose
    tops = {id(p): placed(p, model(p["n"]).points) for p in things}
    built = plots()
    rocks = [i for i in ISLAND["items"] + plants if i["n"].startswith(("boulder", "cliff")) and makes_way(i, built) is None]
    rock_at = np.array([[i["x"], i["z"]] for i in rocks])
    for p in things:
        pts, where = tops[id(p)], f"{p['id']} ({p['n']}) at ({p['x']:.1f}, {p['z']:.1f})"
        low, high = float(pts[:, 1].min()), float(pts[:, 1].max())
        if not p["n"].startswith(AFLOAT + DRAPED):
            foot = pts[pts[:, 1] < low + 0.12]
            gap = foot[:, 1] - grounds(foot[:, 0], foot[:, 2])
            if gap.min() > 0.06 or gap.max() > 0.15 and not p["n"].startswith(ROUND) or np.median(gap) > 0.45:  # then something else has to carry it
                under = [q["y"] + t for q in things if q is not p and math.hypot(q["x"] - p["x"], q["z"] - p["z"]) < 9 and (t := surface(q["n"], q["x"], q["z"], q["r"], q["s"], (p["x"], p["z"]))) is not None]
                if not any(abs(u - low) < 0.4 for u in under):
                    notes.append(f"floats: {where}, its feet are {gap.min():.2f} to {gap.max():.2f} m over the ground")
            if high < float(grounds(np.array([p["x"]]), np.array([p["z"]]))[0]) + 0.12:
                notes.append(f"buried: {where}")
            elif float(np.median(-gap)) > 0.5 + 0.1 * (high - low) and p["n"] != "fence_post":  # that one is made to reach down a slope
                notes.append(f"sunk: {where}, {float(np.median(-gap)):.2f} m into the ground")
            for i, d in zip(rocks, np.hypot(rock_at[:, 0] - p["x"], rock_at[:, 1] - p["z"])):
                if d < 8 and (t := surface(i["n"], i["x"], i["z"], i["r"], i["s"], (p["x"], p["z"]))) is not None and i["y"] + t > low + 0.4 and i["y"] < high:
                    notes.append(f"inside a rock: {where} in {i['n']}")
            here = ground(p["x"], p["z"])
            k = int(np.hypot(RIVER_XZ[:, 0] - p["x"], RIVER_XZ[:, 1] - p["z"]).argmin())
            in_lake = math.hypot((p["x"] - 166) / 72, (p["z"] - 32) / 58) < 1.2 and low < LAKE_LEVEL and here < LAKE_LEVEL
            in_river = math.hypot(RIVER_XZ[k, 0] - p["x"], RIVER_XZ[k, 1] - p["z"]) < RIVER_XZ[k, 2] * 0.62 and low < RIVER_XZ[k, 3] - 0.05
            if in_lake or in_river:
                notes.append(f"in the {'lake' if in_lake else 'stream'}: {where}")
        if not p["n"].startswith(SOFT):
            waist = pts[(pts[:, 1] > low + 0.25) & (pts[:, 1] < low + 1.7)]
            for name, (w, q) in PATH.items():
                if len(waist) and np.hypot(q[:, 0] - p["x"], q[:, 1] - p["z"]).min() < 6 and abs(p["y"] - ground(p["x"], p["z"])) < 2:
                    free = min(float(np.hypot(waist[:, 0] - a, waist[:, 2] - b).min()) for a, b in q[np.hypot(q[:, 0] - p["x"], q[:, 1] - p["z"]) < 8])
                    if free < 0.85:
                        notes.append(f"narrow: {where} leaves {free:.2f} m beside the middle of {name}")
    # solid things in each other, unless one stands on the other
    hard = [p for p in things if not p["n"].startswith(SOFT + ("fence", "stone_wall", "broom", "snowball", "chest", "handpan", "ruin_", "boulder", "bridge", "rowboat", "sailboat"))]
    for i, p in enumerate(hard):
        a = tops[id(p)]
        for q in hard[i + 1:]:
            if math.hypot(p["x"] - q["x"], p["z"] - q["z"]) > 9:
                continue
            c = tops[id(q)]
            over = np.minimum(a.max(0), c.max(0)) - np.maximum(a.min(0), c.min(0))
            if (over > (0.12, 0.12, 0.12)).all():
                inner = a[((a > c.min(0) + 0.05) & (a < c.max(0) - 0.05)).all(1)]
                other = c[((c > a.min(0) + 0.05) & (c < a.max(0) - 0.05)).all(1)]
                if len(inner) and len(other) and math.hypot(p["x"] - q["x"], p["z"] - q["z"]) < (ROOM.get(p["n"], 0.35) + ROOM.get(q["n"], 0.35)) * 0.95:
                    notes.append(f"overlap: {p['id']} and {q['id']} at ({p['x']:.1f}, {p['z']:.1f})")


def climb():
    """The way up the mountain: about every thirty metres something else, and it stands where the eye goes anyway. Comes last, so that nothing else moves."""
    g, way = "Mountain", "mountain_trail"
    trees = [(i["x"], i["z"]) for i in ISLAND["items"] + plants if i["n"].startswith("tree_")]

    def at(m, right=0.0):
        x, z, yaw = on_path(way, m)
        return (*off(x, z, yaw, 0, right), yaw)

    def flat(m0, m1, rights, r=0.8):
        """The most level spot between two marks, right of the way or (below 0) left of it."""
        def rough(q):
            x, z, _ = at(*q)
            ring = [ground(x + math.cos(a) * r, z + math.sin(a) * r) for a in np.linspace(0, 6, 9)]
            return max(ring) - min(ring)
        return at(*min(((m, o) for m in np.arange(m0, m1, 0.5) for o in rights), key=rough))

    # a first small bell in the dark wood
    x, z, yaw = flat(38, 47, (-2.3, -2.6))
    put("bell_small", x, z, yaw + 90, f"{g}/bell in the wood")
    for i in range(6):
        plant(("fern_a", "mushroom_b", "fern_b", "mushroom_a", "fern_a", "mushroom_c")[i], *off(x, z, yaw - 90, 0.7 + 0.25 * (i % 3), (i - 2.5) * 0.55), 0.9 + 0.12 * (i % 4))
    # red leaves among the firs
    for m in range(112, 160, 8):
        side = -1 if (m // 8) % 2 else 1
        spots = [at(m + dm, side * o) for dm in (-3, -1.5, 0, 1.5, 3) for o in (4.2, 4.8, 5.4, 6.0, 6.6, 7.4)]
        room = [min(math.hypot(q[0] - a, q[1] - b) for a, b in trees) for q in spots]
        k = int(np.argmax([min(r, 4.5) for r in room]))
        if room[k] > 2.6:
            plant("tree_maple", spots[k][0], spots[k][1], 0.78 + 0.07 * ((m // 8) % 4))
            trees.append(spots[k][:2])
    # an old arch on the saddle, the sea behind it
    x, z, yaw = at(221)
    put("ruin_arch", x, z, yaw, f"{g}/old arch", dy=-0.25, s=1.25)
    # ice in the rock, and more of it at the corner one walks up to
    for i, (n, m, o, size) in enumerate((("crystal_a", 291.2, -2.2, 1.2), ("crystal_b", 296.2, -2.4, 0.8), ("crystal_c", 303.5, 2.3, 0.95), ("crystal_a", 305.4, 1.9, 1.0))):
        x, z, yaw = at(m, o)
        put(n, x, z, yaw + 60 * i, f"{g}/crystal", s=size, use="Curio")
    # back against the wall, feet by the fire, the sea in front
    x, z, yaw = flat(326, 333, (-1.95, -2.15))
    put("log_seat", x, z, yaw + 90, f"{g}/log_seat by the fire")
    put("brazier", *off(x, z, yaw + 90, -0.05, 1.5), yaw, f"{g}/brazier")
    # the northern corner: nothing but water from here on
    x, z, yaw = flat(378, 392, (1.9, 2.3, 2.7, 3.1))
    put("bell_small", x, z, yaw - 90, f"{g}/bell in the north")
    # flags along the edge lead up to the big bell
    posts = [at(m, 1.75) for m in (459, 469, 478, 487, 497)]
    for x, z, yaw in posts:
        put("lantern_post", x, z, yaw - 90, f"{g}/flag post", s=1.1)
    for a, b in zip(posts, posts[1:]):
        string((a[0], ground(*a[:2]) + 2.5, a[1]), (b[0], ground(*b[:2]) + 2.5, b[1]), 0.05, f"{g}/flags", 3.1)
    # under the snow nothing else shows where the way runs: sticks with a red rag from one to the next, and stones on the outside of each bend
    for i, (m, side) in enumerate(((404, -1), (413, 1), (422, -1), (431, 1), (446, 1), (505, 1), (511.5, -1), (524, -1), (530.5, -1))):
        x, z, yaw = at(m, 1.55 * side)
        put("trail_stick", x, z, 35 + 14 * (i % 3), f"{g}/trail stick", dy=-0.05, s=1.0 + 0.06 * (i % 3), tilt=(3, -2, 2)[i % 3], roll=(-2, 3, 0)[i % 3])
    for i, (m, side) in enumerate(((449, 1), (518, -1))):
        x, z, yaw = at(m, 1.85 * side)
        put("cairn", x, z, yaw + 70 * i, f"{g}/cairn at the bend", s=1.15)


def touches(o, ax, az, bx, bz, room=0.42):
    """Does this thing stand in the line from a to b?"""
    dx, dz = bx - ax, bz - az
    t = min(1.0, max(0.0, ((o["x"] - ax) * dx + (o["z"] - az) * dz) / max(dx * dx + dz * dz, 1e-6)))
    return math.hypot(ax + dx * t - o["x"], az + dz * t - o["z"]) < room


def level_with_way(pts, in_x, in_z):
    """How high the joints of a railing are: as high as whoever leans against it stands. That is 0.3 m nearer to the way, where the land has not
    begun to fall. in_x, in_z: toward the way, one for every joint. Also tells the longest gap under the boards."""
    def foot(x, z, ix, iz):
        return max(ground(x + ix * d, z + iz * d) for d in (0.0, 0.1, 0.2, 0.3, 0.4))
    high = [foot(x, z, ix, iz) - 0.03 for (x, z), ix, iz in zip(pts, in_x, in_z)]
    for i in range(len(pts) - 1):  # the land may rise between two posts
        (ax, az), (bx, bz) = pts[i], pts[i + 1]
        more = max(foot(ax + (bx - ax) * t, az + (bz - az) * t, in_x[i], in_z[i]) - 0.08 - (high[i] + (high[i + 1] - high[i]) * t) for t in (0.2, 0.35, 0.5, 0.65, 0.8))
        if more > 0:
            high[i] += more
            high[i + 1] += more
    under = max(high[i] + (high[i + 1] - high[i]) * t - ground(pts[i][0] + (pts[i + 1][0] - pts[i][0]) * t - in_x[i] * 0.06, pts[i][1] + (pts[i + 1][1] - pts[i][1]) * t - in_z[i] * 0.06)
                for i in range(len(pts) - 1) for t in (0.0, 0.25, 0.5, 0.75, 1.0))
    return high, under


def room_beside(o, pts, inward, q, w, side, room=1.1):
    """Low things that one runs up, right before a railing, are stairs over it. They step aside, toward the way but not onto it."""
    for i, (a, b) in enumerate(zip(pts, pts[1:])):
        ix, iz = inward[i]
        away = (o["x"] - a[0]) * ix + (o["z"] - a[1]) * iz
        along = ((o["x"] - a[0]) * (b[0] - a[0]) + (o["z"] - a[1]) * (b[1] - a[1])) / max((b[0] - a[0]) ** 2 + (b[1] - a[1]) ** 2, 1e-6)
        if not -0.3 <= along <= 1.3 or not -0.6 < away < room:
            continue
        x, z = o["x"] + ix * (room - away), o["z"] + iz * (room - away)
        k = int(np.hypot(*(q - (x, z)).T).argmin())
        beside = float(np.hypot(*(q[k] - (x, z))))
        if beside < w / 2 + 0.55:  # no room left before it: then a little further along the way
            rail = np.array(pts)
            for far in (d * sign for d in range(1, 12) for sign in (1, -1)):
                j = min(max(k + far, 1), len(q) - 2)
                t = (q[j + 1] - q[j - 1]) / np.hypot(*(q[j + 1] - q[j - 1]))
                x, z = q[j][0] + t[1] * side * (w / 2 + 0.7), q[j][1] - t[0] * side * (w / 2 + 0.7)
                if np.hypot(*(rail - (x, z)).T).min() > 1.6 and abs(ground(x, z) - ground(*q[j])) < 0.45 and not any(
                        o2 is not o and math.hypot(o2["x"] - x, o2["z"] - z) < 1.2 for o2 in props if not o2["n"].startswith("bunting")):
                    beside = w / 2 + 0.7
                    break
            else:
                notes.append(f"finds no place beside a railing: {o['id']} at ({o['x']:.1f}, {o['z']:.1f})")
                return
        print(f"  makes room for a railing: {o['id']} from ({o['x']:.1f}, {o['z']:.1f}) to ({x:.1f}, {z:.1f}), {beside:.1f} m from the middle of the way")
        o["y"] = round(o["y"] + ground(x, z) - ground(o["x"], o["z"]), 3)
        o["x"], o["z"] = round(x, 3), round(z, 3)
        return


STEEP, DEEP = 2.7, 4.5  # a cliff: so many metres lower three metres further on, and so far below the way


def rails(far=14.0):
    """A railing on the outside of every bend where whoever runs straight on falls off a cliff. At night one sees ten metres of the way."""
    for way, (w, p) in PATH.items():
        run = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(p, axis=0).T))])
        s = np.arange(0, run[-1], 1.0)
        q = np.stack([np.interp(s, run, p[:, 0]), np.interp(s, run, p[:, 1])], 1)
        risky = {-1: set(), 1: set()}
        for d in (1, -1):
            r = q[::d]
            for i in range(5, len(r)):
                a = r[i] - r[i - 4]
                a = a / max(np.hypot(*a), 1e-6)
                left = None
                for step in np.arange(1.0, far, 0.5):
                    e = r[i] + a * step
                    dist = np.hypot(*(q - e).T)
                    k = int(dist.argmin())
                    if dist[k] < w / 2 + 0.6:
                        continue
                    here = ground(*q[k])
                    if left is None:
                        t = q[min(k + 1, len(q) - 1)] - q[max(k - 1, 0)]
                        left = k, 1 if t[1] * (e[0] - q[k][0]) - t[0] * (e[1] - q[k][1]) > 0 else -1
                    if ground(*e) > here + 1.2:
                        break  # there is a wall in the way, or a slope one notices
                    if ground(*e) - ground(*(e + a * 3)) > STEEP and here - ground(*(e + a * 3)) > DEEP:
                        risky[left[1]].add(left[0])
                        break
        for side, marks in risky.items():
            groups = []
            for k in sorted(marks):
                if groups and k - groups[-1][1] <= (24 if ground(*q[k]) > 90 else 12):  # no gaps of a few metres: they look like a way out. In the snow still less
                    groups[-1][1] = k
                else:
                    groups.append([k, k])
            for k0, k1 in groups:
                k0, k1 = max(k0 - 2, 1), min(k1 + 2, len(q) - 2)
                if k1 - k0 < 4:
                    continue
                best = None
                for gap in (0.62, 0.8, 1.0, 1.2, 1.4, 1.6):
                    edge = []
                    for k in range(k0, k1 + 1):
                        t = q[min(k + 2, len(q) - 1)] - q[max(k - 2, 0)]
                        t = t / np.hypot(*t)
                        edge.append((q[k][0] + t[1] * side * (w / 2 + gap), q[k][1] - t[0] * side * (w / 2 + gap)))
                    edge = np.array(edge)
                    long = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(edge, axis=0).T))])
                    n = max(1, int(round(long[-1] / 2.0)))
                    pts = [(float(np.interp(f, long, edge[:, 0])), float(np.interp(f, long, edge[:, 1]))) for f in np.linspace(0, long[-1], n + 1)]
                    bad = 0
                    for (ax, az), (bx, bz) in zip(pts, pts[1:]):
                        mx, mz = (ax + bx) / 2, (az + bz) / 2
                        bad += 3 * (min(np.hypot(*(o[1] - (mx, mz)).T).min() - o[0] / 2 for o in PATH.values()) < 0.3)
                        way_x, way_z = q[int(np.hypot(*(q - (mx, mz)).T).argmin())]
                        bad += any(touches(o, ax, az, bx, bz) for o in props if not o["n"].startswith(("fence", "bunting")))
                        bad += ground(mx, mz) < ground(way_x, way_z) - 1.0  # it belongs up here, not down on the slope
                    inward = []
                    for x, z in pts:
                        t = q[min(int(np.hypot(*(q - (x, z)).T).argmin()) + 1, len(q) - 1)] - q[max(int(np.hypot(*(q - (x, z)).T).argmin()) - 1, 0)]
                        t = t / np.hypot(*t)
                        inward.append((-t[1] * side, t[0] * side))
                    high, under = level_with_way(pts, *zip(*inward))
                    bad += under > 0.5  # one would see through below its boards
                    if best is None or bad < best[0]:
                        best = bad, gap, pts, high, under
                bad, gap, pts, high, under = best
                before = len(props)
                group, posts = "Mountain/railing" if way == "mountain_trail" else "Roads/railing", set()
                for o in props:
                    if o["n"] in ("cairn", "lantern_stone"):
                        room_beside(o, pts, inward, q, w, side)
                for i, (a, b) in enumerate(zip(pts, pts[1:])):
                    if any(touches(o, *a, *b) for o in props if not o["n"].startswith(("fence", "bunting"))):
                        continue  # a lamp post closes the gap as well as a board
                    flat = math.hypot(b[0] - a[0], b[1] - a[1])
                    put("fence_rail", (a[0] + b[0]) / 2, (a[1] + b[1]) / 2, math.degrees(math.atan2(-(b[1] - a[1]), b[0] - a[0])), group,
                        y=(high[i] + high[i + 1]) / 2, s=round(math.hypot(flat, high[i + 1] - high[i]) / 2, 3), roll=math.degrees(math.atan2(high[i + 1] - high[i], flat)))
                    posts |= {i, i + 1}
                before = len(props) - before
                for i in sorted(posts):
                    a, b = pts[max(i - 1, 0)], pts[min(i + 1, len(pts) - 1)]
                    put("fence_post", *pts[i], math.degrees(math.atan2(-(b[1] - a[1]), b[0] - a[0])) + 90 * (i * 7 % 4), f"{group} post", y=high[i] - 0.05 * (i * 5 % 3) / 2, s=1.0)
                x, z = q[(k0 + k1) // 2]
                print(f"  railing: {way} at {(k0 + k1) // 2} m ({x:.1f}, {z:.1f}) y {ground(x, z):.0f}, {k1 - k0} m long, {before} pieces, {gap} m beside it, "
                      f"land up to {under:.2f} m below its foot, {bad} in trouble")


def plots():
    """The ground that built things take up."""
    return [(p, model(p["n"]).lo * p["s"], model(p["n"]).hi * p["s"]) for p in props if p["n"] and not p["n"].startswith(OPEN)]


def makes_way(i, built):
    """The built thing in whose place this grows or lies, or None. WorldBuilder leaves it out then (Occupied)."""
    if i["n"].startswith(("lily", "cliff")):
        return None
    m = model(i["n"])
    half = (m.hi - m.lo) / 2
    r = 0.75 if i["n"].startswith("tree_") else 0.05 if m.hi[1] - m.lo[1] < 0.7 else min(half[0], half[2]) * 0.7 * i["s"]
    for p, lo, hi in built:
        dx, dz = i["x"] - p["x"], i["z"] - p["z"]
        if dx * dx + dz * dz > 400 or abs(i["y"] - p["y"]) > 4:
            continue
        a = math.radians(p["r"])
        u, v = dx * math.cos(a) - dz * math.sin(a), dx * math.sin(a) + dz * math.cos(a)
        front = 2.2 if p["n"] in ("bench", "telescope", "log_seat") else 0
        swing = 1.7 if p["n"] == "swing" else 0
        if lo[0] - r - swing * 0.18 < u < hi[0] + r + swing * 0.18 and lo[2] - r - swing < v < max(hi[2], front) + r + swing:
            return p
    return None


def check_plants():
    """WorldBuilder takes away what grows inside a built thing. That must not happen to what was planted here on purpose."""
    gone, built = 0, plots()
    for own, i in [(False, i) for i in ISLAND["items"]] + [(True, i) for i in plants]:
        p = makes_way(i, built)
        if p is not None:
            gone += 1
            if own:
                notes.append(f"cleared away: {i['n']} at ({i['x']:.1f}, {i['z']:.1f}) grows into {p['id']}")
    return gone


def check_ways():
    """Every place can still be walked to between all the solid things, no way is too steep, and there are not too many things."""
    from PIL import Image
    from scipy import ndimage as ndi
    walk = np.asarray(Image.open(os.path.join(OUT, "extra.png")))[::-1, :, 1] > 127
    walk = walk.repeat(2, 0).repeat(2, 1)  # cells of 0.375 m
    cell = SIZE / walk.shape[0]
    grid = lambda v: np.clip(((v + HALF) / cell).astype(int), 0, walk.shape[0] - 1)
    ground_walk = walk.copy()
    for p in props:
        if p["n"] and not p["n"].startswith(SOFT + ("heart_", "windmill", "lighthouse", "bell_shrine", "sluice", "watermill")):
            pts = placed(p, model(p["n"]).corners.reshape(-1, 3))
            g = grounds(pts[:, 0], pts[:, 2])
            pts = pts[(pts[:, 1] > g + 0.3) & (pts[:, 1] < g + 1.6)]
            walk[grid(pts[:, 2]), grid(pts[:, 0])] = False
    walk &= ~ndi.binary_dilation(ground_walk & ~walk, iterations=1)
    for deck, (x, _, z), half in (("bridge", PLACE["mill_bridge"], (9, 1.4)), ("bridge", PLACE["beach_bridge"], (11, 1.4))):
        walk[grid(np.array([z - half[1]]))[0]:grid(np.array([z + half[1]]))[0] + 1, grid(np.array([x - half[0]]))[0]:grid(np.array([x + half[0]]))[0] + 1] = True
    label, _ = ndi.label(walk, np.ones((3, 3)))
    home = label[grid(np.array([-226.0]))[0], grid(np.array([4.0]))[0]]
    goals = [(k, PLACE[k][0], PLACE[k][2], 9) for k in ("windmill", "stones", "giant_tree", "ruins", "cherry", "camp", "hot_spring", "summit", "lake_dock", "viewpoint", "mill", "lighthouse", "picnic", "forest_gate", "swing")]  # the pasture has a gate
    goals += [(p["id"], p["x"], p["z"], 5) for p in props if p["use"] or p["n"] in ("chest", "bench", "tent", "hammock", "telescope", "marimba", "mailbox", "easel", "bell_small")]
    zz, xx = np.nonzero(label == home)
    from scipy.spatial import cKDTree
    d = cKDTree(np.stack([xx, zz], 1) * cell - HALF).query([(x, z) for _, x, z, _ in goals])[0]
    for (k, x, z, r), far in zip(goals, d):
        if far > r and not k.startswith(("Islet", "Sky", "Harbour", "Sea")) and k not in ("Lake/Lake Gate", "Lake/Dock Edge", "Play/SandCastle"):  # the castle stands on wet sand, which only animals keep off
            notes.append(f"out of reach: nobody can walk to {k} at ({x:.0f}, {z:.0f}), the closest spot is {far:.1f} m away")
    for q in ISLAND["paths"]:
        t = np.array([[c["x"], c["y"], c["z"]] for c in q["points"]])
        climb = np.abs(np.diff(t[:, 1])) / np.maximum(np.hypot(np.diff(t[:, 0]), np.diff(t[:, 2])), 1e-3)
        if climb.max() > 0.85:
            notes.append(f"too steep: {q['name']} climbs {climb.max():.2f}")
    total = len(props) + len(plants) + len(ISLAND["items"])
    if total > MOST_THINGS:
        notes.append(f"too much: {total} things, {MOST_THINGS} are allowed")
    if [p["name"] for p in ISLAND["places"]] != list(PLACES):
        notes.append("places: island.json and layout.py do not name the same ones")
    spots = [(p["x"], p["z"]) for p in props if p["n"] == "chest" and len(p["id"].partition("/")[2]) <= 6]
    if len({(round(x), round(z)) for x, z in spots}) < len(spots):
        notes.append("two chests would share one place in the saved game")
    return total


def water_level(x, z):
    """Island.WaterLevel with a full river."""
    here = ground(x, z)
    lx, lz = (x - PLACE["lake_centre"][0]) / 72, (z - PLACE["lake_centre"][2]) / 58
    dx, _, dz = PLACE["sluice"]
    if (dz + 0.4 < z < dz + 24 and abs(x - dx - 2) < 7 or z > dz and lx * lx + lz * lz < 1) and here < LAKE_LEVEL:
        return LAKE_LEVEL
    if 50 <= x <= 175 and z <= 5:
        a, b = RIVER_XZ[:-1], RIVER_XZ[1:]
        d = b[:, :2] - a[:, :2]
        t = np.clip(((x - a[:, 0]) * d[:, 0] + (z - a[:, 1]) * d[:, 1]) / np.maximum((d * d).sum(1), 1e-5), 0, 1)
        far = np.hypot(x - a[:, 0] - d[:, 0] * t, z - a[:, 1] - d[:, 1] * t)
        i = int(far.argmin())
        wide, level = (a[i, k] + (b[i, k] - a[i, k]) * t[i] for k in (2, 3))
        if far[i] <= wide * 0.6 and level > here:
            return float(level)
    sx, sy, sz = PLACE["hot_spring"]
    if math.hypot(x - sx, z - sz) < 3.6:
        return sy + 0.55
    return 0.0


def check_rules():
    """The same rules as the edit mode test DressingHasValidNamesTransformsAndComponents, so that a mistake shows here first."""
    import glob
    import re
    wet = {"sea_stack_a", "sea_stack_b", "sea_arch", "sluice", "hot_spring", "pier_straight", "pier_end", "rowboat", "sailboat", "buoy", "stepping_stone", "bridge_stone", "bridge_wood"}
    code = "".join(open(f, encoding="utf-8").read() for f in glob.glob(os.path.join(ROOT, "Assets", "Game", "Stillwind", "**", "*.cs"), recursive=True))
    known = set(re.findall(r"\bclass (\w+)", code)) | {"Still"}
    for p in props + plants:
        who = f"{p.get('id', 'plant')} ({p['n']}) at ({p['x']:.1f}, {p['z']:.1f})"
        if "id" in p:
            parts = p["id"].split("/")
            if len(parts) not in (2, 3) or not all(q.strip() for q in parts):
                notes.append(f"name: {who} needs a Group/Name or a Group/Whole/Part id")
            notes.extend(f"behaviour: {who} asks for {u}, which does not exist" for u in p["use"].split() if u not in known)
            if not p["n"] and p["use"] in ("", "Still"):
                notes.append(f"nothing: {who} has neither a model nor a behaviour")
        if p["n"] and p["n"] not in FILES:
            notes.append(f"model: {who} has no FBX file")
        if not (abs(p["x"]) < HALF and abs(p["z"]) < HALF and p["s"] > 0 and all(math.isfinite(p[k]) for k in ("x", "y", "z", "r", "s"))):
            notes.append(f"numbers: {who} is off the map or has no size")
        elif p["y"] < max(0.0, water_level(p["x"], p["z"])) and p["n"] not in wet:
            notes.append(f"under water: {who} is at {p['y']:.2f} m, the water at {water_level(p['x'], p['z']):.2f} m")


def check_toys():
    """Toys build their own shapes, so nobody sees here how big they are: keep everything else at arm's length."""
    items = [i for i in ISLAND["items"] if ROOM.get(i["n"], 0.5) > 0.2]
    for t in props:
        if t["n"] or not t["id"].startswith("Play/"):
            continue
        for o in props + plants + items:
            if o is t or not o["n"] or o["n"].startswith(("grass", "flower")):
                continue
            free = math.hypot(o["x"] - t["x"], o["z"] - t["z"]) - ROOM.get(o["n"], 0.5)
            if free < 1.0:
                notes.append(f"toy: {t['id']} at ({t['x']:.1f}, {t['z']:.1f}) has {o['n']} {free:.1f} m away")


def check_arrival():
    """A new journey begins on the pier: boards under the feet, and room for the two explorers and the camera that looks at them."""
    x, _, z = PLACE["arrival"]
    if not any(p["n"] in ("pier_straight", "pier_end") and abs(p["x"] - x) < 1.2 and abs(p["z"] - z) < 1.9 and p["y"] > 0.5 for p in props):
        notes.append(f"arrival: no deck under ({x:.1f}, {z:.1f}), a new journey would begin in the water")
    for p in props + plants:
        if 4.9 <= p["x"] <= 7.1 and -268 <= p["z"] <= -245 and p["n"] not in ("pier_straight", "pier_end", "lantern_post"):
            notes.append(f"arrival: {p.get('id', p['n'])} at ({p['x']:.1f}, {p['z']:.1f}) stands where the explorers are chosen")


def preview():
    from PIL import Image, ImageDraw
    k = 6
    src = Image.open(os.path.join(ROOT, "tools/art/previews/World/map.png")).convert("RGB")
    f = src.width / SIZE
    boxes = {"village": (-62, 62, -276, -156), "windmill": (-160, -20, -200, -100), "lake": (86, 170, -145, 50), "beach_light": (66, 270, -260, -170), "centre": (-30, 70, -60, 110), "west": (-275, -120, -20, 110), "high": (-10, 125, 130, 300), "cherry": (-215, -125, 170, 245),
             "meadow": (-80, 80, -170, -20), "ridge": (-130, 45, 90, 310), "cove": (-265, -165, 90, 160), "shore": (170, 262, -40, 130)}
    for name, (x0, x1, z0, z1) in boxes.items():
        im = src.crop((int((x0 + HALF) * f), int((HALF - z1) * f), int((x1 + HALF) * f), int((HALF - z0) * f))).resize(((x1 - x0) * k, (z1 - z0) * k), Image.LANCZOS)
        d = ImageDraw.Draw(im)
        for p in props + [dict(q, plant=1) for q in plants]:
            if not (x0 < p["x"] < x1 and z0 < p["z"] < z1):
                continue
            a, b = (p["x"] - x0) * k, (z1 - p["z"]) * k
            r = ROOM.get(p["n"], 0.5) * k
            col = "#2f8f3a" if "plant" in p else "#ffcc33" if "lantern" in p["n"] else "#d6453d" if ROOM.get(p["n"], 0) > 1.4 else "#ffffff"
            d.ellipse((a - r, b - r, a + r, b + r), outline=col, width=2)
            t = math.radians(p["r"])
            d.line((a, b, a + math.sin(t) * r * 1.8, b - math.cos(t) * r * 1.8), fill=col, width=2)
        im.save(os.path.join(ROOT, f"tools/art/previews/World/dress_{name}.png"))


if __name__ == "__main__":
    options(__doc__, "--preview", "--slopes")
    for part in (village, harbour, windmill_hill, pasture, meadow, camp, lake, beach, west, heights, sea, scenes):
        part()
    play(put, off, PLACE)
    climb()
    rails()
    check_toys()
    check_rules()
    check_shapes()
    gone = check_plants()
    total = check_ways()
    check_arrival()
    with open(os.path.join(OUT, "dressing.json"), "w") as f:
        json.dump({"props": props, "plants": plants}, f, separators=(",", ":"))
    print(f"{len(props)} props, {len(plants)} plants, {len(set(p['n'] for p in props))} kinds of model, {total} things on the island ({gone} of them make room for something built), {len(notes)} complaints")
    for n in notes:
        print("  " + n)
    print(f"{len(follows)} things follow the slope they stand on" + (":" if "--slopes" in sys.argv else " (--slopes names them)"))
    for n in follows if "--slopes" in sys.argv else ():
        print("  " + n)
    if "--preview" in sys.argv:
        preview()
