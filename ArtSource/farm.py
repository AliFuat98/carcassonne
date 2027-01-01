"""The farm: a barn, a silo, a wind pump, a small house. Run: blender -b -P ArtSource/farm.py -- [--preview path]

Same frame as village.py."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from build import *

reset()
finer()
common_style()
s = Site(41)
RED = ("wine", "wine:1", "wine", "wine:-1", "cream:2@paint")[:4]

# --- barn with a bent roof; what it sells stands under the lean-to in front -------------------------------------------
X0, X1, F, B = -9.2, -3.2, 4.3, 9.0
mx, my, E, K, T = (X0 + X1) / 2, (F + B) / 2, 3.4, 4.9, 5.9
IN = 1.35  # how far in the roof bends
shape = [(X0, E), (X0 + IN, K), (mx, T), (X1 - IN, K), (X1, E)]
s.walls(X0, X1, F, B, -.2, E, "wine:-1")
s.add(prism("attic", shape, F, B, "wine:-1", "Y"))


def top(u):
    d = min(u - X0, X1 - u)
    return E + d * (K - E) / IN if d < IN else K + (d - IN) * (T - K) / (mx - X0 - IN)


door = (-7.7, -4.7, 0, 2.7)
s.planks(F, X0, X1, .35, 0, RED, -1, top=lambda u: top(u) - .04, holes=[door, (mx - .55, mx + .55, 3.7, 4.8)])
s.planks(B, X0, X1, .35, 0, RED, 1, top=lambda u: top(u) - .04)
for x, e in ((X0, -1), (X1, 1)):
    s.planks(x, F, B, .35, E - .05, RED, e, "X")
s.base(X0, X1, F, B, .36, [(-7.75, -4.65, 1)])
for x in (X0, X1):
    for y, e in ((F, -1), (B, 1)):
        s.trim(box("ctrim", (x, y + e * .05, E / 2 + .2), (.18, .12, E - .4), "cream:2@paint", .01, 1))
# sliding doors, one half open
s.trim(box("dark", (-6.2, F - .02, 1.35), (3.0, .06, 2.7), "ink@flat", .005, 1), box("rail", (-6.2, F - .16, 2.82), (4.6, .06, .07), "ink@metal", .01, 1))
for x in (-7.75, -5.45):
    for k in range(7):
        s.trim(box("dboard", (x + (k - 3) * .214, F - .12, 1.38), (.208, .05, 2.6), RED[k % 4], .006, 1))
    for z in (.20, 1.38, 2.56):
        s.trim(box("dtrim", (x, F - .16, z), (1.50, .04, .13), "cream:2@paint", .008, 1))
    for e in (-1, 1):
        s.trim(box("dtrim", (x + e * .69, F - .16, 1.38), (.13, .04, 2.48), "cream:2@paint", .008, 1))
        s.trim(box("dtrim", (x, F - .155, 1.38 + e * .59), (.11, .035, 1.55), "cream:2@paint", .006, 1, rot=(0, 50, 0)))
        s.trim(cyl("wheel", (x + e * .5, F - .17, 2.76), .06, .03, "ink@metal", "Y", 16, .006))
# hay door above
s.trim(box("hdark", (mx, F - .02, 4.25), (1.1, .06, 1.1), "ink@flat", .005, 1), box("beamout", (mx, F - .45, T - .42), (.15, 1.2, .16), "umber", .012, 1), tube("rope", [(mx, F - .92, T - .5), (mx, F - .92, 4.65)], .012, "sand@fabric", 6), place(revolve("hook", [(-.02, .05), (-.02, .075), (.02, .075), (.02, .05)], "ink@metal", 16, "X"), (mx, F - .92, 4.58)))
for e in (-1, 1):
    s.trim(box("hframe", (mx + e * .60, F - .06, 4.25), (.12, .06, 1.3), "cream:2@paint", .008, 1), box("hframe", (mx, F - .06, 4.25 + e * .60), (1.1, .06, .12), "cream:2@paint", .008, 1))
s.hay(mx, F - .02, 3.97, 0)
for (ax, az), (bx, bz) in zip(shape, shape[1:]):  # roof: four slopes of ribbed sheet
    d = Vector((bx - ax, bz - az))
    n, L = Vector((-d.y, d.x)).normalized(), d.length
    ax2, az2 = (ax - d.x / L * .35, az - d.y / L * .35) if (ax, az) == shape[0] else (ax, az)
    bx2, bz2 = (bx + d.x / L * .35, bz + d.y / L * .35) if (bx, bz) == shape[-1] else (bx, bz)
    s.add(prism("sheet", [(ax2, az2), (bx2, bz2), (bx2 + n.x * .07, bz2 + n.y * .07), (ax2 + n.x * .07, az2 + n.y * .07)], F - .45, B + .35, "stone@metal", "Y"))
    c, l, tilt = Vector(((ax2 + bx2) / 2, (az2 + bz2) / 2)) + n * .085, math.hypot(bx2 - ax2, bz2 - az2), -math.degrees(math.atan2(d.y, d.x))
    for k in range(25):
        s.trim(box("rib", (c.x, F - .40 + k * (B - F + .70) / 24, c.y), (l, .035, .035), "stone:1@metal", .008, 1, rot=(0, tilt, 0)))
    for y, e in ((F - .46, -1), (B + .36, 1)):
        s.trim(box("verge", ((ax2 + bx2) / 2, y, (az2 + bz2) / 2 - .02), (l + .04, .05, .18), "cream:2@paint", .01, 1, rot=(0, tilt, 0)))
s.trim(box("cap", (mx, my, T + .13), (.34, B - F + .8, .06), "stone:1@metal", .02, 1))
# lean-to
s.add(box("lfloor", (mx, 2.65, .02), (6.4, 3.0, .16), "taupe:1", .03, 1))
for x in (X0 + .1, mx, X1 - .1):
    s.add(box("lpost", (x, 1.45, 1.25), (.16, .16, 2.3), "umber", .015, 1), box("lshoe", (x, 1.45, .18), (.24, .24, .16), "taupe", .025, 1))
    for e in (-1, 1):
        if X0 < x + e * .4 < X1:
            s.trim(box("lbr", (x + e * .30, 1.45, 2.14), (.08, .08, .78), "umber", .01, 1, rot=(0, e * 45, 0)))
s.add(box("lbeam", (mx, 1.45, 2.46), (6.5, .18, .18), "umber", .015, 1))
s.boards(X0 - .2, X1 + .2, 1.10, 2.44, F + .02, 3.22, ("umber:2@wood", "ochre:-1@wood", "umber:1@wood", "umber:1@wood"), 6)
s.pallet(-7.75, 2.75)
s.pallet(-4.65, 2.75)
for i in range(4):
    empty(f"Goods_Melons_{i}", (-8.20 + (i % 2) * .90, 2.35 + (i // 2) * .80, .20))
    empty(f"Goods_Eggs_{i}", (-5.10 + (i % 2) * .90, 2.35 + (i // 2) * .80, .20))

s.stall(3, -1.35, 1.6, "gold", "cream:2")

# --- silo -----------------------------------------------------------------------------------------------------------------
SX, SY, SR = -1.0, 7.0, 1.45
s.add(cyl("sbase", (SX, SY, .15), SR + .18, .5, "taupe:1", seg=36, bev=.03), cyl("silo", (SX, SY, 3.7), SR, 6.8, "stone:1@metal", seg=40), cyl("scone", (SX, SY, 7.65), SR + .12, 1.15, "teal:-1@metal", seg=40, r2=.22, bev=.02), cyl("scap", (SX, SY, 8.32), .26, .22, "teal@metal", seg=24, bev=.03))
for k in range(27):  # ribs pressed into the sheet
    s.trim(place(revolve("srib", [(-.045, SR - .01), (0, SR + .028), (.045, SR - .01)], "stone:1@metal" if k % 6 else "stone@metal", 40, "Z"), (SX, SY, .55 + k * .25)))
for k in range(16):
    q = 2 * math.pi * k / 16
    s.trim(tube("sseam", [(SX + r * math.cos(q), SY + r * math.sin(q), z) for r, z in ((SR + .13, 7.10), (.23, 8.24))], .018, "teal@metal", 6))
for e in (-.2, .2):  # ladder
    s.trim(tube("lad", [(SX + e, SY - SR - .16, .4), (SX + e, SY - SR - .16, 7.3), (SX + e, SY - SR + .22, 7.55)], .020, "ink@metal", 8))
for k in range(23):
    s.trim(tube("rung", [(SX - .2, SY - SR - .16, .6 + k * .295), (SX + .2, SY - SR - .16, .6 + k * .295)], .013, "ink@metal", 6))
s.trim(tube("chute", [(SX + SR - .1, SY - .4, 1.5), (SX + SR + .35, SY - .5, 1.25), (SX + SR + .40, SY - .52, .85)], .12, "stone@metal", 14))

# --- small house ------------------------------------------------------------------------------------------------------------
HX0, HX1, HF, HB = 2.4, 7.6, 4.6, 8.8
s.walls(HX0, HX1, HF, HB, -.2, 2.9, "cream:2")
s.base(HX0, HX1, HF, HB, .60, [(4.4, 5.6, 1)])
s.gable_roof(HX0, HX1, HF, HB, 2.9, 4.8, "cream:2@plaster")
s.turned((0, HF, 0), 0, s.door, 5.0, .95, 2.1, "moss:-1@paint")
for x in (3.3, 6.7):
    s.turned((0, HF, 0), 0, s.window, x, 1.65, .85, 1.05, "cream:2@paint", "moss:-1@paint", True)
s.turned((HX1, 6.7, 0), 90, s.window, 0, 1.65, .85, 1.05, "cream:2@paint", "moss:-1@paint")
s.turned((HX0, 6.7, 0), -90, s.window, 0, 1.65, .85, 1.05, "cream:2@paint", "moss:-1@paint")
s.chimney(6.4, 7.4, 3.5, 5.6, 1)
s.bench(6.7, HF - .55, 1.5)

# --- wind pump behind the house, its water runs into the trough in front ---------------------------------------------------------
WX, WY, H = 9.1, 7.0, 8.2
legs = [(a, b) for a in (-1, 1) for b in (-1, 1)]
at = lambda a, b, z: (WX + a * (1.0 - .82 * z / H), WY + b * (1.0 - .82 * z / H), z)
for a, b in legs:
    s.add(tube("wleg", [at(a, b, -.1), at(a, b, H)], .05, "stone@metal", 8), box("wfoot", (WX + a, WY + b, .08), (.30, .30, .2), "taupe:1", .03, 1))
lv = [0.1, 1.7, 3.2, 4.6, 5.9, 7.1, 8.0]
for i, z in enumerate(lv):
    for (a, b), (c, d) in (((-1, -1), (1, -1)), ((1, -1), (1, 1)), ((1, 1), (-1, 1)), ((-1, 1), (-1, -1))):
        if i:
            s.trim(tube("wbar", [at(a, b, z), at(c, d, z)], .024, "stone@metal", 6))
        if i + 1 < len(lv):
            s.trim(tube("wx", [at(a, b, z), at(c, d, lv[i + 1])], .014, "stone:1@metal", 6), tube("wx", [at(c, d, z), at(a, b, lv[i + 1])], .014, "stone:1@metal", 6))
s.add(box("wdeck", (WX, WY, H - .35), (1.1, 1.1, .06), "ochre", .01, 1), box("wgear", (WX, WY - .05, H + .22), (.30, .62, .34), "wine@metal", .05, 2))
n, hub = 18, Vector((WX, WY - .62, H + .26))
s.trim(cyl("whub", hub, .16, .16, "wine@metal", "Y", 24, .02), tube("wrod", [(WX, WY, H), (WX, WY, .9)], .022, "ink@metal", 8))
for r in (.72, 1.42):
    s.trim(place(revolve("wring", [(-.012, r - .012), (-.012, r + .012), (.012, r + .012), (.012, r - .012)], "stone@metal", 48), tuple(hub), (0, 0, 90)))
for k in range(n):
    q = 2 * math.pi * k / n
    blade = loft("blade", [[(-.075, -.035, .48), (.075, .035, .48), (.075, .043, .48), (-.075, -.027, .48)], [(-.175, -.075, 1.52), (.175, .075, 1.52), (.175, .083, 1.52), (-.175, -.067, 1.52)]], ("cream:2@metal", "stone:2@metal", "rust@metal")[2 if k % 6 == 0 else k % 2])
    s.trim(place(place(blade, (0, 0, 0), (0, math.degrees(q), 0)), tuple(hub)))
    if k % 3 == 0:
        s.trim(tube("spoke", [tuple(hub), tuple(hub + Vector((math.sin(q + .17), .02, math.cos(q + .17))) * 1.42)], .014, "ink@metal", 6))
s.trim(tube("wtail", [(WX, WY + .2, H + .26), (WX, WY + 1.35, H + .26)], .028, "stone@metal", 8), prism("wvane", [(WY + 1.15, H + .02), (WY + 1.25, H + .55), (WY + 2.1, H + .72), (WY + 2.1, H - .16)], WX - .012, WX + .012, "wine@paint"))
s.trim(tube("wpipe", [(WX, WY - .1, .9), (WX, WY - .9, .9), (WX, WY - 1.2, .9), (WX - .05, 4.4, .9)], .035, "stone@metal", 10))
s.fountain(WX, 4.2, "taupe:1@rock", "taupe:-1")

# --- around ---------------------------------------------------------------------------------------------------------------------------
for b in ((.9, 3.9, .28, 12), (1.6, 4.6, .28, -20), (1.0, 4.0, .80, 40)):
    s.hay(*b)
s.sack(-9.9, 3.0, 1)
s.sack(-9.95, 3.55, 2)
s.barrel(-2.75, 3.6)
s.rail_fence((-10.3, 9.4), (-10.3, 1.4))
s.rail_fence((-10.3, 9.4), (10.3, 9.4))
s.rail_fence((10.3, 9.4), (10.3, 3.0))
s.road_sign("ÇİFTLİK", -8.6, -6.6, "moss:-2")
notice_board(s.solid, s.detail, 3, 7.0, 2.2)
loading_place(s.solid, s.detail, 3, 9.0, -1.0)
save(s, "Farm", [((-10, -18, 6.0), (-.5, 4, 3.6), 27), ((-6, -5.5, 2.0), (-6, 4, 2.6), 24), ((3, -8, 2.4), (4.5, 6, 3.6), 24), ((8.0, -2.5, 2.2), (8.2, 5, 3.6), 24)])
