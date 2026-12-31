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
    return [place(o, (0, 0, .34), (0, 0, -90)) for o in wheel(1, (0, 0, 0))]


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


KINDS = {"Canteen": canteen, "Apple": apple, "Can": can, "Sandwich": sandwich, "Paper": paper, "FirstAid": firstaid, "Bag": bag, "Jerrycan": jerrycan,
         "Wheel": spare, "Jack": lambda: jack(.12), "Tools": tools}
obs = {}
for n, f in KINDS.items():
    obs[n] = finish(join(n, f()), 42)
    print(f"  {n}: {tris([obs[n]])} {tuple(round(v, 3) for v in obs[n].dimensions)}")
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
    for i, ob in enumerate(obs.values()):
        ob.location.x = (i - 5.5) * -.36
    obs["Wheel"].location.y = .5
    render_preview(p, [((0, -3.2, 1.1), (0, 0, .16), 28), ((0, 3.2, 1.1), (0, 0, .16), 28), ((-1.5, -1.6, .7), (-1.5, 0, .14), 42)], (1500, 480))
