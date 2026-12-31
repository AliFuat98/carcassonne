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


# --- two flat lots on the outer side of the road: petrol station and village -----------------
# The road between them is closed, so the way from one to the other is the long one, about 570 m.
STATION_I, VILLAGE_I, CLOSED_I = 1240, 1020, 1128


class Lot:
    def __init__(self, i):
        x, y = RX[i + 2] - RX[i - 2], RY[i + 2] - RY[i - 2]
        self.i, self.x, self.y = i, x / math.hypot(x, y), y / math.hypot(x, y)  # along the road
        self.at = (RX[i] + self.y * 13.5, RY[i] - self.x * 13.5)

    def outside(self, x, y):
        """Distance outside its rectangle, 0 inside."""
        a = np.abs((x - self.at[0]) * self.x + (y - self.at[1]) * self.y) - 10.5
        b = np.abs((x - self.at[0]) * self.y - (y - self.at[1]) * self.x + 1.0) - 10
        return np.hypot(np.maximum(a, 0), np.maximum(b, 0))

    def pose(self):
        """For Unity."""
        return dict(x=round(float(-self.at[0]), 3), y=round(float(RH[self.i]) - .06, 3), z=round(float(-self.at[1]), 3), yaw=round(math.degrees(math.atan2(self.y, -self.x)), 2))


STATION, VILLAGE = LOTS = Lot(STATION_I), Lot(VILLAGE_I)


def lot(x, y):
    return np.minimum(STATION.outside(x, y), VILLAGE.outside(x, y))


def height(x, y):
    d, i = road_dist(x, y)
    w = 1 - sstep(4.5, 17, d)
    h = raw_height(x, y) * (1 - w) + (RH[i] - .06) * w
    for l in LOTS:
        p = (1 - sstep(0, 9, l.outside(x, y))) * sstep(3.5, 6.5, d)
        h = h * (1 - p) + (RH[l.i] - .06) * p
    return h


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


# --- road surface -------------------------------------------------------------------------
# Too fine for the 3 m terrain grid, so the cells under the road are split FINE times (see terrain chunks).
FINE, ROAD_EDGE = 8, 3.9
road_rng = random.Random(11)  # its own dice, so the rest of the world stays put
HOLES, PUDDLES, HUMPS = [], [], []  # (x, y, radius, depth), same, (road index, height)


def beside(q, off):
    q %= 1440
    dx, dy = RX[(q + 2) % 1440] - RX[q - 2], RY[(q + 2) % 1440] - RY[q - 2]
    l = math.hypot(dx, dy)
    return RX[q] - dy / l * off, RY[q] + dx / l * off


def plain(q, room):
    """Away from the station and the village, where people walk and park."""
    x, y = RX[q % 1440], RY[q % 1440]
    return float(lot(np.array([x]), np.array([y]))[0]) > 9 + room


# The loop in 24 stretches: smooth ones to breathe, then rough ones. Steps along it are about half a metre.
for part in range(24):
    q0, kind = part * 60, "smooth holes smooth hump puddle holes smooth hump".split()[part % 8]
    if kind == "holes":
        for _ in range(7):
            q, r = q0 + road_rng.randrange(4, 56), road_rng.uniform(.55, .95)
            if plain(q, 0):
                HOLES.append((*beside(q, road_rng.choice((-1, 1)) * road_rng.uniform(.3, 1.9)), r, r * road_rng.uniform(.15, .20)))
    elif kind == "hump":
        q = q0 + road_rng.randrange(15, 45)
        if plain(q, 0):
            HUMPS.append((q, road_rng.uniform(.11, .15)))
    elif kind == "puddle":
        for lo, hi in ((6, 22), (36, 54)):
            q = q0 + road_rng.randrange(lo, hi)
            if not plain(q, 2):
                continue
            PUDDLES.append((*beside(q, road_rng.choice((-1, 1)) * road_rng.uniform(.5, 1.0)), road_rng.uniform(1.5, 1.9), .16))


def pits(x, y):
    """Depth of holes and puddles, metres."""
    h = np.zeros(x.shape)
    for px, py, r, depth in HOLES + PUDDLES:
        q = np.hypot(x - px, y - py) / r
        h = np.maximum(h, depth * (1 - sstep(.30, 1.0, q)))
    return h


def surface(x, y):
    """Height of the road's own shape above the smooth terrain."""
    d, _ = road_dist(x, y)
    mask = (1 - sstep(2.9, ROAD_EDGE, d))
    calm = sstep(2, 8, lot(x, y))
    h = .095 * (fbm(x / 1.9, y / 1.9, 120, 2) - .5) + .13 * (fbm(x / 6.5, y / 6.5, 130, 2) - .5)
    h = h - .035 * np.exp(-((d - .8) / .30) ** 2) * (.5 + fbm(x / 14, y / 14, 140, 2))
    for q, height in HUMPS:
        tx, ty = beside(q, 1)
        nx, ny = tx - RX[q], ty - RY[q]
        along, across = (x - RX[q]) * ny - (y - RY[q]) * nx, (x - RX[q]) * nx + (y - RY[q]) * ny
        h = h + height * np.exp(-(along / .62) ** 2) * (np.abs(across) < 6) * (np.abs(along) < 4)
    return (h - pits(x, y)) * mask * calm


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
    # trodden earth around the station and across to the road
    o = lot(x, y) + jitter * 3
    lay(sstep(2.6, 1.6, o) * .9 * sstep(2.9, 3.4, d), col("gold", 1))
    lay(sstep(1.4, .6, o) * sstep(2.9, 3.4, d), col("sand"))
    lay(sstep(.66, .69, mid) * sstep(3.2, 2.4, e) * .5, col("sand", 1))
    # holes: worn darker earth. puddles: a damp rim around the water
    near = d < ROAD_EDGE
    hole = np.zeros(x.shape)
    hole[near] = pits(x[near], y[near]) + jitter[near] * .05
    lay(sstep(.004, .02, hole) * .7, col("sand", 2))
    lay(sstep(.03, .055, hole) * .9, col("gold"))
    lay(sstep(.075, .12, hole) * .85, col("ochre"))
    wet = np.full(x.shape, 9.0)
    for px, py, r, _ in PUDDLES:
        wet[near] = np.minimum(wet[near], np.hypot(x[near] - px, y[near] - py) / r)
    lay(sstep(1.45, 1.05, wet + jitter * .5) * .9, col("ochre"))
    lay(sstep(1.10, .95, wet + jitter * .3) * .8, col("umber"))
    # alpha: bare earth and road take the gritty tile of the texture sheet, the rest the grassy one
    bare = np.maximum.reduce([sstep(4.3, 3.6, e), sstep(.44, .52, sl), sstep(2.0, 1.2, o)])
    return np.dstack([img, bare * 255])


GROUND = ground_texture()  # written at the end, once it is known what stands on it

# --- terrain chunks ----------------------------------------------------------------------------
gy, gx = np.gradient(GH, SIZE / CELLS)
per, STEP = CELLS // CHUNKS, SIZE / CELLS
mid = lin[:-1] + STEP / 2
split = road_dist(*np.meshgrid(mid, mid))[0] < ROAD_EDGE + STEP * .71 + .05  # [row, column]


def fine_point(I, J):
    """Position and normal at a point of the fine grid. Without road shape it lies exactly on the coarse triangles."""
    x, y = I * STEP / FINE - SIZE / 2, J * STEP / FINE - SIZE / 2
    a, b = min(I // FINE, CELLS - 1), min(J // FINE, CELLS - 1)
    u, v = I / FINE - a, J / FINE - b
    sx, sy = (((g[b, a] * (1 - u) + g[b, a + 1] * u) * (1 - v) + (g[b + 1, a] * (1 - u) + g[b + 1, a + 1] * u) * v) for g in (gx, gy))
    return x, y, ground(x, y), sx, sy


for cj in range(CHUNKS):
    for ci in range(CHUNKS):
        ids, fs = {}, []

        def vert(I, J):
            return ids.setdefault((I, J), len(ids))
        for j in range(cj * per, (cj + 1) * per):
            for i in range(ci * per, (ci + 1) * per):
                n = FINE if split[j, i] else 1
                s = FINE // n
                for q in range(n):
                    for p in range(n):
                        I, J = i * FINE + p * s, j * FINE + q * s
                        a, b, c, d = vert(I, J), vert(I + s, J), vert(I + s, J + s), vert(I, J + s)
                        fs += [(a, b, c), (a, c, d)]
        P = np.array([fine_point(I, J) for I, J in ids])
        X, Y, E = P[:, 0], P[:, 1], .12
        lift = surface(X, Y)
        nx = P[:, 3] + (surface(X + E, Y) - surface(X - E, Y)) / (2 * E)
        ny = P[:, 4] + (surface(X, Y + E) - surface(X, Y - E)) / (2 * E)
        vs = [(float(x), float(y), float(z)) for x, y, z in zip(X, Y, P[:, 2] + lift)]
        ns = [Vector((-a, -b, 1)).normalized() for a, b in zip(nx, ny)]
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
ground_picture = m.node_tree.nodes.new("ShaderNodeTexImage")
m.node_tree.links.new(ground_picture.outputs["Color"], m.node_tree.nodes["Principled BSDF"].inputs["Base Color"])
m.node_tree.nodes["Principled BSDF"].inputs["Roughness"].default_value = 1

# --- water in the puddles ------------------------------------------------------------------------
water = []
for n, (px, py, r, depth) in enumerate(PUDDLES):
    level = ground(px, py) - .055
    ring = [2 * math.pi * k / 28 for k in range(28)]
    me = bpy.data.meshes.new(f"Water_{n}")
    me.from_pydata([(px, py, level)] + [(px + r * 1.02 * math.cos(a), py + r * 1.02 * math.sin(a), level) for a in ring], [],
                   [(0, k + 1, (k + 1) % 28 + 1) for k in range(28)])
    me.uv_layers.new(name="UVMap")
    me.materials.append(bpy.data.materials.get("Water") or bpy.data.materials.new("Water"))
    bpy.context.scene.collection.objects.link(bpy.data.objects.new(me.name, me))
    water.append(dict(x=round(-px, 2), y=round(level, 2), z=round(-py, 2), w=round(r * .85, 2)))
print("ROAD", len(HOLES), "holes", len(HUMPS), "humps", len(PUDDLES), "puddles", int(split.sum()), "fine cells")

# --- grass, one mesh per terrain chunk -------------------------------------------------------------
GRASS, PATCH = ["moss", "moss:1", "olive:1", "gold:1", "moss:-1"], 20  # patches of 24 m, small enough to leave out when far
tufts = [[] for _ in range(PATCH * PATCH)]
pts = np.array([(rng.uniform(-190, 190), rng.uniform(-190, 190)) for _ in range(19000)])
dens = fbm(pts[:, 0] / 17, pts[:, 1] / 17, 77, 2)
rd, _ = road_dist(pts[:, 0], pts[:, 1])
for (x, y), q, d in zip(pts, dens, rd):
    keep = sstep(.40, .62, q) * (1 if d < 45 else .45)
    if d < 3.7 or math.hypot(x, y) > 190 or rng.random() > keep:
        continue
    ci, cj = int((x + SIZE / 2) / SIZE * PATCH), int((y + SIZE / 2) / SIZE * PATCH)
    tufts[cj * PATCH + ci].append((x, y))
for n, ts in enumerate(tufts):
    if not ts:
        continue
    vs, fs, cs = [], [], []
    for x, y in ts:
        s, c = rng.uniform(.7, 1.35), rng.randrange(len(GRASS))
        bare = lot(x, y) < .8  # still draws its random numbers, so the rest of the world stays put
        for b in range(6):
            a = rng.uniform(0, 6.28)
            r = rng.uniform(.02, .16) * s
            px, py = x + r * math.cos(a), y + r * math.sin(a)
            z = ground(px, py) - .03
            h, w, lean = rng.uniform(.16, .34) * s, .027 * s, rng.uniform(.04, .15) * s
            if bare:
                continue
            sx, sy = -math.sin(a) * w, math.cos(a) * w
            lx, ly = math.cos(a) * lean, math.sin(a) * lean
            i = len(vs)
            vs += [(px - sx, py - sy, z), (px + sx, py + sy, z), (px + sx * .7 + lx * .4, py + sy * .7 + ly * .4, z + h * .6),
                   (px - sx * .7 + lx * .4, py - sy * .7 + ly * .4, z + h * .6), (px + lx, py + ly, z + h)]
            fs += [(i, i + 1, i + 2, i + 3), (i + 3, i + 2, i + 4)]
            cs += [c, c]
    if not vs:
        continue
    me = bpy.data.meshes.new(f"Grass_{n}")
    me.from_pydata(vs, [], fs)
    me.uv_layers.new(name="UVMap")
    col = me.color_attributes.new("Color", "BYTE_COLOR", "CORNER")
    for p in me.polygons:
        nme, tone = parse(GRASS[cs[p.index]])
        for l in p.loop_indices:  # dark at the root, light at the tip
            rgb = shade_of(nme, tone + (-1.6, -1.6, .3, .3, 1.5)[me.loops[l].vertex_index % 5]) / 255
            col.data[l].color_srgb = (*rgb, 0)
        p.use_smooth = True
    me.normals_split_custom_set_from_vertices([(0, 0, 1)] * len(vs))
    fm = bpy.data.materials.get("Foliage")
    if not fm:
        fm = final_mat("Palette").copy()
        fm.name = "Foliage"
    me.materials.append(fm)
    # the pivot in the middle of the patch, so its distance to the camera means something
    mid = Vector(((n % PATCH + .5) * SIZE / PATCH - SIZE / 2, (n // PATCH + .5) * SIZE / PATCH - SIZE / 2, ts and ground(*ts[0])))
    me.transform(Matrix.Translation(-mid))
    ob = bpy.data.objects.new(me.name, me)
    ob.location = mid
    bpy.context.scene.collection.objects.link(ob)
export(os.path.join(ART, "Models", "Terrain.fbx"))
terrain_objs = [o for o in bpy.data.objects]


# --- props ----------------------------------------------------------------------------------------------
def rough(ob, amt, freq, seed):
    from mathutils import noise
    for v in ob.data.vertices:
        d = noise.noise_vector(v.co * freq + Vector((seed * 3.1, seed * 1.7, 0)))
        v.co += d * amt
    return ob


style(None, None, 1.3, .9, umber="bark", taupe="bark", stone="rock", ochre="wood", gold="wood", cream="flat", wine="flat", ink="flat")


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


def barrier():
    """Closed road: a striped board on two trestles."""
    ps = []
    for x in (-1.1, 1.1):
        for s in (-1, 1):
            ps.append(box("leg", (x, s * .20, .52), (.08, .06, 1.12), "ochre", .01, 1, rot=(s * 20, 0, 0)))
    for z, h in ((.98, .26), (.52, .16)):
        for k in range(9):
            ps.append(box("b", (-1.36 + k * .34, -.10 if z > .9 else -.24, z), (.338, .04, h), "wine" if k % 2 else "cream:2", .006, 1))
    return ps


for o in list(bpy.data.objects):
    o.hide_set(True)
props = {
    "Pine_A": pine(7.5, 5, "teal", 1), "Pine_B": pine(5.4, 4, "teal", 4), "Broad_A": broad(5.6, "olive", 2),
    "Broad_B": broad(4.6, "gold", 5), "Broad_C": broad(5.0, "terra", 8), "Poplar": poplar(8.6, "moss", 3),
    "Rock_A": rock(1, (.9, .7, .55)), "Rock_B": rock(2, (.55, .62, .42)), "Rock_C": rock(5, (1.7, 1.3, 1.25)),
    "Bush_A": bush("olive", 1), "Bush_B": bush("moss", 4), "Fence": fence(), "Sign": sign(), "Ramp": jump(), "Barrier": barrier(),
}
final = []
for n, ps in props.items():
    leafy = n[:4] in ("Pine", "Broa", "Popl", "Bush")
    ob = finish(join(n, ps), 80 if leafy else 40, weighted=not leafy, normals=round_crown if n[:4] in ("Broa", "Popl", "Bush") else None)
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
    return d > road and all((x - a) ** 2 + (y - b) ** 2 > (rad + c) ** 2 for a, b, c in taken)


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

# a rockfall closes the short way: across the road, up the slope and some way into the valley
for off in np.arange(-34, 30, 3.1):
    x, y = beside(CLOSED_I, off)
    k = rng.uniform(1.15, 1.6)
    put("Rock_C", x + rng.uniform(-.6, .6), y + rng.uniform(-.6, .6), None, k, .25, 2)
for i in (CLOSED_I - 16, CLOSED_I + 16):
    tx, ty = tangent(i)
    for off in (-1.7, 1.7):
        x, y = beside(i, off)
        put("Barrier", x, y, heading(tx, ty) + (180 if i < CLOSED_I else 0), 1, .02, 2)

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

out = [o for o in out if lot(-o["x"], -o["z"]) > (3.5 if o["kind"][:4] in ("Pine", "Broa", "Popl") else 1.5)]
# the lorry waits in the village yard, its nose toward the open side of the road
PARK = (VILLAGE.at[0] - VILLAGE.y * 5.2 - VILLAGE.x * .5, VILLAGE.at[1] + VILLAGE.x * 5.2 - VILLAGE.y * .5)
tx, ty = -VILLAGE.x, -VILLAGE.y
wp = [(round(-RX[i], 2), round(float(RH[i]), 2), round(-RY[i], 2)) for i in range(0, 1440, 12)]
data = dict(spawn=dict(x=float(-PARK[0]), y=float(ground(*PARK)), z=float(-PARK[1]), yaw=heading(tx, ty)), station=STATION.pose(), village=VILLAGE.pose(),
            road=[dict(x=a, y=b, z=c) for a, b, c in wp], puddles=water, items=out)
with open(os.path.join(ART, "World.json"), "w") as f:
    json.dump(data, f, separators=(",", ":"))

# --- soft contact shade on the ground under everything that stands there --------------------------------
n = len(GROUND)
for o in out:
    r_, k_ = {"Pine": (1.9, .34), "Broa": (1.9, .30), "Popl": (1.3, .30), "Rock": (1.0, .40), "Bush": (1.0, .36)}.get(o["kind"][:4], (0, 0))
    r_ *= o["scale"] * (2.1 if o["kind"] == "Rock_C" else 1)
    if not r_:
        continue
    cx, cy, R = ((-o["x"] / SIZE + .5) * n, (-o["z"] / SIZE + .5) * n, r_ / SIZE * n)
    x0, x1, y0, y1 = (int(max(0, cx - R)), int(min(n, cx + R + 2)), int(max(0, cy - R)), int(min(n, cy + R + 2)))
    gy_, gx_ = np.mgrid[y0:y1, x0:x1]
    m = (1 - sstep(.25, 1, np.hypot(gx_ + .5 - cx, gy_ + .5 - cy) / R)) * k_
    GROUND[y0:y1, x0:x1, :3] += (DARK - GROUND[y0:y1, x0:x1, :3]) * m[..., None]
write_png(os.path.join(ART, "Ground.png"), np.clip(np.round(GROUND), 0, 255).astype(np.uint8)[::-1])
ground_picture.image = bpy.data.images.load(os.path.join(ART, "Ground.png"))
ground_picture.image.alpha_mode = "CHANNEL_PACKED"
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
    SP = PARK
    sz = ground(*SP)
    render_preview(p + "_land", [((SP[0] - tx * 14, SP[1] - ty * 14, sz + 4), (SP[0] + tx * 12, SP[1] + ty * 12, sz + 1), 26),
                                 ((0, -300, 230), (0, -10, 0), 32)], (1100, 700))
