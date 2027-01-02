"""Vegetation and props: trees, rocks, bushes, fences, signs. Where they stand, and the ground itself, is worked out while
playing (Country.cs and LandJobs.cs).

Run: blender -b -P ArtSource/world.py -- [--preview path]
Writes Props.fbx."""
import os, random, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
rng = random.Random(7)

# --- props ----------------------------------------------------------------------------------------------
def rough(ob, amt, freq, seed):
    from mathutils import noise
    for v in ob.data.vertices:
        d = noise.noise_vector(v.co * freq + Vector((seed * 3.1, seed * 1.7, 0)))
        v.co += d * amt
    return ob


style(None, None, 1.3, .9, dirt=.35, umber="bark", taupe="bark", stone="rock", ochre="wood", gold="wood", cream="flat", wine="flat", ink="flat")


def crown(leaf):
    return leaf + "@leaves"


def pine(h, layers, leaf, seed):
    ps = [tube("t", [(0, 0, -.3), (.03, 0, h * .3), (0, 0, h * .8)], [.21, .15, .06], "umber", 8)]
    for i in range(layers):
        f = i / (layers - 1)
        z0, rad = h * (.20 + .56 * f), (h * .235) * (1 - f * .72)
        zt = z0 + h * (.30 - .08 * f)
        n, rings = 18, []
        for q, (kr, kz) in enumerate(((.30, .13), (.97, 0), (1.0, .045), (.90, .13), (.52, .50), (.05, 1.0))):
            wave = lambda a: 1 + (.13 * math.cos(a * 6 + seed + i) if q in (1, 2, 3) else 0)
            rings.append([(rad * kr * wave(a) * math.cos(a + i * .5), rad * kr * wave(a) * math.sin(a + i * .5),
                           z0 + (zt - z0) * kz - (.10 * math.cos(a * 6 + seed + i) if q in (1, 2) else 0)) for a in (2 * math.pi * m / n for m in range(n))])
        ps.append(loft("c", rings, crown(leaf)))
    return ps


def broad(h, leaf, seed):
    ps = [tube("t", [(0, 0, -.3), (.05, .02, h * .25), (-.03, .04, h * .5)], [.27, .18, .12], "umber", 9)]
    for a in (0.4, 2.5, 4.4):
        ps.append(tube("b", [(0, .03, h * .38), (.55 * math.cos(a), .55 * math.sin(a), h * .56)], [.10, .05], "umber", 6))
    for i, (x, y, z, s) in enumerate(((0, 0, .74, .27), (.21, .05, .60, .19), (-.19, .11, .62, .20), (-.02, -.21, .59, .19), (.05, .17, .82, .16))):
        b = blob("l", (x * h, y * h, z * h), (s * h, s * h, s * h * .82), crown(leaf), 3 if i == 0 else 2)
        ps.append(rough(b, .06 * h, 1.7 / h * 2, seed + i))
    return ps


def poplar(h, leaf, seed):
    ps = [tube("t", [(0, 0, -.3), (0, 0, h * .4)], [.18, .11], "taupe", 8)]
    rings = []
    for f, rr in ((.13, .02), (.17, .065), (.24, .092), (.32, .108), (.48, .115), (.60, .104), (.72, .084), (.83, .06), (.92, .034), (.98, .012), (1.0, .003)):
        rings.append([(h * rr * math.cos(a), h * rr * math.sin(a), h * f) for a in (2 * math.pi * m / 14 for m in range(14))])
    ps.append(rough(loft("l", rings, crown(leaf)), .17, 1.3, seed))
    return ps


def rock(seed, s, points=15):
    """A few big faces with round edges."""
    r = random.Random(seed * 77)
    bm = bmesh.new()
    for k in range(points):  # evenly spread over a ball, then shaken
        z = 1 - 2 * (k + .5) / points
        a, q = k * 2.399963 + r.uniform(-.35, .35), math.sqrt(1 - z * z)
        k_ = r.uniform(.86, 1.08)
        bm.verts.new((s[0] * q * math.cos(a) * k_, s[1] * q * math.sin(a) * k_, s[2] * z * k_))
    bmesh.ops.convex_hull(bm, input=bm.verts)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(16), verts=bm.verts, edges=bm.edges)
    ob = bevel(link("r", bm, "stone"), .13 * min(s), 2, 12)
    ob.data.transform(Matrix.Translation((0, 0, s[2] * .45)))
    return [ob]


def bush(leaf, seed):
    return [rough(blob("b", (x, y, s * .55), (s, s, s * .85), crown(leaf), 2), .10, 3, seed + x)
            for x, y, s in ((0, 0, .55), (.45, .15, .40), (-.38, .22, .42), (.05, -.38, .38))]


def round_crown(at, n, keys):
    """Leaves are shaded as one soft ball instead of many."""
    leafy = np.char.endswith(keys.astype(str), "@leaves")
    if not leafy.any():
        return n
    lo, hi = at[leafy].min(0), at[leafy].max(0)
    out = unit((at - (lo + hi) / 2 + [0, 0, (hi - lo)[2] * .12]) / np.maximum(hi - lo, .1))
    return np.where(leafy[:, None], unit(n) * .55 + out * .65, n)


def fence():
    ps = [box("p", (x, 0, .42), (.11, .11, 1.15), "umber:1", .015, 1, rot=(rng.uniform(-3, 3), rng.uniform(-3, 3), 9)) for x in (-1.5, 0, 1.5)]
    for z, a in ((.46, 1.1), (.80, -1.4)):
        ps.append(box("r", (0, -.075, z), (3.25, .035, .11), "ochre", .01, 1, rot=(0, a, 0)))
    return ps


def sign():
    return [box("p", (0, 0, .85), (.10, .10, 2.1), "umber:1", .012, 1),
            prism("a", [(-.50, 1.50), (.42, 1.50), (.62, 1.65), (.42, 1.80), (-.50, 1.80)], -.085, -.045, "cream", "Y"),
            prism("b", [(-.40, 1.14), (.50, 1.14), (.50, 1.40), (-.40, 1.40), (-.58, 1.27)], -.085, -.045, "gold", "Y"),
            box("l1", (-.03, -.088, 1.65), (.62, .008, .05), "wine"), box("l2", (.05, -.088, 1.27), (.58, .008, .045), "ink")]


def post():
    """Stands where roads meet. Its boards are written on in the game: every country has other names."""
    return [box("p", (0, 0, 1.25), (.12, .12, 2.9), "umber:1", .015, 1), prism("cap", [(-.10, 2.70), (.10, 2.70), (0, 2.82)], -.10, .10, "umber")]


def arm(key):
    """One board, pointing along +X, its middle at the height of the origin."""
    ps = [prism("arm", [(.05, -.14), (1.56, -.14), (1.72, 0), (1.56, .14), (.05, .14)], -.022, .022, key, "Y")]
    return ps + [cyl("nail", (x, s * .024, .09), .011, .008, "stone", "Y", 8) for x in (.12, 1.50) for s in (-1, 1)]


def puddle():
    bm = bmesh.new()
    bmesh.ops.create_circle(bm, cap_ends=True, segments=28, radius=1.02)
    ob = link("w", bm)
    ob.data.materials.append(bpy.data.materials.get("Water") or bpy.data.materials.new("Water"))
    return ob


props = {
    "Pine_A": pine(7.5, 5, "teal", 1), "Pine_B": pine(5.4, 4, "teal", 4), "Broad_A": broad(5.6, "olive", 2),
    "Broad_B": broad(4.6, "gold", 5), "Broad_C": broad(5.0, "terra", 8), "Poplar": poplar(8.6, "moss", 3),
    "Rock_A": rock(1, (.9, .7, .55)), "Rock_B": rock(2, (.55, .62, .42)), "Rock_C": rock(5, (1.7, 1.3, 1.25)),
    "Bush_A": bush("olive", 1), "Bush_B": bush("moss", 4), "Fence": fence(), "Sign": sign(), "Post": post(), "Arm_0": arm("cream"), "Arm_1": arm("gold"), "Arm_2": arm("sand"),
}
final = []
for n, ps in props.items():
    leafy = n[:4] in ("Pine", "Broa", "Popl", "Bush")
    ob = finish(join(n, ps), 80 if leafy else 40, weighted=not leafy, normals=round_crown if n[:4] in ("Broa", "Popl", "Bush") else None)
    final.append(ob)
    print(f"  {n}: {tris([ob])}")
water = puddle()
water.name = water.data.name = "Puddle"
export(os.path.join(ART, "Models", "Props.fbx"))

p = arg("--preview")
if p:
    names = [o for o in final if o.name != "Puddle"]
    for i, o in enumerate(names):
        o.location = ((i % 7) * 5.5 - 16, (i // 7) * 7, 0)
    render_preview(p + "_props", [((2, -24, 9), (0, 5, 2.4), 32)], (1300, 700))
