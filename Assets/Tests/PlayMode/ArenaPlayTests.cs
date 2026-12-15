using System.Collections;
using System.Linq;
using Fusion;
using FloorIsLava.Characters;
using FloorIsLava.Gameplay;
using FloorIsLava.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Assert = NUnit.Framework.Assert;

namespace FloorIsLava.Tests
{
    /// <summary>
    /// Boots the real arena through Fusion (Single mode = offline, same code as online) and plays it:
    /// spawn, movement, standing still, a full round to a winner.
    /// </summary>
    public class ArenaPlayTests
    {
        [UnitySetUp]
        public IEnumerator Load()
        {
            Time.timeScale = 1;
            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Single);
            yield return new WaitUntil(() => start.IsCompleted);
            Assert.IsTrue(start.Result.Ok, "Offline session failed: " + start.Result.ShutdownReason);
            float limit = Time.realtimeSinceStartup + 20f;
            yield return new WaitUntil(() => (MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6)
                                             || Time.realtimeSinceStartup > limit);
            Assert.IsTrue(MatchManager.Instance != null && MatchManager.Instance.Fighters.Count == 6, "Arena didn't start with 6 fighters within 20 s");
        }

        [UnityTearDown]
        public IEnumerator Reset()
        {
            Time.timeScale = 1;
            PlayerInputSource.Clear();
            if (NetSession.Current != null)
            {
                var stop = NetSession.Current.Runner.Shutdown();
                yield return new WaitUntil(() => stop.IsCompleted);
            }
            // back to the title scene so the next test's session loads a fresh arena
            UnityEngine.SceneManagement.SceneManager.LoadScene(NetSession.MenuSceneName);
            yield return null; yield return null;
        }

        [UnityTest]
        public IEnumerator SpawnsSixFightersAndCountsDown()
        {
            var m = MatchManager.Instance;
            Assert.AreEqual(6, m.Fighters.Count);
            Assert.AreEqual(MatchManager.Phase.Countdown, m.State);
            Assert.NotNull(m.Player, "local player's fighter");
            Assert.AreEqual(5, m.Fighters.Count(f => f.Net.IsBot));
            yield return WaitForPlaying(m);
            Assert.AreEqual(6, m.AliveCount);
        }

        [UnityTest]
        public IEnumerator PlayerMovesWithTouchJoystick()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            var start = m.Player.transform.position;
            PlayerInputSource.TouchMove = new Vector2(0, 1);
            yield return new WaitForSeconds(0.6f);
            PlayerInputSource.TouchMove = Vector2.zero;
            if (m.Player.IsEliminated) Assert.Pass("knocked off while moving");
            Assert.Greater(Vector3.Distance(start, m.Player.transform.position), 1.5f);
        }

        static IEnumerator WaitForPlaying(MatchManager m)
        {
            float limit = Time.realtimeSinceStartup + 15f;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing || Time.realtimeSinceStartup > limit);
            Assert.AreEqual(MatchManager.Phase.Playing, m.State, "Countdown never finished");
        }

        [UnityTest]
        public IEnumerator PlayerStaysOnIslandWhenIdle()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            yield return new WaitForSeconds(0.5f);
            Assert.Greater(m.Player.transform.position.y, -1f);
        }

        /// <summary>The lava rises on schedule, burns whoever stays low, and bots climb ahead of it.</summary>
        [UnityTest]
        public IEnumerator LavaRisesAndBotsClimb()
        {
            var m = MatchManager.Instance;
            yield return WaitForPlaying(m);
            var lava = LavaSea.Instance;
            Assert.NotNull(lava);
            Assert.Less(lava.Height, 0f, "lava starts below the first platforms");
            Time.timeScale = 4f;
            float best = 0; float limit = Time.realtimeSinceStartup + 40f;
            // run until the third stage has risen (T1 islands at 3.0 m drowned)
            while (lava.Elapsed < lava.FirstRise + 2 * lava.StageEvery + lava.RiseSeconds + 0.5f && Time.realtimeSinceStartup < limit && m.State == MatchManager.Phase.Playing)
            {
                foreach (var f in m.Fighters) if (f != null && f.Net.IsBot && !f.IsEliminated) best = Mathf.Max(best, f.transform.position.y);
                yield return null;
            }
            Time.timeScale = 1f;
            int botsAlive = m.Fighters.Count(f => f.Net.IsBot && !f.IsEliminated);
            Debug.Log($"[FL] After 3 lava stages (lava {lava.Height:0.0} m): {botsAlive}/5 bots alive, highest bot {best:0.0} m, player alive={!m.Player.IsEliminated}");
            Assert.GreaterOrEqual(lava.Height, 0.99f, "lava rose past the first ring");
            Assert.IsTrue(m.Player.IsEliminated, "the idle player on the bottom ring should be burned");
            Assert.GreaterOrEqual(best, 4.4f, "bots climbed at least two levels above the start");
        }

        [UnityTest]
        public IEnumerator RoundEndsWithAWinner()
        {
            var m = MatchManager.Instance;
            FloorIsLava.Audio.GameAudio.Played.Clear();
            Time.timeScale = 4f;
            float limit = Time.realtimeSinceStartup + 200f;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Results || Time.realtimeSinceStartup > limit);
            Assert.AreEqual(MatchManager.Phase.Results, m.State, $"No result after 200 s real time; alive = {m.AliveCount}");
            Assert.LessOrEqual(m.AliveCount, 1);
            yield return null; yield return null; // let Render pick up the winner
            Debug.Log($"[FL] Winner: {(m.Winner ? m.Winner.DisplayName : "none")}, player place #{m.PlayerPlace}");

            // audio: the round should have produced the core sounds and battle music
            var played = FloorIsLava.Audio.GameAudio.Played;
            Debug.Log("[FL] Sounds played: " + string.Join(", ", played.OrderBy(x => x)) + " | music: " + FloorIsLava.Audio.GameAudio.CurrentMusic?.name);
            foreach (var need in new[] { "FL_Count", "FL_Go", "FL_Sizzle", "FL_LavaRise", "FL_Warning", "FL_Eruption" })
                Assert.IsTrue(played.Contains(need), "missing sound " + need);
            Assert.IsTrue(played.Contains("FL_FireballImpact") || played.Contains("FL_RockCrash"), "no hazard impact sound");
            bool won = m.Winner != null && m.Winner.IsLocalPlayer;
            Assert.IsTrue(played.Contains(won ? "FL_Victory" : "FL_Defeat"), "wrong or missing end-of-round jingle (won=" + won + ")");
            Assert.AreEqual("FL_Battle", FloorIsLava.Audio.GameAudio.CurrentMusic?.name);
        }
    }
}
