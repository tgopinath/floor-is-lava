using System;
using System.IO;
using System.Linq;
using FloorIsLava.Characters;
using FloorIsLava.Gameplay;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FloorIsLava.EditorTools
{
    /// <summary>Batch builds and art screenshots. See Tools/unity.sh.</summary>
    public static class BuildScript
    {
        [MenuItem("Floor Is Lava/Build Android APK")]
        public static void BuildAndroidApk()
        {
            ProjectSetup.Apply();
            string output = $"Builds/Android/FloorIsLava-{PlayerSettings.bundleVersion}.apk";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output)));
            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.Android.useCustomKeystore = false; // debug key: sideload/testing only
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = BuildOptions.None
            });
            var s = report.summary;
            Debug.Log($"[FL] Build {s.result}: {s.outputPath} ({s.totalSize / (1024f * 1024f):0.0} MB, {s.totalErrors} errors, {s.totalTime})");
            if (Application.isBatchMode) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>macOS build used as a headless host for two-player tests: run with -batchmode -nographics -kkHost &lt;session&gt;.</summary>
        public static void BuildMacHost()
        {
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = "Builds/MacHost/FloorIsLavaHost.app",
                target = BuildTarget.StandaloneOSX,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            });
            Debug.Log($"[FL] Mac host build {report.summary.result}");
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>Renders the arena with placeholder fighters from three angles into Documentation/Screenshots.</summary>
        [MenuItem("Floor Is Lava/Capture Screenshots")]
        public static void CaptureScreenshots()
        {
            try
            {
                EditorSceneManager.OpenScene(ProjectSetup.ArenaScene);
                var match = Object.FindAnyObjectByType<MatchManager>();
                var prefabs = new[] { match.PlayerPrefab }.Concat(match.BotPrefabs).ToArray();
                for (int i = 0; i < 6; i++)
                {
                    var sp = match.SpawnPoints[i];
                    Vector3 face = -sp.position; face.y = 0;
                    var f = (Component)PrefabUtility.InstantiatePrefab(prefabs[i]);
                    f.transform.SetPositionAndRotation(sp.position, Quaternion.LookRotation(face));
                }
                var cam = Camera.main;
                Directory.CreateDirectory("Documentation/Screenshots");
                Vector3 sp0 = match.SpawnPoints[0].position, outward = new Vector3(sp0.x, 0, sp0.z).normalized;
                Shot(cam, sp0 + outward * 10 + Vector3.up * 8.5f, sp0 + Vector3.up * 1.2f, "lava_gameplay_view.png"); // warm-up (first render in batch is untinted)
                Shot(cam, sp0 + outward * 10 + Vector3.up * 8.5f, sp0 + Vector3.up * 1.2f, "lava_gameplay_view.png");
                Shot(cam, new Vector3(-38, 30, -38), new Vector3(0, 3, 0), "lava_overview.png");
                Shot(cam, new Vector3(26, 6, -12), new Vector3(0, 6, 4), "lava_climb.png");
                Debug.Log("[FL] Screenshots written.");
                if (Application.isBatchMode) EditorApplication.Exit(0);
            }
            catch (Exception e) { Debug.LogException(e); if (Application.isBatchMode) EditorApplication.Exit(1); }
        }

        static void Shot(Camera cam, Vector3 pos, Vector3 look, string file)
        {
            cam.transform.position = pos;
            cam.transform.rotation = Quaternion.LookRotation(look - pos);
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            File.WriteAllBytes(Path.Combine("Documentation/Screenshots", file), tex.EncodeToPNG());
            cam.targetTexture = null; RenderTexture.active = null;
            Object.DestroyImmediate(rt); Object.DestroyImmediate(tex);
        }
    }
}
