"""Vegetation and props, the ground in pieces, and where everything stands. The shape of the land is in land.py.

Run: blender -b -P ArtSource/world.py -- [--preview path] [--only ground]
Writes Props.fbx, World.json, and for each piece of 200 m: Resources/World/<x>_<z>.bytes (mesh, scenery, grass; read by
Land.cs) and <x>_<z>_map.png (its colours, painted by several Blenders at once)."""
import json, os, random, subprocess, sys, tempfile
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *
from land import *

reset()
rng = random.Random(7)
OUT = os.path.join(ROOT, "Assets", "Game", "Resources", "World")
os.makedirs(OUT, exist_ok=True)
WIDE = SIZE / CHUNKS  # metres of a piece


# --- ground texture -----------------------------------------------------------------------
def paint(x, y, things, canopy=False):
    """Colours of the ground at these points (Blender frame), bare earth in alpha. things: x, y, radius, strength of the
    soft shade under what stands there. canopy: seen from far away, trees are part of the ground."""
    which, d, _, edge = nearest(x, y)
    jitter = fbm(x / 3.2, y / 3.2, 40, 3) - .5
    big = fbm(x / 48, y / 48, 50, 3) + jitter * .16
    mid = fbm(x / 11, y / 11, 60, 3) + jitter * .20
    img = np.zeros((*x.shape, 3), np.float32) + swatch("moss", -1).astype(np.float32)

    def lay(mask, c_):
        nonlocal img
        img += (np.asarray(c_, np.float32) - img) * mask[..., None].astype(np.float32)
    lay(sstep(.50, .56, big), swatch("olive", 1))
    lay(sstep(.40, .34, big), swatch("gold"))
    lay(sstep(.62, .66, mid) * .75, swatch("moss"))
    lay(sstep(.36, .32, mid) * .65, swatch("olive"))
    lay(sstep(.71, .73, mid) * .7, swatch("sand"))
    # exposed earth and rock on slopes
    sl = np.hypot(grid(SLOPE_X, x, y), grid(SLOPE_Y, x, y)) + jitter * .25
    sl = sl + (big - .5) * .5
    lay(sstep(.48, .58, sl), swatch("ochre"))
    lay(sstep(.62, .72, sl), swatch("terra", -1))
    lay(sstep(.80, .90, sl), swatch("taupe"))
    lay(sstep(1.0, 1.10, sl), swatch("stone"))
    # road: soft shoulder, packed dirt, the lines wheels follow, a grassy crown on the tracks
    e = edge + jitter * 1.9
    lay(sstep(1.3, .3, e) * .85, swatch("gold", 1))
    lay(sstep(.1, -.4, e), swatch("sand"))
    lay(sstep(.42, .10, ruts(which, d) + jitter * .5) * .85 * (edge < 0), swatch("gold", 1))
    lay(sstep(.50, .22, d + jitter * 1.1) * .6 * (which > 0), swatch("moss", -1))
    # trodden earth around the buildings and across to the road
    o = built(x, y) + jitter * 3
    lay(sstep(2.6, 1.6, o) * .9 * sstep(-.5, 0, edge), swatch("gold", 1))
    lay(sstep(1.4, .6, o) * sstep(-.5, 0, edge), swatch("sand"))
    lay(sstep(.66, .69, mid) * sstep(-.2, -1.0, e) * .5, swatch("sand", 1))
    # holes: worn darker earth. puddles: a damp rim around the water
    near = edge < .5
    if near.any():
        nx, ny = x[near], y[near]
        hole, wet = np.zeros(x.shape), np.full(x.shape, 9.0)
        hole[near] = pits(nx, ny) + jitter[near] * .05
        lay(sstep(.004, .02, hole) * .7, swatch("sand", 2))
        lay(sstep(.03, .055, hole) * .9, swatch("gold"))
        lay(sstep(.075, .12, hole) * .85, swatch("ochre"))
        for px, py, r, _ in close(PUDDLES, nx, ny, 3):
            wet[near] = np.minimum(wet[near], np.hypot(nx - px, ny - py) / r)
        lay(sstep(1.45, 1.05, wet + jitter * .5) * .9, swatch("ochre"))
        lay(sstep(1.10, .95, wet + jitter * .3) * .8, swatch("umber"))
    step = abs(x[0, 1] - x[0, 0])
    for tx, ty, r, k, *leaf in things:  # columns run down along x, rows up along y
        i0, i1 = (int((x[0, 0] - tx + s * r) / step) for s in (-1, 1))
        j0, j1 = (int((ty - y[0, 0] + s * r) / step) for s in (-1, 1))
        i0, j0, i1, j1 = max(i0, 0), max(j0, 0), min(i1 + 2, x.shape[1]), min(j1 + 2, x.shape[0])
        if i0 >= i1 or j0 >= j1:
            continue
        part = np.s_[j0:j1, i0:i1]
        q = np.hypot(x[part] - tx, y[part] - ty) / r
        if canopy and leaf:
            img[part] += (leaf[0].astype(np.float32) - img[part]) * ((1 - sstep(.45, 1, q)) * .8)[..., None].astype(np.float32)
        else:
            img[part] += (DARK.astype(np.float32) - img[part]) * ((1 - sstep(.25, 1, q)) * k)[..., None].astype(np.float32)
    # alpha: bare earth and road take the gritty tile of the texture sheet, the rest the grassy one
    bare = np.maximum.reduce([sstep(.9, .2, e), sstep(.48, .58, sl), sstep(2.0, 1.2, o)])
    return np.clip(np.round(np.dstack([img, bare * 255])), 0, 255).astype(np.uint8)


def shade_under(items):
    """What paint() has to know about everything that stands on the ground."""
    out = []
    for o in items:
        r, k = {"Pine": (1.9, .34), "Broa": (1.9, .30), "Popl": (1.3, .30), "Rock": (1.0, .40), "Bush": (1.0, .36)}.get(o["kind"][:4], (0, 0))
        if r:
            leaf = LEAF.get(o["kind"])
            out.append((-o["x"], -o["z"], r * o["scale"] * (2.1 if o["kind"] == "Rock_C" else 1), k, *([shade_of(leaf, -.8)] if leaf else [])))
    return out


LEAF = {"Pine_A": "teal", "Pine_B": "teal", "Broad_A": "olive", "Broad_B": "gold", "Broad_C": "terra", "Poplar": "moss"}


def piece(cx, cz):
    """Middle of a piece in the Blender frame. Pieces are counted along Unity's axes."""
    return SIZE / 2 - (cx + .5) * WIDE, SIZE / 2 - (cz + .5) * WIDE


def spread(x0, y0, wide, n):
    """The middles of n x n pixels, first row at the far end of Unity's z, first column at the low end of its x."""
    c = (np.arange(n) + .5) / n * wide
    return np.meshgrid(x0 + wide / 2 - c, y0 - wide / 2 + c)


if "--paint" in sys.argv:  # one of several painters, see below
    share, painters = int(arg("--paint")), int(arg("--of"))
    with open(arg("--things")) as f:
        things = shade_under(json.load(f))
    # the big ones take longest, so they are dealt out first
    jobs = [(2048, None)]
    for cz in range(CHUNKS):
        for cx in range(CHUNKS):
            px, py = piece(cx, cz)
            qx, qy = np.meshgrid(px + np.linspace(-.5, .5, 21) * WIDE, py + np.linspace(-.5, .5, 21) * WIDE)
            edge = nearest(qx, qy)[3].min()
            jobs.append((1024 if edge < 25 else 512 if edge < 110 else 256, (cx, cz)))
    jobs.sort(key=lambda j: -j[0])
    for n, at in jobs[share::painters]:
        if at is None:
            write_png(os.path.join(OUT, "Far_map.png"), paint(*spread(0, 0, SIZE, n), things, True))
            continue
        px, py = piece(*at)
        write_png(os.path.join(OUT, f"{at[0]}_{at[1]}_map.png"), paint(*spread(px, py, WIDE, n), [t for t in things if abs(t[0] - px) < WIDE / 2 + 5 and abs(t[1] - py) < WIDE / 2 + 5]))
    bpy.ops.wm.quit_blender()
    sys.exit()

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


def jump():
    ps = [prism("s", [(-2.6, -.4), (2.2, .95), (2.2, -.4)], s - .06, s + .06, "umber:1") for s in (-1.45, 0, 1.45)]
    for i in range(12):
        t = (i + .5) / 12
        ps.append(box("d", (0, -2.6 + 4.8 * t, -.4 + 1.35 * t + .03), (3.3 + rng.uniform(-.08, .08), .385, .06), ("ochre", "ochre:1", "gold:-1")[i % 3], .012, 1, rot=(15.7, 0, 0)))
    for s in (-1.55, 1.55):
        ps.append(box("e", (s, 2.2, .3), (.14, .14, 1.35), "umber", .015, 1))
    return ps


def fingers(*boards):
    """A post at a junction. boards: name of the place, direction in degrees (Blender frame, 0 along x)."""
    ps = [box("p", (0, 0, 1.25), (.12, .12, 2.9), "umber:1", .015, 1), prism("cap", [(-.10, 2.70), (.10, 2.70), (0, 2.82)], -.10, .10, "umber")]
    for k, (name, a) in enumerate(boards):
        z, key = 2.45 - k * .34, ("cream", "gold", "sand")[k % 3]
        long = .30 + .155 * len(name)
        one = [prism("arm", [(.05, z - .14), (long, z - .14), (long + .16, z), (long, z + .14), (.05, z + .14)], -.022, .022, key, "Y")]
        for back in (False, True):
            one.append(sign_text(name, (.02 + long / 2 + .06, .024 if back else -.024, z), .20, "ink", back))
        for x in (.12, long - .06):
            for s in (-1, 1):
                one.append(cyl("nail", (x, s * .024, z + .09), .011, .008, "stone", "Y", 8))
        ps += [place(o, (0, 0, 0), (0, 0, a)) for o in one]
    return ps


def way(q, sign):
    """Direction of the main road from a point, one way or the other."""
    t = MAIN.along(q, 8) * sign
    return math.degrees(math.atan2(t[1], t[0]))


def uphill(road, i, to):
    d = road.p[road.wrap(i + to)] - road.p[i]
    return math.degrees(math.atan2(d[1], d[0]))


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
    "Bush_A": bush("olive", 1), "Bush_B": bush("moss", 4), "Fence": fence(), "Sign": sign(), "Ramp": jump(),
    # which way to what, at every junction
    "Fingers_0": fingers(("BENZİN", way(FORKS["Village"], 1)), ("KÖY", way(FORKS["Village"], -1)), ("YAYLA", uphill(HILL, 0, 50))),
    "Fingers_1": fingers(("KASABA", way(FORKS["Town"], 1)), ("BENZİN", way(FORKS["Town"], -1)), ("YAYLA", uphill(HILL, HILL.n - 1, -50))),
    "Fingers_2": fingers(("KÖY", way(FORKS["Farm"], 1)), ("ÇİFTLİK", way(FORKS["Farm"], -1)), ("YAYLA", uphill(SPUR, 0, 50))),
    "Fingers_3": fingers(("YAYLA", uphill(HILL, fork, 60)), ("KÖY", uphill(HILL, fork, -60)), ("ÇİFTLİK", uphill(SPUR, SPUR.n - 1, -60))),
}
final = []
for n, ps in props.items():
    leafy = n[:4] in ("Pine", "Broa", "Popl", "Bush")
    ob = finish(join(n, ps), 80 if leafy else 40, weighted=not leafy, normals=round_crown if n[:4] in ("Broa", "Popl", "Bush") else None)
    final.append(ob)
    print(f"  {n}: {tris([ob])}")
water = puddle()
water.name = water.data.name = "Puddle"
if arg("--only") != "ground":
    export(os.path.join(ART, "Models", "Props.fbx"))

# --- placement (Unity coordinates) ---------------------------------------------------------------------
out, spots = [], {}


def room(x, y, rad):
    """Nothing else stands here."""
    i, j = int(x // 8), int(y // 8)
    return all((x - a) ** 2 + (y - b) ** 2 > (rad + c) ** 2 for u in (-1, 0, 1) for v in (-1, 0, 1) for a, b, c in spots.get((i + u, j + v), ()))


def put(kind, x, y, yaw=None, scale=1.0, sink=.05, rad=1.0, z=None):
    spots.setdefault((int(x // 8), int(y // 8)), []).append((x, y, rad))
    out.append(dict(kind=kind, x=round(-float(x), 3), y=round(float(ground(x, y) if z is None else z) - sink, 3), z=round(-float(y), 3),
                    yaw=round(rng.uniform(0, 360) if yaw is None else yaw, 1), scale=round(scale, 3)))


def heading(dx, dy):
    """Unity yaw facing along a Blender-space direction."""
    return math.degrees(math.atan2(-dx, -dy))


# homes: their front faces the road
for l, kind in HOMES:
    put(kind, *l.at, l.pose()["yaw"], 1, 0, 6, l.h)
# fingerposts, plain signs, fences along the road
for n, (road, q) in enumerate(((MAIN, FORKS["Village"]), (MAIN, FORKS["Town"]), (MAIN, FORKS["Farm"]), (HILL, fork))):
    side = 1 if np.dot(road.beside(q, 5) - road.p[q], road.p[q]) < 0 else -1
    if n == 3:  # across from the track that comes in
        side = -1 if np.dot(road.beside(q, 5) - road.p[q], bend(F, 0, 1)) > 0 else 1
    p = road.beside(q + (0 if n == 3 else 16), (road.half + 1.5) * side)
    put(f"Fingers_{n}", *p, 0, 1, .05, 1)
for f, n, side in ((.045, 14, 1), (.17, 16, -1), (.30, 12, 1), (.405, 18, 1), (.51, 12, -1), (.585, 10, 1), (.70, 16, -1), (.77, 12, 1), (.89, 14, -1), (.965, 10, 1)):
    i = at_share(f)
    for k in range(n):
        q = i + int(k * 3.2 / SPACE)
        p, t = MAIN.beside(q, (MAIN.half + 3.2) * side), MAIN.along(q)
        if min(r.near(p[:1], p[1:])[0][0] - r.half for r in ROADS) > 2 and built(p[:1], p[1:])[0] > 3:
            put("Fence", *p, heading(*t) + 90, 1, 0, 1.4)
for f in (.145, .265, .43, .56, .80, .95):
    q = at_share(f)
    put("Sign", *MAIN.beside(q, -(MAIN.half + 1.6)), heading(*MAIN.along(q)) + 180, 1, .05, 1)
put("Ramp", *(MAIN.beside(at_share(.60), -46) if np.hypot(*MAIN.beside(at_share(.60), -46)) < np.hypot(*MAIN.p[at_share(.60)]) else MAIN.beside(at_share(.60), 46)), 40, 1, .05, 5)
for px, py, r, depth in PUDDLES:
    put("Puddle", px, py, 0, r, .055, .1)

dice = np.random.default_rng(7)
for kinds, count, rad, gap, thr, lim, clear in (
        (["Pine_A", "Pine_B", "Pine_A", "Broad_A"], 4300, 2.0, 5.0, .53, 735, 3.5),
        (["Broad_A", "Broad_B", "Broad_C", "Poplar", "Broad_B"], 900, 2.6, 4.0, 0, 640, 3.5),
        (["Rock_C"], 230, 2.2, 6.0, 0, 760, 1.5), (["Rock_A", "Rock_B", "Rock_B"], 1000, .8, 1.6, 0, 740, 1.5),
        (["Bush_A", "Bush_B"], 1500, .8, 1.6, .42, 660, 1.5)):
    done = 0
    while done < count:
        x, y = dice.uniform(-lim, lim, (2, 20000))
        good = (np.hypot(x, y) < lim) & (fbm(x / 60, y / 60, 91, 2) > thr) & (nearest(x, y)[3] > gap) & (built(x, y) > clear)
        for px, py in zip(x[good], y[good]):
            if done < count and room(px, py, rad):
                put(rng.choice(kinds), px, py, None, rng.uniform(.8, 1.25), .08, rad)
                done += 1
KINDS = sorted({o["kind"] for o in out})
from collections import Counter
print("PLACED", len(out), Counter(o["kind"] for o in out))

# --- tufts of grass: only where somebody comes past ---------------------------------------------------------
x, y = dice.uniform(-SIZE / 2, SIZE / 2, (2, 420000))
edge = nearest(x, y)[3]
keep = sstep(.40, .62, fbm(x / 17, y / 17, 77, 2)) * np.where(edge < 40, 1, .4)
good = (edge > .4) & (edge < 80) & (built(x, y) > .8) & (dice.random(x.size) < keep)
x, y = x[good], y[good]
TUFTS = np.zeros(x.size, dtype=[("x", "<f4"), ("y", "<f4"), ("z", "<f4"), ("scale", "<f4"), ("tone", "<i4")])
TUFTS["x"], TUFTS["y"], TUFTS["z"], TUFTS["scale"], TUFTS["tone"] = -x, ground(x, y) - .03, -y, dice.uniform(.7, 1.35, x.size), dice.integers(0, 5, x.size)
print("TUFTS", x.size)

# --- the ground in pieces ----------------------------------------------------------------------------------------
per = CELLS // CHUNKS
mid = lin[:-1] + STEP / 2
split = nearest(*np.meshgrid(mid, mid))[3] < .5 + STEP * .71 + .05  # [row, column]
SKIRT = 8.0  # hides the gap to a neighbour that shows less detail


def corners(i, j, s):
    """Four corners of squares of s fine cells, against the clock."""
    return np.stack([np.stack([i, j], -1), np.stack([i + s, j], -1), np.stack([i + s, j + s], -1), np.stack([i, j + s], -1)], 1)


def mesh(quads, simple, box_, rise):
    """Vertices, normals and three lists of corners: the surface, its skirt, the simpler version with its skirt.
    quads: corners in fine cells. simple: the same for the version seen from far away, or None. box_: the piece's rim."""
    key = lambda q: q[..., 1] * (CELLS * FINE + 1) + q[..., 0]
    keys, face = np.unique(key(quads), return_inverse=True)
    face = face.reshape(-1, 4)
    I, J = keys % (CELLS * FINE + 1), keys // (CELLS * FINE + 1)
    X, Y = I * STEP / FINE - SIZE / 2, J * STEP / FINE - SIZE / 2
    Z, gx, gy, E = ground(X, Y), grid(SLOPE_X, X, Y), grid(SLOPE_Y, X, Y), .12
    if rise:
        on = nearest(X, Y)[3] < .8
        a, b = X[on], Y[on]
        Z[on] += surface(a, b)
        gx[on] += (surface(a + E, b) - surface(a - E, b)) / (2 * E)
        gy[on] += (surface(a, b + E) - surface(a, b - E)) / (2 * E)
    N = np.stack([-gx, -gy, np.ones(len(X))], -1)
    P, N = np.stack([X, Y, Z], -1), N / np.linalg.norm(N, axis=1, keepdims=True)
    tris = lambda f: np.concatenate([f[:, [0, 1, 2]], f[:, [0, 2, 3]]])
    low = lambda i: i + len(X)  # every corner once more, further down; the unused ones are thrown out below

    def skirt(every):
        fs = []
        for axis, at, turn in ((J, box_[1], False), (I, box_[2], False), (J, box_[3], True), (I, box_[0], True)):
            along = I if axis is J else J
            rim = np.flatnonzero((axis == at) & (along % every == 0))
            rim = rim[np.argsort(along[rim])]
            a, b = (rim[1:], rim[:-1]) if turn else (rim[:-1], rim[1:])
            fs.append(np.stack([low(a), low(b), b, a], -1))
        return tris(np.concatenate(fs))
    lists = [tris(face), skirt(1)]
    if simple is not None:
        lists += [np.concatenate([tris(np.searchsorted(keys, key(simple))), skirt(FINE)])]
    P, N = np.concatenate([P, P - [0, 0, SKIRT]]), np.concatenate([N, N])
    used, new = np.unique(np.concatenate([l.ravel() for l in lists]), return_inverse=True)
    ends = np.cumsum([l.size for l in lists])[:-1]
    P, N = P[used], N[used]
    lists = [l[::-1].astype("<u2") for l in np.split(new, ends)]  # Unity's triangles turn the other way
    assert len(P) < 65536, len(P)
    v = np.zeros(len(P), dtype=[("p", "<f4", 3), ("n", "i1", 4)])
    v["p"], v["n"][:, :3] = P[:, [0, 2, 1]] * [-1, 1, -1], np.round(N[:, [0, 2, 1]] * [-127, 127, -127])
    return v, lists


def blob(v, lists, things, tufts):
    """See Land.Read in Land.cs."""
    head = np.array([len(v), *(len(l) for l in lists), *([0] * (3 - len(lists))), len(things), len(tufts)], "<i4").tobytes()
    body = b"".join(l.tobytes() for l in lists)
    return head + v.tobytes() + body + b"\0" * (-len(body) % 4) + things.tobytes() + tufts.tobytes()


ITEM = [("x", "<f4"), ("y", "<f4"), ("z", "<f4"), ("yaw", "<f4"), ("scale", "<f4"), ("kind", "<i4")]
items = np.array([(o["x"], o["y"], o["z"], o["yaw"], o["scale"], KINDS.index(o["kind"])) for o in out], ITEM)
where = lambda a: np.clip(((np.stack([a["x"], a["z"]]) + SIZE / 2) // WIDE).astype(int), 0, CHUNKS - 1)
item_at, tuft_at = where(items), where(TUFTS)
total, triangles = 0, []
with open(os.path.join(OUT, "Far.bytes"), "wb") as far_file:
    for cz in range(CHUNKS):
        for cx in range(CHUNKS):
            ci, cj = CHUNKS - 1 - cx, CHUNKS - 1 - cz  # Unity's axes run the other way
            j, i = (g.ravel() for g in np.mgrid[cj * per:(cj + 1) * per, ci * per:(ci + 1) * per])
            fine = split[j, i]
            p, q = np.meshgrid(np.arange(FINE), np.arange(FINE))
            rim = [ci * per * FINE, cj * per * FINE, (ci + 1) * per * FINE, (cj + 1) * per * FINE]
            whole = corners(i * FINE, j * FINE, FINE)
            small = corners((i[fine][:, None] * FINE + p.ravel()).ravel(), (j[fine][:, None] * FINE + q.ravel()).ravel(), 1)
            v, lists = mesh(np.concatenate([whole[~fine], small]), whole, rim, True)
            here = (item_at[0] == cx) & (item_at[1] == cz)
            data = blob(v, lists, items[here], TUFTS[(tuft_at[0] == cx) & (tuft_at[1] == cz)])
            with open(os.path.join(OUT, f"{cx}_{cz}.bytes"), "wb") as f:
                f.write(data)
            total += len(data)
            triangles.append(len(lists[0]) // 3)
            wide = 4  # squares of 12.5 m for the version that is always there
            j, i = (g.ravel() * wide * FINE for g in np.mgrid[cj * per // wide:(cj + 1) * per // wide, ci * per // wide:(ci + 1) * per // wide])
            far_file.write(blob(*mesh(corners(i, j, wide * FINE), None, rim, False), items[:0], TUFTS[:0]))
print(f"PIECES {total / 1e6:.1f} MB, triangles {sum(triangles)}, most {max(triangles)}")

# the lorry waits in the village yard, its nose toward the open side of the road
VILLAGE = LOTS[0]
PARK = VILLAGE.at + np.array([-VILLAGE.y, VILLAGE.x]) * 5.2 - np.array([VILLAGE.x, VILLAGE.y]) * .5
nose = MAIN.along(VILLAGE.i)  # toward the petrol station
dots = lambda road: [dict(x=round(-float(p[0]), 2), y=round(float(h), 2), z=round(-float(p[1]), 2)) for p, h in zip(road.p[::12], road.h[::12])]
data = dict(size=SIZE, pieces=CHUNKS, kinds=KINDS, spawn=dict(x=float(-PARK[0]), y=float(ground(*PARK)), z=float(-PARK[1]), yaw=heading(*nose)),
            places=[l.pose() for l in LOTS], yards=[dict(l.pose(), w=float(l.half[0]), d=float(l.half[1])) for l, _ in HOMES], rough=ROUGH // 12,
            roads=[dict(closed=r.closed, half=r.half, points=dots(r)) for r in ROADS],
            puddles=[dict(x=round(-float(x), 2), y=round(float(ground(x, y)) - .055, 2), z=round(-float(y), 2), w=round(r * .85, 2)) for x, y, r, _ in PUDDLES])
with open(os.path.join(ART, "World.json"), "w") as f:
    json.dump(data, f, separators=(",", ":"))

with tempfile.TemporaryDirectory() as tmp:
    things = os.path.join(tmp, "things.json")
    with open(things, "w") as f:
        json.dump(out, f)
    n = max(2, min(8, (os.cpu_count() or 4) - 4))
    crew = [subprocess.Popen([bpy.app.binary_path, "-b", "-P", os.path.abspath(__file__), "--", "--paint", str(k), "--of", str(n), "--things", things], stdout=subprocess.DEVNULL, stderr=subprocess.STDOUT) for k in range(n)]
    if any([p.wait() for p in crew]):
        raise SystemExit("a painter failed")
print("PAINTED", round(sum(os.path.getsize(os.path.join(OUT, f)) for f in os.listdir(OUT) if f.endswith(".png")) / 1e6, 1), "MB")

p = arg("--preview")
if p:
    names = [o for o in final if o.name != "Puddle"]
    for i, o in enumerate(names):
        o.location = ((i % 7) * 5.5 - 16, (i // 7) * 7, 0)
    render_preview(p + "_props", [((2, -24, 9), (0, 5, 2.4), 32)], (1300, 700))
