#if DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Yol
{
    /// What a frame costs from fixed views, and what single settings change about it: Tools/playtest.sh <folder> bench.
    /// Everything runs in one process, one setting after the other in each view, so the numbers can be compared.
    public partial class AutoTest
    {
        static readonly (string name, string label)[] Counters =
        {
            ("Draw Calls Count", "draws"), ("SetPass Calls Count", "setpass"), ("Triangles Count", "tris"), ("Vertices Count", "verts"),
            ("Shadow Casters Count", "casters"),
        };

        static UniversalRenderPipelineAsset Urp => UniversalRenderPipeline.asset;

        static ScriptableRendererFeature Ssao
        {
            get
            {
                foreach (var data in Urp.rendererDataList)
                    if (data)
                        foreach (var f in data.rendererFeatures)
                            if (f && f.GetType().Name == "ScreenSpaceAmbientOcclusion") return f;
                return null;
            }
        }

        static void HalfSsao(bool half)
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
            object s = Ssao.GetType().GetField("m_Settings", any).GetValue(Ssao);
            s.GetType().GetField("Downsample", any).SetValue(s, half);
        }

        IEnumerator Bench()
        {
            Application.targetFrameRate = -1;
            GameSession.Instance.HostLan();
            yield return Until(() => Me, 5, "hosting");
            Me.Body.SetOwnerView(false);

            var car = Car.transform;
            // three more friends, so the crowded view shows a full game
            for (int i = 0; i < 3; i++)
            {
                var friend = Instantiate(Me.Body.gameObject, car.TransformPoint(new Vector3(-2.2f - i * .75f, 0, .6f - i * .5f)), car.rotation * Quaternion.Euler(0, 40, 0));
                friend.GetComponent<PlayerBody>().SetColor(i + 1);
                friend.GetComponent<PlayerBody>().enabled = false;
            }
            yield return new WaitForSeconds(2);
            Vector3 In(PlaceKind kind, float x, float y, float z) => Built(kind).transform.TransformPoint(new Vector3(x, y, z));
            // where one has to be for it, then eyes and target
            var views = new (string name, PlaceKind where, Func<Vector3> at, Func<Vector3> target)[]
            {
                ("valley", PlaceKind.Village, () => car.TransformPoint(new Vector3(0, 9, -14)), () => car.TransformPoint(new Vector3(0, 2, 60))),
                ("road", PlaceKind.Village, () => car.TransformPoint(new Vector3(-.45f, 2.05f, 1.15f)), () => car.TransformPoint(new Vector3(-.2f, 1.2f, 20))),
                ("friends", PlaceKind.Village, () => car.TransformPoint(new Vector3(-5.4f, 1.9f, 4.2f)), () => car.TransformPoint(new Vector3(-1.4f, 1.0f, -.2f))),
                ("station", PlaceKind.Station, () => In(PlaceKind.Station, 0, 2.2f, 13), () => In(PlaceKind.Station, 0, 1.4f, 0)),
                ("town", PlaceKind.Town, () => In(PlaceKind.Town, 11, 3.2f, 15), () => In(PlaceKind.Town, 0, 2.6f, 0)),
                // over the hills, with the most of the country in the picture
                ("far", PlaceKind.Pasture, () => In(PlaceKind.Pasture, 0, 26, 0), () => In(PlaceKind.Pasture, 40, 0, 300)),
            };

            var (distance, cascades, msaa) = (Urp.shadowDistance, Urp.shadowCascadeCount, Urp.msaaSampleCount);
            bool opaque = Urp.supportsCameraOpaqueTexture;
            void Plain()
            {
                (Urp.shadowDistance, Urp.shadowCascadeCount, Urp.msaaSampleCount) = (distance, cascades, msaa);
                Urp.supportsCameraOpaqueTexture = opaque;
                if (!Ssao) return;
                Ssao.SetActive(true);
                HalfSsao(false);
            }
            var settings = new List<(string name, Action set)> { ("as built", () => { }) };
            if (Environment.GetCommandLineArgs().Contains("-sweep"))
                settings.AddRange(new (string, Action)[]
                {
                    ("no opaque copy", () => Urp.supportsCameraOpaqueTexture = false),
                    ("shadows 70 m x3", () => (Urp.shadowDistance, Urp.shadowCascadeCount) = (70, 3)),
                    ("ssao half", () => HalfSsao(true)),
                    ("ssao off", () => Ssao.SetActive(false)),
                    ("msaa 2", () => Urp.msaaSampleCount = 2),
                    ("as built again", () => { }),
                });

            Log($"BENCH {SystemInfo.graphicsDeviceName}, {Screen.width}x{Screen.height}, resident drawer {Urp.gpuResidentDrawerMode}");
            bool asBuilt = settings.Count == 1; // leaves the renderer exactly as built
            foreach (var view in views)
            {
                shotCamera = null;
                yield return Visit(view.where);
                shotCamera = () => (view.at(), view.target());
                yield return new WaitForSeconds(.4f);
                yield return Until(() => !Land.Instance.DevBusy, 20, "the country around it is there");
                yield return new WaitForSeconds(1.2f); // and its grass
                yield return Shot("bench_" + view.name);
                foreach (var (name, set) in settings)
                {
                    if (!asBuilt) Plain();
                    set();
                    // Four times the pixels, so the graphics card is what limits the frame.
                    foreach (float scale in new[] { 1f, 2f })
                    {
                        Urp.renderScale = scale;
                        yield return new WaitForSeconds(.25f);
                        yield return Measure($"{view.name,-8} {name,-16} x{scale:0}", scale == 1);
                    }
                }
                Urp.renderScale = 1;
            }
            if (!asBuilt) Plain();
            var memory = new[] { "Gfx Used Memory", "Texture Memory", "Mesh Memory" }.Select(c => (c, r: ProfilerRecorder.StartNew(ProfilerCategory.Memory, c))).ToArray();
            yield return new WaitForSeconds(.3f);
            Log($"BENCH {Land.Instance.DevOut} pieces of the country are out");
            Log("BENCH memory " + string.Join(", ", memory.Select(m => $"{m.c} {m.r.LastValue / 1048576f:0.0} MB")));
            foreach (var m in memory) m.r.Dispose();
            shotCamera = null;
        }

        /// Pictures of the walk, and how much of it the walker's own view feels.
        IEnumerator WalkTest()
        {
            GameSession.Instance.HostLan();
            yield return Until(() => Me, 5, "hosting");
            yield return new WaitForSeconds(1);
            Transform me = Me.transform, body = Me.Body.transform;
            bool shot = false;
            // along the open road
            yield return Go(RoadStart.at);
            Me.LookAt(Camera.main.transform.position + Quaternion.Euler(0, RoadStart.yaw, 0) * Vector3.forward * 5);
            foreach (bool sprint in new[] { false, true })
            {
                string how = sprint ? "run" : "walk";
                next.Move = Vector2.up;
                next.Sprint = sprint;
                yield return new WaitForSeconds(1.2f);
                Transform head = Find(body, "Head"), hips = Find(body, "Hips");
                float viewLo = 9, viewHi = -9, upLo = 9, upHi = -9, headLo = 9, headHi = -9, slide = 0;
                Vector3 last = Vector3.zero;
                float strides = Me.Body.Strides;
                Transform foot = Find(body, "Foot_L");
                var slides = new List<float>();
                for (float end = Time.time + 1.6f; Time.time < end;)
                {
                    yield return new WaitForEndOfFrame(); // player and camera of the same frame
                    float view = me.InverseTransformPoint(Camera.main.transform.position).x, h = me.InverseTransformPoint(head.position).x;
                    (viewLo, viewHi, headLo, headHi) = (Mathf.Min(viewLo, view), Mathf.Max(viewHi, view), Mathf.Min(headLo, h), Mathf.Max(headHi, h));
                    float up = me.InverseTransformPoint(Camera.main.transform.position).y;
                    (upLo, upHi) = (Mathf.Min(upLo, up), Mathf.Max(upHi, up));
                    float low = me.InverseTransformPoint(foot.position).y;
                    if (last != Vector3.zero && low < .105f) slides.Add((foot.position - last).magnitude / Time.deltaTime);
                    last = low < .105f ? foot.position : Vector3.zero;
                    next.Move = Vector2.up;
                    next.Sprint = sprint;
                    yield return null;
                }
                int heard = Mathf.FloorToInt(Me.Body.Strides) - Mathf.FloorToInt(strides);
                if (slides.Count > 0) { slides.Sort(); slide = slides[slides.Count / 2]; }
                Check(headHi - headLo > .04f, $"{how}: the body waddles {(headHi - headLo) * 100:0.0} cm side to side");
                float most = sprint ? .065f : .038f;
                Check(viewHi - viewLo is > .015f and < .045f && upHi - upLo > .02f && upHi - upLo < most, $"{how}: the own view moves {(viewHi - viewLo) * 100:0.0} cm to the side and {(upHi - upLo) * 100:0.0} cm up and down");
                Check(heard is >= 2 and <= 6, $"{how}: {heard} steps in 1.6 s");
                Check(slide < .5f, $"{how}: a foot on the ground stays put (slides {slide:0.00} m/s)");
                Me.Body.SetOwnerView(false);
                for (int i = 0; i < 4; i++)
                {
                    bool side = i % 2 == 1;
                    shotCamera = () => (me.TransformPoint(side ? new Vector3(2.4f, 1.0f, .3f) : new Vector3(.3f, 1.1f, 2.5f)), me.TransformPoint(new Vector3(0, .8f, 0)));
                    for (float end = Time.time + .21f; Time.time < end;) { next.Move = Vector2.up; next.Sprint = sprint; yield return null; }
                    next.Move = Vector2.up;
                    next.Sprint = sprint;
                    yield return Shot($"w_{how}{i}");
                }
                shotCamera = null;
                Me.Body.SetOwnerView(true);
            }
            next.Move = Vector2.zero;
            next.Sprint = false;
            yield return new WaitForSeconds(.8f);
            float still = Me.Steps.Offset.magnitude;
            Check(still < .002f, $"standing still the view rests ({still * 1000:0.0} mm)");

            // a tap and a held key
            float[] tops = new float[2];
            for (int i = 0; i < 2; i++)
            {
                float ground = me.position.y;
                next.Jump = true;
                next.JumpHold = true;
                yield return null;
                float dip = 0, began = Time.time;
                while (Time.time < began + 1.7f)
                {
                    if (i == 0 && Time.time > began + .06f) next.JumpHold = false;
                    tops[i] = Mathf.Max(tops[i], me.position.y - ground);
                    dip = Mathf.Min(dip, Me.Steps.Offset.y);
                    if (i == 1 && tops[1] > .95f && !shot) { shot = true; yield return Shot("w_jump"); }
                    yield return null;
                }
                next.JumpHold = false;
                Check(dip is < -.02f and > -.10f, $"the knees give way {-dip * 100:0.0} cm on landing");
            }
            Check(tops[0] is > .62f and < .76f && tops[1] > tops[0] + .2f && tops[1] < 1.25f, $"jumps {tops[0]:0.00} m on a tap, {tops[1]:0.00} m held");
            next.Look = new Vector2(0, 60);
            yield return new WaitForSeconds(.3f);
            Me.LookAt(me.position + me.forward * .3f);
            yield return null;
            yield return Shot("w_down");

            static Transform Find(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).First(t => t.name == name && !t.GetComponent<Renderer>());
        }

        IEnumerator Measure(string what, bool counts)
        {
            var recorders = Counters.Select(c => ProfilerRecorder.StartNew(ProfilerCategory.Render, c.name)).ToArray();
            var (frame, gpu, cpu) = (new List<double>(), new List<double>(), new List<double>());
            var timing = new FrameTiming[1];
            var counted = Counters.Select(_ => new List<double>()).ToArray();
            float end = Time.realtimeSinceStartup + .8f;
            while (Time.realtimeSinceStartup < end)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
                frame.Add(Time.unscaledDeltaTime * 1000);
                for (int i = 0; i < counted.Length; i++) counted[i].Add(recorders[i].LastValue);
                if (FrameTimingManager.GetLatestTimings(1, timing) == 0) continue;
                if (timing[0].gpuFrameTime > 0) gpu.Add(timing[0].gpuFrameTime);
                cpu.Add(Math.Max(timing[0].cpuMainThreadFrameTime, timing[0].cpuRenderThreadFrameTime));
            }
            static double Mid(List<double> l) { if (l.Count == 0) return -1; l.Sort(); return l[l.Count / 2]; }
            string line = $"BENCH {what} gpu {Mid(gpu):0.00} ms, cpu {Mid(cpu):0.00}, frame {Mid(frame):0.00}";
            if (counts) line += " | " + string.Join(", ", Counters.Select((c, i) => $"{c.label} {Mid(counted[i]):0}"));
            foreach (var r in recorders) r.Dispose();
            Log(line);
        }
    }
}
#endif
