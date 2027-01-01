using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace Yol.EditorTools
{
    /// Turns the Blender exports into materials, prefabs and the Drive scene.
    /// Rebuild overwrites those assets, so put hand edits in new prefabs or scenes.
    public static class GameBuilder
    {
        const string Root = "Assets/Game/", ScenePath = Root + "Scenes/Drive.unity";
        const int LayerPlayer = 6, LayerCar = 7, LayerInteract = 8, LayerItem = 9;

        /// The models of the settlements, in the order of Trade.Places.
        static readonly string[] Settlements = { "Village", "Station", "Town", "Farm", "Pasture" };

        [Serializable] class Spawn { public float x, y, z, yaw; }
        [Serializable] class World { public float size; public int pieces, rough; public string[] kinds; public Spawn spawn; public Spawn[] places; public RoadPath.Road[] roads; public RoadPath.Yard[] yards; public Vector4[] puddles; }

        static readonly Dictionary<string, Material> mats = new();

        [MenuItem("Yola Çık/Sahneyi ve prefabları yeniden oluştur")]
        public static void BuildAll()
        {
            Settings();
            Textures();
            Materials();
            Sounds();
            Models();
            var props = Props();
            var car = CarPrefab();
            var player = PlayerPrefab();
            var item = ItemPrefab();
            Scene(props, car, player, item);
            AssetDatabase.SaveAssets();
            Debug.Log("BUILDER done");
        }

        [MenuItem("Yola Çık/Windows sürümü al")]
        /// While somebody plays the last build its files are locked: the new one then goes to a folder beside it.
        public static void BuildRelease() => Build(Playing("Builds/YolaCik/YolaCik.exe") ? "Builds/YolaCik_yeni/YolaCik.exe" : "Builds/YolaCik/YolaCik.exe", BuildOptions.None);

        static bool Playing(string exe)
        {
            if (!File.Exists(exe)) return false;
            try { using (File.Open(exe, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return false; }
            catch (IOException) { return true; }
        }

        public static void BuildTest() => Build("Builds/Test/Test.exe", BuildOptions.Development);

        /// The ground is made while playing. This shows all of it in the scene view, and is never saved.
        [MenuItem("Yola Çık/Haritayı sahnede göster ya da gizle")]
        public static void ShowMap()
        {
            var land = UnityEngine.Object.FindFirstObjectByType<Land>();
            if (!land || Application.isPlaying) return;
            if (land.Opened) { land.Close(); return; }
            land.Open();
            land.Hold(Vector3.zero, land.Size);
            foreach (Transform t in land.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("Ground") || t.name.StartsWith("Far")) t.gameObject.hideFlags = HideFlags.DontSave;
        }

        /// Batch entry point: everything in one Editor launch.
        public static void Ci()
        {
            BuildAll();
            BuildTest();
        }

        static void Build(string path, BuildOptions options)
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { ScenePath }, locationPathName = path, target = BuildTarget.StandaloneWindows64, options = options
            });
            Debug.Log($"BUILDER player {report.summary.result} {path} errors={report.summary.totalErrors}");
            if (report.summary.result != BuildResult.Succeeded) throw new Exception("Player build failed");
        }

        // --- project settings ---------------------------------------------------------------------

        static void Settings()
        {
            var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tags.FindProperty("layers");
            layers.GetArrayElementAtIndex(LayerPlayer).stringValue = "Player";
            layers.GetArrayElementAtIndex(LayerCar).stringValue = "Car";
            layers.GetArrayElementAtIndex(LayerInteract).stringValue = "Interact";
            layers.GetArrayElementAtIndex(LayerItem).stringValue = "Item";
            tags.ApplyModifiedPropertiesWithoutUndo();
            Physics.IgnoreLayerCollision(LayerPlayer, LayerCar, true);
            Physics.IgnoreLayerCollision(LayerPlayer, LayerPlayer, true);
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(LayerInteract, i, true);
            // Dropped things only touch the ground and buildings, so they never trip a player or the car.
            Physics.IgnoreLayerCollision(LayerItem, LayerPlayer, true);
            Physics.IgnoreLayerCollision(LayerItem, LayerCar, true);
            // A host that loses focus must keep running or everyone else freezes.
            PlayerSettings.runInBackground = true;
            PlayerSettings.resizableWindow = true;

            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            rp.shadowDistance = 70;
            rp.shadowCascadeCount = 3;
            rp.cascade3Split = new Vector2(.12f, .36f);
            rp.msaaSampleCount = 4;
            rp.supportsCameraOpaqueTexture = false; // nothing refracts, so the screen is not copied
            rp.gpuResidentDrawerMode = GPUResidentDrawerMode.InstancedDrawing; // same mesh and material: one draw
            rp.smallMeshScreenPercentage = .15f;
            Set(rp, ("m_AdditionalLightShadowsSupported", 0), ("m_ReflectionProbeBlending", 0), ("m_ReflectionProbeBoxProjection", 0), ("m_ReflectionProbeAtlas", 0),
                ("m_SupportsLightCookies", 0), ("m_SupportsLightLayers", 0), ("m_SoftShadowQuality", (int)SoftShadowQuality.Medium));

            // The resident drawer needs its shader variants in the build and replaces static batching, which stores a copy of every tree.
            Set(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0], ("m_BrgStripping", (int)UnityEditor.Rendering.BatchRendererGroupStrippingMode.KeepAll));
            var player = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            var batching = player.FindProperty("m_BuildTargetBatching");
            for (int i = 0; i < batching.arraySize; i++) batching.GetArrayElementAtIndex(i).FindPropertyRelative("m_StaticBatching").boolValue = false;
            player.ApplyModifiedPropertiesWithoutUndo();

            // The models carry their own occlusion (ArtSource/lib.py). In screen space it cost a third of the frame.
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/PC_Renderer.asset"))
            {
                if (!o || o.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                ((ScriptableRendererFeature)o).SetActive(false);
                EditorUtility.SetDirty(o);
            }
        }

        /// Settings that have no public setter.
        static void Set(UnityEngine.Object o, params (string name, int value)[] values)
        {
            var s = new SerializedObject(o);
            foreach (var (name, value) in values)
            {
                var p = s.FindProperty(name) ?? throw new Exception("No setting " + name);
                if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value != 0;
                else p.intValue = value;
            }
            s.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(o);
        }

        /// Tiles of the shared texture sheet, the same order as SURFACES in ArtSource/lib.py.
        const int GrassTile = 15, EarthTile = 11;

        static void Textures()
        {
            Tex("Surfaces_Mask", t => { Sheet(t); t.sRGBTexture = false; });
            Tex("Surfaces_Normal", t => { Sheet(t); t.textureType = TextureImporterType.NormalMap; });
        }

        /// 4 x 4 tiles become the layers of one texture array: every tile repeats without touching its neighbours.
        static void Sheet(TextureImporter t)
        {
            var s = new TextureImporterSettings();
            t.ReadTextureSettings(s);
            s.textureShape = TextureImporterShape.Texture2DArray;
            s.flipbookColumns = s.flipbookRows = 4;
            t.SetTextureSettings(s);
            t.wrapMode = TextureWrapMode.Repeat;
            t.anisoLevel = 4;
            t.maxTextureSize = 4096; // 1024 for each tile
            t.textureCompression = TextureImporterCompression.CompressedHQ;
        }

        static Texture2D[] Icons() => Enum.GetNames(typeof(ItemKind)).Select(n =>
        {
            Tex("Icons/" + n, t => { t.mipmapEnabled = false; t.alphaIsTransparency = true; t.npotScale = TextureImporterNPOTScale.None; t.wrapMode = TextureWrapMode.Clamp; t.textureCompression = TextureImporterCompression.Uncompressed; });
            return AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Art/Icons/" + n + ".png");
        }).ToArray();

        /// From ArtSource/skillmap.js.
        static Texture2D Picture(string n)
        {
            Tex("Skills/" + n, t =>
            {
                bool paper = n == "Paper";
                t.mipmapEnabled = !paper; // the small ones are drawn at about half their size
                t.alphaIsTransparency = true;
                t.npotScale = TextureImporterNPOTScale.None;
                t.wrapMode = TextureWrapMode.Clamp;
                t.textureCompression = paper ? TextureImporterCompression.CompressedHQ : TextureImporterCompression.Uncompressed;
            });
            return AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Art/Skills/" + n + ".png");
        }

        static SkillArt SkillPictures()
        {
            return new SkillArt
            {
                Icons = Enum.GetNames(typeof(Skill)).Select(Picture).ToArray(),
                Plates = Enum.GetNames(typeof(Branch)).SelectMany(b => new[] { "Known", "Open", "Far" }.Select(s => Picture($"Plate_{b}_{s}"))).ToArray(),
                Glow = Picture("Glow"), Ring = Picture("Ring"), Hub = Picture("Hub"), Paper = Picture("Paper")
            };
        }

        static void Tex(string name, Action<TextureImporter> set)
        {
            string p = Root + "Art/" + name + ".png";
            AssetDatabase.ImportAsset(p);
            var t = (TextureImporter)AssetImporter.GetAtPath(p);
            Change(t, () => set(t));
        }

        /// Imports again only if a setting is new; that is most of the time a rebuild takes.
        static void Change(AssetImporter importer, Action set)
        {
            string was = EditorJsonUtility.ToJson(importer);
            set();
            if (EditorJsonUtility.ToJson(importer) != was) importer.SaveAndReimport();
        }

        // --- materials ---------------------------------------------------------------------------------

        static Material Mat(string name, string shader = "Universal Render Pipeline/Lit")
        {
            string p = Root + "Materials/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (!m) AssetDatabase.CreateAsset(m = new Material(Shader.Find(shader)), p);
            m.shader = Shader.Find(shader);
            mats[name] = m;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Lit(string name, Color c, float smooth, Texture tex = null)
        {
            var m = Mat(name);
            m.SetColor("_BaseColor", c);
            m.SetTexture("_BaseMap", tex);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_Metallic", 0);
            return m;
        }

        /// The one look of everything solid. Colour is painted on the vertices by ArtSource/lib.py.
        static Material Solid(string name, string shader = "Yol/Stylized")
        {
            var m = Mat(name, shader);
            m.SetTexture("_Mask", AssetDatabase.LoadAssetAtPath<Texture2DArray>(Root + "Art/Surfaces_Mask.png") ?? throw new Exception("The mask sheet is no texture array"));
            m.SetTexture("_NormalSheet", AssetDatabase.LoadAssetAtPath<Texture2DArray>(Root + "Art/Surfaces_Normal.png") ?? throw new Exception("The normal sheet is no texture array"));
            m.SetColor("_Glow", Color.white * .9f);
            // Shade leans toward the palette's plum without getting darker.
            m.SetColor("_ShadowTint", Color.Lerp(Color.white, Palette.Plum / Palette.Plum.grayscale, .22f));
            m.SetColor("_Rim", Palette.Tone(Palette.Sand, 2) * .8f);
            m.SetColor("_Dirt", Color.Lerp(Palette.Umber, Palette.Taupe, .45f)); // dust of the road
            m.SetFloat("_NormalScale", 1);
            m.SetFloat("_ToneScale", 1);
            m.SetFloat("_Specular", 1);
            m.SetFloat("_Cull", 2);
            m.enableInstancing = true;
            return m;
        }

        static void Materials()
        {
            Solid("Palette");
            for (int i = 0; i < 4; i++) Solid("Accent_" + i).SetColor("_Accent", Palette.Players[i]);
            mats["Accent"] = mats["Accent_0"];
            var foliage = Solid("Foliage");
            foliage.SetFloat("_Cull", 0);
            foliage.SetFloat("_Specular", 0);

            var ground = Solid("Ground", "Yol/Stylized Ground");
            ground.SetTexture("_Map", null); // Land.cs gives every piece its own
            ground.SetVector("_Detail", new Vector4(1 / 3.2f, 0, GrassTile, EarthTile));
            ground.SetColor("_Rim", Color.black);
            ground.SetFloat("_Specular", .4f);
            ground.SetFloat("_NormalScale", .8f);

            Mat("Letters", "Yol/Letters").renderQueue = (int)RenderQueue.Transparent;

            var glassColor = Palette.Tone(Palette.Sage, 2);
            glassColor.a = .16f;
            var glass = Lit("Glass", glassColor, .85f);
            Transparent(glass);

            var tulle = Palette.Tone(Palette.Cream, 3);
            tulle.a = .5f;
            Transparent(Lit("Tulle", tulle, 0));

            var pool = Color.Lerp(Palette.Taupe, Palette.Sage, .55f); // sky on muddy water
            pool.a = .72f;
            Transparent(Lit("Water", pool, .92f));

            // Where nothing fits, the ghost stands inside other goods: it shows through them.
            void Ghost(string name, Color c, bool through, float alpha = .42f)
            {
                var m = Mat(name, "Yol/Ghost");
                Color edge = Palette.Tone(c, 3);
                (c.a, edge.a) = (alpha, Mathf.Max(alpha, .9f));
                m.SetColor("_Color", c);
                m.SetColor("_Edge", edge);
                m.SetFloat("_FillTest", (float)(through ? CompareFunction.Never : CompareFunction.LessEqual));
                m.SetFloat("_ZTest", (float)(through ? CompareFunction.Always : CompareFunction.LessEqual));
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            Ghost("GhostFree", Palette.Moss, false);
            Ghost("GhostTaken", Palette.Rust, true, .3f);
            Ghost("FrameFree", Palette.Tone(Palette.Cream, 3), false, 1);
            Ghost("FrameTaken", Palette.Tone(Palette.Rust, 1), true, 1);

            Lit("Stink", Palette.Moss, 0);
            var dust = Mat("Dust", "Universal Render Pipeline/Particles/Unlit"); // each puff brings its own palette colour
            dust.SetColor("_BaseColor", Color.white);
            dust.SetTexture("_BaseMap", PuffTexture());
            Transparent(dust);
            // no hard line where a puff meets the ground
            dust.SetFloat("_SoftParticlesEnabled", 1);
            dust.SetVector("_SoftParticleFadeParams", new Vector4(0, 1 / .5f, 0, 0));
            dust.EnableKeyword("_SOFTPARTICLES_ON");

            var sky = Mat("Sky", "Yol/Palette Sky");
            sky.SetColor("_Top", Color.Lerp(Palette.Sage, Palette.Teal, .22f));
            sky.SetColor("_Middle", Palette.Tone(Palette.Sage, 2));
            sky.SetColor("_Horizon", Palette.Tone(Palette.Sand, 2));
            sky.SetColor("_Cloud", Palette.Tone(Palette.Cream, 3));
            sky.SetColor("_CloudShade", Palette.Tone(Palette.Stone, 1));
            sky.SetColor("_Sun", Palette.Tone(Palette.Cream, 4));
            sky.SetVector("_SunDir", -(SunRotation * Vector3.forward));
        }

        static void Transparent(Material m)
        {
            m.SetFloat("_Surface", 1);
            m.SetFloat("_Blend", 0);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", 1);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.SetFloat("_Cull", 0);
            m.SetFloat("_BlendModePreserveSpecular", 0);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetShaderPassEnabled("DepthOnly", false);
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        /// White cloud with a soft, slightly lumpy edge.
        static Texture2D PuffTexture()
        {
            const int n = 64;
            string p = Root + "Materials/Puff.asset";
            var t = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
            if (!t) AssetDatabase.CreateAsset(t = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp }, p);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float r = new Vector2(x - n / 2 + .5f, y - n / 2 + .5f).magnitude / (n / 2);
                    float lump = Mathf.PerlinNoise(x * .11f + 3, y * .11f + 7) - .5f;
                    t.SetPixel(x, y, new Color(1, 1, 1, Mathf.SmoothStep(1, 0, Mathf.InverseLerp(.15f, .95f, r + lump * .35f)) * Mathf.InverseLerp(1, .85f, r)));
                }
            t.Apply();
            EditorUtility.SetDirty(t);
            return t;
        }

        static Quaternion SunRotation => Quaternion.Euler(40, 128, 0);

        // --- sounds ------------------------------------------------------------------------------------------

        /// Sound name and, for the engine, the rpm it plays at. ArtSource/sounds.py makes them.
        static readonly (string name, float rpm)[] CarSounds = { ("Engine_Low", 1000), ("Engine_Mid", 2300), ("Engine_High", 4000), ("Roll", 0), ("Skid", 0), ("Bump", 0), ("Crash", 0), ("Splash", 0), ("Burst", 0), ("Starter", 0), ("Cough", 0), ("Thud", 0), ("Crack", 0), ("Ratchet", 0), ("Cash", 0) };

        static void Sounds()
        {
            foreach (var (name, _) in CarSounds)
            {
                string p = Root + "Art/Sounds/" + name + ".wav";
                AssetDatabase.ImportAsset(p);
                var imp = (AudioImporter)AssetImporter.GetAtPath(p);
                imp.forceToMono = true;
                var s = imp.defaultSampleSettings;
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.PCM; // compressed loops click at the seam
                imp.defaultSampleSettings = s;
                imp.SaveAndReimport();
            }
        }

        static AudioClip Clip(string name)
        {
            var c = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "Art/Sounds/" + name + ".wav");
            return c ? c : throw new Exception("Missing sound " + name);
        }

        static AudioSource Loop(Transform at, string name)
        {
            var a = Speaker(at);
            a.clip = Clip(name);
            a.loop = a.playOnAwake = true;
            a.volume = 0;
            return a;
        }

        static AudioSource Speaker(Transform at)
        {
            var a = at.gameObject.AddComponent<AudioSource>();
            a.playOnAwake = false;
            a.spatialBlend = 1;
            a.spread = 60;
            a.dopplerLevel = 0; // the camera rides along, frame timing would make it warble
            a.minDistance = 3;
            a.maxDistance = 120;
            return a;
        }

        // --- models ------------------------------------------------------------------------------------------

        static void Models()
        {
            foreach (var n in new[] { "Truck", "Character", "Props", "Houses", "Items" }.Concat(Settlements))
            {
                string p = Root + "Art/Models/" + n + ".fbx";
                AssetDatabase.ImportAsset(p);
                var imp = (ModelImporter)AssetImporter.GetAtPath(p);
                Change(imp, () =>
                {
                    imp.animationType = n == "Character" ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None; // Generic keeps the skin weights
                    imp.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                    imp.importAnimation = false;
                    imp.importCameras = imp.importLights = imp.importBlendShapes = false;
                    imp.isReadable = n is "Truck" or "Props"; // the nose crumples, rocks come in many sizes; the rest is stored in half the memory
                    imp.importNormals = ModelImporterNormals.Import;
                    imp.importTangents = ModelImporterTangents.CalculateMikk;
                    imp.generateMeshLods = false; // ModelLods below makes them
                    imp.meshCompression = ModelImporterMeshCompression.Off;
                    foreach (var m in new[] { "Palette", "Glass", "Tulle", "Ground", "Foliage", "Water" }) // a whole character wears its player's material
                        imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m), mats[n == "Character" && m == "Palette" ? "Accent" : m]);
                });
            }
        }

        static GameObject Model(string n) => AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Art/Models/" + n + ".fbx");

        static Transform Find(GameObject g, string n) =>
            g.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == n) ?? throw new Exception("Missing " + n + " in " + g.name);

        static GameObject Save(GameObject g, string name)
        {
            var p = PrefabUtility.SaveAsPrefabAsset(g, Root + "Prefabs/" + name + ".prefab", out bool ok);
            UnityEngine.Object.DestroyImmediate(g);
            if (!ok) throw new Exception("Prefab " + name);
            return p;
        }

        static Dictionary<string, GameObject> Props()
        {
            var result = new Dictionary<string, GameObject>();
            foreach (Transform c in Model("Props").transform.Cast<Transform>().Concat(Model("Houses").transform.Cast<Transform>()))
            {
                if (c.name.EndsWith("Detail")) continue;
                if (Quaternion.Angle(c.localRotation, Quaternion.identity) > .1f || Mathf.Abs(c.localScale.x - 1) > .001f)
                    throw new Exception($"{c.name} is not baked: {c.localEulerAngles} {c.localScale}");
                var mesh = c.GetComponent<MeshFilter>().sharedMesh;
                var g = new GameObject(c.name);
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                g.AddComponent<MeshRenderer>().sharedMaterials = c.GetComponent<MeshRenderer>().sharedMaterials;
                if (c.name == "Puddle") g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                else if (c.name.StartsWith("House"))
                {
                    g.AddComponent<MeshCollider>().sharedMesh = mesh;
                    var from = Find(Model("Houses"), c.name + "Detail");
                    var fine = new GameObject("Detail");
                    fine.transform.SetParent(g.transform, false);
                    fine.AddComponent<MeshFilter>().sharedMesh = from.GetComponent<MeshFilter>().sharedMesh;
                    var r = fine.AddComponent<MeshRenderer>();
                    r.sharedMaterials = from.GetComponent<MeshRenderer>().sharedMaterials;
                    Land.Hide(fine, FineDetail, r);
                }
                else if (c.name.StartsWith("Pine") || c.name.StartsWith("Broad") || c.name.StartsWith("Poplar") || c.name == "Sign" || c.name.StartsWith("Fingers"))
                {
                    var k = g.AddComponent<CapsuleCollider>();
                    k.radius = c.name == "Sign" || c.name.StartsWith("Fingers") ? .09f : .24f;
                    k.height = 3;
                    k.center = Vector3.up * 1.2f;
                }
                else if (c.name.StartsWith("Rock") || c.name == "Ramp")
                {
                    var k = g.AddComponent<MeshCollider>();
                    k.sharedMesh = mesh;
                    k.convex = c.name != "Ramp";
                }
                else if (c.name == "Fence")
                {
                    var k = g.AddComponent<BoxCollider>();
                    k.center = new Vector3(0, .5f, 0);
                    k.size = new Vector3(3.2f, 1, .14f);
                }
                else if (c.name.StartsWith("Bush")) Spot(g.transform, InteractKind.Bush, Vector3.up * .5f, .85f);
                result[c.name] = Save(g, c.name);
            }
            return result;
        }

        static T Box<T>(Transform parent, string name, int layer, Vector3 center, Vector3 size, bool trigger) where T : Component
        {
            var g = new GameObject(name) { layer = layer };
            g.transform.SetParent(parent, false);
            var b = g.AddComponent<BoxCollider>();
            b.center = center;
            b.size = size;
            b.isTrigger = trigger;
            return typeof(T) == typeof(BoxCollider) ? b as T : g.AddComponent<T>();
        }

        static Interactable Spot(Transform parent, InteractKind kind, Vector3 center, float radius)
        {
            var g = new GameObject(kind + "Trigger") { layer = LayerInteract };
            g.transform.SetParent(parent, false);
            var s = g.AddComponent<SphereCollider>();
            s.center = center;
            s.radius = radius;
            s.isTrigger = true;
            var it = g.AddComponent<Interactable>();
            it.Kind = kind;
            return it;
        }

        static Transform Anchor(Transform parent, string name, Vector3 world)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            g.transform.position = world;
            return g.transform;
        }

        static GameObject CarPrefab()
        {
            var root = new GameObject("Car") { layer = LayerCar };
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Model("Truck"), root.transform);
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                if (r.name.Contains("Glass")) r.shadowCastingMode = ShadowCastingMode.Off;

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 2600;
            rb.linearDamping = .02f;
            rb.angularDamping = .25f;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            var no = root.AddComponent<NetworkObject>();
            no.DontDestroyWithOwner = true; // a driver who disconnects must not take the truck along
            no.AutoObjectParentSync = false;
            root.AddComponent<CarSync>();
            var car = root.AddComponent<Car>();
            root.AddComponent<CarLoad>();

            var slide = Mat<PhysicsMaterial>("CarBody.physicMaterial");
            slide.dynamicFriction = slide.staticFriction = .25f;
            slide.bounciness = .05f;
            var body = new[]
            {
                Box<BoxCollider>(root.transform, "Nose", LayerCar, new Vector3(0, .98f, 2.60f), new Vector3(2.06f, .70f, 1.70f), false),
                Box<BoxCollider>(root.transform, "Bonnet", LayerCar, new Vector3(0, 1.40f, 2.52f), new Vector3(1.10f, .40f, 1.40f), false),
                Box<BoxCollider>(root.transform, "Cab", LayerCar, new Vector3(0, 1.62f, 1.10f), new Vector3(1.84f, 1.68f, 1.50f), false),
                Box<BoxCollider>(root.transform, "Bed", LayerCar, new Vector3(0, 1.38f, -1.82f), new Vector3(2.20f, .76f, 3.78f), false),
                Box<BoxCollider>(root.transform, "Locker", LayerCar, new Vector3(0, .74f, -.45f), new Vector3(2.06f, .56f, 1.90f), false),
                Box<BoxCollider>(root.transform, "Frame", LayerCar, new Vector3(0, .78f, -2.0f), new Vector3(1.0f, .40f, 3.3f), false),
            };
            foreach (var b in body) b.sharedMaterial = slide;
            car.BodyColliders = body;

            car.Doors = new Transform[Car.Seats]; car.SeatAnchors = new Transform[Car.Seats]; car.HandlesOutside = new Transform[Car.Seats]; car.HandlesInside = new Transform[Car.Seats];
            car.Hubs = new GameObject[Car.WheelCount]; car.WheelMeshes = new Transform[Car.WheelCount]; car.Wheels = new WheelCollider[Car.WheelCount];
            for (int i = 0; i < Car.Seats; i++)
            {
                float side = i % 2 == 0 ? -1 : 1;
                var door = car.Doors[i] = Find(model, "Door_" + i);
                if (Quaternion.Angle(door.rotation, Quaternion.identity) > .1f) throw new Exception("Door not baked " + door.eulerAngles);
                const float len = 1.25f;
                Tag(Box<Interactable>(door, "DoorTrigger", LayerInteract, new Vector3(side * .04f, .27f, -len / 2), new Vector3(.22f, 1.46f, len), true), InteractKind.Door, i, car);
                car.HandlesOutside[i] = Anchor(door, "HandleOutside", Find(model, "HandleOut_" + i).position);
                car.HandlesInside[i] = Anchor(door, "HandleInside", new Vector3(side * .80f, 1.47f, door.position.z - .26f));

                car.SeatAnchors[i] = Anchor(root.transform, "Seat" + i, Find(model, "Seat_" + i).position);
                Vector3 s = car.SeatAnchors[i].localPosition;
                Tag(Box<Interactable>(root.transform, "SeatTrigger" + i, LayerInteract, s + new Vector3(0, .18f, -.08f), new Vector3(.58f, .95f, .62f), true), InteractKind.Seat, i, car);
                Tag(Box<Interactable>(root.transform, "Doorway" + i, LayerInteract, new Vector3(side * .88f, 1.57f, door.position.z - len / 2 - .12f), new Vector3(.22f, 1.40f, len + .24f), true), InteractKind.Doorway, i, car);
            }
            for (int i = 0; i < Car.WheelCount; i++)
            {
                float side = i % 2 == 0 ? -1 : 1;
                var wm = car.WheelMeshes[i] = Find(model, "Wheel_" + i);
                car.Hubs[i] = Find(model, "Hub_" + i).gameObject;
                car.Hubs[i].SetActive(false);
                var at = Spot(root.transform, InteractKind.Wheel, new Vector3(side * .95f, .44f, wm.position.z), .46f);
                (at.Index, at.Car) = (i, car);
                var wg = new GameObject("WheelCollider" + i) { layer = LayerCar };
                wg.transform.SetParent(root.transform, false);
                wg.transform.localPosition = wm.position + Vector3.up * .11f;
                var w = car.Wheels[i] = wg.AddComponent<WheelCollider>();
                w.radius = .44f;
                w.mass = 55;
                w.suspensionDistance = .22f;
                w.forceAppPointDistance = .22f;
                w.wheelDampingRate = .8f;
                w.suspensionSpring = new JointSpring { spring = 66000, damper = 7600, targetPosition = .5f };
                var f = w.forwardFriction;
                f.stiffness = 1.7f;
                w.forwardFriction = f;
            }
            car.SteeringWheel = Find(model, "SteeringWheel");
            car.SteeringAxis = (Find(model, "SteeringAxis").position - car.SteeringWheel.position).normalized;
            car.Needle = Find(model, "Needle");
            // Bright enough to notice from the corner of the eye.
            var shine = Solid("Lamp");
            shine.SetColor("_Glow", new Color(5, 1.9f, 1)); // white light would wash the red out
            car.NeedleRpm = Find(model, "NeedleRpm");
            car.NeedleFuel = Find(model, "NeedleFuel");
            GameObject Lamp(string n)
            {
                var g = Find(model, "Lamp" + n).gameObject;
                g.GetComponent<MeshRenderer>().sharedMaterial = shine;
                g.SetActive(false);
                return g;
            }
            car.LampFuel = Lamp("Fuel");
            car.LampGate = Lamp("Gate");
            car.LampHatch = Lamp("Hatch");
            car.LampDoors = new[] { Lamp("Door_0"), Lamp("Door_1") };
            Decor(root, model);
            car.PedalGas = Find(model, "PedalGas");
            car.PedalBrake = Find(model, "PedalBrake");
            car.ClutchArm = Find(model, "Clutch");
            // Goes down with the pedal, for the foot. A part of the model cannot be moved to another parent, a new one can.
            var step = Find(model, "PedalClutch");
            car.PedalClutch = new GameObject("ClutchStep").transform;
            car.PedalClutch.SetPositionAndRotation(step.position, step.rotation);
            car.PedalClutch.SetParent(car.ClutchArm, true);
            car.FuelCap = Find(model, "FuelCap");
            car.Key = Find(model, "Key");
            car.GearLever = Find(model, "GearLever");
            car.GearKnob = Anchor(car.GearLever, "Knob", Find(model, "GearKnob").position);
            Spot(root.transform, InteractKind.FuelCap, car.FuelCap.position, .20f).Car = car;
            Spot(root.transform, InteractKind.Hood, new Vector3(0, 1.30f, 2.55f), .78f).Car = car;

            car.Hatch = Find(model, "Hatch");
            car.HatchHandle = Anchor(car.Hatch, "Handle", Find(model, "HatchHandle").position);
            Tag(Box<Interactable>(car.Hatch, "HatchTrigger", LayerInteract, new Vector3(0, .30f, 0), new Vector3(.14f, .62f, 1.30f), true), InteractKind.Hatch, 0, car);
            Tag(Box<Interactable>(root.transform, "TrunkTrigger", LayerInteract, new Vector3(.77f, .71f, -.65f), new Vector3(.62f, .58f, 1.24f), true), InteractKind.Trunk, 0, car);
            Tag(Box<Interactable>(root.transform, "SpareTrigger", LayerInteract, new Vector3(0, 1.28f, .19f), new Vector3(2.10f, .95f, .30f), true), InteractKind.Trunk, 1, car);
            car.Gate = Find(model, "Gate");
            car.GateHandle = Anchor(car.Gate, "Handle", Find(model, "GateHandle").position);
            Tag(Box<Interactable>(car.Gate, "GateTrigger", LayerInteract, new Vector3(0, .33f, 0), new Vector3(2.0f, .68f, .16f), true), InteractKind.Gate, 0, car);
            Tag(Box<Interactable>(root.transform, "BedTrigger", LayerInteract, new Vector3(0, 1.90f, CarCargo.Back), new Vector3(2.1f, 1.6f, .5f), true), InteractKind.Bed, 0, car);
            var slots = new List<Transform>();
            void Slot(float x, float y, float z, Quaternion turn)
            {
                var a = Anchor(root.transform, "Trunk" + slots.Count, new Vector3(x, y, z));
                a.rotation = turn;
                slots.Add(a);
            }
            // two spare wheels behind the cab, two jerrycans, three small things on the locker's floor and three on its shelf
            foreach (float x in new[] { .48f, -.48f }) Slot(x, .845f, .185f, Quaternion.identity);
            foreach (float z in new[] { -.16f, -.40f }) Slot(.76f, .425f, z, Quaternion.identity);
            foreach (float y in new[] { .425f, .725f })
                foreach (float z in new[] { -.68f, -.91f, -1.14f }) Slot(.84f, y, z, Quaternion.Euler(0, 90, 0));
            car.TrunkSlots = slots.ToArray();
            Effects(root);

            var cargo = root.AddComponent<CarCargo>();
            (cargo.Thud, cargo.Crack, cargo.Ratchet) = (Clip("Thud"), Clip("Crack"), Clip("Ratchet"));
            root.AddComponent<Trade>().Cash = Clip("Cash");
            root.AddComponent<Freight>();
            return Save(root, "Car");
        }

        /// What dangles and nods in the cab. Small things in the shade: none of them needs a shadow of its own.
        static void Decor(GameObject root, GameObject model)
        {
            var decor = root.AddComponent<CabDecor>();
            decor.Parts = new[]
            {
                new CabDecor.Swing { Part = Find(model, "Beads"), Hz = 1.5f, Damping = .20f, Gain = .7f, Side = 24, Ahead = 15, Back = 9 },
                new CabDecor.Swing { Part = Find(model, "Tassel"), From = 0, Hz = 3.4f, Damping = .30f, Side = 32, Ahead = 22, Back = 16 },
                new CabDecor.Swing { Part = Find(model, "Scent"), Hz = 1.25f, Damping = .18f, Gain = .7f, Side = 24, Ahead = 18, Back = 24 },
                new CabDecor.Swing { Part = Find(model, "Valance"), Hz = 1.9f, Damping = .22f, Side = 1, Ahead = 6, Back = 12, Hinge = true },
                new CabDecor.Swing { Part = Find(model, "DogHead"), Hz = 2.1f, Damping = .10f, Side = 18, Ahead = 18, Back = 18, Nods = true },
            };
            decor.Small = new[] { "Beads", "Tassel", "Scent", "Valance", "DogHead", "Needle", "NeedleRpm", "NeedleFuel" }.Select(n => (Renderer)Find(model, n).GetComponent<MeshRenderer>()).ToArray();
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
                if (r.name.StartsWith("Lamp") || decor.Small.Contains(r)) r.shadowCastingMode = ShadowCastingMode.Off;
        }

        static void Effects(GameObject root)
        {
            var fx = root.AddComponent<CarEffects>();
            var engine = Anchor(root.transform, "EngineSound", new Vector3(0, 1.1f, 2.5f));
            fx.EngineLoops = CarSounds.Where(s => s.rpm > 0).Select(s => Loop(engine, s.name)).ToArray();
            fx.LoopRpm = CarSounds.Where(s => s.rpm > 0).Select(s => s.rpm / 1.5f).ToArray(); // a big engine sounds like that at two thirds of the revs
            fx.Starter = Loop(engine, "Starter");
            fx.CoughClip = Clip("Cough");
            fx.Exhaust = Find(root, "Exhaust");
            fx.Muffler = engine.gameObject.AddComponent<AudioLowPassFilter>();
            var tyres = Anchor(root.transform, "RollSound", new Vector3(0, .2f, 0));
            fx.Roll = Loop(tyres, "Roll");
            fx.RollTone = tyres.gameObject.AddComponent<AudioLowPassFilter>();
            fx.Skid = Loop(Anchor(root.transform, "SkidSound", new Vector3(0, .2f, -1.9f)), "Skid");
            fx.Hits = Speaker(Anchor(root.transform, "HitSound", new Vector3(0, .9f, 0)));
            (fx.BumpClip, fx.CrashClip, fx.SplashClip) = (Clip("Bump"), Clip("Crash"), Clip("Splash"));
            root.AddComponent<CarCrash>();

            fx.Dust = Particles(root.transform, "Dust", 300);
            var ps = fx.Dust;
            var slow = ps.limitVelocityOverLifetime;
            slow.enabled = true;
            slow.limit = .25f;
            slow.dampen = .06f;
            Grow(ps);
            var harm = root.AddComponent<CarDamage>();
            harm.BurstClip = Clip("Burst");
            harm.Panels = new[] { "Body", "BodyGlass", "Bed", "Gate" }.Select(n => Find(root, n).GetComponent<MeshFilter>()).ToArray();
            harm.Smoke = Particles(root.transform, "Smoke", 80);
            var rise = harm.Smoke.main;
            rise.gravityModifier = -.05f;
            Grow(harm.Smoke);

            fx.Water = Particles(root.transform, "Water", 200);
            var drops = fx.Water.main;
            drops.gravityModifier = 1.1f;
        }

        /// Puffs swell and fade.
        static void Grow(ParticleSystem ps)
        {
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, .3f, 0, 2.4f), new Keyframe(1, 1)));
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0) }, new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .04f), new GradientAlphaKey(.55f, .45f), new GradientAlphaKey(0, 1) });
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = fade;
        }

        /// A system that only shows what CarEffects emits.
        static ParticleSystem Particles(Transform parent, string name, int max)
        {
            var g = Anchor(parent, name, Vector3.zero).gameObject;
            var ps = g.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = true;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.enabled = false; // CarEffects emits
            var shape = ps.shape;
            shape.enabled = false;
            var r = g.GetComponent<ParticleSystemRenderer>();
            r.sortMode = ParticleSystemSortMode.Distance;
            r.sharedMaterial = mats["Dust"];
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        static T Mat<T>(string file) where T : UnityEngine.Object, new()
        {
            string p = Root + "Materials/" + file;
            var a = AssetDatabase.LoadAssetAtPath<T>(p);
            if (!a) AssetDatabase.CreateAsset(a = new T(), p);
            EditorUtility.SetDirty(a);
            return a;
        }

        static void Tag(Interactable it, InteractKind kind, int index, Car car)
        {
            it.Kind = kind;
            it.Index = index;
            it.Car = car;
        }

        static void Network(GameObject g)
        {
            var no = g.AddComponent<NetworkObject>();
            no.AutoObjectParentSync = false;
            var nt = g.AddComponent<NetworkTransform>();
            nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
            nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
            nt.PositionThreshold = .003f;
            nt.RotAngleThreshold = .05f;
            nt.Interpolate = true;
        }

        static GameObject PlayerPrefab()
        {
            var root = new GameObject("Player") { layer = LayerPlayer };
            var cc = root.AddComponent<CharacterController>();
            cc.radius = .28f;
            cc.height = 1.64f;
            cc.center = Vector3.up * .86f;
            cc.slopeLimit = 48;
            cc.stepOffset = .3f;
            cc.skinWidth = .04f;
            var cap = root.AddComponent<CapsuleCollider>();
            cap.radius = .30f;
            cap.height = 1.64f;
            cap.center = Vector3.up * .86f;
            cap.isTrigger = true;
            Network(root);
            var p = root.AddComponent<Player>();
            (p.GhostFree, p.GhostTaken, p.FrameFree, p.FrameTaken) = (mats["GhostFree"], mats["GhostTaken"], mats["FrameFree"], mats["FrameTaken"]);
            p.FrameMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            root.AddComponent<Inventory>();
            root.AddComponent<BedRider>();
            root.AddComponent<Skills>();
            var needs = root.AddComponent<Needs>();
            needs.Stink = Stink(root.transform);
            p.Capsule = cap;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Model("Character"), root.transform);
            var body = p.Body = model.AddComponent<PlayerBody>();
            var aim = Box<Interactable>(model.transform, "PlayerTrigger", LayerInteract, new Vector3(0, .86f, 0), new Vector3(.58f, 1.66f, .54f), true);
            aim.Kind = InteractKind.Player;
            aim.Player = p;
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            if (skins.Length != 2) throw new Exception("Expected 2 skinned meshes, got " + skins.Length);
            foreach (var s in skins) { s.updateWhenOffscreen = true; s.gameObject.layer = LayerPlayer; s.quality = SkinQuality.Bone4; }
            body.AccentRenderers = skins;
            body.HeadRenderer = skins.First(s => s.sharedMesh.name == "Head" || s.name == "Head");
            body.AccentMaterials = Enumerable.Range(0, 4).Select(i => mats["Accent_" + i]).ToArray();
            return Save(root, "Player");
        }

        /// Little puffs that rise around someone who needs a wash.
        static ParticleSystem Stink(Transform parent)
        {
            var g = new GameObject("Stink");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = Vector3.up * .95f;
            var ps = g.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.startLifetime = 1.9f;
            main.startSpeed = .12f;
            main.startSize = new ParticleSystem.MinMaxCurve(.05f, .11f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -.03f;
            var emission = ps.emission;
            emission.rateOverTime = 7;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .42f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(new Keyframe(0, 0), new Keyframe(.25f, 1), new Keyframe(1, 0)));
            var r = g.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh;
            r.mesh = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");
            r.sharedMaterial = mats["Stink"];
            r.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        /// One networked prefab for every kind; the kind picks the model.
        static GameObject ItemPrefab()
        {
            var root = new GameObject("Item") { layer = LayerItem };
            var no = root.AddComponent<NetworkObject>();
            no.AutoObjectParentSync = false;
            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1;
            rb.angularDamping = 3;
            rb.linearDamping = .1f;
            rb.isKinematic = true;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var it = root.AddComponent<Item>();
            it.Body = rb;
            var kinds = Enum.GetNames(typeof(ItemKind));
            it.Models = new GameObject[kinds.Length];
            it.Solids = new Collider[kinds.Length];
            var source = Model("Items");
            for (int i = 0; i < kinds.Length; i++)
            {
                var from = Find(source, kinds[i]);
                var mesh = from.GetComponent<MeshFilter>().sharedMesh;
                var m = it.Models[i] = new GameObject(kinds[i]) { layer = LayerItem };
                m.transform.SetParent(root.transform, false);
                m.AddComponent<MeshFilter>().sharedMesh = mesh;
                m.AddComponent<MeshRenderer>().sharedMaterials = from.GetComponent<MeshRenderer>().sharedMaterials;
                m.SetActive(false);
                // On the root, so hiding a model never changes the physics.
                var b = root.AddComponent<BoxCollider>();
                b.center = mesh.bounds.center;
                b.size = mesh.bounds.size;
                b.enabled = false;
                it.Solids[i] = b;
            }
            GameObject Part(string name)
            {
                var from = Find(source, name);
                var m = new GameObject(name) { layer = LayerItem };
                m.transform.SetParent(root.transform, false);
                m.AddComponent<MeshFilter>().sharedMesh = from.GetComponent<MeshFilter>().sharedMesh;
                m.AddComponent<MeshRenderer>().sharedMaterials = from.GetComponent<MeshRenderer>().sharedMaterials;
                m.SetActive(false);
                return m;
            }
            var goods = kinds.Skip((int)ItemKind.Melons).Take(Trade.Kinds).ToArray();
            it.Broken = goods.Select(k => Part(k + "Bad")).ToArray();
            it.Straps = goods.Select(k => Part(k + "Strap")).ToArray();
            it.Tags = goods.Select(k => Part(k + "Tag")).ToArray();
            it.Sling = Part("FridgeSling");
            // Lies on the band around the notes, to be read by whoever holds them.
            it.Sum = Letters(root.transform, Vector3.zero, TextAnchor.MiddleCenter, .030f, Palette.Tone(Palette.Ink, -1));
            it.Sum.transform.localRotation = Quaternion.Euler(90, 0, 0);
            it.Sum.gameObject.layer = LayerItem;
            it.Sum.gameObject.SetActive(false);
            var raised = Find(source, "JackUp");
            it.RaisedJack = new GameObject("JackUp") { layer = LayerItem };
            it.RaisedJack.transform.SetParent(root.transform, false);
            it.RaisedJack.AddComponent<MeshFilter>().sharedMesh = raised.GetComponent<MeshFilter>().sharedMesh;
            it.RaisedJack.AddComponent<MeshRenderer>().sharedMaterials = raised.GetComponent<MeshRenderer>().sharedMaterials;
            it.RaisedJack.SetActive(false);
            var spot = Spot(root.transform, InteractKind.Item, Vector3.zero, .15f);
            spot.Item = it;
            it.Trigger = spot.GetComponent<SphereCollider>();
            return Save(root, "Item");
        }

        /// Metres from which roof tiles, stones and window frames are drawn.
        const float FineDetail = 140;

        /// All settlements, each on its own lot. One shopkeeper looks after them.
        static Station BuildSettlements(Spawn[] places, GameObject itemPrefab)
        {
            var roots = places.Select((at, i) =>
            {
                var root = new GameObject(Settlements[i]).transform;
                root.SetPositionAndRotation(new Vector3(at.x, at.y, at.z), Quaternion.Euler(0, at.yaw, 0));
                return root;
            }).ToArray();
            var station = roots[1].gameObject.AddComponent<Station>();
            station.ItemPrefab = itemPrefab.GetComponent<Item>();
            var stock = new List<Station.Goods>();
            station.Depots = new Interactable[Trade.Places.Length];
            station.Jobs = new Interactable[Trade.Places.Length * Freight.PerPlace];
            station.LoadSpots = new Transform[Trade.Places.Length * Freight.SpotsPerPlace];
            for (int i = 0; i < roots.Length; i++) Furnish(station, stock, i, roots[i]);
            station.Stock = stock.ToArray();
            if (station.Depots.Concat(station.Jobs).Any(d => !d) || station.LoadSpots.Any(l => !l)) throw new Exception("A settlement lacks its depot, notices or loading place");
            return station;
        }

        /// Puts up a place's model with everything its anchors stand for.
        static void Furnish(Station station, List<Station.Goods> stock, int index, Transform root)
        {
            byte own = (byte)index;
            string place = Settlements[index];
            var board = new GameObject("Board").AddComponent<Board>();
            (board.Place, board.Papers, board.Slips) = (own, new GameObject[Freight.PerPlace], new TextMesh[Freight.PerPlace]);
            board.transform.SetParent(root, false);
            foreach (Transform c in Model(place).transform)
            {
                if (c.TryGetComponent(out MeshFilter filter))
                {
                    var g = new GameObject(c.name) { isStatic = true };
                    g.transform.SetParent(root, false);
                    g.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    g.AddComponent<MeshRenderer>().sharedMaterials = c.GetComponent<MeshRenderer>().sharedMaterials;
                    if (c.name == place) g.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                    if (c.name == place + "Detail") Land.Hide(g, FineDetail, g.GetComponent<MeshRenderer>());
                    if (c.name.StartsWith("Slip")) (g.isStatic, g.transform.localPosition, g.GetComponent<MeshRenderer>().shadowCastingMode, board.Papers[c.name[^1] - '0']) = (false, c.localPosition, ShadowCastingMode.Off, g);
                    continue;
                }
                var a = new GameObject(c.name).transform;
                a.SetParent(root, false);
                a.localPosition = c.localPosition;
                var part = c.name.Split('_');
                if (part[0] == "Goods")
                {
                    var kind = Enum.Parse<ItemKind>(part[1]);
                    stock.Add(new Station.Goods { Kind = kind, At = a, Depot = own });
                }
                else if (part[0] == "Depot")
                {
                    var spot = Spot(a, InteractKind.Depot, Vector3.zero, .75f);
                    spot.Index = own;
                    station.Depots[own] = spot;
                }
                else if (part[0] == "Rest") station.Rest = a;
                else if (part[0] == "Load") station.LoadSpots[own * Freight.SpotsPerPlace + int.Parse(part[2])] = a;
                else if (part[0] == "Board")
                {
                    board.transform.localPosition = c.localPosition;
                    WriteOn(board);
                }
                else if (part[0] == "Job")
                {
                    int n = int.Parse(part[2]);
                    var notice = Box<Interactable>(a, "JobTrigger", LayerInteract, Vector3.zero, new Vector3(.52f, .48f, .12f), true);
                    (notice.Kind, notice.Index) = (InteractKind.Job, own * Freight.PerPlace + n);
                    station.Jobs[notice.Index] = notice;
                    board.Slips[n] = Letters(a, Vector3.up * .05f, TextAnchor.MiddleCenter, .062f, Palette.Tone(Palette.Ink, -1));
                }
                else Spot(a, Enum.Parse<InteractKind>(part[0]), Vector3.zero, part[0] == "Tap" ? .38f : .45f);
            }
        }

        /// The price list: four columns that share their lines.
        static void WriteOn(Board board)
        {
            Color chalk = Palette.Tone(Palette.Cream, 3);
            TextMesh Column(float x, TextAnchor anchor, Color c) => Letters(board.transform, new Vector3(x, 0, 0), anchor, .092f, c);
            board.Goods = Column(-.82f, TextAnchor.UpperLeft, chalk);
            board.Buy = Column(-.16f, TextAnchor.UpperRight, chalk);
            board.Sell = Column(.10f, TextAnchor.UpperRight, chalk);
            board.Heard = Column(.82f, TextAnchor.UpperRight, Palette.Tone(Palette.Stone, 1));
            board.Font = AssetDatabase.LoadAssetAtPath<Font>(Root + "UI/VarelaRound-Regular.ttf");
            board.Letters = mats["Letters"];
            (board.Up, board.Down) = (Palette.Tone(Palette.Moss, 1), Palette.Tone(Palette.Terra, 1));
        }

        /// Writing that faces the road like the signs do. x to the right as you read it; size of a letter in metres.
        static TextMesh Letters(Transform parent, Vector3 at, TextAnchor anchor, float size, Color c)
        {
            var g = new GameObject("Letters");
            g.transform.SetParent(parent, false);
            g.transform.localRotation = Quaternion.Euler(0, 180, 0);
            g.transform.localPosition = new Vector3(-at.x, at.y, .004f);
            var t = g.AddComponent<TextMesh>();
            t.font = AssetDatabase.LoadAssetAtPath<Font>(Root + "UI/VarelaRound-Regular.ttf");
            t.fontSize = 72;
            t.characterSize = size * 10 / t.fontSize;
            t.anchor = anchor;
            t.alignment = anchor switch { TextAnchor.UpperRight => TextAlignment.Right, TextAnchor.UpperLeft => TextAlignment.Left, _ => TextAlignment.Center };
            t.color = c;
            t.richText = true;
            var r = g.GetComponent<MeshRenderer>();
            r.sharedMaterial = mats["Letters"];
            r.shadowCastingMode = ShadowCastingMode.Off;
            return t;
        }

        // --- scene ------------------------------------------------------------------------------------------------

        static void Scene(Dictionary<string, GameObject> props, GameObject carPrefab, GameObject playerPrefab, GameObject itemPrefab)
        {
            var world = JsonUtility.FromJson<World>(File.ReadAllText(Root + "Art/World.json"));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // light and atmosphere, all from the palette
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = SunRotation;
            sun.color = Color.Lerp(Color.white, Palette.Tone(Palette.Sand, 1), .55f);
            sun.intensity = 1.8f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = .82f;
            RenderSettings.sun = sun;
            RenderSettings.skybox = mats["Sky"];
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.Tone(Palette.Sage, 1);
            RenderSettings.ambientEquatorColor = Palette.Stone;
            RenderSettings.ambientGroundColor = Palette.Taupe;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = Color.Lerp(Palette.Tone(Palette.Sand, 2), Palette.Tone(Palette.Sage, 2), .4f);
            RenderSettings.fogStartDistance = 60;
            RenderSettings.fogEndDistance = 850;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0;

            var air = new GameObject("Atmosphere").AddComponent<Atmosphere>();
            air.Mist = Color.Lerp(Palette.Tone(Palette.Sand, 3), Palette.Tone(Palette.Sage, 3), .35f);
            air.Top = world.spawn.y - 2;

            var volume = new GameObject("Post").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Profile();

            var land = new GameObject("Land").AddComponent<Land>();
            (land.Size, land.Pieces, land.Ground, land.Foliage) = (world.size, world.pieces, mats["Ground"], mats["Foliage"]);
            land.Kinds = world.kinds.Select(k => props[k]).ToArray();
            land.Blades = GrassColours();
            for (int i = 0; i < 4; i++) // nobody walks off the edge of the world
            {
                var wall = Box<BoxCollider>(land.transform, "Edge", 0, Vector3.zero, new Vector3(world.size, 500, 2), false);
                wall.transform.localRotation = Quaternion.Euler(0, 90 * i, 0);
                wall.transform.localPosition = wall.transform.localRotation * Vector3.forward * (world.size / 2 - 8);
            }

            var road = new GameObject("Road").AddComponent<RoadPath>();
            (road.Roads, road.Puddles, road.Rough) = (world.roads, world.puddles, world.rough);
            road.Yards = world.places.Select(p => new RoadPath.Yard { x = p.x, y = p.y, z = p.z, yaw = p.yaw, w = 10.5f, d = 11 }).Concat(world.yards).ToArray();

            var station = BuildSettlements(world.places, itemPrefab);

            var sp = world.spawn;
            var car = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
            car.transform.SetPositionAndRotation(new Vector3(sp.x, sp.y + .06f, sp.z), Quaternion.Euler(0, sp.yaw, 0));

            land.Open(); // only while things are put on it
            land.Hold(car.transform.position, 20);
            var spawns = new GameObject("SpawnPoints").transform;
            var points = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                float side = i % 2 == 0 ? -1 : 1;
                Vector3 p = car.transform.TransformPoint(new Vector3(side * 2.6f, 0, i < 2 ? 1.6f : -2.4f));
                if (!Physics.Raycast(p + Vector3.up * 10, Vector3.down, out var hit, 30, 1)) throw new Exception("No ground under spawn " + i);
                points[i] = Anchor(spawns, "Spawn" + i, hit.point + Vector3.up * .05f);
                points[i].rotation = car.transform.rotation * Quaternion.Euler(0, side < 0 ? 90 : -90, 0);
            }

            // what the four friends start with, beside the car
            var start = new GameObject("StartingGoods").transform;
            var first = new[] { ItemKind.Bag, ItemKind.Cash, ItemKind.Canteen, ItemKind.Canteen, ItemKind.Apple, ItemKind.Apple, ItemKind.Sandwich, ItemKind.FirstAid, ItemKind.Paper };
            for (int i = 0; i < first.Length; i++)
            {
                Vector3 p = car.transform.TransformPoint(new Vector3(-.9f + (i % 4) * .6f, 0, -6.3f - i / 4 * .55f));
                if (!Physics.Raycast(p + Vector3.up * 10, Vector3.down, out var hit, 30, 1)) throw new Exception("No ground under starting item " + i);
                var a = Anchor(start, first[i].ToString(), hit.point);
                a.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal) * car.transform.rotation * Quaternion.Euler(0, 180, 0);
                station.Stock = station.Stock.Append(new Station.Goods { Kind = first[i], At = a, Once = true }).ToArray();
            }

            land.Close();

            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.gameObject.AddComponent<AudioListener>();
            cam.fieldOfView = Land.ViewAngle;
            cam.nearClipPlane = .04f;
            cam.farClipPlane = 900;
            cam.transform.position = car.transform.TransformPoint(new Vector3(6, 2.5f, 8));
            land.Eye = cam.transform;
            var cd = cam.GetUniversalAdditionalCameraData();
            cd.renderPostProcessing = true;

            var nmGo = new GameObject("NetworkManager");
            var transport = nmGo.AddComponent<UnityTransport>();
            var nm = nmGo.AddComponent<NetworkManager>();
            nm.NetworkConfig ??= new NetworkConfig();
            nm.NetworkConfig.NetworkTransport = transport;
            nm.NetworkConfig.PlayerPrefab = playerPrefab;
            nm.NetworkConfig.ConnectionApproval = true;
            nm.NetworkConfig.TickRate = 50;
            nm.RunInBackground = true;
            string listPath = Root + "Settings/NetworkPrefabs.asset";
            var list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(listPath);
            if (!list) AssetDatabase.CreateAsset(list = ScriptableObject.CreateInstance<NetworkPrefabsList>(), listPath);
            if (!list.Contains(playerPrefab)) list.Add(new NetworkPrefab { Prefab = playerPrefab });
            if (!list.Contains(itemPrefab)) list.Add(new NetworkPrefab { Prefab = itemPrefab });
            EditorUtility.SetDirty(list);
            nm.NetworkConfig.Prefabs.NetworkPrefabsLists = new List<NetworkPrefabsList> { list };

            var session = new GameObject("Game").AddComponent<GameSession>();
            session.SpawnPoints = points;
            session.Camera = cam;
            session.TitleFocus = car.transform;

            string panelPath = Root + "UI/Panel.asset";
            var panel = AssetDatabase.LoadAssetAtPath<PanelSettings>(panelPath);
            if (!panel) AssetDatabase.CreateAsset(panel = ScriptableObject.CreateInstance<PanelSettings>(), panelPath);
            panel.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Root + "UI/Runtime.tss");
            panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            panel.referenceResolution = new Vector2Int(1920, 1080);
            panel.match = 1;
            EditorUtility.SetDirty(panel);
            var ui = new GameObject("HUD").AddComponent<UIDocument>();
            ui.panelSettings = panel;
            ui.visualTreeAsset = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Root + "UI/Hud.uxml");
            var hud = ui.gameObject.AddComponent<Hud>();
            ui.gameObject.AddComponent<Rumble>();
            hud.Icons = Icons();
            hud.SkillArt = SkillPictures();
            hud.NeedPictures = new[] { "Food", "Water", "Toilet" }.SelectMany(n => new[] { Picture("Need_" + n), Picture("Need_" + n + "_Full") }).ToArray();
            hud.SkillArt.Voice = ui.gameObject.AddComponent<AudioSource>();
            hud.SkillArt.Voice.playOnAwake = false;
            hud.SkillArt.Learned = Clip("Thud");
            hud.Post = volume;
            if (!panel.themeStyleSheet || !ui.visualTreeAsset) throw new Exception("UI assets missing");

            EditorSceneManager.SaveScene(scene, ScenePath);
            // NetworkObject ids of scene objects are only assigned once the scene exists on disk.
            scene = EditorSceneManager.OpenScene(ScenePath);
            var no = UnityEngine.Object.FindFirstObjectByType<Car>().GetComponent<NetworkObject>();
            var hash = new SerializedObject(no).FindProperty("GlobalObjectIdHash").uintValue;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log($"BUILDER car hash {hash}, player hash {new SerializedObject(playerPrefab.GetComponent<NetworkObject>()).FindProperty("GlobalObjectIdHash").uintValue}, renderers {UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None).Length}");

            var rest = EditorBuildSettings.scenes.Where(s => s.path != ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }.Concat(rest).ToArray();
        }

        /// Five tones, five corners of a blade: dark at the root, light at the tip.
        static Color32[] GrassColours()
        {
            var tones = new[] { (Palette.Moss, 0f), (Palette.Moss, 1f), (Palette.Olive, 1f), (Palette.Gold, 1f), (Palette.Moss, -1f) };
            var along = new[] { -1.6f, -1.6f, .3f, .3f, 1.5f };
            return tones.SelectMany(t => along.Select(a =>
            {
                float tone = Mathf.Clamp(t.Item2 + a, -3, 4);
                Color c = Color.Lerp(Palette.Tone(t.Item1, Mathf.FloorToInt(tone)), Palette.Tone(t.Item1, Mathf.CeilToInt(tone)), tone - Mathf.Floor(tone));
                c.a = 0; // the plain tile of the texture sheet
                return (Color32)c;
            })).ToArray();
        }

        static VolumeProfile Profile()
        {
            string p = Root + "Settings/DrivePost.asset";
            AssetDatabase.DeleteAsset(p);
            var v = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(v, p);
            var tone = v.Add<Tonemapping>();
            tone.mode.Override(TonemappingMode.Neutral);
            var bloom = v.Add<Bloom>();
            bloom.intensity.Override(.3f);
            bloom.threshold.Override(1.05f);
            bloom.scatter.Override(.6f);
            var vig = v.Add<Vignette>();
            vig.color.Override(Palette.Tone(Palette.Ink, -2));
            vig.intensity.Override(.2f);
            vig.smoothness.Override(.5f);
            var ca = v.Add<ColorAdjustments>();
            ca.saturation.Override(6);
            ca.contrast.Override(5);
            foreach (var c in v.components) AssetDatabase.AddObjectToAsset(c, v);
            EditorUtility.SetDirty(v);
            return v;
        }
    }
}
