"""The old painted lorry: bonnet, two-seat cab, wooden bed. Run: blender -b -P ArtSource/truck.py -- [--preview path]

The front points to -Y, the ground is at z = 0. Bed measures are shared with Car.cs (BedMin, BedMax)."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
finer()
PAINT, ROOF, DARKTRIM, METAL, INNER = "rust", "cream", "plum:-1", "stone", "sand"
style(.3, 2.5, .4, dirt=.9, rust="paint", cream="paint", plum="rubber", stone="metal", sand="fabric", terra="leather", wine="leather", ink="rubber",
      gold="metal", taupe="metal", sage="ceramic", teal="paint", ochre="wood", umber="wood", olive="paint", moss="paint")

R = WHEEL_R
FRONT, REAR, TRACK = -2.45, 1.95, .86       # axles, and half the distance between the wheels
FLOOR = 1.00                                # of the cab
C0, C1, CX, CB, CT = -1.85, -.35, .92, .80, 2.46  # cab: front, back, half width, bottom, top
BELT = 1.62                                 # above it the cab leans inward
BED = 1.10                                  # height of the bed's floor
B0, B1, BX = .0, 3.60, 1.04                 # its inside: front, back, half width
BOARD = 1.74                                # top of the side boards

body = []
add = body.append


def taper(ob):
    """The cab gets narrower above the belt line."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, BELT), plane_no=(0, 0, 1))
    for v in bm.verts:
        v.co.x *= 1 - max(0, v.co.z - BELT) * .13
    bm.to_mesh(ob.data)
    bm.free()
    return ob


# --- cab ---------------------------------------------------------------------------------------
SIDE = [(C0, CB), (C1, CB), (C1, 2.34), (C1 - .10, CT), (-1.40, CT), (-1.54, 2.37), (-1.79, BELT + .03), (C0, BELT - .06)]
IN = [(C0 + .06, FLOOR), (C1 - .06, FLOOR), (C1 - .06, 2.33), (C1 - .13, CT - .06), (-1.38, CT - .06), (-1.49, 2.34), (-1.73, BELT + .03), (C0 + .06, BELT - .06)]
shell = bevel(prism("shell", SIDE, -CX, CX, PAINT), .055, 6, 25)
boolean(shell, prism("cavity", IN, -CX + .06, CX - .06, INNER))
DOOR = [(-1.73, .84), (-.48, .84), (-.48, 2.30), (-1.45, 2.30), (-1.73, BELT + .01)]
WIN = [(-1.60, BELT + .06), (-.59, BELT + .06), (-.59, 2.21), (-1.41, 2.21)]
WS = [(-.76, BELT + .05), (.76, BELT + .05), (.72, 2.24), (-.72, 2.24)]
BW = [(-.46, 1.76), (.46, 1.76), (.46, 2.16), (-.46, 2.16)]


def inset(poly, d):
    """Shrink a counter-clockwise convex polygon."""
    n, out = len(poly), []
    P = [Vector(p) for p in poly]
    for i in range(n):
        a, b, c = P[i - 1], P[i], P[(i + 1) % n]
        n1 = Vector((-(b - a).y, (b - a).x)).normalized()
        n2 = Vector((-(c - b).y, (c - b).x)).normalized()
        out.append(tuple(b + (n1 + n2) * d / (1 + n1.dot(n2))))
    return out


for s in (-1, 1):
    boolean(shell, prism("win", WIN, *sorted((s * .5, s * 1.2)), DARKTRIM))
boolean(shell, prism("ws", WS, -2.0, -1.2, DARKTRIM, "Y"))
boolean(shell, prism("bw", BW, -.6, -.2, DARKTRIM, "Y"))
doors = []
SKIN = CX - .062                            # just inside of the wall, so the floor stays with the cab
for s in (1, -1):
    d = copy(shell, "door")
    boolean(d, prism("dc", inset(DOOR, .004), *sorted((s * SKIN, s * 1.2)), PAINT + ":-1"), "INTERSECT")
    doors.append(d)
for s in (1, -1):
    boolean(shell, prism("dc", inset(DOOR, -.002), *sorted((s * SKIN, s * 1.2)), PAINT + ":-2"))


def two_tone(ob):
    """Cream above the belt line, like the buses and lorries of old."""
    bm = bmesh.new()
    bm.from_mesh(ob.data)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, BELT + .001), plane_no=(0, 0, 1))
    top = {i: slot(ob, ROOF + m.name[len(PAINT):]) for i, m in enumerate(list(ob.data.materials)) if m.name.startswith(PAINT)}
    for f in bm.faces:
        if f.material_index in top and f.calc_center_median().z > BELT:
            f.material_index = top[f.material_index]
    bm.to_mesh(ob.data)
    bm.free()
    return ob


for o in [shell] + doors:
    taper(two_tone(o))
add(shell)


def quad(pts):
    bm = bmesh.new()
    bm.faces.new([bm.verts.new(p) for p in pts])
    return link("g", bm, "!Glass")


def side_x(z):
    return (CX - .025) * (1 - max(0, z - BELT) * .13)


def strip(name, poly, x, r, key):
    """A thin rubber line around an opening in the side."""
    ring = []
    for a, b in zip(poly, poly[1:] + poly[:1]):
        ring += [(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t) for t in np.linspace(0, 1, 5)[:-1]]
    return tube(name, [(x(z), y, z) for y, z in ring + ring[:1]], r, key, 6)


for i, s in enumerate((1, -1)):
    y0, y1 = DOOR[0][0], DOOR[1][0]
    parts = [doors[i],
             box("belt", (s * (CX + .006), (y0 + y1) / 2, BELT - .03), (.02, y1 - y0 - .02, .030), "gold"),
             strip("rubber", WIN, lambda z: s * (side_x(z) + .022), .012, "ink"),
             box("handle", (s * (CX + .030), y1 - .16, 1.46), (.022, .17, .032), METAL, .008, 2),
             box("hb", (s * (CX + .012), y1 - .23, 1.46), (.04, .02, .024), METAL), box("hb", (s * (CX + .012), y1 - .09, 1.46), (.04, .02, .024), METAL),
             # a painted flower on the door
             cyl("ring", (s * (CX + .004), -1.10, 1.20), .20, .012, "cream:1@paint", "X", 28), cyl("ring2", (s * (CX + .008), -1.10, 1.20), .175, .012, "teal", "X", 28),
             cyl("eye", (s * (CX + .018), -1.10, 1.20), .034, .012, "gold:1@paint", "X", 12),
             cyl("lockr", (s * (CX + .006), y1 - .15, 1.385), .016, .014, METAL, "X", 18, .003), box("lockk", (s * (CX + .0135), y1 - .15, 1.385), (.002, .003, .014), "ink"),
             box("press", (s * (CX + .001), (y0 + y1) / 2, 1.515), (.010, y1 - y0 - .16, .014), PAINT + ":-1", .004, 1), box("press", (s * (CX + .001), (y0 + y1) / 2, .905), (.010, y1 - y0 - .16, .014), PAINT + ":-1", .004, 1),
             tube("winr", [(s * (CX - .066), y, z) for y, z in inset(WIN, -.02)] + [(s * (CX - .066), *inset(WIN, -.02)[0])], .010, "ink", 6, bend=False),
             # inside
             box("card", (s * (CX - .070), (y0 + y1) / 2, 1.28), (.016, y1 - y0 - .12, .52), "terra:-1", .006, 1),
             box("arm", (s * (CX - .105), (y0 + y1) / 2 + .06, 1.37), (.07, .34, .05), "plum", .018, 2),
             box("pull", (s * (CX - .090), y0 + .26, 1.47), (.02, .12, .022), METAL, .006, 2),
             tube("crank", [(s * (CX - .085), y0 + .50, 1.23), (s * (CX - .11), y0 + .58, 1.26)], .008, METAL, 6), blob("crank3", (s * (CX - .12), y0 + .58, 1.26), (.016, .016, .016), "ink", 1)]
    for k in range(6):
        a = k * math.pi / 3
        parts.append(blob("petal", (s * (CX + .016), -1.10 + .088 * math.cos(a), 1.20 + .088 * math.sin(a)), (.007, .047, .047), ("rust:1", "cream:2")[k % 2] + "@paint", 2))
    for k in range(6):  # quilted below the arm rest
        parts.append(box("quilt", (s * (CX - .079), y0 + .17 + k * .175, 1.13), (.010, .150, .17), "terra", .0045, 2))
    for y, z in ((y0 + .10, 1.05), (y1 - .10, 1.05), (y0 + .10, 1.51), (y1 - .10, 1.51)):
        parts.append(blob("stud", (s * (CX - .080), y, z), (.004, .008, .008), METAL, 1))
    for z in (1.02, 1.72):  # hinges
        parts += [cyl("hinge", (s * (side_x(z) + .03), y0 + .01, z), .016, .09, METAL, "Z", 14, .003), box("hplate", (s * (side_x(z) + .020), y0 + .055, z), (.008, .075, .062), METAL, .003, 1)]
        parts += rivets((s * (side_x(z) + .026), y0 + .05, z - .018), (s * (side_x(z) + .026), y0 + .05, z + .018), 2, .006, METAL)
    if s:  # mirror on an arm
        parts += [tube("ma", [(s * .90, y0 + .06, 1.66), (s * 1.10, y0 - .02, 1.72), (s * 1.12, y0 - .02, 1.80)], .012, METAL, 6),
                  tube("ma2", [(s * .885, y0 + .05, 2.02), (s * 1.02, y0 - .01, 2.03), (s * 1.10, y0 - .02, 1.99)], .008, METAL, 6),
                  box("mb", (s * 1.12, y0 - .02, 1.90), (.15, .045, .24), "ink", .02, 3), box("mr", (s * 1.12, y0 + .002, 1.90), (.142, .010, .228), METAL, .004, 1), box("mg", (s * 1.12, y0 + .005, 1.90), (.125, .006, .21), "sage:3", .002, 1)]
    hinge = (s * .86, y0 + .005, 1.30)
    door = join(f"Door_{i}", parts, hinge)
    finish(door)
    g = finish(join(f"DoorGlass_{i}", [quad([(s * side_x(z), y, z) for y, z in inset(WIN, -.012)])], hinge))
    g.parent = door
    g.location = (0, 0, 0)

glass = [quad([(x * (1 - max(0, z - BELT) * .13), -1.785 + (z - BELT - .03) * (.25 / .72) + .01, z) for x, z in inset(WS, -.015)]),
         quad([(x * (1 - max(0, z - BELT) * .13), C1 - .03, z) for x, z in inset(BW, -.015)])]
finish(join("BodyGlass", glass))


def lean(x, z, off):
    return x * (1 - max(0, z - BELT) * .13), -1.785 + (z - BELT - .03) * (.25 / .72) + off, z


def around(poly, at, n=6):
    ring = [at(a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t) for a, b in zip(poly, poly[1:] + poly[:1]) for t in np.linspace(0, 1, n)[:-1]]
    return ring + ring[:1]


add(tube("seal", around(inset(WS, -.008), lambda x, z: lean(x, z, -.022)), .013, "ink", 8))
add(tube("sealc", around(inset(WS, -.024), lambda x, z: lean(x, z, -.028)), .006, METAL, 6))
add(tube("sealb", around(inset(BW, -.008), lambda x, z: (x * (1 - max(0, z - BELT) * .13), C1 + .004, z)), .012, "ink", 8))
for x in (-.50, -.25, 0, .25, .50):  # little lamps on the visor
    add(blob("visl", (x, -1.80, 2.300), (.026, .018, .014), "gold:1@ceramic", 2))

# roof: a visor over the windscreen and a painted board above it
add(prism("visor", [(-1.50, 2.36), (-1.80, 2.27), (-1.80, 2.29), (-1.47, 2.40)], -.80, .80, "teal"))
add(box("nameboard", (0, -1.36, 2.61), (1.36, .05, .30), "teal", .012, 1))
add(box("nameline", (0, -1.386, 2.61), (1.30, .012, .24), "teal:-1", .008, 1))
for z in (2.755, 2.465):
    add(box("nameedge", (0, -1.37, z), (1.40, .07, .028), "gold", .008, 1))


def diamond(x, y, z, w, h, key):
    """A painted lozenge on an upright board, its middle at y."""
    return prism("lozenge", [(x - w / 2, z), (x, z - h / 2), (x + w / 2, z), (x, z + h / 2)], y - .004, y + .004, key + "@paint", "Y")


for k in range(7):
    x, big = (k - 3) * .185, k % 2 == 1
    add(diamond(x, -1.392, 2.61, .15, .19 if big else .13, "cream:1" if big else "gold:1"))
    add(diamond(x, -1.396, 2.61, .07, .09 if big else .06, "rust"))
for x in (-.64, .64):
    add(cyl("marker", (x, -1.40, 2.80), .035, .05, "gold:1", "Y", 12, .01))
    add(tube("stay", [(x * .8, -1.33, 2.70), (x * .8, -1.05, 2.45)], .010, METAL, 6))
add(tube("aerial", [(.72, -1.62, 2.1), (.80, -1.62, 2.75)], .005, METAL, 5))

# --- bonnet, wings, face --------------------------------------------------------------------------
NOSE = -3.22


def section(y, w, z0, z1, crown):
    """Cross section of the bonnet: a soft arch."""
    pts = [(w, z0), (w, z1 - .20)]
    pts += [(w * math.cos(a) ** .6, z1 - .20 + .20 * math.sin(a) ** .8 + crown * math.sin(a) ** 6) for a in np.linspace(.08, math.pi / 2, 14)]
    pts = pts + [(-x, z) for x, z in reversed(pts[:-1])]
    return [(x, y, z) for x, z in pts]


shape = [(NOSE, .42, .80, 1.46, .02), (NOSE + .015, .435, .79, 1.478, .024), (NOSE + .045, .449, .784, 1.496, .028), (NOSE + .10, .46, .78, 1.51, .03), (-2.82, .496, .78, 1.543, .03), (-2.5, .53, .78, 1.57, .03), (-2.16, .574, .78, 1.592, .03), (C0 + .02, .62, .78, 1.61, .03)]
bonnet = loft("bonnet", [section(*q) for q in shape], PAINT)


def hood(y, up, out=.004):
    """A point on the bonnet, up of the way over its arch."""
    q = [np.interp(y, [k[0] for k in shape], [k[i] for k in shape]) for i in range(1, 5)]
    pts = np.array([(x, z) for x, _, z in section(y, *q)])[:16]
    run = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(pts, axis=0).T))]) / np.hypot(*np.diff(pts, axis=0).T).sum()
    return np.interp(up, run, pts[:, 0]) + out, np.interp(up, run, pts[:, 1])


for s in (-1, 1):  # where the lid ends, and a painted line along it
    for up, r, key in ((.50, .006, PAINT + ":-3"), (.46, .009, "gold")):
        add(tube("seam", [(s * hood(y, up)[0], y, hood(y, up)[1]) for y in np.linspace(NOSE + .06, C0 - .02, 14)], r, key, 6))
    for y in (-3.0, -2.45, -1.95):
        x, z = hood(y, .50, .006)
        add(box("catch", (s * x, y, z - .035), (.018, .036, .085), METAL, .006, 1))
add(bonnet)
add(box("ridge", (0, -2.47, 1.604), (.035, 1.24, .035), "gold", .012, 2, rot=(4.0, 0, 0)))
for s in (-1, 1):
    for k in range(5):  # cooling slots
        x = .525 + k * .012
        add(box("louver", (s * (x + .010), -2.72 + k * .15, 1.20), (.022, .035, .26), PAINT + ":-2", .008, 1, rot=(0, 0, s * -5)))
    add(box("latch", (s * .555, -2.12, 1.33), (.05, .05, .09), METAL, .012, 2))
add(box("grillef", (0, NOSE - .015, 1.12), (.74, .07, .66), METAL, .03, 2))
add(box("grille", (0, NOSE - .05, 1.12), (.64, .02, .56), "ink", .01, 1))
for k in range(13):
    add(box("bar", (-.288 + k * .048, NOSE - .066, 1.12), (.018, .030, .54), "cream:1@paint", .007, 1))
for z in (.96, 1.12, 1.28):
    add(box("barh", (0, NOSE - .056, z), (.63, .014, .014), METAL, .004, 1))
for x in (-.345, .345):
    for z in (.83, 1.12, 1.41):
        for b in bolt((x, NOSE - .050, z), .010, METAL, "Y", -1):
            add(b)
add(cyl("badge", (0, NOSE - .085, 1.42), .058, .025, "gold", "Y", 18, .008))
add(cyl("badge2", (0, NOSE - .100, 1.42), .042, .010, "wine@ceramic", "Y", 18, .003))
add(prism("badge3", [(.030 * (1 if k % 2 == 0 else .42) * math.sin(math.pi * k / 5), 1.42 + .030 * (1 if k % 2 == 0 else .42) * math.cos(math.pi * k / 5)) for k in range(10)], NOSE - .110, NOSE - .100, "gold:1@metal", "Y"))
add(cyl("rcap", (0, NOSE + .075, 1.548), .032, .03, METAL, "Z", 18, .008))

ARCH = R + .13
for s in (-1, 1):
    # wing over the front wheel: a rounded strip along the arch
    rings = []
    brim = []
    for a in np.linspace(math.radians(8), math.radians(168), 30):
        y, z = FRONT - ARCH * math.cos(a) * 1.04, R + .02 + ARCH * math.sin(a)
        ny, nz = -math.cos(a), math.sin(a)
        rings.append([(s * x, y + ny * h, z + nz * h) for x, h in ((.50, .0), (.50, .045), (.70, .052), (.86, .051), (.94, .046), (1.00, .034), (1.040, .012), (1.055, -.018), (1.057, -.05), (1.045, -.05), (1.02, -.01), (.96, .012), (.86, .0))])
        brim.append((s * 1.053, y - ny * .052, z - nz * .052))
    add(loft("wing", rings, "teal"))
    add(tube("brim", brim, .011, "teal:-1", 8))
    for a in (30, 62, 94, 126):  # bolted to the bonnet
        a = math.radians(a)
        for b in bolt((s * .56, FRONT - (ARCH + .050) * math.cos(a) * 1.04, R + .02 + (ARCH + .050) * math.sin(a)), .010, METAL):
            add(b)
    add(prism("inner", [(FRONT + .54 * math.cos(a), max(.62, R + .54 * math.sin(a))) for a in np.linspace(0, math.pi, 14)], *sorted((s * .50, s * .52)), "plum"))
    # headlamps: each sits in a housing that grows out of the wing, tied to the radiator by a bar
    LY, LZ = -3.055, 1.115
    pod = []
    for y, w, top, low in ((LY, .133, .133, -.133), (LY + .030, .134, .134, -.150), (LY + .065, .134, .134, -.215), (LY + .100, .133, .132, -.300), (LY + .160, .130, .126, -.300),
                           (LY + .240, .121, .112, -.280), (LY + .320, .106, .090, -.240), (LY + .400, .084, .060, -.190), (LY + .470, .056, .018, -.160), (LY + .540, .028, -.030, -.140), (LY + .580, .008, -.065, -.120)):
        c = min(0, top - .04)
        pod.append([(w * math.cos(q), y, c + (top - c if math.sin(q) > 0 else c - low) * math.sin(q)) for q in np.linspace(0, 2 * math.pi, 37)[:-1]])
    add(place(loft("lampb", pod, "teal"), (s * .70, 0, LZ)))
    add(revolve("lampr", [(.034, .112), (.034, .140), (.018, .143), (.002, .137), (-.006, .124), (.000, .110)], METAL, 30, "X"))
    body[-1].data.transform(Matrix.Rotation(math.radians(90), 4, "Z"))  # its axis from X to Y
    place(body[-1], (s * .70, LY - .034, LZ))
    add(blob("lamp", (s * .70, LY - .016, LZ), (.113, .030, .113), "!Glow", 3))
    for q in (90, 210, 330):
        add(cyl("lscrew", (s * .70 + .130 * math.cos(math.radians(q)), LY - .040, LZ + .130 * math.sin(math.radians(q))), .006, .006, METAL, "Y", 8))
    add(tube("lbar", [(s * .40, LY + .085, LZ), (s * .62, LY + .085, LZ)], .024, METAL, 14))
    add(cyl("lbarf", (s * .468, LY + .085, LZ), .046, .022, METAL, "X", 18, .006))
    add(cyl("lbarg", (s * .572, LY + .085, LZ), .040, .022, METAL, "X", 18, .006))
    add(cyl("indb", (s * .97, -2.945, .93), .050, .05, METAL, "Y", 18, .008))
    add(blob("ind", (s * .97, -2.972, .93), (.043, .030, .043), "gold:1", 2))
    # running board
    add(box("step", (s * .90, -1.10, .55), (.34, 1.42, .05), "ink", .012, 1))
    add(box("steplip", (s * 1.068, -1.10, .55), (.014, 1.42, .062), METAL, .004, 1))
    for k in range(7):  # ribs against slipping
        add(box("steprib", (s * (.785 + k * .040), -1.10, .578), (.016, 1.34, .008), "ink:-1", .003, 1))
    for y in (-1.6, -.6):
        for b in bolt((s * .74, y, .582), .011, METAL):
            add(b)
    add(prism("stepf", [(-1.80, .55), (-1.90, .72), (-1.92, .70), (-1.84, .52)], *sorted((s * .72, s * 1.05)), "teal"))
    for y in (-1.6, -.6):
        add(box("hang", (s * .70, y, .68), (.06, .05, .26), "ink"))
    # rain gutter along the roof, a seam down the back corner
    add(tube("gutter", [(s * (side_x(z) + .024), y, z) for y, z in ((-1.76, BELT + .12), (-1.52, 2.32), (-1.42, 2.372), (-1.10, 2.378), (-.50, 2.378), (-.40, 2.35))], .010, ROOF + ":-1", 8))
    add(box("gutter2", (s * (CX + .002), -.415, 1.22), (.008, .012, .76), PAINT + ":-1", .003, 1))
    # wipers
    add(tube("wiper", [(s * .20 - .08, -1.80, BELT + .02), (s * .20 + .10, -1.775, BELT + .10), (s * .20 + .30, -1.75, BELT + .13)], .008, "ink", 5))
add(box("bumper", (0, -3.42, .66), (1.96, .10, .20), METAL, .04, 3))
for s in (-1, 1):
    add(cyl("bend", (s * .98, -3.40, .66), .045, .19, METAL, "Z", 18, .02))
    for z in (.615, .705):
        for b in bolt((s * .72, -3.470, z), .013, METAL, "Y", -1):
            add(b)
    add(tube("hook", [(s * .30, -3.40, .555), (s * .30, -3.50, .545), (s * .30, -3.545, .575), (s * .30, -3.52, .610)], .014, "ink", 8))
add(box("bumper2", (0, -3.475, .66), (1.80, .02, .06), PAINT, .008, 1))
for x in (-.42, .42):
    add(box("horn", (x, -3.30, .68), (.10, .22, .12), "ink"))
    add(box("guard", (x, -3.48, .72), (.07, .05, .30), METAL, .02, 2))
add(box("plateF", (0, -3.492, .66), (.46, .012, .11), "cream:2@paint", .004, 1))

# --- frame ------------------------------------------------------------------------------------------
for s in (-1, 1):
    add(box("rail", (s * .40, .17, .74), (.09, 6.9, .16), "ink", .012, 1))
    for lip in (.665, .815):  # a channel, not a beam
        add(box("flange", (s * .425, .17, lip), (.10, 6.9, .014), "ink:-1", .004, 1))
    for r in rivets((s * .447, -2.9, .74), (s * .447, 3.4, .74), 26, .011, "ink:-1", (.5, 1, 1)):
        add(r)
    for x, y0, long, n in ((.58, REAR, 1.15, 6), (.56, FRONT, 1.02, 5)):  # leaf springs, bent, one shorter than the other
        for k in range(n):
            half, z = long / 2 * (1 - k * .145), .600 - k * .021
            line = [(y0 + half * t, z - .075 * (1 - t * t) * (half / long * 2) ** 2) for t in np.linspace(-1, 1, 11)]
            add(prism("leaf", [(y, z_ + .008) for y, z_ in line] + [(y, z_ - .008) for y, z_ in reversed(line)], *sorted((s * (x - .035), s * (x + .035))), "ink" if k % 2 else "ink:1"))
        for e in (-1, 1):
            add(cyl("eye", (s * x, y0 + e * long / 2, .606), .026, .09, "ink", "X", 14, .004))
            add(box("shackle", (s * x, y0 + e * (long / 2 + .005), .650), (.10, .035, .10), "ink", .008, 1))
            add(tube("ubolt", [(s * (x - .043), y0 + e * .055, .40), (s * (x - .043), y0 + e * .055, .62), (s * (x + .043), y0 + e * .055, .62), (s * (x + .043), y0 + e * .055, .40)], .009, METAL, 6))
        add(tube("shock", [(s * (x - .10), y0 + .16, .44), (s * (x - .13), y0 + .27, .62)], .028, "teal:-1", 10))
        add(tube("shock2", [(s * (x - .13), y0 + .27, .62), (s * (x - .145), y0 + .33, .73)], .014, METAL, 8))
for y in (-2.9, -1.2, .1, 1.3, 2.6, 3.5):
    add(box("cross", (0, y, .74), (.80, .08, .12), "ink", .01, 1))
for y in (FRONT, REAR):
    add(cyl("axle", (0, y, R), .06, 1.5, "ink", "X", 12))
add(blob("diff", (0, REAR, R), (.20, .19, .19), "ink", 3))
add(tube("shaft", [(0, -1.5, .66), (0, REAR - .15, .46)], .04, "taupe:-1", 10))
for y, z in ((-1.42, .653), (.45, .550), (REAR - .20, .464)):  # joints
    add(cyl("joint", (0, y, z), .062, .07, "ink", "Y", 16, .012))
add(cyl("diffc", (0, REAR + .17, R), .13, .05, "ink:1", "Y", 20, .015))
for k in range(8):
    q = math.pi * k / 4
    for b in bolt((.108 * math.cos(q), REAR + .197, R + .108 * math.sin(q)), .010, METAL, "Y"):
        add(b)
add(box("sump", (0, -2.3, .66), (.50, .9, .30), "ink", .04, 2))
add(box("gearbox", (0, -1.68, .66), (.32, .42, .26), "ink:1", .05, 3))
# air tank and battery box between the wheels on the right, brake pipe along the frame
add(cyl("air", (-.62, 2.95, .72), .115, .62, "teal:-1", "Y", 24, .035))
for y in (2.76, 3.14):
    add(box("airs", (-.62, y, .72), (.240, .030, .240), METAL, .10, 4))
add(tube("pipe", [(.35, -2.8, .84), (.35, 0, .84), (.33, 1.6, .84), (.20, 1.86, .62)], .007, METAL, 6))
# fuel tank on the left, behind the cab
add(box("tank", (.80, .52, .72), (.46, .92, .44), "olive:-1", .07, 4))
for y in (.22, .82):
    add(box("tankstrap", (.80, y, .72), (.474, .05, .454), METAL, .07, 4))
    for b in bolt((1.036, y, .72), .013, METAL, "X"):
        add(b)
for y in (.068, .972):  # welded ends
    add(box("weld", (.80, y, .72), (.468, .012, .448), "olive", .070, 4))
add(cyl("drain", (.80, .52, .495), .022, .02, METAL, "Z", 12))
add(tube("filler", [(.94, .52, .88), (1.075, .52, .93)], .045, METAL, 12))
add(cyl("cap", (1.09, .52, .935), .058, .035, "gold", "X", 16, .008, rot=(0, -20, 0)))
for k in range(12):  # grip around the cap
    q = 2 * math.pi * k / 12
    add(place(box("knurl", (0, .057 * math.cos(q), .057 * math.sin(q)), (.026, .010, .010), "gold:-1", .003, 1), (1.09, .52, .935), (0, -20, 0)))
add(box("capbar", (1.110, .52, .942), (.014, .080, .020), "gold:1", .005, 1, rot=(0, -20, 0)))
# exhaust
add(tube("exhaust", [(-.30, -1.7, .60), (-.30, 2.6, .56), (-.42, 3.3, .52), (-.46, 3.66, .50)], .035, "taupe:-1", 10))
add(cyl("muffler", (-.30, .95, .575), .095, .72, "taupe", "Y", 24, .025))
for y in (.66, 1.24):
    add(cyl("mufflers", (-.30, y, .575), .099, .024, METAL, "Y", 24, .004))
add(tube("exhausti", [(-.459, 3.64, .5013), (-.4605, 3.665, .4998)], .028, "ink", 10))
# spare wheels stand between cab and bed
add(box("sparebar", (0, -.175, .82), (1.96, .26, .05), "ink", .01, 1))
add(box("sparerod", (0, -.055, 1.24), (1.5, .03, .06), METAL, .006, 1))

# tool locker under the bed, on the right
L0, L1, LX0, LX1, LZ0, LZ1 = .03, 1.27, .46, 1.07, .42, 1.00
add(box("lfloor", (-(LX0 + LX1) / 2, (L0 + L1) / 2, LZ0 - .012), (LX1 - LX0, L1 - L0, .024), "teal:-1"))
add(box("ltop", (-(LX0 + LX1) / 2, (L0 + L1) / 2, LZ1 + .012), (LX1 - LX0, L1 - L0, .024), "teal:-1"))
add(box("lback", (-LX0, (L0 + L1) / 2, (LZ0 + LZ1) / 2), (.024, L1 - L0, LZ1 - LZ0), "teal:-1"))
for y in (L0, L1):
    add(box("lend", (-(LX0 + LX1) / 2, y, (LZ0 + LZ1) / 2), (LX1 - LX0, .024, LZ1 - LZ0 + .04), "teal"))
add(box("ldiv", (-(LX0 + LX1) / 2, L0 + .50, (LZ0 + LZ1) / 2), (LX1 - LX0 - .06, .02, LZ1 - LZ0), "teal:-1"))
add(box("lshelf", (-(LX0 + LX1) / 2, L0 + .87, .715), (LX1 - LX0 - .06, .73, .016), "umber:1"))
hh = LZ1 - LZ0
hatch = [box("h", (-LX1 - .012, (L0 + L1) / 2, (LZ0 + LZ1) / 2), (.026, L1 - L0 + .02, hh + .03), "teal", .008, 1),
         box("hp", (-LX1 - .028, (L0 + L1) / 2, (LZ0 + LZ1) / 2), (.010, L1 - L0 - .16, hh - .16), "teal:1", .004, 1),
         box("hb", (-LX1 - .045, (L0 + L1) / 2, LZ1 - .07), (.03, .20, .03), METAL, .01, 2)]
HATCH = (-LX1 - .01, (L0 + L1) / 2, LZ0 - .01)  # drops down like a shelf: opened upwards it hides the locker from whoever stands there
finish(join("Hatch", hatch, HATCH))
empty("HatchHandle", (-LX1 - .06, (L0 + L1) / 2, LZ1 - .07))

# mudguards and lights at the back
for s in (-1, 1):
    rings = []
    for a in np.linspace(math.radians(12), math.radians(168), 13):
        y, z = REAR - (R + .09) * math.cos(a), R + .02 + (R + .07) * math.sin(a)
        rings.append([(s * .46, y, z), (s * 1.06, y, z), (s * 1.06, y * 1.0 - math.cos(a) * .02, z + .02 * math.sin(a)), (s * .46, y - math.cos(a) * .02, z + .02 * math.sin(a))])
    add(loft("mud", rings, "ink"))
    add(box("flap", (s * .76, REAR + .60, .40), (.52, .02, .34), "ink", .004, 1))
    add(box("lightbox", (s * .80, 3.56, .82), (.42, .08, .16), "ink", .02, 1))
    add(blob("tl", (s * .90, 3.606, .82), (.055, .024, .055), "!Tail", 3))
    add(blob("tl2", (s * .75, 3.606, .82), (.045, .022, .045), "gold:1", 2))
    for x, r in ((.90, .056), (.75, .046)):  # chrome around each
        ring = revolve("tlr", [(-.012, r), (-.012, r + .012), (.010, r + .009), (.010, r)], METAL, 20, "X")
        ring.data.transform(Matrix.Rotation(math.radians(-90), 4, "Z"))
        add(place(ring, (s * x, 3.606, .82)))
    add(cyl("refl", (s * .64, 3.604, .82), .030, .012, "rust:1", "Y", 16, .003))
    for x in (.62, .98):
        for b in bolt((s * x, 3.602, .765), .009, METAL, "Y"):
            add(b)
    for x in (.56, .96):  # the flap hangs from an iron
        for b in bolt((s * x, REAR + .612, .545), .011, METAL, "Y"):
            add(b)
    add(box("flapi", (s * .76, REAR + .604, .545), (.52, .014, .04), METAL, .004, 1))
    add(box("flapr", (s * .76, REAR + .612, .28), (.40, .006, .035), "cream:1@paint", .002, 1))
add(box("hitch", (0, 3.60, .74), (1.7, .06, .14), "ink", .01, 1))
add(box("plateR", (0, 3.64, .74), (.46, .012, .11), "cream:2@paint", .004, 1))
for s in (-1, 1):  # a step to climb on
    add(tube("ladder", [(s * .26, 3.60, .72), (s * .26, 3.72, .46)], .016, METAL, 6))
add(box("rung", (0, 3.72, .46), (.60, .09, .035), METAL, .01, 1))
for k in range(9):
    add(box("rungt", (-.24 + k * .06, 3.72, .481), (.018, .080, .010), "ink", .003, 1))
add(cyl("plamp", (0, 3.655, .815), .020, .10, METAL, "X", 14, .005))
add(cyl("tow", (0, 3.66, .655), .030, .11, "ink", "Y", 14, .008))
add(tube("towh", [(0, 3.70, .655), (0, 3.77, .655), (0, 3.80, .690), (0, 3.775, .728), (0, 3.735, .722)], .018, "ink", 10))

# --- interior ----------------------------------------------------------------------------------------
IY, IZ = -.84, .57                          # the saloon's old cockpit, moved up here
inside = []
ia = inside.append
ia(box("floor", (0, .10, .425), (1.68, 1.36, .02), "plum"))
ia(box("tunnel", (0, -.35, .47), (.24, .70, .16), "plum:-1", .03, 2))
dash = prism("dash", [(-.92, .62), (-.55, .66), (-.44, .79), (-.44, .93), (-.50, 1.02), (-.92, 1.05)], -.83, .83, "teal")
ia(bevel(dash, .018, 2, 20))
ia(box("dashstrip", (-.14, -.438, .875), (.62, .012, .05), "gold", .005, 1))
ia(box("glove", (-.42, -.436, .82), (.40, .012, .03), "teal:-1", .004, 1))
ia(box("radio", (0, -.434, .82), (.22, .03, .08), "ink", .008, 1))
for x in (-.08, .08):
    ia(cyl("knob", (x, -.412, .82), .014, .03, METAL, "Y", 16, .003))
for k in range(5):
    ia(box("radiok", (-.036 + k * .018, -.417, .806), (.013, .012, .012), "cream:1@ceramic", .002, 1))
ia(box("radiod", (0, -.418, .834), (.10, .006, .020), "gold:1@ceramic", .002, 1))
ia(tube("glovel", [(-.62, -.434, .895), (-.22, -.434, .895), (-.22, -.434, .755), (-.62, -.434, .755), (-.62, -.434, .895)], .004, "teal:-2", 5, bend=False))
for x in (-.74, .16):  # air vents
    ia(cyl("vent", (x, -.440, .85), .046, .022, "ink", "Y", 20, .005))
    for k in range(4):
        ia(box("ventl", (x, -.428, .826 + k * .016), (.076 - .012 * abs(k - 1.5), .008, .005), METAL))
SX = .43                                    # seats and wheel sit this far from the middle
ia(box("binn", (SX, -.475, .995), (.46, .13, .22), "plum:-1", .035, 3))
ia(box("hoodlip", (SX, -.400, 1.108), (.42, .05, .012), "plum:-2", .005, 2))
FACE = -.402                                # front of the dials; the driver looks along -Y, so his left is +X


def writing(s, x, z, size, key="ink"):
    ob = letters(s, size)
    ob.data.transform(Matrix.Diagonal((1, 1, .05, 1)))
    return place(paint(ob, key), (x, FACE + .0006, z), (90, 0, 180))


def on_dial(at, a, r):
    """Place on a dial, a in degrees: 0 to the driver's right, 90 up."""
    return at.x - math.cos(math.radians(a)) * r, at.z + math.sin(math.radians(a)) * r


def arc(at, r, a0, a1, wide, key):
    """A flat coloured band along the edge of a dial."""
    pts = [math.radians(a) for a in np.linspace(a0, a1, 9)]
    ring = [on_dial(at, math.degrees(a), r) for a in pts] + [on_dial(at, math.degrees(a), r - wide) for a in reversed(pts)]
    return prism("arc", ring, FACE, FACE + .0008, key, "Y")


def dial(at, r, first, last, steps, names):
    """names: what is written at every long mark. steps: marks from one name to the next."""
    ps = [cyl("rim", at + Vector((0, -.003, 0)), r + .007, .014, METAL, "Y", 32, .003), cyl("face", at, r, .012, "cream:2@ceramic", "Y", 32)]
    n = (len(names) - 1) * steps
    for k in range(n + 1):
        a, long = first + (last - first) * k / n, k % steps == 0
        x, z = on_dial(at, a, r * (.90 if long else .93))
        ps.append(box("tick", (x, FACE + .0008, z), (r * (.17 if long else .10), .0016, .0032 if long else .002), "ink", rot=(0, a, 0)))
    for k, t in enumerate(names):
        if t:
            ps.append(writing(t, *on_dial(at, first + (last - first) * k / (len(names) - 1), r * .66), r * .27))
    return ps


def pointer(name, at, long):
    ob = join(name, [box("n", at + Vector((0, .0095, long * .40)), (.0048, .003, long * 1.2), "rust:1@paint"), cyl("nh", at + Vector((0, .0095, 0)), .0085, .006, "ink", "Y", 14)])
    return ob


REVS, DIAL, TANK = Vector((SX + .106, FACE - .006, .979)), Vector((SX - .106, FACE - .006, .979)), Vector((SX, FACE - .006, 1.047))
gauges = dial(REVS, .062, 225, -45, 2, "0123456") + dial(DIAL, .062, 225, -45, 2, ["0", "20", "40", "60", "80", "100", "120"])
gauges += [arc(REVS, .061, 2, -45, .006, "rust:1@paint")]
gauges += dial(TANK, .031, 150, 30, 2, ["", "", ""]) + [arc(TANK, .0305, 150, 130, .005, "rust:1@paint")]


def pump(at, key, y=0):
    x, z = at
    return [box("p", (x, FACE + .001 + y, z), (.0085, .002, .013), key), box("p", (x, FACE + .001 + y, z - .0075), (.0115, .002, .002), key),
            box("p", (x - .0065, FACE + .001 + y, z + .001), (.0018, .002, .011), key), box("p", (x - .005, FACE + .001 + y, z + .0065), (.004, .002, .0018), key)]


PUMP = (TANK.x, TANK.z - .017)
gauges += pump(PUMP, "taupe:-1")
# the truck seen from above; what stands open lights up beside it
DX0, DZ0 = SX, .966
gauges += [box("panel", (DX0, FACE - .004, DZ0), (.070, .010, .075), "ink:-1", .004, 1), box("cab", (DX0, FACE + .002, DZ0 + .019), (.024, .003, .017), "sage:1", .001, 1),
           box("nose", (DX0, FACE + .002, DZ0 + .031), (.017, .003, .007), "sage", .001, 1), box("bedp", (DX0, FACE + .002, DZ0 - .009), (.026, .003, .036), "taupe:1", .001, 1)]
for o in gauges:
    ia(o)
lamps = {"LampFuel": pump(PUMP, "!LampFuel", .0008), "LampGate": [box("l", (DX0, FACE + .002, DZ0 - .0320), (.034, .003, .0065), "!Lamp")],
         "LampHatch": [box("l", (DX0 - .0200, FACE + .002, DZ0 - .008), (.0085, .003, .019), "!Lamp")]}
for i, s in enumerate((1, -1)):
    lamps[f"LampDoor_{i}"] = [box("l", (DX0 + s * .0225, FACE + .002, DZ0 + .016), (.019, .003, .0062), "!Lamp", rot=(0, s * 38, 0))]
hands = {"NeedleRpm": (REVS, .043), "Needle": (DIAL, .043), "NeedleFuel": (TANK, .021)}

# --- what a driver decorates his cab with ---------------------------------------------------------------
# a woven runner over the dash, its fringe hangs down in front
RUN = [(-.86, 1.046), (-.505, 1.0245), (-.436, .930)]
for k, (t0, t1, key) in enumerate(((0, .10, "gold"), (.10, .16, "teal"), (.16, .62, "wine"), (.62, .68, "teal"), (.68, .78, "gold"), (.78, 1, "wine"))):
    def along(t):
        cut = .78                           # where the cloth bends over the edge
        a, b, u = (RUN[0], RUN[1], t / cut) if t <= cut else (RUN[1], RUN[2], (t - cut) / (1 - cut))
        return a[0] + (b[0] - a[0]) * u, a[1] + (b[1] - a[1]) * u
    (y0, z0), (y1, z1) = along(t0), along(t1)
    ia(prism("runner", [(y0, z0), (y1, z1), (y1 + .002, z1 + .005), (y0 + .002, z0 + .005)], -.70, .185, key + "@fabric"))
for k in range(7):
    x = -.62 + k * .125
    y, z = -.715, 1.0365 + .0046
    ia(place(box("diamond", (0, 0, 0), (.058, .058, .0025), ("cream:1", "gold:1")[k % 2] + "@fabric", rot=(0, 0, 45)), (x, y, z), (-3.5, 0, 0)))
    ia(place(box("diamond", (0, 0, 0), (.028, .028, .0040), "teal@fabric", rot=(0, 0, 45)), (x, y, z), (-3.5, 0, 0)))
for k in range(45):
    x = -.69 + k * .0195
    ia(box("fringe", (x, -.431, .917), (.010, .006, .034), ("gold:1", "cream:1", "wine:1")[k % 3] + "@fabric", .002, 1))

# a dog that nods along: the body sits on the runner, the head is an object of its own
DOG = Vector((-.52, -.75, 1.0420))
FUR, PALE = "ochre:1@fabric", "cream:1@fabric"
turn = -38                                  # it looks at the driver
dog = [blob("b", (0, 0, .040), (.036, .040, .044), FUR, 3), blob("belly", (0, .014, .040), (.026, .030, .036), PALE, 3), cyl("base", (0, 0, .004), .046, .010, "umber@wood", "Z", 24, .003),
       cyl("collar", (0, .004, .076), .022, .010, "rust@leather", "Z", 16, .003), blob("bell", (0, .027, .071), (.007, .007, .007), "gold:1@metal", 2)]
for s in (-1, 1):
    dog += [blob("leg", (s * .022, .024, .022), (.011, .013, .020), FUR, 2), blob("paw", (s * .022, .035, .012), (.012, .016, .009), PALE, 2), blob("hip", (s * .030, -.006, .024), (.015, .024, .020), FUR, 2)]
dog.append(tube("tail", [(0, -.036, .022), (.012, -.056, .032), (.020, -.058, .052)], [.010, .008, .005], FUR, 8))
head = [blob("h", (0, .004, .112), (.040, .038, .036), FUR, 3), blob("muz", (0, .036, .102), (.021, .021, .016), PALE, 3), blob("nose", (0, .056, .109), (.0075, .006, .006), "ink@ceramic", 2),
        blob("tongue", (.004, .048, .087), (.007, .007, .010), "wine:2", 2)]
for s in (-1, 1):
    head += [blob("eye", (s * .017, .037, .122), (.0052, .0045, .0065), "ink:-1@ceramic", 2), blob("glint", (s * .017 + .0015, .0410, .1245), (.0016, .0012, .0018), "cream:4", 1),
             blob("ear", (s * .041, .000, .106), (.009, .017, .029), "umber:1@fabric", 2, rot=(0, s * -14, 0))]
head += [cyl("cap", (0, .000, .143), .036, .016, "teal@fabric", "Z", 24, .007), cyl("captop", (0, -.002, .153), .031, .010, "teal@fabric", "Z", 24, .005),
         box("peak", (0, .036, .137), (.044, .030, .005), "teal:-1@fabric", .002, 1, rot=(-14, 0, 0)), blob("button", (0, -.002, .159), (.005, .005, .003), "gold@fabric", 1)]
NECK = DOG + Vector((0, 0, .080))
for o in dog + head:
    o.data.transform(Matrix.Scale(1.18, 4))
    place(o, DOG, (0, 0, turn))             # its face is +Y, toward the seats
NECK = DOG + Vector((0, 0, .080 * 1.18))
for o in dog:
    ia(o)


def seat(x, y, w):
    parts = [box("cush", (x, y, .535), (w, .48, .17), "terra", .05, 3, rot=(-4, 0, 0)),
             box("cushm", (x, y - .01, .618), (w * .70, .36, .03), "terra:2", .014, 2, rot=(-4, 0, 0)),
             box("back", (x, y + .265, .87), (w, .13, .60), "terra", .05, 3, rot=(-10, 0, 0)),
             box("backm", (x, y + .198, .88), (w * .70, .03, .42), "terra:2", .014, 2, rot=(-10, 0, 0))]
    for k in range(5):  # sewn into long cushions
        u = x + (k - 2) * w * .135
        parts += [box("rib", (u, y - .012, .634), (w * .118, .340, .022), "terra:2", .009, 2, rot=(-4, 0, 0)), box("ribb", (u, y + .182, .882), (w * .118, .022, .390), "terra:2", .009, 2, rot=(-10, 0, 0))]
    def edge(a, b, r=.045):  # a rounded rectangle
        return [(cx + r * math.cos(q), cy + r * math.sin(q)) for cx, cy, q0 in ((a - r, b - r, 0), (r - a, b - r, 90), (r - a, r - b, 180), (a - r, r - b, 270)) for q in np.radians(np.linspace(q0, q0 + 90, 4))] + [(a, b - r)]
    parts.append(place(tube("piping", [(u, v, .070) for u, v in edge(w / 2 - .014, .226)], .006, "wine@leather", 6), (x, y, .535), (-4, 0, 0)))
    parts.append(place(tube("pipingb", [(u, -.050, v) for u, v in edge(w / 2 - .014, .286)], .006, "wine@leather", 6), (x, y + .265, .87), (-10, 0, 0)))
    return [place(p, (0, 0, -.03)) for p in parts]


for x in (SX, -SX):
    for p in seat(x, .04, .56):
        ia(p)
    ia(box("seatbox", (x, .06, .44), (.50, .40, .08), "ink"))
PX = SX - .38


def pedal(x, w):
    """A rubber pad on an arm that hangs from under the dash."""
    ps = [box("pedal", (x + PX, -.60, .55), (w, .02, .09), METAL, .006, 1, rot=(28, 0, 0)), tube("ps", [(x + PX, -.61, .57), (x + PX, -.655, .63), (x + PX, -.72, .74)], .009, "ink", 6)]
    for k in range(5):
        ps.append(place(box("pad", (0, .0115, -.032 + k * .016), (w - .006, .006, .009), "ink:-1", .002, 1), (x + PX, -.60, .55), (28, 0, 0)))
    return ps


for x, w in ((.28, .06), (.38, .06)):
    for o in pedal(x, w):
        ia(o)
CLUTCH = Vector((.49 + PX, -.72, .74))      # the clutch goes down with the left foot, so it is an object of its own
clutch = pedal(.49, .055)
STICK, KNOB = Vector((0, -.18, .53)), Vector((.055, -.20, .95))
gear = [tube("gear", [STICK, (0, -.165, .70), (.030, -.175, .85), KNOB - Vector((.004, 0, .02))], [.015, .013, .012, .011], METAL, 8),  # an object of its own: it moves at every gear change
        blob("gknob", KNOB, (.034, .034, .036), "wine:1", 2), cyl("gring", KNOB - Vector((.006, 0, .036)), .016, .010, "gold@metal", "Z", 12)]
for k in range(5):
    ia(cyl("gboot", (0, -.18, .533 + k * .014), .068 - k * .010, .016, "ink", "Z", 14, 0, .060 - k * .010))
ia(tube("hbrake", [(.13, -.02, .52), (.13, -.10, .60), (.13, -.16, .70)], .011, METAL, 8))
ia(cyl("hgrip", (.13, -.175, .725), .016, .09, "ink", "Z", 14, .005, rot=(31, 0, 0)))
SW = Vector((SX, -.235, .985))
AX = Vector((0, math.cos(math.radians(30)), math.sin(math.radians(30))))
ia(tube("column", [SW - AX * .02, SW - AX * .36], .028, "ink", 10))
KEY = SW - AX * .13 + Vector((-.030, 0, 0))  # ignition lock on the right of the column
ia(cyl("lock", KEY, .015, .034, METAL, "X", 14, .002))
MOVE = Vector((0, IY, IZ))
for o in inside:
    place(o, MOVE)
    add(o)
for o in gear + head + clutch + [o for ps in lamps.values() for o in ps]:
    place(o, MOVE)
finish(join("Clutch", clutch, CLUTCH + MOVE))
finish(join("DogHead", head, NECK + MOVE))
for n, ps in lamps.items():
    finish(join(n, ps, DIAL + MOVE))
for n, (at, long) in hands.items():
    ob = pointer(n, at + MOVE, long)
    ob.data.transform(Matrix.Translation(-(at + MOVE)))
    ob.location = at + MOVE
    finish(ob)
DIAL, SW, KEY, STICK, KNOB = DIAL + MOVE, SW + MOVE, KEY + MOVE, STICK + MOVE, KNOB + MOVE
add(box("mirror", (0, -1.36, 2.24), (.30, .035, .09), "ink", .012, 2))
add(box("mirrorg", (0, -1.341, 2.24), (.27, .004, .07), "sage:3"))
add(tube("mirrs", [(0, -1.37, 2.28), (0, -1.40, 2.40)], .008, "ink", 6))
for s in (-1, 1):
    add(box("sunv", (s * .42, -1.33, 2.33), (.44, .17, .018), "cream:-1", .006, 1, rot=(-10, 0, 0)))

# sheer curtains: a scalloped one along the top of the windscreen, and one drawn to each side
TOP, TY = 2.365, -1.455


def cloth(name, cols, rows, at, key="!Tulle"):
    """A sheet from at(u, v), u and v 0..1."""
    bm = bmesh.new()
    g = [[bm.verts.new(at(i / cols, j / rows)) for j in range(rows + 1)] for i in range(cols + 1)]
    for i in range(cols):
        for j in range(rows):
            bm.faces.new((g[i][j], g[i + 1][j], g[i + 1][j + 1], g[i][j + 1]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return link(name, bm, key)


BOWS, HALF = 8, .755


def valance(u, v):
    long = .125 + .040 * abs(math.sin(math.pi * u * BOWS))
    return (HALF * (2 * u - 1), TY + .010 * math.sin(u * 2 * math.pi * 26) * (.35 + .65 * v), TOP - long * v)


drape = [cloth("tulle", 156, 4, valance), box("rod", (0, TY, TOP), (2 * HALF, .016, .016), "gold@metal", .004, 1)]
edge = [valance(u, 1) for u in np.linspace(0, 1, 97)]
drape.append(tube("hem", edge, .0045, "gold:1@fabric", 5))
for k in range(BOWS + 1):                   # pompoms where two bows meet, little ones in the middle of each
    x, y, z = valance(k / BOWS, 1)
    drape += [tube("t", [(x, y, z), (x, y, z - .016)], .0025, "gold@fabric", 5), blob("pom", (x, y, z - .026), (.012, .012, .012), ("rust", "teal", "gold")[k % 3] + "@fabric", 2)]
for k in range(BOWS):
    x, y, z = valance((k + .5) / BOWS, 1)
    drape.append(blob("pom2", (x, y, z - .008), (.007, .007, .007), "cream:2@fabric", 1))
finish(join("Valance", drape, (0, TY, TOP)), 60)
for s in (-1, 1):
    def side(u, v):
        z = TOP - .70 * v
        tied = math.exp(-((v - .62) / .16) ** 2)
        wide = .125 - .075 * tied + .015 * v
        return (s * (.765 - wide * u + .012 * v), TY - .012 + .014 * math.sin(u * 2 * math.pi * 5) * (1 - .55 * tied), z)
    add(cloth("side", 30, 14, side))
    add(tube("sidehem", [side(1, v) for v in np.linspace(0, 1, 15)], .0035, "gold:1@fabric", 5))
    x, y, z = side(.5, .62)
    add(box("tie", (x, y, z), (.066, .046, .022), "wine@fabric", .008, 2))
    add(blob("tiepom", (x - s * .030, y + .026, z - .024), (.011, .011, .012), "gold@fabric", 2))

# prayer beads looped over the mirror's stem, falling behind the mirror; a bottle of scent on a cord around the mirror
STEM = Vector((0, -1.374, 2.296))
way = [(0, -1.405, 2.055), (.021, -1.405, 2.078), (.028, -1.405, 2.130), (.024, -1.405, 2.200), (.019, -1.404, 2.262), (.016, -1.390, 2.292), (0, -1.3575, 2.2935)]
way = np.array(way + [(-x, y, z) for x, y, z in way[-2:0:-1]])
fine = []
for i in range(len(way)):                   # a smooth closed line through those points
    p0, p1, p2, p3 = (way[(i + k) % len(way)] for k in (-1, 0, 1, 2))
    fine += [((2 * p1) + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t ** 3) / 2 for t in np.linspace(0, 1, 12, endpoint=False)]
fine = np.array(fine + fine[:1])
run = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(fine, axis=0), axis=1))])
BEADS_N = 39
loop = [tuple(np.interp(run[-1] * (k + .5) / BEADS_N, run, fine[:, c]) for c in range(3)) for k in range(BEADS_N)]
print(f"  beads: one every {run[-1] / BEADS_N * 1000:.1f} mm")
ps = [tube("thread", [tuple(p) for p in fine[::4]] + [tuple(fine[0])], .0012, "wine:-1", 4)]
for k, p in enumerate(loop):
    ps.append(blob("bead", p, (.0072, .0072, .0072), "gold:1@metal" if k in (12, 26) else "rust:1@ceramic", 2))
low = Vector((0, -1.405, 2.050))
ps += [blob("imame", low + Vector((0, 0, -.010)), (.0058, .0058, .017), "rust:1@ceramic", 2), cyl("ring", low + Vector((0, 0, -.028)), .006, .005, "gold:1@metal", "Z", 10)]
finish(join("Beads", ps, STEM))
KNOT = low + Vector((0, 0, -.030))
tas = [tube("ta", [KNOT + Vector((.0045 * math.cos(a), .0045 * math.sin(a), 0)), KNOT + Vector((.0085 * math.cos(a), .0085 * math.sin(a), -.030)), KNOT + Vector((.010 * math.cos(a), .010 * math.sin(a), -.056))], [.0028, .0030, .0022], ("wine", "wine:1")[k % 2] + "@fabric", 5)
       for k, a in enumerate(np.linspace(0, 2 * math.pi, 9)[:-1])]
finish(join("Tassel", tas, KNOT))
SCENT = Vector((-.088, -1.360, 2.193))
add(box("cord", (SCENT.x, -1.360, 2.24), (.004, .040, .096), "umber"))
c = SCENT + Vector((0, 0, -.135))
ps = [tube("string", [SCENT, c + Vector((0, 0, .030))], .0016, "umber", 5),
      # an eye bead against bad luck
      cyl("nz", SCENT + Vector((0, 0, -.050)), .0165, .006, "teal:-1@ceramic", "Y", 20, .002), cyl("nz1", SCENT + Vector((0, 0, -.050)), .0110, .0076, "cream:4@ceramic", "Y", 18),
      cyl("nz2", SCENT + Vector((0, 0, -.050)), .0072, .0090, "sage:1@ceramic", "Y", 14), cyl("nz3", SCENT + Vector((0, 0, -.050)), .0036, .0104, "ink:-1@ceramic", "Y", 10),
      blob("cap", c + Vector((0, 0, .022)), (.0135, .0135, .012), "umber:2@wood", 2), cyl("neck", c + Vector((0, 0, .008)), .008, .010, "gold@metal", "Z", 12),
      box("bottle", c + Vector((0, 0, -.018)), (.036, .022, .044), "gold:2@ceramic", .007, 3), box("label", c + Vector((0, 0, -.018)), (.024, .0232, .020), "cream:2", .002, 1),
      blob("flower", c + Vector((0, .0118, -.018)), (.006, .0012, .006), "rust:1", 2)]
finish(join("Scent", ps, SCENT))
finish(join("Body", body))

finish(join("GearLever", gear, STICK))
empty("GearKnob", KNOB)
k = KEY + Vector((-.017, 0, 0))
finish(join("Key", [box("blade", k + Vector((-.010, 0, 0)), (.022, .003, .010), METAL),
                    cyl("bow", k + Vector((-.033, 0, 0)), .015, .005, "gold", "Y", 16)], k))
WHEEL = .212                                # big enough to see all dials through it; RimRadius in PlayerBody.cs
rim = revolve("rim", [(.017 * math.cos(a), WHEEL + .017 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 11)[:-1]], "ink", 36, "Z")
sw = [rim, cyl("hub", (0, 0, .005), .042, .035, "wine", "Z", 20, .008), cyl("horn", (0, 0, .024), .022, .008, "gold", "Z", 16)]
for a in (0, 180, 90):
    r = math.radians(a)
    sw.append(tube("spoke", [(.035 * math.cos(r), .035 * math.sin(r), 0), ((WHEEL - .006) * math.cos(r), (WHEEL - .006) * math.sin(r), 0)], .010, METAL, 6))
for o in sw:
    place(o, rot=(-60, 0, 0))
    place(o, SW)
finish(join("SteeringWheel", sw, SW))
empty("SteeringAxis", SW + AX * .1)
# --- bed ----------------------------------------------------------------------------------------------
bed = []
ba = bed.append
W = BX + .05                                # outside of the boards
for s in (-1, 1):
    ba(box("sill", (s * (W - .03), (B0 + B1) / 2, BED - .06), (.10, B1 - B0 + .12, .13), PAINT, .012, 1))
for y in np.linspace(B0 + .1, B1 - .1, 6):
    ba(box("joist", (0, y, BED - .085), (2 * W - .12, .09, .08), "umber"))
n = 9
for i in range(n):
    x = -BX + (i + .5) * 2 * BX / n
    ba(box("plank", (x, (B0 + B1) / 2, BED - .022), (2 * BX / n - .010, B1 - B0 + .04, .044), ("ochre", "ochre:-1", "ochre:1", "ochre", "ochre:-1")[i % 5], .006, 1))


def flower(at, r, petals, key, axis, out):
    """Painted flower on a board. axis: the direction the board faces."""
    ps = [cyl("heart", at, r * .34, .010, "gold:1@paint", axis, 10)]
    for k_ in range(petals):
        a = 2 * math.pi * k_ / petals
        u, v = r * .66 * math.cos(a), r * .66 * math.sin(a)
        c = Vector(at) + (Vector((0, u, v)) if axis == "X" else Vector((u, 0, v)))
        size = (.004, r * .33, r * .33) if axis == "X" else (r * .33, .004, r * .33)
        ps.append(blob("petal", c, size, key, 2))
    ps.append(cyl("ring", at, r * .40, .006, "umber@paint", axis, 14))
    return ps


H = BOARD - BED
for s in (-1, 1):
    for i in range(3):
        z = BED + H * (i + .5) / 3
        ba(box("board", (s * (BX + .022), (B0 + B1) / 2, z), (.040, B1 - B0 + .06, H / 3 - .008), "teal" if i != 1 else "teal:-1", .008, 1))
    ba(box("cap", (s * (BX + .022), (B0 + B1) / 2, BOARD + .015), (.075, B1 - B0 + .08, .035), "gold@paint", .010, 1))
    posts = np.linspace(B0 + .03, B1 - .03, 5)
    for y in posts:
        ba(box("post", (s * (W + .018), y, BED + H / 2 - .06), (.055, .075, H + .16), PAINT, .010, 1))
    for a, b in zip(posts, posts[1:]):
        m, w2 = (a + b) / 2, (b - a) / 2 - .11
        x = s * (W + .001)
        ba(box("frame", (x, m, BED + H / 2), (.012, 2 * w2, H - .20), "cream:1@paint", .003, 1))
        ba(box("panel", (x + s * .004, m, BED + H / 2), (.012, 2 * w2 - .05, H - .25), PAINT if round(m) % 2 else "gold:-1@paint", .003, 1))
        for f in flower((x + s * .014, m, BED + H / 2), .135, 6, "cream:2@paint", "X", s):
            ba(f)
        for t in (-1, 1):
            ba(cyl("diamond", (x + s * .008, m + t * (w2 - .14), BED + H / 2), .055, .014, "teal", "X", 4))
    for y in posts:  # bolted through, with an iron over the sill
        for z in (BED + .10, BED + H / 2 - .02, BOARD - .08):
            for b in bolt((s * (W + .045), y, z), .013, METAL, "X", s):
                ba(b)
        ba(box("iron", (s * (W + .046), y, BED - .055), (.010, .060, .15), METAL, .004, 1))
    for y in (.50, 1.36, 2.24, 3.10):  # hooks for ropes
        ba(tube("rope", [(s * (W + .015), y - .05, BED - .055), (s * (W + .050), y - .05, BED - .065), (s * (W + .055), y - .035, BED - .110), (s * (W + .055), y + .035, BED - .110), (s * (W + .050), y + .05, BED - .065), (s * (W + .015), y + .05, BED - .055)], .009, METAL, 8))
    ba(box("rub", (s * (BX - .001), (B0 + B1) / 2, BED + .035), (.012, B1 - B0 - .06, .05), METAL, .004, 1))  # iron where goods scrape
for i in range(n):  # two screws at every joist
    for y in np.linspace(B0 + .1, B1 - .1, 6):
        for t in (-1, 1):
            ba(cyl("screw", (-BX + (i + .5) * 2 * BX / n + t * .075, y, BED + .0005), .009, .003, METAL, "Z", 8))
for x in (-.70, 0, .70):  # iron strips the length of the floor
    ba(box("strip", (x - .003, (B0 + B1) / 2, BED + .001), (.022, B1 - B0 - .02, .006), METAL, .002, 1))
# headboard with a painted view: sun, mountains, road
HB = 2.02
ba(box("head", (0, B0 - .025, (BED + HB) / 2), (2 * W, .05, HB - BED), "teal", .010, 1))
ba(box("headcap", (0, B0 - .025, HB + .02), (2 * W + .06, .085, .04), "gold@paint", .012, 1))
for side, y in ((1, B0 + .004), (-1, B0 - .054)):
    lo, hi = sorted((y, y + side * .006))
    if side < 0:
        continue  # the cab and the spare wheels hide that side
    ba(prism("sky", [(-.92, BED + .12), (.92, BED + .12), (.92, HB - .08), (-.92, HB - .08)], lo, hi, "sage:1@paint", "Y"))
    ba(cyl("sun", (.42, hi, 1.72), .13, .008, "gold:2@paint", "Y", 24))
    ba(prism("hill", [(-.92, BED + .12), (.92, BED + .12), (.92, 1.50), (.55, 1.62), (.15, 1.42), (-.30, 1.78), (-.66, 1.52), (-.92, 1.62)], hi, hi + .006, "olive@paint", "Y"))
    ba(prism("snow", [(-.47, 1.65), (-.30, 1.78), (-.14, 1.65), (-.24, 1.69), (-.33, 1.64)], hi + .004, hi + .010, "cream:3@paint", "Y"))
    ba(prism("field", [(-.92, BED + .12), (.92, BED + .12), (.92, 1.34), (.2, 1.42), (-.92, 1.36)], hi + .004, hi + .011, "gold@paint", "Y"))
    ba(prism("road", [(-.36, BED + .12), (.10, BED + .12), (.18, 1.30), (.22, 1.41), (.18, 1.41), (.06, 1.30)], hi + .008, hi + .015, "cream@paint", "Y"))
for s in (-1, 1):  # corner posts at the back
    ba(box("rearpost", (s * (BX + .03), B1 + .035, BED + H / 2 - .02), (.10, .07, H + .14), PAINT, .012, 1))
    for z in (BED + .12, BOARD - .10):
        ba(box("corner", (s * (BX + .085), B1 + .02, z), (.012, .13, .06), METAL, .004, 1))
        for y in (B1 - .02, B1 + .05):
            for b in bolt((s * (BX + .091), y, z), .010, METAL, "X", s):
                ba(b)
    ba(box("keeper", (s * (BX + .03), B1 + .078, BOARD - .08), (.075, .016, .07), METAL, .005, 1))
for x in (-.90, 0, .90):  # the fixed half of the hinges
    ba(cyl("pin", (x, B1 + .045, BED - .02), .017, .16, METAL, "X", 16, .004))
finish(join("Bed", bed))

# tailgate, hinged at the floor
GY = B1 + .045
gate = []
for i in range(3):
    gate.append(box("gb", (0, GY, BED + H * (i + .5) / 3), (2 * BX - .10, .04, H / 3 - .008), "teal" if i != 1 else "teal:-1", .008, 1))
gate.append(box("gcap", (0, GY, BOARD + .012), (2 * BX - .08, .06, .03), "gold@paint", .010, 1))
for x in (-.90, 0, .90):
    for y in (-1, 1):
        gate.append(box("gp", (x, GY + y * .024, BED + H / 2), (.07, .012, H - .03), PAINT, .004, 1))
for x in (-.45, .45):
    gate.append(box("gf", (x, GY + .021, BED + H / 2), (.72, .012, H - .20), "cream:1@paint", .003, 1))
    gate.append(box("gfp", (x, GY + .025, BED + H / 2), (.67, .012, H - .25), "gold:-1@paint", .003, 1))
for x in (-.45, .45):
    for k in (-1, 0, 1):
        gate.append(diamond(x + k * .21, GY + .033, BED + H / 2, .17, .26 if k == 0 else .18, "cream:1" if k == 0 else "teal"))
        gate.append(diamond(x + k * .21, GY + .036, BED + H / 2, .08, .12 if k == 0 else .08, "rust"))
for s in (-1, 1):
    gate.append(cyl("bolt", (s * .985, GY, BOARD - .08), .018, .09, METAL, "X", 10))
    gate.append(tube("handle", [(s * .93, GY + .035, BOARD - .08), (s * .93, GY + .075, BOARD - .085), (s * .93, GY + .085, BOARD - .15)], .010, METAL, 8))
for x in (-.90, 0, .90):  # straps of the hinges
    gate.append(box("gstrap", (x, GY + .034, BED + .13), (.045, .010, .28), METAL, .004, 1))
    for z in (BED + .05, BED + .14, BED + .23):
        gate += bolt((x, GY + .040, z), .010, METAL, "Y")
    for b in bolt((x, GY + .030, BOARD - .07), .011, METAL, "Y"):
        gate.append(b)
finish(join("Gate", gate, (0, GY, BED - .02)))
empty("GateHandle", (0, GY + .03, BOARD))

# --- wheels: twins at the back --------------------------------------------------------------------------
for i, (x, y) in enumerate([(TRACK, FRONT), (-TRACK, FRONT), (TRACK, REAR), (-TRACK, REAR)]):
    s = 1 if x > 0 else -1
    c = (x, y, R)
    parts = wheel(s, c)
    if i > 1:
        inner = wheel(s, (x - s * .27, y, R))
        parts.append(inner[0])  # only its tyre shows
        for o in inner[1:]:
            bpy.data.objects.remove(o)
    finish(join(f"Wheel_{i}", parts, c))
    hub = [cyl("drum", (x - s * .02, y, R), .200, .07, "taupe:-1", "X", 24, .008), cyl("face", (x + s * .020, y, R), .115, .02, METAL, "X", 20, .004),
           cyl("nose", (x + s * .045, y, R), .045, .05, "ink", "X", 14, .006)]
    for k in range(6):
        a = 2 * math.pi * k / 6
        hub.append(cyl("bolt", (x + s * .045, y + .078 * math.cos(a), R + .078 * math.sin(a)), .010, .05, METAL, "X", 8))
    finish(join(f"Hub_{i}", hub, c))

# --- anchors ---------------------------------------------------------------------------------------------
for i, x in enumerate((SX, -SX)):
    s = 1 if x > 0 else -1
    empty(f"Seat_{i}", (x, .15 + IY, .67 + IZ))
    empty(f"HandleOut_{i}", (s * (CX + .03), DOOR[1][0] - .16, 1.46))
empty("FuelCap", (1.10, .52, .935))
empty("Exhaust", (-.46, 3.68, .50))
empty("PedalGas", (.28 + PX, -.585 + IY, .53 + IZ))
empty("PedalBrake", (.38 + PX, -.585 + IY, .53 + IZ))
empty("PedalClutch", (.49 + PX, -.585 + IY, .53 + IZ))

for o in bpy.data.objects:
    if o.type == "MESH":
        print(f"  {o.name}: {tris([o])}")
export(os.path.join(ART, "Models", "Truck.fbx"))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, "ArtSource", "Truck.blend"))
p = arg("--preview")
if p:
    hubs = [f"Hub_{i}" for i in range(4)]
    render_preview(p + "_cab", [((SX, -.66, 1.93), (SX, -1.9, 1.60), 20), ((SX, -.80, 1.86), (SX, -1.24, 1.56), 40), ((.50, -.55, 1.95), (.02, -1.45, 1.80), 30), ((.2, -.9, 1.80), (.05, -1.47, 1.68), 50)], (1000, 680), hide=hubs)
    render_preview(p, [((5.6, -7.0, 3.0), (0, -.1, 1.15), 42), ((-5.6, 7.2, 3.6), (0, .3, 1.1), 42), ((SX, -.76, 1.93), (.35, -2.5, 1.62), 17),
                       ((0, 3.2, 2.6), (0, .2, 1.4), 18)], (1000, 680), hide=hubs)
    for i, a in enumerate((60, -60)):
        bpy.data.objects[f"Door_{i}"].rotation_euler[2] = math.radians(a)
    bpy.data.objects["Hatch"].rotation_euler[1] = math.radians(-92)
    bpy.data.objects["Gate"].rotation_euler[0] = math.radians(-172)
    render_preview(p + "_open", [((4.2, -4.0, 2.2), (0, -1.1, 1.4), 40), ((-4.2, 1.6, 1.5), (-.5, .7, .8), 45), ((1.6, 6.8, 2.5), (0, 1.7, 1.2), 38)], (1000, 680), hide=hubs)
