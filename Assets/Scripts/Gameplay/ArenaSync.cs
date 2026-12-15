using System.Linq;
using Fusion;
using UnityEngine;

namespace FloorIsLava.Gameplay
{
    /// <summary>
    /// Keeps the arena identical on every phone: rotating/moving/disappearing platforms, lava height and hazards are posed
    /// from network time; collapsing tiles from the tick the host saw someone step on them. Hazard knockback is applied by the host.
    /// </summary>
    public class ArenaSync : NetworkBehaviour
    {
        public static ArenaSync Instance { get; private set; }

        /// <summary>True on the host (and offline).</summary>
        public static bool HasAuthority => Instance == null || Instance.Runner == null || Instance.Runner.IsServer;

        /// <summary>Obstacles push fighters only on the host and only while a round is being played.</summary>
        public static bool ObstaclesLive => HasAuthority && MatchManager.Instance != null && MatchManager.Instance.IsPlaying;

        [Networked, Capacity(32)] public NetworkArray<int> TileTicks => default;

        ITimePosed[] _posed;
        FallingTile[] _tiles;
        static int _posedTick = -1;
        static NetworkRunner _posedRunner;

        void Awake()
        {
            Instance = this;
            _posed = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None).OfType<ITimePosed>()
                .OrderBy(p => p is LavaSea ? 0 : p is Hazards ? 2 : 1).ToArray();   // lava first (kill height), hazards last
            _tiles = FindObjectsByType<FallingTile>(FindObjectsSortMode.None)
                .OrderBy(t => t.transform.position.x).ThenBy(t => t.transform.position.z).ThenBy(t => t.transform.position.y).ToArray();
            for (int i = 0; i < _tiles.Length; i++) _tiles[i].Index = i;
        }

        void OnDestroy() { if (Instance == this) Instance = null; _posedTick = -1; }

        /// <summary>Pose everything for the tick being simulated (idempotent per tick). Called by fighters before they move.</summary>
        public static void PoseForTick(NetworkRunner runner)
        {
            var a = Instance;
            if (a == null || a.Object == null || !a.Object.IsValid) return;
            int tick = runner.Tick;
            if (tick == _posedTick && runner == _posedRunner) return;
            _posedTick = tick; _posedRunner = runner;
            a.PoseAll(tick * runner.DeltaTime, tick);
            Physics.SyncTransforms();
        }

        public override void FixedUpdateNetwork()
        {
            PoseForTick(Runner);
            if (!ObstaclesLive) return;
            // collapsing tiles
            for (int i = 0; i < _tiles.Length; i++)
            {
                int t0 = TileTicks[i];
                float since = t0 == 0 ? float.MaxValue : (Runner.Tick - t0) * Runner.DeltaTime;
                if (since >= _tiles[i].CycleTime && _tiles[i].StoodOn()) TileTicks.Set(i, Runner.Tick);
            }
            // hazard impacts this tick
            var m = MatchManager.Instance; var h = Hazards.Instance;
            if (h != null && m != null)
            {
                float now = m.ElapsedAt(Runner.Tick * Runner.DeltaTime);
                h.HostTick(now - Runner.DeltaTime, now);
            }
        }

        public override void Render()
        {
            float t = Runner.LocalRenderTime;
            PoseAll(t, t / Runner.DeltaTime);
            if (Hazards.Instance != null) Hazards.Instance.RenderEvents(t);
        }

        void PoseAll(float time, float tick)
        {
            foreach (var p in _posed) p.Pose(time);
            for (int i = 0; i < _tiles.Length; i++)
            {
                int t0 = TileTicks[i];
                _tiles[i].Pose(t0 == 0 ? -1f : (tick - t0) * Runner.DeltaTime);
            }
        }
    }
}
