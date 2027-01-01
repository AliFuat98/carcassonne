"""Petrol station: pumps, shop, toilet and fountain. Run: blender -b -P ArtSource/station.py -- [--preview path]

The road runs along X on the -Y side. The origin is the middle of the lot at ground level."""
import os, random, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
finer()
rng = random.Random(7)
WALL, TRIM, METAL, FLOOR = "cream", "wine", "stone", "taupe:1"
style(-.4, 4.4, 1.1, dirt=.6, cream="plaster", rust="paint", wine="paint", stone="metal", taupe="concrete", ochre="wood", umber="wood", teal="paint",
      sand="concrete", sage="ceramic", olive="paint", gold="metal", ink="rubber", plum="rubber", moss="flat")
solid, detail = [], []
add = solid.append
trim = detail.append


def text(s, at, size, key, back=False):
    trim(sign_text(s, at, size, key, back))


# --- forecourt -----------------------------------------------------------------------------
add(box("slab", (0, 1.0, -.20), (19, 17, .50), FLOOR, .03, 1))
for x in (-4.75, 0, 4.75):
    trim(box("joint", (x, 1.0, .0505), (.04, 16.9, .004), "taupe"))
for y in (-4.5, .5):
    trim(box("joint", (0, y, .0505), (18.9, .04, .004), "taupe"))
CY = -2.2
add(box("island", (0, CY, .11), (6.6, 1.05, .16), "cream:1", .05, 2))
for x in (-3.28, 3.28):
    trim(box("edge", (x, CY, .115), (.07, .80, .155), "gold", .02, 1))
for s in (-1, 1):  # kerb stones
    for k in range(8):
        trim(box("kerb", ((k - 3.5) * .81, CY + s * .515, .118), (.80, .05, .15), "taupe:2" if k % 2 else "cream:1", .012, 1))
for x in (-2.75, 2.75):
    add(box("column", (x, CY, 1.95), (.24, .24, 3.6), "cream:1", .03, 2))
    add(box("foot", (x, CY, .33), (.34, .34, .34), TRIM, .03, 2))
    trim(box("flange", (x, CY, .205), (.44, .44, .03), METAL, .006, 1))
    trim(box("flanget", (x, CY, 3.725), (.42, .42, .03), METAL, .006, 1))
    for a in (-1, 1):
        for b in (-1, 1):
            detail.extend(bolt((x + a * .19, CY + b * .19, .22), .016, METAL))
            detail.extend(bolt((x + a * .175, CY + b * .175, 3.71), .014, METAL, "Z", -1))
        trim(box("gusset", (x + a * .20, CY, 3.62), (.17, .03, .17), "cream:1", .005, 1, rot=(0, 45, 0)))
    trim(box("band", (x, CY, 1.30), (.248, .248, .05), "gold", .008, 1))
add(box("canopy", (0, CY, 3.92), (8.6, 5.2, .34), "cream:1", .05, 2))
trim(box("fascia", (0, CY, 3.90), (8.66, 5.26, .17), "rust", .04, 2))
trim(box("line", (0, CY, 4.02), (8.665, 5.265, .035), "gold", .01, 1))
for x in (-2, 0, 2):
    trim(box("lamp", (x, CY, 3.745), (1.1, .34, .03), "!Glow", .01, 1))
    for s in (-1, 1):
        trim(box("lampf", (x, CY + s * .185, 3.738), (1.18, .035, .045), METAL, .006, 1))
        trim(box("lampf", (x + s * .57, CY, 3.738), (.035, .335, .045), METAL, .006, 1))
for k in range(16):  # panels under the canopy
    trim(box("soffit", ((k - 7.5) * .535, CY, 3.748), (.52, 5.04, .012), "cream", .004, 1))
trim(tube("rain", [(-2.75 + .16, CY + .10, 3.72), (-2.75 + .16, CY + .10, .24)], .035, METAL, 10))
text("BENZİN", (0, CY - 2.655, 3.905), .42, "cream:2")
text("BENZİN", (0, CY + 2.655, 3.905), .42, "cream:2", True)

for n, x in enumerate((-1.25, 1.25)):
    add(box("pump", (x, CY, .92), (.62, .46, 1.46), "rust", .06, 3))
    add(box("cap", (x, CY, 1.72), (.66, .50, .20), "cream:1", .05, 2))
    for s in (-1, 1):
        y = CY + s * .232
        trim(box("face", (x, y, 1.36), (.46, .02, .34), "ink", .01, 1))
        trim(box("lcd", (x, y + s * .012, 1.42), (.36, .008, .10), "sage:3"))
        trim(box("lcd2", (x, y + s * .012, 1.27), (.36, .008, .07), "sage:2"))
        trim(box("panel", (x, y, .78), (.46, .02, .56), "rust:-1", .01, 1))
        for a in (-1, 1):
            trim(box("facer", (x + a * .235, y + s * .004, 1.36), (.020, .030, .36), METAL, .005, 1))
            trim(box("facer", (x, y + s * .004, 1.36 + a * .175), (.49, .030, .020), METAL, .005, 1))
            for b in (-1, 1):
                trim(cyl("screw", (x + a * .205, y + s * .011, .78 + b * .255), .010, .008, METAL, "Y", 10))
        for k in range(5):
            trim(box("louvre", (x, y + s * .010, .565 + k * .026), (.30, .012, .012), "ink", .003, 1, rot=(s * 25, 0, 0)))
        trim(cyl("plock", (x + .17, y + s * .012, .80), .016, .012, METAL, "Y", 14, .003))
        for k in range(6):  # digits behind the glass are only strokes
            trim(box("digit", (x - .12 + k * .048, y + s * .017, 1.42), (.022, .003, .052), "teal:-1", 0))
        for k in range(4):
            trim(box("digit", (x - .07 + k * .048, y + s * .017, 1.27), (.020, .003, .036), "teal:-1", 0))
        trim(box("drop", (x, y + s * .012, .80), (.15, .012, .15), "gold:1", .004, 1, rot=(0, 45, 0)))
    trim(box("plinth", (x, CY, .215), (.66, .50, .05), "ink", .012, 1))
    trim(cyl("globef", (x, CY, 1.835), .075, .05, METAL, seg=22, bev=.008))
    trim(blob("globe", (x, CY, 1.965), (.135, .135, .125), "!Glow", 2))
    trim(cyl("globet", (x, CY, 2.095), .030, .03, METAL, seg=14, r2=.012))
    side = 1 if x > 0 else -1
    hx = x + side * .335
    trim(box("holster", (hx, CY, 1.22), (.06, .17, .24), "ink", .015, 2))
    trim(tube("nozzle", [(hx + side * .055, CY - .05, 1.30), (hx + side * .06, CY + .03, 1.27), (hx + side * .06, CY + .11, 1.14)], [.018, .022, .012], METAL, 8))
    trim(tube("hose", [(hx + side * .055, CY - .05, 1.30), (hx + side * .10, CY - .12, 1.05), (hx + side * .12, CY - .08, .50), (hx + side * .10, CY + .05, .36), (hx + side * .03, CY + .10, .42), (hx - side * .02, CY + .10, .60)], .018, "ink", 8))
    trim(cyl("ferrule", (hx - side * .02, CY + .10, .62), .026, .05, METAL, seg=14, bev=.005))
    trim(cyl("ferrule", (hx + side * .060, CY - .062, 1.275), .024, .05, METAL, seg=14, bev=.005, rot=(12, 0, 0)))
    trim(tube("guard", [(hx + side * .058, CY - .03, 1.275), (hx + side * .060, CY - .01, 1.225), (hx + side * .060, CY + .05, 1.220), (hx + side * .060, CY + .065, 1.255)], .006, "ink", 6))
    empty(f"Pump_{n}", (x, CY, 1.05))

# --- building: shop on the right as you face it, toilet on the left ---------------------------
X0, X1, XM, Y0, Y1, H, W = -5.2, 5.2, 2.2, 4.0, 9.0, 3.05, .16
front = box("front", (0, Y0 + W / 2, H / 2 + .05), (X1 - X0, W, H), WALL)
DOOR, WC, WIN = (-.95, .45), (3.25, 4.25), (-4.55, -1.75)
for (a, b), z0, z1 in ((DOOR, -.1, 2.30), (WC, -.1, 2.20), (WIN, 1.0, 2.35)):
    boolean(front, box("cut", ((a + b) / 2, Y0 + W / 2, (z0 + z1) / 2), (b - a, 1, z1 - z0), TRIM))
add(front)
add(box("back", (0, Y1 - W / 2, H / 2 + .05), (X1 - X0, W, H), WALL))
for x in (X0 + W / 2, XM, X1 - W / 2):
    add(box("side", (x, (Y0 + Y1) / 2, H / 2 + .05), (W, Y1 - Y0 - 2 * W + .01, H), WALL))
add(box("roof", (0, 6.55, H + .16), (11.0, 5.6, .22), "rust", .04, 2))
add(box("parapet", (0, 3.62, H + .30), (11.0, .22, .62), "cream:1", .04, 2))
trim(box("pline", (0, 3.505, H + .06), (11.0, .03, .06), "gold"))
trim(box("pcap", (0, 3.62, H + .625), (11.08, .30, .05), "taupe:1", .012, 1))
for k in range(5):  # what stands on the roof
    trim(box("rseam", ((k - 2) * 2.2, 6.6, H + .275), (.05, 5.3, .025), "rust:-1", .008, 1))
trim(box("acbox", (-3.2, 6.4, H + .56), (1.0, .55, .60), "cream:2", .03, 2))
trim(cyl("acfan", (-3.2, 6.4 - .278, H + .56), .22, .02, "ink", "Y", 26))
for k in range(5):
    r = .05 + k * .045
    ring = revolve("acg", [(-.004, r), (.004, r + .004), (-.004, r + .009)], METAL, 24, "X")
    ring.data.transform(Matrix.Rotation(math.radians(-90), 4, "Z"))
    trim(place(ring, (-3.2, 6.4 - .292, H + .56)))
for x in (.9, 3.9):
    trim(cyl("vent", (x, 7.0, H + .46), .10, .42, METAL, seg=18))
    trim(cyl("ventc", (x, 7.0, H + .72), .17, .10, METAL, seg=20, r2=.05))
# gutter down the right corner, lamps over the doors
trim(tube("down", [(X1 + .07, 3.75, H - .02), (X1 + .07, Y0 + .06, H - .25), (X1 + .07, Y0 + .06, .22), (X1 + .07, Y0 - .06, .12)], .040, METAL, 10, bend=False))
for z in (.9, 2.0):
    trim(box("clip", (X1 + .045, Y0 + .06, z), (.09, .11, .03), "ink", .004, 1))
for x in ((DOOR[0] + DOOR[1]) / 2, WC[0] - .32):
    trim(tube("larm", [(x, Y0 - .01, 2.62), (x, Y0 - .16, 2.72), (x, Y0 - .30, 2.66)], .013, "ink", 8))
    trim(place(revolve("lshade", [(.0, .030), (-.015, .055), (-.06, .115), (-.085, .150), (-.090, .145), (-.055, .100), (-.005, .03)], "teal", 24, "Z"), (x, Y0 - .30, 2.66)))
    trim(blob("lbulb", (x, Y0 - .30, 2.595), (.042, .042, .045), "!Glow", 2))
trim(box("floor", (0, 6.5, .058), (10.1, 4.7, .012), "sand"))
trim(box("wcfloor", (3.66, 6.5, .066), (2.76, 4.66, .006), "sage"))
for x0, x1 in ((X0 - .01, WIN[0] + 2.8 + .75), (.50, WC[0] - .06), (WC[1] + .06, X1 + .01)):
    trim(box("skirt", ((x0 + x1) / 2, Y0 - .005, .32), (x1 - x0, .03, .54), "teal"))
    trim(box("skirtt", ((x0 + x1) / 2, Y0 - .012, .60), (x1 - x0, .035, .035), "teal:1", .008, 1))
    trim(box("skirtb", ((x0 + x1) / 2, Y0 - .016, .085), (x1 - x0, .040, .07), "taupe", .008, 1))
for (a, b), z1 in ((DOOR, 2.30), (WC, 2.20)):
    for x in (a - .03, b + .03):
        trim(box("jamb", (x, Y0 + .06, z1 / 2 + .05), (.09, .26, z1), TRIM, .012, 1))
    trim(box("lintel", ((a + b) / 2, Y0 + .06, z1 + .06), (b - a + .15, .26, .11), TRIM, .012, 1))
a, b = WIN
for z in (.98, 2.37):
    trim(box("sill", ((a + b) / 2, Y0 + .05, z), (b - a + .16, .28, .08), TRIM, .012, 1))
for x in (a - .02, (a + b) / 2, b + .02):
    trim(box("mullion", (x, Y0 + .06, 1.68), (.07, .16, 1.36), TRIM, .01, 1))
trim(box("transom", ((a + b) / 2, Y0 + .06, 2.02), (b - a, .10, .045), TRIM, .008, 1))
for s in (-1, 1):  # rubber around the panes
    for z in (1.028, 2.322):
        trim(box("gasket", ((a + b) / 2 + s * (b - a) / 4, Y0 + .05, z), ((b - a) / 2 - .06, .05, .014), "ink", 0))
add(box("pane", ((a + b) / 2, Y0 + .08, 1.68), (b - a, .02, 1.36), "!Glass"))
for k in range(9):
    trim(prism("awn", [(3.98, 2.72), (3.98, 2.64), (2.98, 2.36), (2.98, 2.42)], WIN[0] - .15 + k * .345, WIN[0] - .15 + (k + 1) * .345, "rust" if k % 2 else "cream:2"))
for x in (WIN[0] - .13, WIN[0] + 2.93):  # what holds the awning
    trim(tube("stay", [(x, 3.97, 2.10), (x, 3.02, 2.37)], .012, METAL, 8))
    trim(tube("stay", [(x, 3.97, 2.62), (x, 2.99, 2.37)], .012, METAL, 8))
trim(tube("stay", [(WIN[0] - .15, 2.99, 2.375), (WIN[0] + 2.955, 2.99, 2.375)], .014, METAL, 8))
for k in range(9):  # its scalloped hem
    trim(prism("hem", [(WIN[0] - .15 + (k + .5) * .345 + .1725 * u, 2.385 - .13 * (1 - abs(u) ** 2.4)) for u in np.linspace(-1, 1, 11)], 2.972, 2.984, "rust" if k % 2 else "cream:2", "Y"))
text("MARKET", (-2.4, 3.505, H + .33), .44, "wine")
text("WC", (3.75, 3.505, H + .33), .44, "teal")
add(box("wcdoor", (WC[1] + .10, Y0 - .47, 1.13), (.05, .94, 2.10), "teal", .012, 1))
trim(cyl("knob", (WC[1] + .05, Y0 - .84, 1.08), .03, .06, "gold", "X", 14, .006))
for s in (-1, 1):
    trim(cyl("rose", (WC[1] + .10 + s * .028, Y0 - .84, 1.08), .034, .008, "gold", "X", 18, .003))
    trim(box("kick", (WC[1] + .10 + s * .027, Y0 - .47, .24), (.006, .84, .24), METAL, .002, 1))
    for z in (.68, 1.62):
        for t in (-1, 1):
            trim(box("dfr", (WC[1] + .10 + s * .027, Y0 - .47, z + t * .30), (.010, .66, .022), "teal:1", .004, 1))
            trim(box("dfr", (WC[1] + .10 + s * .027, Y0 - .47 + t * .33, z), (.010, .022, .60), "teal:1", .004, 1))
for z in (.35, 1.13, 1.90):
    trim(cyl("hinge", (WC[1] + .075, Y0 - .005, z), .016, .11, METAL, "Z", 12, .003))
for x in (-2.2, 3.7):
    trim(cyl("bulb", (x, 6.5, H - .02), .17, .10, "!Glow", seg=20, bev=.02))

# shop
SH = 8.60
for x in (-4.75, -2.3, .15):
    add(box("upright", (x, SH, .95), (.05, .42, 1.8), "umber", .008, 1))
for z in (.30, .80, 1.30, 1.82):
    add(box("board", (-2.3, SH, z), (4.95, .44, .04), "ochre", .006, 1))
    trim(box("lip", (-2.3, SH - .225, z + .012), (4.95, .012, .05), "umber", .004, 1))
    for x in (-4.75, -2.3, .15):
        trim(prism("bracket", [(SH - .19, z - .02), (SH + .19, z - .02), (SH + .19, z - .16)], x + .027, x + .035, METAL))
add(box("counter", (.95, 6.35, .56), (.62, 2.3, 1.0), "teal", .02, 1))
add(box("top", (.95, 6.35, 1.08), (.74, 2.44, .06), "ochre", .015, 2))
for k in range(9):  # boarded front
    for s in (-1, 1):
        trim(box("cboard", (.95 + s * .316, 5.32 + k * .2575, .58), (.016, .245, .86), "teal" if k % 2 else "teal:1", .006, 1))
trim(box("till", (.98, 5.55, 1.20), (.34, .32, .17), "ink", .02, 2))
for a in range(4):
    for b in range(4):
        trim(box("key", (1.02 + a * .036, 5.47 + b * .042, 1.289), (.026, .032, .014), ("cream:2", "cream:2", "gold", "rust")[a], .004, 1))
trim(box("drawer", (1.153, 5.55, 1.17), (.010, .26, .07), METAL, .004, 1))
trim(cyl("jar", (.95, 6.25, 1.20), .075, .18, "sage:2", seg=20, bev=.015))
trim(cyl("jarl", (.95, 6.25, 1.30), .070, .03, "rust", seg=20, bev=.006))
trim(box("screen", (.92, 5.55, 1.36), (.05, .28, .18), "plum", .01, 1, rot=(0, -12, 0)))
add(box("bench", (-4.2, 6.0, .46), (.52, 2.0, .06), "ochre", .012, 1))
for y in (5.2, 6.8):
    add(box("leg", (-4.2, y, .24), (.44, .07, .40), "umber"))
trim(box("poster", (-5.03, 6.2, 1.75), (.02, .9, .65), "gold:1"))
trim(box("poster2", (-5.018, 6.2, 1.62), (.01, .8, .28), "moss"))
trim(blob("sunp", (-5.015, 6.05, 1.87), (.006, .10, .10), "rust:1", 2))

# toilet
TX, TY = 3.75, 8.22
bowl = loft("bowl", [[(TX + rx * math.cos(q), TY - .02 + oy + ry * math.sin(q), z) for q in (2 * math.pi * k / 22 for k in range(22))]
                     for rx, ry, oy, z in ((.12, .19, .06, .06), (.11, .17, .06, .20), (.18, .24, 0, .40), (.195, .26, 0, .455))], "cream:3@ceramic")
add(bowl)
trim(place(revolve("seat", [(-.013, .115), (-.013, .200), (.013, .200), (.013, .115)], "wine", 26, "Z"), (TX, TY - .04, .47)))
trim(cyl("water", (TX, TY - .04, .462), .125, .006, "sage:1", seg=22))
add(box("tank", (TX, 8.68, .72), (.44, .20, .42), "cream:3@ceramic", .03, 2))
trim(box("lid", (TX, 8.67, .935), (.47, .23, .035), "cream:3@ceramic", .012, 2))
trim(tube("feed", [(TX - .16, 8.78, .52), (TX - .20, 8.80, .40), (TX - .20, 8.82, .25)], .010, METAL, 8))
for s in (-1, 1):
    trim(cyl("shinge", (TX + s * .07, TY + .19, .485), .016, .05, METAL, "X", 12, .003))
    trim(cyl("sbolt", (TX + s * .15, TY + .05, .075), .014, .02, METAL, seg=12))
for i in range(11):  # tiles behind
    for j in range(5):
        if (i + j) % 2 == 0:
            trim(box("wtile", (2.42 + i * .245, 8.835, .20 + j * .245), (.235, .010, .235), "sage:2" if j < 4 else "teal:1", .004, -1))
        else:
            trim(box("wtile", (2.42 + i * .245, 8.835, .20 + j * .245), (.235, .010, .235), "cream:3@ceramic" if j < 4 else "teal", .004, -1))
trim(cyl("button", (TX, 8.68, .94), .035, .02, "gold", seg=14))
trim(cyl("rollh", (TX + .55, 8.79, .85), .055, .11, "cream:4", "X", 20))
add(box("basin", (4.80, 5.85, .86), (.44, .56, .14), "cream:3@ceramic", .04, 3))
trim(box("basinw", (4.78, 5.85, .932), (.30, .40, .006), "sage:1"))
trim(tube("faucet", [(4.98, 5.85, .92), (4.98, 5.85, 1.08), (4.86, 5.85, 1.08), (4.86, 5.85, 1.02)], .014, METAL, 8))
for s in (-1, 1):
    trim(cyl("tap", (4.97, 5.85 + s * .10, .955), .018, .05, METAL, seg=14, bev=.004))
    trim(box("tapw", (4.97, 5.85 + s * .10, .985), (.055, .014, .012), METAL, .004, 1))
trim(cyl("drain", (4.78, 5.85, .936), .022, .004, METAL, seg=16))
trim(tube("trap", [(4.80, 5.85, .80), (4.80, 5.85, .60), (4.86, 5.85, .54), (4.92, 5.85, .60), (5.03, 5.85, .62)], .020, METAL, 10))
for s in (-1, 1):
    trim(box("mframe", (5.018, 5.85 + s * .285, 1.62), (.032, .03, .81), "gold", .006, 1))
    trim(box("mframe", (5.018, 5.85, 1.62 + s * .39), (.032, .60, .03), "gold", .006, 1))
trim(box("mirror", (5.025, 5.85, 1.62), (.02, .55, .75), "sage:3", .006, 1))
empty("Toilet_0", (TX, TY - .05, .50))

# fountain
FX, FY = -7.2, 7.2
add(prism("stone", [(FX - .75, .02)] + [(FX + .75 * math.cos(q), 1.55 + .42 * math.sin(q)) for q in np.linspace(math.pi, 0, 13)] + [(FX + .75, .02)], FY, FY + .38, "stone@rock", "Y"))
trim(prism("niche", [(FX - .50, .55)] + [(FX + .50 * math.cos(q), 1.38 + .34 * math.sin(q)) for q in np.linspace(math.pi, 0, 13)] + [(FX + .50, .55)], FY - .02, FY + .02, "teal", "Y"))
for z in (.80, 1.20):
    trim(box("tile", (FX, FY - .025, z), (.92, .012, .05), "gold:1"))
trough = box("trough", (FX, FY - .36, .32), (1.35, .72, .56), "stone:1@rock", .04, 2)
boolean(trough, box("cut", (FX, FY - .36, .52), (1.09, .48, .40), "stone@rock"))
add(trough)
trim(box("tw", (FX, FY - .36, .505), (1.09, .48, .01), "sage:1"))
trim(tube("spout", [(FX, FY, 1.02), (FX, FY - .20, 1.02), (FX, FY - .25, .95)], .024, "gold", 10))
trim(tube("stream", [(FX, FY - .25, .95), (FX, FY - .27, .70), (FX, FY - .27, .50)], [.010, .012, .014], "sage:3", 8))
trim(cyl("valve", (FX, FY - .12, 1.07), .035, .02, "gold", seg=8))
detail.extend(fountain_stones(FX, FY, rng))
empty("Tap_0", (FX, FY - .22, .95))

# picnic table
PX, PY = 7.3, 6.2
for k in range(5):
    add(box("ptop", (PX + (k - 2) * .173, PY, .78), (.164, 1.9, .05), ("ochre", "ochre:1", "ochre")[k % 3], .012, 1))
    for s in (-1, 1):
        for t in (-.04, .04):
            trim(cyl("nail", (PX + (k - 2) * .173 + t, PY + s * .62, .806), .009, .004, METAL, "Z", 8))
for s in (-1, 1):
    for t in (-1, 1):
        add(box("pseat", (PX + s * .72 + t * .077, PY, .47), (.146, 1.9, .05), "ochre:1" if t < 0 else "ochre", .012, 1))
        trim(box("pslant", (PX + t * .30, PY + s * .62, .40), (.09, .06, .80), "umber", .01, 1, rot=(0, -t * 32, 0)))
    trim(box("pcross", (PX, PY + s * .62, .735), (.80, .07, .05), "umber", .008, 1))
    for x in (-.29, .29):
        detail.extend(bolt((PX + x, PY + s * .665, .42), .014, METAL, "Y", s))
    add(box("pleg", (PX, PY + s * .62, .41), (.10, .09, .72), "umber", .01, 1))
    add(box("pbar", (PX, PY + s * .62, .42), (1.55, .07, .07), "umber", .01, 1))
add(cyl("bin", (6.0, 3.55, .42), .27, .74, "olive", seg=22, bev=.02))
trim(cyl("binr", (6.0, 3.55, .74), .278, .05, "olive:-1", seg=22))
for k in range(24):  # ribbed sides, rolled rim
    q = 2 * math.pi * k / 24
    trim(box("binrib", (6.0 + .272 * math.cos(q), 3.55 + .272 * math.sin(q), .40), (.014, .026, .60), "olive:1", .005, 1, rot=(0, 0, math.degrees(q))))
trim(place(revolve("binl", [(-.012, .235), (-.012, .285), (.0, .292), (.012, .285), (.012, .235)], METAL, 30, "Z"), (6.0, 3.55, .795)))
trim(cyl("bind", (6.0, 3.55, .795), .236, .004, "ink", seg=26))
for s in (-1, 1):
    trim(tube("binh", [(6.0 + s * .275, 3.47, .60), (6.0 + s * .325, 3.49, .57), (6.0 + s * .325, 3.61, .57), (6.0 + s * .275, 3.63, .60)], .009, METAL, 8))

# depot: a small open shed where fridges wait and goods are handed in
DX, DY = 7.75, -.2
for x in (-1.45, 1.45):
    for y in (-1.75, 1.75):
        add(box("dpost", (DX + x, DY + y, 1.35), (.14, .14, 2.7), "umber", .015, 1))
add(prism("droof", [(DY - 2.25, 2.62), (DY + 2.25, 2.92), (DY + 2.25, 3.02), (DY - 2.25, 2.72)], DX - 1.85, DX + 1.85, "teal"))
slope = math.degrees(math.atan2(.30, 4.5))
for k in range(24):  # corrugated sheet on rafters
    trim(tube("dcorr", [(DX - 1.80 + k * 3.6 / 23, DY - 2.27, 2.722), (DX - 1.80 + k * 3.6 / 23, DY + 2.27, 3.024)], .036, "teal:1" if k % 6 == 0 else "teal", 8))
for k in range(5):
    trim(box("draft", (DX - 1.6 + k * .8, DY, 2.700), (.09, 4.3, .12), "umber", .01, 1, rot=(slope, 0, 0)))
for s in (-1, 1):
    trim(box("dbeam", (DX, DY + s * 1.75, 2.60 + s * .075), (3.2, .12, .12), "umber", .01, 1))
    for x in (-1, 1):
        trim(box("dbrace", (DX + x * 1.20, DY + s * 1.75, 2.36), (.08, .07, .66), "umber", .01, 1, rot=(0, -x * 45, 0)))
        trim(box("dshoe", (DX + x * 1.45, DY + s * 1.75, .14), (.20, .20, .18), METAL, .012, 1))
        for t in (-1, 1):
            detail.extend(bolt((DX + x * 1.45 + t * .055, DY + s * 1.75 - .100, .16), .013, METAL, "Y", -1))
trim(place(revolve("dshade", [(.0, .035), (-.02, .075), (-.07, .15), (-.10, .195), (-.105, .190), (-.06, .140), (-.005, .03)], "cream:2@paint", 26, "Z"), (DX - .2, DY, 2.56)))
trim(blob("dbulb", (DX - .2, DY, 2.47), (.055, .055, .06), "!Glow", 2))
trim(prism("droofe", [(DY - 2.28, 2.60), (DY - 2.22, 2.60), (DY - 2.22, 2.74), (DY - 2.28, 2.74)], DX - 1.88, DX + 1.88, "gold"))
for k in range(4):
    add(box("dback", (DX + 1.45, DY, .42 + k * .46), (.05, 3.5, .42), "ochre" if k % 2 else "ochre:1", .012, 1))
    for y in (-1.66, 0, 1.66):
        for t in (-.10, .10):
            trim(cyl("nail", (DX + 1.422, DY + y, .42 + k * .46 + t), .011, .006, METAL, "X", 8))
trim(box("dbatten", (DX + 1.40, DY, 1.12), (.05, .10, 1.86), "umber", .008, 1))
add(box("dpallet", (DX + .45, DY + .25, .08), (1.73, 2.88, .06), "umber", .008, 1))
for k in range(12):
    add(box("dpb", (DX + .45, DY + .25 + (k - 5.5) * .2415, .130), (1.75, .225, .040), ("ochre", "ochre:1", "ochre:-1")[k % 3], .008, 1))
    for x in (-.78, 0, .78):
        trim(cyl("nail", (DX + .45 + x, DY + .25 + (k - 5.5) * .2415, .151), .010, .004, METAL, "Z", 8))
add(box("dboard", (DX, DY - 2.02, 3.02), (2.5, .10, .52), "wine", .03, 2))
text("DEPO", (DX, DY - 2.075, 3.02), .40, "cream:3")
text("DEPO", (DX, DY - 1.965, 3.02), .40, "cream:3", True)
for k in range(4):
    add(box("dtable", (DX - 1.0 + (k - 1.5) * .189, DY - 1.25, .82), (.182, .95, .06), "ochre:1" if k % 2 else "ochre", .010, 1))
for s in (-1, 1):
    trim(box("dapron", (DX - 1.0 + s * .30, DY - 1.25, .735), (.035, .80, .11), "umber", .006, 1))
    trim(box("dapron", (DX - 1.0, DY - 1.25 + s * .40, .735), (.60, .035, .11), "umber", .006, 1))
    trim(box("dstr", (DX - 1.0, DY - 1.25 + s * .40, .22), (.56, .045, .05), "umber", .006, 1))
for x in (-.3, .3):
    for y in (-.4, .4):
        add(box("dleg", (DX - 1.0 + x, DY - 1.25 + y, .42), (.07, .07, .74), "umber"))
trim(box("dbook", (DX - 1.05, DY - 1.35, .865), (.24, .32, .03), "teal", .006, 1))
trim(box("dbox", (DX - .82, DY - 1.0, .92), (.26, .18, .14), "gold", .012, 2))
empty("Depot_1", (DX - 1.0, DY - 1.25, 1.0))

# road sign
SX, SY = -8.2, -6.3
for x in (-.55, .55):
    add(box("post", (SX + x, SY, 2.4), (.14, .14, 4.8), "umber:1", .015, 1))
add(box("board1", (SX, SY, 4.30), (2.3, .20, 1.05), "rust", .05, 2))
add(box("board2", (SX, SY, 3.35), (1.9, .18, .62), "cream:1", .04, 2))
for s in (-1, 1):  # bulbs around the board, bolts through it
    for k in range(12):
        for z in (3.84, 4.76):
            trim(blob("bulb", (SX + (k - 5.5) * .19, SY + s * .108, z), (.024, .020, .024), "gold:1@ceramic", 1))
    for x in (-.55, .55):
        for z in (3.13, 3.57):
            detail.extend(bolt((SX + x, SY + s * .094, z), .020, METAL, "Y", s))
    trim(box("scapb", (SX + s * .55, SY, 4.86), (.20, .20, .05), "umber", .012, 1))
    trim(box("sfoot", (SX + s * .55, SY, .10), (.32, .32, .20), "taupe", .03, 1))
for back in (False, True):
    s = 1 if back else -1
    text("BENZİN", (SX, SY + s * .105, 4.30), .54, "cream:3", back)
    text("MOLA  WC", (SX, SY + s * .095, 3.35), .34, "wine", back)

# where goods lie: Goods_<kind>_<n>
def goods(kind, *at):
    for i, p in enumerate(at):
        empty(f"Goods_{kind}_{i}", p)


B2, B3 = .825, 1.325
goods("Canteen", (-4.35, SH - .06, B3), (-3.95, SH - .06, B3))
goods("Can", (-3.35, SH - .06, B3), (-3.05, SH - .06, B3), (-2.75, SH - .06, B3))
goods("Paper", (-1.85, SH - .06, B3), (-1.50, SH - .06, B3))
goods("Apple", (-4.35, SH - .06, B2), (-4.05, SH - .06, B2), (-3.75, SH - .06, B2), (-3.45, SH - .06, B2))
goods("Sandwich", (-1.85, SH - .06, B2), (-1.45, SH - .06, B2), (-1.05, SH - .06, B2))
goods("FirstAid", (-.75, SH - .04, B3), (.95, 6.75, 1.115))
goods("Bag", (-4.2, 5.45, .495), (-4.2, 6.35, .495))
goods("Jerrycan", (0, CY, .195))
goods("Wheel", (1.10, 3.72, .06), (2.12, 3.72, .06))
goods("Jack", (-3.05, SH - .06, B2))
goods("Tools", (-2.62, SH - .06, B2))
for i in range(4):
    empty(f"Goods_Fridge_{i}", (DX + .02 + (i // 2) * .80, DY - .50 + (i % 2) * 1.0, .15))
empty("Rest", (-3.2, 2.3, .06))

slips = notice_board(solid, detail, 1, -8.3, 3.2)
loading_place(solid, detail, 1, -8.3, .1)

a = finish(join("Station", solid), 34)
b = finish(join("StationDetail", detail), 34)
print("tris", tris([a]), tris([b]))
export(os.path.join(ART, "Models", "Station.fbx"))
p = arg("--preview")
if p:
    render_preview(p, [((-13, -17, 5.5), (0, 2, 1.6), 30), ((12, -10, 3.2), (0, 3, 1.4), 30), ((-3.2, 4.6, 1.75), (-1.5, 8.6, 1.0), 17),
                       ((3.75, 4.5, 1.7), (3.9, 8.6, .7), 18), ((-6, 2.8, 1.8), (-7.2, 7, .9), 30), ((2.6, -6, 2.2), (7.6, 0, 1.2), 30), ((-4, -4, 2.2), (-8.3, 3, 1.2), 26)], (1100, 650))
