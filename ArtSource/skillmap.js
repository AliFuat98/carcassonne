// The pictures of the skill map: icons, the shapes they sit on, the paper. Run: node ArtSource/skillmap.js [preview.png]
// Drawn as SVG below, turned into PNG by Edge (or CHROME=path), written to Assets/Game/Art/Skills.
const fs = require("fs"), os = require("os"), path = require("path"), { execFileSync } = require("child_process");
const OUT = path.join(__dirname, "../Assets/Game/Art/Skills");
const BROWSER = process.env.CHROME || "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe";

// "Lost Century", as in lib.py and Palette.cs
const P = { sand: "#d1b187", terra: "#c77b58", rust: "#ae5d40", wine: "#79444a", ink: "#4b3d44", gold: "#ba9158", ochre: "#927441", umber: "#4d4539",
    olive: "#77743b", moss: "#b3a555", cream: "#d2c9a5", sage: "#8caba1", teal: "#4b726e", plum: "#574852", taupe: "#847875", stone: "#ab9b8e" };
const mix = (a, b, t) => "#" + [1, 3, 5].map(i => Math.round(parseInt(a.substr(i, 2), 16) * (1 - t) + parseInt(b.substr(i, 2), 16) * t).toString(16).padStart(2, "0")).join("");
const dark = "#33292f", light = mix(P.cream, "#ffffff", .5);

// --- icons: 100 x 100, the middle at 0, 0. l light, s shaded, d dark line --------------------------------------------
const l = light, s = P.sand, d = dark;
const L = `stroke="${d}" stroke-width="4" stroke-linejoin="round" stroke-linecap="round"`;
const line = (p, w = 4, c = d) => `<path d="${p}" fill="none" stroke="${c}" stroke-width="${w}" stroke-linecap="round" stroke-linejoin="round"/>`;
/// a stroke with an outline of its own
const rope = (p, w = 8, c = l) => line(p, w + 7) + line(p, w, c);
const shape = (p, c = l) => `<path d="${p}" fill="${c}" ${L}/>`;
const box = (x, y, w, h, r = 3, c = l) => `<rect x="${x}" y="${y}" width="${w}" height="${h}" rx="${r}" fill="${c}" ${L}/>`;
const disc = (x, y, r, c = l) => `<circle cx="${x}" cy="${y}" r="${r}" fill="${c}" ${L}/>`;
const turn = (a, body, x = 0, y = 0) => `<g transform="translate(${x} ${y}) rotate(${a})">${body}</g>`;
const crate = (x, y, w, h) => box(x, y, w, h, 3, s) + box(x, y, w, h * .3, 3) + line(`M${x + w * .3} ${y + h * .3}V${y + h}M${x + w * .7} ${y + h * .3}V${y + h}`, 3);
const spanner = `M-6 -8V26a6 6 0 0 0 12 0V-8A15 15 0 0 0 9 -34V-21L0 -16L-9 -21V-34A15 15 0 0 0 -6 -8Z`;
const tyre = (r, hole) => {
    let t = "";
    for (let i = 0; i < 14; i++) t += turn(i * 360 / 14, `<rect x="-5" y="${-r - 4}" width="10" height="9" rx="2" fill="${d}"/>`);
    return t + disc(0, 0, r, s) + `<circle r="${r - 6}" fill="none" stroke="${l}" stroke-width="4"/>` + disc(0, 0, hole) + [0, 72, 144, 216, 288].map(a => turn(a, `<circle cy="${-hole * .55}" r="2.6" fill="${d}"/>`)).join("") + `<circle r="3" fill="${d}"/>`;
};
const icons = {
    HeavyFoot: turn(24, box(-32, 21, 66, 11, 4, s) + line("M-20 26.500H22", 3)) + turn(24, shape("M-24 -40H4V-14C10 -7 32 -8 33 9V16H-24Z") + shape("M-26 14H34V21H-26Z", s) + shape("M-26 -42H6V-31H-26Z", s) + line("M4 -14L-5 -10M9 -8L1 -3", 3)),
    QuickShift: line("M-26 34V-2M0 34V-2M26 34V-2M-26 16H26", 13) + line("M-26 34V-2M0 34V-2M26 34V-2M-26 16H26", 6, s) + rope("M0 15L15 -14", 7) + disc(18, -22, 17) + line("M10 -27a10 10 0 0 1 9 -6", 3.5, s) + line("M-36 -26H-14M-30 -38H-6", 5),
    GentleRide: crate(-25, -40, 50, 38) + shape("M-36 -2H36V7H-36Z") + rope("M-20 11L-8 15L-32 21L-8 27L-32 33L-20 37", 4, s) + rope("M20 11L32 15L8 21L32 27L8 33L20 37", 4, s),
    Thrifty: shape("M0 -44C14 -22 29 -6 29 12A29 29 0 0 1 -29 12C-29 -6 -14 -22 0 -44Z") + shape("M-15 22C-19 0 0 -7 17 -6C18 12 8 27 -15 22Z", s) + line("M-20 30C-14 16 -4 8 8 2", 3.5),
    SteadyHands: `<circle r="33" fill="none" stroke="${d}" stroke-width="18"/><circle r="33" fill="none" stroke="${l}" stroke-width="10"/>` + rope("M-29 -4H29M0 0V30", 8, s) + disc(0, 0, 12) + `<circle r="4" fill="${d}"/>` + line("M-27 -19A33 33 0 0 1 -8 -32", 4, "#fff"),
    GoodEye: shape("M-44 0C-28 -29 28 -29 44 0C28 29 -28 29 -44 0Z") + disc(0, 0, 18, P.gold) + `<circle r="11.500" fill="none" stroke="${d}" stroke-width="3"/>` + line("M0 -5V5", 4) + line("M-26 -30L-32 -39M0 -36V-46M26 -30L32 -39", 5),
    Bargain: turn(-38, shape("M-22 -32L0 -46L22 -32V38H-22Z") + shape("M6 -42L22 -32V38H6Z", s) + shape("M-22 -32L0 -46L22 -32V38H-22Z", "none") + disc(0, -28, 5, d)) + line("M8 -13V21M-7 9L8 23L23 9", 7),
    SharpEars: shape("M-16 40C-2 42 1 31 6 22C12 12 22 6 22 -12C22 -32 8 -42 -8 -42C-25 -42 -36 -29 -36 -12C-36 4 -28 14 -26 26C-25 34 -22 39 -16 40Z") + rope("M-24 -12C-24 -23 -17 -30 -8 -30C3 -30 10 -23 10 -12C10 0 -6 1 -5 13C-4 21 -13 22 -15 17", 4, s) + line("M31 -31A34 34 0 0 1 34 2M42 -38A48 48 0 0 1 46 6", 5),
    HardSell: [30, 18, 6].map(y => `<path d="M-38 ${y}V${y + 7}A19 7 0 0 0 0 ${y + 7}V${y}" fill="${s}" ${L}/><ellipse cx="-19" cy="${y}" rx="19" ry="7" fill="${l}" ${L}/>`).join("") + [30, 18].map(y => `<path d="M2 ${y}V${y + 7}A19 7 0 0 0 40 ${y + 7}V${y}" fill="${s}" ${L}/><ellipse cx="21" cy="${y}" rx="19" ry="7" fill="${l}" ${L}/>`).join("") + shape("M14 6V-18H3L21 -42L39 -18H28V6Z"),
    FairWord: turn(-6, shape("M-28 -40H26V30H-28Z") + line("M-17 -25H15M-17 -12H15M-17 1H4", 4)) + shape("M8 24L2 45L15 39L25 46L25 24Z", P.wine) + disc(16, 18, 14, P.terra) + `<circle cx="16" cy="18" r="6.500" fill="none" stroke="${d}" stroke-width="3"/>`,
    FirmGrip: box(-44, -7, 88, 15, 5, s) + shape("M-26 10H26V24C26 36 18 42 6 42H-8C-20 42 -26 34 -26 24Z") + [-26, -13, 0, 13].map(x => box(x, -24, 13, 38, 6.5)).join("") + shape("M-30 14C-36 4 -28 -2 -20 4L4 14C8 22 -2 27 -8 24Z"),
    StrongBack: turn(-14, crate(-40, -40, 40, 42)) + rope("M4 4L-6 24L-16 40M-4 24L16 27L12 41", 8, s) + shape("M-13 14C-9 0 0 -13 12 -14C22 -12 20 -2 14 8L5 26C-3 30 -14 24 -13 14Z") + disc(24, -24, 11.5) + rope("M10 -4L24 6L33 -2", 6),
    KnotMaster: rope("M-44 14C-24 14 -14 18 0 4C14 -10 26 -24 12 -32C0 -38 -10 -28 -8 -16", 10, s) + rope("M44 14C24 14 14 18 0 4C-14 -10 -26 -24 -12 -32C0 -38 10 -28 8 -16C6 0 -4 10 -8 24L-13 41", 10) + rope("M-8 -16C-6 -4 2 8 7 22L13 41", 10, s) + line("M-9 32L-14 30M9 32L14 30", 3),
    Unshaken: rope("M0 -18V34M-17 -14H17", 8) + rope("M-34 12C-32 30 -16 38 0 38C16 38 32 30 34 12", 9) + shape("M-46 18L-34 -3L-22 16Z") + shape("M46 18L34 -3L22 16Z") + disc(0, -31, 10) + disc(0, -31, 3, d),
    TieMoving: crate(-14, -30, 54, 58) + shape("M3 -34H17V32H3Z", P.rust) + box(0, -9, 20, 15, 3, P.sand) + line("M-24 -20H-42M-22 0H-46M-24 20H-38", 6),
    QuickHands: turn(38, shape(spanner) + line("M0 0V24", 3.5, s), -8, 6) + shape("M22 -4L6 20H18L10 44L36 12H23L32 -4Z", P.gold),
    ThriftyKit: rope("M-14 -16V-28H14V-16", 7, s) + box(-40, -18, 80, 54, 6) + shape("M-40 -12a6 6 0 0 1 6 -6H34a6 6 0 0 1 6 6V4H-40Z", s) + box(-8, -4, 16, 15, 3) + line("M-28 22H28", 3.5, s),
    ToughTyres: tyre(35, 15),
    Patch: turn(45, box(-44, -13, 88, 26, 13, s)) + turn(-45, box(-44, -13, 88, 26, 13) + box(-13, -13, 26, 26, 2, s) + [-6, 6].map(x => [-6, 6].map(y => `<circle cx="${x}" cy="${y}" r="2.500" fill="${d}"/>`).join("")).join("")),
    EngineEar: shape("M-26 -14H-14L-8 -22H20L27 -12V-4H35V-12H43V28H35V18H27V24L18 34H-12L-24 22H-26V12H-34V20H-42V-14H-34V-4H-26Z") + shape("M-22 8H23V21L16 30H-10L-22 19Z", s) + box(-6, -36, 24, 8, 3, s) + line("M6 -28V-22", 5) + line("M5 -9L-5 4H6L-2 15", 4.5)
};

// --- the shapes below them: 120 x 120, one for each branch ------------------------------------------------------------
const poly = (n, r, round, a0 = 0) => { // corners cut round
    const at = i => [Math.cos((a0 + i * 360 / n) * Math.PI / 180) * r, Math.sin((a0 + i * 360 / n) * Math.PI / 180) * r];
    let p = "";
    for (let i = 0; i < n; i++) {
        const [a, b, c] = [at(i - 1), at(i), at(i + 1)], to = q => [b[0] + (q[0] - b[0]) * round, b[1] + (q[1] - b[1]) * round].map(v => v.toFixed(2)).join(" ");
        p += `${i ? "L" : "M"}${to(a)}Q${b.map(v => v.toFixed(2)).join(" ")} ${to(c)}`;
    }
    return p + "Z";
};
const seal = r => { // like the edge of a stamp
    let p = "";
    for (let i = 0; i <= 180; i++) { const a = i * Math.PI / 90, q = r * (1 + .045 * Math.cos(a * 12)); p += `${i ? "L" : "M"}${(Math.cos(a) * q).toFixed(2)} ${(Math.sin(a) * q).toFixed(2)}`; }
    return p + "Z";
};
const round = r => `M${-r} 0A${r} ${r} 0 1 1 ${r} 0A${r} ${r} 0 1 1 ${-r} 0Z`;
const branches = {
    Driver: [P.rust, r => round(r)], Trader: [P.gold, r => seal(r * 1.0)],
    Porter: [P.olive, r => poly(4, r * 1.27, .2, 45)], Fixer: [P.teal, r => poly(6, r * 1.1, .16, 30)]
};
const plates = {};
for (const [name, [c, form]] of Object.entries(branches)) {
    const f = (r, fill, more = "") => `<path d="${form(r)}" fill="${fill}" ${more}/>`;
    const shade = `<g transform="translate(0 5)" opacity=".34">${f(50, dark)}</g>`;
    const sheen = `<defs><linearGradient id="g" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="${mix(c, light, .22)}"/><stop offset=".55" stop-color="${c}"/><stop offset="1" stop-color="${mix(c, dark, .28)}"/></linearGradient></defs>`;
    plates[name + "_Known"] = sheen + shade + f(50, dark) + f(46.5, light) + f(41, dark) + f(38.5, "url(#g)");
    plates[name + "_Open"] = shade + f(50, dark) + f(46.5, c) + f(39, mix(c, dark, .62)) + f(37, mix(c, dark, .5));
    plates[name + "_Far"] = f(44, mix(P.cream, P.stone, .55), `fill-opacity=".9" stroke="${P.taupe}" stroke-width="3" stroke-dasharray="7 5"`);
}
const glow = `<defs><radialGradient id="r"><stop offset=".55" stop-color="${light}" stop-opacity="1"/><stop offset=".72" stop-color="${P.sand}" stop-opacity=".55"/><stop offset="1" stop-color="${P.sand}" stop-opacity="0"/></radialGradient></defs><circle r="60" fill="url(#r)"/>`;
const ring = `<circle r="54" fill="none" stroke="${light}" stroke-width="6"/>`;
// the truck from the front
const hub = `<g transform="translate(0 4)" opacity=".34"><circle r="55" fill="${dark}"/></g><circle r="55" fill="${dark}"/><circle r="51" fill="${light}"/><circle r="46" fill="${dark}"/><circle r="43.500" fill="${P.sage}"/><path d="M-43 8A43.500 43.500 0 0 0 43 8Z" fill="${P.ochre}"/>`
    + `<g transform="translate(0 1) scale(.8)">` + box(-31, 24, 13, 17, 3, dark) + box(18, 24, 13, 17, 3, dark) + shape("M-30 -24Q-30 -34 -20 -34H20Q30 -34 30 -24V0H-30Z", P.rust) + shape("M-24 -20Q-24 -27 -17 -27H17Q24 -27 24 -20V-4H-24Z", mix(P.sage, light, .55)) + line("M0 -27V-4", 3) + line("M-17 -9L-9 -21M8 -9L16 -21", 3, "#fff")
    + shape("M-37 0Q-37 -4 -33 -4H33Q37 -4 37 0V25H-37Z", P.rust) + box(-16, 2, 32, 17, 3, P.ink) + line("M-11 7H11M-11 13H11", 3, P.stone) + disc(-26, 10, 6.5, P.cream) + disc(26, 10, 6.5, P.cream) + box(-40, 23, 80, 9, 4, P.stone) + rope("M-34 -18H-42V-6M34 -18H42V-6", 3, P.stone) + "</g>";

// --- the paper: 1640 x 940 --------------------------------------------------------------------------------------------
let seed = 7;
const rnd = () => (seed = seed * 16807 % 2147483647) / 2147483647, span = (a, b) => a + rnd() * (b - a);
function paper() {
    const W = 1640, H = 940, land = mix(P.cream, P.sand, .22), ink = mix(P.sand, P.ochre, .55);
    let edge = "M10 12", x = 10, y = 12;
    const walk = (tx, ty) => { const n = Math.round(Math.hypot(tx - x, ty - y) / 46); for (let i = 1; i <= n; i++) edge += `L${(x + (tx - x) * i / n + span(-2.2, 2.2)).toFixed(1)} ${(y + (ty - y) * i / n + span(-2.2, 2.2)).toFixed(1)}`; x = tx; y = ty; };
    walk(W - 10, 12); walk(W - 10, H - 18); walk(10, H - 18); walk(10, 12);
    let a = "";
    // hills as rings of height
    for (const [cx, cy, r, n] of [[120, 160, 210, 6], [700, 60, 180, 4], [1540, 150, 230, 6], [1010, 900, 210, 5], [90, 800, 200, 5], [1560, 790, 220, 6], [420, 480, 120, 3], [1290, 500, 110, 3]]) {
        const w = [span(0, 6), span(0, 6), span(0, 6)];
        for (let k = 1; k <= n; k++) {
            let p = "";
            for (let i = 0; i <= 60; i++) { const t = i * Math.PI / 30, q = r * k / n * (1 + .13 * Math.sin(2 * t + w[0]) + .08 * Math.sin(3 * t + w[1]) + .04 * Math.sin(5 * t + w[2])); p += `${i ? "L" : "M"}${(cx + Math.cos(t) * q * 1.25).toFixed(1)} ${(cy + Math.sin(t) * q * .8).toFixed(1)}`; }
            a += `<path d="${p}Z" fill="${k == n ? P.moss : "none"}" fill-opacity=".10" stroke="${ink}" stroke-opacity=".34" stroke-width="${k == n ? 2 : 1.4}"/>`;
        }
    }
    // a river with a lake
    const river = "M720 -20C690 90 760 130 742 214S640 300 690 400S800 640 742 720S640 850 668 980";
    a += `<path d="${river}" fill="none" stroke="${mix(P.sage, P.teal, .35)}" stroke-opacity=".45" stroke-width="19"/><path d="${river}" fill="none" stroke="${mix(P.sage, P.cream, .28)}" stroke-width="14"/>`;
    // fields
    for (const [fx, fy, fa] of [[250, 505, -8], [1370, 505, 9], [905, 105, 6], [470, 890, 4], [1190, 55, -5]])
        a += `<g transform="translate(${fx} ${fy}) rotate(${fa})" opacity=".3"><rect x="-46" y="-27" width="92" height="54" rx="4" fill="${P.gold}" fill-opacity=".45"/>${[0, 1, 2, 3, 4].map(i => `<path d="M-46 ${-22 + i * 11}H46" stroke="${P.ochre}" stroke-width="2"/>`).join("")}</g>`;
    // woods, houses
    const tree = (tx, ty, q) => `<g transform="translate(${tx.toFixed(1)} ${ty.toFixed(1)}) scale(${q.toFixed(2)})"><path d="M0 0V9" stroke="${P.umber}" stroke-width="3"/><path d="M0 -20L10 -2H-10Z" fill="${P.olive}"/><path d="M0 -20L10 -2H2Z" fill="${mix(P.olive, dark, .25)}"/></g>`;
    let woods = [];
    for (const [cx, cy, n, r] of [[80, 470, 13, 60], [905, 210, 5, 28], [1560, 480, 13, 62], [560, 90, 8, 50], [1130, 890, 9, 60], [420, 700, 5, 34], [1240, 290, 4, 26], [1000, 780, 4, 28]])
        for (let i = 0; i < n; i++) { const t = span(0, 7), q = Math.sqrt(rnd()) * r; woods.push([cx + Math.cos(t) * q * 1.4, cy + Math.sin(t) * q * .7, span(.75, 1.15)]); }
    a += `<g opacity=".62">${woods.sort((p, q) => p[1] - q[1]).map(t => tree(...t)).join("")}</g>`;
    const house = (hx, hy) => `<g transform="translate(${hx} ${hy})"><rect x="-9" y="-6" width="18" height="13" fill="${light}" stroke="${P.umber}" stroke-width="2"/><path d="M-12 -5L0 -16L12 -5Z" fill="${P.terra}" stroke="${P.umber}" stroke-width="2" stroke-linejoin="round"/></g>`;
    a += `<g opacity=".7">${[[95, 290], [122, 302], [1540, 300], [1514, 312], [215, 880], [1430, 880], [1456, 870], [560, 880]].map(h => house(...h)).join("")}</g>`;
    // compass
    a += `<g transform="translate(820 815)" opacity=".8"><circle r="47" fill="${land}" stroke="${P.ochre}" stroke-width="2.500"/><circle r="40" fill="none" stroke="${P.ochre}" stroke-width="1.500"/>${[45, 135, 225, 315].map(q => `<g transform="rotate(${q})"><path d="M0 -30L6 -6H-6Z" fill="${P.sand}" stroke="${P.umber}" stroke-width="1.500"/></g>`).join("")}${[90, 180, 270, 0].map(q => `<g transform="rotate(${q})"><path d="M0 -44L8 -8L0 0Z" fill="${q ? P.umber : P.rust}"/><path d="M0 -44L-8 -8L0 0Z" fill="${light}" stroke="${P.umber}" stroke-width="1.500"/></g>`).join("")}</g>`;
    // folds: light on one side, shade on the other
    let folds = "";
    for (const fx of [410, 820, 1230]) folds += `<rect x="${fx - 70}" y="0" width="70" height="${H}" fill="url(#fl)"/><rect x="${fx}" y="0" width="46" height="${H}" fill="url(#fr)"/><path d="M${fx} 0V${H}" stroke="${P.ochre}" stroke-opacity=".35" stroke-width="1.500"/>`;
    folds += `<rect x="0" y="400" width="${W}" height="70" fill="url(#ft)"/><rect x="0" y="470" width="${W}" height="46" fill="url(#fb)"/><path d="M0 470H${W}" stroke="${P.ochre}" stroke-opacity=".35" stroke-width="1.500"/>`;
    const fade = (id, dir, c, o0, o1) => `<linearGradient id="${id}" ${dir}><stop offset="0" stop-color="${c}" stop-opacity="${o0}"/><stop offset="1" stop-color="${c}" stop-opacity="${o1}"/></linearGradient>`;
    const across = 'x1="0" x2="1" y1="0" y2="0"', down = 'x1="0" x2="0" y1="0" y2="1"';
    return `<defs><clipPath id="c"><path d="${edge}Z"/></clipPath>${fade("fl", across, "#ffffff", 0, .2)}${fade("fr", across, P.umber, .22, 0)}${fade("ft", down, "#ffffff", 0, .16)}${fade("fb", down, P.umber, .18, 0)}`
        + `<radialGradient id="v" cx=".5" cy=".5" r=".72"><stop offset=".55" stop-color="${P.ochre}" stop-opacity="0"/><stop offset="1" stop-color="${P.ochre}" stop-opacity=".5"/></radialGradient></defs>`
        + `<path d="${edge}Z" transform="translate(0 7)" fill="${dark}" opacity=".45"/><g clip-path="url(#c)"><rect width="${W}" height="${H}" fill="${land}"/>${a}${folds}<rect width="${W}" height="${H}" fill="url(#v)"/></g><path d="${edge}Z" fill="none" stroke="${mix(P.cream, light, .6)}" stroke-width="3"/>`;
}

// --- out --------------------------------------------------------------------------------------------------------------
const jobs = [];
const add = (name, view, w, h, body) => jobs.push({ name, w, h, svg: `<svg xmlns="http://www.w3.org/2000/svg" viewBox="${view}" width="${w}" height="${h}">${body}</svg>` });
for (const n in icons) add(n, "-54 -54 108 108", 160, 160, icons[n]);
for (const n in plates) add("Plate_" + n, "-60 -60 120 120", 192, 192, plates[n]);
add("Glow", "-60 -60 120 120", 192, 192, glow);
add("Ring", "-60 -60 120 120", 192, 192, ring);
add("Hub", "-60 -60 120 120", 256, 256, hub);
add("Paper", "0 0 1640 940", 2048, 1172, paper());

// The needs in the corner of the screen: a dark shape, and the same in light that the game cuts off from above.
const needs = {
    Food: [P.terra, "M-32 40C-40 40 -42 30 -36 26L-16 7C-22 -12 -10 -40 16 -41C38 -41 46 -18 34 -2C24 11 6 16 -7 14L-25 33C-23 40 -28 43 -32 40Z", (a, b) => `<path d="M-39 33C-41 27 -36 25 -33 27C-36 21 -28 18 -25 23L-16 14L-8 21L-18 31C-13 34 -17 42 -23 39C-22 44 -32 46 -33 39C-36 40 -39 37 -39 33Z" fill="${a}"/><path d="M8 -29C16 -34 27 -31 30 -21" fill="none" stroke="${b}" stroke-width="6" stroke-linecap="round"/>`],
    Water: [mix(P.sage, "#ffffff", .12), "M0 -46C14 -24 32 -8 32 14A32 31 0 0 1 -32 14C-32 -8 -14 -24 0 -46Z", (a, b) => `<path d="M-19 14C-19 25 -11 31 -3 32" fill="none" stroke="${b}" stroke-width="7" stroke-linecap="round"/>`],
    Toilet: [P.cream, "M-16 -40H18C32 -40 40 -28 40 -14V42L31 36L22 42L13 36L4 42V12H-16C-30 12 -40 0 -40 -14C-40 -28 -30 -40 -16 -40Z", (a, b) => `<ellipse cx="-16" cy="-14" rx="24" ry="26" fill="${a}"/><ellipse cx="-16" cy="-14" rx="9" ry="10.500" fill="${b}"/>`]
};
for (const [n, [c, p, more]] of Object.entries(needs)) {
    const rim = `<path d="${p}" fill="${dark}" stroke="${dark}" stroke-width="13" stroke-linejoin="round"/>`;
    add("Need_" + n, "-54 -54 108 108", 128, 128, `<g opacity=".82">${rim}</g>`);
    add("Need_" + n + "_Full", "-54 -54 108 108", 128, 128, `<path d="${p}" fill="${c}"/>` + more(mix(c, light, .72), n == "Toilet" ? dark : mix(c, "#ffffff", .5)));
}

const tmp = fs.mkdtempSync(path.join(os.tmpdir(), "skillmap-")), page = path.join(tmp, "page.html");
fs.writeFileSync(page, `<body><script>const jobs=${JSON.stringify(jobs)};
Promise.all(jobs.map(j=>new Promise((ok,no)=>{const i=new Image();i.onload=()=>{const c=document.createElement("canvas");c.width=j.w;c.height=j.h;c.getContext("2d").drawImage(i,0,0,j.w,j.h);ok("@@"+j.name+"="+c.toDataURL("image/png")+"@@")};i.onerror=()=>ok("@@BAD "+j.name+"@@");i.src="data:image/svg+xml;charset=utf-8,"+encodeURIComponent(j.svg)}))).then(r=>document.body.textContent=r.join("\\n"))</script>`);
const dom = execFileSync(BROWSER, ["--headless=new", "--disable-gpu", "--no-first-run", "--user-data-dir=" + path.join(tmp, "profile"), "--virtual-time-budget=20000", "--dump-dom", "file:///" + page.replace(/\\/g, "/")], { maxBuffer: 1 << 28, stdio: ["ignore", "pipe", "ignore"] }).toString();
if (dom.includes("@@BAD")) throw new Error(dom.match(/@@BAD [^@]*/g).join(", "));
fs.mkdirSync(OUT, { recursive: true });
let n = 0;
for (const m of dom.matchAll(/@@(\w+)=data:image\/png;base64,([^@]+)@@/g)) { fs.writeFileSync(path.join(OUT, m[1] + ".png"), Buffer.from(m[2], "base64")); n++; }
console.log(`${n} of ${jobs.length} pictures`);
try { fs.rmSync(tmp, { recursive: true, force: true, maxRetries: 5, retryDelay: 200 }); } catch { }
if (n !== jobs.length) process.exit(1);
