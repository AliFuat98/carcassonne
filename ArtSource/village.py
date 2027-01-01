"""The village market: barn with goods, a house, a fountain. Run: blender -b -P ArtSource/village.py -- [--preview path]

Same frame as station.py: the road runs along X on the -Y side, the origin is the middle of the lot at ground level."""
import os, random, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build import *

reset()
finer()
style(-.2, 5.5, 1.1, dirt=.6, cream="plaster", rust="paint", wine="paint", stone="rock", taupe="rock", ochre="wood", umber="wood", teal="paint",
      sand="flat", gold="flat", ink="rubber", moss="leaves", sage="ceramic")
site = Site(4)
rng, solid, detail = site.rng, site.solid, site.detail
add, trim, tiles, ridge = solid.append, detail.append, site.tiles, site.ridge


# --- barn, open toward the yard ------------------------------------------------------------------
BX0, BX1, BY0, BY1 = -9.0, -2.6, 2.3, 6.9
add(box("bfloor", ((BX0 + BX1) / 2, (BY0 + BY1) / 2, .02), (BX1 - BX0 + .5, BY1 - BY0 + .5, .16), "taupe:1", .03, 1))
add(box("bback", ((BX0 + BX1) / 2, BY1, 1.45), (BX1 - BX0, .30, 2.9), "stone:-1"))
for x in (BX0, BX1):
    add(box("bside", (x, (BY0 + BY1) / 2 + .3, .75), (.30, BY1 - BY0 - .6, 1.5), "stone:-1"))
    for k in range(6):
        add(box("bplank", (x, (BY0 + BY1) / 2 + .3, 1.62 + k * .235), (.06, BY1 - BY0 - .6, .22), ("ochre", "ochre:-1", "ochre:1")[k % 3], .008, 1))
detail.extend(masonry(BY1 - .15, BX0 + .15, BX1 - .15, .10, 2.88, STONES, rng, -1, .32, .62))
detail.extend(masonry(BY1 + .15, BX0 - .15, BX1 + .15, 0, 2.90, STONES, rng, 1, .40, .80))
for x, s in ((BX0, -1), (BX1, 1)):
    detail.extend(masonry(x + s * .15, BY0 + .58, BY1 + .16, 0, 1.50, STONES, rng, s, .30, .60, axis="X"))
    detail.extend(masonry(x - s * .15, BY0 + .58, BY1 - .16, .10, 1.50, STONES, rng, -s, .32, .66, axis="X"))
    trim(box("coping", (x, (BY0 + BY1) / 2 + .3, 1.505), (.42, BY1 - BY0 - .5, .05), "taupe:1", .015, 1))
    for y in (BY0 + .75, (BY0 + BY1) / 2 + .3, BY1 - .3):  # uprights the planks are nailed to
        trim(box("batten", (x - s * .055, y, 2.22), (.06, .10, 1.42), "umber", .008, 1))
        for k in range(6):
            trim(cyl("nail", (x + s * .032, y, 1.62 + k * .235), .010, .006, "stone@metal", "X", 8))
for x in (BX0, (BX0 + BX1) / 2, BX1):
    add(box("bpost", (x, BY0, 1.5), (.20, .20, 3.0), "umber", .02, 1))
    for s in (-1, 1):
        if BX0 < x + s * .4 < BX1:
            add(box("brace", (x + s * .36, BY0, 2.62), (.09, .09, .95), "umber", .01, 1, rot=(0, s * 45, 0)))
            for u, z in ((.10, 2.36), (.63, 2.89)):  # wooden pegs
                trim(cyl("peg", (x + s * u, BY0 - .048, z), .014, .02, "ochre", "Y", 10))
    trim(box("bshoe", (x, BY0, .16), (.27, .27, .16), "taupe", .025, 1))
    trim(box("birons", (x, BY0 - .104, 2.86), (.06, .010, .34), "ink@metal", .003, 1))
add(box("bbeam", ((BX0 + BX1) / 2, BY0, 3.02), (BX1 - BX0 + .6, .22, .22), "umber", .02, 1))
RY, RZ = (BY0 + BY1) / 2, 4.35
for x in (BX0 + .06, BX1 - .06):
    add(prism("gable", [(BY0, 3.0), (BY1, 3.0), (RY, RZ)], x - .04, x + .04, "ochre:-1"))
tiles(BX0 - .45, BX1 + .45, BY0 - .55, 2.86, RY, RZ)
tiles(BX0 - .45, BX1 + .45, BY1 + .55, 2.86, RY, RZ)
ridge(BX0 - .45, BX1 + .45, RY, RZ + .10, .115)
trim(box("lampcord", (-5.8, 3.4, 3.1), (.01, .01, .7), "ink"))
trim(place(revolve("shade", [(.0, .055), (-.02, .085), (-.06, .16), (-.095, .205), (-.10, .200), (-.055, .150), (-.005, .05)], "teal", 26, "Z"), (-5.8, 3.4, 2.80)))
trim(cyl("lampn", (-5.8, 3.4, 2.80), .045, .07, "gold@metal", seg=16, bev=.008))
trim(blob("lamp", (-5.8, 3.4, 2.72), (.062, .062, .070), "!Glow", 2))
for k in range(5):  # tie beams under the roof
    trim(box("tie", (BX0 + .7 + k * (BX1 - BX0 - 1.4) / 4, RY, 2.98), (.12, BY1 - BY0, .14), "umber", .012, 1))
site.pallet(-7.35, 3.75)
site.pallet(-4.35, 3.75)
for i in range(4):
    empty(f"Goods_Melons_{i}", (-7.80 + (i % 2) * .90, 3.35 + (i // 2) * .80, .20))
    empty(f"Goods_Eggs_{i}", (-4.80 + (i % 2) * .90, 3.35 + (i // 2) * .80, .20))
# straw and sacks at the back
for bale in ((-8.2, 6.1, .36, 4), (-7.1, 6.15, .36, -3), (-7.7, 6.1, .88, 8)):
    site.hay(*bale)
for i, (x, y) in enumerate(((-3.5, 6.2), (-4.1, 6.3), (-3.8, 5.8))):
    site.sack(x, y, i)
site.stall(0, -1.15, 1.7)

# --- house: stone below, plaster and timber above -------------------------------------------------------
HX0, HX1, HY0, HY1 = 1.9, 8.2, 3.6, 8.6
mx, my = (HX0 + HX1) / 2, (HY0 + HY1) / 2
low = box("hlow", (mx, my, 1.25), (HX1 - HX0, HY1 - HY0, 2.6), "stone:-1")
boolean(low, box("cut", (4.0, HY0, 1.1), (1.05, .5, 2.2), "umber:-1"))
boolean(low, box("cut", (6.5, HY0, 1.45), (.9, .3, .9), "ink@flat"))
add(low)
detail.extend(masonry(HY0, HX0 - .04, HX1 + .04, 0, 2.52, STONES, rng, -1, .29, .56, ((3.40, 4.60, -1, 2.36), (5.98, 7.02, .93, 1.97))))
for x, s in ((HX0, -1), (HX1, 1)):
    detail.extend(masonry(x, HY0 - .04, HY1 + .04, 0, 2.52, STONES, rng, s, .31, .62, axis="X"))
detail.extend(masonry(HY1, HX0 - .04, HX1 + .04, 0, 2.52, STONES, rng, 1, .42, .85))
OUT = .45  # the upper floor stands out over the yard
add(box("hup", (mx, my - OUT / 2, 3.75), (HX1 - HX0 + .1, HY1 - HY0 + OUT, 2.4), "cream:1"))
for x in np.linspace(HX0 + .2, HX1 - .2, 6):
    add(box("bracket", (x, HY0 - .16, 2.42), (.13, .55, .13), "umber", .01, 1, rot=(-28, 0, 0)))
for x in np.linspace(HX0 + .2, HX1 - .2, 12):  # ends of the floor beams
    trim(box("joistend", (x, HY0 - OUT + .02, 2.48), (.11, .22, .11), "umber:1", .012, 1))
F = HY0 - OUT
for z in (2.58, 4.90):
    trim(box("beam", (mx, F - .01, z), (HX1 - HX0 + .2, .08, .16), "umber", .012, 1))
for x in (HX0, 3.35, 5.05, 6.75, HX1):
    trim(box("stud", (x, F - .01, 3.75), (.13, .08, 2.3), "umber", .012, 1))
    for z in (2.72, 4.78):
        for t in (-.03, .03):
            trim(cyl("peg", (x + t, F - .052, z), .012, .012, "ochre", "Y", 8))
for x, s in ((HX0 - .05, -1), (HX1 + .05, 1)):  # timbers on the short sides too
    for z in (2.58, 4.90):
        trim(box("beams", (x, my - OUT / 2, z), (.07, HY1 - HY0 + OUT, .16), "umber", .012, 1))
    for y in np.linspace(F + .06, HY1 - .06, 5):
        trim(box("studs", (x, y, 3.75), (.07, .13, 2.3), "umber", .012, 1))
for x0 in (HX0, 6.75):
    trim(box("diag", (x0 + .72, F - .005, 3.05), (.10, .06, 1.5), "umber", .01, 1, rot=(0, 52, 0)))
for x in (4.2, 5.9):
    trim(box("win", (x, F - .02, 3.80), (.80, .06, 1.15), "ink@flat", .01, 1))
    trim(box("wf", (x, F - .055, 3.80), (.05, .03, 1.15), "cream:2@paint", .006, 1))
    for z in (3.55, 4.02):
        trim(box("wf", (x, F - .055, z), (.80, .024, .035), "cream:2@paint", .005, 1))
    for s in (-1, 1):  # frame and casing
        trim(box("wfs", (x + s * .385, F - .055, 3.80), (.05, .034, 1.15), "cream:2@paint", .006, 1))
        trim(box("wft", (x, F - .055, 3.80 + s * .555), (.80, .034, .05), "cream:2@paint", .006, 1))
    trim(box("wsill", (x, F - .10, 3.235), (.94, .16, .045), "umber:1", .010, 1))
    trim(box("whead", (x, F - .07, 4.42), (.98, .11, .08), "umber:1", .012, 1))
    for s in (-1, 1):
        trim(box("shut", (x + s * .60, F - .06, 3.80), (.40, .036, 1.20), "teal:-1", .008, 1))
        for t in (-1, 1):  # stiles, rails, hinges and a catch
            trim(box("stile", (x + s * .60 + t * .175, F - .080, 3.80), (.05, .020, 1.20), "teal", .005, 1))
            trim(box("srail", (x + s * .60, F - .080, 3.80 + t * .57), (.31, .020, .06), "teal", .005, 1))
            trim(box("shinge", (x + s * .47, F - .094, 3.80 + t * .42), (.17, .008, .028), "ink@metal", .003, 1))
            trim(cyl("spin", (x + s * .40, F - .092, 3.80 + t * .42), .012, .06, "ink@metal", "Z", 10))
        trim(box("srail", (x + s * .60, F - .080, 3.80), (.31, .020, .05), "teal", .005, 1))
        for k in range(13):
            if k != 6:
                trim(box("slat", (x + s * .60, F - .080, 3.30 + k * .0835), (.30, .012, .062), "teal", 0, rot=(-32, 0, 0)))
    trim(box("flbox", (x, F - .20, 3.14), (.95, .24, .20), "umber:1", .012, 1))
    for k in range(7):
        trim(blob("fl", (x - .39 + k * .13, F - .20 + rng.uniform(-.05, .05), 3.29 + rng.uniform(0, .05)), (.075, .075, .07), ("rust:1@leaves", "moss", "cream:2@leaves", "moss")[k % 4], 1))
for k in range(6):  # planks
    trim(box("door", (4.0 + (k - 2.5) * .163, HY0 + .16, 1.08), (.157, .06, 2.12), ("teal", "teal:1", "teal", "teal:-1")[k % 4], .010, 1))
for z in (.42, 1.08, 1.76):
    trim(box("doorp", (4.0, HY0 + .118, z), (.90, .030, .13), "teal:-1", .008, 1))
    for k in range(6):
        for t in (-.035, .035):
            trim(blob("dstud", (4.0 + (k - 2.5) * .163, HY0 + .101, z + t), (.012, .008, .012), "ink@metal", 1))
for z in (.62, 1.56):  # long hinges
    trim(box("dhinge", (3.80, HY0 + .124, z), (.56, .010, .045), "ink@metal", .004, 1))
    trim(cyl("dpin", (3.505, HY0 + .115, z), .018, .09, "ink@metal", "Z", 12, .004))
trim(box("dlock", (4.38, HY0 + .120, 1.02), (.085, .016, .20), "gold@metal", .006, 1))
trim(place(revolve("dring", [(-.008, .040), (.0, .048), (.008, .040), (.0, .032)], "gold@metal", 22, "X"), (0, 0, 0)))
detail[-1].data.transform(Matrix.Rotation(math.radians(90), 4, "Z"))
place(detail[-1], (4.38, HY0 + .098, .985))
trim(blob("knob", (4.38, HY0 + .102, 1.035), (.018, .018, .018), "gold@metal", 2))
for s in (-1, 1):  # frame
    trim(box("djamb", (4.0 + s * .555, HY0 + .04, 1.10), (.11, .30, 2.20), "umber", .012, 1))
add(box("lintel", (4.0, HY0 - .03, 2.28), (1.5, .30, .18), "umber", .015, 1))
add(box("doorstep", (4.0, HY0 - .35, .10), (1.5, .7, .16), "taupe:1", .03, 1))
for s in (-1, 1):
    for k in range(3):
        trim(box("lowshut", (6.5 + s * (.62 + (k - 1) * .114), HY0 - .10, 1.45), (.110, .036, .92), ("teal", "teal:1", "teal")[k], .008, 1))
    for z in (1.15, 1.75):
        trim(box("lowsh", (6.5 + s * .62, HY0 - .124, z), (.34, .014, .07), "teal:-1", .005, 1))
        trim(box("lowhi", (6.5 + s * .55, HY0 - .134, z), (.22, .008, .026), "ink@metal", .003, 1))
    trim(box("lowj", (6.5 + s * .46, HY0 - .02, 1.45), (.07, .16, 1.0), "umber", .010, 1))
    trim(box("lowl", (6.5, HY0 - .02, 1.45 + s * .485), (1.06, .20, .08), "umber", .012, 1))
for x in (-.27, 0, .27):  # iron bars
    trim(cyl("lowbar", (6.5 + x, HY0 - .01, 1.45), .013, .92, "ink@metal", seg=12))
for z in (1.30, 1.62):
    trim(box("lowcross", (6.5, HY0 - .01, z), (.90, .010, .034), "ink@metal", .003, 1))
# gutter and its pipe
trim(tube("gutter", [(HX0 - .52, F - .67, 4.70), (HX1 + .52, F - .67, 4.68)], .062, "stone@metal", 10))
trim(tube("downpipe", [(HX1 + .40, F - .67, 4.64), (HX1 + .40, F - .60, 4.46), (HX1 + .22, F - .12, 4.20), (HX1 + .16, F - .02, 4.02), (HX1 + .16, F - .02, 2.80), (HX1 + .16, HY0 + .02, 2.36), (HX1 + .16, HY0 + .05, 1.2), (HX1 + .16, HY0 + .05, .20), (HX1 + .16, HY0 - .10, .10)], .040, "stone@metal", 10, bend=False))
for z in (3.7, 3.0):
    trim(cyl("clip", (HX1 + .16, F - .02, z), .048, .03, "ink@metal", seg=16))
# lantern beside the door
trim(tube("larm", [(4.86, HY0 - .04, 2.02), (4.86, HY0 - .16, 2.10), (4.86, HY0 - .26, 2.04)], .010, "ink@metal", 6))
trim(cyl("lroof", (4.86, HY0 - .26, 1.99), .075, .06, "ink@metal", seg=6, r2=.015))
trim(cyl("lglass", (4.86, HY0 - .26, 1.89), .042, .14, "!Glow", seg=12, r2=.055))
trim(cyl("lfoot", (4.86, HY0 - .26, 1.81), .050, .02, "ink@metal", seg=6))
HR = 6.45
ry = (F + HY1) / 2
for x in (HX0 + .02, HX1 - .02):
    add(prism("hgable", [(F, 4.9), (HY1, 4.9), (ry, HR)], x - .06, x + .06, "cream"))
tiles(HX0 - .5, HX1 + .5, F - .6, 4.72, ry, HR)
tiles(HX0 - .5, HX1 + .5, HY1 + .6, 4.72, ry, HR)
ridge(HX0 - .5, HX1 + .5, ry, HR + .10, .125)
add(box("chim", (6.9, ry + .9, 6.7), (.62, .62, 1.7), "stone:-1", .03, 1))
for s in (-1, 1):
    detail.extend(masonry(ry + .9 + s * .31, 6.57, 7.23, 5.86, 7.50, STONES, rng, s, .19, .34, deep=.05))
    detail.extend(masonry(6.9 + s * .31, ry + .57, ry + 1.23, 5.86, 7.50, STONES, rng, s, .19, .34, deep=.05, axis="X"))
for x in (6.74, 7.06):
    trim(cyl("chimp", (x, ry + .9, 7.76), .10, .30, "rust@plaster", seg=18, r2=.085, bev=.008))
    trim(cyl("chimh", (x, ry + .9, 7.905), .068, .02, "ink@flat", seg=16))
add(box("chimc", (6.9, ry + .9, 7.58), (.80, .80, .12), "taupe", .03, 1))
# bench, pots
for k in range(3):
    add(box("bench", (6.5, HY0 - .45 + (k - 1) * .128, .46), (1.8, .122, .06), ("ochre", "ochre:1", "ochre")[k], .012, 1))
trim(box("bstr", (6.5, HY0 - .45, .20), (1.36, .05, .07), "umber", .008, 1))
for x in (5.8, 7.2):
    add(box("bleg", (x, HY0 - .45, .22), (.08, .32, .44), "umber"))
for x, r in ((2.6, .24), (2.15, .18)):
    add(cyl("pot", (x, HY0 - .35, r * .9), r * .72, r * 1.8, "rust@plaster", seg=20, r2=r, bev=.01))
    trim(place(revolve("rimp", [(-.035, r * .96), (-.035, r * 1.10), (.030, r * 1.13), (.035, r * 1.08), (.035, r * .92)], "rust:1@plaster", 26, "Z"), (x, HY0 - .35, r * 1.8 - .02)))
    trim(cyl("saucer", (x, HY0 - .35, .025), r * .95, .04, "rust:-1@plaster", seg=22, r2=r * 1.05, bev=.008))
    for k in range(5):
        trim(blob("plant", (x + rng.uniform(-.1, .1), HY0 - .35 + rng.uniform(-.1, .1), r * 2 + rng.uniform(.05, .3)), (.15, .15, .14), "moss" if k % 3 else "rust:1@leaves", 1))

# --- fountain between the two --------------------------------------------------------------------------------
site.fountain(.1, 7.4)
site.road_sign("KÖY PAZARI", -8.6, -6.6)

# --- notice board and freight, right of the house front ---------------------------------------------------------
slips = notice_board(solid, detail, 0, 9.0, 2.2)
loading_place(solid, detail, 0, 9.0, -1.0)

a = finish(join("Village", solid), 34)
b = finish(join("VillageDetail", detail), 34)
print("tris", tris([a]), tris([b]))
export(os.path.join(ART, "Models", "Village.fbx"))
p = arg("--preview")
if p:
    render_preview(p, [((-9, -15, 5.0), (-.5, 3, 1.8), 30), ((-5.4, -3.2, 2.0), (-4.6, 4, 1.0), 24), ((3, -8, 2.2), (4, 4, 2.6), 30), ((8.6, -1.0, 1.6), (9.0, 2.2, 1.45), 26)], (1000, 640))
