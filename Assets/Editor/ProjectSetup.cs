using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FloorIsLava.Characters;
using FloorIsLava.Gameplay;
using FloorIsLava.UI;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace FloorIsLava.EditorTools
{
    /// <summary>
    /// Rebuilds Floor Is Lava's generated content from source art, idempotently:
    /// player settings, materials (palette, glow, lava), platform/hazard prefabs, fighters, audio bank,
    /// the volcano arena scene and the title scene.
    /// Menu: Floor Is Lava/Rebuild Everything.  Batch: -executeMethod FloorIsLava.EditorTools.ProjectSetup.ApplyBatch
    /// </summary>
    public static class ProjectSetup
    {
        public const string ArenaScene = "Assets/Scenes/GameMaps/Arena_Volcano.unity";
        public const string MenuScene = "Assets/Scenes/Menu.unity";
        const string Mat = "Assets/Art/Materials";
        const string Vfx = "Assets/Art/VFX";
        const string Env = "Assets/Art/Environments/Volcano";
        const string Props = "Assets/Art/Props/Lava";
        const string PProps = "Assets/Prefabs/Platforms";
        const string PHaz = "Assets/Prefabs/Hazards";
        const string PEnv = "Assets/Prefabs/Environment";
        const string PChar = "Assets/Prefabs/Characters";

        [MenuItem("Floor Is Lava/Rebuild Everything")]
        public static void Apply()
        {
            ApplyPlayerSettings();
            AssetDatabase.Refresh();
            var mats = BuildMaterials();
            BuildPlatformPrefabs(mats);
            BuildHazardPrefabs(mats);
            BuildFighterPrefabs(mats);
            BuildAudioBank();
            BuildArenaScene(mats);
            AssetDatabase.SaveAssets();
            Debug.Log("[FL] Setup complete.");
        }

        public static void ApplyBatch()
        {
            try { Apply(); EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        // ---------------------------------------------------------------- settings
        // ---------------------------------------------------------------- settings
        static void ApplyPlayerSettings()
        {
            PlayerSettings.companyName = "BANIANTREEE";
            PlayerSettings.productName = "Floor Is Lava";
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.baniantreee.floorislava");
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.forceInternetPermission = true; // online play (Photon Fusion)
            PlayerSettings.runInBackground = true;                 // keep the host ticking if its screen dims
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.Android.bundleVersionCode = 1;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;
        }

        // ---------------------------------------------------------------- materials
        public class Mats
        {
            public Material Palette, Glow, Lava, LavaFall, Shadow, Star, Smoke, Spark, Fire;
            public Material[] Fighters;
        }

        static readonly (string name, Color col)[] FighterColours =
        {
            ("Blue", Hex("3FA9F5")), ("Red", Hex("E8453C")), ("Green", Hex("5DBB46")),
            ("Yellow", Hex("F7C531")), ("Purple", Hex("8E5BD9")), ("Pink", Hex("F27BB0")),
        };

        static Mats BuildMaterials()
        {
            Directory.CreateDirectory(Mat); Directory.CreateDirectory(Vfx);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var m = new Mats();
            var palTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/FL_Palette.png");
            m.Palette = LitMat("FL_Palette", lit, Color.white, palTex, 0.1f);
            m.Glow = LitMat("FL_Glow", lit, Color.white, palTex, 0.3f);
            m.Glow.EnableKeyword("_EMISSION");
            m.Glow.SetTexture("_EmissionMap", palTex);
            m.Glow.SetColor("_EmissionColor", Color.white * 2.2f);
            m.Glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.Fighters = FighterColours.Select(c => LitMat("FL_Fighter_" + c.name, lit, c.col, null, 0.35f)).ToArray();

            var lavaShader = Shader.Find("FloorIsLava/Lava");
            var noise = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Textures/FL_LavaNoise.png");
            m.Lava = ShaderMat("FL_Lava", lavaShader, mat => { mat.SetTexture("_NoiseTex", noise); mat.SetFloat("_UseUV", 0); });
            m.LavaFall = ShaderMat("FL_LavaFall", lavaShader, mat => { mat.SetTexture("_NoiseTex", noise); mat.SetFloat("_UseUV", 1); mat.SetFloat("_Brightness", 1.6f); });

            var unlit = Shader.Find("Universal Render Pipeline/Unlit");
            m.Shadow = ShaderMat("FL_Shadow", unlit, mat =>
            {
                mat.SetColor("_BaseColor", new Color(0.05f, 0.02f, 0.02f, 0.7f));
                mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", 0);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); mat.SetFloat("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = (int)RenderQueue.Transparent; mat.SetOverrideTag("RenderType", "Transparent");
            });

            var dot = MakeTexture("FL_SoftDot", (u, v) => Mathf.Clamp01(1 - Mathf.Sqrt(u * u + v * v)));
            var star = MakeTexture("FL_Star", StarShape);
            m.Star = ParticleMat("FL_VFX_Star", FindKenneyParticle("star_06") ?? star, true);
            m.Smoke = ParticleMat("FL_VFX_Smoke", FindKenneyParticle("smoke_07") ?? dot, false);
            m.Spark = ParticleMat("FL_VFX_Spark", FindKenneyParticle("circle_05") ?? dot, true);
            m.Fire = ParticleMat("FL_VFX_Fire", FindKenneyParticle("flame_02") ?? dot, true);
            return m;
        }

        static Texture2D FindKenneyParticle(string prefix)
        {
            var guid = AssetDatabase.FindAssets(prefix + " t:Texture2D", new[] { "Assets/Art/VFX" }).FirstOrDefault();
            return guid == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
        }

        static Material ShaderMat(string name, Shader shader, Action<Material> setup)
        {
            string path = $"{Mat}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader; setup(mat); EditorUtility.SetDirty(mat);
            return mat;
        }

        static Material LitMat(string name, Shader shader, Color c, Texture tex, float smooth)
        {
            return ShaderMat(name, shader, mat =>
            {
                mat.SetColor("_BaseColor", c); mat.SetTexture("_BaseMap", tex); mat.SetFloat("_Smoothness", smooth); mat.enableInstancing = true;
            });
        }

        static Material ParticleMat(string name, Texture tex, bool additive)
        {
            return ShaderMat(name, Shader.Find("Universal Render Pipeline/Particles/Unlit"), mat =>
            {
                mat.SetTexture("_BaseMap", tex); mat.SetColor("_BaseColor", Color.white);
                mat.SetFloat("_Surface", 1); mat.SetFloat("_Blend", additive ? 2 : 0);
                mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                mat.SetFloat("_DstBlend", (float)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                mat.SetFloat("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)RenderQueue.Transparent; mat.SetOverrideTag("RenderType", "Transparent");
            });
        }

        static float StarShape(float u, float v)
        {
            float a = Mathf.Atan2(v, u), r = Mathf.Sqrt(u * u + v * v);
            return Mathf.Clamp01((0.55f + 0.35f * Mathf.Cos(5 * a) - r) * 12f);
        }

        static Texture2D MakeTexture(string name, Func<float, float, float> alpha)
        {
            string path = $"{Vfx}/{name}.png";
            if (!File.Exists(path))
            {
                const int n = 128;
                var t = new Texture2D(n, n, TextureFormat.RGBA32, false);
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = (x + 0.5f) / n * 2 - 1, v = (y + 0.5f) / n * 2 - 1;
                        t.SetPixel(x, y, new Color(1, 1, 1, alpha(u, v)));
                    }
                File.WriteAllBytes(path, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(path);
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---------------------------------------------------------------- prefab helpers
        static GameObject FromModel(string fbx, Mats m)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            if (model == null) throw new FileNotFoundException("Missing model " + fbx);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                int subs = r.GetComponent<MeshFilter>().sharedMesh.subMeshCount;
                r.sharedMaterials = subs > 1 ? new[] { m.Palette, m.Glow } : new[] { m.Palette };
                r.shadowCastingMode = ShadowCastingMode.On;
            }
            return go;
        }

        static GameObject Save(GameObject go, string folder, string name)
        {
            Directory.CreateDirectory(folder);
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, $"{folder}/{name}.prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        static T Add<T>(GameObject go) where T : Component { var c = go.GetComponent<T>(); return c != null ? c : go.AddComponent<T>(); }

        static void Kinematic(GameObject go) { var rb = Add<Rigidbody>(go); rb.isKinematic = true; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.None; }

        static void Solid(GameObject go, bool moving)
        {
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>()) { var mc = Add<MeshCollider>(mf.gameObject); mc.sharedMesh = mf.sharedMesh; }
            if (moving) Kinematic(go);
            else foreach (var t in go.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        }

        static PlatformInfo Info(GameObject go, PlatformKind kind, float radius)
        {
            var p = Add<PlatformInfo>(go); p.Kind = kind; p.Radius = radius; return p;
        }

        // ---------------------------------------------------------------- platforms
        static void BuildPlatformPrefabs(Mats m)
        {
            // rock islands (static)
            foreach (var (n, r) in new[] { ("Island_L", 5f), ("Island_M", 4f), ("Island_S", 2.6f) })
            {
                var go = FromModel($"{Env}/FL_{n}.fbx", m); Solid(go, false);
                Info(go, PlatformKind.Island, r * 0.95f);
                Save(go, PProps, "PF_" + n);
            }
            { var go = FromModel($"{Props}/FL_StoneStep.fbx", m); Solid(go, false); Info(go, PlatformKind.Stone, 1.7f); Save(go, PProps, "PF_StoneStep"); }
            { var go = FromModel($"{Props}/FL_WoodPlatform.fbx", m); Solid(go, false); Info(go, PlatformKind.Wood, 1.9f); Save(go, PProps, "PF_WoodPlatform"); }
            { var go = FromModel($"{Props}/FL_MetalPlatform.fbx", m); Solid(go, false); Info(go, PlatformKind.Metal, 2.1f); Save(go, PProps, "PF_MetalPlatform"); }
            {   // shuttling metal platform
                var go = FromModel($"{Props}/FL_MetalPlatform.fbx", m); Solid(go, true); Info(go, PlatformKind.Moving, 2.1f);
                go.AddComponent<Mover>(); Save(go, PProps, "PF_MovingPlatform");
            }
            {   // rotating stone disc (stone step scaled up, turns slowly)
                var go = FromModel($"{Props}/FL_StoneStep.fbx", m); go.transform.localScale = new Vector3(1.5f, 1, 1.5f);
                Solid(go, true); Info(go, PlatformKind.Rotating, 2.5f);
                var rot = go.AddComponent<Rotator>(); rot.Part = go.transform; rot.DegreesPerSecond = 40;
                Save(go, PProps, "PF_RotatingPlatform");
            }
            {   // collapsing: 2x2 cracked tiles, each collapses on its own
                var root = new GameObject("PF_CollapsingPlatform");
                foreach (var (x, z) in new[] { (-1.1f, -1.1f), (1.1f, -1.1f), (-1.1f, 1.1f), (1.1f, 1.1f) })
                {
                    var t = FromModel($"{Props}/FL_CrackedTile.fbx", m); t.transform.SetParent(root.transform, false); t.transform.localPosition = new Vector3(x, 0, z);
                    Solid(t, true); t.AddComponent<FallingTile>();
                }
                Info(root, PlatformKind.Collapsing, 2.1f);
                Save(root, PProps, "PF_CollapsingPlatform");
            }
            {   // disappearing stone step
                var go = FromModel($"{Props}/FL_StoneStep.fbx", m); Solid(go, false); Info(go, PlatformKind.Disappearing, 1.7f);
                go.AddComponent<Blinker>(); Save(go, PProps, "PF_DisappearingStep");
            }
            {   // volcano (solid, not standable) and lavafall (visual)
                var go = FromModel($"{Env}/FL_Volcano.fbx", m); Solid(go, false); Save(go, PEnv, "PF_Volcano");
                var fall = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>($"{Env}/FL_LavaFall.fbx"));
                PrefabUtility.UnpackPrefabInstance(fall, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
                foreach (var r in fall.GetComponentsInChildren<MeshRenderer>()) { r.sharedMaterial = m.LavaFall; r.shadowCastingMode = ShadowCastingMode.Off; }
                Save(fall, PEnv, "PF_LavaFall");
            }
        }

        static void BuildHazardPrefabs(Mats m)
        {
            {
                var go = FromModel($"{Props}/FL_Fireball.fbx", m);
                go.transform.localScale = Vector3.one * 1.3f;
                // flame trail
                var trail = new GameObject("Trail"); trail.transform.SetParent(go.transform, false);
                var ps = trail.AddComponent<ParticleSystem>(); ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = ps.main; main.loop = true; main.startLifetime = 0.45f; main.startSpeed = 0.3f; main.startSize = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
                main.startColor = new Color(1f, 0.6f, 0.2f); main.simulationSpace = ParticleSystemSimulationSpace.World; main.maxParticles = 40;
                var em = ps.emission; em.rateOverTime = 40;
                var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.4f;
                var col = ps.colorOverLifetime; col.enabled = true;
                var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(new Color(1, 0.3f, 0.1f), 1) },
                                                   new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) }); col.color = g;
                trail.GetComponent<ParticleSystemRenderer>().sharedMaterial = m.Fire;
                Save(go, PHaz, "PF_Fireball");
            }
            { var go = FromModel($"{Props}/FL_Boulder.fbx", m); go.transform.localScale = Vector3.one * 1.2f; Save(go, PHaz, "PF_Boulder"); }
            {
                var go = FromModel($"{Props}/FL_WarningRing.fbx", m);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.sharedMaterials = new[] { m.Glow }; r.shadowCastingMode = ShadowCastingMode.Off; }
                Save(go, PHaz, "PF_WarningRing");
            }
            {
                var go = FromModel($"{Props}/FL_WarningRing.fbx", m);
                // filled dark disc + ring = the rock's shadow
                var disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder); disc.name = "Disc";
                Object.DestroyImmediate(disc.GetComponent<Collider>());
                disc.transform.SetParent(go.transform, false); disc.transform.localScale = new Vector3(3.1f, 0.01f, 3.1f);
                foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) { r.sharedMaterials = new[] { m.Shadow }; r.shadowCastingMode = ShadowCastingMode.Off; }
                Save(go, PHaz, "PF_RockShadow");
            }
        }

        // ---------------------------------------------------------------- fighters
        static readonly string[] FighterModels =
            { "character-male-a", "character-female-b", "character-robot", "character-male-e", "character-alien", "character-female-d" };

        static void BuildFighterPrefabs(Mats m)
        {
            var controller = KenneyCharacters.Available ? KenneyCharacters.BuildController() : null;
            if (controller == null) throw new Exception("Kenney Mini Characters are missing");
            for (int i = 0; i < FighterColours.Length; i++)
            {
                var root = new GameObject("PF_Fighter_" + FighterColours[i].name);
                var cc = root.AddComponent<CharacterController>();
                cc.height = 1.7f; cc.radius = 0.45f; cc.center = new Vector3(0, 0.87f, 0); cc.stepOffset = 0.35f; cc.slopeLimit = 50; cc.skinWidth = 0.05f;
                var f = root.AddComponent<Fighter>();
                f.TeamColour = FighterColours[i].col;
                f.JumpHeight = 2.0f;
                f.PunchForce = 7.5f; f.PunchLift = 3f;   // a push, not Knockout King's punch

                var visual = new GameObject("Visual"); visual.transform.SetParent(root.transform, false);
                KenneyCharacters.Attach(FighterModels[i], visual.transform, controller);
                var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder); ring.name = "TeamRing";
                Object.DestroyImmediate(ring.GetComponent<Collider>());
                ring.transform.SetParent(root.transform, false); ring.transform.localPosition = new Vector3(0, 0.03f, 0); ring.transform.localScale = new Vector3(1.15f, 0.012f, 1.15f);
                var rr = ring.GetComponent<MeshRenderer>(); rr.sharedMaterial = m.Fighters[i]; rr.shadowCastingMode = ShadowCastingMode.Off;

                var anim = root.AddComponent<FighterAnimator>(); anim.Fighter = f; anim.VisualRoot = visual.transform;
                root.AddComponent<Fusion.NetworkObject>();
                root.AddComponent<Fusion.NetworkCharacterController>();
                var nf = root.AddComponent<NetworkFighter>(); nf.Visual = visual.transform; nf.TeamRing = ring;
                Save(root, PChar, root.name);
            }
        }

        // ---------------------------------------------------------------- arena
        static GameObject Place(string prefabPath, Transform parent, Vector3 pos, float yaw = 0, float scale = 1)
        {
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (p == null) throw new FileNotFoundException(prefabPath);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(p, parent);
            go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0, yaw, 0));
            go.transform.localScale = go.transform.localScale * scale;
            return go;
        }

        static Vector3 Polar(float deg, float r, float y) => new(Mathf.Cos(deg * Mathf.Deg2Rad) * r, y, Mathf.Sin(deg * Mathf.Deg2Rad) * r);

        /// <summary>Tier heights. The lava's stages (LavaSea.StageHeights) each drown one of these.</summary>
        public static readonly float[] Tier = { 0f, 1.5f, 3.0f, 4.5f, 6.0f, 7.5f, 9.0f };

        static void BuildArenaScene(Mats m)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ArenaScene));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            EditorSceneManager.SaveScene(scene, ArenaScene); // save the empty scene first so Fusion can bake network objects on later saves

            // lighting: warm dusky sun, lava-orange glow from below, smoky fog
            var sun = Object.FindAnyObjectByType<Light>();
            sun.transform.rotation = Quaternion.Euler(52, -40, 0);
            sun.color = Hex("FFD9B0"); sun.intensity = 1.1f; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.6f;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Hex("B9A2B8"); RenderSettings.ambientEquatorColor = Hex("C98A6A"); RenderSettings.ambientGroundColor = Hex("E0622E");
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Linear; RenderSettings.fogColor = Hex("8E5A5A");
            RenderSettings.fogStartDistance = 45; RenderSettings.fogEndDistance = 140;

            var cam = Camera.main;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Hex("7E4E58");
            cam.fieldOfView = 55; cam.farClipPlane = 220;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var follow = cam.gameObject.AddComponent<FollowCamera>();
            follow.OrbitCentre = Vector3.zero;
            follow.SnapTo(Polar(0, 17, 0));
            BuildBloom();

            var env = new GameObject("Environment").transform;
            var plats = new GameObject("Platforms").transform;
            var arena = new GameObject("Arena");

            Place($"{PEnv}/PF_Volcano.prefab", env, Vector3.zero);

            // lava sea (no collider: touching it is checked by height)
            var lava = GameObject.CreatePrimitive(PrimitiveType.Plane);
            lava.name = "LavaSea"; lava.transform.position = new Vector3(0, -1.5f, 0); lava.transform.localScale = new Vector3(24, 1, 24);
            Object.DestroyImmediate(lava.GetComponent<Collider>());
            var lr = lava.GetComponent<MeshRenderer>(); lr.sharedMaterial = m.Lava; lr.shadowCastingMode = ShadowCastingMode.Off; lr.receiveShadows = false;
            var sea = lava.AddComponent<LavaSea>();
            sea.StageHeights = new[] { 1.0f, 2.6f, 4.1f, 5.6f, 7.1f, 8.3f };

            // three spirals of platforms climbing around the volcano, 120 degrees apart
            // (angle offset, radius, tier, prefab) relative to each spiral's start
            var spawns = new List<Transform>();
            var spawnRoot = new GameObject("SpawnPoints").transform;
            string[] s1 = { "PF_StoneStep", "PF_CollapsingPlatform", "PF_DisappearingStep" };
            string[] s2 = { "PF_WoodPlatform", "PF_MovingPlatform", "PF_RotatingPlatform" };
            string[] s3 = { "PF_DisappearingStep", "PF_StoneStep", "PF_CollapsingPlatform" };
            var decorTargets = new List<(Transform t, PlatformKind k, float r)>();
            for (int k = 0; k < 3; k++)
            {
                float a0 = k * 120f;
                var start = Place($"{PProps}/PF_Island_L.prefab", plats, Polar(a0, 17f, Tier[0]), -a0); decorTargets.Add((start.transform, PlatformKind.Island, 5));
                var p1 = Place($"{PProps}/{s1[k]}.prefab", plats, Polar(a0 + 25, 15.5f, Tier[1]), -a0);
                Place($"{PProps}/PF_Island_M.prefab", plats, Polar(a0 + 55, 15f, Tier[2]), -a0 - 55);
                var p2 = Place($"{PProps}/{s2[k]}.prefab", plats, Polar(a0 + 83, 13.5f, Tier[3]), -a0 - 83);
                if (s2[k] == "PF_WoodPlatform") decorTargets.Add((p2.transform, PlatformKind.Wood, 1.9f));
                if (s2[k] == "PF_MovingPlatform")
                {
                    // shuttles back and forth between the tier-2 island and the tier-4 metal platform
                    Vector3 dir = (Polar(a0 + 110, 12.5f, 0) - Polar(a0 + 55, 15f, 0)).normalized;
                    var mv = p2.GetComponent<Mover>(); mv.Offset = dir * 2.4f; mv.TravelSeconds = 2.6f; mv.PauseSeconds = 1.2f;
                    p2.transform.position -= mv.Offset * 0.5f;
                }
                Place($"{PProps}/PF_MetalPlatform.prefab", plats, Polar(a0 + 110, 12.5f, Tier[4]), -a0 - 110);
                var p3 = Place($"{PProps}/{s3[k]}.prefab", plats, Polar(a0 + 135, 11.5f, Tier[5]), -a0);
                var b = p3.GetComponent<Blinker>(); if (b != null) b.Phase = k * 1.7f;
                if (p1.GetComponent<Blinker>() is Blinker b1) b1.Phase = 2.3f;
                var summit = Place($"{PProps}/PF_Island_M.prefab", plats, Polar(a0 + 160, 10.5f, Tier[6]), -a0 - 160);
                summit.GetComponent<PlatformInfo>().Kind = PlatformKind.Summit;
                decorTargets.Add((summit.transform, PlatformKind.Summit, 4));

                // spawns: two per start island, facing the volcano
                for (int j = 0; j < 2; j++)
                {
                    var sp = new GameObject($"Spawn{k * 2 + j}").transform; sp.SetParent(spawnRoot, false);
                    sp.position = Polar(a0 + (j == 0 ? -7 : 7), 17f, 0.1f);
                    spawns.Add(sp);
                }
                // lavafall pouring off the summit's outer rim
                Place($"{PEnv}/PF_LavaFall.prefab", env, Polar(a0 + 160, 10.5f + 3.4f, Tier[6] - 1.2f), 90 - (a0 + 160));
            }

            // distant volcanic islands as backdrop (no colliders)
            var deco = new GameObject("Backdrop").transform;
            var rnd = new System.Random(7);
            for (int i = 0; i < 10; i++)
            {
                float a = i / 10f * 360f + 13, r = 42 + (float)rnd.NextDouble() * 22;
                var d = Place($"{PProps}/PF_Island_{(i % 2 == 0 ? "L" : "M")}.prefab", deco, Polar(a, r, -2 + (float)rnd.NextDouble() * 8), (float)rnd.NextDouble() * 360, 0.8f + (float)rnd.NextDouble() * 0.9f);
                foreach (var c in d.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                Object.DestroyImmediate(d.GetComponent<PlatformInfo>());
            }

            // Kenney decor
            foreach (var (t, kind, r) in decorTargets)
            {
                var dec = new GameObject("Decor").transform; dec.SetParent(t, false);
                if (kind == PlatformKind.Island)
                {
                    Boulder(dec, Polar(200, r - 0.9f, 0.35f), 1.0f, m);
                    Boulder(dec, Polar(225, r - 0.7f, 0.2f), 0.6f, m);
                    KenneyDecor.Put("rocks", dec, Polar(150, r - 1.0f, 0), 10, 1.8f);
                }
                else if (kind == PlatformKind.Wood)
                {
                    KenneyDecor.Put("crate", dec, new Vector3(1.3f, 0, 1.3f), 15, 1.4f, true);
                    KenneyDecor.Put("barrel", dec, new Vector3(-1.3f, 0, 1.3f), 0, 1.6f, true);
                }
                else if (kind == PlatformKind.Summit)
                {
                    KenneyDecor.Put("flag", dec, Polar(90, r - 0.7f, 0), 0, 2.6f);
                    Boulder(dec, Polar(250, r - 0.7f, 0.25f), 0.7f, m);
                }
            }

            // hazards
            var haz = arena.AddComponent<Hazards>();
            var crater = new GameObject("Crater").transform; crater.SetParent(env, false); crater.position = new Vector3(0, 16.2f, 0);
            haz.Crater = crater;
            haz.FireballPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PHaz}/PF_Fireball.prefab");
            haz.BoulderPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PHaz}/PF_Boulder.prefab");
            haz.RingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PHaz}/PF_WarningRing.prefab");
            haz.ShadowPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PHaz}/PF_RockShadow.prefab");

            // systems
            var sys = new GameObject("Systems");
            sys.AddComponent<Fusion.NetworkObject>();
            var match = sys.AddComponent<MatchManager>();
            match.SpawnPoints = spawns.ToArray();
            match.PlayerPrefab = AssetDatabase.LoadAssetAtPath<NetworkFighter>($"{PChar}/PF_Fighter_Blue.prefab");
            match.BotPrefabs = FighterColours.Skip(1).Select(c => AssetDatabase.LoadAssetAtPath<NetworkFighter>($"{PChar}/PF_Fighter_{c.name}.prefab")).ToArray();
            match.ArenaCentre = Vector3.zero;
            match.RoundSeconds = sea.FinalStageTime + 25f;
            sys.AddComponent<ArenaSync>();
            var vfx = sys.AddComponent<VfxLibrary>(); vfx.StarMaterial = m.Star; vfx.SmokeMaterial = m.Smoke; vfx.SparkMaterial = m.Spark; vfx.FireMaterial = m.Fire;
            sys.AddComponent<Hud>();

            EditorSceneManager.SaveScene(scene, ArenaScene);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene); // second save: Fusion bakes scene network objects once the scene has a path

            BuildMenuScene();
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(MenuScene, true), new EditorBuildSettingsScene(ArenaScene, true) };
            Fusion.Editor.NetworkProjectConfigUtilities.RebuildPrefabTable();
        }

        static void Boulder(Transform parent, Vector3 localPos, float scale, Mats m)
        {
            var b = FromModel($"{Props}/FL_Boulder.fbx", m);
            b.transform.SetParent(parent, false); b.transform.localPosition = localPos; b.transform.localScale = Vector3.one * scale;
            b.transform.localRotation = Quaternion.Euler(localPos.x * 37, localPos.z * 53, 0);
            var mf = b.GetComponentInChildren<MeshFilter>(); var c = mf.gameObject.AddComponent<SphereCollider>(); c.radius = 0.8f;
        }

        /// <summary>Global bloom so lava and glowing cracks glow (mobile-friendly settings).</summary>
        static void BuildBloom()
        {
            const string path = "Assets/Settings/FL_LavaVolume.asset";
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null) { profile = ScriptableObject.CreateInstance<VolumeProfile>(); AssetDatabase.CreateAsset(profile, path); }
            if (!profile.TryGet<Bloom>(out var bloom)) bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.95f); bloom.intensity.Override(0.9f); bloom.scatter.Override(0.6f);
            bloom.highQualityFiltering.Override(false); bloom.tint.Override(new Color(1f, 0.8f, 0.65f));
            if (!profile.TryGet<Tonemapping>(out var tm)) tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.Neutral);
            EditorUtility.SetDirty(profile);
            var vol = new GameObject("Glow (Bloom)").AddComponent<Volume>();
            vol.isGlobal = true; vol.sharedProfile = profile;
        }

        /// <summary>Title screen: lava-dusk camera + MenuUI (Quick Play / Play vs Bots), built at runtime.</summary>
        static void BuildMenuScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var cam = Camera.main;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Hex("C2522F");
            new GameObject("Menu").AddComponent<MenuUI>();
            EditorSceneManager.SaveScene(scene, MenuScene);
        }

        // ---------------------------------------------------------------- audio
        /// <summary>Resources/FL_AudioBank: every clip from Assets/Audio (made by Audio/generate_audio.py).</summary>
        static void BuildAudioBank()
        {
            const string path = "Assets/Resources/FL_AudioBank.asset";
            Directory.CreateDirectory("Assets/Resources");
            var bank = AssetDatabase.LoadAssetAtPath<FloorIsLava.Audio.AudioBank>(path);
            if (bank == null) { bank = ScriptableObject.CreateInstance<FloorIsLava.Audio.AudioBank>(); AssetDatabase.CreateAsset(bank, path); }
            AudioClip C(string n) => AssetDatabase.LoadAssetAtPath<AudioClip>($"Assets/Audio/{n}.wav");
            bank.PunchSwing = C("SFX/FL_PunchSwing");
            bank.Hits = new[] { C("SFX/FL_Hit1"), C("SFX/FL_Hit2"), C("SFX/FL_Hit3") };
            bank.Whoosh = C("SFX/FL_Whoosh"); bank.Jump = C("SFX/FL_Jump"); bank.Land = C("SFX/FL_Land"); bank.KnockedOut = C("SFX/FL_KnockedOut");
            bank.Count = C("SFX/FL_Count"); bank.Go = C("SFX/FL_Go"); bank.Victory = C("SFX/FL_Victory"); bank.Defeat = C("SFX/FL_Defeat"); bank.Click = C("SFX/FL_Click");
            bank.Eruption = C("SFX/FL_Eruption"); bank.FireballLaunch = C("SFX/FL_FireballLaunch"); bank.FireballImpact = C("SFX/FL_FireballImpact");
            bank.RockCrash = C("SFX/FL_RockCrash"); bank.Sizzle = C("SFX/FL_Sizzle"); bank.LavaRise = C("SFX/FL_LavaRise");
            bank.Warning = C("SFX/FL_Warning"); bank.LavaBubbling = C("SFX/FL_LavaBubbling");
            bank.MenuMusic = C("Music/FL_Menu"); bank.BattleMusic = C("Music/FL_Battle");
            var all = new Object[] { bank.PunchSwing, bank.Whoosh, bank.Jump, bank.Land, bank.KnockedOut, bank.Count, bank.Go, bank.Victory, bank.Defeat, bank.Click,
                bank.Eruption, bank.FireballLaunch, bank.FireballImpact, bank.RockCrash, bank.Sizzle, bank.LavaRise, bank.Warning, bank.LavaBubbling,
                bank.MenuMusic, bank.BattleMusic }.Concat(bank.Hits);
            int missing = all.Count(o => o == null);
            if (missing > 0) Debug.LogWarning($"[FL] Audio bank: {missing} clip(s) missing — run Audio/generate_audio.py");
            EditorUtility.SetDirty(bank);
        }

        public static Color Hex(string h)
        {
            ColorUtility.TryParseHtmlString("#" + h, out var c);
            return c;
        }
    }
}
