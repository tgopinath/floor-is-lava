using Fusion;
using FloorIsLava.Gameplay;
using UnityEngine;

namespace FloorIsLava.Characters
{
    /// <summary>Per-tick player input sent to the host. Move is world-space (camera already applied).</summary>
    public struct KKInput : INetworkInput
    {
        public const int Jump = 0, Punch = 1;
        public Vector2 Move;
        public NetworkButtons Buttons;
    }

    /// <summary>
    /// Fusion side of a fighter. The host simulates every fighter (bots too); a player's own phone also simulates its
    /// fighter ahead of the host (client-side prediction) and re-simulates when the host's state arrives.
    /// Other fighters are interpolated (NetworkCharacterController syncs position/rotation).
    /// </summary>
    [RequireComponent(typeof(Fighter))]
    public class NetworkFighter : NetworkBehaviour
    {
        [Networked] public FighterState State { get; set; }
        [Networked] public NetworkButtons PrevButtons { get; set; }
        [Networked] public NetworkString<_16> Name { get; set; }
        [Networked] public NetworkBool IsBot { get; set; }
        [Networked] public int Slot { get; set; }

        public Fighter Fighter { get; private set; }
        public BotBrain Bot { get; set; }

        public Transform Visual;
        public GameObject TeamRing;

        FighterState _seen;
        bool _hidden;

        void Awake()
        {
            Fighter = GetComponent<Fighter>();
            Fighter.Net = this;
            if (Visual == null) Visual = transform.Find("Visual");
            if (TeamRing == null) { var r = transform.Find("TeamRing"); if (r != null) TeamRing = r.gameObject; }
        }

        public override void Spawned()
        {
            Fighter.S = State;
            _seen = State;
            Fighter.DisplayName = Object.HasInputAuthority ? "You" : Name.ToString();
            if (HasStateAuthority && IsBot && Bot == null) MakeBot(Random.Range(0.35f, 0.8f));
            MatchManager.Register(this);
        }

        public override void Despawned(NetworkRunner runner, bool hasState) => MatchManager.Unregister(this);

        public void MakeBot(float skill)
        {
            IsBot = true;
            Bot = GetComponent<BotBrain>();
            if (Bot == null) Bot = gameObject.AddComponent<BotBrain>();
            Bot.Skill = skill;
        }

        public override void FixedUpdateNetwork()
        {
            var match = MatchManager.Instance;
            ArenaSync.PoseForTick(Runner);

            var s = State;
            FighterCommand cmd = default;
            if (GetInput(out KKInput input))
            {
                cmd.Move = Vector2.ClampMagnitude(input.Move, 1f);
                cmd.Jump = input.Buttons.WasPressed(PrevButtons, KKInput.Jump);
                cmd.Punch = input.Buttons.WasPressed(PrevButtons, KKInput.Punch);
                PrevButtons = input.Buttons;
            }
            else if (Bot != null && HasStateAuthority)
            {
                Fighter.S = s;
                cmd = Bot.Read(Fighter, Runner.DeltaTime);
            }

            if (match == null || !match.IsPlaying || s.Eliminated) return;

            Fighter.S = s;
            Fighter.Simulate(cmd, Runner.DeltaTime, HasStateAuthority);
            State = Fighter.S;
        }

        public override void Render()
        {
            var s = State;
            Fighter.S = s;
            if (Fighter.DisplayName != "You" && Object.HasInputAuthority) Fighter.DisplayName = "You";
            else if (!Object.HasInputAuthority && Fighter.DisplayName != Name.ToString()) Fighter.DisplayName = Name.ToString();

            // replicated one-shot events: fire when a counter moves forward (never twice after a re-simulation)
            if (s.Punches > _seen.Punches) Fighter.RaisePunched();
            if (s.Jumps > _seen.Jumps) Fighter.RaiseJumped();
            if (s.Lands > _seen.Lands) Fighter.RaiseLanded();
            if (s.Launches > _seen.Launches) Fighter.RaiseLaunched();
            if (s.Knocks > _seen.Knocks) Fighter.RaiseKnocked(s.LastKnock);
            if (s.Eliminated && !_seen.Eliminated) Fighter.RaiseEliminated();
            _seen.Punches = Mathf.Max(_seen.Punches, s.Punches);
            _seen.Jumps = Mathf.Max(_seen.Jumps, s.Jumps);
            _seen.Lands = Mathf.Max(_seen.Lands, s.Lands);
            _seen.Launches = Mathf.Max(_seen.Launches, s.Launches);
            _seen.Knocks = Mathf.Max(_seen.Knocks, s.Knocks);
            _seen.Eliminated = _seen.Eliminated || s.Eliminated;

            bool hide = s.Eliminated;
            if (hide != _hidden)
            {
                _hidden = hide;
                if (Visual != null) Visual.gameObject.SetActive(!hide);
                if (TeamRing != null) TeamRing.SetActive(!hide);
            }
        }
    }
}
