"""The pasture in the hills: a chalet, a milk shed, a log trough. Run: blender -b -P ArtSource/pasture.py -- [--preview path]

Same frame as village.py."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from highland import *

reset()
finer()
common_style()
s = Site(51)

highland(s, 3.5, -2.5, 2.9, -6.1, 5.4)
s.stall(4, -1.0, 1.6, "rust", "cream:2")

# --- milk shed, open toward the yard ---------------------------------------------------------------------------------
X0, X1, F, B = 2.2, 7.4, 4.4, 8.2
mx = (X0 + X1) / 2
s.add(box("floor", (mx, (F + B) / 2, .02), (X1 - X0 + .5, B - F + .5, .16), "taupe:1", .03, 1), box("back", (mx, B, 1.3), (X1 - X0, .24, 2.6), "umber@wood"))
s.planks(B - .12, X0, X1, .10, 2.6, LOGS, -1)
s.planks(B + .12, X0, X1, 0, 2.6, LOGS, 1)
for x, e in ((X0, -1), (X1, 1)):
    s.add(box("side", (x, (F + B) / 2 + .3, .55), (.28, B - F - .6, 1.1), "stone:-1"), prism("gable", [(F + .2, 2.55), (B, 2.55), ((F + B) / 2, 3.95)], x - .04, x + .04, "umber@wood"))
    s.detail.extend(masonry(x + e * .14, F + .56, B + .14, 0, 1.1, STONES, s.rng, e, .28, .56, axis="X"))
    s.detail.extend(masonry(x - e * .14, F + .56, B - .14, .1, 1.1, STONES, s.rng, -e, .28, .56, axis="X"))
    s.trim(box("coping", (x, (F + B) / 2 + .3, 1.12), (.42, B - F - .5, .06), "taupe:1", .015, 1))
    s.planks(x + e * .04, F + .2, B, 2.5, 3.9, LOGS, e, "X", lambda v: 3.90 - abs(v - (F + B) / 2) * .74)
for x in (X0, mx, X1):
    s.add(cyl("post", (x, F, 1.3), .10, 2.6, "ochre:-1@wood", seg=14, bev=.01), box("shoe", (x, F, .16), (.26, .26, .16), "taupe", .025, 1))
    for e in (-1, 1):
        if X0 < x + e * .4 < X1:
            s.trim(box("brace", (x + e * .32, F, 2.30), (.08, .08, .84), "umber@wood", .01, 1, rot=(0, e * 45, 0)))
s.add(cyl("beam", (mx, F, 2.66), .12, X1 - X0 + .7, "ochre:-1@wood", "X", 14, .012))
for y, e in ((F, -1), (B, 1)):
    s.boards(X0 - .5, X1 + .5, y + e * .5, 2.42, (F + B) / 2, 4.0, SHINGLES, 6)
for e in (-1, 1):
    s.trim(box("ridgeb", (mx, (F + B) / 2 + e * .10, 4.10), (X1 - X0 + 1.1, .26, .035), "umber:2@wood", .006, 1, rot=(-e * 35, 0, 0)))


def churn(x, y, z=.10):
    """A milk can."""
    prof = [(0, .001), (0, .165), (.02, .175), (.44, .175), (.50, .160), (.56, .100), (.62, .095), (.64, .120), (.66, .120), (.68, .105), (.70, .04), (.70, .001)]
    s.add(place(revolve("churn", prof, "stone:2@metal", 28, "Z"), (x, y, z)))
    for h in (.06, .42):
        s.trim(place(revolve("cband", [(-.012, .172), (-.012, .184), (.012, .184), (.012, .172)], "stone@metal", 28, "Z"), (x, y, z + h)))
    for e in (-1, 1):
        s.trim(tube("cear", [(x + e * .165, y, z + .40), (x + e * .235, y, z + .44), (x + e * .225, y, z + .53), (x + e * .125, y, z + .545)], .011, "stone@metal", 8))


for x, y in ((2.8, 7.6), (3.25, 7.65), (3.7, 7.55), (3.02, 7.15), (3.5, 7.1)):
    churn(x, y)
for k, z in enumerate((.62, 1.20, 1.78)):  # shelf with cheese
    s.add(box("shelf", (6.0, 7.75, z), (2.1, .46, .05), "ochre:1@wood", .008, 1))
    for j in range(5):
        for l in range(1 + (j + k) % 2):
            s.trim(cyl("cheese", (5.18 + j * .41, 7.74, z + .085 + l * .115), .165, .11, ("gold:1@flat", "gold@flat", "cream:1@flat")[(j + k + l) % 3], seg=26, bev=.022))
for x in (4.92, 7.08):
    s.add(box("shpost", (x, 7.75, 1.0), (.07, .44, 1.9), "umber@wood", .01, 1))
s.hay(4.6, 7.3, .36, 8)

# --- water: a hollowed log fed by a wooden pipe -----------------------------------------------------------------------------
WX, WY = .6, 5.3
q = np.linspace(math.pi, 2 * math.pi, 15)
outer = [(WY + .36 * math.cos(a), .72 + .40 * math.sin(a)) for a in q]
inner = [(WY + .27 * math.cos(a), .72 + .30 * math.sin(a)) for a in q[::-1]]
s.add(prism("trough", outer + inner, WX - 1.1, WX + 1.1, "ochre:-1@wood"))
for e in (-1, 1):
    s.add(prism("tend", outer, WX + e * 1.1 - .06, WX + e * 1.1 + .06, "ochre@wood"), box("tfoot", (WX + e * .75, WY, .20), (.22, .80, .40), "stone", .04, 2))
s.trim(box("water", (WX, WY, .645), (2.1, .51, .01), "sage:1@ceramic"))
s.add(cyl("tpost", (WX, WY + .62, .75), .11, 1.7, "ochre:-1@wood", seg=14, bev=.02))
s.trim(tube("tpipe", [(WX, WY + .75, 1.24), (WX, WY + .02, 1.16)], .050, "ochre@wood", 12), tube("stream", [(WX, WY + .02, 1.14), (WX, WY - .05, .95), (WX, WY - .06, .64)], [.012, .013, .016], "sage:3@ceramic", 8))
empty("Tap_0", (WX, WY + .02, 1.14))

# --- around -----------------------------------------------------------------------------------------------------------------------
s.firewood(2.4, 4.9, 3.55, 1.0)
s.barrel(-2.0, 3.4)
churn(-2.0, 2.75, .02)
s.rail_fence((-10.3, 9.4), (-10.3, .6))
s.rail_fence((-10.3, 9.4), (10.3, 9.4))
s.rail_fence((10.3, 9.4), (10.3, 3.0))
s.bench(-6.9 + 2.3, 2.45, 1.5)
s.road_sign("YAYLA", -8.6, -6.6, "rust")
notice_board(s.solid, s.detail, 4, 9.0, 2.2)
loading_place(s.solid, s.detail, 4, 9.0, -1.0)
save(s, "Pasture", [((-10, -18, 6.0), (-.5, 4, 3.0), 27), ((-7, -6, 2.4), (-6, 4, 3.2), 24), ((3, -6, 2.4), (4, 6, 1.8), 24), ((.6, 1.6, 1.8), (.6, 5.3, .8), 24)])
