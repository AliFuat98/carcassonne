"""Things the players carry, and their inventory icons. Run: blender -b -P ArtSource/items.py -- [--preview path]

Every item stands on its origin with its front toward -Y. Object names match ItemKind in Items.cs."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
METAL = "stone"
style(reach=.10, shade=.8, stone="metal", gold="metal", taupe="metal", teal="paint", rust="paint", cream="flat", umber="leather", ochre="flat",
      olive="fabric", wine="paint", moss="paint", ink="rubber", sand="flat")


def lathe(name, pts, key, seg=20):
    """Solid of revolution around Z from (radius, z) points, bottom to top."""
    return loft(name, [[(r * math.cos(a), r * math.sin(a), z) for a in (2 * math.pi * k / seg for k in range(seg))] for r, z in pts], key)


def canteen():
    return [lathe("b", [(.034, 0), (.047, .008), (.050, .03), (.050, .150), (.044, .175), (.026, .192), (.024, .205)], "teal"),
            lathe("band", [(.0515, .055), (.0525, .06), (.0525, .10), (.0515, .105)], "cream"),
            cyl("cap", (0, 0, .222), .029, .036, "gold", bev=.005),
            tube("loop", [(.026, 0, .20), (.052, 0, .225), (.040, 0, .255), (0, 0, .262), (-.040, 0, .255), (-.052, 0, .225), (-.026, 0, .20)], .0045, "umber", 6)]


def apple():
    b = lathe("b", [(.010, .006), (.026, 0), (.043, .018), (.051, .045), (.047, .072), (.030, .088), (.010, .080)], "rust", 18)
    for p in b.data.polygons:
        if p.center.z > .066:
            p.material_index = slot(b, "rust:1")
    leaf = blob("l", (.020, 0, .108), (.021, .010, .003), "olive:1", 2, (0, -25, 20))
    return [b, tube("s", [(0, 0, .078), (.004, 0, .098), (.010, 0, .112)], .003, "umber", 6), leaf]


def can():
    return [lathe("b", [(.041, 0), (.044, .003), (.044, .010), (.042, .013), (.042, .107), (.044, .110), (.044, .117), (.041, .120)], METAL, 24),
            cyl("label", (0, 0, .060), .0432, .082, "gold", seg=24), cyl("stripe", (0, 0, .060), .0436, .030, "wine", seg=24),
            cyl("lid", (0, 0, .119), .037, .004, "stone:1", seg=24),
            box("tab", (0, -.012, .1225), (.012, .026, .003), "taupe", .001, 1)]


def sandwich():
    tri = lambda k: [(-.075 * k, .004), (.075 * k, .004), (0, .004 + .098 * k)]
    ps = []
    for y, d, key, k in ((-.030, .020, "sand:1", 1), (-.014, .008, "moss", 1.05), (-.005, .009, "rust:1", .97), (.004, .007, "gold:1", 1.03), (.017, .020, "sand:1", 1)):
        ps.append(bevel(prism("s", tri(k), y - d / 2, y + d / 2, key, "Y"), .003, 2))
    ps.append(bevel(prism("w", [(-.081, 0), (.081, 0), (.046, .047), (-.046, .047)], -.043, .030, "cream:2", "Y"), .003, 1))
    ps.append(box("sticker", (0, -.0435, .023), (.040, .002, .022), "teal"))
    return ps


def paper():
    ps = [revolve("r", [(-.050, .020), (-.050, .056), (.050, .056), (.050, .020)], "cream:4", 28, "Z"),
          revolve("c", [(-.049, .017), (-.049, .021), (.049, .021), (.049, .017)], "ochre", 20, "Z")]
    for p in ps:
        place(p, (0, 0, .050))
    ps.append(box("sheet", (.0555, -.012, .034), (.003, .030, .066), "cream:3", .001, 1))
    return ps


def firstaid():
    ps = [box("b", (0, 0, .092), (.27, .105, .180), "cream:2", .022, 3), box("seam", (0, 0, .092), (.274, .008, .184), "stone", .003, 1),
          tube("h", [(-.05, 0, .178), (-.045, 0, .208), (.045, 0, .208), (.05, 0, .178)], .008, "wine", 8)]
    for y in (-.0535, .0535):
        ps += [box("c1", (0, y, .092), (.100, .004, .034), "rust", .001, 1), box("c2", (0, y, .092), (.034, .0045, .100), "rust", .001, 1)]
    ps += [box("k", (x, -.004, .176), (.026, .024, .014), "gold", .003, 1) for x in (-.09, .09)]
    return ps


def bag():
    ps = [box("b", (0, 0, .215), (.31, .165, .42), "olive", .045, 4, taper=(.86, .84)),
          box("flap", (0, .006, .390), (.29, .175, .085), "olive:-1", .032, 3, taper=(.88, .86)),
          box("pocket", (0, .098, .140), (.215, .060, .175), "olive:1", .022, 3),
          box("pf", (0, .110, .222), (.225, .050, .040), "olive:-1", .014, 2),
          cyl("roll", (0, .010, .462), .046, .27, "wine", "X", 18, .008),
          tube("grab", [(-.045, -.070, .425), (-.035, -.085, .462), (.035, -.085, .462), (.045, -.070, .425)], .007, "umber", 6)]
    for x in (-.08, .08):
        ps += [box("strap", (x, .012, .435), (.024, .150, .110), "umber", .010, 2), box("buckle", (x, .098, .330), (.030, .010, .026), "gold", .003, 1),
               tube("shoulder", [(x, -.080, .385), (x * 1.10, -.125, .33), (x * 1.20, -.130, .22), (x * 1.35, -.088, .08)], .012, "umber", 8)]
    for s in (-1, 1):
        ps.append(box("side", (s * .155, .005, .125), (.040, .105, .14), "olive:1", .016, 2))
    return ps


def jerrycan():
    ps = [box("b", (0, 0, .200), (.34, .165, .40), "moss:-1", .030, 3),
          cyl("neck", (.105, 0, .412), .030, .04, METAL, seg=18), cyl("cap", (.105, 0, .438), .036, .026, "gold", seg=18, bev=.004)]
    for y in (-.045, 0, .045):
        ps.append(tube("h", [(-.125, y, .392), (-.115, y, .440), (.030, y, .440), (.045, y, .392)], .010, "olive", 8))
    for y in (-.083, .083):
        for a in (35, -35):
            ps.append(box("x", (0, y, .200), (.33, .010, .026), "olive", .004, 1, rot=(0, a, 0)))
        ps.append(box("drop", (0, y * 1.03, .200), (.085, .010, .085), "cream", .003, 1, rot=(0, 45, 0)))
    return ps


def spare():
    return [place(o, (0, 0, WHEEL_R), (0, 0, -90)) for o in wheel(1, (0, 0, 0))]


def jack(h):
    """Scissor jack. h: height of the saddle."""
    a, r = .095, (h - .055) / 2
    w = math.sqrt(max(.0001, a * a * (1 if h < .2 else 5.8) - r * r))  # the raised one is drawn with longer arms
    mid = .025 + r
    ps = [box("base", (0, 0, .010), (.11, .10, .020), "ink", .004, 1), box("saddle", (0, 0, h - .012), (.075, .075, .024), "ink", .004, 1),
          tube("screw", [(-w - .035, 0, mid), (w + .03, 0, mid)], .007, METAL, 8), cyl("nut", (w, 0, mid), .017, .05, "gold", "Y", 10), cyl("nut2", (-w, 0, mid), .017, .05, "gold", "Y", 10),
          tube("eye", [(-w - .035, 0, mid - .016), (-w - .052, 0, mid), (-w - .035, 0, mid + .016)], .005, METAL, 6)]
    for s in (-1, 1):
        for z0, z1 in ((.025, mid), (h - .025, mid)):
            for y in (-.030, .030):
                d = Vector((s * w, 0, z1)) - Vector((s * .018, 0, z0))
                ps.append(box("arm", (s * (w + .018) / 2, y, (z0 + z1) / 2), (d.length + .02, .008, .026), "rust", .002, 1, rot=(0, -math.degrees(math.atan2(d.z, d.x)), 0)))
    return ps


def tools():
    ps = [box("b", (0, 0, .055), (.260, .125, .110), "wine", .010, 2), box("lid", (0, 0, .118), (.264, .129, .022), "wine:1", .007, 2),
          tube("h", [(-.06, 0, .126), (-.055, 0, .160), (.055, 0, .160), (.06, 0, .126)], .008, "ink", 8)]
    ps += [box("k", (x, -.066, .108), (.028, .008, .034), "gold", .003, 1) for x in (-.08, .08)]
    # a wrench painted on the front
    ps += [box("w", (0, -.0635, .052), (.105, .003, .014), "cream:2", .001, 1, rot=(0, -20, 0)),
           cyl("w2", (.054, -.0635, .072), .017, .003, "cream:2", "Y", 6), cyl("w3", (-.054, -.0635, .032), .014, .003, "cream:2", "Y", 12)]
    return ps


# --- goods to trade ------------------------------------------------------------------------
def melon(at, r, seed):
    """A striped water melon."""
    n, rings = 18, []
    for q in np.linspace(.12, math.pi - .12, 9):
        k = [1 + .02 * math.sin(3 * q + i * 2) for i in range(n)]
        rings.append([(-r * 1.12 * math.cos(q), r * math.sin(q) * k[i] * math.cos(2 * math.pi * i / n), r * math.sin(q) * k[i] * math.sin(2 * math.pi * i / n)) for i in range(n)])
    b = loft("m", rings, "moss:1@paint")
    dark = slot(b, "teal:-2@paint")
    for p in b.data.polygons:
        if len(p.vertices) == 4 and round((math.atan2(p.center.z, p.center.y) / (2 * math.pi) * n - .5)) % 3 == 0:
            p.material_index = dark
    return place(b, at, (20 * math.sin(seed), 12 * math.cos(seed * 2), seed * 57))


def melons(bad=False):
    X, Y, Z = .60, .46, .27
    ps = [box("floor", (0, 0, .02), (X, Y, .03), "ochre")]
    for s in (-1, 1):
        for z in (.065, .155, .245):
            lean = 14 if bad and s < 0 and z > .2 else 0
            ps.append(box("slat", (0, s * (Y / 2 - .008), z), (X, .016, .070), "ochre:1" if z < .2 else "gold@wood", .003, 1, rot=(0, lean, 0)))
            ps.append(box("slat", (s * (X / 2 - .008), 0, z), (.016, Y - .03, .070), "ochre", .003, 1))
        for x in (-1, 1):
            ps.append(box("post", (x * (X / 2 - .028), s * (Y / 2 - .028), .14), (.034, .034, .27), "umber@wood", .004, 1))
    r = .112
    spots = [(-.17, -.10, .145), (.06, -.10, .15), (.18, .09, .145), (-.05, .10, .15), (-.20, .11, .14), (.19, -.11, .14), (-.07, 0, .305), (.12, .01, .31)]
    for i, p in enumerate(spots):
        if bad and i in (0, 3, 6):  # split open
            half = blob("h", (0, 0, 0), (r, r, r * .5), "moss:-1@paint", 2)
            ps.append(place(half, (p[0], p[1], p[2] - .02), (18, 12 * i, 0)))
            ps.append(cyl("flesh", (p[0], p[1], p[2] + .030), r * .93, .012, "rust:1@flat", seg=16, rot=(18, 12 * i, 0)))
            for k in range(5):
                ps.append(box("seed", (p[0] + .05 * math.cos(k * 1.3), p[1] + .05 * math.sin(k * 1.3), p[2] + .044), (.008, .014, .004), "ink", rot=(18, 0, 60 * k)))
        else:
            ps.append(melon(p, r * (1 - .05 * (i % 3)), i * 1.7))
    return ps


def eggs(bad=False):
    ps = []
    for t in range(4):
        tilt = (3 * t if bad else 0)
        z = .022 + t * .062
        ps.append(box("tray", (.012 * t * bad, 0, z), (.50, .50, .040), ("taupe@flat", "taupe:1@flat")[t % 2], .008, 1, rot=(0, tilt, 0), taper=(.97, .97)))
        for x in range(5):  # the bumpy rim
            for y in (-1, 1):
                ps.append(box("bump", ((x - 2) * .098, y * .235, z + .026), (.055, .035, .020), "taupe@flat", rot=(0, tilt, 0)))
    top = .022 + 3 * .062 + .030
    for x in range(5):
        for y in range(5):
            broken = bad and (x * 3 + y * 5) % 4 != 0
            at = ((x - 2) * .093, (y - 2) * .093, top + (.022 if not broken else 0))
            if broken:
                if (x + y) % 2:
                    ps.append(cyl("white", (at[0], at[1], top - .004), .046, .006, "cream:4@ceramic", seg=9))
                    ps.append(blob("yolk", (at[0], at[1], top), (.021, .021, .012), "gold:1@ceramic", 1))
                else:
                    ps.append(blob("shell", (at[0], at[1], top), (.030, .032, .016), "cream:2@ceramic", 1, (20, 30 * x, 0)))
            else:
                ps.append(blob("egg", at, (.032, .032, .042), ("cream:3", "cream:2", "sand:1")[(x + 2 * y) % 3] + "@ceramic", 2))
    if not bad:
        for a in (0, 90):
            ps += [place(box("string", (0, 0, top - .010), (.52, .010, .008), "wine@fabric"), (0, 0, 0), (0, 0, a))]
    return ps


FRIDGE = (.74, .68, 1.65)


def fridge(bad=False):
    X, Y, Z = FRIDGE
    ps = [box("b", (0, .025, .055 + (Z - .055) / 2), (X, Y - .05, Z - .055), "sage:2@paint", .055, 4)]
    LOW, HX = .56, -X / 2 + .075          # height of the gap between the two doors, and where the handle is
    MID = (LOW + .014 + Z) / 2
    door = [box("d", (0, -Y / 2 + .025, MID), (X - .006, .055, Z - LOW - .014), "sage:3@paint", .028, 3),
            box("h", (HX, -Y / 2 - .034, .94), (.034, .034, .36), "stone@metal", .011, 2), box("h1", (HX, -Y / 2 - .012, 1.08), (.024, .034, .024), "stone@metal"),
            box("h2", (HX, -Y / 2 - .012, .80), (.024, .034, .024), "stone@metal"),
            box("badge", (.15, -Y / 2 - .008, Z - .17), (.21, .014, .042), "gold@metal", .005, 1), box("line", (0, -Y / 2 - .005, LOW + .035), (X - .06, .008, .014), "stone@metal")]
    low = [box("l", (0, -Y / 2 + .025, (.075 + LOW) / 2), (X - .006, .055, LOW - .075), "sage:3@paint", .026, 3), box("lh", (0, -Y / 2 - .012, LOW - .06), (.22, .026, .024), "stone@metal", .006, 1)]
    if bad:  # door hangs open, dented and scratched
        for o in door:
            place(o, (-X / 2, Y / 2 - .03, 0))
            place(o, (0, 0, 0), (0, 0, 0))
            place(o, (X / 2, -Y / 2 + .03, 0), (4, 0, 24))
        ps.append(box("in", (0, -Y / 2 + .045, MID), (X - .08, .012, Z - LOW - .10), "ink@paint", .004, 1))
        for x, z, a in ((.15, .38, 35), (-.12, .25, -20), (.24, 1.25, 60)):
            ps.append(box("scratch", (x, -Y / 2 - .004, z), (.14, .010, .012), "rust:-1@paint", rot=(0, a, 0)))
        for s in (-1, 1):
            ps.append(blob("dent", (s * X / 2, .06, .95 - s * .25), (.010, .13, .17), "sage@paint", 2))
    ps += door + low
    for x in (-X / 2 + .08, X / 2 - .08):
        for y in (-Y / 2 + .09, Y / 2 - .07):
            ps.append(cyl("foot", (x, y, .030), .030, .060, "ink@rubber", seg=10))
    return ps


def strap(w, d, h):
    """A webbing strap over the top and down both sides, with its ratchet."""
    g, t = .008, .010
    ps = [box("top", (0, 0, h + g), (w + 2 * g + t, .050, t), "gold@fabric")]
    for s in (-1, 1):
        ps += [box("side", (s * (w / 2 + g), 0, h / 2), (t, .050, h), "gold@fabric"), box("ring", (s * (w / 2 + g + .010), 0, .02), (.030, .080, .040), "stone@metal", .006, 1)]
    ps += [box("ratchet", (w * .22, 0, h + .026), (.11, .066, .030), "stone@metal", .008, 1), box("lever", (w * .22 + .03, 0, h + .044), (.10, .050, .014), "wine@paint", .004, 1)]
    return ps


def sling():
    """The straps a porter carries a fridge with, over both shoulders. Its back (y = Y / 2) is against the porter's."""
    X, Y, Z = FRIDGE
    B, H, ps = Y / 2, .86, []             # H: as high as the shoulders
    for s in (-1, 1):
        x = s * .125
        ps += [tube("over", [(x, B - .01, H - .03), (x, B + .06, H + .03), (x, B + .17, H + .03), (x * 1.06, B + .31, H - .05), (x * 1.16, B + .385, H - .17), (x * 1.40, B + .395, H - .28), (x * 1.85, B + .30, H - .36), (x * 2.15, B + .13, H - .42), (x * 2.0, B - .01, H - .44)], .017, "gold@fabric", 8),
               box("buckle", (x * 1.10, B + .355, H - .11), (.056, .030, .045), "stone@metal", .006, 1, rot=(12, 0, 0))]
    g, t = .006, .010                     # and twice around the fridge
    for z in (H - .42, H):
        ps += [box("front", (0, -Y / 2 - .006, z), (X + 2 * g, t, .050), "gold@fabric"), box("back", (0, Y / 2 + g, z), (X + 2 * g, t, .050), "gold@fabric")]
        ps += [box("side", (s * (X / 2 + g), 0, z), (t, Y + 2 * g, .050), "gold@fabric") for s in (-1, 1)]
    return ps


KINDS = {"Canteen": canteen, "Apple": apple, "Can": can, "Sandwich": sandwich, "Paper": paper, "FirstAid": firstaid, "Bag": bag, "Jerrycan": jerrycan,
         "Wheel": spare, "Jack": lambda: jack(.12), "Tools": tools, "Melons": melons, "Eggs": eggs, "Fridge": fridge}
MORE = {"MelonsBad": lambda: melons(True), "EggsBad": lambda: eggs(True), "FridgeBad": lambda: fridge(True),
        "MelonsStrap": lambda: strap(.60, .46, .42), "EggsStrap": lambda: strap(.50, .50, .30), "FridgeStrap": lambda: strap(*FRIDGE), "FridgeSling": sling}
obs = {}
for n, f in KINDS.items():
    obs[n] = finish(join(n, f()), 42)
    print(f"  {n}: {tris([obs[n]])} {tuple(round(v, 3) for v in obs[n].dimensions)}")
for n, f in MORE.items():
    obs[n] = finish(join(n, f()), 42)
    print(f"  {n}: {tris([obs[n]])}")
obs["JackUp"] = finish(join("JackUp", jack(.46)), 42)  # the jack while it holds the car
export(os.path.join(ART, "Models", "Items.fbx"))

# --- icons ---------------------------------------------------------------------------------
sc = bpy.context.scene
sc.render.film_transparent = True
icons = os.path.join(ART, "Icons")
os.makedirs(icons, exist_ok=True)
for n, ob in obs.items():
    if n not in KINDS:
        continue
    for o in [o for o in bpy.data.objects if o.type in ("LIGHT", "CAMERA")]:
        bpy.data.objects.remove(o)  # every preview adds its own sun
    d = max(ob.dimensions)
    c = Vector((0, 0, ob.dimensions.z / 2))
    front = 1 if n == "Bag" else -1
    render_preview(os.path.join(icons, n), [(c + Vector((d * 1.5, front * d * 3.4, d * 1.3)), c, 88)], (160, 160), [o for o in obs if o != n])
    os.replace(os.path.join(icons, n + "_0.png"), os.path.join(icons, n + ".png"))
p = arg("--preview")
if p:
    for o in [o for o in bpy.data.objects if o.type in ("LIGHT", "CAMERA")]:
        bpy.data.objects.remove(o)
    sc.render.film_transparent = False
    big = [n for n in obs if n.startswith(("Mel", "Egg", "Fri"))]
    for i, (n, ob) in enumerate((n, o) for n, o in obs.items() if n not in big):
        ob.location.x = (i - 5.5) * -.36
    obs["Wheel"].location.y = .5
    for i, n in enumerate(big):
        obs[n].location = ((i % 6 - 2.5) * -.8, 20, 0)
    for n in ("Melons", "Eggs", "Fridge"):
        obs[n + "Strap"].location = obs[n].location
    obs["FridgeSling"].location = (3, 20, 0)
    render_preview(p + "_goods", [((.6, 15.6, 2.3), (.4, 20, .45), 40)], (1500, 700))
    render_preview(p, [((0, -3.2, 1.1), (0, 0, .16), 28), ((0, 3.2, 1.1), (0, 0, .16), 28), ((-1.5, -1.6, .7), (-1.5, 0, .14), 42)], (1500, 480))
