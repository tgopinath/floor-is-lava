using System.Collections;
using System.Linq;
using Fusion;
using FloorIsLava.Gameplay;
using FloorIsLava.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace FloorIsLava.Tests
{
    /// <summary>Diagnostics (run by name): logs bot positions and eliminations through a full round.</summary>
    [Category("Diag"), Explicit("diagnostics; run by name")]
    public class DiagTest
    {
        [UnityTest]
        public IEnumerator DiagBotRound()
        {
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            yield return new WaitUntil(() => MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6);
            var m = MatchManager.Instance;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing);
            Time.timeScale = 4;
            float next = 0;
            while (m.State == MatchManager.Phase.Playing)
            {
                if (m.Elapsed >= next)
                {
                    next += 4;
                    var s = $"[FL] t={m.Elapsed:0} lava={LavaSea.Instance.Height:0.0} ";
                    foreach (var f in m.Fighters.Where(x => x.Net.IsBot && !x.IsEliminated))
                    {
                        var p = PlatformInfo.Under(f.transform.position);
                        s += $"| {f.Net.Name} y={f.transform.position.y:0.0} on={(p ? p.Kind + "@" + p.Top.y : "-")} ";
                    }
                    Debug.Log(s);
                }
                yield return null;
            }
            Time.timeScale = 1;
            var stop0 = NetSession.Current.Runner.Shutdown();
            yield return new WaitUntil(() => stop0.IsCompleted);
        }

        static int _reachedT5, _reachedSummit, _lastClimbLost;
        // TEMP DIAG summit: several bot rounds, counts summit jump attempts / misses
        [UnityTest, Timeout(3000000)]
        public IEnumerator DiagSummit()
        {
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            yield return new WaitUntil(() => MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6);
            var m = MatchManager.Instance;
            int rounds = int.TryParse(System.Environment.GetEnvironmentVariable("FL_ROUNDS"), out var r) ? r : 12;
            FloorIsLava.Characters.BotBrain.DiagNoPunch = System.Environment.GetEnvironmentVariable("FL_NOPUNCH") == "1";
            Time.timeScale = 4;
            for (int i = 0; i < rounds; i++)
            {
                yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing);
                var top = new System.Collections.Generic.Dictionary<FloorIsLava.Characters.Fighter, float>();
                var dead = new System.Collections.Generic.HashSet<FloorIsLava.Characters.Fighter>();
                while (m.State == MatchManager.Phase.Playing)
                {
                    foreach (var f in m.Fighters)
                    {
                        if (f == null || !f.Net.IsBot) continue;
                        if (!f.IsEliminated) { top.TryGetValue(f, out float y0); top[f] = Mathf.Max(y0, f.transform.position.y); }
                        else if (dead.Add(f) && top.TryGetValue(f, out float y1) && y1 > 7.2f && y1 < 8.7f) { _lastClimbLost++; Debug.Log($"[FL] DIAG lost on last climb: {f.Net.Name} best y={y1:0.0} at {m.Elapsed:0}s pos {f.transform.position}\n  " + string.Join("\n  ", f.GetComponent<FloorIsLava.Characters.BotBrain>().DiagTrace)); }
                    }
                    yield return null;
                }
                foreach (var kv in top) { if (kv.Value > 7.2f) _reachedT5++; if (kv.Value > 8.7f) _reachedSummit++; }
                Debug.Log($"[FL] DIAG round {i + 1} done: jumps={FloorIsLava.Characters.BotBrain.DiagJumps} made={FloorIsLava.Characters.BotBrain.DiagMade} miss={FloorIsLava.Characters.BotBrain.DiagMiss} fellWaiting={FloorIsLava.Characters.BotBrain.DiagFellWaiting} reachedT5={_reachedT5} reachedSummit={_reachedSummit} lostOnLastClimb={_lastClimbLost}");
                yield return new WaitUntil(() => m.State == MatchManager.Phase.Results);
                m.RequestRestart();
                yield return new WaitUntil(() => m.State != MatchManager.Phase.Results);
            }
            Debug.Log($"[FL] DIAG TOTAL reachedT5={_reachedT5} reachedSummit={_reachedSummit} lostOnLastClimb={_lastClimbLost}");
            Debug.Log($"[FL] DIAG TOTAL rounds={rounds} jumps={FloorIsLava.Characters.BotBrain.DiagJumps} made={FloorIsLava.Characters.BotBrain.DiagMade} miss={FloorIsLava.Characters.BotBrain.DiagMiss} fellWaiting={FloorIsLava.Characters.BotBrain.DiagFellWaiting}");
            Time.timeScale = 1;
            var stop0 = NetSession.Current.Runner.Shutdown();
            yield return new WaitUntil(() => stop0.IsCompleted);
        }

        /// <summary>In-game screenshots (with HUD, lava, hazards) at a few moments of a real round.</summary>
        [UnityTest]
        public IEnumerator CaptureInGame()
        {
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            yield return new WaitUntil(() => MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6);
            var m = MatchManager.Instance;
            yield return new WaitForSeconds(1.5f);
            yield return Shot("lava_ingame_countdown.png");
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing);
            // follow a bot so the camera climbs with the action
            var cam = Object.FindAnyObjectByType<FollowCamera>();
            Time.timeScale = 3;
            foreach (var (t, name) in new[] { (11.5f, "lava_ingame_warning.png"), (18f, "lava_ingame_rising.png"), (33.5f, "lava_ingame_climb.png") })
            {
                yield return new WaitUntil(() => m.Elapsed >= t || m.State != MatchManager.Phase.Playing);
                var bot = m.Fighters.Where(f => f.Net.IsBot && !f.IsEliminated).OrderByDescending(f => f.transform.position.y).FirstOrDefault();
                if (cam != null && bot != null) cam.OverrideTarget = bot.transform;
                Time.timeScale = 1; yield return new WaitForSeconds(0.6f);
                yield return Shot(name);
                Time.timeScale = 3;
            }
            Time.timeScale = 1;
            var stop = NetSession.Current.Runner.Shutdown();
            yield return new WaitUntil(() => stop.IsCompleted);
        }

        static IEnumerator Shot(string file)
        {
            yield return null;
            var cam = Camera.main;
            // put the HUD on the camera for this render (overlay canvases aren't part of camera renders)
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None);
            foreach (var c in canvases) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f; }
            Canvas.ForceUpdateCanvases();
            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); tex.Apply();
            cam.targetTexture = null; RenderTexture.active = null;
            foreach (var c in canvases) c.renderMode = RenderMode.ScreenSpaceOverlay;
            System.IO.Directory.CreateDirectory("Documentation/Screenshots");
            System.IO.File.WriteAllBytes("Documentation/Screenshots/" + file, tex.EncodeToPNG());
            Debug.Log($"[FL] Captured {file}");
            Object.Destroy(tex); rt.Release();
        }
    }
}
