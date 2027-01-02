using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Yol
{
    /// The ground around the players, made while they travel from the plan in Country.cs: in squares of 200 m that are worked
    /// out on other threads (LandJobs.cs) before the fog lets anyone see them, and thrown away behind. Farther out stand
    /// coarse squares without trees, and beyond those is only fog.
    [DefaultExecutionOrder(-2000)]
    public class Land : MonoBehaviour
    {
        public static Land Instance { get; private set; }

        /// What stands on the ground, one for each PropKind.
        public GameObject[] Kinds;
        public Material Ground, Foliage;
        /// The eyes of whoever plays here.
        public Transform Eye;
        /// Five tones of grass, each with the colours of the five corners of a blade.
        public Color32[] Blades;
        [Tooltip("Metres around the eyes, and around other players and the truck, where the ground is whole")]
        public float Near = 400, Others = 130;
        [Tooltip("Metres around the eyes where the coarse ground stands. The fog has to be thick before it ends")]
        public float Horizon = 560;
        [Tooltip("Metres where the road's bumps are still drawn, and where grass still grows")]
        public float Detailed = 130, Grass = 95;

        public const int Wide = 200; // metres of a square
        const float Keep = 90;       // metres beyond that before a square is dropped, so nothing flickers at the edge
        const int Plots = 8, PerFrame = 14, NearAtOnce = 3, FarAtOnce = 4;

        enum Stage { Planned, Growing, Baking, Ready }

        class Piece
        {
            public int X, Z;
            public bool Far;
            public Stage Stage;
            public float Away;

            // while it is being made
            public Task<Country.Plan> Plan;
            public JobHandle Work;
            public Field Field;
            public NativeList<Corner> Corners;
            public NativeList<int> Faces;
            public NativeArray<int> Counts;
            public NativeArray<Stand> Stands;
            public NativeList<Thing> NewThings;
            public NativeList<Tuft> NewTufts;

            public Mesh Mesh, Solid;
            public Texture2D Picture;
            public Material Material;
            public Renderer Shown;
            public GameObject Root;
            public Thing[] Things;
            public int Placed;
            public Tuft[] Tufts;
            /// Tufts of each plot of 25 m, and the plots that are out.
            public List<int>[] Plot;
            public GameObject[] Grown;

            public bool Ready => Stage == Stage.Ready;
            public bool Whole => Ready && (Far || Placed >= Things.Length);
            public Vector3 Foot => new WorldPoint { X = (double)X * Wide, Z = (double)Z * Wide }.Local;
        }

        readonly Dictionary<Vector2Int, Piece> near = new(), far = new();
        readonly List<Piece> gone = new();
        float nextLook;
        Paints paints;

        public Country Country { get; private set; }

        void Awake()
        {
            Instance = this;
            Origin.Reset();
            paints = Paints.Mix();
            Origin.Moved += Moved;
        }

        void OnDestroy()
        {
            Origin.Moved -= Moved;
            Close();
        }

        /// Another country, from this number on. What belonged to the last one goes.
        public void Begin(int seed)
        {
            if (Country != null && Country.Seed == seed) return;
            Close();
            Country = new Country(seed);
            nextLook = 0;
        }

        void Close()
        {
            foreach (var p in near.Values) Drop(p);
            foreach (var p in far.Values) Drop(p);
            near.Clear();
            far.Clear();
            Country = null;
        }

        /// The squares hang on this object and came along, but their materials count in Unity's coordinates.
        void Moved(Vector3 by)
        {
            foreach (var p in near.Values) if (p.Material) Lay(p);
            foreach (var p in far.Values) if (p.Material) Lay(p);
        }

        void FixedUpdate()
        {
            if (Country != null) Origin.Follow(Player.Local ? Player.Local.transform.position : Eye.position);
        }

        // --- which squares ------------------------------------------------------------------------------------------

        void Update()
        {
            if (Country == null) return;
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + .2f;
                Look();
            }
            Work(near, NearAtOnce);
            Work(far, FarAtOnce);
            Plant();
            Piece bare = null;
            foreach (var p in near.Values)
                if (p.Ready && p.Placed < p.Things.Length && (bare == null || p.Away < bare.Away)) bare = p;
            if (bare != null) Place(bare, PerFrame);
        }

        /// One step further with what is being made, then the nearest of those that wait. At most one square is finished in a frame.
        void Work(Dictionary<Vector2Int, Piece> all, int atOnce)
        {
            int busy = 0;
            bool done = false;
            Piece next = null;
            foreach (var p in all.Values)
            {
                if (p.Ready) continue;
                if (p.Plan == null) { if (next == null || p.Away < next.Away) next = p; continue; }
                busy++;
                if (!done) done = Step(p, false);
            }
            if (next != null && busy < atOnce) Ask(next);
        }

        void Look()
        {
            gone.Clear();
            foreach (var p in near.Values) p.Away = float.MaxValue;
            foreach (var p in far.Values) p.Away = float.MaxValue;
            Around(near, Eye.position, Near, false);
            foreach (var one in Player.All) if (one) Around(near, one.transform.position, Others, false);
            foreach (var car in GameSession.Cars) if (car) Around(near, car.transform.position, Others, false);
            Around(far, Eye.position, Horizon, true);
            Forget(near);
            Forget(far);
            foreach (var p in near.Values)
                if (p.Ready) p.Shown.forceMeshLod = (short)(Distance(p.X, p.Z, WorldPoint.Of(Eye.position)) < Detailed ? 0 : 1);
        }

        /// Away: metres from where a square begins to matter, below 0 when it does.
        void Around(Dictionary<Vector2Int, Piece> all, Vector3 local, float reach, bool distant)
        {
            var at = WorldPoint.Of(local);
            int x0 = Square(at.X - reach - Keep), x1 = Square(at.X + reach + Keep), z0 = Square(at.Z - reach - Keep), z1 = Square(at.Z + reach + Keep);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    float away = Distance(x, z, at) - reach;
                    var key = new Vector2Int(x, z);
                    if (all.TryGetValue(key, out var p)) p.Away = Mathf.Min(p.Away, away);
                    else if (away < 0) all[key] = new Piece { X = x, Z = z, Far = distant, Away = away };
                }
        }

        void Forget(Dictionary<Vector2Int, Piece> all)
        {
            gone.Clear();
            foreach (var p in all.Values) if (p.Away > Keep) gone.Add(p);
            foreach (var p in gone)
            {
                Drop(p);
                all.Remove(new Vector2Int(p.X, p.Z));
            }
        }

        static int Square(double v) => (int)Math.Floor(v / Wide);

        static float Distance(int x, int z, WorldPoint at)
        {
            double dx = at.X - Math.Clamp(at.X, (double)x * Wide, (x + 1.0) * Wide), dz = at.Z - Math.Clamp(at.Z, (double)z * Wide, (z + 1.0) * Wide);
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// Whether something at this point belongs to the ground that is out, or is about to: below 0 yes, above 90 no more.
        public float Away(WorldPoint at)
        {
            Vector3 p = at.Local;
            float Flat(Vector3 o) => new Vector2(o.x - p.x, o.z - p.z).magnitude;
            float away = Flat(Eye.position) - Near;
            foreach (var one in Player.All) if (one) away = Mathf.Min(away, Flat(one.transform.position) - Others - 60);
            foreach (var car in GameSession.Cars) if (car) away = Mathf.Min(away, Flat(car.transform.position) - Others - 60);
            return away;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hooks: squares that were not there in time, squares that are out, and whether anything is still on its way.
        public int DevForced { get; private set; }
        public int DevOut { get { int n = 0; foreach (var p in near.Values) if (p.Ready) n++; return n; } }
        public bool DevBusy
        {
            get
            {
                Look();
                foreach (var p in near.Values) if (!p.Whole) return true;
                foreach (var p in far.Values) if (!p.Ready) return true;
                return false;
            }
        }
        /// Distance from the eyes to the nearest square that is missing or still bare.
        public float DevHole
        {
            get
            {
                float least = float.MaxValue;
                foreach (var p in near.Values) if (!p.Whole) least = Mathf.Min(least, Distance(p.X, p.Z, WorldPoint.Of(Eye.position)));
                return least;
            }
        }
#endif

        /// There must be ground here right now, whatever it costs: somebody is about to stand on it.
        public void Hold(Vector3 local, float room = 12)
        {
            if (Country == null) return;
            var at = WorldPoint.Of(local);
            int x0 = Square(at.X - room), x1 = Square(at.X + room), z0 = Square(at.Z - room), z1 = Square(at.Z + room);
            bool missing = false;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++) missing |= !(near.TryGetValue(new Vector2Int(x, z), out var p) && p.Ready) && Distance(x, z, at) <= room;
            if (missing)
            {
                var wait = new List<Piece>();
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        if (Distance(x, z, at) > room) continue;
                        var key = new Vector2Int(x, z);
                        if (!near.TryGetValue(key, out var p)) near[key] = p = new Piece { X = x, Z = z };
                        if (p.Ready) continue;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                        DevForced++;
#endif
                        if (p.Plan == null) Ask(p);
                        wait.Add(p);
                    }
                // all of them side by side, then one after the other
                foreach (var p in wait) if (p.Stage == Stage.Planned) Grow(p);
                foreach (var p in wait)
                {
                    while (!p.Ready) Step(p, true);
                    Place(p, p.Things.Length); // walls and trees too
                }
                Physics.SyncTransforms();
            }
            if (Station.Instance) Station.Instance.Hold(at, room);
        }

        // --- one square ---------------------------------------------------------------------------------------------

        void Ask(Piece p)
        {
            var country = Country;
            p.Stage = Stage.Planned;
            p.Plan = Task.Run(() => country.PlanOf(p.X, p.Z, Wide));
        }

        static NativeArray<T> Kept<T>(List<T> list) where T : unmanaged
        {
            var a = new NativeArray<T>(list.Count, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < a.Length; i++) a[i] = list[i];
            return a;
        }

        /// Starts the jobs that make a square from its plan.
        void Grow(Piece p)
        {
            var plan = p.Plan.Result;
            int n = p.Far ? 16 : 64, all = (n + 3) * (n + 3), seed = Country.Seed;
            double x = (double)p.X * Wide, z = (double)p.Z * Wide;
            NativeArray<T> Grid<T>() where T : unmanaged => new(all, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            p.Field = new Field
            {
                N = n, Cell = Wide / (float)n,
                Segs = Kept(plan.Segs), Pads = Kept(plan.Pads), Holes = Kept(plan.Holes), Humps = Kept(plan.Humps), Ways = Kept(plan.Ways), Pastures = Kept(plan.Pastures),
                H = Grid<float>(), Gx = Grid<float>(), Gz = Grid<float>(), Edge = Grid<float>(), Built = Grid<float>(), Lot = Grid<float>(), Close = Grid<int3>(),
                Hills = new HillNoise(seed, x, z),
                Range = new Noise(seed, 21, 900, 2, x, z), Peaks = new Noise(seed, 24, 230, 3, x, z),
                Fine = new Noise(seed, 120, 1.9, 2, x, z), Broad = new Noise(seed, 130, 6.5, 2, x, z), Slow = new Noise(seed, 140, 14, 2, x, z)
            };
            p.Corners = new NativeList<Corner>(p.Far ? 400 : 24000, Allocator.Persistent);
            p.Faces = new NativeList<int>(p.Far ? 2000 : 120000, Allocator.Persistent);
            p.Counts = new NativeArray<int>(3, Allocator.Persistent);
            p.NewThings = new NativeList<Thing>(p.Far ? 1 : 400, Allocator.Persistent);
            p.NewTufts = new NativeList<Tuft>(p.Far ? 1 : 6500, Allocator.Persistent);
            p.Stands = Kept(plan.Stands);

            var grid = new GridJob { Field = p.Field }.Schedule();
            var mesh = new MeshJob { Field = p.Field, Far = p.Far, Corners = p.Corners, Faces = p.Faces, Counts = p.Counts }.Schedule(grid);
            Noise woods = new(seed, 91, 60, 2, x, z), thick = new(seed, 92, 700, 2, x, z);
            var scatter = grid;
            if (!p.Far)
                scatter = new ScatterJob
                {
                    Field = p.Field, Stands = p.Stands, Woods = woods, Thick = thick, Grass = new Noise(seed, 77, 17, 2, x, z),
                    Dice = Country.Dice(p.X, p.Z, 7), Wide = Wide, Things = p.NewThings, Tufts = p.NewTufts
                }.Schedule(grid);

            int size = p.Far ? 64 : plan.ToRoad < 25 ? 1024 : plan.ToRoad < 110 ? 512 : 256;
            p.Picture = new Texture2D(size, size, TextureFormat.RGBA32, true, false, true) { name = "Ground", wrapMode = TextureWrapMode.Clamp, anisoLevel = 4 };
            var picture = p.Picture.GetRawTextureData<Color32>();
            var paint = new PaintJob
            {
                Field = p.Field, C = paints, Size = size, Wide = Wide, Far = p.Far, Picture = picture, Woods = woods, Thick = thick,
                Jitter = new Noise(seed, 40, 3.2, 3, x, z), Big = new Noise(seed, 50, 48, 3, x, z), Mid = new Noise(seed, 60, 11, 3, x, z)
            }.Schedule(size, 16, grid);
            var shade = new ShadeJob { Things = p.NewThings, Dark = paints.Dark, Size = size, Wide = Wide, Picture = picture }.Schedule(JobHandle.CombineDependencies(paint, scatter));
            p.Work = JobHandle.CombineDependencies(mesh, shade);
            JobHandle.ScheduleBatchedJobs();
            p.Stage = Stage.Growing;
        }

        /// True when something big was done on this thread, so the rest of it waits for the next frame.
        bool Step(Piece p, bool now)
        {
            switch (p.Stage)
            {
                case Stage.Planned:
                    if (!now && !p.Plan.IsCompleted) return false;
                    Grow(p);
                    return true;
                case Stage.Growing:
                    if (!now && !p.Work.IsCompleted) return false;
                    p.Work.Complete();
                    Harvest(p);
                    return true;
                case Stage.Baking:
                    if (!now && !p.Work.IsCompleted) return false;
                    p.Work.Complete();
                    Show(p);
                    return true;
                default:
                    return false;
            }
        }

        /// From the jobs to Unity's own objects.
        void Harvest(Piece p)
        {
            p.Picture.Apply(false, true);
            p.Mesh = new Mesh { name = "Ground" };
            int surface = p.Counts[0], skirt = p.Counts[1], simple = p.Counts[2];
            Fill(p.Mesh, p, p.Faces.Length);
            if (simple > 0)
            {
                p.Mesh.lodCount = 2;
                p.Mesh.SetLod(0, 0, new MeshLodRange(0u, (uint)(surface + skirt)));
                p.Mesh.SetLod(0, 1, new MeshLodRange((uint)(surface + skirt), (uint)simple));
            }
            p.Mesh.UploadMeshData(true);
            if (!p.Far)
            {
                p.Things = p.NewThings.AsArray().ToArray();
                p.Tufts = p.NewTufts.AsArray().ToArray();
                p.Solid = new Mesh { name = "Solid ground" };
                Fill(p.Solid, p, surface);
            }
            Dispose(p);
            if (p.Far) { Show(p); return; }
            p.Work = new BakeJob { Mesh = p.Solid.GetEntityId() }.Schedule();
            JobHandle.ScheduleBatchedJobs();
            p.Stage = Stage.Baking;
        }

        static void Fill(Mesh m, Piece p, int count)
        {
            const MeshUpdateFlags quick = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
            m.SetVertexBufferParams(p.Corners.Length, new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4));
            m.SetVertexBufferData(p.Corners.AsArray(), 0, 0, p.Corners.Length, 0, quick);
            m.SetIndexBufferParams(count, IndexFormat.UInt32);
            m.SetIndexBufferData(p.Faces.AsArray(), 0, 0, count, quick);
            m.SetSubMesh(0, new SubMeshDescriptor(0, count)); // has to span both versions
            m.RecalculateBounds();
        }

        static void Dispose(Piece p)
        {
            if (!p.Corners.IsCreated) return;
            p.Corners.Dispose(); p.Faces.Dispose(); p.Counts.Dispose(); p.Stands.Dispose(); p.NewThings.Dispose(); p.NewTufts.Dispose();
            var f = p.Field;
            f.Segs.Dispose(); f.Pads.Dispose(); f.Holes.Dispose(); f.Humps.Dispose(); f.Ways.Dispose(); f.Pastures.Dispose();
            f.H.Dispose(); f.Gx.Dispose(); f.Gz.Dispose(); f.Edge.Dispose(); f.Built.Dispose(); f.Lot.Dispose(); f.Close.Dispose();
            p.Field = default;
            p.Plan = Done;
        }

        static readonly Task<Country.Plan> Done = Task.FromResult<Country.Plan>(null);

        void Show(Piece p)
        {
            p.Material = new Material(Ground) { name = "Ground" };
            p.Material.SetTexture(MapId, p.Picture);
            Lay(p);
            p.Shown = Show(p.Far ? $"Far {p.X} {p.Z}" : $"Ground {p.X} {p.Z}", p.Mesh, p.Material, transform);
            p.Root = p.Shown.gameObject;
            p.Root.transform.position = p.Foot;
            p.Stage = Stage.Ready;
            var key = new Vector2Int(p.X, p.Z);
            if (p.Far)
            {
                p.Shown.enabled = !(near.TryGetValue(key, out var whole) && whole.Ready);
                return;
            }
            // on its own: beside a renderer a new collider first takes that one's mesh, which can no longer be read
            var solid = new GameObject(p.Root.name);
            solid.transform.SetParent(p.Root.transform, false);
            solid.AddComponent<MeshCollider>().sharedMesh = p.Solid;
            p.Placed = 0;
            p.Plot = new List<int>[Plots * Plots];
            p.Grown = new GameObject[Plots * Plots];
            for (int i = 0; i < p.Tufts.Length; i++)
            {
                int2 c = math.clamp((int2)(p.Tufts[i].At.xz / Wide * Plots), 0, Plots - 1);
                (p.Plot[c.y * Plots + c.x] ??= new List<int>()).Add(i);
            }
            if (far.TryGetValue(key, out var coarse) && coarse.Ready) coarse.Shown.enabled = false;
        }

        void Drop(Piece p)
        {
            p.Work.Complete();
            Dispose(p);
            if (p.Root) Destroy(p.Root);
            if (p.Grown != null) foreach (var g in p.Grown) if (g) Destroy(g.GetComponent<MeshFilter>().sharedMesh);
            foreach (var o in new UnityEngine.Object[] { p.Mesh, p.Solid, p.Material, p.Picture }) if (o) Destroy(o);
            if (!p.Far && far.TryGetValue(new Vector2Int(p.X, p.Z), out var coarse) && coarse.Ready) coarse.Shown.enabled = true;
        }

        void Place(Piece p, int count)
        {
            for (int end = Mathf.Min(p.Things.Length, p.Placed + count); p.Placed < end; p.Placed++)
            {
                var t = p.Things[p.Placed];
                var g = Instantiate(Kinds[t.Kind], p.Root.transform);
                g.transform.SetLocalPositionAndRotation(t.At, Quaternion.Euler(0, t.Yaw, 0));
                g.transform.localScale = Vector3.one * t.Scale;
            }
        }

        static void Lay(Piece p) => p.Material.SetVector(PlaceId, new Vector4(p.Foot.x, p.Foot.z, 1f / Wide, 0));

        static readonly int MapId = Shader.PropertyToID("_Map"), PlaceId = Shader.PropertyToID("_Place");

        static Renderer Show(string name, Mesh mesh, Material material, Transform parent)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off; // the slopes are too gentle to shade the valley, and the ground is most of the triangles
            return r;
        }

        // --- grass --------------------------------------------------------------------------------------------------

        /// One plot in a frame: the nearest that is missing. Those left behind go.
        void Plant()
        {
            const float side = Wide / (float)Plots;
            float best = Grass + side;
            Piece where = null;
            int which = 0;
            Vector3 eye = Eye.position;
            foreach (var p in near.Values)
            {
                if (!p.Ready) continue;
                Vector3 corner = p.Root.transform.position;
                if (Mathf.Abs(corner.x + Wide / 2f - eye.x) > Wide / 2f + Grass + 3 * side || Mathf.Abs(corner.z + Wide / 2f - eye.z) > Wide / 2f + Grass + 3 * side) continue;
                for (int i = 0; i < p.Plot.Length; i++)
                {
                    if (p.Plot[i] == null) continue;
                    float x = corner.x + (i % Plots + .5f) * side - eye.x, z = corner.z + (i / Plots + .5f) * side - eye.z;
                    float away = Mathf.Sqrt(x * x + z * z);
                    if (!p.Grown[i] && away < best) (best, where, which) = (away, p, i);
                    else if (p.Grown[i] && away > Grass + 2.5f * side)
                    {
                        Destroy(p.Grown[i].GetComponent<MeshFilter>().sharedMesh);
                        Destroy(p.Grown[i]);
                        p.Grown[i] = null;
                    }
                }
            }
            if (where != null) where.Grown[which] = Grow(where, which);
        }

        static readonly List<Vector3> at = new(), up = new();
        static readonly List<Color32> colours = new();
        static readonly List<int> faces = new();

        GameObject Grow(Piece p, int plot)
        {
            at.Clear(); up.Clear(); colours.Clear(); faces.Clear();
            Vector3 middle = (Vector3)p.Tufts[p.Plot[plot][0]].At;
            foreach (int n in p.Plot[plot])
            {
                var t = p.Tufts[n];
                var dice = new Unity.Mathematics.Random((uint)(n * 7919 + (p.X & 1023) * 31 + (p.Z & 1023) * 1031 + 1));
                for (int b = 0; b < 6; b++)
                {
                    float a = dice.NextFloat(6.28f), r = dice.NextFloat(.02f, .16f) * t.Scale, tall = dice.NextFloat(.16f, .34f) * t.Scale, lean = dice.NextFloat(.04f, .15f) * t.Scale;
                    Vector3 o = new(Mathf.Cos(a), 0, Mathf.Sin(a)), s = new Vector3(-o.z, 0, o.x) * (.027f * t.Scale), root = (Vector3)t.At - middle + o * r;
                    int i = at.Count;
                    at.Add(root - s);
                    at.Add(root + s);
                    at.Add(root + s * .7f + o * (lean * .4f) + Vector3.up * (tall * .6f));
                    at.Add(root - s * .7f + o * (lean * .4f) + Vector3.up * (tall * .6f));
                    at.Add(root + o * lean + Vector3.up * tall);
                    for (int k = 0; k < 5; k++)
                    {
                        up.Add(Vector3.up);
                        colours.Add(Blades[t.Tone * 5 + k]);
                    }
                    faces.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3, i + 3, i + 2, i + 4 });
                }
            }
            var mesh = new Mesh { name = "Grass" };
            mesh.SetVertices(at);
            mesh.SetNormals(up);
            mesh.SetColors(colours);
            mesh.SetTriangles(faces, 0);
            mesh.UploadMeshData(true);
            var shown = Show("Grass", mesh, Foliage, p.Root.transform);
            shown.transform.localPosition = middle;
            Hide(shown.gameObject, Grass, shown);
            return shown.gameObject;
        }

        // --- also for the scene builder -------------------------------------------------------------------------------

        public const float ViewAngle = 68;

        /// Fades these out over the last fifth of a distance in metres.
        public static void Hide(GameObject g, float distance, params Renderer[] what)
        {
            var group = g.AddComponent<LODGroup>();
            group.fadeMode = LODFadeMode.CrossFade;
            group.SetLODs(new[] { new LOD(.5f, what) });
            group.RecalculateBounds();
            // Sizes are shares of the screen's height. The fade is a share of what lies between this one and the whole screen.
            float gone = Mathf.Min(.7f, group.size * g.transform.lossyScale.x / (2 * distance * Mathf.Tan(ViewAngle / 2 * Mathf.Deg2Rad)) * QualitySettings.lodBias);
            group.SetLODs(new[] { new LOD(gone, what) { fadeTransitionWidth = gone * .25f / (1 - gone) } });
        }
    }
}
