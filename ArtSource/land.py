"""The shape of the country: roads, lots for the settlements, heights, the road's surface. Only numbers, no models.

World is 1600 m wide: a main road runs once around, rough tracks cut across a mountain pasture in the middle.
Used by world.py. Blender frame: Unity is (-x, z, -y)."""
import math, random
import numpy as np

SIZE, CHUNKS, CELLS, FINE = 1600.0, 8, 512, 8  # cells of 3.125 m; those under a road are split FINE times
STEP = SIZE / CELLS


# --- noise ------------------------------------------------------------------------
def vnoise(x, y, seed):
    """Smooth value noise in 0..1."""
    xi, yi = np.floor(x).astype(np.int64), np.floor(y).astype(np.int64)
    fx, fy = x - xi, y - yi
    fx, fy = fx * fx * fx * (fx * (fx * 6 - 15) + 10), fy * fy * fy * (fy * (fy * 6 - 15) + 10)

    def h(a, b):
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


def raw_height(x, y):
    r = np.hypot(x, y)
    h = 34 * (fbm(x / 430, y / 430, 5, 2) - .5) + 11 * (fbm(x / 120, y / 120, 3, 3) - .5) + 1.6 * (fbm(x / 26, y / 26, 9, 2) - .5)
    h = h + 23 * (1 - sstep(60, 380, r))  # the pasture lies high
    rim = sstep(600, 850, r + 130 * (fbm(x / 210, y / 210, 33, 2) - .5))  # mountains all around, nearer in some places
    return h + rim * (70 + 80 * fbm(x / 150, y / 150, 21, 3))


# --- roads ------------------------------------------------------------------------
SPACE = .5  # metres between the points of a road


def even(pts, closed):
    """The same line with points SPACE apart."""
    p = np.array(pts, float)
    if closed:
        p = np.vstack([p, p[:1]])
    run = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(p, axis=0).T))])
    n = int(round(run[-1] / SPACE))
    s = np.linspace(0, run[-1], n + 1)[:-1 if closed else None]
    return np.column_stack([np.interp(s, run, p[:, 0]), np.interp(s, run, p[:, 1])])


def spline(pts, per=60):
    """Catmull-Rom through the points."""
    p = np.array(pts, float)
    p = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    t = np.linspace(0, 1, per, endpoint=False)[:, None]
    out = [.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3) for a, b, c, d in zip(p, p[1:], p[2:], p[3:])]
    return np.vstack(out + [p[-2:-1]])


class Road:
    """half: firm half width. rough: how strong the bumps are."""

    def __init__(self, pts, closed, half, rough, smooth):
        self.p, self.closed, self.half, self.rough = even(pts, closed), closed, half, rough
        self.n = len(self.p)
        x, y = self.p.T
        h, k = raw_height(x, y), int(smooth / SPACE) | 1
        w = np.hanning(k + 2)[1:-1]
        pad = np.concatenate([h[-(k // 2):], h, h[:k // 2]]) if closed else np.concatenate([np.full(k // 2, h[0]), h, np.full(k // 2, h[-1])])
        self.h = np.convolve(pad, w / w.sum(), "valid")
        # the nearest point for each square of 8 m, as a place to start searching
        c = (np.arange(200) + .5) * 8 - SIZE / 2
        cx, cy = np.meshgrid(c, c)
        some = np.arange(0, self.n, 6)
        best = np.empty(cx.shape, np.int64)
        for j in range(200):
            best[j] = some[np.argmin((cx[j][:, None] - x[some]) ** 2 + (cy[j][:, None] - y[some]) ** 2, axis=1)]
        self.start = best

    def wrap(self, i):
        return i % self.n if self.closed else np.clip(i, 0, self.n - 1)

    def near(self, x, y):
        """Distance to the middle of the road and the index of its nearest point."""
        gx, gy = (np.clip(((v + SIZE / 2) / 8).astype(int), 0, 199) for v in (x, y))
        idx = self.start[gy, gx]
        px, py = self.p.T
        best = (px[idx] - x) ** 2 + (py[idx] - y) ** 2
        for step, reach in ((5, 30), (1, 4)):
            base = idx
            for o in range(-reach, reach + 1, step):
                i = self.wrap(base + o)
                d = (px[i] - x) ** 2 + (py[i] - y) ** 2
                m = d < best
                best, idx = np.where(m, d, best), np.where(m, i, idx)
        a, b = self.wrap(idx - 1), self.wrap(idx + 1)  # between two points
        tx, ty = px[b] - px[a], py[b] - py[a]
        l = np.maximum(np.hypot(tx, ty), 1e-6)
        along = np.clip(((x - px[idx]) * tx + (y - py[idx]) * ty) / l, -SPACE / 2, SPACE / 2)
        return np.sqrt(np.maximum(best - along ** 2, 0)), idx

    def along(self, i, span=6):
        """Direction of the road at a point."""
        a, b = self.p[self.wrap(i - span)], self.p[self.wrap(i + span)]
        d = b - a
        return d / math.hypot(*d)

    def beside(self, i, off):
        """A point off metres to the left of the middle."""
        t = self.along(i, 2)
        return self.p[self.wrap(i)] + np.array([-t[1], t[0]]) * off


# where the settlements lie on the main road, in the order of Trade.Places, as a share of the way around
SHARES = dict(Village=.62, Station=.83, Town=.10, Farm=.36)
TH = np.linspace(0, 2 * math.pi, 2881)[:-1]
RR = 430 + 66 * np.sin(2 * TH + .6) + 42 * np.sin(3 * TH + 1.9) + 9 * np.sin(7 * TH + .4)
way_ = np.concatenate([[0], np.cumsum(np.hypot(np.diff(RR * np.cos(TH)), np.diff(RR * np.sin(TH))))])
way_ = way_ / way_[-1]
# between them it winds, so that what stands on a truck has a reason to slide; beside them it runs straight
RR = RR + np.minimum.reduce([sstep(.028, .052, np.minimum(np.abs(way_ - s), 1 - np.abs(way_ - s))) for s in SHARES.values()]) * (RR / 430) ** 2 * (18.2 * np.sin(9 * TH + 4.37) + 8.5 * np.sin(22 * TH + 3.01))
MAIN = Road(np.column_stack([RR * np.cos(TH), RR * np.sin(TH)]), True, 4.7, .85, 190)


def at_share(f):
    return int(f * MAIN.n) % MAIN.n


FORKS = {k: at_share(SHARES[k] + d) for k, d in dict(Village=.030, Town=-.030, Farm=.030).items()}


def track(i, *more):
    """Leaves the main road at a right angle and climbs through the points."""
    a, t = MAIN.p[i], MAIN.along(i)
    inside = np.array([-t[1], t[0]]) * (1 if np.dot([-t[1], t[0]], -a) > 0 else -1)
    return spline([a, a + inside * 45] + [np.array(m, float) for m in more])


def bend(i, turn, r):
    """A point r metres from the middle, turned from the direction of a fork."""
    a = math.atan2(*MAIN.p[i][::-1]) + math.radians(turn)
    return r * math.cos(a), r * math.sin(a)


V, T, F = FORKS["Village"], FORKS["Town"], FORKS["Farm"]
U = MAIN.p[T] - MAIN.p[V]
U = U / math.hypot(*U)  # straight past the settlement in the middle
HILL = Road(np.vstack([track(V, bend(V, 13, 300), bend(V, -9, 200), bend(V, 5, 110), -U * 42, (0, 0))[:-1], track(T, bend(T, -13, 300), bend(T, 9, 200), bend(T, -5, 110), U * 42, (0, 0))[::-1]]), False, 3.0, 1, 170)
fork = int(HILL.near(np.array([-U[0] * 24]), np.array([-U[1] * 24]))[1][0])
SPUR = Road(track(F, bend(F, 12, 300), bend(F, -11, 205), bend(F, 8, 105), HILL.p[fork] + np.array(bend(F, 0, 22)), HILL.p[fork]), False, 3.0, 1, 170)


def level(road, i):
    """No slope where a settlement lies, so its yard and the road are one."""
    s = np.abs(np.arange(road.n) - i)
    s = (np.minimum(s, road.n - s) if road.closed else s) * SPACE
    road.h = road.h + (road.h[i] - road.h) * (1 - sstep(17, 170, s))


for share in SHARES.values():
    level(MAIN, at_share(share))


def meet(road, at_start, other, i):
    """Brings the end of a road to the height of the one it joins."""
    s = np.arange(road.n) * SPACE if at_start else (road.n - 1 - np.arange(road.n)) * SPACE
    w = 1 - sstep(8, 190, s)
    road.h = road.h + (other.h[i] - road.h[0 if at_start else -1]) * w


meet(HILL, True, MAIN, V)
meet(HILL, False, MAIN, T)
level(HILL, HILL.near(np.array([0.]), np.array([0.]))[1][0])
meet(SPUR, True, MAIN, F)
meet(SPUR, False, HILL, fork)
ROADS = [MAIN, HILL, SPUR]


def nearest(x, y):
    """The road one is on or beside: which, distance to its middle, index, and distance to its edge (below 0 on it)."""
    which, dist, index, edge = np.zeros(x.shape, int), np.full(x.shape, 1e9), np.zeros(x.shape, int), np.full(x.shape, 1e9)
    for k, road in enumerate(ROADS):
        d, i = road.near(x, y)
        m = d - road.half < edge
        which[m], dist[m], index[m], edge[m] = k, d[m], i[m], (d - road.half)[m]
    return which, dist, index, edge


# --- flat ground for buildings --------------------------------------------------------
class Lot:
    """Beside a road, on the side away from the middle of the world (out = 1) or the other. Its front faces the road.
    half: half its size along and across the road; ease: how wide the slope around it is."""

    def __init__(self, road, i, out=1, half=(10.5, 10), gap=10.1, ease=11, turn=0):
        t = road.along(i, 12)
        c = road.p[road.wrap(i)]
        if np.dot([t[1], -t[0]], c) * out < 0:
            t = -t
        self.i, self.road, self.half, self.ease = road.wrap(i), road, half, ease
        self.at = c + np.array([t[1], -t[0]]) * (road.half + gap)
        a = math.radians(turn)
        self.x, self.y = t[0] * math.cos(a) - t[1] * math.sin(a), t[0] * math.sin(a) + t[1] * math.cos(a)
        self.h = float(road.h[self.i]) - .06

    def outside(self, x, y):
        """Distance outside its rectangle, 0 inside."""
        a = np.abs((x - self.at[0]) * self.x + (y - self.at[1]) * self.y) - self.half[0]
        b = np.abs((x - self.at[0]) * self.y - (y - self.at[1]) * self.x + (1.0 if self.half[1] == 10 else 0)) - self.half[1]
        return np.hypot(np.maximum(a, 0), np.maximum(b, 0))

    def pose(self):
        """For Unity."""
        return dict(x=round(float(-self.at[0]), 3), y=round(self.h, 3), z=round(float(-self.at[1]), 3), yaw=round(math.degrees(math.atan2(self.y, -self.x)), 2))


LOTS = [Lot(MAIN, at_share(SHARES[k])) for k in ("Village", "Station", "Town", "Farm")]
pasture = HILL.near(np.array([0.]), np.array([0.]))[1][0]
# not on the side where the other track comes in
LOTS.append(next(l for l in (Lot(HILL, pasture, 1), Lot(HILL, pasture, -1)) if np.dot(l.at - HILL.p[pasture], bend(F, 0, 1)) < 0))

# homes: which settlement they belong to, metres along the road from it, side, turned by, kind of house
HOMES = []


def home(road, i, out, gap, turn, kind):
    HOMES.append((Lot(road, i, out, (5.2, 4.8), gap + 4.8, 7, turn), kind))


def homes(place, *rows):
    for metres, out, gap, turn, kind in rows:
        l = LOTS[place]
        home(l.road, l.i + int(metres / SPACE), out, gap, turn, kind)


homes(0, (34, 1, 7, 8, "House_B"), (-31, 1, 9, -12, "House_A"), (52, 1, 11, -6, "House_A"), (-12, -1, 8, 5, "House_C"), (14, -1, 10, -9, "House_B"))
homes(2, (30, 1, 5, 0, "House_C"), (46, 1, 5, 0, "House_A"), (-30, 1, 5, 0, "House_B"), (-47, 1, 6, 4, "House_C"), (0, -1, 6, 0, "House_A"), (18, -1, 6, 3, "House_C"), (-19, -1, 6, -3, "House_B"))
homes(3, (38, 1, 12, 14, "House_A"))
homes(4, (27, 1, 8, 10, "House_D"), (-28, -1, 7, -8, "House_D"))
for f, out, kind in ((.225, 1, "House_A"), (.47, -1, "House_B"), (.545, 1, "House_C"), (.72, -1, "House_A"), (.93, 1, "House_B")):  # alone by the road
    home(MAIN, at_share(f), out, 9, 10, kind)
PADS = LOTS + [h for h, _ in HOMES]


def lot(x, y):
    """Distance outside the nearest settlement."""
    return np.minimum.reduce([l.outside(x, y) for l in LOTS])


def built(x, y):
    """The same for everything that has been built on."""
    return np.minimum.reduce([l.outside(x, y) for l in PADS])


def height(x, y):
    base = raw_height(x, y)
    h, edge = base, np.full(x.shape, 1e9)
    for road in ROADS[::-1]:  # the main road last, so it stays whole where the others join
        d, i = road.near(x, y)
        e = d - road.half
        w = 1 - sstep(1.4, 14 + 2.2 * np.abs(base - road.h[i]), e)
        h = h * (1 - w) + (road.h[i] - .06) * w
        edge = np.minimum(edge, e)
    for l in PADS:
        far = l.outside(x, y)
        near = far < l.ease + 60
        rise = np.abs(h[near] - l.h)
        p = (1 - sstep(0, l.ease + 1.8 * rise, far[near])) * sstep(.2, 3.2, edge[near])
        h[near] = h[near] * (1 - p) + l.h * p
    return h


lin = np.linspace(-SIZE / 2, SIZE / 2, CELLS + 1)
GX, GY = np.meshgrid(lin, lin)
GH = height(GX, GY)
SLOPE_Y, SLOPE_X = np.gradient(GH, STEP)


def grid(g, x, y):
    """A value of the grid between its points."""
    u, v = np.clip((x + SIZE / 2) / STEP, 0, CELLS - 1e-6), np.clip((y + SIZE / 2) / STEP, 0, CELLS - 1e-6)
    i, j = u.astype(int), v.astype(int)
    u, v = u - i, v - j
    return (g[j, i] * (1 - u) + g[j, i + 1] * u) * (1 - v) + (g[j + 1, i] * (1 - u) + g[j + 1, i + 1] * u) * v


def ground(x, y):
    """Height of the surface as it is cut into triangles, without the road's own shape."""
    x, y = np.asarray(x, float), np.asarray(y, float)
    u, v = np.clip((x + SIZE / 2) / STEP, 0, CELLS), np.clip((y + SIZE / 2) / STEP, 0, CELLS)
    i, j = np.minimum(u.astype(int), CELLS - 1), np.minimum(v.astype(int), CELLS - 1)
    u, v = u - i, v - j
    a, b, c, d = GH[j, i], GH[j, i + 1], GH[j + 1, i + 1], GH[j + 1, i]
    return np.where(u >= v, a + (b - a) * u + (c - b) * v, a + (c - d) * u + (d - a) * v)


# --- road surface ---------------------------------------------------------------------
rng = random.Random(11)
HOLES, PUDDLES, HUMPS = [], [], []  # (x, y, radius, depth), same, (road, index, height)
ROUGH = 0  # where the first holes of the main road begin


def plain(p, room):
    """Away from the settlements, where people walk and park, and from the junctions."""
    x, y = np.array([p[0]]), np.array([p[1]])
    on = sum(bool(r.near(x, y)[0][0] < r.half + 9) for r in ROADS)
    return float(lot(x, y)[0]) > 9 + room and on < 2


# stretches of about 60 m: the main road has as many smooth ones as bad ones, the tracks hardly any
for k, (road, kinds) in enumerate(((MAIN, "smooth holes hump smooth holes puddle smooth hump holes"), (HILL, "smooth holes puddle holes hump holes"), (SPUR, "holes smooth holes hump puddle holes"))):
    part = 120
    for n in range(road.n // part):
        q0, kind = n * part, kinds.split()[n % len(kinds.split())]
        reach = road.half - 1.2
        if kind == "holes":
            for _ in range(8):
                p, r = road.beside(q0 + rng.randrange(8, 112), rng.choice((-1, 1)) * rng.uniform(.3, reach)), rng.uniform(.55, .95)
                if plain(p, 0):
                    HOLES.append((*p, r, r * rng.uniform(.14, .19) if k == 0 else r * rng.uniform(.15, .20)))
                    ROUGH = ROUGH or q0
        elif kind == "hump":
            q = q0 + rng.randrange(30, 90)
            if plain(road.p[q], 0):
                HUMPS.append((k, q, rng.uniform(.10, .15)))
        elif kind == "puddle":
            for lo, hi in ((12, 44), (72, 108)):
                p = road.beside(q0 + rng.randrange(lo, hi), rng.choice((-1, 1)) * rng.uniform(.5, reach - .6))
                if plain(p, 2):
                    PUDDLES.append((*p, rng.uniform(1.5, 1.9), .16))


def close(list_, x, y, room=0):
    """Those that can matter to any of these points."""
    if not x.size:
        return []
    x0, x1, y0, y1 = x.min() - room, x.max() + room, y.min() - room, y.max() + room
    return [h for h in list_ if x0 - h[2] < h[0] < x1 + h[2] and y0 - h[2] < h[1] < y1 + h[2]]


def pits(x, y):
    """Depth of holes and puddles, metres."""
    h = np.zeros(x.shape)
    for px, py, r, depth in close(HOLES + PUDDLES, x, y):
        q = np.hypot(x - px, y - py) / r
        h = np.maximum(h, depth * (1 - sstep(.30, 1.0, q)))
    return h


def ruts(which, d):
    """Distance to the nearest line that wheels follow: two lanes on the main road, one on a track."""
    return np.where(which == 0, np.minimum(np.abs(d - 1.35), np.abs(d - 3.05)), np.abs(d - .86))


def surface(x, y):
    """Height of the road's own shape above the smooth terrain."""
    which, d, _, edge = nearest(x, y)
    rough = np.array([r.rough for r in ROADS])[which]
    mask, calm = 1 - sstep(-.4, .5, edge), sstep(2, 8, lot(x, y))
    h = .095 * (fbm(x / 1.9, y / 1.9, 120, 2) - .5) + .13 * (fbm(x / 6.5, y / 6.5, 130, 2) - .5)
    h = (h - .035 * np.exp(-(ruts(which, d) / .30) ** 2) * (.5 + fbm(x / 14, y / 14, 140, 2))) * rough
    for k, q, rise in HUMPS:
        c, t = ROADS[k].p[q], ROADS[k].along(q, 2)
        along, across = (x - c[0]) * t[0] + (y - c[1]) * t[1], (y - c[1]) * t[0] - (x - c[0]) * t[1]
        h = h + rise * np.exp(-(along / .62) ** 2) * (np.abs(across) < 7) * (np.abs(along) < 4)
    return (h - pits(x, y)) * mask * calm


if __name__ == "__main__":
    for name, r in zip(("main", "hill", "spur"), ROADS):
        g = np.abs(np.diff(r.h)) / SPACE
        t = np.unwrap(np.arctan2(*(np.roll(r.p, -20, 0) - r.p).T[::-1]))[:-40]
        turn = 20 * SPACE / np.maximum(np.abs(t[20:] - t[:-20]), 1e-6)
        print(f"{name}: tightest bend {turn.min():.0f} m, below 90 m on {np.mean(turn < 90) * 100:.0f} %, below 150 m on {np.mean(turn < 150) * 100:.0f} %")
        print(f"{name}: {r.n * SPACE:.0f} m, height {r.h.min():.1f}..{r.h.max():.1f}, steepest {g.max() * 100:.1f} %, above 10 % on {np.mean(g > .10) * 100:.0f} %")
    names = ("Village", "Station", "Town", "Farm", "Pasture")
    for n, l in zip(names, LOTS):
        print(n, np.round(l.at, 1), round(l.h, 1))
    s = [LOTS[k].i * SPACE for k in range(4)]
    print("along the road", [round((s[(k + 1) % 4] - s[k]) % (MAIN.n * SPACE)) for k in range(4)], "holes", len(HOLES), "puddles", len(PUDDLES), "humps", len(HUMPS), "rough from", ROUGH)
    ov = [(i, j) for i in range(len(PADS)) for j in range(i) if np.hypot(*(PADS[i].at - PADS[j].at)) < max(PADS[i].half) + max(PADS[j].half) + 1]
    print("overlapping", ov, "pads on a road", [i for i, l in enumerate(PADS) if any(r.near(*l.at[:, None])[0][0] < r.half + min(l.half) for r in ROADS)])
