using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Yol
{
    /// Pictures of the skill map, made by ArtSource/skillmap.js. In the order of the Skill and Branch enums.
    [Serializable]
    public class SkillArt
    {
        public Texture2D[] Icons;
        /// Known, open and far away, for each branch.
        public Texture2D[] Plates;
        public Texture2D Glow, Ring, Hub, Paper;
        public AudioSource Voice;
        public AudioClip Learned;
    }

    /// The page with the skills: a road map with the truck in the middle. Each branch is a road out of it and each skill
    /// a stop on that road, an icon on the shape of its branch. What a skill does is told on a card next to it, only
    /// while the pointer is there. Learning paves the road to it.
    public class SkillBook
    {
        const float Wide = 1640, High = 940, CardWide = 340;
        const float PaveSeconds = .4f, PunchSeconds = .45f, OpenSeconds = .16f;
        static readonly Vector2 Middle = new(820, 480);
        static readonly Vector2[] At =
        {
            new(600, 365), new(500, 190), new(392, 392), new(285, 185), new(172, 350),
            new(1040, 365), new(1140, 190), new(1248, 392), new(1355, 185), new(1468, 350),
            new(600, 605), new(392, 588), new(505, 780), new(172, 640), new(290, 810),
            new(1040, 605), new(1248, 588), new(1135, 780), new(1468, 640), new(1350, 810)
        };
        static readonly Vector2[] Signs = { new(640, 216), new(840, 216), new(640, 686), new(840, 686) };
        /// The first of a branch, the two after it, and the two at the ends of the roads.
        static readonly float[] Sizes = { 122, 110, 110, 132, 132 };
        static readonly Color[] Colours = { Palette.Rust, Palette.Gold, Palette.Olive, Palette.Teal };

        class Node
        {
            public Skill Skill;
            public int Branch;
            public Button Button;
            public VisualElement Plate, Icon, Glow, Ring;
            public Vector2[] Road;
            public float Paved, Punch = 1;  // 0..1 each, 1 is done
            public int State = -1;          // 0 known, 1 open, 2 far
        }

        class Sign { public VisualElement Box, Fill; public Label Points; }

        readonly SkillArt art;
        readonly Button close;
        readonly VisualElement page, sheet, roads, card, strip;
        readonly Label cardName, cardText, cardState;
        readonly Node[] nodes = new Node[Skills.Branches * Skills.PerBranch];
        readonly Sign[] signs = new Sign[Skills.Branches];
        int shown = -1;         // a skill, or a branch from 100 on
        float opened;
        bool fresh;

        public bool Open { get; private set; }
        /// Where a gamepad starts.
        public Button First => nodes[0].Button;

        public SkillBook(VisualElement root, SkillArt art)
        {
            this.art = art;
            page = root.Q("book");
            sheet = root.Q("bookSheet");
            sheet.style.backgroundImage = art.Paper;
            sheet.Insert(0, roads = Box("map__roads"));
            roads.generateVisualContent += DrawRoads;
            var hub = Picture("map__hub", art.Hub);
            Put(hub, Middle, 190);
            sheet.Add(hub);
            for (int b = 0; b < Skills.Branches; b++) sheet.Add(MakeSign(b));
            for (int i = 0; i < nodes.Length; i++) MakeNode(i);
            card = root.Q("bookCard");
            strip = root.Q("bookStrip");
            (cardName, cardText, cardState) = (root.Q<Label>("bookName"), root.Q<Label>("bookText"), root.Q<Label>("bookState"));
            card.BringToFront();
            close = root.Q<Button>("bookClose");
            close.clicked += () => Set(false);
        }

        void MakeNode(int i)
        {
            var skill = (Skill)i;
            var n = nodes[i] = new Node { Skill = skill, Branch = (int)Skills.BranchOf(skill) };
            float size = Sizes[i % Skills.PerBranch];
            n.Road = Road(Skills.Before(skill) is { } b ? At[(int)b] : Middle, At[i], (i % 2 == 0 ? 1 : -1) * (At[i].x < Middle.x ? 1 : -1));
            n.Glow = Picture("node__glow", art.Glow);
            n.Ring = Picture("node__glow", art.Ring);
            n.Button = new Button(() => Choose(n));
            n.Button.AddToClassList("node");
            n.Button.Add(n.Plate = Picture("node__plate", null));
            n.Button.Add(n.Icon = Picture("node__icon", art.Icons[i]));
            n.Button.RegisterCallback<PointerEnterEvent>(_ => shown = i);
            n.Button.RegisterCallback<PointerLeaveEvent>(_ => { if (shown == i) shown = -1; });
            n.Button.RegisterCallback<FocusInEvent>(_ => shown = i);
            n.Button.RegisterCallback<FocusOutEvent>(_ => { if (shown == i) shown = -1; });
            Put(n.Glow, At[i], size * 1.5f);
            Put(n.Ring, At[i], size);
            Put(n.Button, At[i], size);
            sheet.Add(n.Glow);
            sheet.Add(n.Button);
            sheet.Add(n.Ring);
        }

        VisualElement MakeSign(int b)
        {
            var s = signs[b] = new Sign { Box = Box("sign"), Fill = Box("sign__fill"), Points = new Label() };
            s.Box.style.left = Signs[b].x;
            s.Box.style.top = Signs[b].y;
            s.Box.style.backgroundColor = Color.Lerp(Colours[b], Palette.Tone(Palette.Ink, -2), .25f);
            var name = new Label(Skills.BranchInfo[b].Name);
            name.AddToClassList("sign__name");
            var bar = Box("sign__bar");
            bar.Add(s.Fill);
            s.Points.AddToClassList("sign__points");
            s.Box.Add(name);
            s.Box.Add(bar);
            s.Box.Add(s.Points);
            s.Box.pickingMode = PickingMode.Position;
            s.Box.RegisterCallback<PointerEnterEvent>(_ => shown = 100 + b);
            s.Box.RegisterCallback<PointerLeaveEvent>(_ => { if (shown == 100 + b) shown = -1; });
            return s.Box;
        }

        static VisualElement Box(string style)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList(style);
            return e;
        }

        static VisualElement Picture(string style, Texture2D picture)
        {
            var e = Box(style);
            if (picture) e.style.backgroundImage = picture;
            return e;
        }

        static void Put(VisualElement e, Vector2 middle, float size)
        {
            e.style.left = middle.x - size / 2;
            e.style.top = middle.y - size / 2;
            e.style.width = e.style.height = size;
        }

        // --- roads ----------------------------------------------------------------------------------------------------

        /// An S from one stop to the next, as points the same distance apart.
        static Vector2[] Road(Vector2 a, Vector2 b, float bend)
        {
            Vector2 d = b - a, off = new Vector2(-d.y, d.x) * (.16f * bend);
            var p = new Vector2[Mathf.RoundToInt(d.magnitude / 7) + 1];
            for (int i = 0; i < p.Length; i++)
            {
                float t = i / (p.Length - 1f);
                p[i] = a + d * t + off * Mathf.Sin(t * 2 * Mathf.PI) * .8f;
            }
            return p;
        }

        void DrawRoads(MeshGenerationContext c)
        {
            var pen = c.painter2D;
            pen.lineCap = LineCap.Round;
            pen.lineJoin = LineJoin.Round;
            foreach (var n in nodes)
            {
                if (n.State == 2) Dashes(pen, n.Road, n.Road.Length, 3.5f, new Color(Palette.Umber.r, Palette.Umber.g, Palette.Umber.b, .5f), 2, 4);
                else if (n.Paved < 1)
                {
                    Line(pen, n.Road, n.Road.Length, 15, Palette.Ochre);
                    Line(pen, n.Road, n.Road.Length, 10, Palette.Tone(Palette.Cream, 1));
                }
            }
            foreach (var n in nodes)
            {
                if (n.Paved <= 0) continue;
                int far = Mathf.Max(2, Mathf.RoundToInt(n.Road.Length * n.Paved));
                Line(pen, n.Road, far, 21, Palette.Tone(Palette.Ink, -2));
                Line(pen, n.Road, far, 15, Colours[n.Branch]);
                Dashes(pen, n.Road, far, 2.5f, Palette.Tone(Palette.Cream, 2), 2, 4);
            }
        }

        static void Line(Painter2D pen, Vector2[] p, int count, float width, Color colour)
        {
            pen.lineWidth = width;
            pen.strokeColor = colour;
            pen.BeginPath();
            pen.MoveTo(p[0]);
            for (int i = 1; i < count; i++) pen.LineTo(p[i]);
            pen.Stroke();
        }

        static void Dashes(Painter2D pen, Vector2[] p, int count, float width, Color colour, int on, int every)
        {
            pen.lineWidth = width;
            pen.strokeColor = colour;
            pen.BeginPath();
            for (int i = 0; i + on < count; i += every)
            {
                pen.MoveTo(p[i]);
                for (int k = 1; k <= on; k++) pen.LineTo(p[i + k]);
            }
            pen.Stroke();
        }

        // --- use --------------------------------------------------------------------------------------------------------

        public void Set(bool open)
        {
            if (open && !Open) (opened, fresh) = (0, true);
            Open = open;
            shown = -1;
        }

        void Choose(Node n)
        {
            shown = (int)n.Skill;
            if (!Player.Local || !Player.Local.Skills.Learn(n.Skill)) return;
            if (art.Voice) art.Voice.PlayOneShot(art.Learned, .45f);
        }

        /// Once a frame.
        public void Show(Skills mine)
        {
            page.EnableInClassList("hidden", !Open);
            if (!Open) return;
            close.text = GameInput.Name("Kapat (Tab)", "Kapat (B)");
            float dt = Time.unscaledDeltaTime;
            opened = Mathf.Min(1, opened + dt / OpenSeconds);
            float room = page.resolvedStyle.width, fit = room > 0 ? Mathf.Min(1, (room - 30) / Wide) : 1, up = 1 - (1 - opened) * (1 - opened);
            sheet.style.opacity = up;
            sheet.style.scale = Vector2.one * (fit * Mathf.Lerp(.95f, 1, up));

            bool redraw = fresh;
            float beat = .5f + .5f * Mathf.Sin(Time.unscaledTime * 3.4f);
            foreach (var n in nodes)
            {
                bool has = mine.Has(n.Skill);
                float was = n.Paved;
                n.Paved = fresh ? has ? 1 : 0 : Mathf.MoveTowards(n.Paved, has ? 1 : 0, dt / PaveSeconds);
                redraw |= n.Paved != was;
                if (was < 1 && n.Paved >= 1 && !fresh) n.Punch = 0; // the road has arrived
                // The next stops open when the road has reached this one.
                bool near = Skills.Before(n.Skill) is not { } b || nodes[(int)b].Paved >= 1;
                int state = has && n.Paved >= 1 ? 0 : has || near ? 1 : 2;
                if (state != n.State)
                {
                    n.State = state;
                    n.Plate.style.backgroundImage = art.Plates[n.Branch * 3 + state];
                    n.Button.EnableInClassList("node--far", state == 2);
                    redraw = true;
                }
                bool ready = !has && near && mine.Points(n.Branch) > 0;
                n.Glow.style.opacity = ready ? .55f + .45f * beat : 0;
                n.Glow.style.scale = Vector2.one * (ready ? .94f + .09f * beat : 1);
                n.Punch = Mathf.Min(1, n.Punch + dt / PunchSeconds);
                n.Ring.style.opacity = n.Punch < 1 ? 1 - n.Punch : 0;
                n.Ring.style.scale = Vector2.one * (1 + .9f * (1 - (1 - n.Punch) * (1 - n.Punch)));
                n.Plate.style.scale = n.Icon.style.scale = Vector2.one * (1 + .22f * Mathf.Sin(n.Punch * Mathf.PI) * (1 - n.Punch * .5f));
            }
            if (redraw) roads.MarkDirtyRepaint();
            fresh = false;

            for (int b = 0; b < Skills.Branches; b++)
            {
                int left = mine.Points(b);
                signs[b].Fill.style.width = Length.Percent(mine.ToNext(b) * 100);
                signs[b].Points.text = left.ToString();
                signs[b].Points.EnableInClassList("hidden", left == 0);
            }
            ShowCard(mine);
        }

        void ShowCard(Skills mine)
        {
            // Out of the way while the road to a new skill is being paved.
            bool paving = shown is >= 0 and < 100 && mine.Has((Skill)shown) && (nodes[shown].Paved < 1 || nodes[shown].Punch < 1);
            card.EnableInClassList("card--on", shown >= 0 && !paving);
            if (shown < 0 || paving) return;
            Vector2 at;
            float away;
            int branch;
            if (shown >= 100)
            {
                branch = shown - 100;
                (at, away) = (Signs[branch] + new Vector2(80, 34), 106);
                (cardName.text, cardText.text) = (Skills.BranchInfo[branch].Name, Skills.BranchInfo[branch].Text);
                int left = mine.Points(branch);
                cardState.text = left > 0 ? left == 1 ? "1 ustalık seçebilirsin" : $"{left} ustalık seçebilirsin"
                    : mine.Level(branch) == Skills.PerBranch ? "Bu yolun sonuna geldin" : $"Sonraki ustalığa %{mine.ToNext(branch) * 100:0}";
                Mark(left > 0 ? "ready" : "far");
            }
            else
            {
                var s = (Skill)shown;
                branch = (int)Skills.BranchOf(s);
                (at, away) = (At[shown], Sizes[shown % Skills.PerBranch] / 2 + 20);
                (cardName.text, cardText.text) = (Skills.InfoOf(s).Name, Skills.InfoOf(s).Text);
                bool has = mine.Has(s), ready = mine.Open(s) && mine.Points(branch) > 0;
                cardState.text = has ? "Bunu biliyorsun" : !mine.Open(s) ? $"Önce: {Skills.InfoOf(Skills.Before(s).Value).Name}"
                    : ready ? $"Öğrenmek için {GameInput.Name("tıkla", "A")}" : $"{Skills.BranchInfo[branch].Name} yolunda biraz daha ilerle (%{mine.ToNext(branch) * 100:0})";
                Mark(has ? "known" : ready ? "ready" : "far");
            }
            strip.style.backgroundColor = Colours[branch];
            bool right = at.x + away + CardWide < Wide - 24;
            float tall = card.resolvedStyle.height is > 0 and var h ? h : 150;
            card.style.left = right ? at.x + away : at.x - away - CardWide;
            card.style.top = Mathf.Clamp(at.y - tall / 2, 24, High - 30 - tall);
        }

        void Mark(string which)
        {
            foreach (var w in new[] { "known", "ready", "far" }) cardState.EnableInClassList("card__state--" + w, w == which);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hook: the pointer over a skill, or over a branch from 100 on, or nowhere.
        public void DevPoint(int at) => shown = at;
        public void DevChoose(Skill s) => Choose(nodes[(int)s]);
#endif
    }
}
