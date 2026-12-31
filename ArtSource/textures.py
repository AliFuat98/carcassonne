"""The one texture sheet every model shares. Run: blender -b -P ArtSource/textures.py -- [--preview path]

Surfaces_Mask.png    R metallic, G occlusion, B painted tone (0.5 = unchanged), A smoothness
Surfaces_Normal.png  tangent space, OpenGL (Y+)

A 4 x 4 grid of 512 px tiles, SURFACES[0] at the top left. Unity cuts the sheet into a texture array, so each tile
repeats in both directions without its neighbours bleeding in. The sheet has no colour of its own: colour is painted
on the vertices from the palette (lib.py), and the tone channel only makes it a little lighter or darker."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

N = 512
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
    for k, (a, b) in enumerate(pts):
        dx, dy = (X - a + .5) % 1 - .5, (Y - b + .5) % 1 - .5
        d = np.hypot(dx * sx, dy * sy) * side
        near = d < d1
        d2 = np.where(near, d1, np.minimum(d2, d))
        d1 = np.where(near, d, d1)
        who[near] = k
    return d1, d2, who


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


def surface(height, tone, smooth, metal=0.0, relief=1.0, hollow=1.0):
    """height in tile widths / 100. Occlusion comes from how far a point lies under its surroundings."""
    height = np.broadcast_to(height, (N, N)) + 0.0
    k = relief * N / 100 / 2
    dx, dy = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) * k, (np.roll(height, 1, 0) - np.roll(height, -1, 0)) * k
    n = np.stack([-dx, -dy, np.ones((N, N))], -1)
    n /= np.linalg.norm(n, axis=-1, keepdims=True)
    ao = 1 - np.clip((blur(height, 9) - height) * hollow * relief, 0, .55)
    full = lambda v: np.broadcast_to(v, (N, N))
    return np.stack([full(metal), ao, .5 + np.clip(full(tone), -1, 1) * .5, np.clip(full(smooth), 0, 1)], -1), n * .5 + .5


def flat():
    return surface(0, .10 * clouds(3, 3, 1), .16)


def paint():
    c = clouds(2, 2, 10, 3)
    return surface(.10 * c, .15 * c, .42 + .05 * c)


def metal():
    lines = clouds(3, 90, 20, 2)
    c = clouds(4, 4, 22)
    return surface(.07 * lines + .1 * c, .14 * lines + .22 * c, .56 + .10 * c, .85)


def wood():
    y = Y + .022 * clouds(2, 2, 30, 2)
    grain, wide = clouds(3, 60, 31, 2, y), clouds(2, 10, 34, 2, y)
    line = step(.35, .95, clouds(2, 26, 36, 1, y))
    return surface(.22 * wide + .16 * grain - .35 * line, .30 * wide + .14 * grain - .34 * line, .20 - .06 * line)


def fabric():
    a, b = np.sin(2 * math.pi * X * 56), np.sin(2 * math.pi * Y * 56)
    weave = np.maximum(a * (b > 0), -a * (b <= 0)) * .5 + .5 * np.abs(b)
    c = clouds(4, 4, 40)
    return surface(.10 * weave + .55 * c, .10 * (weave - .5) + .24 * c, .06, hollow=.6)


def leather():
    d1, d2, who = cells(400, 50)
    pebble = step(0, .5, d2 - d1)
    c = clouds(3, 3, 51)
    return surface(.055 * pebble + .4 * c, .05 * (pebble - .7) + .18 * c, .30 + .06 * pebble, hollow=.8)


def rubber():
    c = clouds(5, 5, 60)
    return surface(.14 * c + .05 * clouds(40, 40, 61, 1), .16 * c, .20 + .05 * c)


def plaster():
    h, tone, _ = dabs(420, 70, .16, .035, dome=.25)
    h, tone = blur(h, 2.0), blur(tone, 2.5)
    c = clouds(3, 3, 71)
    return surface(.28 * h + .30 * c, .10 * tone + .24 * c, .08, hollow=.5)


def leaves():
    h, tone, spine = dabs(620, 80, .062, .027)
    low = blur(h, 7)
    h = blur(h, 1.1)
    return surface(1.8 * h, .20 * tone + 1.2 * (h - low) - .07 * step(.22, .05, spine), .10, hollow=1.6)


def bark():
    y = Y + .03 * clouds(3, 3, 90, 2)
    ridge = step(-.55, .35, clouds(4, 18, 91, 2, y))
    c = clouds(4, 8, 95)
    return surface(1.4 * ridge + .4 * c, .46 * (ridge - .7) + .20 * c, .07)


def rock():
    d1, d2, who = cells(16, 100, 1, 1.35)
    lift = np.random.default_rng(3).uniform(-1, 1, 16)[who]
    c, layers = clouds(3, 3, 102, 4), clouds(2, 12, 107, 2, Y + .05 * clouds(2, 2, 109, 2))
    face = blur(lift, 14)
    crack = step(.93, 1, 1 - np.abs(clouds(3, 4, 103, 2)) * 2.2) * step(-.1, .4, clouds(3, 3, 105, 1))
    return surface(1.3 * face + .9 * c + .5 * layers - 1.0 * crack, .24 * face + .24 * c + .12 * layers - .30 * crack, .12 + .05 * face, hollow=.7)


def concrete():
    # also the bare earth and the road, so nothing big in it that would show as a pattern from afar
    d, _, who = cells(784, 110)
    r = np.random.default_rng(112)
    size = np.where(r.random(784) < .45, r.uniform(.12, .30, 784), 1e-3)[who]
    grit = np.clip(1 - (d / size) ** 2, 0, 1) ** .5 * np.minimum(size / .3, 1)  # small round pebbles, half sunk
    c = clouds(9, 9, 111, 3)
    return surface(.14 * c + .20 * blur(grit, 1.0), .15 * c + .08 * grit, .10)


def skin():
    c = clouds(4, 4, 120, 2)
    return surface(.12 * c, .10 * c, .30)


def ceramic():
    c = clouds(3, 3, 130, 2)
    return surface(.03 * c, .07 * c, .74)


def knit():
    col, row = 16, 22
    x, y = X * col % 1 - .5, (Y * row + np.abs(X * col % 1 - .5) * 1.1) % 1 - .5  # rows of small V shapes
    stitch = np.clip(1 - (np.abs(y) * 2.1) ** 2.2, 0, 1) * np.clip(np.abs(x) * 7, 0, 1) * np.clip((.5 - np.abs(x)) * 9, 0, 1)
    c = clouds(4, 4, 140)
    return surface(1.0 * stitch + .3 * c, .38 * (stitch - .55) + .18 * c, .05, hollow=.8)


def ground():
    h, tone, _ = dabs(900, 150, .050, .014, dome=.5)
    h, tone = blur(h, 2.0), blur(tone, 2.0)
    c = clouds(9, 9, 151, 3)
    return surface(.62 * h + .4 * c, .20 * tone + .16 * c, .05, hollow=.9)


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


as8 = lambda a: np.clip(np.round(a * 255), 0, 255).astype(np.uint8)
write_png(os.path.join(ART, "Surfaces_Mask.png"), as8(sheet(masks)))
write_png(os.path.join(ART, "Surfaces_Normal.png"), as8(sheet(normals)))

p = arg("--preview")
if p:
    names = ["cream", "rust", "stone", "ochre", "teal", "terra", "ink", "cream", "olive", "umber", "stone", "taupe", "terra", "cream", "wine", "moss"]
    sun = np.array([-.5, .45, .74])
    tiles = []
    for m, n, name in zip(masks, normals, names):
        light = np.clip((n * 2 - 1) @ sun, 0, 1)
        col = srgb_lin(swatch(name))[None, None] * (m[..., 1:2] * .38 + light[..., None] * .85) * (.55 + .9 * m[..., 2:3])
        tiles.append(np.clip(col, 0, 1) ** (1 / 2.2))
    write_png(p, as8(sheet(tiles)))
