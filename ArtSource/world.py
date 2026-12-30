"""Terrain, vegetation, props and their placement. Run: blender -b -P ArtSource/world.py -- [--preview path]"""
import json, os, random, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
rng = random.Random(7)
SIZE, CELLS, CHUNKS = 480.0, 160, 5


# --- noise ------------------------------------------------------------------------
def vnoise(x, y, seed, period=None):
    """Smooth value noise in 0..1; tiles when period is given."""
    xi, yi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = x - xi, y - yi
    fx, fy = fx * fx * fx * (fx * (fx * 6 - 15) + 10), fy * fy * fy * (fy * (fy * 6 - 15) + 10)

    def h(a, b):
        if period:
            a, b = a % period, b % period
        n = (a * 374761393 + b * 668265263 + seed * 1442695041) & 0xFFFFFFFF
        n = ((n ^ (n >> 13)) * 1274126177) & 0xFFFFFFFF
        return ((n ^ (n >> 16)) & 0xFFFF) / 65535.0
    a, b, c, d = h(xi, yi), h(xi + 1, yi), h(xi, yi + 1), h(xi + 1, yi + 1)
    return (a + (b - a) * fx) * (1 - fy) + (c + (d - c) * fx) * fy


def fbm(x, y, seed, octaves=4):
    s, a, t = 0, 1, 0
    for o in range(octaves):
        s = s + a * vnoise(x * 2 ** o + 13.7 * o, y * 2 ** o - 7.1 * o, seed + o)
        t += a
        a *= .5
    return s / t


def sstep(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# --- road loop -----------------------------------------------------------------------
TH = np.linspace(0, 2 * math.pi, 1441)[:-1]
RR = 104 + 24 * np.sin(2 * TH + .6) + 15 * np.sin(3 * TH + 1.9)
RX, RY = RR * np.cos(TH), RR * np.sin(TH)


def road_dist(x, y):
    """Distance to the centre line and index of the nearest road point (polar search window)."""
    sh = x.shape
    x, y = x.ravel(), y.ravel()
    i0 = np.round((np.arctan2(y, x) % (2 * math.pi)) / (2 * math.pi) * 1440).astype(int)
    best, idx = np.full(x.shape, 1e9), np.zeros(x.shape, int)
    for o in range(-132, 133, 4):
        i = (i0 + o) % 1440
        d = (RX[i] - x) ** 2 + (RY[i] - y) ** 2
        m = d < best
        best[m], idx[m] = d[m], i[m]
    for o in (-3, -2, -1, 1, 2, 3):
        i = (idx + o) % 1440
        d = (RX[i] - x) ** 2 + (RY[i] - y) ** 2
        m = d < best
        best[m], idx[m] = d[m], i[m]
    return np.sqrt(best).reshape(sh), idx.reshape(sh)


def raw_height(x, y):
    r = np.sqrt(x * x + y * y)
    h = 9.0 * (fbm(x / 95, y / 95, 3, 3) - .5) + 1.5 * (fbm(x / 26, y / 26, 9, 2) - .5)
    rim = sstep(158, 236, r)
    return h + rim * (30 + 26 * fbm(x / 60, y / 60, 21, 3))


k = np.hanning(121)
RH = raw_height(RX, RY)
RH = np.convolve(np.concatenate([RH[-60:], RH, RH[:60]]), k / k.sum(), "valid")


def height(x, y):
    d, i = road_dist(x, y)
    w = 1 - sstep(4.5, 17, d)
    return raw_height(x, y) * (1 - w) + (RH[i] - .06) * w


SPAWN_I = 1440 * 5 // 8
SP = np.array([RX[SPAWN_I], RY[SPAWN_I]])

lin = np.linspace(-SIZE / 2, SIZE / 2, CELLS + 1)
GX, GY = np.meshgrid(lin, lin)
GH = height(GX, GY)


def ground(x, y):
    """Height of the actual triangulated surface."""
    s = SIZE / CELLS
    u, v = (x + SIZE / 2) / s, (y + SIZE / 2) / s
    i, j = min(int(u), CELLS - 1), min(int(v), CELLS - 1)
    u, v = u - i, v - j
    a, b, c, d = GH[j, i], GH[j, i + 1], GH[j + 1, i + 1], GH[j + 1, i]
    return a + (b - a) * u + (c - b) * v if u >= v else a + (c - d) * u + (d - a) * v


# --- ground texture -----------------------------------------------------------------------
def ground_texture(n=2048):
    c = (np.arange(n) + .5) / n * SIZE - SIZE / 2
    x, y = np.meshgrid(c, c)
    d, _ = road_dist(x, y)
    jitter = fbm(x / 3.2, y / 3.2, 40, 3) - .5
    big = fbm(x / 48, y / 48, 50, 3) + jitter * .16
    mid = fbm(x / 11, y / 11, 60, 3) + jitter * .20
    col = lambda *a: swatch(*a)[None, None, :]
    img = np.zeros((n, n, 3)) + col("moss", -1)

    def lay(mask, c_):
        nonlocal img
        img = img + (c_ - img) * mask[..., None]
    lay(sstep(.50, .56, big), col("olive", 1))
    lay(sstep(.40, .34, big), col("gold"))
    lay(sstep(.62, .66, mid) * .75, col("moss"))
    lay(sstep(.36, .32, mid) * .65, col("olive"))
    lay(sstep(.71, .73, mid) * .7, col("sand"))
    # exposed earth and rock on slopes
    gy, gx = np.gradient(GH, SIZE / CELLS)
    slope = np.sqrt(gx ** 2 + gy ** 2)
    u = np.clip((x + SIZE / 2) / SIZE * CELLS, 0, CELLS - 1e-6)
    v = np.clip((y + SIZE / 2) / SIZE * CELLS, 0, CELLS - 1e-6)
    i, j = u.astype(int), v.astype(int)
    fu, fv = u - i, v - j
    sl = (slope[j, i] * (1 - fu) + slope[j, i + 1] * fu) * (1 - fv) + (slope[j + 1, i] * (1 - fu) + slope[j + 1, i + 1] * fu) * fv
    sl = sl + jitter * .25
    lay(sstep(.46, .54, sl), col("terra", -1))
    lay(sstep(.68, .76, sl), col("taupe"))
    lay(sstep(.95, 1.02, sl), col("stone"))
    # road: soft shoulder, packed dirt, two worn tracks, grassy crown
    e = d + jitter * 1.9
    lay(sstep(4.7, 3.7, e) * .85, col("gold", 1))
    lay(sstep(3.5, 3.0, e), col("sand"))
    lay(sstep(.75, .35, np.abs(d - 1.05) + jitter * .5) * .85, col("gold", 1))
    lay(sstep(.50, .22, d + jitter * 1.1) * .6, col("moss", -1))
    lay(sstep(.66, .69, mid) * sstep(3.2, 2.4, e) * .5, col("sand", 1))
    return np.clip(np.round(img), 0, 255).astype(np.uint8)[::-1]


def detail_texture(n=512):
    c = np.arange(n) / n
    x, y = np.meshgrid(c, c)
    g = .45 * vnoise(x * 24, y * 24, 1, 24) + .35 * vnoise(x * 56, y * 56, 2, 56) + .2 * vnoise(x * 128, y * 128, 3, 128)
    g = (g - g.mean()) / g.std() * 9 + 128
    return np.repeat(np.clip(g, 80, 176).astype(np.uint8)[..., None], 3, 2)


write_png(os.path.join(ART, "Ground.png"), ground_texture())
write_png(os.path.join(ART, "GroundDetail.png"), detail_texture())

# --- terrain chunks ----------------------------------------------------------------------------
gy, gx = np.gradient(GH, SIZE / CELLS)
per = CELLS // CHUNKS
for cj in range(CHUNKS):
    for ci in range(CHUNKS):
        vs, fs, ns = [], [], []
        for j in range(per + 1):
            for i in range(per + 1):
                J, I = cj * per + j, ci * per + i
                vs.append((lin[I], lin[J], GH[J, I]))
                ns.append(Vector((-gx[J, I], -gy[J, I], 1)).normalized())
        for j in range(per):
            for i in range(per):
                a = j * (per + 1) + i
                b, c, d = a + 1, a + per + 2, a + per + 1
                fs += [(a, b, c), (a, c, d)]
        me = bpy.data.meshes.new(f"Terrain_{ci}_{cj}")
        me.from_pydata(vs, [], fs)
        uv = me.uv_layers.new(name="UVMap")
        for l in me.loops:
            v = vs[l.vertex_index]
            uv.data[l.index].uv = ((v[0] + SIZE / 2) / SIZE, (v[1] + SIZE / 2) / SIZE)
        me.polygons.foreach_set("use_smooth", [True] * len(fs))
        me.normals_split_custom_set_from_vertices(ns)
        ob = bpy.data.objects.new(me.name, me)
        bpy.context.scene.collection.objects.link(ob)
        m = bpy.data.materials.get("Ground") or bpy.data.materials.new("Ground")
        me.materials.append(m)
m.use_nodes = True
t = m.node_tree.nodes.new("ShaderNodeTexImage")
t.image = bpy.data.images.load(os.path.join(ART, "Ground.png"))
m.node_tree.links.new(t.outputs["Color"], m.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 1

# --- grass, one mesh per terrain chunk -------------------------------------------------------------
GRASS = ["moss", "moss:1", "olive:1", "gold:1", "moss:-1"]
tufts = [[] for _ in range(CHUNKS * CHUNKS)]
pts = np.array([(rng.uniform(-190, 190), rng.uniform(-190, 190)) for _ in range(19000)])
dens = fbm(pts[:, 0] / 17, pts[:, 1] / 17, 77, 2)
rd, _ = road_dist(pts[:, 0], pts[:, 1])
for (x, y), q, d in zip(pts, dens, rd):
    keep = sstep(.40, .62, q) * (1 if d < 45 else .45)
    if d < 3.7 or math.hypot(x, y) > 190 or rng.random() > keep:
        continue
    ci, cj = int((x + SIZE / 2) / SIZE * CHUNKS), int((y + SIZE / 2) / SIZE * CHUNKS)
    tufts[cj * CHUNKS + ci].append((x, y))
for n, ts in enumerate(tufts):
    if not ts:
        continue
    vs, fs, cs = [], [], []
    for x, y in ts:
        s, c = rng.uniform(.7, 1.35), rng.randrange(len(GRASS))
        for b in range(6):
            a = rng.uniform(0, 6.28)
            r = rng.uniform(.02, .16) * s
            px, py = x + r * math.cos(a), y + r * math.sin(a)
            z = ground(px, py) - .03
            h, w, lean = rng.uniform(.16, .34) * s, .022 * s, rng.uniform(.04, .15) * s
            sx, sy = -math.sin(a) * w, math.cos(a) * w
            lx, ly = math.cos(a) * lean, math.sin(a) * lean
            i = len(vs)
            vs += [(px - sx, py - sy, z), (px + sx, py + sy, z), (px + sx * .7 + lx * .4, py + sy * .7 + ly * .4, z + h * .6),
                   (px - sx * .7 + lx * .4, py - sy * .7 + ly * .4, z + h * .6), (px + lx, py + ly, z + h)]
            fs += [(i, i + 1, i + 2, i + 3), (i + 3, i + 2, i + 4)]
            cs += [c, c]
    me = bpy.data.meshes.new(f"Grass_{n}")
    me.from_pydata(vs, [], fs)
    uv = me.uv_layers.new(name="UVMap")
    for p in me.polygons:
        nme, tone = parse(GRASS[cs[p.index]])
        tone += 0 if len(p.vertices) == 4 else 1
        for l in p.loop_indices:
            uv.data[l].uv = ((NAMES.index(nme) + .5) / 16, (BASE_TONE + tone + .5) / 8)
        p.use_smooth = True
    me.normals_split_custom_set_from_vertices([(0, 0, 1)] * len(vs))
    fm = bpy.data.materials.get("Foliage")
    if not fm:
        fm = final_mat("Palette").copy()
        fm.name = "Foliage"
    me.materials.append(fm)
    bpy.context.scene.collection.objects.link(bpy.data.objects.new(me.name, me))
export(os.path.join(ART, "Models", "Terrain.fbx"))
terrain_objs = [o for o in bpy.data.objects]


# --- props ----------------------------------------------------------------------------------------------
def rough(ob, amt, freq, seed):
    from mathutils import noise
    for v in ob.data.vertices:
        d = noise.noise_vector(v.co * freq + Vector((seed * 3.1, seed * 1.7, 0)))
        v.co += d * amt
    return ob


def shade(ob, name, lo=-1, hi=1, z0=None, z1=None):
    """Pick tones from face height and facing, so foliage has painted light without extra textures."""
    zs = [v.co.z for v in ob.data.vertices]
    z0, z1 = min(zs) if z0 is None else z0, max(zs) if z1 is None else z1
    ks = {t: slot(ob, f"{name}:{t}") for t in range(lo, hi + 1)}
    for p in ob.data.polygons:
        q = .55 * (p.center.z - z0) / (z1 - z0) + .45 * (p.normal.z * .5 + .5)
        p.material_index = ks[max(lo, min(hi, round(lo - .3 + (hi - lo + .6) * q)))]
    return ob


def pine(name, h, layers, leaf, seed):
    r = random.Random(seed)
    ps = [tube("t", [(0, 0, -.3), (.03, 0, h * .3), (0, 0, h * .8)], [.19, .14, .06], "umber", 8)]
    for i in range(layers):
        f = i / (layers - 1)
        z0, rad = h * (.20 + .56 * f), (h * .235) * (1 - f * .72)
        zt = z0 + h * (.30 - .08 * f)
        n, rings = 18, []
        for q, (kr, kz) in enumerate(((.20, .10), (1.0, 0), (.93, .07), (.50, .48), (.03, 1.0))):
            rings.append([(rad * kr * (1 + (.13 * math.cos(a * 6 + seed + i) if q in (1, 2) else 0)) * math.cos(a + i * .5),
                           rad * kr * (1 + (.13 * math.cos(a * 6 + seed + i) if q in (1, 2) else 0)) * math.sin(a + i * .5),
                           z0 + (zt - z0) * kz - (.10 * math.cos(a * 6 + seed + i) if q == 1 else 0)) for a in (2 * math.pi * m / n for m in range(n))])
        ps.append(shade(loft("c", rings, leaf), leaf, -1, 1, 0, h))
    return ps


def broad(name, h, leaf, seed):
    r = random.Random(seed)
    ps = [tube("t", [(0, 0, -.3), (.05, .02, h * .25), (-.03, .04, h * .5)], [.24, .17, .11], "umber", 9)]
    for a in (0.4, 2.5, 4.4):
        ps.append(tube("b", [(0, .03, h * .38), (.55 * math.cos(a), .55 * math.sin(a), h * .56)], [.09, .05], "umber", 6))
    for i, (x, y, z, s) in enumerate(((0, 0, .74, .27), (.21, .05, .60, .19), (-.19, .11, .62, .20), (-.02, -.21, .59, .19), (.05, .17, .82, .16))):
        b = blob("l", (x * h, y * h, z * h), (s * h, s * h, s * h * .82), leaf, 2)
        rough(b, .07 * h, 1.7 / h * 2, seed + i)
        ps.append(shade(b, leaf, -1, 1, h * .4, h))
    return ps


def poplar(name, h, leaf, seed):
    ps = [tube("t", [(0, 0, -.3), (0, 0, h * .4)], [.17, .11], "taupe", 8)]
    rings = []
    for f, rr in ((.13, .02), (.17, .065), (.30, .105), (.48, .115), (.66, .095), (.83, .06), (.95, .025), (1.0, .004)):
        rings.append([(h * rr * math.cos(a), h * rr * math.sin(a), h * f) for a in (2 * math.pi * m / 12 for m in range(12))])
    ps.append(shade(rough(loft("l", rings, leaf), .16, 1.3, seed), leaf, -1, 1, 0, h))
    return ps


def rock(seed, s):
    b = rough(blob("r", (0, 0, 0), s, "stone", 2), .30 * min(s), .9 / max(s), seed)
    b.data.transform(Matrix.Translation((0, 0, s[2] * .45)))
    return [shade(b, "stone", -2, 1)]


def bush(leaf, seed):
    r = random.Random(seed)
    ps = []
    for x, y, s in ((0, 0, .55), (.45, .15, .40), (-.38, .22, .42), (.05, -.38, .38)):
        ps.append(shade(rough(blob("b", (x, y, s * .55), (s, s, s * .85), leaf, 2), .10, 3, seed + x), leaf, -2, 1, 0, .95))
    return ps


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


for o in list(bpy.data.objects):
    o.hide_set(True)
props = {
    "Pine_A": pine("p", 7.5, 5, "teal", 1), "Pine_B": pine("p", 5.4, 4, "teal", 4), "Broad_A": broad("b", 5.6, "olive", 2),
    "Broad_B": broad("b", 4.6, "gold", 5), "Broad_C": broad("b", 5.0, "terra", 8), "Poplar": poplar("p", 8.6, "moss", 3),
    "Rock_A": rock(1, (.9, .7, .55)), "Rock_B": rock(2, (.55, .62, .42)), "Rock_C": rock(5, (1.7, 1.3, 1.25)),
    "Bush_A": bush("olive", 1), "Bush_B": bush("moss", 4), "Fence": fence(), "Sign": sign(), "Ramp": jump(),
}
final = []
for n, ps in props.items():
    ob = finish(join(n, ps), 62 if n[:4] in ("Pine", "Broa", "Popl", "Bush") else 30, weighted=not n.startswith(("Pine", "Broad", "Poplar", "Bush", "Rock")))
    final.append(ob)
    print(f"  {n}: {tris([ob])}")
bpy.ops.object.select_all(action="DESELECT")
stash = {o.name: o.data for o in terrain_objs}
for o in terrain_objs:
    bpy.data.objects.remove(o)
export(os.path.join(ART, "Models", "Props.fbx"))

# --- placement (Unity coordinates) ---------------------------------------------------------------------
out, taken = [], []


def put(kind, x, y, yaw=None, scale=1.0, sink=.05, rad=1.0, z=None):
    taken.append((x, y, rad))
    out.append(dict(kind=kind, x=round(-x, 3), y=round((ground(x, y) if z is None else z) - sink, 3), z=round(-y, 3),
                    yaw=round(rng.uniform(0, 360) if yaw is None else yaw, 1), scale=round(scale, 3)))


def free(x, y, rad, road):
    d = float(road_dist(np.array([x]), np.array([y]))[0][0])
    return d > road and math.hypot(x - SP[0], y - SP[1]) > 13 and all((x - a) ** 2 + (y - b) ** 2 > (rad + c) ** 2 for a, b, c in taken)


def heading(dx, dy):
    """Unity yaw facing along a Blender-space direction."""
    return math.degrees(math.atan2(-dx, -dy))


def tangent(i):
    dx, dy = RX[(i + 2) % 1440] - RX[i - 2], RY[(i + 2) % 1440] - RY[i - 2]
    l = math.hypot(dx, dy)
    return dx / l, dy / l


# fences and signs follow the road
for start, n, side in ((SPAWN_I - 60, 13, 1), (260, 10, -1), (520, 12, 1), (1180, 9, 1)):
    i = float(start)
    for _ in range(n):
        q = int(i) % 1440
        tx, ty = tangent(q)
        x, y = RX[q] - ty * 6.2 * side, RY[q] + tx * 6.2 * side
        put("Fence", x, y, heading(tx, ty) + 90, 1, 0, 1.4)
        i += 3.2 / (np.hypot(RX[(q + 1) % 1440] - RX[q], RY[(q + 1) % 1440] - RY[q]))
for q in (SPAWN_I + 34, 330, 700, 1080):
    q %= 1440
    tx, ty = tangent(q)
    put("Sign", RX[q] + ty * 5.0, RY[q] - tx * 5.0, heading(tx, ty) + 180, 1, .05, 1)
for x, y, a in ((18, -30, 40), (-34, 22, 200)):
    put("Ramp", x, y, a, 1, .05, 5)

grove = lambda x, y: float(fbm(np.array([x / 38]), np.array([y / 38]), 91, 2)[0])
for kinds, count, rad, road, thr, lim in (
        (["Pine_A", "Pine_B", "Pine_A", "Broad_A"], 250, 2.0, 9, .55, 205),
        (["Broad_A", "Broad_B", "Broad_C", "Poplar", "Broad_B"], 85, 2.6, 8, .0, 180),
        (["Rock_C"], 22, 2.2, 10, 0, 195), (["Rock_A", "Rock_B", "Rock_B"], 120, .8, 5.5, 0, 195),
        (["Bush_A", "Bush_B"], 170, .8, 5.5, .42, 190)):
    done = tries = 0
    while done < count and tries < 9000:
        tries += 1
        x, y = rng.uniform(-lim, lim), rng.uniform(-lim, lim)
        if math.hypot(x, y) > lim or grove(x, y) < thr or not free(x, y, rad, road):
            continue
        put(rng.choice(kinds), x, y, None, rng.uniform(.8, 1.25), .08, rad)
        done += 1

tx, ty = tangent(SPAWN_I)
wp = [(round(-RX[i], 2), round(float(RH[i]), 2), round(-RY[i], 2)) for i in range(0, 1440, 12)]
data = dict(spawn=dict(x=float(-SP[0]), y=float(RH[SPAWN_I]), z=float(-SP[1]), yaw=heading(tx, ty)),
            road=[dict(x=a, y=b, z=c) for a, b, c in wp], items=out)
with open(os.path.join(ART, "World.json"), "w") as f:
    json.dump(data, f, separators=(",", ":"))
from collections import Counter
print("PLACED", Counter(o["kind"] for o in out), "tufts", sum(map(len, tufts)))

p = arg("--preview")
if p:
    for i, o in enumerate(final):
        o.location = ((i % 7) * 5.5 - 16, (i // 7) * 7, 0)
    render_preview(p + "_props", [((2, -22, 9), (0, 3, 2.4), 32)], (1300, 700))
    meshes = {o.name: o.data for o in final}
    for o in list(bpy.data.objects):
        bpy.data.objects.remove(o)
    link_ = bpy.context.scene.collection.objects.link
    for n, me in stash.items():
        link_(bpy.data.objects.new(n, me))
    for it in out:
        o = bpy.data.objects.new("i", meshes[it["kind"]])
        o.location = (-it["x"], -it["z"], it["y"])
        o.rotation_euler[2] = -math.radians(it["yaw"])
        o.scale = [it["scale"]] * 3
        link_(o)
    sz = ground(*SP)
    render_preview(p + "_land", [((SP[0] - tx * 14, SP[1] - ty * 14, sz + 4), (SP[0] + tx * 12, SP[1] + ty * 12, sz + 1), 26),
                                 ((0, -300, 230), (0, -10, 0), 32)], (1100, 700))
