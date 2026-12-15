using System;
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
    /// Two-device test over Photon Cloud. A headless Mac build hosts (-kkHost NAME); this test joins NAME as a client.
    /// Run with env FL_SESSION=NAME. Skipped otherwise.
    /// </summary>
    public class OnlineJoinTest
    {
        [UnityTest, Category("Online"), Timeout(120000)]
        public IEnumerator ClientJoinsHostAndPlays()
        {
            string session = Environment.GetEnvironmentVariable("FL_SESSION");
            if (string.IsNullOrEmpty(session)) { Assert.Ignore("FL_SESSION not set (needs a running host)"); yield break; }

            NetSession.StayOnShutdown = true;
            var start = NetSession.Begin(GameMode.Client, session);
            yield return new WaitUntil(() => start.IsCompleted);
            Assert.IsTrue(start.Result.Ok, "Join failed: " + start.Result.ShutdownReason + " " + start.Result.ErrorMessage);
            var runner = NetSession.Current.Runner;
            Debug.Log($"[FL] Client joined '{runner.SessionInfo.Name}' region={runner.SessionInfo.Region} players={runner.SessionInfo.PlayerCount}");

            float limit = Time.realtimeSinceStartup + 40f;
            yield return new WaitUntil(() => (MatchManager.Instance != null && MatchManager.Instance.IsReady && MatchManager.Instance.Fighters.Count == 6
                                              && MatchManager.Instance.Player != null) || Time.realtimeSinceStartup > limit);
            var m = MatchManager.Instance;
            Assert.NotNull(m, "arena never loaded on the client");
            Assert.AreEqual(6, m.Fighters.Count, "fighters replicated to the client");
            Assert.NotNull(m.Player, "client got its own fighter");
            Assert.IsFalse(m.Player.Net.IsBot);
            int humans = m.Fighters.Count(f => !f.Net.IsBot);
            Debug.Log($"[FL] Client sees {humans} human fighter(s) + {6 - humans} bot(s); RTT {runner.GetPlayerRtt(runner.LocalPlayer) * 1000:0} ms");
            Assert.AreEqual(2, humans, "host + this client");

            limit = Time.realtimeSinceStartup + 15f;
            yield return new WaitUntil(() => m.State == MatchManager.Phase.Playing || Time.realtimeSinceStartup > limit);
            Assert.AreEqual(MatchManager.Phase.Playing, m.State);

            // bots are simulated on the host only; seeing them move proves state replication
            var bots = m.Fighters.Where(f => f.Net.IsBot).ToArray();
            var botStart = bots.Select(b => b.transform.position).ToArray();

            // our fighter is predicted locally from our input
            var p0 = m.Player.transform.position;
            PlayerInputSource.TouchMove = new Vector2(0, 1);
            yield return new WaitForSeconds(0.6f);
            PlayerInputSource.TouchMove = Vector2.zero;
            float moved = Vector3.Distance(p0, m.Player.transform.position);
            float botsMoved = bots.Select((b, i) => Vector3.Distance(botStart[i], b.transform.position)).Max();
            Debug.Log($"[FL] Client: own fighter moved {moved:0.00} m, furthest bot moved {botsMoved:0.00} m");
            if (!m.Player.IsEliminated) Assert.Greater(moved, 1.5f, "own fighter responds to input");
            Assert.Greater(botsMoved, 0.5f, "host-simulated bots move on the client");

            // let it settle: the host's authoritative state should agree with our prediction
            yield return new WaitForSeconds(1.5f);
            Debug.Log($"[FL] Client: own fighter at {m.Player.transform.position}, eliminated={m.Player.IsEliminated}");

            var stop = runner.Shutdown();
            yield return new WaitUntil(() => stop.IsCompleted);
        }
    }
}
