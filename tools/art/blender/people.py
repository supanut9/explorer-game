"""The people of Stillwind: two playable explorers and seven villagers.

    blender -b --factory-startup -t 4 -P tools/art/blender/people.py -- explorer_f [more names] [+pose] [+face] [+sheet] [+draft]

Without flags every character is built, exported to Assets/Art/Models/Characters and photographed from all sides, in the
test poses and as a face close-up (tools/art/previews/Characters). +pose, +face and +sheet limit the pictures, +draft
skips the export. people_kit.py has the modelling tools, people_head.py heads and hair, people_body.py bodies and gear.
"""
import math
import os
import random
import sys
import time

import bpy
import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import swlib as sw  # noqa: E402
from people_body import *  # noqa: E402,F403
from people_head import Face, Head, around, cap, goggles, hairline, headband, lock, nape_hair, settle, wisps  # noqa: E402
from people_kit import *  # noqa: E402,F403
from people_wear import *  # noqa: E402,F403

sw.PALETTE.update({
    "eye_iris_green": "#5BB283", "eye_shine": "#FFFFFF", "blush_a": "#F4B797", "mouth_line": "#8A4238", "mouth_dark": "#5E2329", "tongue": "#E3807A", "tooth": "#FFFDF5",
    "hair_auburn": "#A8502A", "eye_iris_amber": "#D99A3C", "blush_b": "#CE8266", "lens": "#9FD3DC", "cloth_slate": "#4C566E", "leather_tan": "#B9804D", "leather_dark": "#6A4432", "sole": "#4A3A34", "cloth_umber": "#7A5344", "canvas": "#DDC28E", "canvas_moss": "#8B9468",
    "skin_tan": "#E0A878", "skin_d": "#6B4431", "blush_c": "#A5614A", "blush_tan": "#DB9169", "eye_iris_blue": "#6FA6D8", "eye_iris_brown": "#9A6236", "cloth_plum": "#7E5273", "cloth_sky": "#8DB7D6",
})

GROUP = "Characters"
FLAGS = {a for a in sw.args() if a.startswith("+")}


class Person:
    """Collects pieces, then binds, bakes, exports and photographs them."""

    def __init__(self, name, rig, head):
        self.name, self.rig, self.head, self.pieces, self.t0, self.k = name, rig, head, [], time.time(), 1.0

    def add(self, *pieces):
        for p in pieces:
            self.pieces += p if isinstance(p, (list, tuple)) else [p]
        return pieces[0]

    def pair(self, pieces):
        """Add left pieces and their mirror images, with the same tint."""
        for p in pieces if isinstance(pieces, (list, tuple)) else [pieces]:
            self.pieces += p.both()

    def resize(self, face, k):
        """Children and small people are modelled at adult size and shrunk as a whole."""
        self.k = k
        for p in self.pieces:
            p.v = p.v * k
            p.uv = None if p.uv is None else [[(a * k, b * k) for a, b in u] for u in p.uv]
        for block in face.data.shape_keys.key_blocks:
            co = np.zeros(len(face.data.vertices) * 3, dtype=np.float32)
            block.data.foreach_get("co", co)
            block.data.foreach_set("co", co * k)
        co = np.zeros(len(face.data.vertices) * 3, dtype=np.float32)
        face.data.vertices.foreach_get("co", co)
        face.data.vertices.foreach_set("co", co * k)
        face.data.update()

    def finish(self, face, scale=1.0):
        if scale != 1.0:
            self.resize(face, scale)
        cull(self.pieces)
        arm = sw.armature("rig", [(n, up, tuple(float(q) * scale for q in at)) for n, up, at in self.rig.joints()])
        body = to_object("body", self.pieces)
        sw.bake([body], 0.35, 40, False)
        finish_shade(body, self.pieces)
        set_normals(body, self.pieces)
        bind(body, arm)
        sw.rigid_bind(face, arm, "head")
        self.arm, self.body, self.face = arm, body, face
        tris = sw.tri_count([body, face])
        lo, hi = sw.bounds([body, face])
        print(f"PERSON {self.name} tris={tris} (body {tris - face['tris']}, face {face['tris']}) top={hi.z:.3f} minz={lo.z:.3f} width={hi.x - lo.x:.2f} depth={hi.y - lo.y:.2f} bones={len(arm.data.bones)} "
              f"mats={sorted({m.name for o in (body, face) for m in o.data.materials})}")
        if "+draft" not in FLAGS:
            sw.export(self.name, GROUP, [arm, body, face], rigged=True)
        shots = FLAGS & {"+pose", "+face", "+sheet"} or {"+pose", "+face", "+sheet"}
        out = os.path.join(sw.PREVIEWS, GROUP, self.name)
        mid, h = (0, 0.02, hi.z * 0.5), hi.z * 1.12
        if "+sheet" in shots:
            shoot(out + ".png", [dict(yaw=0, pitch=4, at=mid, span=h), dict(yaw=-35, pitch=8, at=mid, span=h), dict(yaw=90, pitch=4, at=mid, span=h), dict(yaw=180, pitch=8, at=mid, span=h),
                                 dict(yaw=145, pitch=16, at=mid, span=h)], (420, 640), 5)
        if "+face" in shots:
            self.face_sheet(out + "_face.png")
        if "+pose" in shots:
            self.pose_sheet(out + "_pose.png")
        if "+holes" in FLAGS:
            for label, rots in self.test_poses():
                if label in ("rest", "reach", "knee 100 thigh 80"):
                    pose(arm, {k: v for k, v in rots.items() if k in arm.pose.bones})
                    see_through([body, face], label)
            pose(arm, {})
        print(f"TIME {self.name} {time.time() - self.t0:.1f}s")

    def key(self, **values):
        def f():
            for k in self.face.data.shape_keys.key_blocks[1:]:
                k.value = values.get(k.name, 0.0)
        return f

    def face_sheet(self, path):
        at, sp = (0, 0.0, (self.head.c[2] + 0.02) * self.k), 0.56 * self.k * max(1.0, self.head.w / 0.185)
        shoot(path, [dict(yaw=0, pitch=2, at=at, span=sp, before=self.key()), dict(yaw=-32, pitch=4, at=at, span=sp), dict(yaw=90, pitch=2, at=at, span=sp), dict(yaw=22, pitch=-8, at=at, span=sp),
                     dict(yaw=0, pitch=2, at=at, span=sp, before=self.key(blink=1)), dict(yaw=-18, pitch=2, at=at, span=sp, before=self.key(smile=1)),
                     dict(yaw=18, pitch=2, at=at, span=sp, before=self.key(open=1)), dict(yaw=0, pitch=2, at=at, span=sp, before=self.key(brow_up=1, open=0.5)),
                     dict(yaw=0, pitch=2, at=at, span=sp, before=self.key(look_l=1)), dict(yaw=0, pitch=2, at=at, span=sp, before=self.key(look_r=1)),
                     dict(yaw=0, pitch=2, at=at, span=sp, before=self.key(look_u=1, look_l=0.6)), dict(yaw=0, pitch=2, at=at, span=sp, before=self.key(look_d=1, look_r=0.6))], (480, 480), 4)
        self.key()()

    def test_poses(self):
        r = self.rig
        a = r.arm_dir
        bend = unit(np.cross(a, FRONT))  # turns the left arm from its rest direction towards the front
        m = vec(1, -1, -1)  # mirror a rotation axis to the right side
        X, Y, Z = vec(1, 0, 0), vec(0, 1, 0), vec(0, 0, 1)
        drop = 90 - math.degrees(math.asin(-a[2]))
        return [
            ("rest", {}), ("arms down", {"arm_l": (Y, drop - 8), "arm_r": (Y, -(drop - 8)), "forearm_l": (bend, 14), "forearm_r": (bend * m, 14)}),
            ("overhead", {"arm_l": [(Y, -112)], "shoulder_l": (Y, -14), "arm_r": (Y, -(drop - 10))}),
            ("reach", {"arm_l": [(bend, 82)], "shoulder_l": (bend, 8), "arm_r": (Y, -(drop - 10)), "fingers_l": (Y, 66)}),
            ("elbow 100", {"forearm_l": (bend, 100), "arm_r": (Y, -(drop - 10)), "forearm_r": (vec(1, 0, 0), -100)}),
            ("knee 100 thigh 80", {"thigh_l": (X, -80), "shin_l": (X, 100), "arm_l": (Y, drop - 12), "arm_r": (Y, -(drop - 12)), "hem_f": (X, -42)}),
            ("twist 35 head 60", {"spine": (Z, 15), "chest": (Z, 20), "neck": (Z, 20), "head": (Z, 40), "arm_l": (Y, drop - 14), "arm_r": (Y, -(drop - 14))}),
            ("run", {"root": (X, 8), "thigh_l": (X, -55), "shin_l": (X, 65), "thigh_r": (X, 32), "shin_r": (X, 48), "foot_r": (X, 20), "chest": (Z, -12), "arm_l": [(Y, drop - 14), (X, 42)], "forearm_l": (vec(1, 0, 0), -80),
                     "arm_r": [(Y, -(drop - 14)), (X, -40)], "forearm_r": (vec(1, 0, 0), -80), "hair_1": (X, 35), "hair_2": (X, 20), "hem_f": (X, -20), "hem_b": (X, 25)}),
            ("tiptoe", {"thigh_l": (X, -38), "shin_l": (X, 76), "foot_l": (X, 8), "toe_l": (X, -44), "thigh_r": (X, -38), "shin_r": (X, 76), "foot_r": (X, 8), "toe_r": (X, -44)}),
            ("kneel", {"thigh_l": (X, -78), "shin_l": (X, 84), "thigh_r": (X, 8), "shin_r": (X, 82), "foot_r": (X, -30), "toe_r": (X, -52), "hem_f": (X, -40), "arm_l": (Y, drop - 12), "arm_r": (Y, -(drop - 12))}),
            ("sit", {"thigh_l": [(X, -84), (Z, 6)], "thigh_r": [(X, -84), (Z, -6)], "shin_l": (X, 86), "shin_r": (X, 86), "arm_l": [(Y, drop - 12), (X, -24)], "arm_r": [(Y, -(drop - 12)), (X, -24)], "forearm_l": (X, -50), "forearm_r": (X, -50), "hem_f": (X, -60)}),
        ]

    def pose_sheet(self, path):
        cams = []
        views = {"rest": (-30, 8), "arms down": (-30, 8), "overhead": (-20, 6), "reach": (-50, 10), "elbow 100": (-25, 8), "knee 100 thigh 80": (-55, 8), "twist 35 head 60": (0, 8), "run": (-75, 6), "tiptoe": (-55, 6), "kneel": (-70, 8), "sit": (-40, 14)}
        for name, rots in self.test_poses():
            rots = {k: v for k, v in rots.items() if k in self.arm.pose.bones}
            yaw, pitch = views[name]
            h = self.rig.head * 1.38 * self.k
            if name == "tiptoe":  # sole and boot must stay together
                cams.append(dict(yaw=yaw, pitch=-4, at=(0, -0.04 * self.k, h * 0.12), span=h * 0.24, before=lambda q=rots: pose(self.arm, q)))
                continue
            cams.append(dict(yaw=yaw, pitch=pitch, at=(0, 0, h * (0.62 if name in ("overhead", "reach", "elbow 100") else 0.5)), span=h * (0.80 if name in ("overhead", "reach", "elbow 100") else 1.05), before=lambda q=rots: pose(self.arm, q)))
        extra = [dict(cams[2], yaw=150, pitch=14), dict(cams[5], yaw=60), dict(cams[7], yaw=140, pitch=14), dict(cams[8], yaw=160), dict(cams[9], yaw=-80, at=(-0.09 * self.k, 0.30 * self.k, h * 0.20), span=h * 0.34),
                 dict(cams[3], yaw=-10, pitch=-10, at=(0.13 * self.k, -0.36 * self.k, h * 0.70), span=h * 0.20)]  # the closed hand
        shoot(path, cams + extra, (420, 520), 4)
        pose(self.arm, {})


def gathered(k=0.012):
    """For cap(volume=...): the hair gets thinner towards the nape by k, or it stands off the neck like the rim of a helmet."""
    return lambda d: -k * float(smooth(-0.38, -0.82, d[2]))


# ------------------------------------------------------------------ explorers
def explorer_f():
    """Coral jacket, cream tunic, high ponytail: quick, curious, always leaning into the wind."""
    r = Rig(hair=[(0, 0.165, 1.452), (0, 0.235, 1.335)], hem=(0.10, 0.62), shoulder=(0.138, 0.004, 0.982), upper=0.188, fore=0.168, hip_x=0.080, hand=1.22, foot=1.07, neck=1.074, head=1.128, torso=[
        (0.50, (.150, .112, .120, .004)), (0.60, (.146, .106, .114, .004)), (0.67, (.122, .091, .091, .002)), (0.74, (.119, .091, .087, .000)), (0.84, (.129, .101, .093, .000)),
        (0.92, (.135, .103, .097, .002)), (0.98, (.131, .095, .095, .004)), (1.03, (.106, .079, .083, .005)), (1.06, (.078, .066, .068, .004)), (1.085, (.060, .057, .057, .003)), (1.12, (.055, .053, .053, .002))])
    h = Head((0, -0.012, 1.315), w=0.179, d=0.172, up=0.196, dn=0.190)
    p = Person("explorer_f", r, h)
    S = "hair_auburn"

    # head
    p.add(h.skin("skin_a"))
    p.pair(h.ear("skin_a", inner="blush_a"))
    line = hairline([(0, 40), (28, 36), (50, 25), (66, 8), (78, -4), (91, 5), (101, -10), (109, -28), (120, -46), (140, -58), (180, -64)])  # down to where the skull meets the neck
    tie = h.at(180, 44)
    pole = unit(tie - h.c)
    p.add(cap(h, line, pole, S, thick=0.024, clumps=16, per=2, rings=7, ridge=0.009, seed=4, ragged=0.03, end=0.84, volume=gathered()))
    p.add(nape_hair(h, r, line, S, neck=0.053, seed=6))
    R = ((0, 0.5), (0.35, 1.0), (0.72, 0.74), (0.92, 0.32), (1, 0.0))
    L = lambda pts, w, t, segs=8, rnd=None, split=0.0: p.add(settle(h, line, lock([h.at(a, b, q) for a, b, q in pts], w, t, S, center=h.c, segs=segs, profile=R, rnd=rnd, split=split), split).rigid("head"))
    L([(-16, 60, .028), (4, 48, .038), (26, 31, .036), (45, 14, .026), (58, 1, .016)], .115, .031, 11, 0.62, .28)
    L([(-17, 59, .028), (-5, 44, .036), (8, 30, .034), (21, 18, .026), (32, 9, .016)], .080, .027, 8, 0.40, -.30)
    L([(-20, 59, .028), (-28, 45, .034), (-37, 30, .032), (-45, 16, .022), (-49, 5, .012)], .082, .027, 9, 0.70, -.25)
    L([(-17, 57, .030), (-13, 43, .036), (-10, 30, .030), (-13, 19, .018), (-19, 12, .010)], .040, .018, 7, 0.55)
    L([(-24, 60, .026), (-42, 45, .030), (-58, 28, .028), (-67, 10, .020), (-70, -6, .012)], .078, .024, 8, 0.45)
    L([(34, 48, .026), (54, 34, .030), (69, 16, .024), (75, -4, .016), (73, -22, .012), (64, -36, .020)], .066, .024, 9, 0.35)
    L([(-62, 22, .020), (-73, 6, .022), (-77, -10, .016), (-74, -24, .013), (-65, -36, .022)], .050, .020, 8, 0.30)
    # short hair that never reaches the ribbon: it tapers over the nape and ends on the scarf, inside its loop, never through it
    p.add(wisps(h, line, S, [([(162, -20), (160, -38), (155, -54), (147, -68)], .55), ([(-160, -16), (-157, -36), (-160, -54), (-168, -69)], .35), ([(126, -10), (128, -30), (134, -48), (146, -64)], .40),
                             ([(-127, -12), (-128, -32), (-133, -49), (-143, -65)], .62)]))
    base = tie + pole * 0.022
    P = ((0, .36), (.10, .52), (.34, 1.0), (.62, .88), (.85, .45), (1, 0))

    def tail(pts, w, t, up, rnd, segs=10, sides=8, ridges=4):
        q = lock([base + vec(*a) for a in pts], w, t, S, segs=segs, sides=sides, flat=0.9, up=up, profile=P, rnd=rnd, ridges=ridges, depth=0.09)
        d = np.linalg.norm(q.v - base, axis=1)
        low = smooth(0.09, 0.19, base[2] - q.v[:, 2])
        a = smooth(0.0, 0.045, d)
        q.skin({"head": 1 - a, "hair_1": a * (1 - low), "hair_2": a * low})
        q.sway = 0.25 * low
        q.loose = True
        return p.add(q)
    k = pole * -0.01
    tail([k, (0, .050, .040), (0, .105, .012), (.006, .114, -.090), (-.006, .084, -.205), (.012, .135, -.318)], .124, .052, (0, .8, .6), 0.6, 10, 10, 5)
    tail([k, (.032, .046, .034), (.062, .084, .000), (.070, .084, -.090), (.042, .066, -.180), (.084, .098, -.250)], .084, .044, (.6, .7, .4), 0.35, 8)
    tail([k, (-.032, .046, .032), (-.062, .082, -.004), (-.068, .080, -.100), (-.036, .058, -.205), (-.066, .104, -.284)], .084, .044, (-.6, .7, .4), 0.45, 8)
    # two thinner strands lie on top and part from the rest towards the tips
    tail([k, (.012, .062, .050), (.026, .134, .022), (.032, .152, -.070), (.022, .126, -.165), (.046, .158, -.232)], .050, .026, (.2, .9, .4), 0.75, 8, 5, 0)
    tail([k, (-.014, .062, .048), (-.030, .130, .018), (-.036, .150, -.085), (-.032, .120, -.200), (-.010, .150, -.276)], .046, .026, (-.2, .9, .4), 0.25, 8, 5, 0)
    p.add(torus(base + pole * .002, .043, (.014, .019), "cloth_teal", n=14, m=6,  # wide enough to lie around all of the hair
                 axis=pole + vec(0, .15, .1)).rigid("head"))
    for sx, drop in ((1, .135), (-1, .105)):  # ribbon ends
        q = lock([base + vec(sx * .026, .000, .010), base + vec(sx * .072, .030, -.004), base + vec(sx * .088, .050, -.060), base + vec(sx * .096, .066, -drop)], .036, .006, "cloth_teal", up=(sx * .7, .5, .4), segs=5, sides=4,
                 profile=((0, .45), (.4, .9), (1, 1.0)), rnd=.6)
        q.skin({"head": 1 - smooth(0, .05, np.linalg.norm(q.v - base, axis=1)), "hair_1": smooth(0, .05, np.linalg.norm(q.v - base, axis=1))})
        q.sway = .3 * smooth(.02, .13, base[2] - q.v[:, 2])
        p.add(q)

    # neck, tunic front, jacket
    p.add(loft([hring(z, q, q, cy=y, n=11, p=2.0) for z, q, y in ((1.060, .051, .006), (1.100, .049, .005), (1.160, .053, .002))], "skin_a").skin(lambda P: r.trunk(P[:, 2]))).keep = 0.55
    rows = [0.704, 0.735, 0.785, 0.835, 0.880, 0.920, 0.958, 0.994, 1.026, 1.050, 1.072]
    sleeve = [(0.028, (.055, .058)), (0.062, (.052, .055)), (0.120, (.051, .053)), (0.160, (.054, .056)), (0.180, (.056, .059)), (0.200, (.057, .060)), (0.230, (.060, .061)), (0.254, (.056, .056)), (0.268, (.044, .044))]
    front = [(0.70, .082), (0.76, .060), (0.84, .034), (0.92, .017), (0.98, .008), (1.02, .0045), (1.09, .004)]
    p.add(under_front(r, [0.665, 0.72, 0.78, 0.85, 0.92, 0.98, 1.04], "cloth_cream", front, grow=0.001))
    jacket = p.add(top(r, rows, "cloth_coral", 4, sleeve, grow=0.012, folds=0.0036, opening=front, flare=[(0.70, .020), (0.76, .006), (0.82, .0)], hem=lambda t: 0.030 * np.exp(-(np.minimum(t, 2 * np.pi - t) / 0.75) ** 2)))
    p.add(trim(jacket, jacket.edge, "cloth_cream", out=0.004, over=0.012, thick=0.007, facing=0.022))
    p.add(collar(r, "cloth_cream"))
    for z in (0.992, 0.948):
        y = r.girth(z, 0.012)
        p.add(ball((0, y[3] - y[1] - 0.010, z), (.021, .0075, .0075), "wood", 6, 4, rnd=0.5).weights_from(jacket))
    p.pair(cuff(r, 0.262, (.048, .048), "cloth_cream", h=0.046, inner=0.018))
    p.pair(arm_tube(r, [(0.245, .034), (0.285, .033), (0.320, .029), (0.345, .026)], "skin_a", n=10))
    p.pair(arm_tube(r, [(0.308, .028), (0.312, .0355), (0.330, .0355), (0.356, .030), (0.368, .025)], "leather_dark", n=10))
    p.pair(soft_hand(r, hand(r, "skin_a", "leather_dark")))

    # tunic, belt, trousers, boots
    p.add(skirt(r, 0.552, 0.716, "cloth_cream", grow0=0.003, flare=0.040, n=20, rows=3, waves=5, wave=0.0095, dz=lambda t: 0.022 * np.cos(t) - 0.004, border="cloth_coral", hem=(0.10, 0.36), hug=1.0, hug_b=1.0))
    belt = p.add(band(r, 0.652, 0.690, "leather_dark", grow=0.006, thick=0.009))
    y = r.girth(0.671, 0.018)
    p.add(buckle(vec(0, y[3] - y[1], 0.671), LEFT, FRONT, UP, 0.042, 0.036).weights_from(belt))
    trs = p.add(trousers(r, "cloth_umber", [(0.481, (.079, .088)), (0.425, (.083, .089)), (0.375, (.086, .090)), (0.345, (.086, .090)), (0.320, (.083, .086)), (0.298, (.072, .074)), (0.284, (.056, .057))], top_z=0.592, gather=[(0.284, .050), (0.300, .050), (0.345, .022), (0.400, 0.0), (0.50, 0.0)]))
    p.add(patch(trs, (0.096, -0.09, 0.398), (0.08, -1, 0.0), 0.058, 0.056, "cloth_mustard", 0.006, 3, 2, round_corners(0.40), up=(0.12, 0, 1), rnd=0.3))
    p.pair(roll(r, 0.278, 0.052, "cloth_mustard", h=0.046, thick=0.016))
    p.pair(leg_tube(r, [(0.290, .042), (0.240, .046), (0.180, .044)], "cloth_cream"))
    p.pair(boot(r, "leather_tan", "sole", top_z=0.192, cuff_mat="leather_dark", shaft=0.054, lace="cloth_cream", cap_mat="leather_dark", tab="cloth_mustard"))

    # gear
    p.add(pouch(r, belt, (50, 0.640)))
    parts, info = backpack(r, "canvas", "cloth_mustard", "leather_dark", pocket="canvas", y=0.108)
    p.add(parts)
    for q in bedroll((0, info["cy"] + 0.010, info["z"] - 0.048), 0.30, 0.052, "cloth_coral", "cloth_cream", "leather_dark"):
        p.add(q.rigid("pack"))
    for q in pack_straps(r, jacket, info, "leather_dark", x=0.086):
        p.pair(q)
    p.add(pack_extras(info, "cloth_mustard", "leather_dark", "canvas", pockets=(1,), ribbon="cloth_mustard", ribbon_at=(-0.0825, info["cy"] + 0.066, info["z"] - 0.052)))
    p.add(map_tube(info, side=1))
    p.add(tin_cup((-info["w"] / 2 - 0.018, info["cy"] + 0.010, info["z"] + 0.095), (-1, 0.35, 0)))

    f = Face(h)
    f.eyes(fold="blush_a")
    f.brows(S, at=(0.078, 0.030), w=0.031, thick=0.0110, arch=0.0085, slant=1, taper=(0.85, 1.0, 0.40))
    f.mouth(w=0.0265, curve_up=0.0084, thick=0.0046)
    f.lip("blush_a")
    f.blush("blush_a", r=(0.023, 0.014))
    p.finish(f.build())


def explorer_m():
    """Teal wrap tunic with a mustard border, goggles in tousled hair: sturdy, good-humoured, always carrying too much."""
    r = Rig(shoulder=(0.156, 0.004, 0.978), upper=0.190, fore=0.172, hip_x=0.080, hand=1.30, foot=1.12, neck=1.072, head=1.126, hem=(0.10, 0.60), torso=[
        (0.50, (.160, .122, .124, .004)), (0.60, (.154, .114, .114, .004)), (0.67, (.142, .104, .098, .002)), (0.74, (.143, .106, .098, .000)), (0.84, (.152, .114, .104, .000)),
        (0.92, (.156, .114, .108, .002)), (0.98, (.150, .105, .105, .004)), (1.03, (.122, .086, .090, .005)), (1.06, (.088, .070, .072, .004)), (1.085, (.064, .060, .060, .003)), (1.12, (.058, .056, .056, .002))])
    h = Head((0, -0.012, 1.312), w=0.181, d=0.172, up=0.190, dn=0.190, box=2.3, box_dn=2.8, jaw=0.15, chin=0.016, cheek=0.006, nose=0.022, nose_w=0.0135, eye=(0.077, -0.052))
    p = Person("explorer_m", r, h)
    S = "hair_dark"

    p.add(h.skin("skin_b", tris=664))
    p.pair(h.ear("skin_b", h=0.036, w=0.024, inner="blush_b"))
    line = hairline([(0, 40), (30, 36), (52, 24), (66, 6), (76, -14), (84, -10), (95, 7), (103, -10), (110, -28), (121, -45), (140, -57), (180, -64)])
    whorl = unit(vec(-0.10, 0.42, 0.90))
    # a thick mop above the goggle strap, short below it
    thin_nape = gathered()
    mop = lambda d: 0.034 * float(smooth(0.60, 0.80, d[2] - 0.10 * d[1])) + thin_nape(d)
    p.add(cap(h, line, whorl, S, thick=0.022, clumps=15, per=2, rings=7, ridge=0.012, seed=9, ragged=0.06, end=0.82, volume=mop))
    p.add(nape_hair(h, r, line, S, neck=0.060, clumps=5, ridge=0.007, seed=8))
    R = ((0, 0.62), (0.32, 1.0), (0.68, 0.78), (0.90, 0.36), (1, 0.0))
    L = lambda pts, w, t, segs=7, rnd=None, split=0.0: p.add(settle(h, line, lock([h.at(a, b, q) for a, b, q in pts], w, t, S, center=h.c, segs=segs, profile=R, rnd=rnd, split=split), split).rigid("head"))
    # clumps that spill over the top of the goggles, all blown the same way
    L([(-60, 80, .042), (-34, 68, .056), (-16, 57, .058), (2, 48, .052), (18, 42, .046)], .108, .034, 9, .62, .28)
    L([(20, 82, .042), (24, 69, .056), (36, 57, .056), (50, 45, .046), (62, 35, .036)], .104, .032, 9, .40, .25)
    L([(-86, 74, .040), (-64, 63, .052), (-48, 53, .052), (-35, 44, .046), (-26, 38, .042)], .090, .030, 8, .50, -.28)
    L([(-104, 62, .030), (-90, 48, .038), (-80, 32, .034), (-74, 16, .026), (-73, 2, .014)], .084, .028, 8, .72)
    L([(92, 64, .030), (86, 48, .038), (82, 32, .034), (81, 15, .026), (82, 0, .014)], .084, .028, 8, .55)
    # strands that escaped under the strap
    L([(-30, 32, .010), (-36, 22, .020), (-42, 12, .012)], .036, .014, 5, .60)
    L([(36, 32, .010), (43, 19, .020), (50, 7, .011)], .042, .015, 5, .45)
    # whorl and back
    for a, b, c, w in (((-0.026, .050, .176), (.000, .086, .238), (.050, .098, .260), .060), ((-0.046, .066, .164), (-.066, .122, .222), (-.052, .172, .240), .052)):  # cowlick
        p.add(lock([h.c + vec(*a), h.c + (vec(*a) + vec(*b)) / 2 + vec(0, 0, .010), h.c + vec(*b), h.c + vec(*c)], w, .030, S, up=(-.2, -.5, .8), segs=6, sides=6, flat=0.8, profile=((0, 0.8), (0.35, 1.0), (0.72, 0.66), (1, 0.0)), rnd=.6).rigid("head"))
    L([(-140, 76, .042), (-152, 60, .052), (-160, 44, .046), (-166, 28, .036), (-170, 14, .034)], .100, .030, 8, .45)
    L([(140, 74, .042), (148, 58, .052), (154, 42, .046), (160, 26, .036), (165, 11, .034)], .100, .030, 8, .60)
    L([(-172, 14, .014), (-176, -4, .030), (178, -22, .034), (168, -42, .046)], .084, .028, 7, .66, .20)
    L([(-118, 52, .026), (-126, 34, .032), (-133, 14, .033), (-140, -8, .034), (-149, -33, .046)], .092, .028, 8, .74)
    L([(118, 52, .026), (125, 34, .032), (132, 14, .033), (138, -8, .034), (146, -33, .046)], .092, .028, 8, .34)
    # the nape: short ends that taper down to the scarf and stay inside its loop
    p.add(wisps(h, line, S, [([(-156, -20), (-157, -38), (-161, -54), (-170, -68)], .30), ([(156, -22), (158, -40), (163, -55), (172, -69)], .80), ([(124, -10), (126, -30), (133, -48), (145, -64)], .62),
                             ([(-122, -10), (-126, -31), (-134, -49), (-147, -65)], .46)], .050, .015, 4))
    p.add(goggles(h, 35, 8, 0.034))

    p.add(loft([hring(z, q, q, cy=y, n=11, p=2.0) for z, q, y in ((1.055, .056, .006), (1.098, .055, .005), (1.158, .060, .002))], "skin_b").skin(lambda P: r.trunk(P[:, 2]))).keep = 0.55
    rows = [0.668, 0.715, 0.770, 0.825, 0.874, 0.915, 0.955, 0.992, 1.026, 1.050, 1.070]
    sleeve = [(0.028, (.060, .063)), (0.062, (.061, .064)), (0.095, (.064, .066)), (0.122, (.066, .068))]
    tunic = p.add(top(r, rows, "cloth_teal", 4, sleeve, grow=0.010, folds=0.0036))
    p.pair(cuff(r, 0.122, (.064, .066), "cloth_mustard", h=0.022, thick=0.006, slim=True, inner=0.026))
    for q in (arm_tube(r, [(0.090, .046), (0.130, (.046, .047)), (0.165, (.048, .050)), (0.190, (.050, .054)), (0.215, (.051, .053)), (0.245, (.050, .050))], "cloth_cream", n=12), cuff(r, 0.250, (.046, .046), "cloth_cream", h=0.044, thick=0.012)):
        p.pair(q)
    p.pair(arm_tube(r, [(0.235, .037), (0.285, .036), (0.325, .031), (0.352, .028)], "skin_b", n=10))
    for i, s in enumerate((0.305, 0.325, 0.345)):  # wrist wraps
        k = lerp(.0345, .0290, i / 2)
        p.pair(arm_tube(r, [(s - 0.012, k - .003), (s - 0.002, k + .0055), (s + 0.012, k - .004)], "cloth_mustard" if i == 1 else "leather_dark", n=10))
    p.pair(soft_hand(r, hand(r, "skin_b")))
    p.add(collar(r, "cloth_mustard", z=1.062, grow=0.010, top=1.102, r=0.070))
    # wrap edge from the neck across the chest to the hip
    g = lambda z, x: vec(x, r.girth(z, 0.014)[3] - r.girth(z, 0.014)[1], z)
    p.add(strip([g(1.074, .038), g(1.03, .030), g(0.97, .010), g(0.90, -.022), g(0.82, -.062), g(0.74, -.098), g(0.680, -.120)], tunic, 0.040, 0.007, "cloth_mustard", n=12))

    p.add(skirt(r, 0.500, 0.690, "cloth_teal", grow0=0.010, flare=0.040, n=20, rows=4, waves=5, wave=0.0100, dz=lambda t: 0.034 * np.cos(t) + 0.004, border="cloth_mustard", hem=(0.10, 0.36), hug=1.0, hug_b=1.0))
    sash = p.add(band(r, 0.640, 0.692, "cloth_mustard", grow=0.012, thick=0.010, n=16, angles=TOP_ANGLES))
    belt = p.add(band(r, 0.650, 0.680, "leather_dark", grow=0.021, thick=0.008, n=16, angles=TOP_ANGLES))
    y = r.girth(0.665, 0.032)
    p.add(buckle(vec(0, y[3] - y[1], 0.665), LEFT, FRONT, UP, 0.044, 0.036).weights_from(belt))
    p.add(trousers(r, "cloth_slate", [(0.481, (.080, .090)), (0.425, (.077, .084)), (0.372, (.074, .079)), (0.345, (.074, .078)), (0.318, (.073, .076)), (0.290, (.070, .072)), (0.250, (.065, .066))], top_z=0.592))
    p.pair(roll(r, 0.244, 0.060, "cloth_cream", h=0.050, thick=0.015))
    p.pair(boot(r, "leather_dark", "sole", top_z=0.212, cuff_mat="leather_tan", shaft=0.055, lace="cloth_mustard", cuff_h=0.036, cap_mat="leather_tan", tab="cloth_teal"))

    p.add(pouch(r, belt, (-56, 0.632), size=(.078, .040, .074)))
    p.add(pouch(r, belt, (62, 0.636), size=(.056, .034, .058), mat="leather_dark", flap="leather_tan"))
    parts, info = backpack(r, "canvas_moss", "canvas", "leather_dark", pocket="canvas_moss", y=0.116, w=0.268, h=0.292, d=0.130, z=0.695)
    p.add(parts)
    for q in bedroll((0, info["cy"] - 0.004, info["top"] + 0.058), 0.33, 0.054, "cloth_mustard", "cloth_cream", "leather_dark"):
        p.add(q.rigid("pack"))
    for q in pack_straps(r, tunic, info, "leather_dark", x=0.098, width=0.035):
        p.pair(q)
    p.add(pack_extras(info, "canvas", "leather_dark", "canvas_moss", pockets=(-1,), ribbon="cloth_coral", ribbon_at=(-0.176, info["cy"] + 0.004, info["top"] + 0.040)))
    p.add(canteen((info["w"] / 2 + 0.024, info["cy"] + 0.006, info["z"] + 0.100), (1, 0.12, 0), cover="cloth_coral"))

    f = Face(h)
    f.eyes("eye_iris_amber", w=0.0350, up=0.0410, dn=0.0375, tilt=2, iris_r=(0.0315, 0.0385), lash=0.0052, wing=0.004, fold="blush_b")
    f.brows(S, at=(0.079, 0.031), w=0.032, thick=0.0140, arch=0.0062, slant=3, taper=(0.9, 1.0, 0.5))
    f.mouth(w=0.0285, curve_up=0.0086, thick=0.0046, tilt=0.0022)
    f.lip("blush_b")
    f.blush("blush_b", r=(0.022, 0.0135))
    f.plaster("cloth_cream", (0.004, -0.066), 0.034, 0.012, -8)
    p.finish(f.build())


# ------------------------------------------------------------------ villagers
def stiff(q, src):
    """Things that must not bend with the cloth they sit on: one set of weights for the whole piece."""
    q.weights_from(src)
    q.w = {k: np.full(len(q.v), float(a.mean())) for k, a in q.w.items()}
    return q


def round_hem(k, z0, z1):
    """For panel(dz=...): lifts the lower corners of an apron by k, so it ends in a soft curve."""
    return lambda u, z: k * np.abs(u) ** 3 * float(smooth(z1, z0, z))


def neck_of(r, slot, q=(.051, .049, .053), y=(.006, .005, .002)):
    p = loft([hring(z, k, k, cy=c, n=10, p=2.0) for z, k, c in zip((r.neck - .014, r.neck + .026, r.neck + .088), q, y)], slot).skin(lambda P: r.trunk(P[:, 2]))
    p.keep = 0.55
    return p


def locks_on(p, h, slot, profile=((0, 0.5), (0.35, 1.0), (0.72, 0.74), (0.92, 0.32), (1, 0.0))):
    """Short way to lay strands on a head: L([(longitude, elevation, lift), ...], width, thickness)."""
    return lambda pts, w, t, segs=7, rnd=None: p.add(lock([h.at(a, b, q) for a, b, q in pts], w, t, slot, center=h.c, segs=segs, profile=profile, rnd=rnd).rigid("head"))


def villager_fisher():
    """Broad, unhurried man behind a ginger beard: wide straw hat, striped jumper, waders."""
    r = Rig(shoulder=(0.172, 0.004, 0.978), upper=0.188, fore=0.170, hip_x=0.088, hand=1.40, foot=1.20, neck=1.070, head=1.124, torso=[
        (0.50, (.174, .134, .134, .004)), (0.60, (.170, .132, .126, .004)), (0.70, (.168, .134, .118, .002)), (0.78, (.172, .136, .116, .000)), (0.86, (.176, .134, .116, .000)), (0.93, (.176, .126, .116, .002)),
        (0.98, (.166, .112, .112, .004)), (1.03, (.136, .092, .096, .005)), (1.06, (.098, .074, .078, .004)), (1.085, (.070, .064, .064, .003)), (1.12, (.064, .060, .060, .002))])
    h = Head((0, -0.012, 1.306), w=0.184, d=0.174, up=0.182, dn=0.188, box=2.35, box_dn=2.8, jaw=0.10, chin=0.010, cheek=0.009, nose=0.029, nose_w=0.0185, nose_z=-0.092, eye=(0.074, -0.044))
    p = Person("villager_fisher", r, h)
    S, K = "hair_ginger", "skin_tan"
    p.add(h.skin(K, tris=560))
    p.pair(h.ear(K, h=0.037, w=0.025, inner="blush_tan"))
    line = hairline([(0, 34), (40, 28), (62, 12), (76, -12), (86, -8), (98, 6), (106, -10), (114, -28), (125, -45), (143, -57), (180, -63)])
    p.add(cap(h, line, unit(vec(0, 0.35, 0.9)), S, thick=0.018, clumps=13, per=2, rings=6, ridge=0.012, seed=21, ragged=0.03, end=0.84, press=under_hat(h, (0, 0.012, 0.098), -11, 5, edge=-0.020), volume=gathered(0.006)))
    p.add(nape_hair(h, r, line, S, neck=0.060, tip=0.034, lift=0.007, seed=22))
    p.add(wisps(h, line, S, [([(160, -14), (160, -34), (165, -52), (172, -68)], .60), ([(-152, -12), (-154, -32), (-158, -50), (-168, -67)], .35), ([(-178, -18), (178, -36), (176, -52), (-179, -67)], .45)], .056, .016))
    p.add(beard(h, S, thick=0.030, length=0.088, clumps=9, ridge=0.016, blunt=True))
    L = locks_on(p, h, S, ((0, 0.3), (0.35, 1.0), (0.72, 0.86), (0.93, 0.45), (1, 0.0)))
    for s, k in ((1, 0.0), (-1, 0.12)):  # strands along the jaw, so the beard does not end in one straight edge
        L([(s * 86, -8, .000), (s * 91, -24, .012), (s * 90, -37, .015), (s * 83, -50, .010)], .044, .020, 5, .40 + k)
        L([(s * 78, -20, .004), (s * 80, -38, .022), (s * 75, -53, .025), (s * 65, -65, .020)], .050, .022, 5, .62 - k)
        L([(s * 66, -30, .006), (s * 66, -48, .030), (s * 58, -63, .038), (s * 45, -76, .042)], .052, .022, 5, .46 + k)
    p.add(moustache(h, S, w=0.080, drop=0.034, thick=0.020, width=0.040, z=-0.019, lift=0.012))
    p.add(straw_hat(h, a=0.173, b=0.177))

    p.add(neck_of(r, K, (.060, .058, .060)))
    rows = [0.735, 0.780, 0.826, 0.872, 0.910, 0.948, 0.986, 1.022, 1.050, 1.078]
    jumper = p.add(top(r, rows, "cloth_cream", 3, [(0.030, (.062, .066)), (0.076, (.060, .064)), (0.122, (.060, .063)), (0.152, (.060, .062)), (0.182, (.060, .063)), (0.212, (.058, .060)), (0.238, (.055, .056))], grow=0.008))
    stripes(jumper, ("cloth_cream", "cloth_indigo"), "0010101010", "1010011")
    p.add(collar(r, "cloth_cream", z=1.060, grow=0.008, top=1.112, r=0.074, thick=0.012))
    p.pair(cuff(r, 0.246, (.049, .050), "cloth_cream", h=0.040, thick=0.012, inner=0.014))
    p.pair(bare_hand(r, K, bare_arm(0.240, 1.05)))

    M = "canvas_moss"
    wad = p.add(wader_top(r, M, z0=0.661, z1=0.815, front=0.092, back=0.040, grow=0.024))
    p.pair(braces(r, jumper, "leather_dark", 0.892, 0.840, x=0.092, xb=0.062))
    trs = p.add(trousers(r, M, [(0.481, (.088, .098)), (0.425, (.086, .094)), (0.372, (.083, .089)), (0.345, (.083, .088)), (0.318, (.081, .085)), (0.268, (.077, .079)), (0.232, (.066, .068)), (0.200, (.056, .058))], grow=0.018, top_z=0.672))
    p.pair(boot(r, "cloth_slate", "sole", top_z=0.218, cuff_mat="cloth_slate", shaft=0.062, cuff_h=0.026))
    p.add(patch(trs, (-0.098, -0.09, 0.352), (-0.08, -1, 0.0), 0.078, 0.078, "canvas", 0.006, 3, 3, round_corners(0.45), up=(-0.08, 0, 1), rnd=0.4))
    rope = p.add(band(r, 0.656, 0.680, "rope", grow=0.024, thick=0.011))
    y = r.girth(0.668, 0.040)
    kn = vec(0.050, y[3] - y[1] * 0.96, 0.668)
    p.add(ball(kn, (.018, .013, .016), "rope", 7, 5).weights_from(rope))
    for dx, ln in ((0.012, .085), (-0.012, .060)):
        t = loft(limb_rings([kn, kn + vec(dx, -.006, -ln * .5), kn + vec(dx * 1.3, .000, -ln)], [.0075, .0075, .010], 5, FRONT), "rope", cap1=0.003).weights_from(rope)
        t.w = {k: np.full(len(t.v), float(a.mean())) for k, a in t.w.items()}
        t.sway = .4 * smooth(0, ln, kn[2] - t.v[:, 2])
        p.add(t)
    p.add(pouch(r, wad, (-52, 0.640), size=(.074, .040, .070), mat="canvas", flap="leather_tan"))
    # his creel hangs in the small of the back on a strap across the chest
    o, nor = front_of(wad, -.045, .768, .050, side=-1)
    p.add(creel(o, (0, 1, 0)))
    for g in ([(.118, .010, 1.066), (.085, -.120, 1.000), (.030, -.150, .930), (-.050, -.160, .850), (-.130, -.110, .775)], [(.118, .010, 1.066), (.105, .110, 1.000), (.070, .135, .920), (.030, .150, .850)]):
        p.add(strip([vec(*q) for q in g], jumper, 0.024, 0.006, "leather_dark", n=9, lift=0.006))

    f = Face(h)
    f.eyes("eye_iris_blue", w=0.0300, up=0.0330, dn=0.0300, tilt=-2, iris_r=(0.0275, 0.0305), pupil=0.58, lash=0.0050, wing=0.002, lid=0.10, detail=20, fold="blush_tan")
    f.brows(S, at=(0.078, 0.022), w=0.036, thick=0.0190, arch=0.0060, slant=-5, lift=0.009, taper=(0.8, 1.0, 0.6))
    f.mouth(w=0.0235, curve_up=0.0080, thick=0.0046, z=-0.006, open_h=0.022, smile_w=1.35)
    f.blush("blush_tan", at=(0.106, -0.088), r=(0.022, 0.014))
    p.finish(f.build())


def villager_miller():
    """Stout, cheerful man with a big moustache, a wheat ear behind his ear and flour on everything."""
    r = Rig(shoulder=(0.166, 0.004, 0.976), upper=0.184, fore=0.166, hip_x=0.092, hand=1.36, foot=1.14, neck=1.070, head=1.120, torso=[
        (0.50, (.186, .160, .146, .000)), (0.60, (.200, .186, .150, -.004)), (0.68, (.206, .200, .150, -.004)), (0.76, (.202, .196, .144, -.002)), (0.85, (.190, .170, .134, .000)), (0.92, (.178, .142, .124, .002)),
        (0.98, (.162, .116, .114, .004)), (1.03, (.132, .092, .096, .005)), (1.06, (.098, .074, .078, .004)), (1.085, (.072, .066, .066, .003)), (1.12, (.064, .060, .060, .002))])
    h = Head((0, -0.012, 1.302), w=0.190, d=0.176, up=0.184, dn=0.186, box=2.15, box_dn=2.5, jaw=0.06, chin=0.012, cheek=0.017, cheek_at=(0.098, -0.082), nose=0.030, nose_w=0.0190, nose_z=-0.088, eye=(0.074, -0.040))
    p = Person("villager_miller", r, h)
    S, K = "hair_brown", "skin_a"
    p.add(h.skin(K, tris=760, bald=True))
    p.pair(h.ear(K, h=0.038, w=0.026, inner="blush_a"))
    low = [(0, 0), (72, 2), (84, -14), (96, 2), (105, -11), (113, -28), (125, -44), (145, -55), (180, -61)]
    p.add(side_hair(h, S, low=low))
    p.add(nape_hair(h, r, hairline(low), S, neck=0.062, tip=0.034, clumps=4, lift=0.007, ragged=0.016, bow=0.018, seed=6))
    p.add(moustache(h, S, w=0.108, drop=0.020, thick=0.025, width=0.046, z=-0.009, lift=0.013, curl=0.024, segs=8))
    p.add(wheat(h.at(96, 6, .016), (0.10, -0.62, 0.60), (1, 0, 0.2)))

    p.add(neck_of(r, K, (.062, .060, .062)))
    rows = [0.580, 0.655, 0.725, 0.790, 0.840, 0.878, 0.914, 0.950, 0.986, 1.022, 1.046, 1.064]
    shirt = p.add(top(r, rows, "cloth_sky", 5, [(0.030, (.062, .066)), (0.066, (.062, .067)), (0.100, (.064, .068)), (0.128, (.062, .066))], grow=0.006, flare=[(0.58, .008), (0.65, .0)]))
    p.pair(cuff(r, 0.136, (.055, .058), "cloth_sky", h=0.046, thick=0.014, inner=0.014))
    p.pair(bare_hand(r, K, bare_arm(0.120, 1.10)))
    p.add(collar(r, "cloth_coral", z=1.054, grow=0.016, top=1.098, r=0.074, thick=0.013))
    kn = vec(0.012, -0.098, 1.060)
    p.add(ball(kn, (.017, .013, .015), "cloth_coral", 7, 5).weights_from(shirt))
    for dx, dz in ((.050, -.040), (-.036, -.056)):
        p.add(lock([kn, kn + vec(dx * .6, -.012, dz * .5), kn + vec(dx, -.012, dz)], .036, .008, "cloth_coral", up=(0, -1, .3), segs=4, sides=4, profile=((0, .3), (.6, 1), (1, .55)), rnd=.5).weights_from(shirt))

    p.add(trousers(r, "cloth_umber", [(0.481, (.092, .108)), (0.425, (.088, .100)), (0.372, (.083, .091)), (0.345, (.082, .088)), (0.318, (.080, .084)), (0.270, (.074, .076)), (0.225, (.068, .069))], grow=0.004))
    p.pair(leg_tube(r, [(0.250, .056), (0.215, .053), (0.150, .049)], "cloth_cream", n=10))
    shoes = boot(r, "leather_tan", "sole", top_z=0.186, cuff_mat="leather_dark", shaft=0.060, cuff_h=0.034)
    p.pair(shoes)
    for i, (src, x, y, q) in enumerate(((shoes[0], .128, -.128, .021), (shoes[0].mirror(), -.104, -.150, .016))):  # flour gets everywhere
        p.add(spot(src, (x, y, 0.06), (x, -.35, 1), q, "cloth_cream", n=8, seed=10 + i))
    apron = p.add(split_apron(r, "canvas", [0.350, 0.378, 0.420, 0.462, 0.500, 0.550, 0.596, 0.630, 0.656, 0.704, 0.760, 0.820, 0.880, 0.925], [(0.335, .144), (0.50, .160), (0.66, .176), (0.72, .160), (0.80, .118), (0.93, .092)], 0.500, grow=0.012,
                        depth=[(0.335, .120), (0.42, .131), (0.48, .154), (0.54, .185), (0.60, .2095)], corner=(0.050, 0.032), deep=1.0, soft=0.026, hug=1.0))
    p.pair(strip([vec(.080, -.20, .925), vec(.086, -.16, .985), vec(.080, -.09, 1.036), vec(.077, -.062, 1.056)], shirt, 0.024, 0.005, "canvas", n=6, lift=0.001))
    tie = p.add(band(r, 0.668, 0.692, "canvas", grow=0.013, thick=0.006))
    y = r.girth(0.680, 0.022)
    p.add(bow(r, tie, vec(0, y[3] + y[2], 0.680), "canvas", size=0.062, tails=(.15, .12)))
    p.add(patch(apron, (0, -0.25, 0.560), (0, -1, 0.0), 0.150, 0.090, "canvas", 0.007, 5, 3, round_corners(0.25), rnd=0.2))
    # the straps cross at the back, and somebody patted him on the shoulder with a floury hand
    for sx in (1, -1):
        p.add(strip([vec(.081 * sx, .071, 1.045), vec(.080 * sx, .090, 1.022), vec(.052 * sx, .115, .960), vec(-.004 * sx, .150, .850), vec(-.062 * sx, .180, .745), vec(-.086 * sx, .185, .690)], shirt, 0.024, 0.005 + (.0012 if sx > 0 else 0), "canvas", n=10, lift=0.001 + (.0040 if sx > 0 else 0)))
    for i, (x, z, q, e) in enumerate(((-.108, .955, .020, 1.0), (-.127, .985, .0075, 1.4), (-.112, .991, .0075, 1.5), (-.097, .987, .0075, 1.4), (.096, .640, .026, .8), (-.050, .620, .016, 1.1))):
        p.add(spot(shirt, (x, .17, z), (x * 1.2, 1, 0.1), q, "cloth_cream", n=7, seed=60 + i, squash=e))
    for i, (x, z, q, e) in enumerate(((-.060, .765, .034, .8), (.060, .722, .022, 1.1), (.082, .440, .030, .7), (-.092, .410, .025, 1.0), (.010, .850, .020, 1.0))):
        p.add(spot(apron, (x, -0.22, z), (x * 1.6, -1, 0.05), q, "cloth_cream", n=8, seed=i, squash=e, lift=0.004))

    f = Face(h)
    f.eyes("eye_iris_brown", w=0.0310, up=0.0340, dn=0.0300, tilt=0, iris_r=(0.0285, 0.0320), pupil=0.62, lash=0.0050, wing=0.003, bottom=0.12, detail=20, fold="blush_a")
    f.brows(S, at=(0.078, 0.034), w=0.032, thick=0.0165, arch=0.0110, slant=-3, lift=0.008, taper=(0.7, 1.0, 0.5))
    f.mouth(w=0.027, curve_up=0.0090, z=-0.009, open_h=0.021, smile_w=1.25)
    f.blush("blush_a", at=(0.108, -0.082), r=(0.029, 0.019))
    f.spots("cloth_cream", [(.050, .098, 4.6), (.066, .088, 2.6)], r=.0030, n=8)
    p.finish(f.build())


def villager_elder():
    """Small old woman: grey bun, round spectacles, a moss shawl with a cream fringe over a plum dress."""
    r = Rig(shoulder=(0.134, 0.004, 0.972), upper=0.182, fore=0.166, hip_x=0.080, hand=1.22, foot=1.06, neck=1.066, head=1.118, hem=(0.10, 0.60), torso=[
        (0.50, (.176, .140, .146, .004)), (0.60, (.168, .132, .138, .004)), (0.68, (.146, .116, .116, .002)), (0.76, (.140, .116, .106, .000)), (0.85, (.143, .118, .104, .000)), (0.92, (.140, .108, .102, .002)),
        (0.98, (.129, .092, .096, .004)), (1.03, (.105, .077, .083, .005)), (1.06, (.078, .066, .068, .004)), (1.085, (.062, .058, .058, .003)), (1.12, (.056, .054, .054, .002))])
    h = Head((0, -0.012, 1.308), w=0.186, d=0.176, up=0.188, dn=0.188, box=2.2, box_dn=2.35, jaw=0.12, chin=0.016, cheek=0.015, cheek_at=(0.096, -0.096), nose=0.023, nose_w=0.0150, eye=(0.073, -0.052))
    p = Person("villager_elder", r, h)
    S, K = "hair_grey", "skin_tan"
    skin = p.add(h.skin(K, tris=600))
    p.pair(h.ear(K, h=0.035, w=0.023, inner="blush_tan"))
    line = hairline([(0, 46), (26, 38), (48, 26), (64, 10), (78, -2), (92, 6), (103, -8), (112, -25), (124, -42), (146, -55), (180, -61)])  # her hair is up, the neck stays free
    tie = unit(h.at(180, 52) - h.c)
    p.add(cap(h, line, tie, S, thick=0.022, clumps=14, per=2, rings=6, ridge=0.009, seed=12, ragged=0.02, end=0.84, volume=gathered(0.013)))
    p.add(bun(h, (180, 54, .010), 0.066, S, n=11, tie="cloth_coral"))
    L = locks_on(p, h, S)
    # soft wings parted in the middle, and two wisps that got away
    L([(3, 62, .020), (18, 51, .026), (38, 36, .023), (56, 18, .017), (70, 2, .011), (80, -9, .005)], .094, .022, 9, .60)
    L([(-3, 62, .020), (-18, 51, .026), (-38, 36, .023), (-56, 18, .017), (-70, 2, .011), (-80, -9, .005)], .094, .022, 9, .42)
    L([(77, 4, .010), (83, -12, .010), (81, -25, .010), (74, -34, .015)], .022, .011, 5, .55)
    o = h.at(180, 54, .058)
    p.add(needle(o + vec(.092, .010, .058), o + vec(-.086, .006, -.046)))
    specs = p.add(glasses(h, r=0.049, n=16))
    arms = np.concatenate([q.v for q in specs[-2:]])
    skin.calm = skin.calm * lerp(0.1, 1.0, smooth(0.020, 0.065, np.linalg.norm(skin.v[:, None] - arms[None], axis=2).min(1)))  # no dirt on her temples

    p.add(neck_of(r, K, (.052, .050, .054)))
    blouse = p.add(top(r, [0.700, 0.760, 0.820, 0.868, 0.906, 0.944, 0.980, 1.014, 1.044, 1.074], "cloth_cream", 3, [(0.030, (.056, .060)), (0.080, (.053, .056)), (0.135, (.053, .056)), (0.165, (.054, .058)), (0.190, (.056, .060)), (0.225, (.060, .062)), (0.256, (.057, .058)), (0.268, (.044, .045))], grow=0.006))
    blouse.hide = 0.035
    # under the shawl the yoke lies deeper: it fills the neckline when an arm goes up and never comes through the wool
    v, nor = blouse.v, blouse.normals()
    deep = 0.011 * smooth(0.955, 0.995, v[:, 2]) * smooth(1.074, 1.050, v[:, 2]) * smooth(0.205, 0.155, np.abs(v[:, 0])) * smooth(-0.25, 0.15, nor[:, 2])
    blouse.v = v - nor * deep[:, None]
    p.add(collar(r, "cloth_cream", z=1.068, grow=0.000, top=1.092, r=0.066, thick=0.008))
    p.pair(cuff(r, 0.274, (.040, .041), "cloth_plum", h=0.034, thick=0.010, inner=0.014))
    p.pair(bare_hand(r, K, [(0.262, .036), (0.300, .034), (0.330, .029), (0.348, .0265)]))
    p.add(skirt(r, 0.150, 0.712, "cloth_plum", grow0=0.008, flare=0.092, n=24, rows=8, waves=6, wave=0.016, p=2.1, border="cloth_cream", border_at=(0.80, 0.87), lining=0.14, back=0.34, deep=0.84, shin=0.74, soft=0.060, hug=0.35, hem=(0.05, 0.24), ceiling=True))
    belt = p.add(band(r, 0.692, 0.722, "leather_dark", grow=0.012, thick=0.008, n=18))
    p.pair(leg_tube(r, [(0.440, .030), (0.425, .050), (0.360, .050), (0.325, .048), (0.290, .048), (0.240, .046), (0.150, .042), (0.110, .040)], "cloth_cream", n=9))
    p.pair(boot(r, "leather_dark", "sole", top_z=0.150, shaft=0.052, lace="cloth_cream", n=9))
    ts = (0, .20, .40, .58, .70, .82, 1.0)
    shawl = p.add(drape(r, "cloth_moss", (0.150, 0.158), 0.842, 0.770, 0.116, n=24, ts=ts, point=0.105, front_point=0.030, tilt=0.028, wave=0.005, fringe="cloth_cream", fringe_len=0.012, lift=0.006, fine=True))
    hold_out(shawl, merge([blouse, belt]), r)
    paint_rows(shawl, {4}, "cloth_coral")
    p.add(thread_fringe(shawl, list(range(len(ts) * 24, (len(ts) + 1) * 24)), "cloth_cream"))
    # wrapped over from the right: the blouse shows in the neckline, one border runs down to the hem, a pin holds it
    on = lambda *xz: [front_of(shawl, x, z)[0] for x, z in xz]
    p.add(vee(shawl, (.004, .952), 1.076, .055, "cloth_cream", lift=0.0045, rows=5))
    p.add(strip(on((.056, 1.074), (.040, 1.036), (.018, .985), (.004, .950)), shawl, 0.016, 0.008, "cloth_cream", n=6, lift=0.001))
    p.add(strip(on((-.056, 1.074), (-.038, 1.036), (-.012, .985), (.012, .940), (.046, .884), (.080, .830), (.096, .806)), shawl, 0.016, 0.009, "cloth_cream", n=9, lift=0.001))
    p.add(brooch(shawl, .006, .950, r=0.019))

    f = Face(h)
    f.eyes("eye_iris_brown", w=0.0300, up=0.0330, dn=0.0290, tilt=-3, iris_r=(0.0275, 0.0300), pupil=0.62, lash=0.0046, wing=0.008, lid=0.12, bottom=0.10, detail=20, fold="blush_tan")
    f.brows(S, at=(0.076, 0.026), w=0.026, thick=0.0085, arch=0.0085, slant=-9)
    f.mouth(w=0.0275, curve_up=0.0098, thick=0.0046, open_h=0.024, smile_w=1.40)
    f.lip("blush_tan")
    f.blush("blush_tan", at=(0.102, -0.104), r=(0.023, 0.015))
    f.wrinkles("blush_tan", [(0.118, -0.050, 14), (0.120, -0.062, -8), (0.115, -0.074, -30)], 0.014)
    p.finish(f.build(), scale=0.87)


def villager_painter():
    """Young woman with two clouds of dark curls under a coral beret and more paint on her apron than on her canvas."""
    r = Rig(shoulder=(0.140, 0.004, 0.982), upper=0.188, fore=0.170, hip_x=0.080, hand=1.22, foot=1.06, neck=1.074, head=1.128, torso=[
        (0.50, (.154, .114, .122, .004)), (0.60, (.150, .108, .116, .004)), (0.67, (.126, .093, .093, .002)), (0.74, (.122, .092, .088, .000)), (0.84, (.131, .102, .094, .000)), (0.92, (.137, .103, .098, .002)),
        (0.98, (.132, .095, .095, .004)), (1.03, (.107, .079, .083, .005)), (1.06, (.078, .066, .068, .004)), (1.085, (.060, .057, .057, .003)), (1.12, (.055, .053, .053, .002))])
    h = Head((0, -0.012, 1.314), w=0.178, d=0.171, up=0.186, dn=0.190, jaw=0.18, nose=0.018, nose_w=0.0150, cheek=0.009)
    p = Person("villager_painter", r, h)
    S, K = "hair_dark", "skin_d"
    p.add(h.skin(K, tris=540))
    p.pair(h.ear(K, inner="blush_c", shade=0.1))
    hat = dict(at=(-0.020, 0.030, 0.100), tilt=-14, roll=-14)
    line = hairline([(0, 38), (28, 34), (50, 24), (66, 8), (80, -6), (94, 4), (104, -10), (112, -28), (123, -45), (142, -57), (180, -63)])
    p.add(cap(h, line, unit(vec(0, 0.5, 0.86)), S, thick=0.018, clumps=14, per=2, rings=6, ridge=0.008, seed=31, ragged=0.04, end=0.84, press=under_hat(h, **hat, edge=-0.016), volume=gathered(0.007)))
    p.add(nape_hair(h, r, line, S, neck=0.052, tip=0.046, clumps=4, lift=0.007, ragged=0.016, bow=0.020, seed=32))
    for s, z, q in ((1, -.012, .092), (-1, -.030, .098)):
        c = h.at(s * 122, 2 + z * 60, .052)
        p.add(puff(c, q, S, n=11, m=7, lumps=0.09, seed=7 + s, squash=(1, 1, .96)))
        p.add(torus(h.at(s * 121, 2 + z * 60, .010), .042, (.010, .013), "cloth_mustard", n=9, m=3, axis=c - h.c).rigid("head"))
    L = locks_on(p, h, S)
    L([(-24, 44, .016), (-34, 32, .026), (-44, 20, .024), (-48, 8, .012)], .050, .020, 6, .55)
    L([(-10, 46, .016), (-16, 34, .028), (-24, 24, .026), (-26, 13, .012)], .046, .020, 6, .40)
    L([(30, 40, .010), (42, 29, .016), (54, 15, .013), (62, 3, .006)], .050, .018, 6, .65)
    p.add(beret(h, mat="cloth_coral", **hat))
    q = brush(h.at(-112, 14, .030), (-0.35, -0.55, 0.80), 0.170, tip="cloth_mustard")
    p.add([b.rigid("head") for b in q])

    p.add(neck_of(r, K))
    shirt = p.add(top(r, [0.590, 0.655, 0.735, 0.826, 0.876, 0.918, 0.956, 0.993, 1.026, 1.052, 1.080], "cloth_teal", 4, [(0.028, (.055, .058)), (0.066, (.053, .056)), (0.110, (.053, .055)), (0.140, (.054, .057))], grow=0.007, flare=[(0.59, .007), (0.65, .002), (0.71, .0)]))
    p.pair(cuff(r, 0.148, (.046, .048), "cloth_teal", h=0.042, thick=0.013, inner=0.012))
    p.pair(bare_hand(r, K, bare_arm(0.130, 0.88)))
    p.add(collar(r, "cloth_teal", z=1.062, grow=0.008, top=1.092, r=0.064, thick=0.008))
    p.add(trousers(r, "cloth_slate", [(0.481, (.080, .090)), (0.425, (.076, .083)), (0.372, (.072, .077)), (0.345, (.071, .076)), (0.318, (.070, .073)), (0.240, (.062, .063))]))
    p.pair(roll(r, 0.232, 0.060, "cloth_sky", h=0.044, thick=0.012))
    p.pair(leg_tube(r, [(0.232, .043), (0.170, .041), (0.120, .042)], K, n=9))
    p.pair(boot(r, "leather_tan", "sole", top_z=0.150, cuff_mat="leather_dark", shaft=0.052, cuff_h=0.024, n=9, cap_mat="leather_dark"))
    # a roll of blank canvas on her back, not blank for long
    d = unit(vec(.60, 0, .80))
    o, nor = front_of(shirt, .000, .885, .040, side=-1)
    for q in bedroll(o, 0.44, 0.036, "cloth_cream", "cloth_sky", "leather_dark", n=8, axis=d):
        p.add(q.rigid("chest"))
    p.add(strip([vec(.084, .120, .996), vec(.098, .092, 1.036), vec(.102, .040, 1.064), vec(.102, -.030, 1.066), vec(.090, -.095, 1.000), vec(.020, -.110, .900), vec(-.070, -.105, .800), vec(-.125, -.040, .740), vec(-.125, .045, .742), vec(-.084, .100, .772)], shirt, 0.024, 0.005, "leather_dark", n=16, lift=0.001))
    apron = p.add(split_apron(r, "cloth_cream", [0.355, 0.385, 0.430, 0.475, 0.515, 0.575, 0.635, 0.680, 0.720, 0.780, 0.850, 0.930], [(0.355, .128), (0.50, .138), (0.62, .138), (0.70, .112), (0.80, .084), (0.93, .070)], 0.515, grow=0.014, flare=[(0.36, .0), (0.52, .010), (0.62, .010), (0.70, .0)],
                        depth=[(0.355, .106), (0.45, .113), (0.53, .127), (0.60, .138)], deep=1.0, soft=0.026, hug=1.0, spread=0.045))
    p.add(strip(round_neck([vec(.062, -.14, .930), vec(.070, -.13, .985), vec(.070, -.08, 1.044), vec(.076, -.030, 1.062), vec(.068, .026, 1.062), vec(.040, .066, 1.054), vec(0, .080, 1.050)]), shirt, 0.022, 0.005, "leather_dark", n=21, lift=0.001))
    tie = p.add(band(r, 0.688, 0.712, "leather_dark", grow=0.014, thick=0.006, n=18))
    y = r.girth(0.700, 0.022)
    p.add(bow(r, tie, vec(0, y[3] + y[2], 0.700), "leather_dark", size=0.056, tails=(.15, .12)))
    pocket = p.add(patch(apron, (0, -0.20, 0.606), (0, -1, 0.0), 0.150, 0.090, "cloth_cream", 0.010, 5, 3, round_corners(0.25), rnd=0.15))
    for x, d, ln, c in ((-.048, (-.16, -.09, 1), .101, "cloth_mustard"), (-.017, (.03, -.10, 1), .121, "cloth_coral"), (.015, (.14, -.09, 1), .096, "cloth_indigo")):
        p.add([stiff(b, pocket) for b in brush(front_of(apron, x, .647, .000)[0], d, ln - .005, tip=c)])
    paints = ("cloth_coral", "cloth_teal", "cloth_mustard", "cloth_indigo", "petal_pink", "cloth_moss")
    for i, (x, z, q, e) in enumerate(((-.040, .850, .022, .9), (.036, .800, .017, 1.2), (.052, .738, .013, 1.0), (.098, .590, .020, .8), (-.100, .620, .017, 1.2), (-.080, .460, .026, .8), (.070, .430, .024, 1.1), (.040, .392, .013, 1.0), (.034, .500, .015, 1.0), (-.106, .530, .014, 1.0))):
        p.add(spot(apron, (x, -0.18, z), (x * 1.8, -1, 0.0), q, paints[i % 6], n=8, seed=40 + i, squash=e))

    f = Face(h)
    f.eyes("eye_iris_amber", w=0.0365, up=0.0430, dn=0.0390, tilt=6, iris_r=(0.0325, 0.0395), lash=0.0066, wing=0.013, detail=20, fold="blush_c", fold_shade=0.15)
    f.brows(S, at=(0.078, 0.032), w=0.029, thick=0.0105, arch=0.0080, slant=2)
    f.mouth(w=0.0280, curve_up=0.0092, line="hair_dark", thick=0.0058)
    f.lip("blush_c", shade=0.45)
    f.blush("blush_c", r=(0.021, 0.013), fade=(0.66, 0.22))
    f.spots("cloth_teal", [(0.084, -0.131, 2.5), (0.095, -0.125, 1.8), (0.075, -0.138, 1.3)], r=.0030, n=8)
    p.finish(f.build())


def villager_keeper():
    """Tall keeper of the light: long indigo coat with two rows of brass buttons, harbour cap, one silver plait."""
    r = Rig(hip_z=0.570, shoulder=(0.150, 0.004, 0.984), upper=0.194, fore=0.176, hip_x=0.080, hand=1.28, foot=1.08, neck=1.076, head=1.132, hair=[(0, 0.142, 1.215), (0, 0.150, 1.060)], hem=(0.10, 0.60), torso=[
        (0.50, (.160, .124, .126, .004)), (0.60, (.150, .114, .116, .004)), (0.68, (.132, .101, .096, .002)), (0.75, (.132, .100, .094, .000)), (0.84, (.142, .108, .100, .000)), (0.92, (.148, .108, .104, .002)),
        (0.98, (.144, .100, .102, .004)), (1.03, (.118, .083, .088, .005)), (1.06, (.086, .069, .072, .004)), (1.085, (.063, .059, .059, .003)), (1.12, (.057, .055, .055, .002))])
    h = Head((0, -0.012, 1.316), w=0.171, d=0.168, up=0.186, dn=0.194, box=2.2, box_dn=2.5, jaw=0.20, chin=0.016, cheek=0.010, cheek_at=(0.094, -0.082), nose=0.023, nose_w=0.0140, eye=(0.072, -0.054))
    p = Person("villager_keeper", r, h)
    S, K = "hair_grey", "skin_c"
    p.add(h.skin(K, tris=560))
    p.pair(h.ear(K, inner="blush_c", shade=0.3))
    hat = dict(at=(0, 0.010, 0.088), tilt=-9, roll=4)
    line = hairline([(0, 34), (28, 30), (50, 22), (66, 8), (80, -8), (94, 4), (104, -10), (112, -28), (123, -46), (142, -58), (180, -64)])
    nape = unit(h.at(180, -18) - h.c)
    p.add(cap(h, line, unit(vec(0, 0.72, 0.69)), S, thick=0.020, clumps=15, per=2, rings=6, ridge=0.009, seed=14, ragged=0.02, end=0.84, press=under_hat(h, **hat, edge=-0.014), volume=gathered(0.008)))
    p.add(nape_hair(h, r, line, S, neck=0.055, tip=0.036, lift=0.007, seed=15))
    L = locks_on(p, h, S)
    L([(12, 45, .000), (32, 29, .009), (54, 11, .013), (67, -6, .009), (72, -21, .005)], .062, .019, 8, .60)
    L([(-6, 46, .000), (-29, 31, .009), (-52, 13, .013), (-66, -4, .009), (-72, -17, .005)], .058, .019, 8, .45)
    p.add(sailor_cap(h, n=16, **hat))
    p.add(braid([h.at(180, -16, .010), h.at(180, -30, .022), vec(0, .164, 1.095), vec(.004, .188, 1.000), vec(.002, .204, .880)], S, r=0.032, n=8, plump=True, tie="cloth_coral", at=lambda P: {
        "head": smooth(1.170, 1.225, P[:, 2]), "hair_1": (1 - smooth(1.170, 1.225, P[:, 2])) * smooth(1.010, 1.090, P[:, 2]), "hair_2": (1 - smooth(1.170, 1.225, P[:, 2])) * (1 - smooth(1.010, 1.090, P[:, 2]))}))

    p.add(neck_of(r, K, (.053, .051, .055)))
    I = "cloth_indigo"
    coat = p.add(top(r, [0.660, 0.715, 0.770, 0.826, 0.876, 0.918, 0.956, 0.993, 1.026, 1.052, 1.080], I, 4, [(0.028, (.060, .063)), (0.066, (.058, .061)), (0.125, (.056, .059)), (0.160, (.057, .060)), (0.186, (.058, .062)), (0.212, (.058, .061)), (0.262, (.056, .058))], grow=0.013))
    p.add(collar(r, I, z=1.060, grow=0.014, top=1.118, r=0.072, thick=0.011))
    # a storm cape over the shoulders, longer behind than in front
    cape = p.add(drape(r, I, (0.148, 0.186), 0.925, 0.800, 0.122, neck=(1.080, 0.078), n=22, ts=(0, .22, .46, .72, .90, 1.0), wave=0.007, lift=0.018, point=0.030, front_point=0.0))
    paint_rows(cape, {4}, "cloth_cream")
    p.add(buttons(cape, [(0.040, 0.985), (-0.040, 0.985)], r=0.0125))
    p.pair(cuff(r, 0.268, (.053, .055), "cloth_cream", h=0.052, thick=0.012, inner=0.020))
    p.pair(bare_hand(r, K, [(0.255, .036), (0.300, .034), (0.340, .029), (0.374, .0265)]))
    tails = p.add(coat_tails(r, I, 0.250, 0.692, grow0=0.014, flare=0.062, n=17, rows=6, back=0.32, deep=0.90, shin=0.45, hem=(0.06, 0.28), hug=1.0))
    g = lambda z, x: vec(x, r.girth(z, 0.018)[3] - r.girth(z, 0.018)[1], z)
    p.add(strip([g(1.064, -.058), g(1.00, -.062), g(0.92, -.066), g(0.84, -.066), g(0.76, -.064), g(0.688, -.062)], coat, 0.014, 0.006, "cloth_cream", n=8))
    p.add(buttons(coat, [(s * w, z) for z, w in ((0.895, .042), (0.830, .042), (0.765, .040)) for s in (1, -1)], r=0.0125))
    belt = p.add(band(r, 0.668, 0.704, "leather_dark", grow=0.019, thick=0.009, n=18))
    y = r.girth(0.686, 0.030)
    p.add(buckle(vec(0, y[3] - y[1], 0.686), LEFT, FRONT, UP, 0.046, 0.040).weights_from(belt))
    p.add(trousers(r, "cloth_slate", [(0.481, (.074, .084)), (0.372, (.068, .073)), (0.345, (.067, .072)), (0.318, (.066, .069)), (0.262, (.061, .063)), (0.215, (.058, .059))]))
    p.pair(boot(r, "leather_dark", "sole", top_z=0.235, cuff_mat="leather_tan", shaft=0.055, cuff_h=0.030))
    w = {k: v[:1] for k, v in belt.w.items()}
    a = rad(-64)
    y = r.girth(0.665, 0.050)
    p.add([stiff(q, tails) for q in lantern((y[0] * math.sin(a), y[3] - y[1] * math.cos(a), 0.652), r=0.034, h=0.082)])

    f = Face(h)
    f.eyes("eye_iris_blue", w=0.0325, up=0.0355, dn=0.0325, tilt=5, iris_r=(0.0295, 0.0335), pupil=0.58, lash=0.0058, wing=0.009, lid=0.10, detail=20, fold="blush_c", fold_shade=0.40)
    f.brows(S, at=(0.075, 0.028), w=0.029, thick=0.0105, arch=0.0075, slant=3)
    f.mouth(w=0.0265, curve_up=0.0076, line="hair_dark", thick=0.0054)
    f.lip("blush_c", shade=0.7)
    f.blush("blush_c", at=(0.100, -0.100), r=(0.021, 0.013), fade=(1.0, 0.62))
    f.wrinkles("blush_c", [(0.114, -0.054, 12), (0.116, -0.064, -6)], 0.011)
    p.finish(f.build(), scale=1.07)


def villager_musician():
    """Young wanderer who settled here: striped poncho, wavy dark hair with one thin plait, reed pipes on a cord, a lute across the back."""
    r = Rig(shoulder=(0.142, 0.004, 0.980), upper=0.188, fore=0.170, hip_x=0.078, hand=1.24, foot=1.08, neck=1.074, head=1.128, hair=[(0.150, -0.030, 1.255), (0.148, -0.052, 1.150)], torso=[
        (0.50, (.150, .114, .120, .004)), (0.60, (.144, .108, .112, .004)), (0.67, (.130, .096, .094, .002)), (0.74, (.128, .096, .090, .000)), (0.84, (.136, .104, .096, .000)), (0.92, (.140, .104, .099, .002)),
        (0.98, (.134, .096, .096, .004)), (1.03, (.108, .080, .084, .005)), (1.06, (.080, .067, .069, .004)), (1.085, (.061, .058, .058, .003)), (1.12, (.056, .054, .054, .002))])
    h = Head((0, -0.012, 1.314), w=0.178, d=0.171, up=0.190, dn=0.191, box=2.25, box_dn=2.6, jaw=0.18, chin=0.015, nose=0.020, nose_w=0.0125, eye=(0.076, -0.055))
    p = Person("villager_musician", r, h)
    S, K = "hair_dark", "skin_b"
    p.add(h.skin(K, tris=560))
    p.pair(h.ear(K, inner="blush_b"))
    line = hairline([(0, 40), (30, 34), (52, 22), (66, 6), (80, -10), (96, -14), (106, -24), (116, -37), (128, -48), (150, -58), (180, -63)])
    p.add(cap(h, line, unit(vec(0.18, 0.10, 0.97)), S, thick=0.026, clumps=15, per=2, rings=7, ridge=0.012, seed=17, ragged=0.04, end=0.86, volume=gathered(0.014)))
    p.add(nape_hair(h, r, line, S, neck=0.052, tip=0.024, seed=18))
    L = locks_on(p, h, S, ((0, 0.5), (0.35, 1.0), (0.75, 0.80), (0.93, 0.40), (1, 0.0)))
    # a long fringe swept to the right, waves over the ears down to the collar
    L([(26, 64, .030), (4, 54, .044), (-20, 40, .046), (-40, 24, .036), (-56, 8, .024), (-62, -6, .014)], .118, .034, 10, .62)
    L([(30, 60, .028), (18, 46, .038), (2, 34, .038), (-14, 22, .026), (-20, 12, .012)], .074, .026, 8, .42)
    L([(32, 62, .028), (48, 46, .036), (62, 28, .034), (70, 8, .024), (72, -10, .016)], .084, .028, 8, .52)
    for s, k in ((1, .5), (-1, .66)):
        L([(s * 84, 24, .018), (s * 90, 4, .034), (s * 92, -16, .034), (s * 98, -34, .040), (s * 92, -47, .060)], .082, .030, 7, k)
        L([(s * 116, 12, .018), (s * 120, -10, .034), (s * 122, -30, .038), (s * 128, -46, .054), (s * 120, -56, .074)], .090, .030, 7, 1.1 - k)
        L([(s * 148, 4, .018), (s * 152, -18, .034), (s * 156, -36, .040), (s * 160, -50, .056)], .092, .030, 7, k)
    L([(180, 0, .018), (180, -22, .036), (180, -42, .046), (178, -56, .066)], .088, .030, 7, .58)
    p.add(headband(h, 40, 6, "cloth_coral", 0.030, lambda a: 0.0405 - 0.0095 * smooth(0.3, -0.8, math.cos(rad(a))), 0.007, 20))
    for a, k, w, q in ((-108, .200, .046, .6), (-122, .150, .038, .3)):
        p.add(feather(h.at(a, 15, .036), (-.42, .50, .76), (-.9, .2, .2), k, w, "cloth_teal", "cloth_cream", q))
    p.add(braid([h.at(72, 4, .030), h.at(76, -16, .034), vec(.150, -.046, 1.180), vec(.146, -.064, 1.090)], S, r=0.0135, n=6, links=5, tie="cloth_mustard", at=lambda P: {
        "head": smooth(1.235, 1.275, P[:, 2]), "hair_1": (1 - smooth(1.235, 1.275, P[:, 2])) * smooth(1.120, 1.175, P[:, 2]), "hair_2": (1 - smooth(1.235, 1.275, P[:, 2])) * (1 - smooth(1.120, 1.175, P[:, 2]))}))

    p.add(neck_of(r, K))
    shirt = p.add(top(r, [0.600, 0.680, 0.760, 0.830, 0.876, 0.918, 0.956, 0.993, 1.026, 1.052, 1.080], "cloth_cream", 4, [(0.028, (.054, .057)), (0.066, (.052, .055)), (0.125, (.051, .053)), (0.160, (.052, .055)), (0.186, (.054, .058)), (0.212, (.055, .057)), (0.262, (.052, .053))], grow=0.004, flare=[(0.60, .012), (0.70, .0)]).drop(lambda v: (v[:, 2] > 0.985) & (np.abs(v[:, 0]) < 0.125)))
    p.pair(cuff(r, 0.268, (.047, .048), "cloth_coral", h=0.036, thick=0.010, inner=0.016))
    p.pair(bare_hand(r, K, [(0.255, .034), (0.300, .033), (0.330, .0285), (0.352, .026)]))
    pon = p.add(drape(r, "cloth_mustard", (0.196, 0.196), 0.690, 0.680, 0.160, n=24, ts=(0, .16, .32, .46, .56, .68, .78, .90, 1.0), point=0.110, wave=0.006, fringe="cloth_cream", fringe_len=0.030, thick=0.006, fine=True))
    shirt.hide = 0.07
    # the shirt lies lower where the poncho folds in between arm and chest when Juno sits, or it shows as a thin line in the fold
    v = shirt.v
    side = np.abs(v[:, 0])
    dent = 0.009 * smooth(0.72, 0.78, v[:, 2]) * smooth(0.94, 0.88, v[:, 2]) * smooth(0.02, -0.04, v[:, 1]) * smooth(0.03, 0.07, side) * smooth(0.17, 0.13, side)
    shirt.v = v - unit(v * vec(1, 1, 0)) * dent[:, None]
    hold_out(pon, shirt, r, calm=10)
    paint_rows(pon, {2}, "cloth_coral")
    paint_rows(pon, {4}, "cloth_teal")
    paint_rows(pon, {6}, "cloth_coral")
    p.add(collar(r, "cloth_mustard", z=1.066, grow=0.016, top=1.108, r=0.070, thick=0.010))
    # a lute that always comes along and is rarely played; the cloth below it lies still
    o, nor = front_of(pon, -.055, .850, .038, side=-1)
    p.add(lute(o, (.68, 0, .74), (0, 1, .10)))
    pon.sway = pon.sway * (1 - 0.85 * smooth(0.02, 0.10, pon.v[:, 1]) * smooth(0.22, 0.12, np.hypot(pon.v[:, 0] + .055, pon.v[:, 2] - .850)))
    o, nor = front_of(pon, 0.0, 0.905, 0.012)
    p.add(pan_flute((0, 0, 0), r=0.0095).move(rot=(-math.degrees(math.asin(nor[2])), 0, 0)).move(by=o).weights_from(pon))
    p.add(strip(round_neck([o * vec(0, 1, 1) + vec(.034, 0, -.008), vec(.052, -.160, .960), vec(.068, -.110, 1.030), vec(.082, -.050, 1.068), vec(.086, .0, 1.072), vec(.064, .056, 1.070), vec(0, .088, 1.066)]), pon, 0.009, 0.005, "leather_dark", n=17, lift=0.001))

    p.add(trousers(r, "canvas_moss", [(0.481, (.077, .088)), (0.372, (.070, .075)), (0.345, (.069, .074)), (0.318, (.067, .070)), (0.262, (.061, .063)), (0.215, (.057, .058))]))
    p.pair(boot(r, "leather_tan", "sole", top_z=0.222, cuff_mat="cloth_cream", shaft=0.054, cuff_h=0.030, lace="cloth_coral", n=9))

    f = Face(h)
    f.eyes("eye_iris_green", w=0.0350, up=0.0400, dn=0.0370, tilt=5, iris_r=(0.0315, 0.0370), lash=0.0060, wing=0.009, lid=0.08, detail=22, fold="blush_b")
    f.brows(S, at=(0.078, 0.030), w=0.030, thick=0.0105, arch=0.0060, slant=1)
    f.mouth(w=0.0280, curve_up=0.0088, thick=0.0046, tilt=0.0032)
    f.lip("blush_b")
    f.blush("blush_b", r=(0.022, 0.0135))
    p.finish(f.build())


def villager_kid():
    """Ginger child in dungarees and yellow boots with a paper windmill, waiting for wind."""
    r = Rig(hip_z=0.535, knee_z=0.315, waist=0.670, chest=0.800, shoulder=(0.134, 0.004, 0.932), upper=0.172, fore=0.156, hip_x=0.082, hand=1.24, foot=1.12, neck=1.016, head=1.058, pack=(0, 0.115, 0.88), torso=[
        (0.47, (.154, .124, .126, .004)), (0.57, (.150, .124, .122, .004)), (0.65, (.144, .124, .112, .002)), (0.72, (.142, .122, .106, .000)), (0.80, (.140, .114, .102, .000)), (0.87, (.137, .104, .099, .002)),
        (0.93, (.127, .092, .094, .004)), (0.975, (.103, .078, .082, .005)), (1.003, (.077, .066, .068, .004)), (1.028, (.060, .057, .057, .003)), (1.063, (.055, .053, .053, .002))])
    h = Head((0, -0.014, 1.274), w=0.212, d=0.202, up=0.214, dn=0.222, box=2.2, box_dn=2.4, jaw=0.14, chin=0.012, cheek=0.014, cheek_at=(0.112, -0.112), nose=0.017, nose_w=0.0130, nose_z=-0.108, mouth_z=-0.150, eye=(0.088, -0.062))
    p = Person("villager_kid", r, h)
    S, K = "hair_ginger", "skin_a"
    p.add(h.skin(K, tris=600))
    p.pair(h.ear(K, h=0.044, w=0.029, z=-0.050, out=0.026, inner="blush_a"))
    line = hairline([(0, 42), (28, 38), (50, 26), (66, 8), (78, -10), (88, -4), (100, 6), (109, -9), (117, -27), (128, -43), (146, -54), (180, -60)])
    whorl = unit(vec(0.14, 0.38, 0.91))
    p.add(cap(h, line, whorl, S, thick=0.026, clumps=15, per=2, rings=6, ridge=0.014, seed=23, ragged=0.07, end=0.84, volume=gathered(0.012)))
    p.add(nape_hair(h, r, line, S, neck=0.051, tip=0.036, clumps=4, ragged=0.022, bow=0.020, seed=24))
    p.add(wisps(h, line, S, [([(168, -18), (166, -36), (170, -52), (177, -67)], .62), ([(-172, -20), (-174, -38), (-168, -54), (-164, -66)], .40), ([(133, -12), (134, -30), (141, -47), (152, -63)], .45),
                             ([(-132, -12), (-133, -31), (-139, -48), (-150, -63)], .66)], .062, .018))
    L = locks_on(p, h, S)
    L([(-6, 66, .024), (-2, 50, .044), (8, 36, .044), (22, 24, .032), (30, 14, .016)], .104, .034, 8, .62)
    L([(-14, 66, .024), (-24, 50, .042), (-32, 36, .040), (-34, 22, .026), (-28, 13, .012)], .096, .032, 8, .40)
    L([(20, 64, .024), (38, 48, .040), (52, 32, .036), (62, 16, .024), (64, 2, .014)], .092, .030, 8, .52)
    L([(-44, 60, .022), (-54, 42, .036), (-64, 24, .032), (-70, 6, .020), (-68, -6, .012)], .084, .028, 7, .68)
    # the tuft that never lies down
    L([(160, 74, .022), (150, 78, .060), (110, 80, .094), (70, 74, .104)], .060, .026, 7, .7)
    L([(178, 70, .022), (-176, 74, .056), (-150, 80, .082)], .050, .022, 6, .5)
    L([(150, 40, .022), (150, 20, .038), (152, 0, .042), (156, -14, .054)], .096, .030, 6, .45)
    L([(-150, 40, .022), (-150, 20, .038), (-152, 0, .042), (-158, -16, .054)], .096, .030, 6, .58)

    p.add(neck_of(r, K, (.050, .048, .052)))
    tee = p.add(top(r, [0.700, 0.744, 0.788, 0.829, 0.866, 0.904, 0.941, 0.976, 0.996, 1.010], "cloth_cream", 3, [(0.028, (.053, .056)), (0.064, (.052, .055)), (0.098, (.053, .057)), (0.126, (.054, .058))], grow=0.006))
    stripes(tee, ("cloth_cream", "cloth_coral"), "0101010100", "1010")
    p.pair(cuff(r, 0.128, (.050, .054), "cloth_coral", h=0.022, thick=0.007, slim=True, inner=0.020))
    p.pair(bare_hand(r, K, bare_arm(0.105, 0.86)))
    p.add(collar(r, "cloth_coral", z=1.004, grow=0.006, top=1.028, r=0.064, thick=0.008))
    D = "cloth_indigo"
    trs = p.add(trousers(r, D, [(0.451, (.084, .094)), (0.398, (.081, .089)), (0.352, (.078, .084)), (0.330, (.078, .083)), (0.305, (.077, .081)), (0.262, (.073, .075)), (0.230, (.066, .067))], grow=0.014, top_z=0.646))
    bib = p.add(wader_top(r, D, z0=0.634, z1=0.735, front=0.125, back=0.060, grow=0.020))
    p.add(band(r, 0.630, 0.664, D, grow=0.017, thick=0.009, rnd=0.7))
    p.pair(braces(r, tee, D, 0.848, 0.790, x=0.074, xb=0.050, width=0.030))
    p.pair(roll(r, 0.222, 0.064, "cloth_sky", h=0.046, thick=0.013))
    p.pair(leg_tube(r, [(0.230, .050), (0.190, .048), (0.150, .046)], "cloth_cream", n=9))
    p.pair(boot(r, "cloth_mustard", "sole", top_z=0.186, cuff_mat="cloth_mustard", shaft=0.056, cuff_h=0.022))
    p.add(patch(trs, (0.100, -0.09, 0.350), (0.08, -1, 0.0), 0.074, 0.070, "cloth_coral", 0.006, 3, 3, round_corners(0.45), up=(0.10, 0, 1), rnd=0.4))
    for sx in (1, -1):  # seat pockets, one of them full of pebbles
        p.add(patch(trs, (.062 * sx, .20, .560), (.10 * sx, 1, 0.0), 0.078, 0.076, D, 0.010 + .004 * (sx > 0), 3, 3, round_corners(0.35), rnd=0.85))
    pocket = p.add(patch(bib, (0, -0.22, 0.765), (0, -1, 0.05), 0.110, 0.080, D, 0.009, 4, 3, round_corners(0.30), rnd=0.25))
    pw = pinwheel(front_of(bib, -0.030, 0.768, -0.003)[0], (-0.34, -0.12, 1.0), (-0.10, -1.0, 0.10), r=0.090, stick=0.142)
    p.add(pw.weights_from(pocket))

    f = Face(h)
    f.eyes("eye_iris_blue", w=0.0440, up=0.0520, dn=0.0480, tilt=3, iris_r=(0.0390, 0.0480), lash=0.0066, wing=0.007, detail=22, fold="blush_a")
    f.brows(S, at=(0.090, 0.034), w=0.030, thick=0.0125, arch=0.0080, slant=-2)
    f.mouth(w=0.0325, curve_up=0.0125, thick=0.0050, open_h=0.034)
    f.lip("blush_a", w=0.012, drop=0.014, open_h=0.034)
    f.blush("blush_a", at=(0.122, -0.124), r=(0.027, 0.018))
    f.spots("hair_ginger", [(s * x, z, k) for s in (1, -1) for x, z, k in ((.052, -.112, 1.0), (.068, -.121, 1.15), (.064, -.103, .85))] + [(.010, -.094, .8)], r=.0030, n=5)
    p.finish(f.build(), scale=0.656)


REGISTRY = {f.__name__: f for f in (explorer_f, explorer_m, villager_elder, villager_fisher, villager_painter, villager_miller, villager_keeper, villager_musician, villager_kid)}

if __name__ == "__main__":
    names = [a for a in sw.args() if not a.startswith("+")] or list(REGISTRY)
    for n in names:
        sw.reset(abs(sw.hash_name(n)) % 9973)
        REGISTRY[n]()
