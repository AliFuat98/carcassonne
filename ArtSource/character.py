"""Rigged friend. Run: blender -b -P ArtSource/character.py -- [--preview path]"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
SKIN, PANTS, BOOT = "terra:2", "teal:-1", "umber"
V = Vector
D = V((math.cos(math.radians(50)), 0, -math.sin(math.radians(50))))  # left arm direction (A-pose)
N = V((D.z, 0, -D.x))      # palm normal, faces the body
T = V((0, -1, 0))          # thumb side, faces forward
S = V((.178, .005, 1.345))
E_, W_ = S + D * .28, S + D * .53
HIP, KNEE, ANK = V((.095, 0, .92)), V((.100, -.004, .50)), V((.105, .004, .09))

BONES = [("Hips", None, (0, 0, .92), (0, 0, 1.04)), ("Spine", "Hips", (0, 0, 1.04), (0, 0, 1.20)),
         ("Chest", "Spine", (0, 0, 1.20), (0, 0, 1.40)), ("Neck", "Chest", (0, 0, 1.40), (0, 0, 1.47)),
         ("Head", "Neck", (0, 0, 1.47), (0, 0, 1.73))]
for s, x in (("L", 1), ("R", -1)):
    f = lambda v: (v[0] * x, v[1], v[2])
    BONES += [("UpperArm_" + s, "Chest", f(S), f(E_)), ("LowerArm_" + s, "UpperArm_" + s, f(E_), f(W_)),
              ("Hand_" + s, "LowerArm_" + s, f(W_), f(W_ + D * .14)),
              ("Thigh_" + s, "Hips", f(HIP), f(KNEE)), ("Shin_" + s, "Thigh_" + s, f(KNEE), f(ANK)),
              ("Foot_" + s, "Shin_" + s, f(ANK), f((.11, -.15, .04)))]
GROUPS = [b[0] for b in BONES]


def skin(ob, fn):
    """fn(co) -> {bone: weight}"""
    for g in GROUPS:
        ob.vertex_groups.new(name=g)
    for v in ob.data.vertices:
        w = fn(v.co) if callable(fn) else {fn: 1}
        for b, x in w.items():
            if x > 0:
                ob.vertex_groups[b].add([v.index], x, "REPLACE")
    return ob


def ramp(a, b, x):
    t = max(0, min(1, (x - a) / (b - a)))
    return t * t * (3 - 2 * t)


def torso_w(co):
    a, b = ramp(.96, 1.10, co.z), ramp(1.14, 1.28, co.z)
    return {"Hips": 1 - a, "Spine": a * (1 - b), "Chest": a * b}


def ring(z, rx, ry, cy=0, n=20, p=2.5):
    out = []
    for k in range(n):
        a = 2 * math.pi * k / n
        c, s = math.cos(a), math.sin(a)
        out.append((rx * math.copysign(abs(c) ** (2 / p), c), cy + ry * math.copysign(abs(s) ** (2 / p), s), z))
    return out


body = []
pel = loft("pelvis", [ring(.825, .10, .07), ring(.84, .145, .10), ring(.92, .165, .112), ring(1.00, .160, .108)], PANTS)
body.append(skin(pel, torso_w))
shirt = loft("shirt", [ring(.965, .155, .105), ring(.955, .172, .122), ring(.985, .174, .124), ring(1.04, .165, .118), ring(1.12, .163, .116, .002),
                       ring(1.20, .172, .121, .003), ring(1.28, .182, .122, .005), ring(1.34, .176, .112, .008),
                       ring(1.385, .135, .090, .008), ring(1.41, .085, .072, .005), ring(1.415, .070, .060, .005)], "!Accent")
body.append(skin(shirt, torso_w))
body.append(skin(loft("hem", [ring(.950, .168, .118), ring(.950, .178, .128), ring(.988, .179, .129), ring(.988, .168, .118)], "plum"), torso_w))
body.append(skin(box("zip", (0, -.117, 1.17), (.018, .022, .36), "cream", .004, 1), torso_w))
body.append(skin(box("pocket", (.085, -.116, 1.23), (.075, .022, .075), "!Accent", .008, 1, rot=(0, 0, 14)), torso_w))
body.append(skin(box("flap", (.085, -.123, 1.262), (.080, .020, .022), "plum", .005, 1, rot=(0, 0, 14)), torso_w))
col = tube("collar", [(.082 * math.cos(a), .005 + .072 * math.sin(a), 1.415 + .012 * math.sin(a)) for a in np.linspace(-1.25, math.pi + 1.25, 16)], .021, "plum", 8)
body.append(skin(col, "Chest"))
body.append(skin(tube("neck", [(0, .008, 1.36), (0, .006, 1.44), (0, 0, 1.51)], [.055, .050, .050], SKIN, 12), lambda c: {"Chest": 1 - ramp(1.38, 1.44, c.z), "Neck": ramp(1.38, 1.44, c.z)}))


def arm_w(co):
    t = ramp(.21, .35, (co - S).dot(D))
    return {"UpperArm_L": 1 - t, "LowerArm_L": t}


def leg_w(co):
    h, k = ramp(.98, .86, co.z), ramp(.58, .42, co.z)
    return {"Hips": 1 - h, "Thigh_L": h * (1 - k), "Shin_L": h * k}


L = []
st = [(-.055, .030), (-.035, .056), (0, .068), (.06, .067), (.13, .062), (.19, .058), (.235, .055), (.265, .054), (.295, .053), (.33, .052), (.39, .051), (.46, .048), (.505, .047)]
L.append(skin(tube("sleeve", [S + D * a for a, _ in st], [r for _, r in st], "!Accent", 12), arm_w))
L.append(skin(tube("cuff", [S + D * a for a in (.488, .492, .518, .522)], [.045, .052, .052, .036], "plum", 12), "LowerArm_L"))
L.append(skin(tube("wrist", [W_ - D * .03, W_ + D * .02], .030, SKIN, 10), lambda c: {"LowerArm_L": .5, "Hand_L": .5}))
palm = loft("palm", [[W_ + D * a + T * (.5 * w * math.cos(q)) + N * (.5 * h * math.sin(q) + o) for q in (2 * math.pi * k / 12 for k in range(12))]
                     for a, w, h, o in ((-.005, .040, .036, 0), (.015, .068, .042, 0), (.05, .086, .042, 0), (.085, .088, .036, 0), (.10, .080, .026, .001))], SKIN)
hand = [palm]
for i, (ln, r) in enumerate(((.95, .0108), (1.05, .0112), (1.0, .0108), (.82, .0098))):
    p, pts = W_ + D * .088 + T * (.031 - i * .0205), []
    pts.append(p)
    for a, l in ((14, .036), (52, .029), (92, .022)):
        a = math.radians(a)
        p = p + (D * math.cos(a) + N * math.sin(a)) * l * ln
        pts.append(p)
    tip = pts[-1] + (N * .8 - D * .5).normalized() * .006
    hand.append(tube("f", pts + [tip], [r, r, r * .96, r * .85, r * .45], SKIN, 8))
c0 = W_ + D * .020 + T * .018 + N * .002
c1, c2, c3 = c0 + T * .038 + D * .022 + N * .006, c0 + T * .044 + D * .048 + N * .022, c0 + T * .028 + D * .066 + N * .044
bez = [c0 * (1 - t) ** 3 + c1 * 3 * t * (1 - t) ** 2 + c2 * 3 * t * t * (1 - t) + c3 * t ** 3 for t in np.linspace(0, 1, 7)]
hand.append(tube("thumb", bez, [.016, .0155, .0145, .0135, .0125, .0105, .006], SKIN, 10))
for o in hand:
    L.append(skin(o, "Hand_L"))

st = [(-.03, .070), (.02, .088), (.10, .087), (.20, .080), (.30, .073), (.36, .069), (.42, .067), (.48, .066), (.55, .066), (.66, .064), (.74, .062)]
pt = [HIP.lerp(KNEE, a / .42) if a <= .42 else KNEE.lerp(ANK, (a - .42) / .41) for a, _ in st]
L.append(skin(tube("leg", pt, [r for _, r in st], PANTS, 14), leg_w))
L.append(skin(tube("roll", [KNEE.lerp(ANK, t) for t in (.72, .74, .86, .88)], [.062, .070, .070, .056], "teal:1", 14), "Shin_L"))
foot = lambda c: {"Shin_L": ramp(.10, .17, c.z), "Foot_L": 1 - ramp(.10, .17, c.z)}
L.append(skin(tube("boot", [(.105, .006, .05), (.105, .006, .10), (.105, .004, .16), (.104, .003, .185)], [.052, .053, .052, .054], BOOT, 14), foot))


def oval(y, rx, z0, z1, n=14):
    return [(.107 + rx * math.cos(2 * math.pi * k / n), y, (z0 + z1) / 2 + (z1 - z0) / 2 * math.sin(2 * math.pi * k / n)) for k in range(n)]


L.append(skin(loft("shoe", [oval(.075, .030, .03, .07), oval(.062, .048, .022, .10), oval(.0, .054, .02, .125), oval(-.07, .054, .02, .10), oval(-.13, .053, .02, .078), oval(-.170, .042, .022, .062), oval(-.188, .018, .03, .048)], BOOT), "Foot_L"))
sole = [(.107 + x, y) for x, y in ((-.035, .080), (.035, .080), (.056, .04), (.058, -.10), (.045, -.175), (.015, -.198), (-.020, -.198), (-.046, -.175), (-.058, -.10), (-.054, .04))]
L.append(skin(loft("sole", [[(x, y, 0) for x, y in sole], [(x, y, .030) for x, y in sole]], "cream:-1"), "Foot_L"))
for k in range(3):
    y = -.045 - k * .032
    L.append(skin(tube("lace", [(.075, y, .098 - k * .010), (.107, y, .112 - k * .012), (.139, y, .098 - k * .010)], .005, "cream", 5), "Foot_L"))

for o in L:
    r = o.copy()
    r.data = o.data.copy()
    bpy.context.scene.collection.objects.link(r)
    r.data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
    r.data.flip_normals()
    for g in r.vertex_groups:  # same indices, swapped sides
        g.name = "tmp" + g.name
    for g in r.vertex_groups:
        n = g.name[3:]
        g.name = n[:-1] + {"L": "R", "R": "L"}[n[-1]] if n[-2] == "_" else n
    # join() keeps raw indices, so rewrite weights into canonical order
    w = [[(r.vertex_groups[g.group].name, g.weight) for g in v.groups] for v in r.data.vertices]
    r.vertex_groups.clear()
    for g in GROUPS:
        r.vertex_groups.new(name=g)
    for i, ws in enumerate(w):
        for b, x in ws:
            r.vertex_groups[b].add([i], x, "REPLACE")
    body.append(r)
body += L

# --- head ---------------------------------------------------------------------------
HC = V((0, -.008, 1.595))
sk = blob("skull", HC, (.112, .120, .132), SKIN, 3)
for v in sk.data.vertices:  # narrower jaw
    k = max(0, (HC.z - v.co.z) / .132)
    v.co.x *= 1 - .16 * k
head = [sk, blob("nose", (0, -.132, 1.578), (.017, .020, .019), "terra:1", 2)]
for s in (-1, 1):
    head += [blob("ear", (s * .112, .005, 1.585), (.016, .024, .032), "terra:1", 2),
             blob("eye", (s * .042, -.1175, 1.607), (.0125, .008, .0185), "ink:-1", 2),
             blob("glint", (s * .042 + .004, -.1255, 1.614), (.0035, .002, .0045), "cream:4", 1),
             tube("brow", [(s * .026, -.121, 1.638), (s * .043, -.119, 1.645), (s * .060, -.110, 1.640)], [.004, .0055, .003], "umber", 6),
             blob("cheek", (s * .062, -.101, 1.572), (.016, .008, .010), "terra", 1)]
head.append(tube("mouth", [(-.026, -.1165, 1.543), (0, -.1185, 1.536), (.026, -.1165, 1.543)], [.003, .0042, .003], "wine", 6))
hair = blob("hair", HC + V((0, .014, .004)), (.120, .122, .133), "umber", 3)
bm = bmesh.new()
bm.from_mesh(hair.data)
bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=HC + V((0, -.040, .010)), plane_no=(0, -.86, -.5), clear_outer=True)
bm.to_mesh(hair.data)
bm.free()
head.append(hair)
# beanie in the player's colour
rings = []
for z, r in ((1.632, .118), (1.640, .127), (1.665, .124), (1.695, .108), (1.717, .080), (1.731, .045), (1.736, .012)):
    rings.append(ring(z, r * .97, r * 1.02, .004 + (z - 1.632) * .10, 24, 2))
head.append(loft("beanie", rings, "!Accent"))
head.append(loft("band", [ring(1.622, r1, r1 * 1.05, .004, 24, 2) if k == 0 else ring(z, r1, r1 * 1.05, .004, 24, 2) for k, (z, r1) in enumerate(((1.622, .118), (1.622, .128), (1.634, .132), (1.655, .131), (1.663, .124)))], "plum"))
head.append(blob("pom", (0, .016, 1.742), (.020, .020, .017), "cream", 2))
for o in head:
    skin(o, "Head")


def fin(name, obs):
    ob = join(name, obs)
    for g in GROUPS:
        ob.vertex_groups.new(name=g)
    return finish(ob, 66, weighted=False)


meshes = [fin("Body", body), fin("Head", head)]
for v in meshes[0].data.vertices:
    assert v.groups, "unweighted vertex"

arm = bpy.data.objects.new("Rig", bpy.data.armatures.new("Rig"))
bpy.context.scene.collection.objects.link(arm)
bpy.context.view_layer.objects.active = arm
bpy.ops.object.mode_set(mode="EDIT")
for n, p, h, t in BONES:
    b = arm.data.edit_bones.new(n)
    b.head, b.tail = h, t
    if p:
        b.parent = arm.data.edit_bones[p]
bpy.ops.object.mode_set(mode="OBJECT")
for m in meshes:
    m.parent = arm
    m.modifiers.new("Armature", "ARMATURE").object = arm

for o in meshes:
    print(f"  {o.name}: {tris([o])}")
export(os.path.join(ART, "Models", "Character.fbx"), armature=True)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, "ArtSource", "Character.blend"))
p = arg("--preview")
if p:
    render_preview(p, [((1.3, -2.3, 1.5), (0, 0, .92), 45), ((.75, -.35, .85), (.52, 0, .92), 50)], (700, 800))
