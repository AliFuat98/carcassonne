"""The house of the highlands, used for homes and for the pasture's own chalet."""
from build import *

LOGS = ("ochre:-1@wood", "ochre@wood", "umber:2@wood", "ochre:-1@wood")
SHINGLES = ("umber:2@wood", "umber:1@wood", "taupe:-1@wood", "umber:1@wood")


def highland(s, X, F, B, x=0., y=0.):
    a, b = len(s.solid), len(s.detail)
    holes = [(-.62, .62, -1, 2.24), (X * .62 - .55, X * .62 + .55, .98, 1.92), (-X * .62 - .55, -X * .62 + .55, .98, 1.92)]
    s.walls(-X, X, F, B, -.3, 2.5, "stone:-1")
    s.detail.extend(masonry(F, -X - .04, X + .04, 0, 2.5, STONES, s.rng, -1, .29, .56, holes))
    s.detail.extend(masonry(B, -X - .04, X + .04, 0, 2.5, STONES, s.rng, 1, .40, .85))
    for u, e in ((-X, -1), (X, 1)):
        s.detail.extend(masonry(u, F - .04, B + .04, 0, 2.5, STONES, s.rng, e, .31, .64, axis="X"))
    s.turned((0, F, 0), 0, s.door, 0, 1.0, 2.0, "umber:1@wood")
    for e in (-1, 1):
        s.turned((0, F - .02, 0), 0, s.window, e * X * .62, 1.45, .85, .80, "cream:2@paint", "wine")
    # logs
    r, n, Z = .135, 9, 2.52
    s.walls(-X + .06, X - .06, F + .06, B - .06, 2.4, Z + n * r * 1.86, "umber@wood")
    s.logs(-X + .08, X - .08, F + .08, B - .08, Z, n, r, LOGS, [(-.60, .60, 2.4, 4.62)])
    s.turned((0, F - .06, 2.55), 0, s.door, 0, .95, 1.98, "wine", True)
    for e in (-1, 1):
        s.turned((0, F - .10, 0), 0, s.window, e * X * .58, 3.75, .85, 1.0, "cream:2@paint", "wine")
        s.turned((e * (X + .10), (F + B) / 2, 0), e * 90, s.window, 0, 3.75, .80, 1.0, "cream:2@paint", "wine")
    top = Z + n * r * 1.86
    # balcony along the front
    d = 1.15
    for k in range(6):
        s.add(box("balf", (0, F - .10 - (k + .5) * d / 6, 2.50), (2 * X - .1, d / 6 - .012, .05), ("ochre@wood", "ochre:1@wood")[k % 2], .006, 1))
    for u in np.linspace(-X + .2, X - .2, 5):
        s.add(box("balb", (u, F - .50, 2.42), (.13, 1.3, .13), "umber@wood", .012, 1))
        s.trim(box("bals", (u, F - .42, 2.06), (.09, .09, .95), "umber@wood", .01, 1, rot=(42, 0, 0)))
        s.trim(box("balp", (u, F - d - .04, 3.02), (.10, .10, 1.05), "umber@wood", .012, 1))
    s.add(box("balr", (0, F - d - .04, 3.52), (2 * X, .13, .07), "ochre@wood", .015, 1))
    s.trim(box("balr", (0, F - d - .04, 2.68), (2 * X - .1, .07, .07), "ochre@wood", .01, 1))
    m = round((2 * X - .3) / .20)
    for k in range(m):  # cut-out boards
        s.trim(box("balk", (-X + .15 + (k + .5) * (2 * X - .3) / m, F - d - .04, 3.09), (.135, .03, .80), LOGS[k % 2], .008, 1))
    for e in (-1, 1):
        s.trim(box("balr", (e * (X - .05), F - d / 2 - .05, 3.52), (.10, d, .07), "ochre@wood", .012, 1))
        for k in range(4):
            s.trim(box("balk", (e * (X - .05), F - .2 - k * .24, 3.07), (.03, .135, .84), LOGS[k % 2], .008, 1))
    # roof that reaches over the balcony
    over, my, RZ = 1.05, (F + B) / 2, top + 1.75
    drop = (RZ - top) / (my - F) * over
    for u in (-X + .10, X - .10):
        s.add(prism("gable", [(F, top), (B, top), (my, RZ)], u - .05, u + .05, "umber:1@wood"))
        e = 1 if u > 0 else -1
        s.planks(u + e * .05, F + .1, B - .1, top, RZ, LOGS[:3], e, "X", lambda v: RZ - .05 - abs(v - my) * (RZ - top) / (my - F))
    for q, e in ((F, -1), (B, 1)):
        s.boards(-X - .7, X + .7, q + e * over, top - drop + .06, my, RZ + .06, SHINGLES, 8)
    for e in (-1, 1):
        s.trim(box("ridgeb", (0, my + e * .10, RZ + .155), (2 * X + 1.5, .26, .035), "umber:2@wood", .006, 1, rot=(-e * 31, 0, 0)))
        for k in range(5):  # stones that hold the boards down
            u, t = -X + .2 + k * (2 * X - .4) / 4 + s.rng.uniform(-.15, .15), .74
            p = my + e * t * (my - F + over)
            z = RZ + .06 - t * (RZ - top + drop)
            s.trim(blob("hold", (u, p, z + .19), (.17, .14, .09), STONES[k % 6] + "@rock", 1, rot=(-e * 30, 0, s.rng.uniform(0, 90))))
        s.trim(box("holdl", (0, my + e * .80 * (my - F + over), RZ + .06 - .80 * (RZ - top + drop) + .17), (2 * X + 1.3, .09, .08), "umber@wood", .012, 1, rot=(-e * 30, 0, 0)))
    s.chimney(-X * .45, my + .6, RZ - .7, RZ + .75, 1)
    s.firewood(-X + .25, -.95, F - .30, .80)
    for o in s.solid[a:] + s.detail[b:]:
        place(o, (x, y, 0))
