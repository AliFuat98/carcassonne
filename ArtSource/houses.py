"""Homes along the roads. Run: blender -b -P ArtSource/houses.py -- [--preview path]

Each stands on its own pad of 10.4 x 9.6 m, the origin in the middle on the ground, its front toward -Y."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build import *
from highland import highland

reset()
finer()
common_style()
made = []


def close(s, name):
    made.append(finish(join(name, s.solid), 34))
    made.append(finish(join(name + "Detail", s.detail), 34))
    print("tris", name, tris(made[-2:-1]), tris(made[-1:]))


def house_a():
    """Two floors of plaster with cut stones at the corners."""
    s = Site(21)
    X, F, B = 4.0, -2.9, 3.1
    s.walls(-X, X, F, B, -.3, 5.5, "cream:1")
    s.base(-X, X, F, B, .75, [(-.62, .62, 1)])
    s.corners(-X, X, F, B, .78, 5.5)
    s.trim(box("band", (0, (F + B) / 2, 2.95), (2 * X + .10, B - F + .10, .14), "stone:1", .02, 1), box("cornice", (0, (F + B) / 2, 5.40), (2 * X + .16, B - F + .16, .16), "stone:1", .03, 1))
    s.gable_roof(-X, X, F, B, 5.45, 7.35, "cream:1@plaster")
    s.chimney(-2.4, .9, 6.0, 8.0)
    s.turned((0, F, 0), 0, s.door, 0, 1.0, 2.15, "teal")
    for x in (-2.5, 2.5):
        s.turned((0, F, 0), 0, s.window, x, 1.75, .95, 1.25, "cream:2@paint", "teal", True, 1)
        s.turned((0, F, 0), 0, s.window, x, 4.15, .90, 1.20)
    s.turned((0, F, 0), 0, s.window, 0, 4.15, .90, 1.20, "cream:2@paint", "teal", True)
    for y, a in ((X, 90), (-X, -90)):
        for x in (-1.3, 1.3):
            s.turned((y, .1, 0), a, s.window, x, 4.15, .80, 1.10)
        s.turned((y, .1, 0), a, s.window, 0, 1.75, .85, 1.15)
    for x in (-2, 2):
        s.turned((0, B, 0), 180, s.window, x, 4.15, .80, 1.10, "cream:2@paint", None)
    s.trim(prism("hood", [(F - 1.0, 2.52), (F, 2.86), (F, 2.94), (F - 1.0, 2.60)], -.95, .95, "rust"))
    for x in (-.8, .8):
        s.trim(box("hoodb", (x, F - .38, 2.36), (.08, .07, .95), "umber", .01, 1, rot=(50, 0, 0)))
    s.bench(-2.4, F - .5, 1.7)
    s.pot(.95, F - .4, .22)
    s.pot(1.45, F - .35, .17)
    close(s, "House_A")


def house_b():
    """A long low stone house with a porch and a dormer."""
    s = Site(22)
    X, F, B = 4.5, -1.7, 3.7
    s.walls(-X, X, F, B, -.3, 2.9, "stone:-1")
    holes = [(-.62, .62, -1, 2.34), (-3.42, -2.18, 1.0, 2.3), (2.18, 3.42, 1.0, 2.3)]
    s.detail.extend(masonry(F, -X - .04, X + .04, 0, 2.9, STONES, s.rng, -1, .29, .56, holes))
    s.detail.extend(masonry(B, -X - .04, X + .04, 0, 2.9, STONES, s.rng, 1, .42, .85))
    for x, e in ((-X, -1), (X, 1)):
        s.detail.extend(masonry(x, F - .04, B + .04, 0, 2.9, STONES, s.rng, e, .32, .64, axis="X"))
    s.gable_roof(-X, X, F, B, 2.9, 5.1, "sand:2@plaster")
    s.chimney(3.0, 1.7, 3.9, 5.9, 1)
    s.turned((0, F, 0), 0, s.door, 0, 1.0, 2.1, "rust")
    for x in (-2.8, 2.8):
        s.turned((0, F - .02, 0), 0, s.window, x, 1.65, 1.0, 1.1, "cream:2@paint", "rust")
    for x, a in ((X, 90), (-X, -90)):
        s.turned((x + math.copysign(.05, x), 1.0, 0), a, s.window, 0, 3.75, .70, .85, "cream:2@paint", "rust")
    # porch on posts
    s.add(box("deck", (0, F - .95, .07), (5.2, 1.9, .16), "taupe:1", .03, 1))
    for x in (-2.4, -.95, .95, 2.4):
        s.add(box("ppost", (x, F - 1.72, 1.22), (.14, .14, 2.2), "umber", .015, 1), box("pshoe", (x, F - 1.72, .22), (.22, .22, .16), "taupe", .025, 1))
        for e in (-1, 1):
            if abs(x + e * .3) < 2.45:
                s.trim(box("pbrace", (x + e * .24, F - 1.72, 2.08), (.07, .07, .62), "umber", .01, 1, rot=(0, e * 45, 0)))
    s.add(box("pbeam", (0, F - 1.72, 2.36), (5.2, .15, .15), "umber", .015, 1))
    s.tiles(-2.75, 2.75, F - 2.05, 2.34, F + .05, 3.02, wide=.27, long=.46)
    for a, b in ((-2.4, -.95), (.95, 2.4)):  # rails of the porch
        s.trim(box("prail", ((a + b) / 2, F - 1.72, .92), (b - a, .07, .07), "ochre", .01, 1))
        for k in range(8):
            s.trim(box("pbar", (a + (k + .5) * (b - a) / 8, F - 1.72, .54), (.045, .035, .70), "ochre", .006, 1))
    # dormer
    s.add(prism("dorm", [(F + .55, 3.2), (F + .55, 4.65), (F + 2.4, 4.65), (F + 2.4, 3.2)], -.85, .85, "sand:2@plaster"), prism("dormg", [(-.85, 4.65), (.85, 4.65), (0, 5.20)], F + .55, F + 2.3, "sand:2@plaster", "Y"))
    for e in (-1, 1):
        s.add(prism("dormr", [(e * 1.10, 4.50), (0, 5.24), (0, 5.33), (e * 1.10, 4.59)][::e], F + .30, F + 2.6, "rust:-1", "Y"))
        n = 6
        for k in range(n):
            for j in range(3):
                s.trim(box("dtile", (e * (.18 + j * .37), F + .30 + (k + .5) * 2.0 / n, 5.24 - j * .249 - .03 + .012 * (k % 2)), (.46, 2.0 / n - .02, .05), ROOF[(j * 2 + k) % 4], .014, 1, rot=(0, e * 34, 0)))
    s.turned((0, F + .55, 0), 0, s.window, 0, 4.0, .80, .90, "cream:2@paint", None, True)
    s.barrel(-X + .5, F - .55)
    s.firewood(3.0, 4.4, F - .35, .95)
    s.pot(-3.2, F - .4, .20)
    close(s, "House_B")


def house_c():
    """A tall narrow house, its gable toward the road, timber above."""
    s = Site(23)
    X, F, B, O = 3.3, -3.4, 3.4, .35
    s.walls(-X, X, F, B, -.3, 2.8, "sand:2@plaster")
    s.base(-X, X, F, B, .75, [(.88, 2.12, 1), ])
    s.corners(-X, X, F, B, .78, 2.70)
    s.add(box("up", (0, -O / 2, 4.1), (2 * X + .1, B - F + O, 2.7), "cream:2"))
    G, TOP, EV = F - O, 7.75, 5.4
    s.turned((0, -O / 2, 0), 90, s.gable_roof, F - O / 2, B + O / 2, -X, X, EV, TOP, "cream:2@plaster")
    for z in (2.80, 4.0, 5.42):
        s.trim(box("beam", (0, G - .01, z), (2 * X + .2, .08, .15), "umber", .012, 1))
    for x in (-X, -1.95, -.55, .55, 1.95, X):
        s.trim(box("stud", (x, G - .012, 4.1), (.13, .08, 2.6), "umber", .012, 1))
        s.trim(box("jbr", (x * .97, F - .13, 2.58), (.13, .46, .13), "umber", .01, 1, rot=(-28, 0, 0)))
    for e in (-1, 1):
        s.trim(box("sbr", (e * 2.62, G - .008, 3.42), (.10, .06, 1.72), "umber", .01, 1, rot=(0, e * 47, 0)))
        s.trim(box("rbr", (e * 1.0, G - .010, 6.25), (.11, .07, 1.9), "umber", .01, 1, rot=(0, -e * 28, 0)))
    s.trim(box("kpost", (0, G - .012, 6.95), (.13, .08, 1.3), "umber", .012, 1), box("gtie", (0, G - .012, 6.32), (3.6, .08, .13), "umber", .012, 1))
    for x, a in ((X + .05, 90), (-X - .05, -90)):
        for y in (-3.55, -1.9, 0, 1.9, 3.38):
            s.trim(box("stud", (x, y, 4.1), (.08, .13, 2.6), "umber", .012, 1))
        for z in (2.80, 5.42):
            s.trim(box("beam", (x, -O / 2, z), (.08, B - F + O + .05, .15), "umber", .012, 1))
        for y in (-.95, .95):
            s.turned((x, 0, 0), a, s.window, y, 4.3, .75, 1.10, "cream:2@paint", None)
        s.turned((x - math.copysign(.05, x), .6, 0), a, s.window, 0, 1.75, .85, 1.10, "cream:2@paint", "moss:-1@paint")
    s.turned((0, F, 0), 0, s.door, 1.5, 1.0, 2.15, "wine")
    s.turned((0, F, 0), 0, s.window, -1.35, 1.75, 1.30, 1.25, "cream:2@paint", "moss:-1@paint", True, 2)
    for x in (-1.25, 1.25):
        s.turned((0, G - .01, 0), 0, s.window, x, 4.62, .85, 1.05, "cream:2@paint", None, True)
    s.turned((0, G - .06, 0), 0, s.window, 0, 5.88, .55, .60, "cream:2@paint", None)
    s.chimney(1.5, 1.6, 5.9, 8.0)
    s.pot(.55, F - .4, .22)
    s.pot(2.55, F - .4, .19)
    s.barrel(-X + .4, F - .5, .28, .8)
    close(s, "House_C")


def house_d():
    """A highland house: stone below, logs above, a board roof held down with stones and a balcony."""
    s = Site(24)
    highland(s, 3.7, -2.6, 3.2)
    close(s, "House_D")


if __name__ == "__main__":

    for f in (house_a, house_b, house_c, house_d):
        f()
    export(os.path.join(ART, "Models", "Houses.fbx"))
    p = arg("--preview")
    if p:
        for i, n in enumerate("ABCD"):
            for o in (f"House_{n}", f"House_{n}Detail"):
                bpy.data.objects[o].location.x = i * 14
        render_preview(p, [((i * 14 - 6, -15, 4.2), (i * 14, 0, 3.2), 34) for i in range(4)] + [((49.5, 14, 6), (42, 0, 3), 34), ((21, -14, 7), (14, 0, 3), 34)], (900, 640))
