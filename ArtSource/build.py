"""Parts that several settlements share: roofs, windows, doors, the shopkeeper's stall, signs, small things.

A Site collects them: site.add for what people bump into, site.trim for the fine rest that is left out from far away."""
import os, random

from lib import *

STONES = ("stone:1", "stone", "taupe:1", "stone", "stone:1", "taupe:2")
ROOF = ("rust", "rust:1", "rust", "rust:-1")



def toned(key, by):
    """The same colour and surface, a step lighter or darker."""
    name, _, surface = key.partition("@")
    name, _, tone = name.partition(":")
    return f"{name}:{int(tone or 0) + by}" + ("@" + surface if surface else "")


class Site:
    def __init__(self, seed):
        self.solid, self.detail, self.rng = [], [], random.Random(seed)

    def add(self, *obs):
        self.solid.extend(obs)

    def trim(self, *obs):
        self.detail.extend(obs)

    def turned(self, at, angle, make, *args, **more):
        """Runs make(...) and moves everything it built: made for a front that looks toward -Y, it can face anywhere."""
        a, b = len(self.solid), len(self.detail)
        make(*args, **more)
        for o in self.solid[a:] + self.detail[b:]:
            place(o, at, (0, 0, angle))

    # --- roofs --------------------------------------------------------------------------------------
    def tiles(self, x0, x1, y0, z0, y1, z1, name="roof", wide=.235, long=.40, keys=ROOF):
        """One slope of a tiled roof from the eaves (y0, z0) to the ridge (y1, z1)."""
        d = Vector((0, y1 - y0, z1 - z0))
        n = Vector((0, -d.z, d.y)).normalized() * (1 if y1 > y0 else -1)
        a, b = Vector((0, y0, z0)), Vector((0, y1, z1))
        self.add(prism(name, [tuple((p + n * h).yz) for p, h in ((a, 0), (b, 0), (b, .10), (a, .10))], x0, x1, keys[-1]))
        a, b = a + n * .055, b + n * .055
        self.detail.extend(roof_tiles(x0, x1, (a.y, a.z), (b.y, b.z), keys, self.rng, wide, long))
        self.rafters(x0, x1, y0, z0, d, n)

    def rafters(self, x0, x1, y0, z0, d, n):
        m = max(2, round((x1 - x0) / .62))
        for i in range(m):
            p = Vector((x0 + .14 + i * (x1 - x0 - .28) / (m - 1), y0, z0)) + d.normalized() * .42 - n * .06
            self.trim(box("rafter", p, (.09, .80, .11), "umber", .01, 1, rot=(math.degrees(math.atan2(d.z, abs(d.y))) * (1 if d.y > 0 else -1), 0, 0)))

    def boards(self, x0, x1, y0, z0, y1, z1, keys, rows=6, name="roof"):
        """One slope covered with overlapping boards or shingles."""
        d = Vector((0, y1 - y0, z1 - z0))
        n = Vector((0, -d.z, d.y)).normalized() * (1 if y1 > y0 else -1)
        a, b = Vector((0, y0, z0)), Vector((0, y1, z1))
        self.add(prism(name, [tuple((p + n * h).yz) for p, h in ((a, 0), (b, 0), (b, .08), (a, .08))], x0, x1, keys[-1]))
        tilt = math.degrees(math.atan2(d.z, abs(d.y))) * (1 if d.y > 0 else -1)
        step = d.length / rows
        for r in range(rows):
            x = x0 - self.rng.uniform(0, .2)
            while x < x1 - .04:
                w = self.rng.uniform(.17, .30)
                s, e = max(x, x0 - .02), min(x + w, x1 + .02)
                if e - s > .05:
                    p = a + d.normalized() * ((r + .5) * step + self.rng.uniform(-.04, .02)) + n * (.105 + .012 * (r % 2))
                    self.trim(box("shingle", ((s + e) / 2, p.y, p.z), (e - s - .012, step + .12, .024), keys[self.rng.randrange(len(keys))], .005, -1, rot=(tilt - 2.2 * (1 if d.y > 0 else -1), 0, 0)))
                x += w
        self.rafters(x0, x1, y0, z0, d, n)

    def ridge(self, x0, x1, y, z, r):
        """Overlapping hollow tiles along the top of a roof."""
        n = round((x1 - x0) / .42)
        for i in range(n):
            a, w = x0 + i * (x1 - x0) / n, (x1 - x0) / n
            self.trim(tube("ridget", [(a - .03, y, z + .015), (a + w * .5, y, z), (a + w + .02, y, z - .012)], [r * 1.10, r, r * .92], ("rust:1", "rust", "rust:1", "rust:-1")[self.rng.randrange(4)], 10, bend=False))

    def chimney(self, x, y, z0, z1, pots=2):
        self.add(box("chim", (x, y, (z0 + z1) / 2), (.60, .60, z1 - z0), "stone:-1", .03, 1))
        for s in (-1, 1):
            self.detail.extend(masonry(y + s * .30, x - .32, x + .32, z0 + .3, z1 - .06, STONES, self.rng, s, .19, .34, deep=.05))
            self.detail.extend(masonry(x + s * .30, y - .32, y + .32, z0 + .3, z1 - .06, STONES, self.rng, s, .19, .34, deep=.05, axis="X"))
        self.add(box("chimc", (x, y, z1), (.78, .78, .12), "taupe@rock", .03, 1))
        for k in range(pots):
            px = x + (k - (pots - 1) / 2) * .30
            self.trim(cyl("chimp", (px, y, z1 + .18), .10, .30, "rust@plaster", seg=16, r2=.085, bev=.008), cyl("chimh", (px, y, z1 + .325), .068, .02, "ink@flat", seg=14))

    # --- openings, all on a wall that looks toward -Y at y = 0 ----------------------------------------------
    def window(self, x, z, w, h, frame="cream:2@paint", shut="teal", box_=False, bars=1):
        """z is its middle."""
        t = self.trim
        t(box("win", (x, .0, z), (w, .06, h), "ink@flat", .01, 1))
        for k in range(bars):
            t(box("wf", (x + (k - (bars - 1) / 2) * w / (bars + 1), -.035, z), (.045, .03, h), frame, .006, 1))
        t(box("wf", (x, -.035, z + h * .14), (w, .024, .035), frame, .005, 1))
        for s in (-1, 1):
            t(box("wfs", (x + s * (w / 2 - .015), -.036, z), (.055, .036, h), frame, .006, 1))
            t(box("wft", (x, -.036, z + s * (h / 2 - .02)), (w, .036, .055), frame, .006, 1))
        t(box("wsill", (x, -.08, z - h / 2 - .035), (w + .16, .18, .05), "taupe:1@rock", .010, 1), box("whead", (x, -.04, z + h / 2 + .045), (w + .18, .11, .09), "umber:1", .012, 1))
        if shut:
            for s in (-1, 1):
                c, sw = x + s * (w * .75 + .03), w * .47
                t(box("shut", (c, -.040, z), (sw, .034, h + .04), toned(shut, -1), .008, 1))
                for e in (-1, 1):
                    t(box("stile", (c + e * (sw / 2 - .025), -.060, z), (.05, .020, h + .04), shut, .005, 1))
                    t(box("srail", (c, -.060, z + e * (h / 2 - .01)), (sw - .09, .020, .06), shut, .005, 1))
                    t(box("shinge", (x + s * (w / 2 + .10), -.074, z + e * h * .34), (.16, .008, .026), "ink@metal", .003, 1))
                n = max(4, round(h / .11))
                for k in range(n):
                    t(box("slat", (c, -.060, z - h / 2 + .06 + (k + .5) * (h - .10) / n), (sw - .10, .012, .07), shut, 0, rot=(-32, 0, 0)))
        if box_:
            t(box("flbox", (x, -.19, z - h / 2 - .10), (w + .12, .22, .18), "umber:1", .012, 1))
            for k in range(6):
                t(blob("fl", (x + (k - 2.5) * (w + .02) / 6, -.19 + self.rng.uniform(-.05, .05), z - h / 2 + .03 + self.rng.uniform(0, .05)), (.075, .075, .07), ("rust:1@leaves", "moss@leaves", "cream:2@leaves", "moss@leaves")[k % 4], 1))

    def door(self, x, w, h, key="teal", glass=False):
        t = self.trim
        n = round(w / .16)
        for k in range(n):
            t(box("door", (x + (k - (n - 1) / 2) * w / n, .02, h / 2), (w / n - .006, .06, h), (key, toned(key, 1), key, toned(key, -1))[k % 4], .010, 1))
        for z in ((.35, h * .5, h * .86) if not glass else (.35, h * .42)):
            t(box("doorp", (x, -.018, z), (w - .06, .030, .12), toned(key, -1), .008, 1))
        if glass:
            t(box("dglass", (x, -.012, h * .70), (w * .62, .02, h * .42), "ink@flat", .004, 1))
            for s in (-1, 1):
                t(box("dgf", (x + s * w * .31, -.026, h * .70), (.04, .03, h * .44), "cream:2@paint", .005, 1), box("dgf", (x, -.026, h * (.70 + s * .21)), (w * .66, .03, .04), "cream:2@paint", .005, 1))
        for s in (-1, 1):
            t(box("djamb", (x + s * (w / 2 + .05), -.01, h / 2 + .03), (.11, .16, h + .06), "umber", .012, 1))
        t(box("lintel", (x, -.02, h + .10), (w + .34, .20, .16), "umber", .015, 1), blob("knob", (x + w * .38, -.055, h * .48), (.026, .026, .026), "gold@metal", 2))
        self.add(box("doorstep", (x, -.35, .08), (w + .5, .7, .16), "taupe:1@rock", .03, 1))

    def awning(self, x0, x1, z, deep, a, b, drop=.42):
        """Striped cloth on iron rods. It hides nothing that stands under it."""
        n = max(3, round((x1 - x0) / .33))
        w = (x1 - x0) / n
        for k in range(n):
            key = a if k % 2 else b
            self.trim(prism("awn", [(-.02, z), (-.02, z - .05), (-deep, z - drop - .05), (-deep, z - drop)], x0 + k * w, x0 + (k + 1) * w, key))
            self.trim(prism("hem", [(x0 + (k + .5 + .5 * u) * w, z - drop - .03 - .13 * (1 - abs(u) ** 2.4)) for u in np.linspace(-1, 1, 9)], -deep - .004, -deep + .008, key, "Y"))
        for x in (x0 + .03, x1 - .03):
            self.trim(tube("stay", [(x, -.02, z - drop - .35), (x, -deep + .03, z - drop - .04)], .012, "stone@metal", 8))

    # --- things on the ground -----------------------------------------------------------------------------
    def stall(self, n, x, y, a="wine", b="cream:2"):
        """Where goods are handed in: a table with scales under an awning. n: number of the place."""
        add, t = self.add, self.trim
        for k in range(4):
            add(box("table", (x, y + (k - 1.5) * .20, .82), (1.5, .194, .06), ("ochre:1@wood", "ochre@wood", "ochre:1@wood", "ochre:2@wood")[k], .010, 1))
        for s in (-1, 1):
            t(box("apron", (x, y + s * .32, .735), (1.30, .035, .11), "umber@wood", .006, 1), box("apron", (x + s * .65, y, .735), (.035, .60, .11), "umber@wood", .006, 1), box("stretch", (x + s * .65, y, .22), (.05, .60, .05), "umber@wood", .008, 1))
        t(box("stretch", (x, y, .22), (1.28, .05, .05), "umber@wood", .008, 1))
        for u in (-.65, .65):
            for v in (-.32, .32):
                add(box("tleg", (x + u, y + v, .42), (.08, .08, .78), "umber@wood"))
        for u in (-.9, .9):
            add(box("apost", (x + u, y + .65, 1.30), (.08, .08, 2.6), "umber@wood", .01, 1), box("apost", (x + u, y - .70, 1.12), (.07, .07, 2.24), "umber@wood", .01, 1))
            t(box("arail", (x + u, y - .02, 2.36), (.055, 1.50, .055), "umber@wood", .008, 1, rot=(16, 0, 0)))
        t(box("afront", (x, y - .70, 2.20), (1.95, .06, .06), "umber@wood", .008, 1))
        for k in range(8):
            key = (a if k % 2 else b) + "@fabric"
            t(prism("awn", [(y + .72, 2.62), (y + .72, 2.56), (y - .85, 2.16), (y - .85, 2.22)], x - 1.08 + k * .27, x - .81 + k * .27, key), prism("awnf", [(y - .85, 2.21), (y - .85, 2.02), (y - .83, 2.02), (y - .83, 2.21)], x - 1.08 + k * .27, x - .81 + k * .27, key))
        s = x + .42
        t(cyl("scaleb", (s, y, .90), .10, .10, "teal@paint", seg=16, r2=.06), cyl("scalen", (s, y, .965), .022, .07, "stone@metal", seg=14),
          place(revolve("scalep", [(0, .001), (0, .10), (.012, .15), (.030, .185), (.034, .190), (.028, .178), (.010, .140), (.006, .001)], "stone@metal", 30, "Z"), (s, y, 1.0)),
          cyl("dialr", (s, y - .135, .93), .072, .03, "gold@metal", "Y", 24, .006), cyl("dial", (s, y - .148, .93), .06, .01, "cream:2@ceramic", "Y", 24), box("needle", (s, y - .155, .945), (.005, .002, .05), "rust@paint", 0))
        for k in range(12):
            q = 2 * math.pi * k / 12
            t(box("tick", (s + .048 * math.sin(q), y - .1535, .93 + .048 * math.cos(q)), (.004, .002, .012), "ink@flat", 0, rot=(0, math.degrees(q), 0)))
        for k, r in enumerate((.034, .028, .022, .016)):  # weights
            t(cyl("weight", (x + .12 + k * .075, y + .24, .85 + r), r, 2 * r, "gold@metal", seg=18, bev=.005), blob("wknob", (x + .12 + k * .075, y + .24, .85 + 2.3 * r), (r * .42, r * .42, r * .42), "gold@metal", 2))
        t(box("cash", (x - .45, y + .1, .91), (.30, .22, .12), "gold@wood", .012, 2), box("cashl", (x - .45, y + .1, .945), (.306, .226, .006), "umber@wood", .002, 1), box("cashk", (x - .45, y - .014, .92), (.035, .008, .04), "stone@metal", .003, 1),
          tube("cashh", [(x - .50, y + .1, .970), (x - .49, y + .1, 1.0), (x - .41, y + .1, 1.0), (x - .40, y + .1, .970)], .006, "stone@metal", 8),
          box("bookp", (x - .015, y - .1, .866), (.236, .306, .020), "cream:3@flat", 0), box("book", (x - .02, y - .1, .865), (.24, .32, .03), "teal@paint", .006, 1))
        empty(f"Depot_{n}", (x, y, 1.0))

    def pallet(self, x, y, w=2.3, d=1.9):
        for k in range(5):
            self.add(box("pal", (x, y - d / 2 + (k + .5) * d / 5, .185), (w, d / 5 - .05, .03), ("ochre@wood", "ochre:1@wood")[k % 2], .005, 1))
            for s in (-1, 0, 1):
                for u in (-.09, .09):
                    self.trim(cyl("nail", (x + s * (w / 2 - .08), y - d / 2 + (k + .5) * d / 5 + u, .201), .010, .004, "stone@metal", "Z", 8))
        for s in (-1, 0, 1):
            self.add(box("palb", (x + s * (w / 2 - .08), y, .135), (.12, d, .07), "umber:1@wood"))

    def hay(self, x, y, z, a):
        self.add(box("hay", (x, y, z), (1.0, .55, .52), "gold:1@flat", .05, 2, rot=(0, 0, a)))
        r = self.rng
        for k in range(46):  # straws that stick out
            f = r.randrange(3)
            at = (r.uniform(-.46, .46), -.275, r.uniform(-.22, .22)) if f < 2 else (r.uniform(-.46, .46), r.uniform(-.25, .25), .26)
            self.trim(place(place(box("straw", (0, 0, 0), (r.uniform(.10, .26), .007, .007), ("gold:2@flat", "gold@flat", "sand:1@flat")[k % 3], 0, rot=(0, r.uniform(-28, 28), r.uniform(-16, 16))), at), (x, y, z), (0, 0, a)))
        c, s_ = math.cos(math.radians(a)), math.sin(math.radians(a))
        for s in (-.25, .25):
            self.trim(box("hays", (x + s * c, y + s * s_, z), (.03, .56, .53), "umber:1@fabric", rot=(0, 0, a)))

    def sack(self, x, y, i=0):
        rings = []
        for z, r, fold in ((.08, .20, 0), (.10, .265, .01), (.20, .30, .012), (.38, .305, .010), (.54, .28, .016), (.66, .215, .05), (.73, .115, .12), (.765, .062, .16), (.79, .070, .20), (.85, .115, .22), (.875, .110, .20)):
            rings.append([(x + r * (1 + fold * math.cos(8 * q + i)) * math.cos(q), y + r * .84 * (1 + fold * math.cos(8 * q + i)) * math.sin(q), z - .06) for q in np.linspace(0, 2 * math.pi, 33)[:-1]])
        self.add(loft("sack", rings, "sand@fabric"))
        self.trim(place(revolve("tie", [(-.012, .055), (-.012, .076), (.012, .076), (.012, .055)], "umber@fabric", 18, "Z"), (x, y, .705)))

    def bench(self, x, y, long=1.8):
        for k in range(3):
            self.add(box("bench", (x, y + (k - 1) * .128, .46), (long, .122, .06), ("ochre@wood", "ochre:1@wood", "ochre@wood")[k], .012, 1))
        self.trim(box("bstr", (x, y, .20), (long - .44, .05, .07), "umber@wood", .008, 1))
        for s in (-1, 1):
            self.add(box("bleg", (x + s * (long / 2 - .2), y, .22), (.08, .32, .44), "umber@wood"))

    def pot(self, x, y, r):
        self.add(cyl("pot", (x, y, r * .9), r * .72, r * 1.8, "rust@plaster", seg=20, r2=r, bev=.01))
        self.trim(place(revolve("rimp", [(-.035, r * .96), (-.035, r * 1.10), (.030, r * 1.13), (.035, r * 1.08), (.035, r * .92)], "rust:1@plaster", 26, "Z"), (x, y, r * 1.8 - .02)))
        for k in range(5):
            self.trim(blob("plant", (x + self.rng.uniform(-.1, .1), y + self.rng.uniform(-.1, .1), r * 2 + self.rng.uniform(.05, .3)), (.15, .15, .14), "moss@leaves" if k % 3 else "rust:1@leaves", 1))

    def barrel(self, x, y, r=.30, h=.86, key="ochre:-1@wood"):
        prof = [(0, .001), (0, r * .84), (h * .25, r * .96), (h * .5, r), (h * .75, r * .96), (h, r * .84), (h, r * .78), (h - .04, r * .78), (h - .04, .001)]
        self.add(place(revolve("barrel", prof, key, 22, "Z"), (x, y, .02)))
        for f, q in ((.12, .915), (.36, .99), (.64, .99), (.88, .915)):
            self.trim(place(revolve("hoop", [(-.022, r * q), (-.022, r * q + .010), (.022, r * q + .010), (.022, r * q)], "ink@metal", 24, "Z"), (x, y, .02 + h * f)))

    def fountain(self, x, y, key="stone@rock", wall="teal"):
        """Water from the wall into a trough. Marks where people drink."""
        self.add(prism("fstone", [(x - .75, .02)] + [(x + .75 * math.cos(q), 1.55 + .42 * math.sin(q)) for q in np.linspace(math.pi, 0, 13)] + [(x + .75, .02)], y, y + .38, key, "Y"))
        self.trim(prism("niche", [(x - .50, .55)] + [(x + .50 * math.cos(q), 1.38 + .34 * math.sin(q)) for q in np.linspace(math.pi, 0, 13)] + [(x + .50, .55)], y - .02, y + .02, wall, "Y"))
        trough = box("trough", (x, y - .36, .32), (1.35, .72, .56), "stone:1@rock", .04, 2)
        boolean(trough, box("cut", (x, y - .36, .52), (1.09, .48, .40), "stone@rock"))
        self.add(trough)
        self.trim(box("tw", (x, y - .36, .505), (1.09, .48, .01), "sage:1@ceramic"), tube("spout", [(x, y, 1.02), (x, y - .20, 1.02), (x, y - .25, .95)], .024, "gold@metal", 10),
                  tube("stream", [(x, y - .25, .95), (x, y - .27, .70), (x, y - .27, .50)], [.010, .012, .014], "sage:3@ceramic", 8))
        self.detail.extend(fountain_stones(x, y, self.rng))
        empty("Tap_0", (x, y - .22, .95))

    def road_sign(self, text, x, y, key="teal", wide=2.7, size=.40):
        """Big name by the road, read from both directions."""
        e = wide / 2 - .20
        for s in (-1, 1):
            self.add(box("post", (x + s * e, y, 1.7), (.16, .16, 3.5), "umber:1@wood", .015, 1))
        self.add(box("sboard", (x, y, 2.95), (wide, .14, .80), key + "@paint", .04, 2), prism("sroof", [(y - .35, 3.42), (y + .35, 3.42), (y, 3.68)], x - e - .40, x + e + .40, "rust@paint"))
        n = round((wide + .4) / .31)
        for s in (-1, 1):
            for u in (-e, e):
                for z in (2.72, 3.18):
                    self.detail.extend(bolt((x + u, y + s * .085, z), .022, "stone@metal", "Y", s))
            for k in range(n):  # laths of its roof
                self.trim(box("slath", (x + (k - (n - 1) / 2) * .31, y + s * .185, 3.565), (.30, .46, .026), ("rust@paint", "rust:1@paint", "rust:-1@paint")[(k * 2 + s) % 3], .006, 1, rot=(-s * 36.6, 0, 0)))
            self.trim(sign_text(text, (x, y + s * .075, 2.95), size, "cream:3@paint", s > 0))
        for z in (2.60, 3.30):
            self.trim(box("sline", (x, y, z), (wide - .1, .155, .035), "gold@paint"))

    def lamp_post(self, x, y, h=3.4):
        self.add(cyl("lpost", (x, y, h / 2), .055, h, "ink@metal", seg=12, r2=.040), cyl("lbase", (x, y, .16), .14, .32, "ink@metal", seg=16, bev=.03, r2=.09))
        self.trim(place(revolve("lring", [(-.03, .05), (0, .085), (.03, .05)], "ink@metal", 16, "Z"), (x, y, h * .62)), cyl("lcup", (x, y, h + .03), .09, .08, "ink@metal", seg=14, r2=.12),
                  cyl("lglass", (x, y, h + .21), .105, .30, "!Glow", seg=8, r2=.14), cyl("lroof", (x, y, h + .45), .20, .20, "ink@metal", seg=8, r2=.03), blob("lknob", (x, y, h + .57), (.03, .03, .04), "gold@metal", 1))

    # --- whole houses -------------------------------------------------------------------------------------------
    def walls(self, x0, x1, y0, y1, z0, z1, key):
        self.add(box("wall", ((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2), (x1 - x0, y1 - y0, z1 - z0), key))

    def base(self, x0, x1, y0, y1, h, holes=()):
        """Stones around the foot of the walls. holes: (x0, x1, z0, z1) at the front."""
        r = self.rng
        self.detail.extend(masonry(y0, x0 - .04, x1 + .04, 0, h, STONES, r, -1, .30, .58, [(a, b, -1, c) for a, b, c in holes]))
        self.detail.extend(masonry(y1, x0 - .04, x1 + .04, 0, h, STONES, r, 1, .34, .75))
        for x, s in ((x0, -1), (x1, 1)):
            self.detail.extend(masonry(x, y0 - .04, y1 + .04, 0, h, STONES, r, s, .30, .62, axis="X"))

    def corners(self, x0, x1, y0, y1, z0, z1):
        """Cut stones at the corners of a plastered house."""
        n = round((z1 - z0) / .34)
        for x, a in ((x0, -1), (x1, 1)):
            for y, b in ((y0, -1), (y1, 1)):
                for k in range(n):
                    u, v = (.44, .26) if k % 2 else (.26, .44)
                    self.trim(box("quoin", (x - a * (u / 2 - .035), y - b * (v / 2 - .035), z0 + (k + .5) * (z1 - z0) / n), (u, v, (z1 - z0) / n - .02), STONES[(k + a) % 6] + "@rock", .018, -1))

    def gable_roof(self, x0, x1, y0, y1, z, top, wall, over=.45, wide=.27, long=.46, wood=None):
        """Ridge along X. wood: keys of its boards instead of tiles."""
        m = (y0 + y1) / 2
        for x in (x0 + .02, x1 - .02):
            self.add(prism("gable", [(y0, z), (y1, z), (m, top)], x - .06, x + .06, wall))
        drop = (top - z) / (m - y0) * over
        for y, e in ((y0, -1), (y1, 1)):
            if wood:
                self.boards(x0 - over, x1 + over, y + e * over, z - drop + .04, m, top + .04, wood)
            else:
                self.tiles(x0 - over, x1 + over, y + e * over, z - drop + .04, m, top + .04, wide=wide, long=long)
        if wood:
            for s in (-1, 1):
                self.trim(box("ridgeb", (0.5 * (x0 + x1), m + s * .09, top + .13), (x1 - x0 + 2 * over + .06, .22, .03), wood[0], .006, 1, rot=(-s * 38, 0, 0)))
        else:
            self.ridge(x0 - over, x1 + over, m, top + .13, .125)

    # --- wooden walls ----------------------------------------------------------------------------------------------
    def planks(self, face, u0, u1, z0, z1, keys, out=-1, axis="Y", top=None, holes=(), w=.21):
        """Upright boards with a lath over every joint. top(u): height of the wall there, for gables. holes: (u0, u1, z0, z1)."""
        n = round((u1 - u0) / w)
        for k in range(n):
            u, h = u0 + (k + .5) * (u1 - u0) / n, z1
            if top:
                h = min(top(u - .5 * (u1 - u0) / n), top(u + .5 * (u1 - u0) / n))
            spans = [(z0, h)]
            for a, b, c, d in holes:
                if a < u < b:
                    spans = [s for x, y in spans for s in ((x, min(y, c)), (max(x, d), y))]
            for a, b in spans:
                if b - a < .06:
                    continue
                key, step = keys[self.rng.randrange(len(keys))], (u1 - u0) / n
                for v, wide, deep, key in ((u, step - .008, .035, key), (u + step / 2, .045, .055, keys[-1])):
                    c, s = ((v, face + out * deep / 2, (a + b) / 2), (wide, deep, b - a)) if axis == "Y" else ((face + out * deep / 2, v, (a + b) / 2), (deep, wide, b - a))
                    self.trim(box("plank", c, s, key, .005, -1))

    def logs(self, x0, x1, y0, y1, z0, n, r, keys, holes=()):
        """A log house: round timbers that cross at the corners. holes: (x0, x1, z0, z1) at the front."""
        for k in range(n):
            z = z0 + r + k * r * 1.86
            for y in (y0, y1):
                spans = [(x0 - .28, x1 + .28)]
                for a, b, c, d in holes if y == y0 else ():
                    if c < z < d:
                        spans = [s for p, q in spans for s in ((p, min(q, a)), (max(p, b), q)) if s[1] - s[0] > .1]
                for a, b in spans:
                    self.trim(cyl("log", ((a + b) / 2, y, z), r, b - a, keys[self.rng.randrange(len(keys))], "X", 12, .012))
            for x in (x0, x1):
                self.trim(cyl("log", (x, (y0 + y1) / 2, z + r * .93), r, y1 - y0 + .56, keys[self.rng.randrange(len(keys))], "Y", 12, .012))

    def firewood(self, x0, x1, y, z1, keys=("ochre:1@wood", "ochre@wood", "sand@wood", "umber:2@wood")):
        """Split logs stacked against a wall, their ends toward the road."""
        self.add(box("stack", ((x0 + x1) / 2, y, z1 / 2), (x1 - x0, .42, z1 - .06), "umber@wood", .02, 1))
        r = .075
        for k in range(int(z1 / (r * 1.75))):
            x = x0 + r + (k % 2) * r
            while x < x1 - r * .5:
                q = self.rng.uniform(.80, 1.05)
                self.trim(cyl("fire", (x, y - .22 + self.rng.uniform(-.03, .03), r + k * r * 1.75), r * q, .10, keys[self.rng.randrange(4)], "Y", (6, 7, 9)[self.rng.randrange(3)], .006))
                x += r * 2.03
        for x in (x0 - .04, x1 + .04):
            self.add(box("stake", (x, y, z1 / 2 + .05), (.07, .10, z1 + .1), "umber@wood", .01, 1))

    def rail_fence(self, a, b, key="ochre:-1@wood", h=1.05):
        """From a to b, both (x, y)."""
        a, b = Vector((*a, 0)), Vector((*b, 0))
        n = max(1, round((b - a).length / 1.9))
        ang = math.degrees(math.atan2((b - a).y, (b - a).x))
        for k in range(n + 1):
            p = a.lerp(b, k / n)
            self.add(box("fpost", (p.x, p.y, h / 2), (.11, .11, h), "umber@wood", .015, 1, rot=(0, 0, ang)))
        for z in (.42, .84):
            for k in range(n):
                p = a.lerp(b, (k + .5) / n)
                self.add(box("frail", (p.x, p.y, z + self.rng.uniform(-.02, .02)), ((b - a).length / n + .08, .045, .12), key, .012, 1, rot=(0, self.rng.uniform(-1.2, 1.2), ang)))


def save(site, name, view, papers=True):
    """Joins what a site collected, writes the model and, if asked, shows it."""
    a = finish(join(name, site.solid), 34)
    b = finish(join(name + "Detail", site.detail), 34)
    print("tris", name, tris([a]), tris([b]))
    export(os.path.join(ART, "Models", name + ".fbx"))
    p = arg("--preview")
    if p:
        render_preview(p, view, (900, 580))


def common_style(seed_dirt=.6, **more):
    look = dict(cream="plaster", rust="paint", wine="paint", stone="rock", taupe="rock", ochre="wood", umber="wood", teal="paint", sand="flat", gold="flat", ink="rubber", moss="leaves", sage="ceramic")
    look.update(more)
    style(-.2, 5.5, 1.1, dirt=seed_dirt, **look)
