"""Shared helpers for the Blender build scripts.

Every colour is a swatch of the "Lost Century" palette by SurrealEmber: https://lospec.com/palette-list/lost-century
finish() paints it on the vertices, with light and shade along that swatch's own tones, and lays the shared texture
sheet (textures.py) over it. So one material and two textures dress every solid model.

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
# Tiles of the shared texture sheet, in order (see textures.py).
SURFACES = "flat paint metal wood fabric leather rubber plaster leaves bark rock concrete skin ceramic knit ground".split()


def hex_rgb(h):
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], dtype=float)


DARK = hex_rgb("4b3d44") * 0.55
LIGHT = hex_rgb("d2c9a5") * 0.55 + 255 * 0.45


def swatch(name, tone=0):
    """sRGB 0-255 of a swatch. tone is -3..4 relative to the base colour."""
    f = TONES[BASE_TONE + tone]
    c = hex_rgb(PALETTE[NAMES.index(name)][1])
    return c + ((DARK if f < 0 else LIGHT) - c) * abs(f)


def shade_of(name, tone):
    """Like swatch(), for tones in between."""
    f = float(np.interp(tone, np.arange(-3, 5), TONES))
    c = hex_rgb(PALETTE[NAMES.index(name)][1])
    return c + ((DARK if f < 0 else LIGHT) - c) * abs(f)


def write_png(path, rgb):
    """rgb: HxWx3 or HxWx4 uint8, first row = top."""
    os.makedirs(os.path.dirname(path), exist_ok=True)
    h, w, n = rgb.shape
    row = rgb.reshape(h, w * n)
    row = np.concatenate([row[:, :n], row[:, n:] - row[:, :-n]], axis=1)  # each pixel less the one before it packs better
    raw = np.concatenate([np.ones((h, 1), np.uint8), row], axis=1).tobytes()

    def chunk(t, d):
        return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d))
    with open(path, "wb") as f:
        f.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, {3: 2, 4: 6}[n], 0, 0, 0))
                + chunk(b"IDAT", zlib.compress(raw, 6)) + chunk(b"IEND", b""))


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


# --- materials -------------------------------------------------------------
# While modelling, each face carries a material called "name:tone" or "name:tone@surface". A colour without a surface
# gets the one its script chose with style(). finish() turns those into vertex colours and UVs on one shared "Palette"
# material. "!Accent" takes the player's colour, "!Glow" and "!Tail" shine, "!Glass" is a material of its own.
def srgb_lin(c):
    c = np.asarray(c) / 255.0
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


SPECIAL = {"!Glass": ("sage", 2), "!Accent": ("terra", 0), "!Glow": ("cream", 3), "!Tail": ("wine", -2), "!Lamp": ("rust", -1), "!LampFuel": ("rust", 0), "!Tulle": ("cream", 3)}
CLEAR = {"!Glass": "Glass", "!Tulle": "Tulle"}  # see-through things have a material of their own


def mat(key):
    m = bpy.data.materials.get(key)
    if m:
        return m
    m = bpy.data.materials.new(key)
    name, tone = SPECIAL[key.partition("@")[0]] if key.startswith("!") else parse(key)
    col = (*srgb_lin(swatch(name, tone)), 1)
    m.diffuse_color = col
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = col
    b.inputs["Roughness"].default_value = 0.75
    if key in CLEAR:
        b.inputs["Alpha"].default_value = a = .25 if key == "!Glass" else .5
        m.diffuse_color = (*col[:3], a)
        m.surface_render_method = "BLENDED"
    return m


def parse(key):
    n, _, t = key.partition("@")[0].partition(":")
    return n, int(t or 0)


# Size of one texture tile in metres.
TILE = dict(flat=2, paint=1.7, metal=.6, wood=.8, fabric=.45, leather=.24, rubber=.7, plaster=2.4, leaves=1.25, bark=1.0,
            rock=1.9, concrete=1.6, skin=.4, ceramic=1, knit=.34, ground=2)
STYLE = dict(low=None, high=None, reach=.4, shade=1.0, dirt=.5, surfaces={})


# How easily a surface shows wear along its edges, and how much dirt stays on it.
WEARS = dict(paint=1, metal=.8, wood=.75, leather=.7, plaster=.7, rubber=.35, rock=.6, concrete=.6, ceramic=.2)
SOILS = dict(paint=1, metal=1, wood=.8, plaster=.9, rubber=1, concrete=.6, fabric=.5, leather=.4, rock=.5, flat=.15, ceramic=.25)


def style(low=None, high=None, reach=.4, shade=1.0, dirt=.5, **surfaces):
    """low, high: heights between which things get lighter, else each object's own. reach: how far away something still
    darkens a corner. shade: strength of that. dirt: how much has settled
    low down and in the corners. Then the surface of each colour: style(rust="paint")."""
    STYLE.update(low=low, high=high, reach=reach, shade=shade, dirt=dirt, surfaces=surfaces)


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
# The truck, the buildings and what people carry are seen from close by, so their scripts ask for rounder shapes with
# finer(). The world with its hundreds of trees does not.
FINE = dict(on=False)


def finer():
    FINE["on"] = True


def rounder(seg, r):
    """More sides for things that are meant to be round. Few sides are a shape of their own: a nut, a lozenge."""
    return int(round(seg * .8)) * 2 if FINE["on"] and seg >= 12 and r >= .012 else seg


def curve(pts, radii, steps=4):
    """A smooth way through a few points (Catmull-Rom, without overshooting in tight corners)."""
    P = [Vector(p) for p in pts]
    P = [P[0] * 2 - P[1]] + P + [P[-1] * 2 - P[-2]]
    out, r = [], []
    for i in range(1, len(P) - 2):
        a, b, c, d = P[i - 1:i + 3]
        k = [max((q - p).length, 1e-6) ** .5 for p, q in ((a, b), (b, c), (c, d))]
        m1 = (b - a) / k[0] - (c - a) / (k[0] + k[1]) + (c - b) / k[1]
        m2 = (c - b) / k[1] - (d - b) / (k[1] + k[2]) + (d - c) / k[2]
        for s in range(steps):
            t = s / steps
            out.append(b * (2 * t ** 3 - 3 * t * t + 1) + m1 * k[1] * (t ** 3 - 2 * t * t + t) + c * (3 * t * t - 2 * t ** 3) + m2 * k[1] * (t ** 3 - t * t))
            r.append(radii[i - 1] + (radii[i] - radii[i - 1]) * t)
    return out + [P[-2]], r + [radii[-1]]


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
    """Bakes the modifiers. In a scene of its own: updating the real one takes longer with everything already in it."""
    work = bpy.data.scenes.get("Work") or bpy.data.scenes.new("Work")
    work.collection.objects.link(ob)
    layer = work.view_layers[0]
    layer.update()
    dg = layer.depsgraph
    me = bpy.data.meshes.new_from_object(ob.evaluated_get(dg), preserve_all_data_layers=True, depsgraph=dg)
    old = ob.data
    ob.modifiers.clear()
    ob.data = me
    me.name = ob.name
    bpy.data.meshes.remove(old)
    work.collection.objects.unlink(ob)
    return ob


def box(name, center, size, key, bev=None, seg=2, rot=None, taper=None):
    """taper=(x,y) scales the top face. Edges are always a little round unless bev is 0 or the box is thin.
    seg=-1: one plain chamfer even with finer(), for things that come by the hundred."""
    if bev is None:
        bev, seg = (min(.014, min(size) * .16) if min(size) >= .035 else 0), 1
    if seg < 0:
        seg = 1
    elif FINE["on"] and bev:
        seg = seg + 2 if seg > 1 else 2 if bev >= .006 else 1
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
    seg = rounder(seg, r)
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=seg, radius1=r, radius2=r if r2 is None else r2, depth=depth)
    ob = link(name, bm, key)
    if bev:
        bevel(ob, bev, 3 if FINE["on"] else 2, 50)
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
    seg = rounder(seg, .1)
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


def tube(name, pts, radii, key, seg=8, cap=True, bend=True):
    """Round tube through pts; radii is a number or a list. bend: with finer() a few points become a smooth curve."""
    pts = [Vector(p) for p in pts]
    if not hasattr(radii, "__len__"):
        radii = [radii] * len(pts)
    if FINE["on"]:
        if bend and 3 <= len(pts) <= 12:
            pts, radii = curve(pts, radii)
        if max(radii) >= .005:
            seg = {5: 6, 6: 8, 8: 12, 10: 16}.get(seg, seg)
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
    if FINE["on"] and (sub == 2 and min(scale) > .02 or sub == 1 and min(scale) > .012):
        sub += 1
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=sub, radius=1)
    ob = link(name, bm, key)
    ob.data.transform(Matrix.Diagonal((*scale, 1)))
    return place(ob, center, rot)


def bolt(at, r, key="stone@metal", axis="Z", face=1):
    """A hexagonal head on its washer. face: which way along the axis it looks."""
    d = Vector((axis == "X", axis == "Y", axis == "Z")) * face
    at = Vector(at)
    return [cyl("washer", at + d * r * .10, r * 1.45, r * .22, key, axis, 10), cyl("head", at + d * r * .50, r, r * .75, key, axis, 6)]


def rivets(a, b, n, r, key, squash=(1, 1, 1)):
    """A row of round heads from a to b."""
    a, b = Vector(a), Vector(b)
    return [blob("rivet", a + (b - a) * (i / max(1, n - 1)), [r * k for k in squash], key, 1) for i in range(n)]


def masonry(face, u0, u1, z0, z1, keys, rng, out=1, course=.27, long=.52, holes=(), deep=.07, axis="Y", gap=.018):
    """A wall of stones in courses, set in front of a plain one. The wall lies at y = face (axis Y) or x = face (axis X)
    and looks toward out. holes: (u0, u1, z0, z1) left open."""
    stones, z = [], z0
    while z < z1 - .05:
        h = min(course * rng.uniform(.75, 1.25), z1 - z)
        if z1 - z - h < course * .45:
            h = z1 - z
        u = u0 - rng.uniform(0, long * .6)
        while u < u1:
            w = long * rng.uniform(.55, 1.45)
            spans = [(max(u, u0), min(u + w, u1))]
            for a, b, c, d in holes:
                if z + h > c + .02 and z < d - .02:
                    spans = [q for s, e in spans for q in ((s, min(e, a)), (max(s, b), e))]
            for s, e in spans:
                if e - s < .07:
                    continue
                t = deep * rng.uniform(.75, 1.25)
                at, size = ((s + e) / 2, face + out * (t / 2 - .02), z + h / 2), (e - s - gap, t, h - gap)
                if axis == "X":
                    at, size = (at[1], at[0], at[2]), (size[1], size[0], size[2])
                stones.append(box("stone", at, size, keys[rng.randrange(len(keys))], .022, -1, rot=(rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-.8, .8))))
            u += w
        z += h
    return stones


def roof_tiles(x0, x1, eaves, ridge, keys, rng, wide=.235, long=.40):
    """Rows of hollow clay tiles from the eaves to the ridge, both (y, z). Every other column lies open side up below."""
    a, b = Vector((0, *eaves)), Vector((0, *ridge))
    along = (b - a).normalized()
    up = Vector((1, 0, 0)).cross(along)
    up = up if up.z > 0 else -up
    cols, rows = round((x1 - x0) / wide), math.ceil((b - a).length / long)
    wide, step = (x1 - x0) / cols, (b - a).length / rows
    meshes = {k: bmesh.new() for k in keys}
    arc = np.linspace(0, math.pi, 7)
    for c in range(cols):
        for r in range(rows):
            bm = meshes[keys[rng.randrange(len(keys))]]
            foot = Vector((x0 + (c + .5) * wide + rng.uniform(-.006, .006), 0, 0)) + a + along * (r * step - .05 + rng.uniform(-.012, .012)) + up * .05
            rings = []
            for t, rad, lift in ((0, .60, .035), (0, .50, .030), (0, .60, .035), (step + .07, .50, .0)):
                rings.append([foot + along * t + up * (lift + math.sin(q) * wide * rad * .82) + Vector((-math.cos(q) * wide * rad, 0, 0)) for q in arc])
            lip, inner, top, end = [[bm.verts.new(p) for p in ring] for ring in rings]
            for p, q in ((inner, lip), (top, end)):
                for i in range(len(arc) - 1):
                    f = bm.faces.new((p[i], p[i + 1], q[i + 1], q[i]))
                    f.normal_update()
                    want = -along if q is lip else (f.calc_center_median() - foot - along * (step / 2)).normalized()
                    if f.normal.dot(want) < 0:
                        f.normal_flip()
    out = []
    for k, bm in meshes.items():
        me = bpy.data.meshes.new("tiles")
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new("tiles", me)
        bpy.context.scene.collection.objects.link(ob)
        out.append(paint(ob, k))
    return out


WHEEL_R, WHEEL_W = .44, .12  # radius and half the width of the truck's wheels


def wheel(s, at, metal="stone"):
    """Parts of a road wheel turning around X, its face toward s (+1 or -1)."""
    R, W = .34, .105  # drawn at this size, then scaled
    half = [(.073, .212), (.086, .218), (.098, .236), (.103, .243), (.101, .249), (.105, .268), (.104, .290), (.098, .308), (.092, .311), (.088, .320), (.074, .331),
            (.043, .3335), (.041, .322), (.032, .322), (.030, .3345)]  # bulging side with two raised lines, shoulder, one groove
    ps = [revolve("tire", [(-x, r) for x, r in half] + [(-.006, .335), (-.004, .325), (.004, .325), (.006, .335)] + half[::-1], "ink:-1", 28),
          revolve("rimr", [(-W * .74, .204), (-W * .74, .222), (s * .083, .222), (s * .083, .204)] if s > 0 else [(-.083, .204), (-.083, .222), (W * .74, .222), (W * .74, .204)], "cream", 28),
          revolve("dish", [(s * x, r) for x, r in ((.083, .224), (.089, .219), (.087, .210), (.074, .203), (.050, .197), (.034, .184), (.030, .166), (.034, .140), (.046, .122), (.052, .108), (.052, .070),
                                                  (.040, .070), (.040, .104), (.030, .122), (.020, .140), (.018, .190), (.060, .210))], "cream:-1", 30),
          cyl("hubd", (s * .054, 0, 0), .078, .022, "cream", "X", 24, .005), cyl("cap", (s * .072, 0, 0), .046, .034, metal, "X", 20, .010), blob("dome", (s * .088, 0, 0), (.010, .032, .032), metal, 2),
          tube("valve", [(s * .046, 0, .182), (s * .070, 0, .178), (s * .080, 0, .170)], .005, metal, 6)]
    for k in range(8):
        a = 2 * math.pi * k / 8
        ps.append(cyl("hole", (s * .0315, .153 * math.cos(a), .153 * math.sin(a)), .021, .006, "ink", "X", 14))
        ps.append(revolve("holer", [(s * .030, .021), (s * .037, .022), (s * .036, .027), (s * .029, .028)], "cream", 14))
        place(ps[-1], (0, .153 * math.cos(a), .153 * math.sin(a)))
        a += math.pi / 8
        ps.append(cyl("nut", (s * .060, .092 * math.cos(a), .092 * math.sin(a)), .0105, .018, metal, "X", 6))
    for k in range(30):
        a = 2 * math.pi * k / 30
        for side in (-1, 1):
            b = a + (side > 0) * math.pi / 30
            ps.append(box("lug", (side * .069, -.331 * math.sin(b), .331 * math.cos(b)), (.050, .044, .020), "ink:-1", 0, rot=(math.degrees(b), 0, 0)))
            ps.append(box("lug2", (side * .100, -.308 * math.sin(b), .308 * math.cos(b)), (.012, .034, .034), "ink:-1", 0, rot=(math.degrees(b), side * -25, 0)))
    for o in ps:
        o.data.transform(Matrix.Diagonal((WHEEL_W / W, WHEEL_R / R, WHEEL_R / R, 1)))
    return [place(o, at) for o in ps]


# --- every place has these two -----------------------------------------------
def notice_board(solid, detail, n, x, y):
    """Board with the prices in chalk above and three slips of paper below; it faces the road. n is the number of the place.
    The game writes on it (Board.cs), at the empties. Returns the papers, separate because they come and go."""
    W, H0, H1, H2, H3 = 1.76, .78, 1.32, 1.46, 2.16
    for s in (-1, 1):
        solid.append(box("npost", (x + s * (W / 2 + .07), y, 1.24), (.13, .13, 2.48), "umber@wood", .015, 1))
        solid.append(box("nfoot", (x + s * (W / 2 + .07), y, .09), (.24, .24, .18), "taupe@rock", .03, 1))
        for z in (H0, (H1 + H2) / 2, H3 + .075):
            detail += bolt((x + s * (W / 2 + .07), y - .066, z), .013, "stone@metal", "Y", -1)
        detail.append(box("nbrace", (x + s * (W / 2 + .07), y - .17, 2.33), (.06, .05, .34), "umber@wood", .008, 1, rot=(42, 0, 0)))
        for k in range(9):  # laths of the little roof
            detail.append(box("nlath", (x + (k - 4) * (W + .60) / 9, y + s * .165, 2.645), ((W + .60) / 9 - .012, .385, .022), ("rust@paint", "rust:-1@paint", "rust:1@paint")[(k * 2 + s) % 3], .005, -1, rot=(-s * 35, 0, 0)))
    solid.append(box("nback", (x, y + .02, (H0 + H3) / 2), (W + .04, .06, H3 - H0 + .10), "ochre:-1@wood", .01, 1))
    solid.append(prism("nroof", [(y - .34, 2.46), (y + .30, 2.46), (y + .30, 2.52), (y, 2.74), (y - .34, 2.52)], x - W / 2 - .30, x + W / 2 + .30, "rust:-1@paint"))
    detail.append(box("chalk", (x, y - .015, (H2 + H3) / 2), (W, .02, H3 - H2), "ink:-1@flat"))
    detail.append(box("cork", (x, y - .015, (H0 + H1) / 2), (W, .02, H1 - H0), "sand:-1@fabric"))
    for z, h in ((H0 - .025, .05), ((H1 + H2) / 2, H2 - H1), (H3 + .075, .15)):
        detail.append(box("nrail", (x, y - .03, z), (W + .02, .05, h), "ochre@wood", .008, 1))
    detail.append(sign_text("FİYATLAR", (x, y - .062, H3 + .070), .125, "cream:3@paint"))
    detail.append(sign_text("İLANLAR", (x, y - .062, (H1 + H2) / 2 - .005), .105, "cream:3@paint"))
    detail.append(box("nledge", (x, y - .055, H2 + .008), (W, .07, .016), "ochre:1@wood"))
    for k, key in ((.52, "cream:4@flat"), (.60, "rust:2@flat")):
        detail.append(cyl("stick", (x + k, y - .06, H2 + .024), .008, .06, key, "X", 8))
    empty(f"Board_{n}", (x, y - .026, H3 - .035))
    papers = []
    for k in range(3):
        px, pz = x + (k - 1) * .57, (H0 + H1) / 2 - .005
        papers.append(finish(join(f"Slip_{n}_{k}", [box("paper", (px, y - .029, pz), (.50, .006, .44), "cream:3@flat", 0, rot=(0, (1.2, -.9, .7)[k], 0)),
                                                    cyl("pin", (px, y - .040, pz + .185), .014, .018, "rust@paint", "Y", 10, .004)]), 34))
        empty(f"Job_{n}_{k}", (px, y - .034, pz))
    return papers


def fountain_stones(x, y, rng, key="stone"):
    """Cut stones around the arch of a wall fountain whose front lies at y."""
    out = []
    for i in range(11):
        q = math.pi * (i + .5) / 11
        a, b = Vector((.50 * math.cos(q), 1.38 + .34 * math.sin(q))), Vector((.75 * math.cos(q), 1.55 + .42 * math.sin(q)))
        d, m = b - a, (a + b) / 2
        out.append(box("vous", (x + m.x, y - .02, m.y), (d.length - .01, .09 + .05 * (i == 5), .185 if 2 < i < 8 else .155), key + ("@rock", ":1@rock", ":-1@rock")[i % 3], .014, 1, rot=(0, -math.degrees(math.atan2(d.y, d.x)), 0)))
    for s in (-1, 1):
        for k in range(4):
            z = .62 + k * .235
            out.append(box("jambst", (x + s * .625, y - .02, z), (.235 + .012 * (k % 2), .09, .222), key + ("@rock", ":-1@rock", ":1@rock")[(k + (s > 0)) % 3], .014, 1))
    out.append(revolve("rose", [(-.004, .030), (.012, .030), (.016, .050), (.004, .060), (-.004, .060)], "gold@metal", 20, "X"))
    out[-1].data.transform(Matrix.Rotation(math.radians(-90), 4, "Z"))
    place(out[-1], (x, y - .025, 1.02))
    out += [cyl("tapst", (x, y - .13, 1.06), .012, .06, "gold@metal", "Z", 12), box("tapw", (x, y - .13, 1.092), (.085, .014, .012), "gold@metal", .005, 2)]
    for r, z in ((.055, .512), (.10, .5115), (.16, .511)):  # rings where the water falls
        out.append(place(revolve("ripple", [(-.001, r), (.002, r + .004), (-.001, r + .009)], "sage:3", 24, "Z"), (x, y - .27, z)))
    return out


def loading_place(solid, detail, n, x, y):
    """Low platform where freight waits for the truck."""
    for k in range(6):
        solid.append(box("lboard", (x, y + (k - 2.5) * .33, .135), (2.10, .30, .04), ("ochre@wood", "ochre:1@wood", "ochre:-1@wood")[k % 3], .008, 1))
    for s in (-1, 0, 1):
        solid.append(box("lbeam", (x + s * .92, y, .075), (.12, 1.96, .09), "umber@wood", .008, 1))
        for k in range(6):  # nails
            for t in (-.08, .08):
                detail.append(cyl("nail", (x + s * .92, y + (k - 2.5) * .33 + t, .156), .010, .004, "stone@metal", "Z", 8))
    for s in (-1, 1):  # painted edge
        detail.append(box("ledge", (x, y + s * .985, .135), (2.12, .03, .05), "wine@paint", .006, 1))
    for k in range(4):
        empty(f"Load_{n}_{k}", (x + (k % 2 - .5) * 1.0, y + (k // 2 - .5) * .94, .158))


# --- lettering ---------------------------------------------------------------
def sign_text(s, at, size, key, back=False):
    """Raised lettering that faces the road, or away from it."""
    ob = letters(s.replace("İ", "I"), size)
    if "İ" in s:  # the font has no dotted capital, so the dots are added by hand
        left = min(v.co.x for v in ob.data.vertices)
        end = lambda t: extent(letters(t, size))
        xs = [left + end(s[:i].replace("İ", "I") + "I") - extent(letters("I", size)) / 2 for i, c in enumerate(s) if c == "İ"]
        top = max(v.co.y for v in ob.data.vertices)
        ob = join("text", [ob] + [cyl("dot", (x, top + size * .11, 0), size * .078, .024, key, seg=16) for x in xs])
    paint(ob, key)
    place(ob, at, (90, 0, 180 if back else 0))
    return ob


def font():
    return bpy.data.fonts.get("LilitaOne") or named_font()


def named_font():
    f = bpy.data.fonts.load(os.path.join(ROOT, "Assets", "Game", "UI", "LilitaOne-Regular.ttf"))
    f.name = "LilitaOne"
    return f


def extent(ob):
    xs = [v.co.x for v in ob.data.vertices]
    bpy.data.objects.remove(ob)
    return max(xs) - min(xs)


def letters(s, size):
    c = bpy.data.curves.new("text", "FONT")
    c.body, c.font, c.size, c.extrude, c.resolution_u = s, font(), size, .012, 3
    c.align_x, c.align_y = "CENTER", "CENTER"
    o = bpy.data.objects.new("text", c)
    bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(o)
    ob = bpy.data.objects.new("text", me)
    bpy.context.scene.collection.objects.link(ob)
    return ob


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


def finish(ob, angle=38, weighted=True, normals=None):
    """Soft normals, painted vertex colours and texture coordinates, all on the shared material.
    normals(positions, normals, keys) may bend the shading of each face corner."""
    me = ob.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.dissolve_degenerate(bm, dist=1e-4, edges=bm.edges)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.to_mesh(me)
    bm.free()
    smooth(ob, angle)
    if weighted:
        m = ob.modifiers.new("wn", "WEIGHTED_NORMAL")
        m.keep_sharp, m.weight = True, 80
        apply(ob)
    if normals:
        me = ob.data
        face = np.repeat(column(me.polygons, "material_index", 1, np.int32), column(me.polygons, "loop_total", 1, np.int32))
        at = column(me.vertices, "co", 3)[column(me.loops, "vertex_index", 1, np.int32)]
        new = normals(at, column(me.corner_normals, "vector", 3), np.array([m.name for m in me.materials])[face])
        me.normals_split_custom_set(unit(new).tolist())
    dress(ob)
    return ob


def column(data, prop, width=1, kind=np.float32):
    a = np.empty(len(data) * width, kind)
    data.foreach_get(prop, a)
    return a.reshape(-1, width) if width > 1 else a


def unit(v):
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)


def islands(count, edges):
    """Number of the loose part each vertex belongs to."""
    root = list(range(count))

    def find(i):
        while root[i] != i:
            root[i] = root[root[i]]
            i = root[i]
        return i
    for a, b in edges.tolist():
        a, b = find(a), find(b)
        if a != b:
            root[a] = b
    return np.unique([find(i) for i in range(count)], return_inverse=True)[1]


def openness(co, tri, points, normals, reach):
    """Share of the sky each point sees, 0..1, looking no further than reach."""
    from mathutils.bvhtree import BVHTree
    tree = BVHTree.FromPolygons(co.tolist(), tri.tolist())
    rays = []
    for k in range(20):  # cosine-weighted hemisphere
        r, a = math.sqrt((k + .5) / 20), k * 2.399963
        rays.append((r * math.cos(a), r * math.sin(a), math.sqrt(1 - r * r)))
    side = unit(np.cross(normals, np.where(np.abs(normals[:, 2:]) < .9, [[0, 0, 1.0]], [[1.0, 0, 0]])))
    up = np.cross(normals, side)
    out = np.empty(len(points))
    for i, (p, n, s, u) in enumerate(zip(points, normals, side, up)):
        light = 0
        for a, b, c in rays:
            d = s * a + u * b + n * c
            _, hn, _, dist = tree.ray_cast(p, d, reach)
            if hn is not None:
                # inside another part: only its hidden end lies there, so do not turn it black
                light += .45 if hn.dot(d) > 0 else (dist / reach) ** 1.5
            else:
                light += 1
        out[i] = light / len(rays)
    return out


def bevels(me):
    """1 for faces that are nothing but a rounded edge: a narrow strip that bends between two far wider faces."""
    bm = bmesh.new()
    bm.from_mesh(me)
    out = np.zeros(len(bm.faces))
    for i, f in enumerate(bm.faces):
        area, sides = f.calc_area(), 0
        for e in f.edges:
            if len(e.link_faces) != 2 or not e.is_convex:
                continue
            other = e.link_faces[0] if e.link_faces[1] is f else e.link_faces[1]
            long = max(e.calc_length(), 1e-6)
            wide = area / long
            if wide < .035 and other.calc_area() / long > 2.6 * wide and e.calc_face_angle(0) > math.radians(12):
                sides += 1
        out[i] = min(1, sides * (.8 if FINE["on"] else .5 if len(f.verts) > 3 else .6))
    bm.free()
    return out


def dress(ob):
    me = ob.data
    strip = bevels(me)
    keys = [m.name for m in me.materials]
    co, vi = column(me.vertices, "co", 3).astype(float), column(me.loops, "vertex_index", 1, np.int32)
    ln = column(me.corner_normals, "vector", 3).astype(float)
    start, total = column(me.polygons, "loop_start", 1, np.int32), column(me.polygons, "loop_total", 1, np.int32)
    slot_, centre = column(me.polygons, "material_index", 1, np.int32), column(me.polygons, "center", 3)
    fn = column(me.polygons, "normal", 3)
    face = np.repeat(np.arange(len(total)), total)  # polygons keep their loops in order
    edges = column(me.edges, "vertices", 2, np.int32)
    part = islands(len(co), edges)

    # what each material says: colour, tone, surface, flags
    info = []
    for k in keys:
        special = k.startswith("!")
        base = k.partition("@")[0]
        name, tone = SPECIAL[base] if special else parse(k)
        surf = k.partition("@")[2] or STYLE["surfaces"].get(base[1:] if special else name, "flat")
        info.append((name, tone, SURFACES.index(surf), base))

    # --- light and shade in palette tones ---
    # paint worn light along rounded edges: points that stick out more than the rest of their part
    vn = column(me.vertices, "normal", 3).astype(float)
    d = unit(co[edges[:, 1]] - co[edges[:, 0]])
    bend, n = np.zeros(len(co)), np.zeros(len(co))
    for i, s in ((0, 1), (1, -1)):
        np.add.at(bend, edges[:, i], np.maximum(0, -s * np.sum(d * vn[edges[:, i]], 1)))
        np.add.at(n, edges[:, i], 1)
    bend /= np.maximum(n, 1)
    sharp = np.zeros(len(co), bool)
    sharp[edges[column(me.edges, "use_edge_sharp", 1, bool)].ravel()] = True
    usual = (np.bincount(part, bend) / np.bincount(part))[part]
    t = np.clip((bend - usual * 1.02) / np.maximum(usual * .55, .03), 0, 1) * (bend > .08) * ~sharp
    edge = (t * t * (3 - 2 * t))[vi]

    # one sample per vertex and normal direction, a little inside its face
    _, pick, back = np.unique(np.column_stack([vi, np.round(ln * 8).astype(int)]), axis=0, return_index=True, return_inverse=True)
    back = back.ravel()
    inside = co[vi] + (centre[face] - co[vi]) * .06 + ln * .004
    tri = []
    for a, n in zip(start, total):
        tri += [(vi[a], vi[a + k], vi[a + k + 1]) for k in range(1, n - 1)]
    sky = openness(co, np.array(tri), inside[pick], unit(ln[pick]), STYLE["reach"])[back]

    z = co[vi][:, 2] + ob.location.z
    lo = z.min() if STYLE["low"] is None else STYLE["low"]
    hi = z.max() if STYLE["high"] is None else STYLE["high"]
    h = np.clip((z - lo) / max(hi - lo, 1e-3), 0, 1)
    light = -.62 + 1.0 * h ** .8 - (1 - sky) * 2.1 * STYLE["shade"] + .85 * edge

    worn = np.clip(strip[face] + .8 * edge, 0, 1)
    dirty = np.clip(STYLE["dirt"] * (1.0 * np.clip(1 - h * 2.6, 0, 1) ** 1.4 + 1.3 * np.clip(.80 - sky, 0, 1) + .12), 0, 1) * np.clip(1.15 + ln[:, 2] * .3, 0, 1)
    use = np.zeros((len(vi), 2))
    rgba = np.zeros((len(vi), 4))
    uv = np.zeros((len(vi), 2))
    frames = part_frames(co, part)
    # from the middle of each part: small numbers survive being stored in half the bits
    centres = np.column_stack([np.bincount(part, co[:, k]) for k in range(3)]) / np.bincount(part)[:, None]
    rel, nrm = np.einsum("ij,ikj->ik", co[vi] - centres[part[vi]], frames[part[vi]]), np.einsum("ij,ikj->ik", fn[face], frames[part[vi]])
    axis = np.argmax(np.abs(nrm) * [.98, 1, 1], 1)
    flip = np.sign(nrm[np.arange(len(axis)), axis])
    # looking along the part's short sides the grain runs along its long one
    u = np.where(axis == 0, rel[:, 1], rel[:, 0])
    v = np.where(axis == 2, rel[:, 1], rel[:, 2])
    u = u * np.where(axis == 1, -flip, flip)
    for m, (name, tone, surf, base) in enumerate(info):
        w = slot_[face] == m
        if base == "!Accent":
            rgba[w, :3] = np.clip(127.5 * (1 + .24 * light[w, None]), 30, 250)
        else:
            f = np.interp(np.clip(tone + light[w], -3, 4), np.arange(-3, 5), TONES)[:, None]
            c = hex_rgb(PALETTE[NAMES.index(name)][1])
            rgba[w, :3] = c + (np.where(f < 0, DARK, LIGHT) - c) * np.abs(f)
        rgba[w, 3] = surf + 16 * (base == "!Accent") + 32 * (base in ("!Glow", "!Tail", "!Lamp", "!LampFuel"))
        shines = base in ("!Glow", "!Tail", "!Lamp", "!LampFuel") or base in CLEAR
        use[w] = np.column_stack([worn[w] * WEARS.get(SURFACES[surf], 0), dirty[w] * SOILS.get(SURFACES[surf], 0)]) * (not shines)
        shift = part[vi[w]] * .37  # neighbours do not show the same spot
        uv[w] = np.column_stack([u[w] / TILE[SURFACES[surf]] + shift % 1, v[w] / TILE[SURFACES[surf]] + shift * 1.7 % 1])

    for a in list(me.color_attributes):
        me.color_attributes.remove(a)
    layer = me.color_attributes.new("Color", "BYTE_COLOR", "CORNER")
    layer.data.foreach_set("color_srgb", (rgba / 255).astype(np.float32).ravel())
    if not me.uv_layers:
        me.uv_layers.new(name="UVMap")
    me.uv_layers[0].data.foreach_set("uv", uv.astype(np.float32).ravel())
    # second coordinates: how worn and how dirty each spot is, for Stylized.hlsl
    (me.uv_layers.get("Use") or me.uv_layers.new(name="Use", do_init=False)).data.foreach_set("uv", use.astype(np.float32).ravel())
    me.uv_layers.active_index = 0

    out = []
    for *_, base in info:
        target = CLEAR.get(base, "Palette")
        if target not in out:
            out.append(target)
    index = np.array([out.index(CLEAR.get(i[3], "Palette")) for i in info], np.int32)[slot_]
    me.materials.clear()
    for t in out:
        me.materials.append(final_mat(t))
    me.polygons.foreach_set("material_index", index)
    me.update()


def part_frames(co, part):
    """For each loose part three directions, the longest first, so that wood grain and brushed metal run along it."""
    out = []
    order = np.argsort(part, kind="stable")
    for idx in np.split(order, np.cumsum(np.bincount(part))[:-1]):
        p = co[idx] - co[idx].mean(0)
        size = np.ptp(p, axis=0)
        a = np.eye(3)[int(np.argmax(size))]
        if len(p) > 3:
            val, vec = np.linalg.eigh(p.T @ p)
            if val[2] > val[1] * 2.2 and np.abs(vec[:, 2]).max() < .985:  # long and lying askew
                a = vec[:, 2] * np.sign(vec[np.argmax(np.abs(vec[:, 2])), 2])
        c = np.eye(3)[2] if abs(a[2]) < .8 else np.eye(3)[1]
        b = unit(np.cross(c, a))
        out.append((a, b, np.cross(a, b)))
    return np.array(out)


def final_mat(name):
    m = bpy.data.materials.get(name)
    if m:
        return m
    if name in CLEAR.values():
        m = mat("!" + name).copy()
        m.name = name
        return m
    # Blender only shows the painted colours, with a stand-in for the player's
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    nt = m.node_tree
    c = nt.nodes.new("ShaderNodeVertexColor")
    c.layer_name = "Color"
    accent = nt.nodes.new("ShaderNodeMath")  # surface numbers end at 15, so 16..31 marks the player's parts
    accent.operation, accent.inputs[1].default_value, accent.inputs[2].default_value = "COMPARE", 23.5 / 255, 7.6 / 255
    mix = nt.nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    tint = nt.nodes.new("ShaderNodeMix")
    tint.data_type, tint.blend_type = "RGBA", "MULTIPLY"
    tint.inputs[0].default_value = 1
    tint.inputs[7].default_value = (*(srgb_lin(swatch("rust")) * 4.6), 1)
    b = nt.nodes["Principled BSDF"]
    b.inputs["Roughness"].default_value = 0.75
    nt.links.new(c.outputs["Alpha"], accent.inputs[0])
    nt.links.new(c.outputs["Color"], tint.inputs[6])
    nt.links.new(accent.outputs[0], mix.inputs[0])
    nt.links.new(c.outputs["Color"], mix.inputs[6])
    nt.links.new(tint.outputs[2], mix.inputs[7])
    nt.links.new(mix.outputs[2], b.inputs["Base Color"])
    return m


def tris(obs):
    return sum(len(p.vertices) - 2 for o in obs if o.type == "MESH" for p in o.data.polygons)


def export(path, armature=False):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH", "EMPTY", "ARMATURE"},
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        bake_space_transform=not armature, mesh_smooth_type="OFF", use_tspace=False, colors_type="SRGB",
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
