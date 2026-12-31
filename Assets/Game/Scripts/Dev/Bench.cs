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
            var station = GameObject.Find("Station").transform;
            // three more friends, so the crowded view shows a full game
            for (int i = 0; i < 3; i++)
            {
                var friend = Instantiate(Me.Body.gameObject, car.TransformPoint(new Vector3(-2.2f - i * .75f, 0, .6f - i * .5f)), car.rotation * Quaternion.Euler(0, 40, 0));
                friend.GetComponent<PlayerBody>().SetColor(i + 1);
                friend.GetComponent<PlayerBody>().enabled = false;
            }
            yield return new WaitForSeconds(2);
            Vector3 middle = new Vector3(0, car.position.y, 0);
            var views = new (string name, Vector3 at, Vector3 target)[]
            {
                ("valley", car.position + Vector3.up * 9 + (car.position - middle).normalized * 12, middle),
                ("road", car.TransformPoint(new Vector3(-.37f, 1.45f, -.25f)), car.TransformPoint(new Vector3(-.2f, 1.2f, 20))),
                ("friends", car.TransformPoint(new Vector3(-4.6f, 1.6f, 3.6f)), car.TransformPoint(new Vector3(-1.6f, .9f, 0))),
                ("station", station.TransformPoint(new Vector3(0, 2.2f, 13)), station.TransformPoint(new Vector3(0, 1.4f, 0))),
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
                shotCamera = () => (view.at, view.target);
                yield return new WaitForSeconds(.4f);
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
            Log("BENCH memory " + string.Join(", ", memory.Select(m => $"{m.c} {m.r.LastValue / 1048576f:0.0} MB")));
            foreach (var m in memory) m.r.Dispose();
            shotCamera = null;
        }

        IEnumerator Measure(string what, bool counts)
        {
            var recorders = Counters.Select(c => ProfilerRecorder.StartNew(ProfilerCategory.Render, c.name)).ToArray();
            var (frame, gpu, cpu) = (new List<double>(), new List<double>(), new List<double>());
            var timing = new FrameTiming[1];
            float end = Time.realtimeSinceStartup + .8f;
            while (Time.realtimeSinceStartup < end)
            {
                FrameTimingManager.CaptureFrameTimings();
                yield return null;
                frame.Add(Time.unscaledDeltaTime * 1000);
                if (FrameTimingManager.GetLatestTimings(1, timing) == 0) continue;
                if (timing[0].gpuFrameTime > 0) gpu.Add(timing[0].gpuFrameTime);
                cpu.Add(Math.Max(timing[0].cpuMainThreadFrameTime, timing[0].cpuRenderThreadFrameTime));
            }
            static double Mid(List<double> l) { if (l.Count == 0) return -1; l.Sort(); return l[l.Count / 2]; }
            string line = $"BENCH {what} gpu {Mid(gpu):0.00} ms, cpu {Mid(cpu):0.00}, frame {Mid(frame):0.00}";
            if (counts) line += " | " + string.Join(", ", Counters.Select((c, i) => $"{c.label} {recorders[i].LastValue}"));
            foreach (var r in recorders) r.Dispose();
            Log(line);
        }
    }
}
#endif
