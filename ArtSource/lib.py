"""Shared helpers for the Blender build scripts.

Every surface colour is a swatch of one atlas (Palette.png) built from the
"Lost Century" palette by SurrealEmber: https://lospec.com/palette-list/lost-century

Blender space: car/character front = -Y, left = +X, up = +Z.
Unity space after FBX import: (-x, z, -y), so front = +Z, left = -X.
"""
import bpy, bmesh, math, os, struct, sys, zlib
import numpy as np
from mathutils import Vector, Matrix

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ART = os.path.join(ROOT, "Assets", "Game", "Art")

PALETTE = [
    ("sand", "d1b187"), ("terra", "c77b58"), ("rust", "ae5d40"), ("wine", "79444a"),
    ("ink", "4b3d44"), ("gold", "ba9158"), ("ochre", "927441"), ("umber", "4d4539"),
    ("olive", "77743b"), ("moss", "b3a555"), ("cream", "d2c9a5"), ("sage", "8caba1"),
    ("teal", "4b726e"), ("plum", "574852"), ("taupe", "847875"), ("stone", "ab9b8e"),
]
NAMES = [n for n, _ in PALETTE]
# Tone rows: negative mixes toward the palette's darkest colour, positive toward its lightest.
TONES = [-0.62, -0.42, -0.22, 0.0, 0.18, 0.36, 0.54, 0.72]
BASE_TONE = 3


def hex_rgb(h):
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], dtype=float)


DARK = hex_rgb("4b3d44") * 0.55
LIGHT = hex_rgb("d2c9a5") * 0.55 + 255 * 0.45


def swatch(name, tone=0):
    """sRGB 0-255 of a swatch. tone is -3..4 relative to the base colour."""
    f = TONES[BASE_TONE + tone]
    c = hex_rgb(PALETTE[NAMES.index(name)][1])
    return c + ((DARK if f < 0 else LIGHT) - c) * abs(f)


def write_png(path, rgb):
    """rgb: HxWx3 uint8, first row = top."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    h, w, _ = rgb.shape
    raw = np.concatenate([np.zeros((h, 1), np.uint8), rgb.reshape(h, w * 3)], axis=1).tobytes()

    def chunk(t, d):
        return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 2, 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def write_palette(path):
    cell = 16
    img = np.zeros((len(TONES) * cell, len(PALETTE) * cell, 3), np.uint8)
    for c, n in enumerate(NAMES):
        for r in range(len(TONES)):
            y = (len(TONES) - 1 - r) * cell  # tone row 0 sits at v = 0
            img[y:y + cell, c * cell:(c + 1) * cell] = np.round(swatch(n, r - BASE_TONE)).astype(np.uint8)
    write_png(path, img)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


# --- materials -------------------------------------------------------------
# While modelling, each face carries a material called "name:tone". finish() turns
# those into atlas UVs on one shared "Palette" material. Names starting with "!"
# (Glass, Accent, Glow...) stay as their own material slot.
def srgb_lin(c):
    c = np.asarray(c) / 255.0
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


SPECIAL = {"!Glass": ("sage", 2), "!Accent": ("terra", 0), "!Glow": ("cream", 3), "!Tail": ("wine", 1)}


def mat(key):
    m = bpy.data.materials.get(key)
    if m:
        return m
    m = bpy.data.materials.new(key)
    name, tone = SPECIAL[key] if key.startswith("!") else parse(key)
    col = (*srgb_lin(swatch(name, tone)), 1)
    m.diffuse_color = col
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = col
    b.inputs["Roughness"].default_value = 0.75
    if key == "!Glass":
        b.inputs["Alpha"].default_value = 0.25
        m.diffuse_color = (*col[:3], 0.25)
        m.surface_render_method = "BLENDED"
    return m


def parse(key):
    n, _, t = key.partition(":")
    return n, int(t or 0)


def paint(ob, key):
    ob.data.materials.clear()
    ob.data.materials.append(mat(key))
    for p in ob.data.polygons:
        p.material_index = 0
    return ob


def slot(ob, key):
    m = mat(key)
    i = ob.data.materials.find(m.name)
    if i < 0:
        ob.data.materials.append(m)
        i = len(ob.data.materials) - 1
    return i


# --- object construction ------------------------------------------------------
def link(name, bm=None, key=None):
    me = bpy.data.meshes.new(name)
    if bm:
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        bm.to_mesh(me)
        bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    if key:
        paint(ob, key)
    return ob


def bevel(ob, width, seg=2, angle=35):
    m = ob.modifiers.new("bevel", "BEVEL")
    m.width, m.segments, m.limit_method, m.angle_limit = width, seg, "ANGLE", math.radians(angle)
    m.use_clamp_overlap = True
    return apply(ob)


def apply(ob):
    dg = bpy.context.evaluated_depsgraph_get()
    dg.update()
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data
    ob.modifiers.clear()
    ob.data = me
    me.name = ob.name
    bpy.data.meshes.remove(old)
    return ob


def box(name, center, size, key, bev=0.0, seg=2, rot=None, taper=None):
    """taper=(x,y) scales the top face."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1)
    for v in bm.verts:
        k = taper if taper and v.co.z > 0 else (1, 1)
        v.co = Vector((v.co.x * size[0] * k[0], v.co.y * size[1] * k[1], v.co.z * size[2]))
    ob = link(name, bm, key)
    if bev:
        bevel(ob, bev, seg)
    place(ob, center, rot)
    return ob


def place(ob, loc=(0, 0, 0), rot=None):
    """Bake a transform into the mesh."""
    m = Matrix.Translation(loc)
    if rot:
        from mathutils import Euler
        m = m @ Euler([math.radians(a) for a in rot]).to_matrix().to_4x4()
    ob.data.transform(m)
    return ob


def cyl(name, center, r, depth, key, axis="Z", seg=20, bev=0.0, r2=None, rot=None):
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=depth)
    ob = link(name, bm, key)
    if bev:
        bevel(ob, bev, 2, 50)
    if axis == "X":
        place(ob, rot=(0, 90, 0))
    elif axis == "Y":
        place(ob, rot=(90, 0, 0))
    return place(ob, center, rot)


def prism(name, pts, lo, hi, key, axis="X", taper=None):
    """Extrude a 2D polygon. axis X: pts are (y,z); axis Y: pts are (x,z)."""
    bm = bmesh.new()
    rings = []
    for d in (lo, hi):
        rings.append([bm.verts.new((d, a, b) if axis == "X" else (a, d, b)) for a, b in pts])
    n = len(pts)
    bm.faces.new(rings[0])
    bm.faces.new(rings[1])
    for i in range(n):
        bm.faces.new((rings[0][i], rings[0][(i + 1) % n], rings[1][(i + 1) % n], rings[1][i]))
    return link(name, bm, key)


def loft(name, rings, key, cap=True):
    """rings: list of equally sized closed point loops."""
    bm = bmesh.new()
    vs = [[bm.verts.new(p) for p in r] for r in rings]
    n = len(rings[0])
    for a, b in zip(vs, vs[1:]):
        for i in range(n):
            bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    if cap:
        bm.faces.new(vs[0])
        bm.faces.new(vs[-1])
    return link(name, bm, key)


def revolve(name, profile, key, seg=28, axis="X"):
    """profile: list of (offset along axis, radius), closed loop -> torus-like solid."""
    bm = bmesh.new()
    vs = []
    for s in range(seg):
        a = 2 * math.pi * s / seg
        c, sn = math.cos(a), math.sin(a)
        vs.append([bm.verts.new((o, r * c, r * sn) if axis == "X" else (r * c, r * sn, o)) for o, r in profile])
    n = len(profile)
    for s in range(seg):
        a, b = vs[s], vs[(s + 1) % seg]
        for i in range(n):
            bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    return link(name, bm, key)


def tube(name, pts, radii, key, seg=8, cap=True):
    """Round tube through pts; radii is a number or a list."""
    pts = [Vector(p) for p in pts]
    if not hasattr(radii, "__len__"):
        radii = [radii] * len(pts)
    rings, up = [], None
    for i, p in enumerate(pts):
        d = (pts[min(i + 1, len(pts) - 1)] - pts[max(i - 1, 0)]).normalized()
        if up is None:
            up = d.orthogonal().normalized()
        up = (up - d * up.dot(d)).normalized()
        side = d.cross(up)
        rings.append([p + (up * math.cos(t) + side * math.sin(t)) * radii[i]
                      for t in (2 * math.pi * k / seg for k in range(seg))])
    return loft(name, rings, key, cap)


def blob(name, center, scale, key, sub=2, rot=None):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1)
    ob = link(name, bm, key)
    ob.data.transform(Matrix.Diagonal((*scale, 1)))
    return place(ob, center, rot)


def wheel(s, at, R=.34, W=.105, metal="stone"):
    """Parts of a road wheel turning around X, its face toward s (+1 or -1)."""
    ps = [revolve("tire", [(-W * .75, .215), (-W, .245), (-W, .30), (-W * .72, .332), (W * .72, .332), (W, .30), (W, .245), (W * .75, .215)], "ink:-1", 32),
          revolve("rimr", [(-W * .74, .20), (-W * .74, .222), (W * .80, .222), (W * .80, .20)], "cream", 28),
          cyl("disc", (s * .045, 0, 0), .205, .02, "cream:-1", "X", 28),
          cyl("cap", (s * .066, 0, 0), .075, .035, metal, "X", 20, .012)]
    for k in range(8):
        a = 2 * math.pi * k / 8
        ps.append(cyl("hole", (s * .056, .14 * math.cos(a), .14 * math.sin(a)), .024, .003, "ink", "X", 10))
    for k in range(22):
        a = 2 * math.pi * k / 22
        for side in (-1, 1):
            b = a + (side > 0) * math.pi / 22
            ps.append(box("lug", (side * .045, -.334 * math.sin(b), .334 * math.cos(b)), (.066, .055, .016), "ink:-1", rot=(math.degrees(b), 0, 0)))
    return [place(o, at) for o in ps]


def boolean(ob, cutter, op="DIFFERENCE", remove=True):
    m = ob.modifiers.new("bool", "BOOLEAN")
    m.object, m.operation, m.solver = cutter, op, "EXACT"
    m.material_mode = "TRANSFER"
    apply(ob)
    if remove:
        bpy.data.objects.remove(cutter)
    return ob


def copy(ob, name):
    c = ob.copy()
    c.data = ob.data.copy()
    c.name = name
    bpy.context.scene.collection.objects.link(c)
    return c


def mirror_x(ob, name):
    c = copy(ob, name)
    c.data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
    c.data.flip_normals()
    return c


def join(name, obs, origin=(0, 0, 0)):
    """Merge meshes and put the pivot at origin."""
    bm = bmesh.new()
    if any(o.vertex_groups for o in obs):
        bm.verts.layers.deform.verify()
    mats = []
    for o in obs:
        remap = []
        for m in o.data.materials:
            if m not in mats:
                mats.append(m)
            remap.append(mats.index(m))
        tmp = o.data
        start = len(bm.faces)
        bm.from_mesh(tmp)
        bm.faces.ensure_lookup_table()
        for f in bm.faces[start:]:
            f.material_index = remap[f.material_index] if remap else 0
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    for m in mats:
        me.materials.append(m)
    for o in obs:
        bpy.data.objects.remove(o)
    ob = bpy.data.objects.new(name, me)
    bpy.context.scene.collection.objects.link(ob)
    me.transform(Matrix.Translation(-Vector(origin)))
    ob.location = origin
    return ob


def empty(name, loc=(0, 0, 0), parent=None):
    e = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(e)
    e.location = loc
    if parent:
        e.parent = parent
    return e


def smooth(ob, angle=38):
    """Smooth shading with hard edges above the angle."""
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    for f in bm.faces:
        f.smooth = True
    for e in bm.edges:
        e.smooth = not (len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(angle))
    bm.to_mesh(me)
    bm.free()


def finish(ob, angle=38, weighted=True):
    """Bake swatch names into atlas UVs and collapse to the shared material."""
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-4, edges=bm.edges)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    uv = bm.loops.layers.uv.verify()
    keys = [m.name for m in me.materials]
    out = []
    for f in bm.faces:
        k = keys[f.material_index]
        target = k[1:] if k.startswith("!") else "Palette"
        if target not in out:
            out.append(target)
        name, tone = ("cream", 0) if k.startswith("!") else parse(k)
        c = ((NAMES.index(name) + .5) / len(NAMES), (BASE_TONE + tone + .5) / len(TONES))
        for l in f.loops:
            l[uv].uv = c
        f.material_index = out.index(target)
    me.materials.clear()  # also resets polygon indices, so it must precede to_mesh
    for t in out:
        me.materials.append(final_mat(t))
    bm.to_mesh(me)
    bm.free()
    smooth(ob, angle)
    if weighted:
        m = ob.modifiers.new("wn", "WEIGHTED_NORMAL")
        m.keep_sharp, m.weight = True, 80
        apply(ob)
    return ob


def final_mat(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    if name != "Palette":
        m = mat("!" + name).copy()
        m.name = name
        return m
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    t = nt.nodes.new("ShaderNodeTexImage")
    t.image = bpy.data.images.load(os.path.join(ART, "Palette.png"), check_existing=True)
    t.interpolation = "Closest"
    b = nt.nodes["Principled BSDF"]
    b.inputs["Roughness"].default_value = 0.75
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
    return m


def tris(obs):
    return sum(len(p.vertices) - 2 for o in obs if o.type == "MESH" for p in o.data.polygons)


def export(path, armature=False):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH", "EMPTY", "ARMATURE"},
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        bake_space_transform=not armature, mesh_smooth_type="OFF", use_tspace=False,
        add_leaf_bones=False, bake_anim=False)
    n = tris(bpy.data.objects)
    print(f"EXPORTED {os.path.basename(path)} tris={n}")


def render_preview(path, views, res=(900, 600), hide=()):
    """views: list of (camera position, target, lens). Tiles them side by side."""
    sc = bpy.context.scene
    for o in list(bpy.data.objects):
        o.hide_render = o.name in hide
    sc.render.engine = "BLENDER_EEVEE_NEXT"
    sc.eevee.taa_render_samples = 16
    sc.render.resolution_x, sc.render.resolution_y = res
    sc.view_settings.view_transform = "Standard"
    w = bpy.data.worlds.new("w")
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (*srgb_lin(swatch("sage", 2)), 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    sc.world = w
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 3
    sun.rotation_euler = (math.radians(48), 0, math.radians(-35))
    sc.collection.objects.link(sun)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.clip_start = 0.02
    sc.collection.objects.link(cam)
    sc.camera = cam
    for i, (pos, tgt, lens) in enumerate(views):
        cam.location = pos
        cam.rotation_euler = (Vector(tgt) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
        cam.data.lens = lens
        sc.render.filepath = f"{path}_{i}.png"
        bpy.ops.render.render(write_still=True)


def arg(name, default=None):
    a = sys.argv
    return a[a.index(name) + 1] if name in a else default
