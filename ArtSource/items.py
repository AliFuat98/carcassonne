"""Things the players carry, and their inventory icons. Run: blender -b -P ArtSource/items.py -- [--preview path]

Every item stands on its origin with its front toward -Y. Object names match ItemKind in Items.cs."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
finer()
METAL = "stone"
style(reach=.10, shade=.8, dirt=.25, stone="metal", gold="metal", taupe="metal", teal="paint", rust="paint", cream="flat", umber="leather", ochre="flat",
      olive="fabric", wine="paint", moss="paint", ink="rubber", sand="flat")


def lathe(name, pts, key, seg=20):
    """Solid of revolution around Z from (radius, z) points, bottom to top."""
    seg = rounder(seg, 1)
    return loft(name, [[(r * math.cos(a), r * math.sin(a), z) for a in (2 * math.pi * k / seg for k in range(seg))] for r, z in pts], key)


def bent(pts, steps=3):
    """(radius, z) points made into a smooth outline."""
    return [(max(p.x, .0005), p.z) for p in curve([(r, 0, z) for r, z in pts], [0] * len(pts), steps)[0]]


def canteen():
    grip = [box("grip", (.0288 * math.cos(q), .0288 * math.sin(q), .222), (.003, .0035, .026), "gold:-1", 0, rot=(0, 0, math.degrees(q))) for q in np.linspace(0, 2 * math.pi, 23)[:-1]]
    return grip + [lathe("b", bent([(.030, 0), (.045, .005), (.050, .025), (.050, .085), (.050, .145), (.045, .172), (.029, .190), (.024, .205)]), "teal", 24),
            lathe("band", [(.0503, .054), (.0522, .056), (.0525, .06), (.0525, .10), (.0522, .104), (.0503, .106)], "cream", 24),
            lathe("line", [(.0503, .112), (.0516, .114), (.0503, .116)], "cream", 24), lathe("foot", [(.040, 0), (.0475, .002), (.0495, .010), (.0485, .014)], METAL, 24),
            lathe("collar", [(.0275, .196), (.0295, .198), (.0295, .203), (.0275, .205)], METAL, 20),
            cyl("cap", (0, 0, .222), .029, .036, "gold", bev=.005), blob("nub", (0, 0, .2405), (.012, .012, .004), "gold:1", 1),
            cyl("lug1", (.029, 0, .200), .006, .010, METAL, "X", 12), cyl("lug2", (-.029, 0, .200), .006, .010, METAL, "X", 12),
            tube("loop", [(.026, 0, .20), (.052, 0, .225), (.040, 0, .255), (0, 0, .262), (-.040, 0, .255), (-.052, 0, .225), (-.026, 0, .20)], .0045, "umber", 6)]


def apple():
    b = lathe("b", bent([(.004, .010), (.012, .003), (.026, .000), (.043, .018), (.051, .045), (.047, .072), (.032, .087), (.018, .087), (.004, .076)], 3), "rust", 20)
    for v in b.data.vertices:  # five faint ribs, stronger below
        q = math.atan2(v.co.y, v.co.x)
        k = 1 + .022 * math.cos(5 * q) * (1.4 - v.co.z / .09)
        v.co.x, v.co.y = v.co.x * k, v.co.y * k
    for p in b.data.polygons:
        if p.center.z > .066:
            p.material_index = slot(b, "rust:1")
    leaf = blob("l", (.020, 0, .108), (.021, .010, .003), "olive:1", 2, (0, -25, 20))
    return [b, tube("s", [(0, 0, .074), (.004, 0, .098), (.010, 0, .112)], [.0022, .0024, .0036], "umber", 6), leaf, tube("vein", [(.002, 0, .1005), (.020, 0, .1112), (.038, 0, .1185)], .0008, "olive", 5), blob("eye", (0, 0, .006), (.006, .006, .004), "umber:-1", 1)]


def can():
    ring = place(revolve("ring", [(-.0010, .0050), (.0012, .0056), (.0012, .0092), (-.0010, .0100)], "stone:1", 20, "Z"), (0, -.018, .1240))
    ring.data.transform(Matrix.Diagonal((1, 1.15, 1, 1)))
    seam = [lathe("rib", [(.0420, z - .002), (.0436, z), (.0420, z + .002)], METAL, 24) for z in (.0165, .1035)]
    return seam + [ring, cyl("rivet", (0, -.004, .1235), .0042, .004, "stone:1", seg=12, bev=.001), lathe("groove", [(.030, .1208), (.0305, .1222), (.0325, .1222), (.033, .1208)], METAL, 24),
            box("lap", (0, .0436, .060), (.006, .0012, .082), "gold:-1", 0),
            lathe("b", [(.0395, 0), (.043, .0008), (.044, .003), (.044, .009), (.0425, .0115), (.042, .013), (.042, .107), (.0425, .1085), (.044, .111), (.044, .1165), (.0432, .119), (.0405, .120), (.0400, .1185)], METAL, 24),
            cyl("label", (0, 0, .060), .0432, .082, "gold", seg=24), cyl("stripe", (0, 0, .060), .0436, .030, "wine", seg=24),
            cyl("lid", (0, 0, .119), .037, .004, "stone:1", seg=24),
            box("tab", (0, -.0075, .1240), (.010, .012, .0022), "stone:1", .0008, 1), cyl("mark", (0, -.0437, .060), .011, .001, "cream", "Y", 20)]


def sandwich():
    tri = lambda k: [(-.075 * k, .004), (.075 * k, .004), (0, .004 + .098 * k)]
    ps = []
    for y, d, key, k in ((-.030, .020, "sand:1", 1), (-.014, .008, "moss", 1.05), (-.005, .009, "rust:1", .97), (.004, .007, "gold:1", 1.03), (.017, .020, "sand:1", 1)):
        ps.append(bevel(prism("s", tri(k), y - d / 2, y + d / 2, key, "Y"), .003, 3))
    edge = lambda k, out=0: [(-.075 * k - out, .004), (0, .004 + .098 * k + out), (.075 * k + out, .004)]
    for y in (-.030, .017):  # crust
        for (x0, z0), (x1, z1) in zip(edge(1.0)[:-1], edge(1.0)[1:]):
            ps.append(tube("crust", [(x0 * .97, y, z0 + .003), (x1 * .97, y, z1 - .002)], .0098, "ochre:1", 10))
    for i, ((x0, z0), (x1, z1)) in enumerate(zip(edge(1.05)[:-1], edge(1.05)[1:])):  # lettuce curls out
        ps.append(tube("curl", [(x0 + (x1 - x0) * t, -.014 + .0045 * math.sin(26 * t + i), z0 + (z1 - z0) * t + .0025 * math.sin(41 * t)) for t in np.linspace(.03, .97, 22)], .0042, "moss:1", 6))
    for x, z in ((-.030, .050), (.028, .054), (.012, .080)):
        ps.append(cyl("tom", (x, -.005, z), .021, .010, "rust", "Y", 18, .002))
    ps.append(bevel(prism("w", [(-.081, 0), (.081, 0), (.046, .047), (-.046, .047)], -.043, .030, "cream:2", "Y"), .003, 1))
    ps.append(box("sticker", (0, -.0435, .023), (.040, .002, .022), "teal"))
    return ps


def paper():
    ps = [revolve("r", [(-.050, .020), (-.050, .056), (.050, .056), (.050, .020)], "cream:4", 28, "Z"),
          revolve("c", [(-.049, .017), (-.049, .021), (.049, .021), (.049, .017)], "ochre", 20, "Z")]
    for p in ps:
        place(p, (0, 0, .050))
    ps.append(tube("wound", [((.021 + .0345 * t / 40) * math.cos(t * .785), (.021 + .0345 * t / 40) * math.sin(t * .785), .1003) for t in range(41)], .0007, "cream:1", 4))
    ps.append(box("sheet", (.0562, -.014, .044), (.0016, .036, .086), "cream:3", 0))
    for k in range(7):  # perforated edge
        ps.append(box("perf", (.0562, -.014, .006 + k * .0135), (.0018, .0364, .0030), "cream:1", 0))
    return ps


def firstaid():
    ps = [box("b", (0, 0, .092), (.27, .105, .180), "cream:2", .022, 3), box("seam", (0, 0, .092), (.274, .008, .184), "stone", .003, 1),
          tube("h", [(-.05, 0, .178), (-.045, 0, .208), (.045, 0, .208), (.05, 0, .178)], .008, "wine", 8)]
    for y in (-.0535, .0535):
        ps += [box("c1", (0, y, .092), (.100, .004, .034), "rust", .001, 1), box("c2", (0, y, .092), (.034, .0045, .100), "rust", .001, 1)]
    for x in (-.09, .09):  # latches
        ps += [box("k", (x, -.004, .1835), (.026, .034, .006), "gold", .002, 1), box("k2", (x, -.016, .1865), (.018, .010, .006), "gold:1", .002, 1), cyl("pin", (x, .012, .1865), .0035, .024, METAL, "X", 10)]
    for s in (-1, 1):
        ps += [cyl("hfoot", (s * .05, 0, .183), .013, .010, METAL, seg=16, bev=.002), box("grip", (0, 0, .208), (.070, .020, .018), "wine:-1", .007, 2)]
        for t in (-1, 1):  # corner caps and feet
            ps += [blob("corner", (s * .121, t * .0385, .168), (.0165, .0165, .0165), METAL, 2), blob("corner", (s * .121, t * .0385, .017), (.0165, .0165, .0165), METAL, 2)]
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
               box("bar", (x, .1035, .330), (.004, .004, .024), METAL, 0), box("tail", (x, .104, .290), (.020, .006, .060), "umber:1", .002, 1), box("loop", (x, .098, .352), (.032, .010, .008), "umber:-1", .002, 1),
               box("rstrap", (x, .010, .462), (.022, .098, .098), "umber", .012, 2), box("rbuck", (x, .058, .470), (.028, .008, .022), "gold", .002, 1),
               cyl("eyelet", (x * 1.3, .1275, .060), .006, .003, "gold", "Y", 12), tube("shoulder", [(x, -.080, .385), (x * 1.10, -.125, .33), (x * 1.20, -.130, .22), (x * 1.35, -.088, .08)], .012, "umber", 8)]
    for s in (-1, 1):
        ps.append(box("side", (s * .155, .005, .125), (.040, .105, .14), "olive:1", .016, 2))
        ps += [box("sflap", (s * .157, .005, .188), (.044, .110, .034), "olive:-1", .010, 2), cyl("sbut", (s * .180, .005, .182), .007, .004, "gold", "X", 14, .001),
               tube("cord", [(s * .150, .070, .22), (s * .146, .084, .28), (s * .140, .078, .345)], .0035, "umber", 6),
               place(revolve("roll2", [(s * .135, .0), (s * .137, .012), (s * .135, .018), (s * .137, .028), (s * .135, .036)], "wine:-1", 18, "X"), (0, .010, .462))]
        ps.append(tube("piping", [(s * .100, .1295, .06), (s * .100, .1295, .215)], .0025, "olive:-1", 5))
    ps += [box("pbuck", (0, .137, .205), (.022, .008, .022), "gold", .002, 1), box("ptail", (0, .1335, .225), (.016, .008, .045), "umber", .002, 1),
           box("base", (0, .002, .030), (.300, .158, .060), "umber", .024, 2), box("seam", (0, .088, .300), (.255, .004, .004), "olive:-1", 0)]
    return ps


def jerrycan():
    ps = [box("b", (0, 0, .200), (.34, .165, .40), "moss:-1", .030, 3),
          box("weld", (0, 0, .200), (.350, .010, .410), "moss:-2", .034, 3), box("foot", (0, 0, .010), (.32, .150, .020), "olive:-1", .008, 1),
          cyl("neck", (.105, 0, .412), .030, .04, METAL, seg=18), cyl("cap", (.105, 0, .438), .036, .026, "gold", seg=18, bev=.004), cyl("capt", (.105, 0, .452), .024, .006, "gold:1", seg=18, bev=.002),
          box("lever", (.128, 0, .461), (.064, .016, .007), METAL, .002, 1), cyl("lpin", (.148, 0, .447), .005, .034, METAL, "Y", 12), box("lear", (.150, 0, .432), (.012, .030, .030), METAL, .003, 1),
          tube("chain", [(.074, .010, .425), (.060, .022, .405), (.050, .020, .402)], .0025, METAL, 5)]
    for q in np.linspace(0, 2 * math.pi, 19)[:-1]:
        ps.append(box("grip", (.105 + .0355 * math.cos(q), .0355 * math.sin(q), .438), (.004, .005, .018), "gold:-1", 0, rot=(0, 0, math.degrees(q))))
    for y in (-.045, 0, .045):
        ps.append(tube("h", [(-.125, y, .392), (-.115, y, .440), (.030, y, .440), (.045, y, .392)], .010, "olive", 8))
    for y in (-.083, .083):
        for a in (35, -35):
            ps.append(box("x", (0, y, .200), (.33, .010, .026), "olive", .004, 1, rot=(0, a, 0)))
        ps.append(box("drop", (0, y * 1.03, .200), (.085, .010, .085), "cream", .003, 1, rot=(0, 45, 0)))
        for s in (-1, 1):  # pressed edge
            ps += [box("press", (s * .146, y, .200), (.014, .008, .300), "olive", .004, 1), box("press", (0, y, .200 + s * .156), (.280, .008, .014), "olive", .004, 1)]
    return ps


def spare():
    return [place(o, (0, 0, WHEEL_R), (0, 0, -90)) for o in wheel(1, (0, 0, 0))]


def jack(h):
    """Scissor jack. h: height of the saddle."""
    a, r = .095, (h - .055) / 2
    w = math.sqrt(max(.0001, a * a * (1 if h < .2 else 5.8) - r * r))  # the raised one is drawn with longer arms
    mid = .025 + r
    ps = [box("base", (0, 0, .010), (.11, .10, .020), "ink", .004, 1), box("saddle", (0, 0, h - .012), (.075, .075, .024), "ink", .004, 1),
          tube("screw", [(x, 0, mid) for x in np.linspace(-w - .035, w + .03, 61)], [.0075 if k % 2 else .0055 for k in range(61)], METAL, 8),
          box("basep", (0, 0, .023), (.075, .070, .008), "rust:-1", .003, 1), cyl("wash", (w + .028, 0, mid), .012, .004, METAL, "X", 14), cyl("nut", (w, 0, mid), .017, .05, "gold", "Y", 10), cyl("nut2", (-w, 0, mid), .017, .05, "gold", "Y", 10),
          tube("eye", [(-w - .035, 0, mid - .016), (-w - .052, 0, mid), (-w - .035, 0, mid + .016)], .005, METAL, 6)]
    ps += [box("tooth", ((k - 2.5) * .012, 0, h + .0015), (.006, .070, .005), "ink:1", 0) for k in range(6)]
    for s in (-1, 1):
        for z in (.025, h - .025):  # pins, teeth where the arms meet
            ps += [cyl("pin", (s * .018, 0, z), .006, .078, METAL, "Y", 12, .001), cyl("gear", (s * .018, .030, z), .0145, .010, "rust:-1", "Y", 10), cyl("gear", (s * .018, -.030, z), .0145, .010, "rust:-1", "Y", 10)]
        ps += [cyl("npin", (s * w, 0, mid), .0065, .082, METAL, "Y", 12, .001)]
        for z0, z1 in ((.025, mid), (h - .025, mid)):
            for y in (-.030, .030):
                d = Vector((s * w, 0, z1)) - Vector((s * .018, 0, z0))
                ps.append(box("arm", (s * (w + .018) / 2, y, (z0 + z1) / 2), (d.length + .02, .008, .026), "rust", .002, 1, rot=(0, -math.degrees(math.atan2(d.z, d.x)), 0)))
    return ps


def tools():
    ps = [box("b", (0, 0, .055), (.260, .125, .110), "wine", .010, 2), box("lid", (0, 0, .118), (.264, .129, .022), "wine:1", .007, 2),
          tube("h", [(-.06, 0, .126), (-.055, 0, .160), (.055, 0, .160), (.06, 0, .126)], .008, "ink", 8)]
    for x in (-.08, .08):
        ps += [box("k", (x, -.066, .106), (.028, .006, .040), "gold", .002, 1), box("k2", (x, -.0705, .110), (.018, .005, .024), "gold:1", .002, 1), cyl("kpin", (x, -.069, .0885), .0035, .030, METAL, "X", 10),
               cyl("hinge", (x, .066, .108), .006, .045, METAL, "X", 12, .001)]
    for s in (-1, 1):
        ps += [cyl("hfoot", (s * .06, 0, .131), .012, .008, METAL, seg=16, bev=.002), box("hgrip", (0, 0, .160), (.080, .020, .018), "ink", .007, 2)]
        for t in (-1, 1):  # corner irons with rivets
            for z in (.016, .094):
                ps += [box("iron", (s * .116, t * .0625, z), (.034, .0055, .026), METAL, .002, 1), box("iron", (s * .1300, t * .050, z), (.0055, .030, .026), METAL, .002, 1), blob("riv", (s * .112, t * .0655, z), (.004, .002, .004), "stone:1", 1)]
    for s in (-1, 1):
        ps.append(box("rail", (0, s * .0625, .030), (.200, .004, .008), "wine:1", .0015, 1))
    # a wrench painted on the front
    ps += [box("w", (0, -.0635, .052), (.105, .003, .014), "cream:2", .001, 1, rot=(0, -20, 0)),
           cyl("w2", (.054, -.0635, .072), .017, .003, "cream:2", "Y", 6), cyl("w3", (-.054, -.0635, .032), .014, .003, "cream:2", "Y", 12)]
    return ps


def cash():
    """A wad of notes, lying flat. The game writes the sum on the band (Item.Sum) and makes it thicker the more there is."""
    X, Y, H = .170, .086, .022
    ps = []
    for k, (key, turn, out) in enumerate((("sage:-1@flat", 1.5, .003), ("sage:1@flat", -2.2, .002), ("sage@flat", 1.0, .004), ("sage:1@flat", -.8, .001), ("sage@flat", 0, 0))):
        ps.append(box("notes", (out, 0, .0002 + (k + .5) * .0040), (X - out, Y - .002 * (k % 2), .0038), key, 0, rot=(0, 0, turn)))
    for s in (-1, 1):  # what is printed on the top one
        ps += [box("frame", (s * .0600, 0, .0201), (.040, .072, .0006), "teal:1@flat", 0), box("field", (s * .0600, 0, .0203), (.034, .064, .0008), "sage:2@flat", 0),
               cyl("face", (s * .0600, 0, .0204), .0135, .0012, "teal@flat", seg=20), cyl("face2", (s * .0600, 0, .0206), .0085, .0014, "sage:1@flat", seg=16)]
    ps.append(box("band", (0, 0, H / 2), (.074, Y + .004, H), "cream:3@flat", .0012, 1))
    return ps


# --- goods to trade ------------------------------------------------------------------------
def melon(at, r, seed):
    """A striped water melon."""
    n, rings = 30, []
    for q in np.linspace(.10, math.pi - .10, 14):
        k = [1 + .02 * math.sin(3 * q + i * 2) for i in range(n)]
        rings.append([(-r * 1.12 * math.cos(q), r * math.sin(q) * k[i] * math.cos(2 * math.pi * i / n), r * math.sin(q) * k[i] * math.sin(2 * math.pi * i / n)) for i in range(n)])
    b = loft("m", rings, "moss:1@paint")
    dark = slot(b, "teal:-2@paint")
    for p in b.data.polygons:
        if len(p.vertices) == 4:
            k = round(math.atan2(p.center.z, p.center.y) / (2 * math.pi) * n - .5) % 5
            if k < 2:
                p.material_index = dark
    stem = tube("stem", [(-r * 1.08, 0, 0), (-r * 1.14, .004, .008), (-r * 1.18, .010, .020)], [.010, .006, .007], "olive@leaves", 6)
    b = join("m", [b, stem, blob("end", (r * 1.112, 0, 0), (.004, .011, .011), "sand@flat", 1)])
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
    for s in (-1, 1):
        for z in (.065, .155, .245):
            if bad and s < 0 and z > .2:
                continue
            for x in (-1, 1):
                for t in (-.016, .016):
                    ps += [cyl("nail", (x * (X / 2 - .028) + t, s * (Y / 2 + .0008), z + t), .0045, .003, "stone@metal", "Y", 8), cyl("nail", (x * (X / 2 + .0008), s * (Y / 2 - .040) + t, z + t), .0045, .003, "stone@metal", "X", 8)]
    for k in range(4):  # gaps between the floor boards, and what the melons lie on
        ps.append(box("gap", (0, (k - 1.5) * .105, .0355), (X - .03, .006, .002), "umber@wood", 0))
    for k in range(26):
        ps.append(box("straw", (.25 * math.sin(k * 2.4), .18 * math.cos(k * 1.7), .050 + .012 * math.sin(k)), (.12, .005, .005), ("gold:1", "sand:1")[k % 2] + "@flat", 0, rot=(6 * math.sin(k * 3), 9 * math.cos(k * 5), k * 47)))
    r = .112
    spots = [(-.17, -.10, .145), (.06, -.10, .15), (.18, .09, .145), (-.05, .10, .15), (-.20, .11, .14), (.19, -.11, .14), (-.07, 0, .305), (.12, .01, .31)]
    for i, p in enumerate(spots):
        if bad and i in (0, 3, 6):  # split open
            half = blob("h", (0, 0, 0), (r, r, r * .5), "moss:-1@paint", 2)
            ps.append(cyl("rind", (p[0], p[1], p[2] + .026), r * .985, .012, "cream:2@flat", seg=20, rot=(18, 12 * i, 0)))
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
                ps.append(cyl("bump", ((x - 2) * .098, y * .228, z + .027), .036, .024, ("taupe@flat", "taupe:1@flat")[t % 2], seg=10, r2=.020, rot=(0, tilt, 0)))
                ps.append(cyl("bump", (y * .228, (x - 2) * .098, z + .027 - (y * .228 * math.sin(math.radians(tilt)))), .036, .024, ("taupe@flat", "taupe:1@flat")[t % 2], seg=10, r2=.020))
        for y in (-1, 1):  # cups seen from the side
            for x in range(5):
                ps += [box("cup", ((x - 2) * .098, y * .2475, z - .004), (.060, .008, .026), ("taupe:-1@flat", "taupe@flat")[t % 2], .003, 1, rot=(0, tilt, 0)),
                       box("cup", (y * .2475, (x - 2) * .098, z - .004 - y * .2475 * math.sin(math.radians(tilt))), (.008, .060, .026), ("taupe:-1@flat", "taupe@flat")[t % 2], .003, 1)]
    top = .022 + 3 * .062 + .030
    for x in range(4):  # the points between the eggs
        for y in range(4):
            ps.append(cyl("point", ((x - 1.5) * .093, (y - 1.5) * .093, top + .004), .026, .044, "taupe:1@flat", seg=8, r2=.009))
    for x in range(5):
        for y in range(5):
            broken = bad and (x * 3 + y * 5) % 4 != 0
            at = ((x - 2) * .093, (y - 2) * .093, top + (.022 if not broken else 0))
            if broken:
                if (x + y) % 2:
                    ps.append(cyl("white", (at[0], at[1], top - .004), .046, .006, "cream:4@ceramic", seg=9))
                    ps.append(blob("yolk", (at[0], at[1], top), (.021, .021, .012), "gold:1@ceramic", 1))
                else:
                    ps.append(place(lathe("shell", [(.012, -.016), (.024, -.012), (.032, .0), (.033, .012), (.030, .010), (.022, -.008), (.004, -.012)], "cream:2@ceramic", 10), (at[0], at[1], top + .004), (20, 30 * x, 0)))
            else:
                egg = lathe("egg", [(.033 * math.sin(q) * (1 + .10 * math.cos(q)), -.042 * math.cos(q)) for q in np.linspace(.12, math.pi - .12, 10)], ("cream:3", "cream:2", "sand:1")[(x + 2 * y) % 3] + "@ceramic", 11)
                ps.append(place(egg, at, (6 * math.sin(x * 3 + y), 6 * math.cos(x + y * 5), 0)))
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
            box("h", (HX, -Y / 2 - .034, .94), (.034, .026, .36), "stone@metal", .012, 3), cyl("h1", (HX, -Y / 2 - .014, 1.08), .015, .036, "stone@metal", "Y", 16, .003),
            cyl("h2", (HX, -Y / 2 - .014, .80), .015, .036, "stone@metal", "Y", 16, .003), box("hg", (HX, -Y / 2 - .048, .94), (.012, .004, .30), "ink@rubber", .001, 1),
            cyl("hr1", (HX, -Y / 2 - .001, 1.08), .024, .006, "stone@metal", "Y", 18, .002), cyl("hr2", (HX, -Y / 2 - .001, .80), .024, .006, "stone@metal", "Y", 18, .002),
            box("panel", (0, -Y / 2 - .0005, MID - .02), (X - .16, .006, Z - LOW - .24), "sage:3@paint", .0028, 2), cyl("lockr", (HX, -Y / 2 - .002, .70), .014, .008, "stone@metal", "Y", 16, .002), box("lockk", (HX, -Y / 2 - .0065, .70), (.003, .002, .012), "ink", 0),
            box("gasket", (0, -Y / 2 + .054, MID), (X - .03, .012, Z - LOW - .04), "ink@rubber", .003, 1),
            box("badge", (.15, -Y / 2 - .008, Z - .17), (.21, .014, .042), "gold@metal", .005, 1), box("line", (0, -Y / 2 - .005, LOW + .035), (X - .06, .008, .014), "stone@metal")]
    low = [box("l", (0, -Y / 2 + .025, (.075 + LOW) / 2), (X - .006, .055, LOW - .075), "sage:3@paint", .026, 3), box("lh", (0, -Y / 2 - .012, LOW - .06), (.22, .022, .024), "stone@metal", .008, 2),
           box("lgask", (0, -Y / 2 + .054, (.075 + LOW) / 2), (X - .03, .012, LOW - .10), "ink@rubber", .003, 1), box("lpan", (0, -Y / 2 - .0005, .30), (X - .16, .006, .30), "sage:3@paint", .0028, 2)]
    for x in (-.09, .09):
        low.append(cyl("lhf", (x, -Y / 2 - .002, LOW - .06), .010, .022, "stone@metal", "Y", 14))
    for z in (Z - .016, LOW + .007, .070):  # hinges on the right
        ps += [box("hin", (X / 2 - .05, -Y / 2 + .030, z), (.085, .050, .012), "stone@metal", .003, 1), cyl("hpin", (X / 2 - .022, -Y / 2 + .016, z), .010, .020, "stone@metal", seg=14, bev=.002)]
    for k in range(5):  # kick grille
        ps.append(box("kick", (0, -Y / 2 + .050, .034 + k * .011), (X - .12, .016, .005), "ink@rubber", 0))
    # behind: the coil, the compressor, the cord
    coil = [(sx * .27, Y / 2 + .006, .52 + k * .055) for k in range(16) for sx in ((-1, 1) if k % 2 == 0 else (1, -1))]
    ps += [tube("coil", coil, .0055, "ink@metal", 6, bend=False), box("well", (0, Y / 2 - .001, .20), (X - .12, .006, .24), "ink@paint", .002, 1),
           blob("comp", (.12, Y / 2 - .035, .19), (.095, .050, .080), "ink:1@paint", 2), cyl("compf", (.12, Y / 2 - .03, .115), .085, .012, "stone@metal", seg=20),
           tube("feed", [(.05, Y / 2, .23), (-.10, Y / 2 + .004, .27), (-.27, Y / 2 + .006, .36), (-.27, Y / 2 + .006, .52)], .005, "gold@metal", 6),
           tube("cord", [(-.10, Y / 2, .16), (-.18, Y / 2 + .010, .12), (-.27, Y / 2 + .010, .20), (-.24, Y / 2 + .010, .30), (-.17, Y / 2 + .010, .28)], .006, "ink:-1@rubber", 6), box("plug", (-.15, Y / 2 + .008, .275), (.045, .020, .026), "ink:-1@rubber", .005, 2)]
    for x in (-.20, 0, .20):
        ps.append(box("wires", (x, Y / 2 + .010, .93), (.006, .004, .90), "ink@metal", 0))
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
    ps += [box("ratchet", (w * .22, 0, h + .026), (.11, .066, .030), "stone@metal", .008, 1), box("lever", (w * .22 + .03, 0, h + .044), (.10, .050, .014), "wine@paint", .004, 1),
           cyl("spool", (w * .22 - .02, 0, h + .036), .013, .072, "stone@metal", "Y", 14, .002), cyl("cog", (w * .22 - .02, .036, h + .036), .019, .006, "stone:-1@metal", "Y", 10), cyl("cog", (w * .22 - .02, -.036, h + .036), .019, .006, "stone:-1@metal", "Y", 10),
           box("grip", (w * .22 + .072, 0, h + .046), (.022, .056, .020), "ink@rubber", .006, 2), box("fold", (w * .22 - .10, 0, h + g + .008), (.07, .046, .008), "gold:-1@fabric", .002, 1)]
    ps += [box("stitch", (0, s * .0205, h + g + .0055), (w, .002, .0015), "gold:-2@fabric", 0) for s in (-1, 1)]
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


def label(y, back, z):
    """Tied on the front and the back of goods that belong to somebody else."""
    ps = []
    for s, at in ((-1, -y), (1, back)):
        ps += [box("card", (.02, at + s * .006, z), (.19, .008, .125), "cream:3@flat", .002, 1, rot=(0, 5 * s, 0)), box("mark", (.02, at + s * .012, z - .028), (.15, .004, .034), "wine@flat", 0, rot=(0, 5 * s, 0)),
               box("line", (.02, at + s * .012, z + .012), (.12, .004, .010), "ink@flat", 0, rot=(0, 5 * s, 0)), tube("cord", [(.02, at + s * .010, z + .055), (.045, at + s * .012, z + .10)], .004, "wine@fabric", 5)]
    return ps


KINDS = {"Canteen": canteen, "Apple": apple, "Can": can, "Sandwich": sandwich, "Paper": paper, "FirstAid": firstaid, "Bag": bag, "Jerrycan": jerrycan,
         "Wheel": spare, "Jack": lambda: jack(.12), "Tools": tools, "Melons": melons, "Eggs": eggs, "Fridge": fridge, "Cash": cash}
MORE = {"MelonsBad": lambda: melons(True), "EggsBad": lambda: eggs(True), "FridgeBad": lambda: fridge(True),
        "MelonsStrap": lambda: strap(.60, .46, .42), "EggsStrap": lambda: strap(.50, .50, .30), "FridgeStrap": lambda: strap(*FRIDGE), "FridgeSling": sling,
        "MelonsTag": lambda: label(.235, .235, .17), "EggsTag": lambda: label(.262, .262, .15), "FridgeTag": lambda: label(.345, .345, 1.24)}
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
        obs[n + "Strap"].location = obs[n + "Tag"].location = obs[n].location
    obs["FridgeSling"].location = (3, 20, 0)
    render_preview(p + "_goods", [((.6, 15.6, 2.3), (.4, 20, .45), 40)], (1500, 700))
    render_preview(p, [((0, -3.2, 1.1), (0, 0, .16), 28), ((0, 3.2, 1.1), (0, 0, .16), 28), ((-1.5, -1.6, .7), (-1.5, 0, .14), 42)], (1500, 480))
