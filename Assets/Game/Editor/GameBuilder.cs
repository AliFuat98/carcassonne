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
        const int LayerPlayer = 6, LayerCar = 7, LayerInteract = 8;

        [Serializable] class Item { public string kind; public float x, y, z, yaw, scale; }
        [Serializable] class Spawn { public float x, y, z, yaw; }
        [Serializable] class World { public Spawn spawn; public Vector3[] road; public Item[] items; }

        static readonly Dictionary<string, Material> mats = new();

        [MenuItem("Yola Çık/Sahneyi ve prefabları yeniden oluştur")]
        public static void BuildAll()
        {
            Settings();
            Textures();
            Materials();
            Models();
            var props = Props();
            var car = CarPrefab();
            var player = PlayerPrefab();
            Scene(props, car, player);
            AssetDatabase.SaveAssets();
            Debug.Log("BUILDER done");
        }

        [MenuItem("Yola Çık/Windows sürümü al")]
        public static void BuildRelease() => Build("Builds/YolaCik/YolaCik.exe", BuildOptions.None);

        public static void BuildTest() => Build("Builds/Test/Test.exe", BuildOptions.Development);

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
            tags.ApplyModifiedPropertiesWithoutUndo();
            Physics.IgnoreLayerCollision(LayerPlayer, LayerCar, true);
            Physics.IgnoreLayerCollision(LayerPlayer, LayerPlayer, true);
            for (int i = 0; i < 32; i++) Physics.IgnoreLayerCollision(LayerInteract, i, true);
            // A host that loses focus must keep running or everyone else freezes.
            PlayerSettings.runInBackground = true;
            PlayerSettings.resizableWindow = true;

            var rp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/PC_RPAsset.asset");
            rp.shadowDistance = 110;
            rp.msaaSampleCount = 4;
            EditorUtility.SetDirty(rp);

            // The template's ambient occlusion is tuned for large rooms and stains the car interior.
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath("Assets/Settings/PC_Renderer.asset"))
            {
                if (!o || o.GetType().Name != "ScreenSpaceAmbientOcclusion") continue;
                var s = new SerializedObject(o);
                s.FindProperty("m_Settings.Radius").floatValue = .12f;
                s.FindProperty("m_Settings.Intensity").floatValue = .35f;
                s.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        static void Textures()
        {
            Tex("Palette", t => { t.filterMode = FilterMode.Point; t.mipmapEnabled = false; t.textureCompression = TextureImporterCompression.Uncompressed; });
            Tex("Ground", t => { t.anisoLevel = 8; t.wrapMode = TextureWrapMode.Clamp; t.textureCompression = TextureImporterCompression.CompressedHQ; });
            Tex("GroundDetail", t => { t.sRGBTexture = false; t.anisoLevel = 8; t.wrapMode = TextureWrapMode.Repeat; });
        }

        static void Tex(string name, Action<TextureImporter> set)
        {
            string p = Root + "Art/" + name + ".png";
            AssetDatabase.ImportAsset(p);
            var t = (TextureImporter)AssetImporter.GetAtPath(p);
            set(t);
            t.SaveAndReimport();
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

        static void Emit(Material m, Color c)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.SetColor("_EmissionColor", c);
        }

        static void Materials()
        {
            var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Art/Palette.png");
            Lit("Palette", Color.white, .22f, palette);
            var foliage = Lit("Foliage", Color.white, 0, palette);
            foliage.SetFloat("_Cull", 0);
            foliage.doubleSidedGI = true;
            foreach (var m in new[] { foliage }) { m.SetFloat("_SpecularHighlights", 0); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); m.SetFloat("_EnvironmentReflections", 0); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF"); }

            var ground = Lit("Ground", Color.white, 0, AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Art/Ground.png"));
            ground.SetTexture("_DetailAlbedoMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Art/GroundDetail.png"));
            ground.SetTextureScale("_DetailAlbedoMap", Vector2.one * 90);
            ground.EnableKeyword("_DETAIL_MULX2");
            ground.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            ground.SetFloat("_SpecularHighlights", 0);
            ground.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            ground.SetFloat("_EnvironmentReflections", 0);

            var glassColor = Palette.Tone(Palette.Sage, 2);
            glassColor.a = .16f;
            var glass = Lit("Glass", glassColor, .85f);
            glass.SetFloat("_Surface", 1);
            glass.SetFloat("_Blend", 0);
            glass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            glass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_SrcBlendAlpha", 1);
            glass.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            glass.SetFloat("_ZWrite", 0);
            glass.SetFloat("_Cull", 0);
            glass.SetFloat("_BlendModePreserveSpecular", 0);
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            glass.SetShaderPassEnabled("DepthOnly", false);
            glass.SetShaderPassEnabled("ShadowCaster", false);
            glass.renderQueue = (int)RenderQueue.Transparent;

            Emit(Lit("Glow", Palette.Tone(Palette.Cream, 3), .5f), Palette.Tone(Palette.Cream, 2) * .55f);
            Emit(Lit("Tail", Palette.Tone(Palette.Wine, 1), .5f), Palette.Rust * .5f);
            for (int i = 0; i < 4; i++) Lit("Accent_" + i, Palette.Players[i], .12f);
            mats["Accent"] = mats["Accent_0"];

            var sky = Mat("Sky", "Yol/Palette Sky");
            sky.SetColor("_Top", Color.Lerp(Palette.Sage, Palette.Teal, .22f));
            sky.SetColor("_Middle", Palette.Tone(Palette.Sage, 2));
            sky.SetColor("_Horizon", Palette.Tone(Palette.Sand, 2));
            sky.SetColor("_Cloud", Palette.Tone(Palette.Cream, 3));
            sky.SetColor("_CloudShade", Palette.Tone(Palette.Stone, 1));
            sky.SetColor("_Sun", Palette.Tone(Palette.Cream, 4));
            sky.SetVector("_SunDir", -(SunRotation * Vector3.forward));
        }

        static Quaternion SunRotation => Quaternion.Euler(40, 128, 0);

        // --- models ------------------------------------------------------------------------------------------

        static void Models()
        {
            foreach (var n in new[] { "Car", "Character", "Terrain", "Props" })
            {
                string p = Root + "Art/Models/" + n + ".fbx";
                AssetDatabase.ImportAsset(p);
                var imp = (ModelImporter)AssetImporter.GetAtPath(p);
                imp.animationType = n == "Character" ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None; // Generic keeps the skin weights
                imp.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                imp.importAnimation = false;
                imp.importCameras = imp.importLights = imp.importBlendShapes = false;
                imp.isReadable = n is "Props" or "Terrain";
                imp.importNormals = ModelImporterNormals.Import;
                imp.importTangents = ModelImporterTangents.None;
                imp.meshCompression = ModelImporterMeshCompression.Off;
                foreach (var m in new[] { "Palette", "Glass", "Glow", "Tail", "Accent", "Ground", "Foliage" })
                    imp.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m), mats[m]);
                imp.SaveAndReimport();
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
            foreach (Transform c in Model("Props").transform)
            {
                if (Quaternion.Angle(c.localRotation, Quaternion.identity) > .1f || Mathf.Abs(c.localScale.x - 1) > .001f)
                    throw new Exception($"{c.name} is not baked: {c.localEulerAngles} {c.localScale}");
                var mesh = c.GetComponent<MeshFilter>().sharedMesh;
                var g = new GameObject(c.name);
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                g.AddComponent<MeshRenderer>().sharedMaterials = c.GetComponent<MeshRenderer>().sharedMaterials;
                if (c.name.StartsWith("Pine") || c.name.StartsWith("Broad") || c.name.StartsWith("Poplar") || c.name == "Sign")
                {
                    var k = g.AddComponent<CapsuleCollider>();
                    k.radius = c.name == "Sign" ? .09f : .24f;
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
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Model("Car"), root.transform);
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>())
                if (r.name.Contains("Glass")) r.shadowCastingMode = ShadowCastingMode.Off;

            var rb = root.AddComponent<Rigidbody>();
            rb.mass = 1200;
            rb.linearDamping = .02f;
            rb.angularDamping = .25f;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
            var no = root.AddComponent<NetworkObject>();
            no.DontDestroyWithOwner = true; // a driver who disconnects must not take the car along
            no.AutoObjectParentSync = false;
            root.AddComponent<CarSync>();
            var car = root.AddComponent<Car>();

            var slide = Mat<PhysicsMaterial>("CarBody.physicMaterial");
            slide.dynamicFriction = slide.staticFriction = .25f;
            slide.bounciness = .08f;
            var body = new[]
            {
                Box<BoxCollider>(root.transform, "Hull", LayerCar, new Vector3(0, .74f, 0), new Vector3(1.68f, .56f, 4.2f), false),
                Box<BoxCollider>(root.transform, "Cabin", LayerCar, new Vector3(0, 1.34f, -.72f), new Vector3(1.42f, .66f, 2.4f), false),
                Box<BoxCollider>(root.transform, "Luggage", LayerCar, new Vector3(0, 1.82f, -.85f), new Vector3(1.1f, .30f, 1.65f), false),
            };
            foreach (var b in body) b.sharedMaterial = slide;
            car.BodyColliders = body;

            car.Doors = new Transform[4]; car.SeatAnchors = new Transform[4]; car.HandlesOutside = new Transform[4];
            car.HandlesInside = new Transform[4]; car.WheelMeshes = new Transform[4]; car.Wheels = new WheelCollider[4];
            for (int i = 0; i < 4; i++)
            {
                float side = i % 2 == 0 ? -1 : 1;
                bool front = i < 2;
                var door = car.Doors[i] = Find(model, "Door_" + i);
                if (Quaternion.Angle(door.rotation, Quaternion.identity) > .1f) throw new Exception("Door not baked " + door.eulerAngles);
                float len = front ? 1.0f : .77f;
                Tag(Box<Interactable>(door, "DoorTrigger", LayerInteract, new Vector3(-side * .03f, .31f, -len / 2), new Vector3(.20f, 1.15f, len), true), InteractKind.Door, i, car);
                car.HandlesOutside[i] = Anchor(door, "HandleOutside", Find(model, "HandleOut_" + i).position);
                car.HandlesInside[i] = Anchor(door, "HandleInside", new Vector3(side * .70f, .90f, door.position.z - .24f));

                car.SeatAnchors[i] = Anchor(root.transform, "Seat" + i, Find(model, "Seat_" + i).position);
                Vector3 s = car.SeatAnchors[i].localPosition;
                Tag(Box<Interactable>(root.transform, "SeatTrigger" + i, LayerInteract, s + new Vector3(0, .18f, -.08f), new Vector3(.52f, .95f, .62f), true), InteractKind.Seat, i, car);
                Tag(Box<Interactable>(root.transform, "Doorway" + i, LayerInteract, new Vector3(side * .80f, 1.02f, door.position.z - len / 2 - .12f), new Vector3(.22f, 1.25f, len + .24f), true), InteractKind.Doorway, i, car);

                var wm = car.WheelMeshes[i] = Find(model, "Wheel_" + i);
                var wg = new GameObject("WheelCollider" + i) { layer = LayerCar };
                wg.transform.SetParent(root.transform, false);
                wg.transform.localPosition = wm.position + Vector3.up * .10f;
                var w = car.Wheels[i] = wg.AddComponent<WheelCollider>();
                w.radius = .34f;
                w.mass = 24;
                w.suspensionDistance = .20f;
                w.forceAppPointDistance = .12f;
                w.wheelDampingRate = .4f;
                w.suspensionSpring = new JointSpring { spring = 34000, damper = 3600, targetPosition = .5f };
                var f = w.forwardFriction;
                f.stiffness = 1.7f;
                w.forwardFriction = f;
            }
            car.SteeringWheel = Find(model, "SteeringWheel");
            car.SteeringAxis = (Find(model, "SteeringAxis").position - car.SteeringWheel.position).normalized;
            car.Needle = Find(model, "Needle");
            car.PedalGas = Find(model, "PedalGas");
            car.PedalBrake = Find(model, "PedalBrake");
            return Save(root, "Car");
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
            cc.height = 1.72f;
            cc.center = Vector3.up * .90f;
            cc.slopeLimit = 48;
            cc.stepOffset = .3f;
            cc.skinWidth = .04f;
            var cap = root.AddComponent<CapsuleCollider>();
            cap.radius = .30f;
            cap.height = 1.72f;
            cap.center = Vector3.up * .90f;
            cap.isTrigger = true;
            Network(root);
            var p = root.AddComponent<Player>();
            p.Capsule = cap;
            var model = (GameObject)PrefabUtility.InstantiatePrefab(Model("Character"), root.transform);
            var body = p.Body = model.AddComponent<PlayerBody>();
            var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            if (skins.Length != 2) throw new Exception("Expected 2 skinned meshes, got " + skins.Length);
            foreach (var s in skins) { s.updateWhenOffscreen = true; s.gameObject.layer = LayerPlayer; s.quality = SkinQuality.Bone2; }
            body.AccentRenderers = skins;
            body.HeadRenderer = skins.First(s => s.sharedMesh.name == "Head" || s.name == "Head");
            body.AccentMaterials = Enumerable.Range(0, 4).Select(i => mats["Accent_" + i]).ToArray();
            return Save(root, "Player");
        }

        // --- scene ------------------------------------------------------------------------------------------------

        static void Scene(Dictionary<string, GameObject> props, GameObject carPrefab, GameObject playerPrefab)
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
            RenderSettings.fogStartDistance = 45;
            RenderSettings.fogEndDistance = 520;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.reflectionIntensity = 0;

            var volume = new GameObject("Post").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = Profile();

            var terrain = new GameObject("Terrain").transform;
            foreach (Transform c in Model("Terrain").transform)
            {
                bool grass = c.name.StartsWith("Grass");
                var g = new GameObject(c.name) { isStatic = true };
                g.transform.SetParent(terrain, false);
                g.transform.localPosition = c.localPosition;
                var mesh = c.GetComponent<MeshFilter>().sharedMesh;
                g.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = g.AddComponent<MeshRenderer>();
                r.sharedMaterials = c.GetComponent<MeshRenderer>().sharedMaterials;
                r.shadowCastingMode = grass ? ShadowCastingMode.Off : ShadowCastingMode.On;
                if (!grass) g.AddComponent<MeshCollider>().sharedMesh = mesh;
            }

            var scenery = new GameObject("Scenery").transform;
            foreach (var it in world.items)
            {
                var g = (GameObject)PrefabUtility.InstantiatePrefab(props[it.kind], scenery);
                g.transform.SetPositionAndRotation(new Vector3(it.x, it.y, it.z), Quaternion.Euler(0, it.yaw, 0));
                g.transform.localScale = Vector3.one * it.scale;
                g.isStatic = true;
            }
            new GameObject("Road").AddComponent<RoadPath>().Points = world.road;

            var sp = world.spawn;
            var car = (GameObject)PrefabUtility.InstantiatePrefab(carPrefab);
            car.transform.SetPositionAndRotation(new Vector3(sp.x, sp.y + .06f, sp.z), Quaternion.Euler(0, sp.yaw, 0));

            Physics.SyncTransforms();
            var spawns = new GameObject("SpawnPoints").transform;
            var points = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                float side = i % 2 == 0 ? -1 : 1;
                Vector3 p = car.transform.TransformPoint(new Vector3(side * 3.1f, 0, i < 2 ? 1.3f : -1.9f));
                if (!Physics.Raycast(p + Vector3.up * 10, Vector3.down, out var hit, 30, 1)) throw new Exception("No ground under spawn " + i);
                points[i] = Anchor(spawns, "Spawn" + i, hit.point + Vector3.up * .05f);
                points[i].rotation = car.transform.rotation * Quaternion.Euler(0, side < 0 ? 90 : -90, 0);
            }

            var cam = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.gameObject.AddComponent<AudioListener>();
            cam.fieldOfView = 68;
            cam.nearClipPlane = .04f;
            cam.farClipPlane = 700;
            cam.transform.position = car.transform.TransformPoint(new Vector3(4, 2, 5));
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
            ui.gameObject.AddComponent<Hud>();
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
