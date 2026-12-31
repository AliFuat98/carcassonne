"""The old painted lorry: bonnet, two-seat cab, wooden bed. Run: blender -b -P ArtSource/truck.py -- [--preview path]

The front points to -Y, the ground is at z = 0. Bed measures are shared with Car.cs (BedMin, BedMax)."""
import os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from lib import *

reset()
PAINT, ROOF, DARKTRIM, METAL, INNER = "rust", "cream", "plum:-1", "stone", "sand"
style(.3, 2.5, .4, rust="paint", cream="paint", plum="rubber", stone="metal", sand="fabric", terra="leather", wine="leather", ink="rubber",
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
shell = bevel(prism("shell", SIDE, -CX, CX, PAINT), .05, 3, 25)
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
for s in (1, -1):
    d = copy(shell, "door")
    boolean(d, prism("dc", inset(DOOR, .004), *sorted((s * .6, s * 1.2)), PAINT + ":-1"), "INTERSECT")
    doors.append(d)
for s in (1, -1):
    boolean(shell, prism("dc", inset(DOOR, -.002), *sorted((s * .6, s * 1.2)), PAINT + ":-2"))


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
             # inside
             box("card", (s * (CX - .070), (y0 + y1) / 2, 1.28), (.016, y1 - y0 - .12, .52), "terra:-1", .006, 1),
             box("arm", (s * (CX - .105), (y0 + y1) / 2 + .06, 1.37), (.07, .34, .05), "plum", .018, 2),
             box("pull", (s * (CX - .090), y0 + .26, 1.47), (.02, .12, .022), METAL, .006, 2),
             tube("crank", [(s * (CX - .085), y0 + .50, 1.23), (s * (CX - .11), y0 + .58, 1.26)], .008, METAL, 6), blob("crank3", (s * (CX - .12), y0 + .58, 1.26), (.016, .016, .016), "ink", 1)]
    for k in range(6):
        a = k * math.pi / 3
        parts.append(blob("petal", (s * (CX + .016), -1.10 + .088 * math.cos(a), 1.20 + .088 * math.sin(a)), (.007, .047, .047), ("rust:1", "cream:2")[k % 2] + "@paint", 2))
    for z in (1.02, 1.72):  # hinges
        parts.append(cyl("hinge", (s * (side_x(z) + .03), y0 + .01, z), .016, .09, METAL, "Z", 8))
    if s:  # mirror on an arm
        parts += [tube("ma", [(s * .90, y0 + .06, 1.66), (s * 1.10, y0 - .02, 1.72), (s * 1.12, y0 - .02, 1.80)], .012, METAL, 6),
                  box("mb", (s * 1.12, y0 - .02, 1.90), (.15, .045, .24), "ink", .02, 2), box("mg", (s * 1.12, y0 + .005, 1.90), (.125, .006, .21), "sage:3", .002, 1)]
    hinge = (s * .86, y0 + .005, 1.30)
    door = join(f"Door_{i}", parts, hinge)
    finish(door)
    g = finish(join(f"DoorGlass_{i}", [quad([(s * side_x(z), y, z) for y, z in inset(WIN, -.012)])], hinge))
    g.parent = door
    g.location = (0, 0, 0)

glass = [quad([(x * (1 - max(0, z - BELT) * .13), -1.785 + (z - BELT - .03) * (.25 / .72) + .01, z) for x, z in inset(WS, -.015)]),
         quad([(x * (1 - max(0, z - BELT) * .13), C1 - .03, z) for x, z in inset(BW, -.015)])]
finish(join("BodyGlass", glass))

# roof: a visor over the windscreen and a board with the lorry's name
add(prism("visor", [(-1.50, 2.36), (-1.80, 2.27), (-1.80, 2.29), (-1.47, 2.40)], -.80, .80, "teal"))
add(box("nameboard", (0, -1.36, 2.61), (1.36, .05, .30), "teal", .012, 1))
add(box("nameline", (0, -1.386, 2.61), (1.30, .012, .24), "teal:-1", .008, 1))
for z in (2.755, 2.465):
    add(box("nameedge", (0, -1.37, z), (1.40, .07, .028), "gold", .008, 1))
add(sign_text("YOLA ÇIK", (0, -1.395, 2.605), .20, "cream:2@paint"))
for x in (-.64, .64):
    add(cyl("marker", (x, -1.40, 2.80), .035, .05, "gold:1", "Y", 12, .01))
    add(tube("stay", [(x * .8, -1.33, 2.70), (x * .8, -1.05, 2.45)], .010, METAL, 6))
add(tube("aerial", [(.72, -1.62, 2.1), (.80, -1.62, 2.75)], .005, METAL, 5))

# --- bonnet, wings, face --------------------------------------------------------------------------
NOSE = -3.22


def section(y, w, z0, z1, crown):
    """Cross section of the bonnet: a soft arch."""
    pts = [(w, z0), (w, z1 - .20)]
    pts += [(w * math.cos(a) ** .6, z1 - .20 + .20 * math.sin(a) ** .8 + crown * math.sin(a) ** 6) for a in np.linspace(.12, math.pi / 2, 8)]
    pts = pts + [(-x, z) for x, z in reversed(pts[:-1])]
    return [(x, y, z) for x, z in pts]


bonnet = loft("bonnet", [section(NOSE, .42, .80, 1.46, .02), section(NOSE + .10, .46, .78, 1.51, .03), section(-2.5, .53, .78, 1.57, .03), section(C0 + .02, .62, .78, 1.61, .03)], PAINT)
add(bonnet)
add(box("ridge", (0, -2.47, 1.604), (.035, 1.24, .035), "gold", .012, 2, rot=(4.0, 0, 0)))
for s in (-1, 1):
    for k in range(5):  # cooling slots
        x = .525 + k * .012
        add(box("louver", (s * (x + .010), -2.72 + k * .15, 1.20), (.022, .035, .26), PAINT + ":-2", .008, 1, rot=(0, 0, s * -5)))
    add(box("latch", (s * .555, -2.12, 1.33), (.05, .05, .09), METAL, .012, 2))
add(box("grillef", (0, NOSE - .015, 1.12), (.74, .07, .66), METAL, .03, 2))
add(box("grille", (0, NOSE - .05, 1.12), (.64, .02, .56), "ink", .01, 1))
for k in range(9):
    add(box("bar", (-.28 + k * .07, NOSE - .066, 1.12), (.022, .024, .54), "cream:1@paint", .006, 1))
add(cyl("badge", (0, NOSE - .085, 1.42), .058, .025, "gold", "Y", 18, .008))

ARCH = R + .13
for s in (-1, 1):
    # wing over the front wheel: a rounded strip along the arch
    rings = []
    for a in np.linspace(math.radians(8), math.radians(168), 15):
        y, z = FRONT - ARCH * math.cos(a) * 1.04, R + .02 + ARCH * math.sin(a)
        ny, nz = -math.cos(a), math.sin(a)
        rings.append([(s * x, y + ny * h, z + nz * h) for x, h in ((.50, .0), (.50, .045), (.88, .05), (1.02, .035), (1.055, -.02), (1.055, -.05), (1.02, -.02), (.88, .0))])
    add(loft("wing", rings, "teal"))
    add(prism("inner", [(FRONT + .54 * math.cos(a), max(.62, R + .54 * math.sin(a))) for a in np.linspace(0, math.pi, 14)], *sorted((s * .50, s * .52)), "plum"))
    # headlamps on the wings
    add(cyl("lampb", (s * .70, -3.10, 1.13), .125, .20, "teal", "Y", 24, .03, r2=.09))
    add(cyl("lampr", (s * .70, -3.205, 1.13), .135, .035, METAL, "Y", 24, .010))
    add(cyl("lamp", (s * .70, -3.222, 1.13), .112, .03, "!Glow", "Y", 24, .010))
    add(cyl("ind", (s * .97, -2.96, .93), .045, .06, "gold:1", "Y", 14, .012))
    # running board
    add(box("step", (s * .90, -1.10, .55), (.34, 1.42, .05), "ink", .012, 1))
    add(box("steplip", (s * 1.068, -1.10, .55), (.014, 1.42, .062), METAL, .004, 1))
    add(prism("stepf", [(-1.80, .55), (-1.90, .72), (-1.92, .70), (-1.84, .52)], *sorted((s * .72, s * 1.05)), "teal"))
    for y in (-1.6, -.6):
        add(box("hang", (s * .70, y, .68), (.06, .05, .26), "ink"))
    # wipers
    add(tube("wiper", [(s * .20 - .08, -1.80, BELT + .02), (s * .20 + .10, -1.775, BELT + .10), (s * .20 + .30, -1.75, BELT + .13)], .008, "ink", 5))
add(box("bumper", (0, -3.42, .66), (1.96, .10, .20), METAL, .04, 2))
add(box("bumper2", (0, -3.475, .66), (1.80, .02, .06), PAINT, .008, 1))
for x in (-.42, .42):
    add(box("horn", (x, -3.30, .68), (.10, .22, .12), "ink"))
    add(box("guard", (x, -3.48, .72), (.07, .05, .30), METAL, .02, 2))
add(box("plateF", (0, -3.492, .66), (.46, .012, .11), "cream:2@paint", .004, 1))

# --- frame ------------------------------------------------------------------------------------------
for s in (-1, 1):
    add(box("rail", (s * .40, .17, .74), (.09, 6.9, .16), "ink", .012, 1))
    add(box("leafR", (s * .58, REAR, .56), (.08, 1.15, .05), "ink", .01, 1))
    add(box("leafR2", (s * .58, REAR, .52), (.08, .75, .05), "ink", .01, 1))
    add(box("leafF", (s * .56, FRONT, .56), (.07, 1.0, .07), "ink", .01, 1))
for y in (-2.9, -1.2, .1, 1.3, 2.6, 3.5):
    add(box("cross", (0, y, .74), (.80, .08, .12), "ink", .01, 1))
for y in (FRONT, REAR):
    add(cyl("axle", (0, y, R), .06, 1.5, "ink", "X", 12))
add(blob("diff", (0, REAR, R), (.20, .19, .19), "ink", 3))
add(tube("shaft", [(0, -1.5, .66), (0, REAR - .15, .46)], .04, "taupe:-1", 10))
add(box("sump", (0, -2.3, .66), (.50, .9, .30), "ink", .04, 2))
# fuel tank on the left, behind the cab
add(box("tank", (.80, .52, .72), (.46, .92, .44), "olive:-1", .07, 3))
for y in (.22, .82):
    add(box("tankstrap", (.80, y, .72), (.474, .05, .454), METAL, .07, 3))
add(tube("filler", [(.94, .52, .88), (1.075, .52, .93)], .045, METAL, 12))
add(cyl("cap", (1.09, .52, .935), .058, .035, "gold", "X", 16, .008, rot=(0, -20, 0)))
# exhaust
add(tube("exhaust", [(-.30, -1.7, .60), (-.30, 2.6, .56), (-.42, 3.3, .52), (-.46, 3.66, .50)], .035, "taupe:-1", 10))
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
    add(cyl("tl", (s * .90, 3.605, .82), .055, .03, "!Tail", "Y", 18, .008))
    add(cyl("tl2", (s * .75, 3.605, .82), .045, .03, "gold:1", "Y", 18, .008))
add(box("hitch", (0, 3.60, .74), (1.7, .06, .14), "ink", .01, 1))
add(box("plateR", (0, 3.64, .74), (.46, .012, .11), "cream:2@paint", .004, 1))
for s in (-1, 1):  # a step to climb on
    add(tube("ladder", [(s * .26, 3.60, .72), (s * .26, 3.72, .46)], .016, METAL, 6))
add(box("rung", (0, 3.72, .46), (.60, .09, .035), METAL, .01, 1))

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
    ia(cyl("knob", (x, -.412, .82), .014, .03, METAL, "Y", 10))
SX = .43                                    # seats and wheel sit this far from the middle
ia(box("binn", (SX, -.475, 1.0), (.38, .13, .16), "plum:-1", .03, 2))
DIAL = Vector((SX, -.408, 1.005))
ia(cyl("dialr", DIAL + Vector((0, -.004, 0)), .066, .012, METAL, "Y", 24))
ia(cyl("dial", DIAL, .058, .012, "cream:1@ceramic", "Y", 24))
for k in range(9):
    a = math.radians(225 - k * 33.75)
    ia(box("tick", DIAL + Vector((-math.cos(a) * .047, .007, math.sin(a) * .047)), (.012, .003, .004), "ink", rot=(0, math.degrees(a), 0)))
for s in (-1, 1):
    ia(cyl("dial2", DIAL + Vector((s * .118, 0, -.01)), .035, .012, "cream:1@ceramic", "Y", 18))
    ia(box("nd2", DIAL + Vector((s * .118, .008, -.002)), (.004, .003, .026), "rust", rot=(0, s * 30, 0)))


def seat(x, y, w):
    parts = [box("cush", (x, y, .535), (w, .48, .17), "terra", .05, 3, rot=(-4, 0, 0)),
             box("cushm", (x, y - .01, .618), (w * .70, .36, .03), "terra:2", .014, 2, rot=(-4, 0, 0)),
             box("back", (x, y + .265, .87), (w, .13, .60), "terra", .05, 3, rot=(-10, 0, 0)),
             box("backm", (x, y + .198, .88), (w * .70, .03, .42), "terra:2", .014, 2, rot=(-10, 0, 0))]
    return [place(p, (0, 0, -.03)) for p in parts]


for x in (SX, -SX):
    for p in seat(x, .04, .56):
        ia(p)
    ia(box("seatbox", (x, .06, .44), (.50, .40, .08), "ink"))
PX = SX - .38
for x, w in ((.28, .06), (.38, .06), (.49, .05)):
    ia(box("pedal", (x + PX, -.60, .55), (w, .02, .09), METAL, .006, 1, rot=(28, 0, 0)))
    ia(tube("ps", [(x + PX, -.61, .57), (x + PX, -.72, .74)], .009, "ink", 6))
ia(tube("gear", [(0, -.18, .51), (0, -.16, .66), (.01, -.10, .82)], [.013, .011, .010], METAL, 8))
ia(blob("gknob", (.01, -.098, .84), (.032, .032, .034), "wine:1", 2))
ia(cyl("gboot", (0, -.18, .56), .065, .07, "ink", "Z", 12, 0, .02))
SW = Vector((SX, -.235, .985))
AX = Vector((0, math.cos(math.radians(30)), math.sin(math.radians(30))))
ia(tube("column", [SW - AX * .02, SW - AX * .36], .028, "ink", 10))
KEY = SW - AX * .13 + Vector((-.030, 0, 0))  # ignition lock on the right of the column
ia(cyl("lock", KEY, .015, .034, METAL, "X", 14, .002))
MOVE = Vector((0, IY, IZ))
for o in inside:
    place(o, MOVE)
    add(o)
DIAL, SW, KEY = DIAL + MOVE, SW + MOVE, KEY + MOVE
add(box("mirror", (0, -1.36, 2.24), (.30, .035, .09), "ink", .012, 2))
add(box("mirrorg", (0, -1.341, 2.24), (.27, .004, .07), "sage:3"))
add(tube("mirrs", [(0, -1.37, 2.28), (0, -1.40, 2.40)], .008, "ink", 6))
for s in (-1, 1):
    add(box("sunv", (s * .42, -1.33, 2.33), (.44, .17, .018), "cream:-1", .006, 1, rot=(-10, 0, 0)))
for k, key in enumerate(("rust:1", "gold:1", "teal:1", "cream:2", "rust:1", "gold:1", "teal:1")):  # beads along the windscreen
    x = -.66 + k * .22
    add(tube("thread", [(x, -1.44, 2.36), (x, -1.44, 2.29)], .003, "ink", 5))
    add(blob("bead", (x, -1.44, 2.275), (.018, .018, .020), key + "@paint", 1))
finish(join("Body", body))

k = KEY + Vector((-.017, 0, 0))
finish(join("Key", [box("blade", k + Vector((-.010, 0, 0)), (.022, .003, .010), METAL),
                    cyl("bow", k + Vector((-.033, 0, 0)), .015, .005, "gold", "Y", 16)], k))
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
        ps.append(blob("petal", c, size, key, 1))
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
gate.append(sign_text("YOLUN", (.45, GY + .036, BED + H / 2), .20, "cream:2@paint", True))
gate.append(sign_text("AÇIK", (-.45, GY + .036, BED + H / 2), .20, "cream:2@paint", True))
for s in (-1, 1):
    gate.append(cyl("bolt", (s * .985, GY, BOARD - .08), .018, .09, METAL, "X", 10))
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

for o in bpy.data.objects:
    if o.type == "MESH":
        print(f"  {o.name}: {tris([o])}")
export(os.path.join(ART, "Models", "Truck.fbx"))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(ROOT, "ArtSource", "Truck.blend"))
p = arg("--preview")
if p:
    hubs = [f"Hub_{i}" for i in range(4)]
    render_preview(p, [((5.6, -7.0, 3.0), (0, -.1, 1.15), 42), ((-5.6, 7.2, 3.6), (0, .3, 1.1), 42), ((SX, -.76, 1.93), (.35, -2.5, 1.62), 17),
                       ((0, 3.2, 2.6), (0, .2, 1.4), 18)], (1000, 680), hide=hubs)
    for i, a in enumerate((60, -60)):
        bpy.data.objects[f"Door_{i}"].rotation_euler[2] = math.radians(a)
    bpy.data.objects["Hatch"].rotation_euler[1] = math.radians(-92)
    bpy.data.objects["Gate"].rotation_euler[0] = math.radians(-172)
    render_preview(p + "_open", [((4.2, -4.0, 2.2), (0, -1.1, 1.4), 40), ((-4.2, 1.6, 1.5), (-.5, .7, .8), 45), ((1.6, 6.8, 2.5), (0, 1.7, 1.2), 38)], (1000, 680), hide=hubs)
