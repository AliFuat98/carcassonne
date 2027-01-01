"""Rigged friend: round belly, big head, short legs. The distance from hips to eyes fits the car (see EyeFromHead in PlayerBody.cs).
 Run: blender -b -P ArtSource/character.py -- [--preview path]"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
SKIN, PANTS, BOOT = "terra:2", "teal:-1", "umber"
style(0, 1.7, .16, .8, dirt=0, terra="skin", teal="fabric", umber="leather", plum="fabric", cream="flat", ink="ceramic", wine="skin", Accent="fabric")
V = Vector
D = V((math.cos(math.radians(50)), 0, -math.sin(math.radians(50))))  # left arm direction (A-pose)
N = V((D.z, 0, -D.x))      # palm normal, faces the body
T = V((0, -1, 0))          # thumb side, faces forward
S = V((.196, .005, 1.180))
UP, ARM = .25, .485       # shoulder to elbow, shoulder to wrist
E_, W_ = S + D * UP, S + D * ARM
KNUCKLE = W_ + D * .088   # here the fingers close, all four together, and once more at the joint
JOINT = KNUCKLE + (D * math.cos(math.radians(14)) + N * math.sin(math.radians(14))) * .0325
HIP, KNEE, ANK = V((.112, 0, .76)), V((.120, -.004, .425)), V((.125, .004, .09))

BONES = [("Hips", None, (0, 0, .76), (0, 0, .88)), ("Spine", "Hips", (0, 0, .88), (0, 0, 1.04)),
         ("Belly", "Spine", (0, -.10, .92), (0, -.22, .92)),
         ("Chest", "Spine", (0, 0, 1.04), (0, 0, 1.24)), ("Neck", "Chest", (0, 0, 1.24), (0, 0, 1.31)),
         ("Head", "Neck", (0, 0, 1.31), (0, 0, 1.62))]
for s, x in (("L", 1), ("R", -1)):
    f = lambda v: (v[0] * x, v[1], v[2])
    BONES += [("UpperArm_" + s, "Chest", f(S), f(E_)), ("LowerArm_" + s, "UpperArm_" + s, f(E_), f(W_)),
              ("Hand_" + s, "LowerArm_" + s, f(W_), f(W_ + D * .14)),
              ("Fingers_" + s, "Hand_" + s, f(KNUCKLE), f(JOINT)), ("Tips_" + s, "Fingers_" + s, f(JOINT), f(JOINT + N * .04)),
              ("Thigh_" + s, "Hips", f(HIP), f(KNEE)), ("Shin_" + s, "Thigh_" + s, f(KNEE), f(ANK)),
              ("Foot_" + s, "Shin_" + s, f(ANK), f((.13, -.16, .04)))]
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
    a, b = ramp(.80, .94, co.z), ramp(.99, 1.13, co.z)
    k = .75 * ramp(.02, -.17, co.y) * ramp(.76, .86, co.z) * ramp(1.10, .98, co.z)  # the belly swings on its own bone
    return {"Belly": k, "Hips": (1 - a) * (1 - k), "Spine": a * (1 - b) * (1 - k), "Chest": a * b * (1 - k)}


def ring(z, rx, ry, cy=0, n=22, p=2.2):
    out = []
    for k in range(n):
        a = 2 * math.pi * k / n
        c, s = math.cos(a), math.sin(a)
        out.append((rx * math.copysign(abs(c) ** (2 / p), c), cy + ry * math.copysign(abs(s) ** (2 / p), s), z))
    return out


# outline of the jacket: height, half width, half depth, middle (forward is negative)
SHAPE = [(.745, .218, .190, -.006), (.790, .246, .216, -.014), (.840, .262, .231, -.020), (.900, .267, .236, -.022), (.960, .260, .229, -.020), (1.020, .243, .210, -.013),
         (1.080, .222, .182, -.004), (1.140, .200, .152, .004), (1.190, .162, .120, .006), (1.225, .108, .088, .004), (1.240, .080, .068, .004)]


def front(x, z, lift=0.0):
    """Point on the front of the jacket."""
    rx, ry, cy = (float(np.interp(z, [q[0] for q in SHAPE], [q[k] for q in SHAPE])) for k in (1, 2, 3))
    return (x, cy - (ry + lift) * max(0, 1 - abs(x / rx) ** 2.2) ** (1 / 2.2), z)


def patch(name, xs, zs, key, lift=.010):
    """A piece of cloth sewn onto the front."""
    bm = bmesh.new()
    top = [[bm.verts.new(front(x, z, lift if 0 < i < len(xs) - 1 and 0 < j < len(zs) - 1 else -.004)) for i, x in enumerate(xs)] for j, z in enumerate(zs)]
    for p_, q_ in zip(top, top[1:]):
        for i in range(len(xs) - 1):
            bm.faces.new((p_[i], p_[i + 1], q_[i + 1], q_[i]))
    ob = link(name, bm, key)
    if sum(f.normal.y * f.area for f in ob.data.polygons) > 0:
        ob.data.flip_normals()
    return ob


body = []
pel = loft("pelvis", [ring(.580, .11, .09), ring(.592, .165, .135), ring(.640, .214, .178, -.002), ring(.710, .226, .192, -.006), ring(.79, .222, .190, -.010)], PANTS)
body.append(skin(pel, torso_w))
shirt = loft("shirt", [ring(.755, .205, .178, -.006)] + [ring(*q) for q in SHAPE], "!Accent")
body.append(skin(shirt, torso_w))
body.append(skin(loft("hem", [ring(.722, .212, .182, -.006), ring(.718, .226, .197, -.007), ring(.732, .236, .207, -.008), ring(.758, .240, .211, -.010), ring(.772, .232, .203, -.011)], "plum@knit"), torso_w))
body.append(skin(tube("zip", [front(0, z, .001) for z in np.linspace(.765, 1.215, 10)], .0105, "cream@metal", 6), torso_w))
X_ = (.050, .056, .105, .154, .160)
body.append(skin(patch("pocket", X_, (.812, .820, .865, .905, .912), "!Accent"), torso_w))
body.append(skin(patch("flap", (.044, .050, .105, .160, .166), (.890, .897, .922, .929), "plum", .017), torso_w))
body.append(skin(patch("pocket", [-x for x in X_[::-1]], (.812, .820, .865, .905, .912), "!Accent"), torso_w))
body.append(skin(patch("flap", (-.166, -.160, -.105, -.050, -.044), (.890, .897, .922, .929), "plum", .017), torso_w))
col = tube("collar", [(.100 * math.cos(a), .004 + .090 * math.sin(a), 1.246 + .016 * math.sin(a)) for a in np.linspace(-math.pi / 2, math.pi * 1.5, 21)], .031, "plum@knit", 8)
body.append(skin(col, "Chest"))
body.append(skin(tube("neck", [(0, .008, 1.20), (0, .006, 1.28), (0, 0, 1.36)], [.080, .078, .080], SKIN, 12), lambda c: {"Chest": 1 - ramp(1.22, 1.28, c.z), "Neck": ramp(1.22, 1.28, c.z)}))


def arm_w(co):
    t = ramp(UP - .07, UP + .07, (co - S).dot(D))
    return {"UpperArm_L": 1 - t, "LowerArm_L": t}


def leg_w(co):
    h, k = ramp(.80, .70, co.z), ramp(.50, .35, co.z)
    return {"Hips": 1 - h, "Thigh_L": h * (1 - k), "Shin_L": h * k}


L = []
st = [(-.075, .035), (-.050, .068), (-.005, .084), (.05, .084), (.11, .078), (.165, .073), (.21, .070), (.24, .068), (.27, .067), (.305, .066), (.36, .064), (.42, .060), (.462, .057)]
L.append(skin(tube("sleeve", [S + D * a for a, _ in st], [r for _, r in st], "!Accent", 12), arm_w))
L.append(skin(tube("cuff", [S + D * a for a in (.436, .441, .455, .472, .477)], [.052, .062, .065, .062, .042], "plum@knit", 12), "LowerArm_L"))
L.append(skin(tube("wrist", [W_ - D * .03, W_ + D * .02], .036, SKIN, 10), lambda c: {"LowerArm_L": .5, "Hand_L": .5}))
palm = loft("palm", [[W_ + D * a + T * (.5 * w * math.cos(q)) + N * (.5 * h * math.sin(q) + o) for q in (2 * math.pi * k / 12 for k in range(12))]
                     for a, w, h, o in ((-.005, .050, .044, 0), (.012, .078, .054, 0), (.045, .094, .056, 0), (.082, .094, .048, 0), (.10, .084, .034, .001))], SKIN)
def finger_w(co):
    t = ramp(.75, 1.25, (co - KNUCKLE).dot(JOINT - KNUCKLE) / (JOINT - KNUCKLE).length_squared)
    return {"Fingers_L": 1 - t, "Tips_L": t}


hand = [palm]
for i, (ln, r) in enumerate(((.90, .0136), (.98, .0140), (.94, .0136), (.78, .0124))):
    p, pts = W_ + D * .088 + T * (.031 - i * .0205), []
    pts.append(p)
    for a, l in ((14, .036), (52, .029), (92, .022)):
        a = math.radians(a)
        p = p + (D * math.cos(a) + N * math.sin(a)) * l * ln
        pts.append(p)
    tip = pts[-1] + (N * .8 - D * .5).normalized() * .006
    L.append(skin(tube("f", pts + [tip], [r, r, r * .96, r * .85, r * .45], SKIN, 8), finger_w))
c0 = W_ + D * .020 + T * .018 + N * .002
c1, c2, c3 = c0 + T * .038 + D * .022 + N * .006, c0 + T * .044 + D * .048 + N * .022, c0 + T * .028 + D * .066 + N * .044
bez = [c0 * (1 - t) ** 3 + c1 * 3 * t * (1 - t) ** 2 + c2 * 3 * t * t * (1 - t) + c3 * t ** 3 for t in np.linspace(0, 1, 7)]
hand.append(tube("thumb", bez, [.021, .020, .019, .0175, .016, .0135, .008], SKIN, 10))
for o in hand:
    L.append(skin(o, "Hand_L"))

st = [(-.03, .085), (.02, .112), (.08, .118), (.16, .112), (.23, .103), (.285, .098), (.335, .096), (.385, .094), (.44, .091), (.52, .087), (.58, .084)]
pt = [HIP.lerp(KNEE, a / .335) if a <= .335 else KNEE.lerp(ANK, (a - .335) / .335) for a, _ in st]
L.append(skin(tube("leg", pt, [r for _, r in st], PANTS, 16), leg_w))
L.append(skin(tube("roll", [KNEE.lerp(ANK, t) for t in (.66, .685, .75, .83, .855)], [.082, .094, .097, .094, .076], "teal:1", 16), "Shin_L"))
foot = lambda c: {"Shin_L": ramp(.10, .17, c.z), "Foot_L": 1 - ramp(.10, .17, c.z)}
L.append(skin(tube("boot", [(ANK.x, .006, .05), (ANK.x, .006, .10), (ANK.x, .004, .16), (ANK.x, .003, .185)], [.068, .070, .070, .072], BOOT, 14), foot))


SHOE = []


def oval(y, rx, z0, z1, n=14):
    return [(.107 + rx * math.cos(2 * math.pi * k / n), y, (z0 + z1) / 2 + (z1 - z0) / 2 * math.sin(2 * math.pi * k / n)) for k in range(n)]


SHOE.append(loft("shoe", [oval(.075, .030, .03, .07), oval(.062, .048, .022, .10), oval(.0, .054, .02, .125), oval(-.07, .054, .02, .10), oval(-.13, .053, .02, .078), oval(-.170, .042, .022, .062), oval(-.188, .018, .03, .048)], BOOT))
sole = [(.107 + x, y) for x, y in ((-.035, .080), (.035, .080), (.056, .04), (.058, -.10), (.045, -.175), (.015, -.198), (-.020, -.198), (-.046, -.175), (-.058, -.10), (-.054, .04))]
SHOE.append(loft("sole", [[(x, y, 0) for x, y in sole], [(x, y, .030) for x, y in sole]], "cream:-1@rubber"))
for k in range(3):
    y = -.045 - k * .032
    SHOE.append(tube("lace", [(.075, y, .098 - k * .010), (.107, y, .112 - k * .012), (.139, y, .098 - k * .010)], .005, "cream", 5))

for o in SHOE:
    o.data.transform(Matrix.Translation((ANK.x, 0, 0)) @ Matrix.Diagonal((1.30, 1.08, 1.14, 1)) @ Matrix.Translation((-.107, 0, 0)))
    L.append(skin(o, "Foot_L"))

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
HC = V((0, -.008, 1.595))  # the face is laid out at this size, then blown up onto the body
sk = blob("skull", HC, (.116, .118, .130), SKIN, 3)
for v in sk.data.vertices:  # full cheeks and a soft second chin, all one surface
    d = v.co - HC
    push = sum(.019 * math.exp(-((d - V((k * .064, -.070, -.040))).length / .050) ** 2) for k in (-1, 1))
    push += .012 * math.exp(-((d - V((0, -.062, -.100))).length / .055) ** 2)
    v.co += d.normalized() * push
from mathutils.bvhtree import BVHTree
SKULL = BVHTree.FromPolygons([v.co for v in sk.data.vertices], [p.vertices for p in sk.data.polygons])


def face(x, z, lift=0.0):
    """Point on the face, x to the side and z up from the middle of the head."""
    at, n, *_ = SKULL.ray_cast(HC + V((x, -1, z)), V((0, 1, 0)))
    return at + n * lift, n


def sticker(name, x, z, size, key, sub=2):
    """A flat round thing lying on the face. size: width, height, thickness."""
    at, n = face(x, z)
    ob = blob(name, (0, 0, 0), size, key, sub)
    side = V((0, 0, 1)).cross(n).normalized()
    ob.data.transform(Matrix.Translation(at) @ Matrix((side, n.cross(side), n)).transposed().to_4x4())
    return ob


head = [sk, blob("nose", face(0, -.012, .008)[0], (.022, .022, .020), "terra:1", 2)]
for s in (-1, 1):
    head += [blob("ear", (s * .120, .008, 1.580), (.016, .025, .031), "terra:1", 2),
             sticker("eye", s * .046, .010, (.0165, .0245, .0075), "ink:-1"), sticker("glint", s * .046 + .005, .020, (.0050, .0066, .0095), "cream:4", 1),
             sticker("blush", s * .076, -.032, (.0180, .0125, .0030), "terra:1"),
             tube("brow", [face(s * a, b, .002)[0] for a, b in ((.030, .045), (.047, .051), (.064, .045))], [.0035, .0055, .0030], "umber", 6)]
head.append(tube("mouth", [face(x, -.050 + 9 * x * x, .001)[0] for x in np.linspace(-.032, .032, 7)], [.0022, .0034, .0040, .0042, .0040, .0034, .0022], "wine", 6))
hair = blob("hair", HC + V((0, .014, .004)), (.123, .124, .133), "umber@bark", 3)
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
head.append(loft("beanie", rings, "!Accent@knit"))
head.append(loft("band", [ring(1.622, r1, r1 * 1.05, .004, 24, 2) if k == 0 else ring(z, r1, r1 * 1.05, .004, 24, 2) for k, (z, r1) in enumerate(((1.622, .118), (1.622, .128), (1.634, .132), (1.655, .131), (1.663, .124)))], "plum"))
for o in head[-2:]:
    place(o, (0, .006, .020))
head.append(blob("pom", (0, .024, 1.768), (.027, .027, .024), "cream@knit", 2))
for o in head:
    o.data.transform(Matrix.Translation((0, -.014, 1.452)) @ Matrix.Diagonal((1.50, 1.42, 1.42, 1)) @ Matrix.Translation(-HC))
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
    render_preview(p, [((1.3, -2.3, 1.4), (0, 0, .84), 45), ((-1.9, .9, 1.2), (0, 0, .84), 45), ((0, -2.6, 1.0), (0, 0, .84), 45)], (700, 800))
