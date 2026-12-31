"""The village market: barn with goods, a house, a fountain. Run: blender -b -P ArtSource/village.py -- [--preview path]

Same frame as station.py: the road runs along X on the -Y side, the origin is the middle of the lot at ground level."""
import os, random, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
style(-.2, 5.5, 1.1, cream="plaster", rust="paint", wine="paint", stone="rock", taupe="rock", ochre="wood", umber="wood", teal="paint",
      sand="flat", gold="flat", ink="rubber", moss="leaves", sage="ceramic")
rng = random.Random(4)
solid, detail = [], []
add = solid.append
trim = detail.append


def tiles(x0, x1, y0, z0, y1, z1, name="roof"):
    """One slope of a tiled roof from the eaves (y0, z0) to the ridge (y1, z1)."""
    d = Vector((0, y1 - y0, z1 - z0))
    n = Vector((0, -d.z, d.y)).normalized() * (1 if y1 > y0 else -1)
    a, b = Vector((0, y0, z0)), Vector((0, y1, z1))
    add(prism(name, [tuple((p + n * h).yz) for p, h in ((a, 0), (b, 0), (b, .10), (a, .10))], x0, x1, "rust:-1"))
    count = round((x1 - x0) / .30)
    for i in range(count):
        x = x0 + (i + .5) * (x1 - x0) / count
        trim(tube("tile", [Vector((x, 0, 0)) + a + n * .10 - d.normalized() * .05, Vector((x, 0, 0)) + b + n * .10], .075, ("rust", "rust:1", "rust", "rust:-1")[rng.randrange(4)], 6))


# --- barn, open toward the yard ------------------------------------------------------------------
BX0, BX1, BY0, BY1 = -9.0, -2.6, 2.3, 6.9
add(box("bfloor", ((BX0 + BX1) / 2, (BY0 + BY1) / 2, .02), (BX1 - BX0 + .5, BY1 - BY0 + .5, .16), "taupe:1", .03, 1))
add(box("bback", ((BX0 + BX1) / 2, BY1, 1.45), (BX1 - BX0, .30, 2.9), "stone"))
for x in (BX0, BX1):
    add(box("bside", (x, (BY0 + BY1) / 2 + .3, .75), (.30, BY1 - BY0 - .6, 1.5), "stone"))
    for k in range(6):
        add(box("bplank", (x, (BY0 + BY1) / 2 + .3, 1.62 + k * .235), (.06, BY1 - BY0 - .6, .22), ("ochre", "ochre:-1", "ochre:1")[k % 3], .008, 1))
for i in range(46):  # stones that stand out of the wall
    side = rng.randrange(3)
    s = (rng.uniform(.28, .5), .06, rng.uniform(.16, .26))
    if side == 2:
        trim(box("st", (rng.uniform(BX0 + .3, BX1 - .3), BY1 - .15, rng.uniform(.3, 2.7)), s, ("stone:1", "taupe:1", "stone:-1")[i % 3], .02, 1))
    else:
        trim(box("st", ((BX0 - .15, BX1 + .15)[side], rng.uniform(BY0 + .8, BY1 - .3), rng.uniform(.25, 1.35)), (s[1], s[0], s[2]), ("stone:1", "taupe:1", "stone:-1")[i % 3], .02, 1))
for x in (BX0, (BX0 + BX1) / 2, BX1):
    add(box("bpost", (x, BY0, 1.5), (.20, .20, 3.0), "umber", .02, 1))
    for s in (-1, 1):
        if BX0 < x + s * .4 < BX1:
            add(box("brace", (x + s * .36, BY0, 2.62), (.09, .09, .95), "umber", .01, 1, rot=(0, s * 45, 0)))
add(box("bbeam", ((BX0 + BX1) / 2, BY0, 3.02), (BX1 - BX0 + .6, .22, .22), "umber", .02, 1))
RY, RZ = (BY0 + BY1) / 2, 4.35
for x in (BX0 + .06, BX1 - .06):
    add(prism("gable", [(BY0, 3.0), (BY1, 3.0), (RY, RZ)], x - .04, x + .04, "ochre:-1"))
tiles(BX0 - .45, BX1 + .45, BY0 - .55, 2.86, RY, RZ)
tiles(BX0 - .45, BX1 + .45, BY1 + .55, 2.86, RY, RZ)
add(tube("ridge", [(BX0 - .45, RY, RZ + .12), (BX1 + .45, RY, RZ + .12)], .11, "rust:1", 8))
trim(box("lampcord", (-5.8, 3.4, 3.1), (.01, .01, .7), "ink"))
trim(cyl("lamp", (-5.8, 3.4, 2.70), .12, .10, "!Glow", seg=14, bev=.02))
# pallets
for x, y, w, d in ((-7.35, 3.75, 2.3, 1.9), (-4.35, 3.75, 2.3, 1.9)):
    for k in range(5):
        add(box("pal", (x, y - d / 2 + (k + .5) * d / 5, .185), (w, d / 5 - .05, .03), ("ochre", "ochre:1")[k % 2], .005, 1))
    for s in (-1, 0, 1):
        add(box("palb", (x + s * (w / 2 - .08), y, .135), (.12, d, .07), "umber:1"))
for i in range(4):
    empty(f"Goods_Melons_{i}", (-7.80 + (i % 2) * .90, 3.35 + (i // 2) * .80, .20))
    empty(f"Goods_Eggs_{i}", (-4.80 + (i % 2) * .90, 3.35 + (i // 2) * .80, .20))
# straw and sacks at the back
for x, y, z, a in ((-8.2, 6.1, .36, 4), (-7.1, 6.15, .36, -3), (-7.7, 6.1, .88, 8)):
    add(box("hay", (x, y, z), (1.0, .55, .52), "gold:1", .05, 2, rot=(0, 0, a)))
    for s in (-.25, .25):
        trim(box("hays", (x + s, y, z), (.03, .56, .53), "umber:1", rot=(0, 0, a)))
for i, (x, y) in enumerate(((-3.5, 6.2), (-4.1, 6.3), (-3.8, 5.8))):
    add(blob("sack", (x, y, .42), (.30, .25, .36), "sand@fabric", 2))
    trim(blob("neck", (x, y, .82), (.10, .09, .08), "sand:-1@fabric", 1))

# --- where goods are handed in: table with scales under an awning ------------------------------------
TX, TY = -1.15, 1.7
add(box("table", (TX, TY, .82), (1.5, .80, .06), "ochre:1", .012, 1))
for x in (-.65, .65):
    for y in (-.32, .32):
        add(box("tleg", (TX + x, TY + y, .42), (.08, .08, .78), "umber"))
for x in (-.9, .9):
    add(box("apost", (TX + x, TY + .65, 1.30), (.08, .08, 2.6), "umber", .01, 1))
    add(box("apost", (TX + x, TY - .70, 1.12), (.07, .07, 2.24), "umber", .01, 1))
for k in range(8):
    trim(prism("awn", [(TY + .72, 2.62), (TY + .72, 2.56), (TY - .85, 2.16), (TY - .85, 2.22)], TX - 1.08 + k * .27, TX - .81 + k * .27, "wine" if k % 2 else "cream:2"))
    trim(prism("awnf", [(TY - .85, 2.21), (TY - .85, 2.02), (TY - .83, 2.02), (TY - .83, 2.21)], TX - 1.08 + k * .27, TX - .81 + k * .27, "wine" if k % 2 else "cream:2"))
trim(cyl("scaleb", (TX + .42, TY, .90), .10, .10, "teal", seg=16, r2=.06))
trim(cyl("scalep", (TX + .42, TY, 1.0), .17, .025, "stone@metal", seg=20, bev=.006))
trim(cyl("dial", (TX + .42, TY - .14, .93), .06, .02, "cream:2@ceramic", "Y", 16))
trim(box("cash", (TX - .45, TY + .1, .91), (.30, .22, .12), "gold@wood", .012, 2))
trim(box("book", (TX - .02, TY - .1, .865), (.24, .32, .03), "teal", .006, 1))
empty("Depot_0", (TX, TY, 1.0))

# --- house: stone below, plaster and timber above -------------------------------------------------------
HX0, HX1, HY0, HY1 = 1.9, 8.2, 3.6, 8.6
mx, my = (HX0 + HX1) / 2, (HY0 + HY1) / 2
low = box("hlow", (mx, my, 1.25), (HX1 - HX0, HY1 - HY0, 2.6), "stone")
boolean(low, box("cut", (4.0, HY0, 1.1), (1.05, .5, 2.2), "umber:-1"))
boolean(low, box("cut", (6.5, HY0, 1.45), (.9, .3, .9), "ink@flat"))
add(low)
for i in range(60):
    side = rng.randrange(3)
    s = (rng.uniform(.28, .55), .06, rng.uniform(.16, .28))
    z = rng.uniform(.2, 2.35)
    if side == 0:
        x = rng.uniform(HX0 + .3, HX1 - .3)
        if abs(x - 4.0) < 1.0 or abs(x - 6.5) < .95:
            continue
        trim(box("st", (x, HY0, z), s, ("stone:1", "taupe:1", "stone:-1")[i % 3], .02, 1))
    else:
        trim(box("st", ((HX0, HX1)[side - 1], rng.uniform(HY0 + .3, HY1 - .3), z), (s[1], s[0], s[2]), ("stone:1", "taupe:1", "stone:-1")[i % 3], .02, 1))
OUT = .45  # the upper floor stands out over the yard
add(box("hup", (mx, my - OUT / 2, 3.75), (HX1 - HX0 + .1, HY1 - HY0 + OUT, 2.4), "cream:1"))
for x in np.linspace(HX0 + .2, HX1 - .2, 6):
    add(box("bracket", (x, HY0 - .16, 2.42), (.13, .55, .13), "umber", .01, 1, rot=(-28, 0, 0)))
F = HY0 - OUT
for z in (2.58, 4.90):
    trim(box("beam", (mx, F - .01, z), (HX1 - HX0 + .2, .08, .16), "umber", .012, 1))
for x in (HX0, 3.35, 5.05, 6.75, HX1):
    trim(box("stud", (x, F - .01, 3.75), (.13, .08, 2.3), "umber", .012, 1))
for x0 in (HX0, 6.75):
    trim(box("diag", (x0 + .72, F - .005, 3.05), (.10, .06, 1.5), "umber", .01, 1, rot=(0, 52, 0)))
for x in (4.2, 5.9):
    trim(box("win", (x, F - .02, 3.80), (.80, .06, 1.15), "ink@flat", .01, 1))
    trim(box("wf", (x, F - .055, 3.80), (.05, .03, 1.15), "cream:2@paint"))
    trim(box("wf", (x, F - .055, 3.95), (.80, .03, .05), "cream:2@paint"))
    for s in (-1, 1):
        trim(box("shut", (x + s * .60, F - .06, 3.80), (.40, .05, 1.20), "teal", .01, 1))
        for k in range(5):
            trim(box("slat", (x + s * .60, F - .09, 3.40 + k * .20), (.32, .02, .05), "teal:-1"))
    trim(box("flbox", (x, F - .20, 3.14), (.95, .24, .20), "umber:1", .012, 1))
    for k in range(7):
        trim(blob("fl", (x - .39 + k * .13, F - .20 + rng.uniform(-.05, .05), 3.29 + rng.uniform(0, .05)), (.075, .075, .07), ("rust:1@leaves", "moss", "cream:2@leaves", "moss")[k % 4], 1))
trim(box("door", (4.0, HY0 + .16, 1.08), (.98, .06, 2.12), "teal", .01, 1))
for k in range(3):
    trim(box("doorp", (4.0, HY0 + .12, .45 + k * .62), (.74, .03, .46), "teal:-1", .008, 1))
trim(blob("knob", (4.36, HY0 + .09, 1.08), (.035, .035, .035), "gold@metal", 2))
add(box("lintel", (4.0, HY0 - .03, 2.28), (1.5, .30, .18), "umber", .015, 1))
add(box("doorstep", (4.0, HY0 - .35, .10), (1.5, .7, .16), "taupe:1", .03, 1))
for s in (-1, 1):
    trim(box("lowshut", (6.5 + s * .62, HY0 - .05, 1.45), (.34, .05, .92), "teal", .01, 1))
trim(box("lowbar", (6.5, HY0 - .03, 1.45), (.05, .04, .9), "umber"))
HR = 6.45
ry = (F + HY1) / 2
for x in (HX0 + .02, HX1 - .02):
    add(prism("hgable", [(F, 4.9), (HY1, 4.9), (ry, HR)], x - .06, x + .06, "cream"))
tiles(HX0 - .5, HX1 + .5, F - .6, 4.72, ry, HR)
tiles(HX0 - .5, HX1 + .5, HY1 + .6, 4.72, ry, HR)
add(tube("hridge", [(HX0 - .5, ry, HR + .12), (HX1 + .5, ry, HR + .12)], .12, "rust:1", 8))
add(box("chim", (6.9, ry + .9, 6.7), (.62, .62, 1.7), "stone", .03, 1))
add(box("chimc", (6.9, ry + .9, 7.58), (.80, .80, .12), "taupe", .03, 1))
# bench, pots
add(box("bench", (6.5, HY0 - .45, .46), (1.8, .38, .07), "ochre", .012, 1))
for x in (5.8, 7.2):
    add(box("bleg", (x, HY0 - .45, .22), (.08, .32, .44), "umber"))
for x, r in ((2.6, .24), (2.15, .18)):
    add(cyl("pot", (x, HY0 - .35, r * .9), r * .72, r * 1.8, "rust@plaster", seg=16, r2=r, bev=.01))
    for k in range(5):
        trim(blob("plant", (x + rng.uniform(-.1, .1), HY0 - .35 + rng.uniform(-.1, .1), r * 2 + rng.uniform(.05, .3)), (.15, .15, .14), "moss" if k % 3 else "rust:1@leaves", 1))

# --- fountain between the two --------------------------------------------------------------------------------
FX, FY = .1, 7.4
add(prism("fstone", [(FX - .75, .02)] + [(FX + .75 * math.cos(q), 1.55 + .42 * math.sin(q)) for q in np.linspace(math.pi, 0, 13)] + [(FX + .75, .02)], FY, FY + .38, "stone", "Y"))
trim(prism("niche", [(FX - .50, .55)] + [(FX + .50 * math.cos(q), 1.38 + .34 * math.sin(q)) for q in np.linspace(math.pi, 0, 13)] + [(FX + .50, .55)], FY - .02, FY + .02, "teal", "Y"))
trough = box("trough", (FX, FY - .36, .32), (1.35, .72, .56), "stone:1", .04, 2)
boolean(trough, box("cut", (FX, FY - .36, .52), (1.09, .48, .40), "stone"))
add(trough)
trim(box("tw", (FX, FY - .36, .505), (1.09, .48, .01), "sage:1"))
trim(tube("spout", [(FX, FY, 1.02), (FX, FY - .20, 1.02), (FX, FY - .25, .95)], .024, "gold@metal", 10))
trim(tube("stream", [(FX, FY - .25, .95), (FX, FY - .27, .70), (FX, FY - .27, .50)], [.010, .012, .014], "sage:3", 8))
empty("Tap_0", (FX, FY - .22, .95))

# --- sign by the road -----------------------------------------------------------------------------------------
SX, SY = -8.6, -6.6
for x in (-1.15, 1.15):
    add(box("post", (SX + x, SY, 1.7), (.16, .16, 3.5), "umber:1", .015, 1))
add(box("sboard", (SX, SY, 2.95), (2.7, .14, .80), "teal", .04, 2))
for z in (2.60, 3.30):
    trim(box("sline", (SX, SY, z), (2.6, .155, .035), "gold@paint"))
for back in (False, True):
    trim(sign_text("KÖY PAZARI", (SX, SY + (.075 if back else -.075), 2.95), .40, "cream:3", back))
add(prism("sroof", [(SY - .35, 3.42), (SY + .35, 3.42), (SY, 3.68)], SX - 1.55, SX + 1.55, "rust"))

a = finish(join("Village", solid), 34)
b = finish(join("VillageDetail", detail), 34)
print("tris", tris([a]), tris([b]))
export(os.path.join(ART, "Models", "Village.fbx"))
p = arg("--preview")
if p:
    render_preview(p, [((-9, -15, 5.0), (-.5, 3, 1.8), 30), ((-5.4, -3.2, 2.0), (-4.6, 4, 1.0), 24), ((3, -8, 2.2), (4, 4, 2.6), 30)], (1000, 640))
