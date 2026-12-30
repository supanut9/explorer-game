"""Shared Blender toolkit for every Stillwind model.

Run a build script with:
    blender -b --factory-startup -P tools/art/blender/<script>.py -- [asset names]

Conventions (see docs/art-guide.md):
  * metres, Z up, the FRONT of an asset looks toward -Y. Unity then sees it facing +Z.
  * every primitive is one "piece": it gets its own random tint value and its own grain direction.
  * finish() bakes vertex colour  R = ambient occlusion, G = piece random, B = worn edge, A = wind sway
    and metric UVs (1 UV unit = 1 metre, U runs along the grain), then exports FBX + a preview sheet.
"""
import math
import os
import random
import sys

import bmesh
import bpy
import numpy as np
from mathutils import Euler, Matrix, Quaternion, Vector, noise
from mathutils.bvhtree import BVHTree

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "..", ".."))
MODELS = os.path.join(ROOT, "Assets", "Art", "Models")
PREVIEWS = os.path.join(ROOT, "tools", "art", "previews")
TAU = 2 * math.pi

# material slot -> preview colour. Unity maps the same slot names to real textured materials.
PALETTE = {
    "wood": "#B07A4A", "wood_dark": "#6E4A33", "plank": "#C49462", "plank_white": "#E9E1D0",
    "plaster": "#F3E8D2", "stone": "#A9A399", "stone_dark": "#6F727A", "cobble": "#B5AC9C",
    "roof_red": "#C9583B", "roof_teal": "#3F8086", "roof_straw": "#D3B063", "straw": "#DDBB68",
    "cloth_cream": "#F4E9CF", "cloth_coral": "#E8694A", "cloth_teal": "#3E9C97", "cloth_mustard": "#E3A93B",
    "cloth_indigo": "#4B5A92", "cloth_moss": "#7C8F4E", "metal_brass": "#D9A441", "metal_iron": "#5A5F68",
    "rope": "#C9AE7C", "glass_warm": "#FFD98A", "glass_warm_room": "#FFD98A", "lamp_glow": "#FFE9A8", "rune_glow": "#8FF0E0",
    "paper": "#F6EFDC", "clay": "#C77B54", "leaf_prop": "#6FA83F", "moss": "#637C3C", "bark": "#7A5A41",
    "bark_pale": "#D8CFC0", "mushroom_cap": "#E0533D", "mushroom_spot": "#FFF3DC", "mushroom_stem": "#F0E2C6",
    "crystal": "#5CB2DF", "shell": "#F3D2C0", "sand": "#E9D3A1", "snow": "#F4F8FC", "dirt": "#8A6A45",
    "fruit_red": "#D8433B", "fruit_orange": "#F0933A", "petal_pink": "#F5A9C0", "petal_white": "#FFF8EE", "petal_gold": "#E6B23C",
    "skin_a": "#F2C6A0", "skin_b": "#C98B62", "skin_c": "#8A5A3E", "hair_dark": "#3B2A24", "hair_brown": "#7A4B2C",
    "hair_ginger": "#C8662F", "hair_grey": "#C9C6C0", "eye_white": "#FFFFFF", "eye_dark": "#2A2230",
    "nose_dark": "#3A2C2C", "beak": "#EFA23A", "hoof": "#4A3A34", "horn": "#D9C7A2", "inner_ear": "#F0B7A6",
    "fur_main": "#C98A55", "fur_light": "#F4E6CF", "fur_dark": "#5B4034", "feather_main": "#F2F2EE",
    "feather_dark": "#5E6670", "whale_back": "#4E7486", "whale_belly": "#DDE8E6",
    # homes from the inside
    "window_sky": "#CBE8F4", "glass_port": "#CBE8F4",
    "cloth_plum": "#85466A", "cloth_sky": "#7FB9DC", "paint_sky": "#8CC0DC", "bread": "#C98A48", "dough": "#F2E2BF", "flour": "#FBF6EA",
    "drawings_kid": "#F7F2E4", "paintings_ines": "#B9A98C", "glass_colour": "#8FD6CF", "cloth_turquoise": "#43B5B0", "paint_sea": "#25446A",
}


# ------------------------------------------------------------------ scene
def reset(seed=1):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    random.seed(seed)
    np.random.seed(seed)
    noise.seed_set(seed)


def _hex(h):
    h = h.lstrip("#")
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c]


def mat(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    if name not in PALETTE and name != "__edge":
        raise KeyError(f"unknown material slot '{name}': add it to PALETTE and docs/art-guide.md")
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    rgb = _hex(PALETTE.get(name, "#FF00FF"))
    m.diffuse_color = (*rgb, 1)
    nt = m.node_tree
    bsdf = next(n for n in nt.nodes if n.type == "BSDF_PRINCIPLED")
    vc = nt.nodes.new("ShaderNodeVertexColor")
    vc.layer_name = "Col"
    sep = nt.nodes.new("ShaderNodeSeparateColor")
    nt.links.new(vc.outputs["Color"], sep.inputs[0])

    def math_node(op, a, b):
        n = nt.nodes.new("ShaderNodeMath")
        n.operation = op
        for i, v in enumerate((a, b)):
            if isinstance(v, (int, float)):
                n.inputs[i].default_value = v
            else:
                nt.links.new(v, n.inputs[i])
        return n.outputs[0]

    ao = math_node("ADD", math_node("MULTIPLY", sep.outputs[0], 0.75), 0.25)
    var = math_node("ADD", math_node("MULTIPLY", sep.outputs[1], 0.24), 0.86)
    edge = math_node("ADD", math_node("MULTIPLY", sep.outputs[2], 0.30), 1.0)
    k = math_node("MULTIPLY", math_node("MULTIPLY", ao, var), edge)
    mul = nt.nodes.new("ShaderNodeVectorMath")
    mul.operation = "SCALE"
    mul.inputs[0].default_value = rgb
    nt.links.new(k, mul.inputs["Scale"])
    nt.links.new(mul.outputs[0], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.35 if name.startswith("metal") else 0.85
    if name.startswith("metal"):
        bsdf.inputs["Metallic"].default_value = 0.8
    if name in ("glass_warm", "glass_warm_room", "lamp_glow", "rune_glow", "crystal"):
        bsdf.inputs["Emission Color"].default_value = (*rgb, 1)
        bsdf.inputs["Emission Strength"].default_value = 0.8
    return m


# ------------------------------------------------------------------ pieces
def _face_attr(me, name, value):
    a = me.attributes.get(name) or me.attributes.new(name, "FLOAT", "FACE")
    a.data.foreach_set("value", np.full(len(me.polygons), value, dtype=np.float32))
    return a


def _tag(ob, material, rnd=None, edge=0.0):
    me = ob.data
    if material:
        me.materials.clear()
        me.materials.append(mat(material))
    _face_attr(me, "rnd", random.random() if rnd is None else rnd)
    if "edge" not in me.attributes:
        _face_attr(me, "edge", edge)
    if "sway" not in me.attributes:
        a = me.attributes.new("sway", "FLOAT", "POINT")
        a.data.foreach_set("value", np.zeros(len(me.vertices), dtype=np.float32))
    return ob


def from_mesh(name, verts, faces, material, uv=None):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], [tuple(f) for f in faces])
    me.update()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    if uv is not None:
        layer = me.uv_layers.new(name="UVMap")
        layer.data.foreach_set("uv", np.asarray(uv, dtype=np.float32).ravel())
        ob["has_uv"] = True
    return _tag(ob, material)


def _place(ob, at, rot):
    ob.matrix_world = Matrix.Translation(Vector(at)) @ Euler(rot).to_matrix().to_4x4()
    return ob


def apply(ob):
    """Bake the object transform and every modifier into the mesh."""
    dg = bpy.context.evaluated_depsgraph_get()
    if ob.modifiers:
        me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
        ob.modifiers.clear()
        ob.data = me
    ob.data.transform(ob.matrix_world)
    if ob.matrix_world.determinant() < 0:
        ob.data.flip_normals()
    ob.matrix_world = Matrix.Identity(4)
    return ob


def bevel(ob, width, segments=2, angle=30):
    """Bevel and remember which faces are bevels, so the shader can lighten worn edges."""
    if width <= 0:
        return ob
    me = ob.data
    main = len(me.materials)
    me.materials.append(mat("__edge"))
    m = ob.modifiers.new("bevel", "BEVEL")
    m.width, m.segments, m.limit_method, m.angle_limit = width, segments, "ANGLE", math.radians(angle)
    m.material = main
    m.use_clamp_overlap = True
    mw = ob.matrix_world.copy()
    ob.matrix_world = Matrix.Identity(4)
    dg = bpy.context.evaluated_depsgraph_get()
    new = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    ob.modifiers.clear()
    ob.data = new
    ob.matrix_world = mw
    idx = np.zeros(len(new.polygons), dtype=np.int32)
    new.polygons.foreach_get("material_index", idx)
    edge = new.attributes.get("edge") or new.attributes.new("edge", "FLOAT", "FACE")
    old = np.zeros(len(idx), dtype=np.float32)
    edge.data.foreach_get("value", old)
    edge.data.foreach_set("value", np.where(idx == main, 1.0, old).astype(np.float32))
    new.polygons.foreach_set("material_index", np.where(idx == main, 0, idx).astype(np.int32))
    new.materials.pop(index=main)
    return ob


def box(size, at=(0, 0, 0), rot=(0, 0, 0), material="wood", bev=0.02, taper=1.0, seg=2, origin="center"):
    """Box centred on `at` (origin='center') or standing on it (origin='base'). taper scales the top."""
    x, y, z = (s / 2 for s in size)
    o = z if origin == "base" else 0
    v = [(-x, -y, -z + o), (x, -y, -z + o), (x, y, -z + o), (-x, y, -z + o),
         (-x * taper, -y * taper, z + o), (x * taper, -y * taper, z + o), (x * taper, y * taper, z + o), (-x * taper, y * taper, z + o)]
    f = [(0, 3, 2, 1), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]
    ob = from_mesh("box", v, f, material)
    bevel(ob, min(bev, min(size) * 0.45), seg)
    metric_uv(ob)
    return _place(ob, at, rot)


def cyl(r, h, at=(0, 0, 0), rot=(0, 0, 0), material="wood", sides=14, r2=None, bev=0.01, seg=2):
    """Cylinder or cone standing on `at` along local +Z."""
    r2 = r if r2 is None else r2
    return _place(lathe([(0, 0), (r, 0), (r2, h), (0, h)], sides=sides, material=material, bev=bev, seg=seg), at, rot)


def lathe(profile, sides=20, material="wood", bev=0.0, seg=2, at=(0, 0, 0), rot=(0, 0, 0), wobble=0.0):
    """Spin a (radius, z) profile around Z. Points with radius 0 become poles."""
    rings, verts = [], []
    for r, z in profile:
        if r <= 1e-6:
            rings.append([len(verts)])
            verts.append((0, 0, z))
        else:
            ring = []
            for i in range(sides):
                a = 2 * math.pi * i / sides
                k = 1 + wobble * noise.noise(Vector((math.cos(a) * 1.7, math.sin(a) * 1.7, z * 1.3)))
                ring.append(len(verts))
                verts.append((math.cos(a) * r * k, math.sin(a) * r * k, z))
            rings.append(ring)
    faces = []
    for a, b in zip(rings, rings[1:]):
        for i in range(sides):
            j = (i + 1) % sides
            if len(a) == 1 and len(b) == 1:
                continue
            if len(a) == 1:
                faces.append((a[0], b[j], b[i]))
            elif len(b) == 1:
                faces.append((a[i], a[j], b[0]))
            else:
                faces.append((a[i], a[j], b[j], b[i]))
    ob = from_mesh("lathe", verts, faces, material)
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(ob.data)
    bm.free()
    if bev > 0:
        bevel(ob, bev, seg, angle=40)
    metric_uv(ob)
    return _place(ob, at, rot)


def tube(points, radii, sides=10, material="wood", caps=True, flat=1.0):
    """Sweep a circle along points. radii is one number or one per point. flat<1 squashes the section."""
    pts = [Vector(p) for p in points]
    n = len(pts)
    rad = [radii] * n if isinstance(radii, (int, float)) else list(radii)
    tangents = [(pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized() for i in range(n)]
    up = Vector((0, 0, 1)) if abs(tangents[0].z) < 0.9 else Vector((0, 1, 0))
    u = tangents[0].cross(up).normalized()
    verts, uv_v, length = [], [], 0.0
    for i in range(n):
        if i:
            u = tangents[i - 1].rotation_difference(tangents[i]) @ u
            length += (pts[i] - pts[i - 1]).length
        w = tangents[i].cross(u).normalized()
        uv_v.append(length)
        for k in range(sides):
            a = 2 * math.pi * k / sides
            verts.append(pts[i] + (u * math.cos(a) + w * math.sin(a) * flat) * rad[i])
    faces, uvs = [], []
    circ = 2 * math.pi * max(sum(rad) / n, 1e-3)
    for i in range(n - 1):
        for k in range(sides):
            k2 = (k + 1) % sides
            faces.append((i * sides + k, i * sides + k2, (i + 1) * sides + k2, (i + 1) * sides + k))
            uvs += [(uv_v[i], circ * k / sides), (uv_v[i], circ * (k + 1) / sides), (uv_v[i + 1], circ * (k + 1) / sides), (uv_v[i + 1], circ * k / sides)]
    if caps:
        faces.append(tuple(range(sides - 1, -1, -1)))
        uvs += [(verts[k].x, verts[k].y) for k in range(sides - 1, -1, -1)]
        base = (n - 1) * sides
        faces.append(tuple(range(base, base + sides)))
        uvs += [(verts[k].x, verts[k].y) for k in range(base, base + sides)]
    ob = from_mesh("tube", verts, faces, material, uvs)
    _fix_normals(ob)
    return ob


def prism(poly, depth, at=(0, 0, 0), rot=(0, 0, 0), material="wood", bev=0.02, seg=2):
    """Extrude a 2D outline drawn in the XZ plane along Y (centred)."""
    n = len(poly)
    v = [(x, -depth / 2, z) for x, z in poly] + [(x, depth / 2, z) for x, z in poly]
    f = [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))] + [(i, i + n, (i + 1) % n + n, (i + 1) % n) for i in range(n)]
    ob = from_mesh("prism", v, f, material)
    _fix_normals(ob)
    bevel(ob, bev, seg)
    metric_uv(ob)
    return _place(ob, at, rot)


def sheet(w, h, nx=12, ny=12, shape=None, material="cloth_cream", thick=0.0, sway=None):
    """Cloth-like grid. shape(u, v) -> (x, y, z) with u, v in 0..1. sway(u, v) -> 0..1 wind weight."""
    shape = shape or (lambda u, v: ((u - 0.5) * w, 0, v * h))
    verts = [shape(i / nx, j / ny) for j in range(ny + 1) for i in range(nx + 1)]
    faces, uvs = [], []
    for j in range(ny):
        for i in range(nx):
            a = j * (nx + 1) + i
            faces.append((a, a + 1, a + nx + 2, a + nx + 1))
            uvs += [(i / nx * w, j / ny * h), ((i + 1) / nx * w, j / ny * h), ((i + 1) / nx * w, (j + 1) / ny * h), (i / nx * w, (j + 1) / ny * h)]
    ob = from_mesh("sheet", verts, faces, material, uvs)
    if sway:
        vals = np.array([sway(i / nx, j / ny) for j in range(ny + 1) for i in range(nx + 1)], dtype=np.float32)
        ob.data.attributes["sway"].data.foreach_set("value", vals)
    if thick > 0:
        m = ob.modifiers.new("solid", "SOLIDIFY")
        m.thickness, m.offset = thick, 0
        apply(ob)
    return ob


def rock(size, seed=0, material="stone", detail=4, planes=16, rough=0.10, flat_base=0.12, tris=900):
    """Chiselled boulder: a noisy ball flattened by random planes. Base sits on z=0."""
    rng = random.Random(seed)
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=detail, radius=1.0)
    off = Vector((rng.random() * 50, rng.random() * 50, rng.random() * 50))
    cuts = []
    for _ in range(planes):
        d = Vector((rng.gauss(0, 1), rng.gauss(0, 1), rng.gauss(0.15, 0.8))).normalized()
        cuts.append((d, rng.uniform(0.62, 0.92)))
    for v in bm.verts:
        p = v.co.copy()
        p *= 1 + rough * 2.2 * noise.fractal(p * 0.9 + off, 1.0, 2.0, 3)
        for d, dist in cuts:
            over = p.dot(d) - dist
            if over > 0:
                p -= d * over * 0.93
        p += p.normalized() * rough * 0.18 * noise.noise(p * 5 + off)
        if p.z < -1 + flat_base * 2:
            p.z = -1 + flat_base * 2 + (p.z + 1 - flat_base * 2) * 0.1
        v.co = p
    me = bpy.data.meshes.new("rock")
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new("rock", me)
    bpy.context.collection.objects.link(ob)
    zmin = min(v.co.z for v in me.vertices)
    me.transform(Matrix.Diagonal((size[0] / 2, size[1] / 2, size[2] / 2, 1)) @ Matrix.Translation((0, 0, -zmin)))
    _tag(ob, material)
    n = len(me.polygons)
    if n > tris:
        m = ob.modifiers.new("dec", "DECIMATE")
        m.ratio = tris / n
        apply(ob)
    ob["convex_edge"] = True
    metric_uv(ob)
    return ob


# ------------------------------------------------------------------ editing
def _fix_normals(ob):
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(ob.data)
    bm.free()


def metric_uv(ob):
    """Project every face so 1 UV = 1 metre with U along the longest side of the piece."""
    me = ob.data
    co = np.zeros(len(me.vertices) * 3, dtype=np.float32)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    ext = co.max(0) - co.min(0)
    order = np.argsort(-ext)
    axes = [Vector(np.eye(3)[i]) for i in order]
    layer = me.uv_layers.get("UVMap") or me.uv_layers.new(name="UVMap")
    ou, ov = random.random() * 7, random.random() * 7
    for p in me.polygons:
        n = p.normal
        t = next((a for a in axes if abs(a.dot(n)) < 0.75), axes[-1])
        t = (t - n * t.dot(n)).normalized()
        b = n.cross(t)
        for li in p.loop_indices:
            c = me.vertices[me.loops[li].vertex_index].co
            layer.data[li].uv = (c.dot(t) + ou, c.dot(b) + ov)
    ob["has_uv"] = True
    return ob


def jitter(ob, amount=0.02, freq=1.5, seed=0):
    """Hand-made wobble in world space, so neighbouring pieces stay together."""
    off = Vector((seed * 13.7, seed * 5.1, seed * 9.3))
    mw, inv = ob.matrix_world, ob.matrix_world.inverted()
    for v in ob.data.vertices:
        w = mw @ v.co
        v.co = inv @ (w + noise.noise_vector(w * freq + off) * amount)
    return ob


def deform(ob, fn):
    """fn(Vector world) -> Vector world."""
    mw, inv = ob.matrix_world, ob.matrix_world.inverted()
    for v in ob.data.vertices:
        v.co = inv @ Vector(fn(mw @ v.co))
    return ob


def set_sway(ob, fn):
    """fn(Vector world) -> 0..1 wind weight."""
    vals = np.array([max(0.0, min(1.0, fn(ob.matrix_world @ v.co))) for v in ob.data.vertices], dtype=np.float32)
    ob.data.attributes["sway"].data.foreach_set("value", vals)
    return ob


def move(ob, by=(0, 0, 0), rot=(0, 0, 0), about=(0, 0, 0), scale=1.0):
    c = Matrix.Translation(Vector(about))
    s = Matrix.Scale(scale, 4) if isinstance(scale, (int, float)) else Matrix.Diagonal((*scale, 1))
    ob.matrix_world = Matrix.Translation(Vector(by)) @ c @ Euler(rot).to_matrix().to_4x4() @ s @ c.inverted() @ ob.matrix_world
    return ob


def dup(ob, by=(0, 0, 0), rot=(0, 0, 0), about=(0, 0, 0), rnd=None):
    n = ob.copy()
    n.data = ob.data.copy()
    bpy.context.collection.objects.link(n)
    _face_attr(n.data, "rnd", random.random() if rnd is None else rnd)
    return move(n, by, rot, about)


def subsurf(ob, levels=1):
    m = ob.modifiers.new("sub", "SUBSURF")
    m.levels = m.render_levels = levels
    return apply(ob)


def remesh(ob, voxel=0.05, smooth=6, tris=None):
    """Fuse overlapping parts into one smooth organic skin. Resets piece data, call before metric_uv."""
    name = ob.data.materials[0].name if ob.data.materials else None
    m = ob.modifiers.new("rm", "REMESH")
    m.mode, m.voxel_size, m.use_smooth_shade = "VOXEL", voxel, True
    if smooth:
        s = ob.modifiers.new("sm", "SMOOTH")
        s.factor, s.iterations = 0.5, smooth
    apply(ob)
    if tris and len(ob.data.polygons) * 2 > tris:
        d = ob.modifiers.new("dec", "DECIMATE")
        d.ratio = tris / (len(ob.data.polygons) * 2)
        apply(ob)
    _tag(ob, name)
    ob["convex_edge"] = True
    return ob


def boolean(ob, cutter, op="DIFFERENCE"):
    m = ob.modifiers.new("b", "BOOLEAN")
    m.object, m.operation, m.solver = cutter, op, "EXACT"
    apply(ob)
    bpy.data.objects.remove(cutter, do_unlink=True)
    return ob


def join(objs, name="joined"):
    objs = [apply(o) for o in objs]
    with bpy.context.temp_override(active_object=objs[0], selected_editable_objects=objs, object=objs[0], selected_objects=objs):
        if len(objs) > 1:
            bpy.ops.object.join()
    objs[0].name = name
    objs[0].data.name = name
    return objs[0]


def split_long_edges(ob, limit):
    """Give big flat faces enough vertices to hold baked shade."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    for _ in range(4):
        long = [e for e in bm.edges if e.calc_length() > limit]
        if not long:
            break
        bmesh.ops.subdivide_edges(bm, edges=long, cuts=1, use_grid_fill=True)
    bm.to_mesh(ob.data)
    bm.free()


# ------------------------------------------------------------------ bake + export
def _hemisphere(n):
    out = []
    for i in range(n):
        u, v = (i + 0.5) / n, (i * 0.6180339887) % 1.0
        r, a = math.sqrt(u), 2 * math.pi * v
        out.append(Vector((r * math.cos(a), r * math.sin(a), math.sqrt(1 - u))))
    return out


def bake(objs, ao_dist=1.5, rays=20, ground=True):
    """Write the Col vertex colour (AO, random, edge, sway). objs already have identity transforms or known matrices."""
    verts, polys = [], []
    for o in objs:
        base = len(verts)
        verts += [o.matrix_world @ v.co for v in o.data.vertices]
        polys += [tuple(base + i for i in p.vertices) for p in o.data.polygons]
    tree = BVHTree.FromPolygons(verts, polys, epsilon=0.0)
    dirs = _hemisphere(rays)
    for o in objs:
        me, mw = o.data, o.matrix_world
        nm = mw.to_3x3()
        rnd = np.zeros(len(me.polygons), dtype=np.float32)
        edge = np.zeros(len(me.polygons), dtype=np.float32)
        sway = np.zeros(len(me.vertices), dtype=np.float32)
        dusk = np.zeros(len(me.vertices), dtype=np.float32)
        lift = np.zeros(len(me.vertices), dtype=np.float32)                              # the least light a point keeps: pale things under a roof of their own
        for arr, key in ((rnd, "rnd"), (edge, "edge"), (sway, "sway"), (dusk, "dusk"), (lift, "lift")):
            if key in me.attributes:
                me.attributes[key].data.foreach_get("value", arr)
        thin = [m is not None and m.name.startswith("petal_") for m in me.materials]    # a petal is never black, not even right before a wall: light goes through it
        convex = None
        if o.get("convex_edge"):
            convex = np.zeros(len(me.vertices), dtype=np.float32)
            cnt = np.zeros(len(me.vertices), dtype=np.float32)
            for e in me.edges:
                a, b = (me.vertices[i] for i in e.vertices)
                d = (b.co - a.co).normalized()
                convex[a.index] -= a.normal.dot(d)
                convex[b.index] += b.normal.dot(d)
                cnt[a.index] += 1
                cnt[b.index] += 1
            convex = np.clip((convex / np.maximum(cnt, 1) - 0.10) * 3.2, 0, 1)
            if "wear" in me.attributes:                                                 # how much of it a corner shows: nobody rubs along the ribs in a hollow tree
                wear = np.zeros(len(me.vertices), dtype=np.float32)
                me.attributes["wear"].data.foreach_get("value", wear)
                convex = convex * wear
        cache = {}
        col = np.ones((len(me.loops), 4), dtype=np.float32)
        for p in me.polygons:
            n = (nm @ p.normal).normalized()
            c = mw @ p.center
            q = Vector((0, 0, 1)).rotation_difference(n)
            for li in p.loop_indices:
                vi = me.loops[li].vertex_index
                key = (vi, round(n.x * 3), round(n.y * 3), round(n.z * 3))
                ao = cache.get(key)
                if ao is None:
                    w = mw @ me.vertices[vi].co
                    s = w.lerp(c, 0.06) + n * 0.006
                    occ = 0.0
                    for d in dirs:
                        r = q @ d
                        hit = tree.ray_cast(s, r, ao_dist)[3]
                        if ground and r.z < -1e-4 and s.z > 0:
                            g = -s.z / r.z
                            if g < ao_dist and (hit is None or g < hit):
                                hit = g
                        if hit is not None:
                            occ += 1 - hit / ao_dist
                    ao = 1 - occ / rays
                    cache[key] = ao
                shade = ao ** 1.15
                if thin and thin[p.material_index]:
                    shade = 0.62 + 0.38 * shade
                shade += lift[vi] * (1 - shade)
                col[li] = (shade * (1 - dusk[vi]), rnd[p.index], edge[p.index] if convex is None else convex[vi], sway[vi])
        a = me.color_attributes.get("Col") or me.color_attributes.new("Col", "BYTE_COLOR", "CORNER")
        a.data.foreach_set("color", col.ravel())
        me.color_attributes.active_color = a
        for key in ("rnd", "edge", "sway", "dusk", "lift", "wear"):
            if key in me.attributes:
                me.attributes.remove(me.attributes[key])


def unseen(sets, reach=0.7, rays=40, ground=True):
    """Take away what nobody can ever see: the inner sides of boards behind a lining, tenons in their holes. sets: the same parts in every pose the
    model can take, as [[(part, matrix)]]. A face goes when no line from it finds a way out in any pose."""
    dirs = []
    for i in range(rays):                                                  # even over the half ball
        z = (i + 0.5) / rays
        a = i * 2.39996
        dirs.append(Vector((math.cos(a) * math.sqrt(1 - z * z), math.sin(a) * math.sqrt(1 - z * z), z)))
    parts = [q for q, _ in sets[0]]
    keep = [set() for _ in parts]
    for pose in sets:
        verts, polys = [], []
        for q, M in pose:
            base = len(verts)
            verts += [M @ v.co for v in q.data.vertices]
            polys += [tuple(base + i for i in f.vertices) for f in q.data.polygons]
        tree = BVHTree.FromPolygons(verts, polys, epsilon=0.0)
        for k, (q, M) in enumerate(pose):
            turn = M.to_3x3()
            for f in q.data.polygons:
                if f.index in keep[k]:
                    continue
                n, c = (turn @ f.normal).normalized(), M @ f.center
                m = q.data.materials[f.material_index]
                both = m is not None and m.name.startswith(("cloth_", "leaf_", "petal_", "ground"))    # these are drawn from both sides
                for n in (n, -n) if both else (n,):
                    R = Vector((0, 0, 1)).rotation_difference(n)
                    for at in [c] + [c.lerp(M @ q.data.vertices[i].co, 0.8) for i in f.vertices]:
                        if any(tree.ray_cast(at + n * 0.0015, R @ d, reach)[0] is None and not (ground and (R @ d).z < -0.02 and at.z + (R @ d).z * reach < 0) for d in dirs):
                            keep[k].add(f.index)
                            break
    gone = 0
    for q, seen in zip(parts, keep):
        if len(seen) == len(q.data.polygons):
            continue
        bm = bmesh.new()
        bm.from_mesh(q.data)
        bm.faces.ensure_lookup_table()
        out = [f for f in bm.faces if f.index not in seen]
        gone += sum(len(f.verts) - 2 for f in out)
        bmesh.ops.delete(bm, geom=out, context="FACES")
        bm.to_mesh(q.data)
        bm.free()
    return gone


# ------------------------------------------------------------------ flowers
# Each function gives pieces: (slot, corners, faces, dict(rnd, edge, sway, dusk)), all in slots that are drawn from both sides, so there are no backs.
# petal_ slots sway by 0.08 m, leaf_prop by 0.10 m (MaterialLibrary.cs): what touches a flower wears 0.8 times its sway, or it would come off in the wind.
LEAF_SWAY = 0.8


def flower(at, n, r, rng, slot="petal_pink", eye="petal_gold", petals=5, cup=0.30, sway=0.5, calyx=True, tint=None, turn=None, wide=0.98):
    """A small open flower: rounded petals, each for itself and a little hollow, a domed heart, green sepals behind. n: where it looks, r: to the tip of a petal."""
    at, n = Vector(at), Vector(n).normalized()
    s = n.orthogonal().normalized()
    t = n.cross(s)
    a0 = rng.uniform(0, TAU) if turn is None else turn
    tint = rng.random() if tint is None else tint
    P = lambda a, q, h: at + (s * math.cos(a) + t * math.sin(a)) * (r * q) + n * (r * h)
    vs, fs, dusk = [], [], []
    for i in range(petals):
        a, w = a0 + TAU * i / petals + rng.uniform(-0.07, 0.07), math.pi / petals * wide * rng.uniform(0.93, 1.05)
        q, c, b = rng.uniform(0.92, 1.05), cup * rng.uniform(0.75, 1.25), len(vs)
        vs += [P(a, 0.10, 0.02), P(a - w, 0.69 * q, c * 1.05), P(a - w * 0.46, 0.99 * q, c * 0.95), P(a + w * 0.46, 0.99 * q, c * 0.95), P(a + w, 0.69 * q, c * 1.05)]
        fs += [(b, b + 1, b + 2), (b, b + 2, b + 3), (b, b + 3, b + 4)]
        dusk += [0.42, 0.10, 0.0, 0.0, 0.10]
    out = [(slot, vs, fs, dict(rnd=tint, edge=0.35, sway=[sway] * len(vs), dusk=dusk))]
    k = 5 if petals < 8 else 7
    out.append((eye, [P(a0 + TAU * (i + 0.5) / k, 0.25, 0.09) for i in range(k)] + [P(0, 0, 0.26)], [(i, (i + 1) % k, k) for i in range(k)],
                dict(rnd=0.95, edge=1.0, sway=[sway] * (k + 1), dusk=[0.30] * k + [0.0])))
    if calyx:
        out.append(("leaf_prop", [P(a0 + TAU * i / 3, 0.30, 0.03) for i in range(3)] + [P(0, 0, -0.42)], [((i + 1) % 3, i, 3) for i in range(3)],
                    dict(rnd=0.6, edge=0.2, sway=[sway * LEAF_SWAY] * 4)))
    return out


def flower_bud(at, n, r, rng, slot="petal_pink", sway=0.5):
    """One that is still closed: a drop of petals in a green cup."""
    at, n = Vector(at), Vector(n).normalized()
    s = n.orthogonal().normalized()
    t, a0 = n.cross(s), rng.uniform(0, TAU)
    P = lambda i, q, h: at + (s * math.cos(a0 + TAU * i / 3) + t * math.sin(a0 + TAU * i / 3)) * (r * q) + n * (r * h)
    return [(slot, [P(i, 0.42, 0.45) for i in range(3)] + [P(0, 0, 1.35)], [(i, (i + 1) % 3, 3) for i in range(3)], dict(rnd=0.2, edge=0.2, sway=[sway] * 4, dusk=[0.25] * 3 + [0.0])),
            ("leaf_prop", [P(i, 0.50, 0.60) for i in range(3)] + [P(0, 0, -0.15)], [((i + 1) % 3, i, 3) for i in range(3)], dict(rnd=0.6, edge=0.2, sway=[sway * LEAF_SWAY] * 4))]


def flower_stalk(a, b, rng, r=0.0045, bend=0.18, sway=(0.0, 0.5), over=None):
    """A thin stem from the ground to the back of a flower, bent once: it rises first and leans over then. sway: of the flower, at both ends. bend=0: straight, for one that
    hides between leaves (three triangles instead of nine). over: a point it goes across, for flowers that hang over the rim of their box."""
    a, b = Vector(a), Vector(b)
    d = b - a
    if over is not None:
        m = Vector(over)
        p, q = (m - a).normalized(), (b - m).normalized()
        s = p.cross(q)
        s = s.normalized() if s.length > 1e-4 else p.orthogonal().normalized()
        ring = lambda c, w, q: [c + (s * math.cos(TAU * i / 3) + w.cross(s) * math.sin(TAU * i / 3)) * q for i in range(3)]
        lo, hi = sway[0] * LEAF_SWAY, sway[1] * LEAF_SWAY
        return [("leaf_prop", ring(a, p, r) + ring(m, (p + q).normalized(), r * 0.9) + [b], [(i, (i + 1) % 3, 3 + (i + 1) % 3, 3 + i) for i in range(3)] + [(3 + i, 3 + (i + 1) % 3, 6) for i in range(3)],
                 dict(rnd=0.55 + rng.uniform(-0.2, 0.2), edge=0.1, sway=[lo] * 3 + [lo + (hi - lo) * 0.35] * 3 + [hi], dusk=[0.35] * 3 + [0.0] * 4))]
    if not bend:
        u = d.orthogonal().normalized()
        v = d.normalized().cross(u)
        return [("leaf_prop", [a + (u * math.cos(TAU * i / 3) + v * math.sin(TAU * i / 3)) * r for i in range(3)] + [b], [(i, (i + 1) % 3, 3) for i in range(3)],
                 dict(rnd=0.55, edge=0.1, sway=[sway[0] * LEAF_SWAY] * 3 + [sway[1] * LEAF_SWAY], dusk=[0.35] * 3 + [0.0]))]
    m = a + d * 0.55 + Vector((0, 0, 1)) * (bend * d.length)
    u = d.orthogonal().normalized()
    v = d.normalized().cross(u)
    ring = lambda c, q: [c + (u * math.cos(TAU * i / 3) + v * math.sin(TAU * i / 3)) * q for i in range(3)]
    lo, hi = sway[0] * LEAF_SWAY, sway[1] * LEAF_SWAY
    return [("leaf_prop", ring(a, r) + ring(m, r * 0.85) + [b], [(i, (i + 1) % 3, 3 + (i + 1) % 3, 3 + i) for i in range(3)] + [(3 + i, 3 + (i + 1) % 3, 6) for i in range(3)],
             dict(rnd=0.55 + rng.uniform(-0.2, 0.2), edge=0.1, sway=[lo] * 3 + [lo + (hi - lo) * 0.45] * 3 + [hi], dusk=[0.35] * 3 + [0.1] * 3 + [0.0]))]


def flower_leaf(at, d, l, w, rng, up=(0, 0, 1), fold=0.30, droop=0.15, sway=(0.0, 0.4), plain=False):
    """A small rounded leaf, folded along its middle: four triangles. plain: only two, for those below the others."""
    at, d = Vector(at), Vector(d).normalized()
    s = d.cross(Vector(up))
    s = (s if s.length > 1e-3 else d.orthogonal()).normalized()
    n = s.cross(d)
    f = fold * rng.uniform(0.6, 1.3)
    P = lambda q, side, h: at + d * (l * q) + s * (w * side) + n * (w * h)
    lo, hi = sway[0] * LEAF_SWAY, sway[1] * LEAF_SWAY
    mid = lambda q: lo + (hi - lo) * q
    if plain:
        return [("leaf_prop", [P(0, 0, 0), P(0.52, 0.50, f), P(1.0, 0, -droop * 1.6), P(0.52, -0.50, f)], [(0, 1, 2), (0, 2, 3)],
                 dict(rnd=rng.random(), edge=0.25, sway=[lo, mid(0.5), hi, mid(0.5)], dusk=[0.45, 0.10, 0.05, 0.10]))]
    return [("leaf_prop", [P(0, 0, 0), P(0.34, 0.50, f), P(0.74, 0.36, f * 0.5 - droop), P(1.0, 0, -droop * 1.6), P(0.74, -0.36, f * 0.5 - droop), P(0.34, -0.50, f)],
             [(0, 1, 2), (0, 2, 3), (0, 3, 4), (0, 4, 5)], dict(rnd=rng.random(), edge=0.35, sway=[lo, mid(0.35), mid(0.75), hi, mid(0.75), mid(0.35)], dusk=[0.40, 0.08, 0.0, 0.0, 0.0, 0.08]))]


def _hide_splinters(me, high=0.012, long=0.1):
    """Triangles as thin as a fingernail that look somewhere else than their neighbours show as dotted lines. They take the shading of the largest one."""
    bm = bmesh.new()
    bm.from_mesh(me)
    for f in bm.faces:
        if len(f.verts) != 3:
            continue
        edges = sorted(f.edges, key=lambda e: -e.calc_length())
        reach = edges[0].calc_length()
        if reach < long or 2 * f.calc_area() / reach > high:
            continue
        beside = [(g.calc_area(), e.index, e) for e in edges[:2] for g in e.link_faces if g is not f]
        if beside:
            max(beside)[2].smooth = True
    bm.to_mesh(me)
    bm.free()


def _round_ropes(me, slots=("rope",), corner=80):
    """A rope has five or six sides only, but nobody shall see where one ends and the next begins."""
    mine = [i for i, m in enumerate(me.materials) if m and m.name.split(".")[0] in slots]
    if not mine:
        return
    bm = bmesh.new()
    bm.from_mesh(me)
    for e in bm.edges:
        if len(e.link_faces) == 2 and all(f.material_index in mine for f in e.link_faces) and e.calc_face_angle(math.pi) < math.radians(corner):
            e.smooth = True
    bm.to_mesh(me)
    bm.free()


def _smooth(ob, angle):
    me = ob.data
    me.shade_smooth()
    me.set_sharp_from_angle(angle=math.radians(angle))
    _hide_splinters(me)
    _round_ropes(me)
    _round_ropes(me, ("moss",), 100)                                       # cushions, never cut stones
    _round_ropes(me, ("fruit_red",), 110)                                  # apples: no hard rim round the dimple
    if "soft" in me.attributes:                                            # wool has no hard edge anywhere
        soft = np.zeros(len(me.vertices), dtype=np.float32)
        me.attributes["soft"].data.foreach_get("value", soft)
        me.attributes.remove(me.attributes["soft"])
        for e in me.edges:
            if e.use_edge_sharp and soft[e.vertices[0]] > 0.5 and soft[e.vertices[1]] > 0.5:
                e.use_edge_sharp = False
    m = ob.modifiers.new("wn", "WEIGHTED_NORMAL")
    m.keep_sharp, m.weight, m.mode = True, 60, "FACE_AREA_WITH_ANGLE"


def tri_count(objs):
    return sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons)


def finish(name, group, parts, children=None, ao_dist=1.5, rays=20, ground=True, smooth=42, max_edge=None, preview=True, views=None, person=True):
    """Join, bake, export Assets/Art/Models/<group>/<name>.fbx and render a preview sheet.

    children: {child_name: dict(parts=[...], pivot=(x, y, z), parent=None)} for anything that moves on its own.
    """
    root = join(parts, name)
    objs = [root]
    byname = {name: root}
    pivots = {}
    for cname, spec in (children or {}).items():
        c = join(spec["parts"], cname)
        byname[cname] = c
        pivots[cname] = (Vector(spec.get("pivot", (0, 0, 0))), spec.get("parent"))
        objs.append(c)
    for o in objs:
        if max_edge:
            split_long_edges(o, max_edge)
    bake(objs, ao_dist, rays, ground)
    for o in objs:
        _smooth(o, smooth)
    for cname, (pv, parent) in pivots.items():
        c = byname[cname]
        c.data.transform(Matrix.Translation(-pv))
        p = byname[parent] if parent else root
        pp = pivots[parent][0] if parent else Vector((0, 0, 0))
        c.parent = p
        c.matrix_parent_inverse = Matrix.Identity(4)
        c.location = pv - pp
    bpy.context.view_layer.update()
    path = export(name, group, objs)
    tris = tri_count(objs)
    lo, hi = bounds(objs)
    print(f"ASSET {group}/{name} tris={tris} size=({hi.x - lo.x:.2f},{hi.y - lo.y:.2f},{hi.z - lo.z:.2f}) minz={lo.z:.2f} children={list(pivots)} mats={sorted({s.name for o in objs for s in o.data.materials if s})}")
    if preview:
        sheet_png(name, group, objs, views, person)
    return path


def export(name, group, objs, rigged=False):
    d = os.path.join(MODELS, group)
    os.makedirs(d, exist_ok=True)
    path = os.path.join(d, name + ".fbx")
    for o in bpy.context.scene.objects:
        o.select_set(o in objs)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH", "ARMATURE", "EMPTY"}, apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS", use_space_transform=True, bake_space_transform=not rigged,
        axis_forward="-Z", axis_up="Y", use_mesh_modifiers=True, mesh_smooth_type="OFF", colors_type="LINEAR",
        prioritize_active_color=True, add_leaf_bones=False, bake_anim=False, use_custom_props=False, path_mode="STRIP",
        use_armature_deform_only=False)
    return path


def bounds(objs):
    pts = [o.matrix_world @ Vector(c) for o in objs for c in o.bound_box]
    return Vector([min(p[i] for p in pts) for i in range(3)]), Vector([max(p[i] for p in pts) for i in range(3)])


# ------------------------------------------------------------------ preview
def sheet_png(name, group, objs, views=None, person=True, size=440, out=None):
    """Render a contact sheet: 3/4 front, front, side, 3/4 back. Look at it before calling an asset done."""
    sc = bpy.context.scene
    lo, hi = bounds(objs)
    c, r = (lo + hi) / 2, max((hi - lo).length / 2, 0.05)
    extra = []
    if person and (hi.z - lo.z) > 0.9:
        me = lathe([(0, 0), (0.24, 0.02), (0.26, 0.8), (0.18, 1.05), (0.25, 1.2), (0.27, 1.38), (0.2, 1.55), (0, 1.62)], 16, "stone_dark")
        me.location = (lo.x - 0.6, lo.y - 0.2, 0)
        extra.append(me)
    gp = from_mesh("ground", [(-80, -80, min(lo.z, 0)), (80, -80, min(lo.z, 0)), (80, 80, min(lo.z, 0)), (-80, 80, min(lo.z, 0))], [(0, 1, 2, 3)], None)
    gm = bpy.data.materials.new("gp")
    gm.use_nodes = True
    gb = next(n for n in gm.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    gb.inputs["Base Color"].default_value, gb.inputs["Roughness"].default_value = (0.30, 0.36, 0.22, 1), 1.0
    gb.inputs["Specular IOR Level"].default_value = 0.0
    gp.data.materials.append(gm)
    extra.append(gp)
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy, sun.data.angle, sun.data.color = 3.6, 0.05, (1.0, 0.93, 0.80)
    sun.rotation_euler = (math.radians(48), math.radians(8), math.radians(-38))
    sc.collection.objects.link(sun)
    extra.append(sun)
    w = bpy.data.worlds.new("w")
    sc.world = w
    w.use_nodes = True
    bg = next(n for n in w.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs[0].default_value, bg.inputs[1].default_value = (0.52, 0.70, 0.92, 1), 0.75
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    sc.collection.objects.link(cam)
    extra.append(cam)
    sc.camera = cam
    cam.data.lens = 60
    sc.render.engine = "BLENDER_EEVEE"
    sc.eevee.taa_render_samples = 12
    sc.view_settings.view_transform = "Standard"
    sc.render.resolution_x = sc.render.resolution_y = size
    sc.render.image_settings.file_format = "PNG"
    views = views or [(-32, 16), (0, 4), (90, 6), (148, 24)]
    os.makedirs(os.path.join(PREVIEWS, group), exist_ok=True)
    tiles = []
    for i, (yaw, pitch) in enumerate(views):
        y, p = math.radians(yaw), math.radians(pitch)
        d = Vector((math.sin(y) * math.cos(p), -math.cos(y) * math.cos(p), math.sin(p)))
        cam.location = c + d * r * 4.1
        cam.rotation_euler = (c - cam.location).to_track_quat("-Z", "Y").to_euler()
        cam.data.clip_end = r * 20 + 100
        tmp = os.path.join(PREVIEWS, group, f".{name}_{i}.png")
        sc.render.filepath = tmp
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(tmp)
        a = np.zeros(size * size * 4, dtype=np.float32)
        img.pixels.foreach_get(a)
        tiles.append(a.reshape(size, size, 4))
        bpy.data.images.remove(img)
        os.remove(tmp)
    full = np.concatenate(tiles, axis=1)
    img = bpy.data.images.new("sheet", full.shape[1], full.shape[0])
    img.pixels.foreach_set(full.ravel())
    img.filepath_raw = out or os.path.join(PREVIEWS, group, name + ".png")
    img.file_format = "PNG"
    img.save()
    for e in extra:
        bpy.data.objects.remove(e, do_unlink=True)


# ------------------------------------------------------------------ rigs
def armature(name, bones):
    """bones: [(bone, parent or None, (x, y, z) head)]. Every bone keeps the same axes as the model, so in Unity a
    bone's local rotation is zero at rest: X swings forward/back, Y turns, Z leans."""
    arm = bpy.data.objects.new(name, bpy.data.armatures.new(name))
    bpy.context.collection.objects.link(arm)
    bpy.context.view_layer.objects.active = arm
    arm.select_set(True)
    bpy.ops.object.mode_set(mode="EDIT")
    for b, parent, head in bones:
        eb = arm.data.edit_bones.new(b)
        eb.head = Vector(head)
        eb.tail = Vector(head) + Vector((0, 0.06, 0))
        eb.roll = 0
        if parent:
            eb.parent = arm.data.edit_bones[parent]
            eb.use_connect = False
    bpy.ops.object.mode_set(mode="OBJECT")
    return arm


def bind(ob, arm, segments, falloff=2.6, limit=4, rigid=None):
    """Skin by distance to bone segments: segments = {bone: ((x,y,z) start, (x,y,z) end, radius)}.
    rigid: {bone: fn(Vector) -> bool} forces whole areas (a head, a hoof) onto one bone."""
    names = list(segments)
    A = np.array([segments[n][0] for n in names], dtype=np.float64)
    B = np.array([segments[n][1] for n in names], dtype=np.float64)
    R = np.array([segments[n][2] for n in names], dtype=np.float64)
    P = np.array([ob.matrix_world @ v.co for v in ob.data.vertices], dtype=np.float64)
    AB = B - A
    L2 = np.maximum((AB ** 2).sum(1), 1e-9)
    T = np.clip(((P[:, None] - A[None]) * AB[None]).sum(2) / L2[None], 0, 1)
    D = np.linalg.norm(P[:, None] - (A[None] + T[..., None] * AB[None]), axis=2) / R[None]
    W = 1.0 / np.maximum(D, 0.05) ** (falloff * 2)
    keep = np.argsort(-W, axis=1)[:, :limit]
    mask = np.zeros_like(W)
    np.put_along_axis(mask, keep, 1, axis=1)
    W *= mask
    W /= W.sum(1, keepdims=True)
    W[W < 0.02] = 0
    for bone, fn in (rigid or {}).items():
        sel = np.array([bool(fn(Vector(p))) for p in P])
        W[sel] = 0
        W[sel, names.index(bone)] = 1
    W /= W.sum(1, keepdims=True)
    for i, n in enumerate(names):
        g = ob.vertex_groups.get(n) or ob.vertex_groups.new(name=n)
        for v in np.nonzero(W[:, i] > 0)[0]:
            g.add([int(v)], float(W[v, i]), "REPLACE")
    ob.parent = arm
    m = ob.modifiers.new("arm", "ARMATURE")
    m.object = arm
    return ob


def rigid_bind(ob, arm, bone):
    g = ob.vertex_groups.get(bone) or ob.vertex_groups.new(name=bone)
    g.add(list(range(len(ob.data.vertices))), 1.0, "REPLACE")
    ob.parent = arm
    m = ob.modifiers.new("arm", "ARMATURE")
    m.object = arm
    return ob


def args():
    return sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []


def build(registry):
    """registry: {asset name: function}. Builds the names given after `--`, or everything."""
    want = args() or list(registry)
    for n in want:
        reset(abs(hash_name(n)) % 9973)
        registry[n]()


def hash_name(s):
    h = 2166136261
    for ch in s:
        h = ((h ^ ord(ch)) * 16777619) & 0xFFFFFFFF
    return h
