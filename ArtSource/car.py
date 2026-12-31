"""Four-door wagon. Run: blender -b -P ArtSource/car.py -- [--preview path]"""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
PAINT, ROOF, DARKTRIM, METAL, INNER = "rust", "cream", "plum:-1", "stone", "sand"
style(.25, 1.85, .32, rust="paint", cream="paint", plum="rubber", stone="metal", sand="fabric", terra="leather", wine="leather", ink="rubber",
      gold="metal", taupe="metal", sage="ceramic", teal="fabric", ochre="leather", olive="paint")

# A person sits upright here: eyes about 30 cm under the ceiling, the door pillar behind the shoulder.
TOP = 1.74
# --- shell ---------------------------------------------------------------------
lower = prism("lower", [(-2.02, .40), (-2.10, .55), (-2.09, .86), (-1.97, .95), (-.80, 1.02),
                        (2.02, 1.02), (2.08, .95), (2.10, .55), (2.04, .40)], -.84, .84, PAINT)
bevel(lower, .06, 3, 25)


def frustum(name, y0, y1, x0, z0, Y0, Y1, X1, z1, key):
    a = [(-x0, y0, z0), (x0, y0, z0), (x0, y1, z0), (-x0, y1, z0)]
    b = [(-X1, Y0, z1), (X1, Y0, z1), (X1, Y1, z1), (-X1, Y1, z1)]
    return loft(name, [a, b], key)


green = bevel(frustum("green", -.82, 2.04, .80, .95, -.293, 1.908, .668, TOP, ROOF), .07, 3)
cavity = box("cavity", (0, .625, .735), (1.52, 2.73, .63), INNER)
boolean(cavity, frustum("cavtop", -.77, 1.98, .745, 1.0, -.244, 1.835, .611, 1.66, "cream:1"), "UNION")
for s in (-1, 1):
    boolean(cavity, cyl("well", (s * .80, 1.25, .34), .47, .56, "plum", "X", 24))
shell = lower
boolean(shell, green, "UNION")
boolean(shell, cavity)
for y in (-1.30, 1.25):
    for s in (-1, 1):
        boolean(shell, cyl("arch", (s * .84, y, .36), .42, .56, DARKTRIM, "X", 28))

SPLIT = .44  # front and rear door meet here, in the middle of the pillar
FW = [(-.60, 1.045), (SPLIT - .07, 1.045), (SPLIT - .07, 1.575), (-.232, 1.575)]
RW = [(SPLIT + .07, 1.045), (1.035, 1.045), (1.035, 1.575), (SPLIT + .07, 1.575)]
QW = [(1.145, 1.045), (1.86, 1.045), (1.793, 1.575), (1.145, 1.575)]
WS = [(-.69, 1.05), (.69, 1.05), (.58, 1.585), (-.58, 1.585)]
BW = [(-.60, 1.07), (.60, 1.07), (.53, 1.545), (-.53, 1.545)]
GATE = [(-.585, .60), (.585, .60), (.585, .95), (.665, 1.03), (.585, 1.615), (-.585, 1.615), (-.665, 1.03), (-.585, .95)]
for poly in (FW, RW, QW):
    for s in (-1, 1):
        boolean(shell, prism("win", poly, *sorted((s * .45, s * 1.2)), DARKTRIM))
boolean(shell, prism("ws", WS, -1.3, -.2, DARKTRIM, "Y"))
boolean(shell, prism("bw", BW, 1.75, 2.4, DARKTRIM, "Y"))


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


FD = [(-.70, .44), (SPLIT, .44), (SPLIT, 1.64), (-.288, 1.64), (-.70, 1.03)]
RD = [(SPLIT, .44), (1.07, .44), (1.07, 1.64), (SPLIT, 1.64)]


def door_cut(poly, s, d, key):
    """The door's share of the car. The wheel housing behind the rear door's skin stays on the body."""
    c = prism("dc", inset(poly, d), *sorted((s * .5, s * 1.2)), key)
    if poly is RD:
        boolean(c, cyl("housing", (s * .557, 1.25, .34), .4705, .40, "plum", "X", 24))
    return c


doors = []
for i, (poly, s) in enumerate([(FD, 1), (FD, -1), (RD, 1), (RD, -1)]):
    d = copy(shell, f"door{i}")
    boolean(d, door_cut(poly, s, .003, PAINT + ":-1"), "INTERSECT")
    doors.append(d)
gate = copy(shell, "gate")
boolean(gate, prism("gc", inset(GATE, .004), 1.78, 2.4, PAINT + ":-1", "Y"), "INTERSECT")
for poly in (FD, RD):
    for s in (-1, 1):
        boolean(shell, door_cut(poly, s, -.002, PAINT + ":-2"))
boolean(shell, prism("gc", inset(GATE, -.002), 1.78, 2.4, PAINT + ":-2", "Y"))

# cut faces above the belt line belong to the cream roof section
for o in [shell, gate] + doors:
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, 1.021), plane_no=(0, 0, 1))
    roof = slot(o, ROOF + ":-1")
    cut = [i for i, m in enumerate(o.data.materials) if m.name.startswith(PAINT + ":-")]
    for f in bm.faces:
        if f.material_index in cut and f.calc_center_median().z > 1.021:
            f.material_index = roof
    bm.to_mesh(o.data)
    bm.free()

body = [shell]
add = body.append


def glass_x(z):
    return .772 - (z - .98) * .1765


def quad(name, pts):
    bm = bmesh.new()
    bm.faces.new([bm.verts.new(p) for p in pts])
    ob = link(name, bm, "!Glass")
    return ob


def flare(s, y, a0=4, a1=176):
    return [(s * .845, y + .435 * math.cos(a), .36 + .435 * math.sin(a)) for a in np.linspace(math.radians(a0), math.radians(a1), round((a1 - a0) / 9) + 1)]


DOOR_END = math.degrees(math.acos((1.07 - 1.25) / .435))  # where the rear door's edge crosses the arch


# --- doors: trim, glass, hardware ----------------------------------------------
for i, (win, s) in enumerate([(FW, 1), (FW, -1), (RW, 1), (RW, -1)]):
    front = i < 2
    y0, y1 = (-.70, SPLIT) if front else (SPLIT, 1.07)
    parts = [doors[i],
             box("belt", (s * .846, (y0 + y1) / 2, .985), (.02, y1 - y0 - .02, .022), METAL),
             box("rub", (s * .848, (y0 + y1) / 2 - (0 if front else .10), .67), (.03, y1 - y0 - (.03 if front else .24), .05), DARKTRIM, .008, 1),
             box("handle", (s * .868, y1 - .13, .90), (.022, .15, .03), METAL, .008, 2),
             box("hb1", (s * .85, y1 - .19, .90), (.03, .02, .024), METAL),
             box("hb2", (s * .85, y1 - .07, .90), (.03, .02, .024), METAL),
             # inside: card, armrest, pull, window crank
             box("card", (s * .752, (y0 + y1) / 2 - (0 if front else .09), .74), (.014, y1 - y0 - (.12 if front else .30), .40), "terra:-1", .006, 1),
             box("arm", (s * .72, (y0 + y1) / 2 + (.06 if front else -.06), .80), (.07, .34, .05), "plum", .018, 2),
             box("pull", (s * .735, y0 + (.22 if front else .16), .90), (.02, .11, .022), METAL, .006, 2),
             cyl("crank", (s * .735, y0 + .24, .66), .022, .03, METAL, "X", 10),
             tube("crank2", [(s * .722, y0 + .24, .66), (s * .715, y0 + .32, .69)], .008, METAL, 6),
             blob("crank3", (s * .705, y0 + .32, .69), (.016, .016, .016), "ink", 1)]
    if not front:  # the part of the wheel arch that opens with the door
        parts.append(tube("flare", flare(s, 1.25, DOOR_END + .6), .034, DARKTRIM, 8))
    if front:
        parts += [tube("ma", [(s * .82, -.58, 1.03), (s * .91, -.60, 1.08)], .014, DARKTRIM, 6),
                  box("mb", (s * .955, -.60, 1.11), (.17, .07, .12), PAINT, .025, 2),
                  box("mg", (s * .955, -.562, 1.11), (.14, .006, .09), "sage:3", .002, 1)]
    hinge = (s * .80, y0 + .005, .70)
    door = join(f"Door_{i}", parts, hinge)
    finish(door)
    g = join(f"DoorGlass_{i}", [quad("g", [(s * glass_x(z), y, z) for y, z in inset(win, -.012)])], hinge)
    finish(g)
    g.parent = door
    g.location = (0, 0, 0)

glass = [quad("g", [(s * glass_x(z), y, z) for y, z in inset(QW, -.012)]) for s in (-1, 1)]
glass.append(quad("g", [(x, -.79 + (z - .98) * .69, z) for x, z in inset(WS, -.015)]))
finish(join("BodyGlass", glass))

# --- tailgate, hinged at the roof ------------------------------------------------
HINGE = (0, 1.905, 1.63)
g = [gate, box("plateR", (0, 2.092, .78), (.42, .02, .11), "cream:2", .004, 1), box("tailhandle", (0, 2.10, .90), (.26, .03, .035), METAL, .01, 2),
     box("card", (0, 1.984, .80), (1.06, .014, .28), "terra:-1", .006, 1), box("pull", (0, 1.972, .70), (.16, .02, .024), METAL, .006, 2),
     box("belt", (0, 2.052, .985), (1.18, .02, .022), METAL)]
g = finish(join("Tailgate", g, HINGE))
o = finish(join("TailgateGlass", [quad("g", [(x, 2.0 - (z - .98) * .17, z) for x, z in inset(BW, -.015)])], HINGE))
o.parent = g
o.location = (0, 0, 0)
empty("TailgateHandle", (0, 2.12, .86))

# --- exterior trim -------------------------------------------------------------------
for y, d in ((-2.13, -1), (2.13, 1)):
    add(box("bump", (0, y, .50), (1.70, .13, .15), METAL, .035, 2))
    add(box("bumpr", (0, y + d * .068, .50), (1.50, .02, .045), DARKTRIM, .008, 1))
add(box("grille", (0, -2.095, .745), (1.46, .05, .25), "ink", .015, 2))
for k in range(5):
    add(box("slat", (0, -2.122, .66 + k * .042), (.86, .012, .014), METAL))
add(box("badge", (0, -2.13, .745), (.10, .014, .07), "gold", .01, 2))
for s in (-1, 1):
    add(cyl("hr", (s * .59, -2.115, .745), .118, .05, METAL, "Y", 24, .01))
    add(cyl("hl", (s * .59, -2.135, .745), .098, .04, "!Glow", "Y", 24, .012))
    add(box("ind", (s * .59, -2.10, .595), (.20, .03, .04), "gold:1", .008, 1))
    add(box("tl", (s * .69, 2.085, .80), (.17, .05, .24), "!Tail", .015, 2))
    add(box("tl2", (s * .69, 2.092, .66), (.17, .05, .05), "gold:1", .01, 1))
    # belt line and rub strips on the fixed panels
    add(box("belt", (s * .846, 1.545, .985), (.02, .93, .022), METAL))
    add(box("rub", (s * .848, 1.87, .67), (.03, .36, .05), DARKTRIM, .008, 1))
    add(box("rubf", (s * .848, -.80, .67), (.03, .16, .05), DARKTRIM, .008, 1))
    add(box("rubg", (s * .848, -1.89, .67), (.03, .28, .05), DARKTRIM, .008, 1))
    add(box("sill", (s * .82, -.02, .405), (.08, 1.70, .07), DARKTRIM, .015, 1))
    for y in (-1.30, 1.25):
        add(tube("flare", flare(s, y, a1=176 if y < 0 else DOOR_END - .3), .034, DARKTRIM, 8))
    # closes the rear wheel housing toward the cabin
    add(prism("housing", [(1.25 + .465 * math.cos(a), max(.41, .34 + .465 * math.sin(a))) for a in np.linspace(math.radians(9), math.radians(171), 24)], *sorted((s * .52, s * .55)), "plum"))
add(box("plateF", (0, -2.205, .50), (.42, .012, .10), "cream:2", .004, 1))

add(cyl("exh", (.45, 2.12, .37), .032, .28, "taupe:-1", "Y", 12))
for x in (-.42, .42):
    add(box("hood", (x, -1.40, .988), (.018, 1.0, .012), PAINT + ":-1", rot=(3.4, 0, 0)))
for x in (-.38, .20):
    add(tube("wiper", [(x, -.84, 1.03), (x + .10, -.755, 1.09), (x + .34, -.735, 1.10)], .008, "ink", 5))
add(box("under", (0, 0, .375), (1.10, 3.7, .08), "ink", .02, 1))
for y in (-1.30, 1.25):
    add(cyl("axle", (0, y, .34), .04, 1.30, "ink", "X", 10))

# fuel flap on the left
add(box("flap", (.849, 1.86, .83), (.014, .17, .15), PAINT + ":-1", .012, 2))
add(cyl("flapk", (.858, 1.80, .83), .014, .012, METAL, "X", 12))

# roof rack and luggage: this car is on a trip
rack = len(body)
for s in (-1, 1):
    add(tube("rail", [(s * .56, -.02, 1.76), (s * .56, 1.70, 1.76)], .017, METAL, 8))
    for y in (.06, .85, 1.62):
        add(tube("post", [(s * .60, y, 1.655), (s * .56, y, 1.76)], .014, METAL, 6))
for y in (.06, .46, .85, 1.24, 1.62):
    add(tube("bar", [(-.56, y, 1.745), (.56, y, 1.745)], .013, METAL, 6))
add(box("case1", (-.20, .45, 1.86), (.62, .46, .20), "wine", .035, 2))
add(box("case2", (.36, .40, 1.83), (.34, .52, .15), "ochre", .03, 2))
for y in (.32, .58):
    add(box("strap", (-.20, y, 1.862), (.632, .035, .208), "sand", .036, 2))
add(box("chand", (-.20, .212, 1.87), (.14, .03, .03), "gold", .01, 1))
add(cyl("roll", (0, 1.02, 1.85), .105, .88, "teal", "X", 18, .02))
for x in (-.25, .25):
    add(cyl("rs", (x, 1.02, 1.85), .109, .035, "gold", "X", 18))
add(box("crate", (.02, 1.42, 1.86), (.70, .34, .20), "olive", .02, 1))
add(box("crateb", (.02, 1.42, 1.945), (.72, .36, .035), "olive:-1", .01, 1))

for o in body[rack:]:
    place(o, (0, 0, TOP - 1.67))

# rubber seals close the door gaps from inside
def inner_x(z):
    return .757 if z < 1.0 else .745 - (z - 1.0) * .2034


for poly in (FD, RD):
    ring_ = []
    for a, b in zip(poly, poly[1:] + poly[:1]):
        for t in np.linspace(0, 1, 7)[:-1]:
            ring_.append((a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t))
    for s in (-1, 1):
        # stay clear of the rear wheel well, which already covers that corner
        run = [(s * (inner_x(z) - .001), y, z) for y, z in ring_ + ring_[:1]]
        add(tube("seal", run, .011, "plum", 6))

# --- interior ----------------------------------------------------------------------------
add(box("floor", (0, .30, .428), (1.46, 2.0, .02), "plum"))
# luggage space: a carpet between two shelves that cover the wheel housings
add(box("trunkfloor", (0, 1.57, .50), (1.02, .82, .14), "plum"))
for y in (1.30, 1.48, 1.66, 1.84):
    add(box("slat", (0, y, .571), (.96, .030, .008), "plum:1", .003, 1))
for s in (-1, 1):
    add(box("shelf", (s * .625, 1.57, .63), (.245, .80, .40), "plum:-1", .01, 1))
    add(box("shelftop", (s * .625, 1.57, .832), (.235, .78, .008), "plum:1", .003, 1))
    add(box("shelflip", (s * .506, 1.57, .842), (.014, .80, .030), METAL, .004, 1))
add(box("tunnel", (0, .02, .47), (.17, 1.30, .11), "plum:-1", .03, 2))
dash = prism("dash", [(-.76, .68), (-.50, .72), (-.43, .79), (-.43, .93), (-.50, 1.02), (-.78, 1.035)], -.735, .735, "wine")
add(bevel(dash, .018, 2, 20))
add(box("dashstrip", (-.14, -.428, .875), (.62, .012, .05), "gold", .005, 1))
add(box("glove", (-.38, -.426, .82), (.40, .012, .03), "wine:-1", .004, 1))
add(box("radio", (0, -.424, .82), (.22, .03, .08), "ink", .008, 1))
for x in (-.08, .08):
    add(cyl("knob", (x, -.402, .82), .014, .03, METAL, "Y", 10))
for x in (-.62, .62):
    add(cyl("vent", (x, -.428, .90), .04, .02, "ink", "Y", 14))
add(box("binn", (.38, -.475, 1.0), (.38, .13, .16), "plum:-1", .03, 2))
DIAL = Vector((.38, -.408, 1.005))
add(cyl("dialr", DIAL + Vector((0, -.004, 0)), .066, .012, METAL, "Y", 24))
add(cyl("dial", DIAL, .058, .012, "cream:1@ceramic", "Y", 24))
for k in range(9):
    a = math.radians(225 - k * 33.75)
    add(box("tick", DIAL + Vector((-math.cos(a) * .047, .007, math.sin(a) * .047)), (.012, .003, .004), "ink", rot=(0, math.degrees(a), 0)))
for s in (-1, 1):
    add(cyl("dial2", DIAL + Vector((s * .118, 0, -.01)), .035, .012, "cream:1@ceramic", "Y", 18))
    add(box("nd2", DIAL + Vector((s * .118, .008, -.002)), (.004, .003, .026), "rust", rot=(0, s * 30, 0)))


def seat(x, y, w=.48):
    parts = [box("cush", (x, y, .535), (w, .48, .17), "terra", .05, 3, rot=(-4, 0, 0)),
            box("cushm", (x, y - .01, .618), (w * .55, .36, .03), "terra:2", .014, 2, rot=(-4, 0, 0)),
            box("back", (x, y + .265, .87), (w, .13, .60), "terra", .05, 3, rot=(-13, 0, 0)),
            box("backm", (x, y + .198, .88), (w * .55, .03, .42), "terra:2", .014, 2, rot=(-13, 0, 0)),
            box("head", (x, y + .365, 1.25), (w * .55, .10, .17), "terra", .04, 3, rot=(-13, 0, 0)),
            tube("hp", [(x - .06, y + .335, 1.13), (x - .06, y + .36, 1.20)], .008, METAL, 6),
            tube("hp", [(x + .06, y + .335, 1.13), (x + .06, y + .36, 1.20)], .008, METAL, 6)]
    return [place(p, (0, 0, -.03)) for p in parts]


SEATS = [(.38, .04), (-.38, .04), (.29, .77), (-.29, .77)]  # the rear ones fit between the wheel housings
for x, y in SEATS:
    for p in seat(x, y, .48 if y < .5 else .44):
        add(p)
add(box("bench", (0, .79, .49), (.16, .44, .12), "terra:-1", .03, 2))

for x, w in ((.28, .06), (.38, .06), (.49, .05)):
    add(box("pedal", (x, -.60, .55), (w, .02, .09), METAL, .006, 1, rot=(28, 0, 0)))
    add(tube("ps", [(x, -.61, .57), (x, -.72, .74)], .009, "ink", 6))
add(tube("gear", [(0, -.18, .51), (0, -.16, .62), (.01, -.13, .74)], [.011, .009, .009], METAL, 8))
add(blob("gknob", (.01, -.128, .755), (.026, .026, .028), "wine:1", 2))
add(cyl("gboot", (0, -.18, .54), .055, .06, "ink", "Z", 12, 0, .02))
add(tube("hbrake", [(.03, .24, .53), (.03, .06, .60)], [.012, .015], METAL, 8))
add(box("mirror", (0, -.33, 1.555), (.24, .035, .07), "ink", .012, 2))
add(box("mirrorg", (0, -.311, 1.555), (.21, .004, .05), "sage:3"))
add(tube("mirrs", [(0, -.33, 1.585), (0, -.34, 1.645)], .008, "ink", 6))
for s in (-1, 1):
    add(box("visor", (s * .36, -.19, 1.635), (.36, .15, .018), "cream:-1", .006, 1, rot=(-8, 0, 0)))

SW = Vector((.38, -.235, .985))
AX = Vector((0, math.cos(math.radians(30)), math.sin(math.radians(30))))
add(tube("column", [SW - AX * .02, SW - AX * .32], .028, "ink", 10))
KEY = SW - AX * .13 + Vector((-.030, 0, 0))  # ignition lock on the right of the column
add(cyl("lock", KEY, .015, .034, METAL, "X", 14, .002))
add(tube("exhaust", [(-.48, 1.55, .30), (-.48, 1.98, .30), (-.48, 2.12, .285)], .026, "taupe:-1", 10))
add(tube("exhausti", [(-.48, 2.10, .2862), (-.48, 2.123, .2846)], .020, "ink", 10))
finish(join("Body", body))

# the key turns about the lock, bow in brass so the driver finds it
k = KEY + Vector((-.017, 0, 0))
finish(join("Key", [box("blade", k + Vector((-.010, 0, 0)), (.022, .003, .010), METAL),
                    cyl("bow", k + Vector((-.033, 0, 0)), .015, .005, "gold", "Y", 16)], k))

# steering wheel: built flat, then tilted toward the driver
rim = revolve("rim", [(.013 * math.cos(a), .178 + .013 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 9)[:-1]], "ink", 36, "Z")
sw = [rim, cyl("hub", (0, 0, .005), .042, .035, "wine", "Z", 20, .008), cyl("horn", (0, 0, .024), .022, .008, "gold", "Z", 16)]
for a in (0, 180, 90):
    r = math.radians(a)
    sw.append(tube("spoke", [(.035 * math.cos(r), .035 * math.sin(r), 0), (.172 * math.cos(r), .172 * math.sin(r), 0)], .010, METAL, 6))
for o in sw:
    place(o, rot=(-60, 0, 0))
    place(o, SW)
finish(join("SteeringWheel", sw, SW))
empty("SteeringAxis", SW + AX * .1)

nd = [box("n", DIAL + Vector((0, .010, .017)), (.005, .003, .052), "rust"), cyl("nh", DIAL + Vector((0, .010, 0)), .008, .005, "ink", "Y", 10)]
finish(join("Needle", nd, DIAL))

# --- wheels ----------------------------------------------------------------------------------
for i, (x, y) in enumerate([(.74, -1.30), (-.74, -1.30), (.74, 1.25), (-.74, 1.25)]):
    s = 1 if x > 0 else -1
    c = (x, y, .34)
    finish(join(f"Wheel_{i}", wheel(s, c), c))
    # what is left when the wheel comes off
    hub = [cyl("drum", (x - s * .015, y, .34), .150, .05, "taupe:-1", "X", 24, .008), cyl("face", (x + s * .014, y, .34), .085, .016, METAL, "X", 20, .004),
           cyl("nose", (x + s * .035, y, .34), .034, .04, "ink", "X", 14, .006)]
    for k in range(5):
        a = 2 * math.pi * k / 5
        hub.append(cyl("bolt", (x + s * .035, y + .058 * math.cos(a), .34 + .058 * math.sin(a)), .008, .04, METAL, "X", 8))
    finish(join(f"Hub_{i}", hub, c))

# --- anchors ---------------------------------------------------------------------------------
for i, (x, y) in enumerate(SEATS):
    empty(f"Seat_{i}", (x, y + .11, .67))
    s = 1 if x > 0 else -1
    empty(f"HandleOut_{i}", (s * .87, (SPLIT if i < 2 else 1.07) - .13, .90))
empty("FuelCap", (.86, 1.86, .83))
empty("Exhaust", (-.48, 2.15, .285))
empty("PedalGas", (.28, -.585, .53))
empty("PedalBrake", (.38, -.585, .53))

for o in bpy.data.objects:
    if o.type == "MESH":
        print(f"  {o.name}: {tris([o])}")
export(os.path.join(ART, "Models", "Car.fbx"))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, "ArtSource", "Car.blend"))
p = arg("--preview")
if p:
    hubs = [f"Hub_{i}" for i in range(4)]
    render_preview(p, [((3.6, -4.2, 2.3), (0, -.1, .8), 42), ((-3.8, 3.9, 2.2), (0, .1, .8), 42),
                       ((.38, .08, 1.37), (.30, -1.2, 1.02), 17), ((.46, .19, 1.355), (2, .19, 1.2), 17), ((.38, .08, 1.355), (1, -.5, 1.2), 17)], hide=hubs)
    for i, a in enumerate((62, -62, 62, -62)):
        bpy.data.objects[f"Door_{i}"].rotation_euler[2] = math.radians(a)
    bpy.data.objects["Tailgate"].rotation_euler[0] = math.radians(100)
    render_preview(p + "_open", [((4.0, -1.2, 2.0), (0, .2, .8), 40), ((2.6, 2.2, .75), (.8, .8, .7), 40), ((.5, 4.2, 1.9), (0, 1.7, .8), 38)], hide=hubs)
    render_preview(p + "_hub", [((2.6, -2.4, .8), (.7, -1.3, .35), 60)], hide=["Wheel_0"])
