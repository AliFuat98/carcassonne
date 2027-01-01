using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace Yol
{
    /// The ground, in pieces of 200 m that come and go with the players. Written by ArtSource/world.py into Resources/World.
    /// Far away only a coarse version of the hills stands there, with the woods painted on it.
    public class Land : MonoBehaviour
    {
        public static Land Instance { get; private set; }

        /// What stands on the ground, in the order of the numbers in the files.
        public GameObject[] Kinds;
        public Material Ground, Foliage;
        /// The eyes of whoever plays here.
        public Transform Eye;
        /// Five tones of grass, each with the colours of the five corners of a blade.
        public Color32[] Blades;
        public float Size = 1600;
        public int Pieces = 8;
        [Tooltip("Metres around the eyes, and around other players and the truck, where pieces are loaded")]
        public float Near = 330, Others = 130;
        [Tooltip("Metres where the road's bumps are still drawn, and where grass still grows")]
        public float Detailed = 130, Grass = 95;

        const float Keep = 90; // metres beyond that before a piece is dropped, so nothing flickers at the edge
        const int Plots = 8, PerFrame = 14;

        [StructLayout(LayoutKind.Sequential)]
        struct Thing { public Vector3 At; public float Yaw, Scale; public int Kind; }

        [StructLayout(LayoutKind.Sequential)]
        struct Tuft { public Vector3 At; public float Scale; public int Tone; }

        class Piece
        {
            public int X, Z;
            public Renderer Far, Fine;
            public ResourceRequest Shape, Map;
            public Mesh Mesh, Solid;
            public Texture2D Picture;
            public Material Material;
            public GameObject Root;
            public Thing[] Things;
            public int Placed;
            public Tuft[] Tufts;
            /// Tufts of each plot of 25 m, and the plots that are out.
            public List<int>[] Plot;
            public GameObject[] Grown;
            public JobHandle Bake;
            public bool Baking, Ready;
            public float Away;
            public bool Wanted => Ready || Shape != null;
        }

        Piece[] pieces;
        float wide, nextLook;
        Transform scenery;

        void Awake()
        {
            Instance = this;
            Open();
            if (Eye) Hold(Eye.position, 60);
        }

        void OnDestroy() => Close();

        public bool Opened => pieces != null;

        public void Close()
        {
            if (pieces == null) return;
            foreach (var p in pieces)
            {
                if (p.Wanted) Drop(p);
                if (!p.Far) continue;
                Remove(p.Far.GetComponent<MeshFilter>().sharedMesh);
                Remove(p.Far.gameObject);
            }
            pieces = null;
        }

        /// The coarse hills. Also used by the scene builder, which needs ground to put things on.
        public void Open()
        {
            wide = Size / Pieces;
            scenery = transform;
            pieces = new Piece[Pieces * Pieces];
            var far = Painted("Far", -Size / 2, -Size / 2, Size, Resources.Load<Texture2D>("World/Far_map"));
            var file = Resources.Load<TextAsset>("World/Far");
            var data = file.GetData<byte>();
            int from = 0;
            for (int i = 0; i < pieces.Length; i++)
            {
                var p = pieces[i] = new Piece { X = i % Pieces, Z = i / Pieces };
                var mesh = new Mesh { name = "Far" };
                from += Read(data.GetSubArray(from, data.Length - from), mesh, null, out _, out _);
                p.Far = Show("Far " + p.X + " " + p.Z, mesh, far, transform);
            }
            Resources.UnloadAsset(file);
        }

        // --- which pieces -------------------------------------------------------------------------------------------

        void Update()
        {
            if (Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + .2f;
                Look();
            }
            Piece busy = null;
            foreach (var p in pieces)
                if (p.Shape != null && !p.Ready) { busy = p; break; }
            if (busy != null) Step(busy);
            else
            {
                Piece next = null;
                foreach (var p in pieces)
                    if (!p.Wanted && p.Away < 0 && (next == null || p.Away < next.Away)) next = p;
                if (next != null) Ask(next);
            }
            Plant();
            foreach (var p in pieces)
                if (p.Ready && p.Placed < p.Things.Length) { Place(p, PerFrame); break; }
        }

        /// Away: metres from where the piece begins to matter, below 0 when it does.
        void Look()
        {
            foreach (var p in pieces) p.Away = Distance(p, Eye.position) - Near;
            foreach (var one in Player.All) if (one) Matter(one.transform.position);
            foreach (var car in GameSession.Cars) if (car) Matter(car.transform.position);
            foreach (var p in pieces)
            {
                if (p.Ready && p.Away > Keep) Drop(p);
                else if (p.Ready) p.Fine.forceMeshLod = (short)(Distance(p, Eye.position) < Detailed ? 0 : 1);
            }
        }

        void Matter(Vector3 at)
        {
            foreach (var p in pieces) p.Away = Mathf.Min(p.Away, Distance(p, at) - Others);
        }

        float Distance(Piece p, Vector3 at)
        {
            float x = p.X * wide - Size / 2, z = p.Z * wide - Size / 2;
            return new Vector2(at.x - Mathf.Clamp(at.x, x, x + wide), at.z - Mathf.Clamp(at.z, z, z + wide)).magnitude;
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        /// Playtest hooks: pieces that were not there in time, pieces that are out, and whether anything is still on its way.
        public int DevForced { get; private set; }
        public int DevOut { get { int n = 0; foreach (var p in pieces) if (p.Ready) n++; return n; } }
        public bool DevBusy
        {
            get
            {
                Look();
                foreach (var p in pieces) if (p.Away < 0 && !p.Ready || p.Ready && p.Placed < p.Things.Length) return true;
                return false;
            }
        }
#endif

        /// There must be ground here right now, whatever it costs: somebody is about to stand on it.
        public void Hold(Vector3 at, float room = 12)
        {
            foreach (var p in pieces)
            {
                if (p.Ready || Distance(p, at) > room) continue;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                DevForced++;
#endif
                if (!p.Wanted) Ask(p);
                while (!p.Ready) Step(p, true);
                Place(p, p.Things.Length); // walls and trees too
                Physics.SyncTransforms();
            }
        }

        // --- one piece ----------------------------------------------------------------------------------------------

        static void Ask(Piece p)
        {
            p.Shape = Resources.LoadAsync<TextAsset>($"World/{p.X}_{p.Z}");
            p.Map = Resources.LoadAsync<Texture2D>($"World/{p.X}_{p.Z}_map");
        }

        struct BakeJob : IJob
        {
            public EntityId Mesh;
            public void Execute() => Physics.BakeMesh(Mesh, false);
        }

        void Step(Piece p, bool now = false)
        {
            if (!p.Baking)
            {
                if (!now && !(p.Shape.isDone && p.Map.isDone)) return;
                var file = (TextAsset)p.Shape.asset; // waits for it if it has to
                (p.Mesh, p.Solid) = (new Mesh { name = "Ground" }, new Mesh { name = "Solid ground" });
                Read(file.GetData<byte>(), p.Mesh, p.Solid, out p.Things, out p.Tufts);
                Resources.UnloadAsset(file);
                p.Bake = new BakeJob { Mesh = p.Solid.GetEntityId() }.Schedule();
                JobHandle.ScheduleBatchedJobs();
                p.Baking = true;
                if (!now) return;
            }
            if (!now && !p.Bake.IsCompleted) return;
            p.Bake.Complete();
            p.Baking = false;
            p.Picture = (Texture2D)p.Map.asset;
            p.Material = Painted("Ground", p.X * wide - Size / 2, p.Z * wide - Size / 2, wide, p.Picture);
            p.Fine = Show($"Ground {p.X} {p.Z}", p.Mesh, p.Material, scenery);
            p.Root = p.Fine.gameObject;
            // on its own: beside a renderer a new collider first takes that one's mesh, which can no longer be read
            var solid = new GameObject(p.Root.name);
            solid.transform.SetParent(p.Root.transform, false);
            solid.AddComponent<MeshCollider>().sharedMesh = p.Solid;
            p.Placed = 0;
            p.Plot = new List<int>[Plots * Plots];
            p.Grown = new GameObject[Plots * Plots];
            for (int i = 0; i < p.Tufts.Length; i++) (p.Plot[PlotOf(p, p.Tufts[i].At)] ??= new List<int>()).Add(i);
            p.Far.enabled = false;
            p.Ready = true;
        }

        void Drop(Piece p)
        {
            p.Bake.Complete();
            if (p.Root) Remove(p.Root);
            if (p.Grown != null) foreach (var g in p.Grown) if (g) Remove(g.GetComponent<MeshFilter>().sharedMesh);
            foreach (var o in new UnityEngine.Object[] { p.Mesh, p.Solid, p.Material }) if (o) Remove(o);
            if (p.Picture) Resources.UnloadAsset(p.Picture);
            p.Far.enabled = true;
            (p.Shape, p.Map, p.Mesh, p.Solid, p.Picture, p.Material, p.Root, p.Fine, p.Things, p.Tufts, p.Plot, p.Grown, p.Ready, p.Baking) = (null, null, null, null, null, null, null, null, null, null, null, null, false, false);
        }

        static void Remove(UnityEngine.Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        void Place(Piece p, int count)
        {
            for (int end = Mathf.Min(p.Things.Length, p.Placed + count); p.Placed < end; p.Placed++)
            {
                var t = p.Things[p.Placed];
                Instantiate(Kinds[t.Kind], t.At, Quaternion.Euler(0, t.Yaw, 0), p.Root.transform).transform.localScale = Vector3.one * t.Scale;
            }
        }

        Material Painted(string name, float x, float z, float size, Texture2D picture)
        {
            var m = new Material(Ground) { name = name };
            m.SetTexture(MapId, picture);
            m.SetVector(PlaceId, new Vector4(x, z, 1 / size, 0));
            return m;
        }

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

        /// One mesh as blob() in world.py wrote it: how many of everything, the corners, three lists of triangles (surface,
        /// its skirt, the simple version), what stands there, and the grass. Returns how long it was.
        static int Read(NativeArray<byte> data, Mesh mesh, Mesh solid, out Thing[] things, out Tuft[] tufts)
        {
            const int head = 24, corner = 16;
            var n = data.GetSubArray(0, head).Reinterpret<int>(1);
            int corners = n[0], surface = n[1], skirt = n[2], simple = n[3], at = head;
            var points = data.GetSubArray(at, corners * corner);
            at += points.Length;
            var triangles = data.GetSubArray(at, (surface + skirt + simple) * 2).Reinterpret<ushort>(1);
            at += (triangles.Length * 2 + 3) / 4 * 4;
            things = data.GetSubArray(at, n[4] * 24).Reinterpret<Thing>(1).ToArray();
            at += n[4] * 24;
            tufts = data.GetSubArray(at, n[5] * 20).Reinterpret<Tuft>(1).ToArray();
            at += n[5] * 20;

            const MeshUpdateFlags quick = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds;
            void Fill(Mesh m, int count)
            {
                m.SetVertexBufferParams(corners, new VertexAttributeDescriptor(VertexAttribute.Position), new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.SNorm8, 4));
                m.SetVertexBufferData(points, 0, 0, points.Length, 0, quick);
                m.SetIndexBufferParams(count, IndexFormat.UInt16);
                m.SetIndexBufferData(triangles, 0, 0, count, quick);
            }
            Fill(mesh, triangles.Length);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, triangles.Length)); // has to span both versions
            if (simple > 0)
            {
                mesh.lodCount = 2;
                mesh.SetLod(0, 0, new MeshLodRange((uint)0, (uint)(surface + skirt)));
                mesh.SetLod(0, 1, new MeshLodRange((uint)(surface + skirt), (uint)simple));
            }
            mesh.RecalculateBounds();
            if (solid)
            {
                Fill(solid, surface);
                solid.SetSubMesh(0, new SubMeshDescriptor(0, surface));
            }
            if (Application.isPlaying) mesh.UploadMeshData(true);
            return at;
        }

        // --- grass --------------------------------------------------------------------------------------------------

        int PlotOf(Piece p, Vector3 at)
        {
            float x = (at.x + Size / 2) / wide - p.X, z = (at.z + Size / 2) / wide - p.Z;
            return Mathf.Clamp((int)(z * Plots), 0, Plots - 1) * Plots + Mathf.Clamp((int)(x * Plots), 0, Plots - 1);
        }

        /// One plot in a frame: the nearest that is missing. Those left behind go.
        void Plant()
        {
            float side = wide / Plots, best = Grass + side;
            Piece where = null;
            int which = 0;
            foreach (var p in pieces)
            {
                if (!p.Ready || Distance(p, Eye.position) > Grass + 3 * side) continue;
                for (int i = 0; i < p.Plot.Length; i++)
                {
                    if (p.Plot[i] == null) continue;
                    float x = (p.X + (i % Plots + .5f) / Plots) * wide - Size / 2 - Eye.position.x, z = (p.Z + (i / Plots + .5f) / Plots) * wide - Size / 2 - Eye.position.z;
                    float away = Mathf.Sqrt(x * x + z * z);
                    if (!p.Grown[i] && away < best) (best, where, which) = (away, p, i);
                    else if (p.Grown[i] && away > Grass + 2.5f * side)
                    {
                        Remove(p.Grown[i].GetComponent<MeshFilter>().sharedMesh);
                        Remove(p.Grown[i]);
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
            Vector3 middle = p.Tufts[p.Plot[plot][0]].At;
            foreach (int n in p.Plot[plot])
            {
                var t = p.Tufts[n];
                var dice = new Unity.Mathematics.Random((uint)(n * 7919 + p.X * 31 + p.Z * 1031 + 1));
                for (int b = 0; b < 6; b++)
                {
                    float a = dice.NextFloat(6.28f), r = dice.NextFloat(.02f, .16f) * t.Scale, tall = dice.NextFloat(.16f, .34f) * t.Scale, lean = dice.NextFloat(.04f, .15f) * t.Scale;
                    Vector3 o = new(Mathf.Cos(a), 0, Mathf.Sin(a)), s = new Vector3(-o.z, 0, o.x) * (.027f * t.Scale), root = t.At - middle + o * r;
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
            shown.transform.position = middle;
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
