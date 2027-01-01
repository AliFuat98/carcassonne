"""The town square: a shop with an arcade, a clock tower with a fountain, a bakery. Run: blender -b -P ArtSource/town.py -- [--preview path]

Same frame as village.py."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build import *

reset()
finer()
common_style()
s = Site(31)

# --- shop: an arcade below, the home of the keeper above ---------------------------------------------------------
X0, X1, F, G, B = -9.4, -2.6, 1.7, 3.8, 8.6
mx = (X0 + X1) / 2
s.add(box("floor", (mx, (F + B) / 2, .02), (X1 - X0 + .5, B - F + .5, .16), "taupe:1", .03, 1))
s.walls(X0, X1, G, B, 0, 3.2, "sand:2@plaster")
bays = 3
w = (X1 - X0) / bays
front = box("arcade", (mx, F + .19, 1.65), (X1 - X0, .38, 3.1), "stone:1")
for k in range(bays):
    c = X0 + (k + .5) * w
    boolean(front, prism("cut", [(c - w / 2 + .24, -.5)] + [(c + (w / 2 - .24) * math.cos(q), 1.95 + .70 * math.sin(q)) for q in np.linspace(math.pi, 0, 17)] + [(c + w / 2 - .24, -.5)], F - .3, F + .7, "stone:1", "Y"))
    for j in range(13):  # stones of the arch
        q = math.pi * (j + .5) / 13
        p = Vector((c + (w / 2 - .13) * math.cos(q), 1.95 + .81 * math.sin(q)))
        s.trim(box("vous", (p.x, F - .015, p.y), (.24, .09 + .05 * (j == 6), .27), STONES[(j + k) % 6], .016, 1, rot=(0, -math.degrees(math.atan2(.81 * math.sin(q), math.cos(q))), 0)))
s.add(front)
for k in range(bays + 1):
    x = X0 + k * w
    x += .12 * (k == 0) - .12 * (k == bays)
    s.trim(box("pier", (x, F - .02, .28), (.56, .14, .40), "stone:-1", .03, 1), box("impost", (x, F - .02, 1.93), (.56, .12, .13), "stone:1", .02, 1))
    for j in range(4):
        s.trim(box("pstone", (x, F - .015, .66 + j * .335), (.47 - .03 * (j % 2), .08, .32), STONES[(j + 2 * k) % 6], .018, 1))
for x, e in ((X0, -1), (X1, 1)):
    side = box("side", (x - e * .16, (F + G) / 2, 1.65), (.32, G - F, 3.1), "stone:1")
    boolean(side, prism("cut", [(F + .45, -.5)] + [((F + .38 + G) / 2 + (G - F - .80) / 2 * math.cos(q), 1.95 + .60 * math.sin(q)) for q in np.linspace(math.pi, 0, 15)] + [(G - .40, -.5)], x - 1, x + 1, "stone:1"))
    s.add(side)
    s.detail.extend(masonry(x, G, B + .04, 0, 3.2, STONES, s.rng, e, .33, .66, axis="X"))
s.detail.extend(masonry(B, X0 - .04, X1 + .04, 0, 3.2, STONES, s.rng, 1, .42, .85))
s.trim(box("ceil", (mx, (F + G) / 2, 3.16), (X1 - X0, G - F, .06), "ochre:1", .01, 1))
for k in range(9):
    s.trim(box("cbeam", (X0 + .4 + k * (X1 - X0 - .8) / 8, (F + G) / 2, 3.08), (.12, G - F, .14), "umber", .012, 1))
# show window and door under the arcade
s.turned((0, G, .1), 0, s.door, -3.6, 1.05, 2.2, "teal", True)
s.trim(box("showb", (-6.7, G - .03, 1.55), (4.0, .08, 1.9), "ink@flat", .01, 1), box("shows", (-6.7, G - .10, .52), (4.2, .24, .16), "taupe:1", .02, 1), box("showp", (-6.7, G - .03, .30), (4.1, .08, .34), "teal:-1", .015, 1))
for x in np.linspace(-8.68, -4.72, 5):
    s.trim(box("showf", (x, G - .09, 1.55), (.07, .06, 1.95), "teal", .010, 1))
for z in (.62, 2.0, 2.52):
    s.trim(box("showf", (-6.7, G - .09, z), (4.03, .06, .07), "teal", .010, 1))
s.trim(box("facia", (mx, G - .06, 2.82), (X1 - X0 - .8, .10, .40), "teal:-1", .02, 1), sign_text("DÜKKAN", (mx, G - .105, 2.27), .30, "cream:3@paint"))
for x in (X0 + w, X1 - w):
    s.trim(box("cord", (x, 2.75, 2.92), (.012, .012, .36), "ink"), place(revolve("shade", [(.0, .055), (-.02, .085), (-.06, .16), (-.095, .205), (-.10, .200), (-.055, .150), (-.005, .05)], "teal", 26, "Z"), (x, 2.75, 2.74)), blob("lamp", (x, 2.75, 2.66), (.062, .062, .070), "!Glow", 2))
for i in range(4):
    empty(f"Goods_Fridge_{i}", (X0 + 1.05 + i * 1.12, 2.75, .10))
# upper floor
s.walls(X0, X1, F, B, 3.2, 6.3, "cream:1")
s.corners(X0, X1, F, B, 3.3, 6.2)
s.trim(box("band", (mx, (F + B) / 2, 3.24), (X1 - X0 + .16, B - F + .16, .18), "stone:1", .03, 1), box("cornice", (mx, (F + B) / 2, 6.24), (X1 - X0 + .22, B - F + .22, .20), "stone:1", .04, 1))
for k in range(3):
    s.turned((0, F, 0), 0, s.window, X0 + (k + .5) * w, 4.75, .95, 1.45, "cream:2@paint", "teal", k != 1)
# little balcony in the middle
s.add(box("balc", (mx, F - .42, 3.52), (1.9, .84, .12), "stone:1", .03, 1))
for x in (-.75, .75):
    s.trim(prism("corbel", [(F, 3.46), (F - .62, 3.46), (F - .50, 3.32), (F, 3.05)], mx + x - .08, mx + x + .08, "stone"))
for z in (3.68, 4.42):
    s.trim(tube("balr", [(mx - .90, F, z), (mx - .90, F - .78, z), (mx + .90, F - .78, z), (mx + .90, F, z)], .020, "ink@metal", 8, bend=False))
for k in range(15):
    s.trim(tube("balb", [(mx - .90 + k * 1.8 / 14, F - .78, 3.58), (mx - .90 + k * 1.8 / 14, F - .78, 4.42)], .010, "ink@metal", 6))
for e in (-1, 1):
    for k in range(6):
        s.trim(tube("balb", [(mx + e * .90, F - .08 - k * .13, 3.58), (mx + e * .90, F - .08 - k * .13, 4.42)], .010, "ink@metal", 6))
for x, a in ((X1, 90), (X0, -90)):
    for y in (-1.7, 1.7):
        s.turned((x, (F + B) / 2, 0), a, s.window, y, 4.75, .90, 1.35)
s.gable_roof(X0, X1, F, B, 6.3, 8.5, "cream:1@plaster")
s.chimney(-8.0, 6.6, 7.0, 9.2)
s.trim(tube("pipe", [(X1 + .10, F - .02, 6.0), (X1 + .10, F - .02, .30), (X1 + .16, F - .22, .16)], .045, "stone@metal", 12))

s.stall(2, -.75, 1.6, "teal", "cream:2")

# --- clock tower with the fountain at its foot ------------------------------------------------------------------
TX, TY, R = 3.0, 6.4, 1.35
s.walls(TX - R, TX + R, TY - R, TY + R, -.2, 8.6, "stone:1")
for e in (-1, 1):
    s.detail.extend(masonry(TY + e * R, TX - R - .04, TX + R + .04, 0, 6.1, STONES, s.rng, e, .34, .66))
    s.detail.extend(masonry(TX + e * R, TY - R - .04, TY + R + .04, 0, 6.1, STONES, s.rng, e, .34, .66, axis="X"))
s.trim(box("plinth", (TX, TY, .22), (2 * R + .34, 2 * R + .34, .44), "stone:-1", .04, 1))
for z, o, h in ((6.18, .30, .18), (8.62, .34, .20), (8.80, .52, .14)):
    s.add(box("tband", (TX, TY, z), (2 * R + o, 2 * R + o, h), "stone:1", .03, 1))
s.corners(TX - R, TX + R, TY - R, TY + R, 6.28, 8.52)
s.trim(box("tface", (TX, TY, 7.40), (2 * R + .03, 2 * R + .03, 2.2), "cream:1", .01, 1))


def clock():
    y = -R - .02
    s.trim(cyl("crim", (0, y - .03, 7.42), .84, .12, "umber:1", "Y", 48, .03), cyl("cface", (0, y - .08, 7.42), .74, .05, "cream:3@ceramic", "Y", 48, .005), place(revolve("cring", [(-.02, .735), (-.035, .76), (-.02, .80), (.02, .80), (.02, .735)], "gold@metal", 48), (0, y - .10, 7.42), (0, 0, -90)))
    for k in range(12):
        q = 2 * math.pi * k / 12
        s.trim(box("tick", (.61 * math.sin(q), y - .11, 7.42 + .61 * math.cos(q)), (.075 if k % 3 == 0 else .040, .02, .17 if k % 3 == 0 else .11), "ink@flat", 0, rot=(0, math.degrees(q), 0)))
    for q, l, b in ((305, .36, .075), (60, .56, .050)):  # ten past ten
        a = math.radians(q)
        s.trim(box("hand", (l * .42 * math.sin(a), y - .13, 7.42 + l * .42 * math.cos(a)), (b, .018, l * 1.15), "ink@flat", .004, 1, rot=(0, q, 0)))
    s.trim(cyl("hub", (0, y - .14, 7.42), .05, .04, "gold@metal", "Y", 18, .006))


for a in (0, 90, 180, 270):
    s.turned((TX, TY, 0), a, clock)
    if a:
        s.turned((TX, TY, 0), a, lambda: s.trim(box("slit", (0, -R - .05, 4.2), (.34, .10, 1.1), "ink@flat", .01, 1), box("slith", (0, -R - .08, 4.84), (.64, .12, .18), "stone:1", .02, 1), box("slith", (0, -R - .09, 3.58), (.58, .14, .12), "stone:1", .02, 1)))
# open bell room and its pointed roof
for a in (-1, 1):
    for b in (-1, 1):
        s.add(box("bpost", (TX + a * 1.12, TY + b * 1.12, 9.60), (.30, .30, 1.5), "umber:1", .02, 1))
    s.trim(box("bbeam", (TX, TY + a * 1.12, 10.26), (2.6, .20, .20), "umber:1", .015, 1), box("bbeam", (TX + a * 1.12, TY, 10.26), (.20, 2.6, .20), "umber:1", .015, 1))
    s.trim(box("brail", (TX, TY + a * 1.12, 9.36), (2.1, .08, .08), "umber:1", .01, 1), box("brail", (TX + a * 1.12, TY, 9.36), (.08, 2.1, .08), "umber:1", .01, 1))
s.trim(box("yoke", (TX, TY, 10.16), (2.3, .16, .16), "umber", .015, 1), place(revolve("bell", [(0, .02), (0, .12), (-.06, .20), (-.22, .25), (-.42, .31), (-.52, .42), (-.55, .42), (-.53, .37), (-.30, .24), (-.06, .15), (-.03, .02)], "gold@metal", 32, "Z"), (TX, TY, 10.06)), blob("clap", (TX, TY, 9.52), (.06, .06, .08), "ink@metal", 1))
rings = []
for z, r in ((10.34, 1.78), (10.46, 1.80), (11.0, 1.12), (12.0, .58), (13.3, .05)):
    rings.append([(TX + a * r, TY + b * r, z) for a, b in ((-1, -1), (1, -1), (1, 1), (-1, 1))])
s.add(loft("spire", rings, "teal:-1@metal"))
for q in range(4):  # seams of the sheet metal
    a, b = ((-1, -1), (1, -1), (1, 1), (-1, 1))[q]
    s.trim(tube("seam", [(TX + a * r, TY + b * r, z + .01) for z, r in ((10.46, 1.80), (11.0, 1.12), (12.0, .58), (13.3, .05))], .035, "teal@metal", 8, bend=False))
    for t in (-.5, 0, .5):
        c, d = ((t, -1), (1, t), (t, 1), (-1, t))[q]
        s.trim(tube("seam", [(TX + c * r, TY + d * r, z + .012) for z, r in ((10.46, 1.80), (11.0, 1.12), (12.0, .58), (13.3, .05))], .018, "teal@metal", 6, bend=False))
s.trim(tube("vane", [(TX, TY, 13.2), (TX, TY, 14.2)], .025, "ink@metal", 8), blob("vball", (TX, TY, 13.45), (.11, .11, .11), "gold@metal", 2), prism("varrow", [(-.45, 13.88), (.30, 13.88), (.30, 13.78), (.55, 13.92), (.30, 14.06), (.30, 13.96), (-.45, 13.96), (-.55, 14.06), (-.62, 14.06), (-.50, 13.92), (-.62, 13.78), (-.55, 13.78)], -.01, .01, "gold@metal", "Y"))
place(s.detail[-1], (TX, TY, 0), (0, 0, 24))
s.fountain(TX, TY - R - .44)

# --- bakery -----------------------------------------------------------------------------------------------------------
AX0, AX1, AF, AB = 5.1, 9.9, 4.4, 8.6
am = (AX0 + AX1) / 2
s.walls(AX0, AX1, AF, AB, -.2, 3.3, "rust:3@plaster")
s.base(AX0, AX1, AF, AB, .72, [(5.45, 6.65, 1)])
s.corners(AX0, AX1, AF, AB, .74, 3.25)
s.gable_roof(AX0, AX1, AF, AB, 3.3, 5.0, "rust:3@plaster", .40)
s.turned((0, AF, 0), 0, s.door, 6.05, .95, 2.1, "umber:1", True)
s.turned((0, AF, 0), 0, s.window, 8.3, 1.70, 1.9, 1.35, "cream:2@paint", None, False, 3)
s.turned((0, AF, 0), 0, s.awning, 7.1, 9.5, 2.72, 1.0, "rust@fabric", "cream:2@fabric", .36)
s.turned((AX1, (AF + AB) / 2, 0), 90, s.window, 0, 1.8, .9, 1.1, "cream:2@paint", "umber:1@wood")
s.trim(box("bsign", (6.05, AF - .06, 2.72), (1.5, .08, .36), "umber", .02, 1), sign_text("FIRIN", (6.05, AF - .11, 2.72), .24, "cream:3@paint"))
s.trim(box("breads", (8.3, AF - .20, .98), (1.9, .36, .05), "ochre:1", .01, 1))
for k in range(9):  # loaves on the shelf
    s.trim(blob("loaf", (7.52 + k * .195, AF - .20 + .05 * (k % 2), 1.055), (.085, .15, .065), ("ochre:2@flat", "gold:-1@flat", "ochre:1@flat")[k % 3], 2))
s.chimney(9.1, 7.2, 4.0, 5.9, 1)
s.pot(5.35, AF - .4, .20)

s.lamp_post(-10.1, .9)
s.lamp_post(5.0, 2.9)
s.bench(-.75, 4.6, 1.8)
s.road_sign("KASABA", -8.6, -6.6, "wine")
notice_board(s.solid, s.detail, 2, 9.0, 2.2)
loading_place(s.solid, s.detail, 2, 9.0, -1.0)
save(s, "Town", [((-10, -18, 6.0), (-.5, 4, 4.0), 27), ((-6, -4.5, 2.0), (-6, 4, 2.4), 24), ((3, -9, 3.0), (3, 6, 6.4), 26), ((7.5, -2.5, 2.2), (7.0, 5, 2.2), 26)])
