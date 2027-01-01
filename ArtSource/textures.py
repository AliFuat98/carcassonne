"""The one texture sheet every model shares. Run: blender -b -P ArtSource/textures.py -- [--preview path]

Surfaces_Mask.png    R metallic, G occlusion, B painted tone (0.5 = unchanged), A smoothness
Surfaces_Normal.png  tangent space, OpenGL (Y+)

A 4 x 4 grid of 1024 px tiles, SURFACES[0] at the top left. Unity cuts the sheet into a texture array, so each tile
repeats in both directions without its neighbours bleeding in. The sheet has no colour of its own: colour is painted
on the vertices from the palette (lib.py), and the tone channel only makes it a little lighter or darker.

Each surface is made in three sizes: a calm large change, the thing itself (weave, grain, pebbles), and wear that only
shows from close by: scratches, pores, smudges. The last lives mostly in the smoothness, so nothing looks noisy from afar.
Light and shadow never belong in here."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

N = 1024
PX = N / 512  # sizes in pixels below were chosen on 512
Y, X = np.mgrid[0:N, 0:N] / N  # Y runs down the picture


def noise(px, py, seed, y=None):
    """Smooth seamless noise with about px by py blobs, 0..1. Filtered white noise, so no grid shows through.
    y bends the picture: the rows to read it from, 0..1."""
    f = np.fft.fftfreq(N) * N
    keep = np.exp(-((f[None, :] / px) ** 2 + (f[:, None] / py) ** 2) * 2)
    a = np.real(np.fft.ifft2(np.fft.fft2(np.random.default_rng(seed).normal(size=(N, N))) * keep))
    a = np.clip((a - a.mean()) / a.std() / 5 + .5, 0, 1)
    if y is None:
        return a
    r = (y % 1) * N
    i = np.floor(r).astype(int)
    col = np.arange(N)[None, :]
    return a[i % N, col] * (1 - (r - i)) + a[(i + 1) % N, col] * (r - i)


def clouds(px, py, seed, octaves=3, y=None):
    """Layered noise around 0, roughly -1..1."""
    s = sum(.5 ** o * (noise(px * 2 ** o, py * 2 ** o, seed + o, y) - .5) for o in range(octaves))
    return np.clip(s / s.std() / 2.4, -1, 1)


def step(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def cells(n, seed, sx=1.0, sy=1.0):
    """Distance to the nearest and second nearest of n points, and which one is nearest. Tiles."""
    r = np.random.default_rng(seed)
    side = int(round(n ** .5))
    pts = [((i + r.uniform(.12, .88)) / side, (j + r.uniform(.12, .88)) / side) for i in range(side) for j in range(side)]
    d1, d2, who = np.full((N, N), 9.0), np.full((N, N), 9.0), np.zeros((N, N), int)
    R = min(N // 2, int(2.3 * N / side))
    off = np.arange(-R, R)
    for k, (a, b) in enumerate(pts):
        cx, cy = int(a * N), int(b * N)
        w = np.ix_((cy + off) % N, (cx + off) % N)
        d = np.hypot((off[None, :] + cx - a * N) * sx, (off[:, None] + cy - b * N) * sy) / N * side
        o1, o2 = d1[w], d2[w]
        near = d < o1
        d2[w] = np.where(near, o1, np.minimum(o2, d))
        d1[w] = np.where(near, d, o1)
        o = who[w]
        o[near] = k
        who[w] = o
    return d1, d2, who


def specks(n, seed, low, high, share=.5):
    """Round spots of different sizes, 1 in the middle. low, high: radius as a share of the room each has."""
    d, _, who = cells(n, seed)
    r = np.random.default_rng(seed + 1)
    size = np.where(r.random(len(np.unique(who))) < share, r.uniform(low, high, len(np.unique(who))), 1e-3)[who]
    return np.clip(1 - (d / size) ** 2, 0, 1) ** .5


def scratches(count, seed, length, turn=None, bend=.6, soft=.55, wander=0):
    """Hair-thin lines that fade at both ends, 0..1. turn: the way most of them run, else any. With wander they are cracks."""
    r = np.random.default_rng(seed)
    out = np.zeros((N, N))
    for _ in range(count):
        n = int(length * r.uniform(.3, 1.2) * N * 1.4) + 4
        s = np.linspace(0, 1, n)
        a = (r.uniform(0, math.pi) if turn is None else turn + r.normal(0, .16)) + bend * r.normal() * (s - .5)
        if wander:  # a jagged way with a sharp turn here and there
            a = a + np.cumsum(r.normal(0, wander, n) * (r.random(n) < .06)) * .5 + np.repeat(r.normal(0, wander, n // 9 + 1), 9)[:n]
        x, y = r.uniform(0, N) + np.cumsum(np.cos(a)) / 1.4, r.uniform(0, N) + np.cumsum(np.sin(a)) / 1.4
        ink = r.uniform(.3, 1) * np.sin(s * math.pi) ** .6 / 1.4
        i, j = np.floor(x).astype(int), np.floor(y).astype(int)
        fx, fy = x - i, y - j
        for dx, dy, w in ((0, 0, (1 - fx) * (1 - fy)), (1, 0, fx * (1 - fy)), (0, 1, (1 - fx) * fy), (1, 1, fx * fy)):
            np.add.at(out, ((j + dy) % N, (i + dx) % N), ink * w)
    return np.clip(blur(out, soft) * 1.7, 0, 1)


def grain(seed, size=300):
    """The finest unevenness, about -1..1."""
    return clouds(size, size, seed, 1)


def dabs(count, seed, length, width, turn=None, dome=.6):
    """Overlapping leaf-shaped strokes. Returns height, a random value per stroke, and the distance from its spine."""
    r = np.random.default_rng(seed)
    h, tone, spine = np.zeros((N, N)), np.zeros((N, N)), np.ones((N, N))
    R = int(length * N) + 2
    gy, gx = np.mgrid[-R:R + 1, -R:R + 1] / N
    for k in range(count):
        a = r.uniform(0, 2 * math.pi) if turn is None else turn + r.normal(0, .35)
        s = r.uniform(.7, 1.15)
        u, v = (gx * math.cos(a) + gy * math.sin(a)) / (length * s), (-gx * math.sin(a) + gy * math.cos(a)) / (width * s)
        body = 1 - np.abs(v) / np.clip(1 - u * u, 1e-3, 1) ** .8  # pointed at both ends
        m = (body > 0) & (np.abs(u) < 1)
        cx, cy = r.integers(0, N, 2)
        iy, ix = (np.arange(-R, R + 1) + cy) % N, (np.arange(-R, R + 1) + cx) % N
        w = np.ix_(iy, ix)
        layer = k / count + dome * (np.clip(body, 0, 1) ** .7) * .35 - .10 * u
        for target, value in ((tone, np.full(m.shape, r.uniform(-1, 1))), (spine, np.abs(v)), (h, layer)):
            part = target[w]
            part[m] = value[m]
            target[w] = part
    return h, tone, spine


def blur(a, px):
    k = np.exp(-((np.fft.fftfreq(N) * N)[:, None] ** 2 + (np.fft.fftfreq(N) * N)[None, :] ** 2) / (2 * px * px))
    return np.real(np.fft.ifft2(np.fft.fft2(a) * np.fft.fft2(k / k.sum())))


def surface(height, tone, smooth, metal=0.0, relief=1.0, hollow=1.0, cavity=5.0):
    """height in tile widths / 100. Occlusion comes from how far a point lies under its surroundings, wide and close by."""
    height = np.broadcast_to(height, (N, N)) + 0.0
    k = relief * N / 100 / 2
    dx, dy = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * k, (np.roll(height, 1, 0) - np.roll(height, -1, 0)) * k
    n = np.stack([-dx, -dy, np.ones((N, N))], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    ao = 1 - np.clip((blur(height, 9 * PX) - height) * hollow * relief, 0, .55)
    ao *= 1 - np.clip((blur(height, 1.6 * PX) - height) * cavity * hollow * relief, 0, .35)
    full = lambda v: np.broadcast_to(v, (N, N))
    return np.stack([full(metal), ao, .5 + np.clip(full(tone), -1, 1) * .5, np.clip(full(smooth), 0, 1)], -1), n * .5 + .5


def flat():
    # card, chalk, print: hardly anything but its fibres
    g = grain(2)
    fibre = scratches(500, 3, .03, bend=2)
    return surface(.012 * g + .010 * fibre, .10 * clouds(3, 3, 1) + .05 * g + .05 * fibre, .16 + .05 * clouds(7, 7, 4))


def paint():
    c, smudge = clouds(2, 2, 10, 3), clouds(6, 6, 13, 3)
    peel = noise(110, 110, 14) - .5             # brushed on by hand: a slightly wavy skin
    run = clouds(70, 2, 15, 2)
    hair, deep = scratches(220, 16, .09), scratches(26, 17, .22, bend=.3, soft=.8)
    chip = step(.62, .80, .5 * clouds(34, 34, 18, 3) + .5 * clouds(3, 3, 19, 2) + .16 * grain(12, 120))   # flakes, a few together
    h = .10 * c + .045 * peel + .006 * run - .008 * hair - .030 * deep - .040 * chip
    return surface(h, .15 * c + .03 * run + .10 * hair + .16 * deep - .42 * chip, .42 + .12 * smudge + .03 * run - .12 * hair - .20 * deep - .26 * chip)


def metal():
    lines, c = clouds(3, 190, 20, 2), clouds(4, 4, 22)
    dull = step(-.1, .7, clouds(5, 5, 23, 4) + .25 * grain(24, 120))   # where it has gone blind
    hair = scratches(260, 25, .12)
    pit = step(.35, .8, clouds(60, 60, 26, 3)) * dull
    return surface(.030 * lines + .1 * c - .012 * hair - .03 * pit, .12 * lines + .18 * c + .14 * hair - .22 * dull - .20 * pit,
                   .62 + .08 * c + .05 * lines - .26 * dull - .10 * hair, .88 - .35 * dull)


def wood():
    y = Y + .022 * clouds(2, 2, 30, 2)
    knots = np.zeros((N, N))
    for kx, ky, r in ((.23, .31, .020), (.71, .78, .015)):             # the grain flows around them
        dx, dy = (X - kx + .5) % 1 - .5, (Y - ky + .5) % 1 - .5
        q = np.hypot(dx * .42, dy)
        y = y - dy * .62 * np.exp(-(q / (2.6 * r)) ** 2)
        knots = np.maximum(knots, np.exp(-(q / r) ** 2))
    fine, wide = clouds(3, 60, 31, 2, y), clouds(2, 10, 34, 2, y)
    line = step(.35, .95, clouds(2, 26, 36, 1, y))
    pores = step(.42, .85, clouds(9, 230, 37, 1, y))
    crack = step(.955, 1, 1 - np.abs(clouds(2, 9, 38, 1, y))) * step(.25, .6, clouds(3, 6, 39, 1))
    rubbed = step(.0, .8, clouds(4, 6, 33, 2))
    return surface(.22 * wide + .10 * fine - .30 * line - .045 * pores - .50 * crack - .10 * knots, .28 * wide + .13 * fine - .32 * line - .16 * pores - .5 * crack - .55 * knots,
                   .17 + .13 * rubbed - .08 * line - .06 * pores + .06 * knots)


def fabric():
    k = 104
    r = np.random.default_rng(41)
    warp, weft = r.normal(0, 1, k)[(X * k).astype(int)], r.normal(0, 1, k)[(Y * k).astype(int)]   # no thread is quite like the next
    a, b = np.sin(2 * math.pi * X * k / 2), np.sin(2 * math.pi * Y * k / 2)
    over = a * b > 0
    round_x, round_y = np.abs(np.sin(math.pi * X * k)) ** .7, np.abs(np.sin(math.pi * Y * k)) ** .7
    weave = np.where(over, round_x * (.55 + .45 * round_y), round_y * (.55 + .45 * round_x))
    c, worn = clouds(4, 4, 40), step(.1, .9, clouds(5, 5, 42, 3))
    fuzz = scratches(700, 43, .02, bend=3)
    return surface(.055 * weave + .55 * c + .008 * fuzz, .16 * (weave - .6) + .05 * np.where(over, warp, weft) + .20 * c + .07 * worn + .05 * fuzz, .05 + .07 * worn * weave, hollow=.6, cavity=3)


def leather():
    d1, d2, who = cells(1024, 50)
    pebble = step(0, .42, d2 - d1)
    each = np.random.default_rng(52).normal(0, 1, 1024)[who]
    crease = scratches(60, 53, .20, soft=1.4, bend=1.2, wander=.10)
    c, rubbed = clouds(3, 3, 51), step(-.1, .8, clouds(4, 4, 54, 3))
    return surface(.040 * pebble + .4 * c - .10 * crease + .008 * grain(55), .09 * (pebble - .7) + .025 * each + .18 * c - .22 * crease + .10 * rubbed, .22 + .10 * pebble + .16 * rubbed - .10 * crease, hollow=.8)


def rubber():
    c, dust = clouds(5, 5, 60), step(-.2, .9, clouds(6, 6, 62, 4))
    scuff = scratches(120, 63, .07, soft=.9)
    return surface(.14 * c + .014 * grain(61, 210) - .01 * scuff, .12 * c + .16 * dust + .16 * scuff + .04 * grain(64), .30 - .16 * dust + .04 * c - .06 * scuff)


def plaster():
    h, tone, _ = dabs(420, 70, .16, .035, dome=.25)
    h, tone = blur(h, 2.0 * PX), blur(tone, 2.5 * PX)
    c = clouds(3, 3, 71)
    sand = grain(72, 260)
    pit = specks(1600, 73, .08, .26, .20)
    crack = scratches(9, 74, .30, soft=.7, bend=.5, wander=.55)
    return surface(.28 * h + .30 * c + .020 * sand - .05 * pit - .16 * crack, .10 * tone + .22 * c + .07 * sand - .22 * pit - .34 * crack, .09 + .05 * clouds(6, 6, 76) + .05 * h, hollow=.5, cavity=7)


def leaves():
    # No drawn leaves: a tree is one calm shape, with soft patches of light and dark.
    c, soft = clouds(3, 3, 80, 2), clouds(11, 11, 81, 2)
    return surface(.30 * c + .10 * soft, .13 * c + .07 * soft, .07, hollow=.5, cavity=0)


def bark():
    y = Y + .03 * clouds(3, 3, 90, 2)
    ridge = blur(step(-.8, .6, clouds(3, 11, 91, 1, y)), 2 * PX)
    c = clouds(4, 6, 95, 2)
    return surface(.65 * ridge + .3 * c, .22 * (ridge - .6) + .14 * c, .06, hollow=.6, cavity=0)


def rock():
    d1, d2, who = cells(16, 100, 1, 1.35)
    lift = np.random.default_rng(3).uniform(-1, 1, 16)[who]
    c, layers = clouds(3, 3, 102, 4), clouds(2, 12, 107, 2, Y + .05 * clouds(2, 2, 109, 2))
    face = blur(lift, 14 * PX)
    crack = np.clip(scratches(12, 103, .45, soft=1.6, bend=.5, wander=.6) + .6 * scratches(40, 105, .13, soft=.8, wander=.6), 0, 1)
    chips, sand = clouds(26, 26, 104, 4), grain(106, 330)
    pit = specks(1600, 108, .10, .34, .22)
    lichen = step(.45, .75, clouds(7, 7, 110, 4)) * step(-.6, .4, sand + chips)
    damp = step(.1, .9, -c)
    return surface(1.3 * face + .9 * c + .5 * layers - 1.0 * crack + .10 * chips + .014 * sand - .07 * pit + .02 * lichen,
                   .24 * face + .20 * c + .12 * layers - .30 * crack + .10 * chips + .07 * sand - .16 * pit + .20 * lichen, .10 + .20 * damp + .06 * chips - .08 * lichen, hollow=.7, cavity=2)


def concrete():
    # also the bare earth and the road, so nothing big in it that would show as a pattern from afar
    c, sand = clouds(8, 8, 111, 2), clouds(60, 60, 114, 2)
    return surface(.09 * c + .012 * sand, .10 * c + .05 * sand, .07, hollow=.6, cavity=0)


def skin():
    c = clouds(4, 4, 120, 2)
    d1, d2, _ = cells(3600, 121)
    pore = step(.30, .0, d1)
    return surface(.12 * c - .010 * pore, .10 * c - .05 * pore, .30 + .08 * clouds(5, 5, 122, 2) - .06 * pore)


def ceramic():
    c = clouds(3, 3, 130, 2)
    d1, d2, _ = cells(144, 131)
    craze = step(.045, .0, d2 - d1) * step(-.1, .5, clouds(3, 3, 132, 2))
    dot = specks(900, 133, .06, .16, .22)
    return surface(.03 * c - .006 * craze, .07 * c - .12 * craze - .16 * dot, .78 - .14 * step(-.1, .9, clouds(6, 6, 134, 3)) - .12 * craze)


def knit():
    col, row = 16, 22
    x, y = X * col % 1 - .5, (Y * row + np.abs(X * col % 1 - .5) * 1.1) % 1 - .5  # rows of small V shapes
    stitch = np.clip(1 - (np.abs(y) * 2.1) ** 2.2, 0, 1) * np.clip(np.abs(x) * 7, 0, 1) * np.clip((.5 - np.abs(x)) * 9, 0, 1)
    ply = np.sin(2 * math.pi * (y * 2.2 + np.abs(x) * 7)) * stitch                 # the yarn is twisted
    c, fuzz = clouds(4, 4, 140), scratches(900, 141, .02, bend=3)
    return surface(1.0 * stitch + .3 * c + .07 * ply + .02 * fuzz, .36 * (stitch - .55) + .16 * c + .10 * ply + .10 * fuzz, .05, hollow=.8, cavity=1)


def ground():
    # Grass from above: hardly more than the painted colour of the terrain, a little uneven.
    c, soft = clouds(8, 8, 151, 2), clouds(34, 34, 152, 2)
    return surface(.12 * c + .022 * soft, .09 * c + .05 * soft, .04, hollow=.5, cavity=0)


MAKE = [flat, paint, metal, wood, fabric, leather, rubber, plaster, leaves, bark, rock, concrete, skin, ceramic, knit, ground]
assert [f.__name__ for f in MAKE] == SURFACES

masks, normals = [], []
for f in MAKE:
    m, n = f()
    m[..., 2] += .5 - m[..., 2].mean()  # a surface never shifts the palette colour as a whole
    masks.append(m)
    normals.append(n)
    print(f"  {f.__name__:9} tone {m[..., 2].std():.3f} occlusion {m[..., 1].mean():.2f} smooth {m[..., 3].mean():.2f}")


def sheet(tiles):
    return np.concatenate([np.concatenate(tiles[r * 4:r * 4 + 4], 1) for r in range(4)], 0)


as8 = lambda a, step=1: np.clip(np.round(a * 255 / step) * step, 0, 255).astype(np.uint8)
# In coarser steps the files are a third of the size, and nobody sees it. Unity works out the blue of a normal map itself.
for n in normals:
    n[..., 2] = 1
write_png(os.path.join(ART, "Surfaces_Mask.png"), as8(sheet(masks), 4))
write_png(os.path.join(ART, "Surfaces_Normal.png"), as8(sheet(normals), 2))

p = arg("--preview")
if p:
    for n in normals:
        n[..., 2] = np.sqrt(np.maximum(0, 1 - ((n[..., :2] * 2 - 1) ** 2).sum(-1))) * .5 + .5
    names = ["cream", "rust", "stone", "ochre", "teal", "terra", "ink", "cream", "olive", "umber", "stone", "taupe", "terra", "cream", "wine", "moss"]
    sun = np.array([-.5, .45, .74])
    tiles = []
    for m, n, name in zip(masks, normals, names):
        light = np.clip((n * 2 - 1) @ sun, 0, 1)
        col = srgb_lin(swatch(name))[None, None] * (m[..., 1:2] * .38 + light[..., None] * .85) * (.55 + .9 * m[..., 2:3])
        tiles.append(np.clip(col, 0, 1) ** (1 / 2.2))
    write_png(p, as8(sheet(tiles)))
