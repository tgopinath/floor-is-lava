using System;
using Fusion;
using UnityEngine;

namespace FloorIsLava.Characters
{
    /// <summary>What a controller (player or bot) wants the fighter to do this tick.</summary>
    public struct FighterCommand
    {
        public Vector2 Move;   // x = world right, y = world forward (already camera-resolved by the source)
        public bool Jump;      // pressed this tick
        public bool Punch;     // pressed this tick
    }

    public interface IFighterInput
    {
        FighterCommand Read(Fighter self, float dt);
    }

    /// <summary>
    /// Everything that changes while a fighter plays. Networked as one struct so the host is the authority and the
    /// local player's fighter can be predicted and re-simulated. Counters (Punches, Jumps…) drive animation and VFX
    /// on every phone, including for fighters that phone doesn't simulate.
    /// </summary>
    public struct FighterState : INetworkStruct
    {
        public Vector3 MoveVel, KnockVel;
        public float VerticalVel, Stun, PunchCooldown, PunchTimer, GroundedGrace;
        public NetworkBool PunchResolved, Grounded, WasGrounded, Eliminated;
        public int Punches, Jumps, Lands, Knocks, Launches;
        public Vector3 LastKnock;
    }

    /// <summary>
    /// One knockout-arena character: CharacterController movement, jump, punch, knockback,
    /// riding rotating platforms, elimination below the kill height.
    /// Simulation is driven by <see cref="NetworkFighter"/> once per network tick (offline play uses Fusion's Single mode).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class Fighter : MonoBehaviour
    {
        [Header("Movement")]
        public float MoveSpeed = 6.5f;
        public float Acceleration = 40f;
        public float AirControl = 0.45f;
        public float JumpHeight = 1.6f;
        public float Gravity = -26f;
        public float TurnSpeed = 720f;

        [Header("Punch")]
        public float PunchCooldown = 0.55f;
        public float PunchWindup = 0.12f;
        public float PunchRange = 1.3f;
        public float PunchRadius = 0.7f;
        public float PunchForce = 13f;
        public float PunchLift = 4.5f;

        [Header("Knockback")]
        public float KnockDrag = 3.5f;
        public float StunTime = 0.35f;

        public string DisplayName = "Player";
        public Color TeamColour = Color.white;

        /// <summary>Current state. Authoritative copy lives in <see cref="NetworkFighter.State"/>.</summary>
        public FighterState S;
        public NetworkFighter Net { get; internal set; }

        public bool IsEliminated => S.Eliminated;
        public bool IsGrounded => S.Grounded || S.GroundedGrace > 0f;
        public float PlanarSpeed => new Vector2(S.MoveVel.x, S.MoveVel.z).magnitude;
        public float StunRemaining => S.Stun;
        public bool IsPunching => S.PunchTimer > 0f;
        public Vector3 Velocity => S.MoveVel + S.KnockVel + Vector3.up * S.VerticalVel;
        public bool IsLocalPlayer => Net != null && Net.Object != null && Net.Object.HasInputAuthority;

        // Fired on every phone from replicated state (see NetworkFighter.Render)
        public event Action<Fighter> Punched;
        public event Action<Fighter> Jumped;
        public event Action<Fighter> Landed;
        public event Action<Fighter> Launched;
        public event Action<Fighter> Eliminated;
        public event Action<Fighter, Vector3> Knocked;
        public static event Action<Fighter, Vector3> AnyKnocked;
        public static event Action<Fighter> AnyLaunched;

        public static float KillHeight = -12f;

        CharacterController _cc;
        static readonly Collider[] Hits = new Collider[16];

        void Awake() => _cc = GetComponent<CharacterController>();

        /// <summary>One tick. <paramref name="authority"/> = this peer may affect other fighters (the host).</summary>
        public void Simulate(FighterCommand cmd, float dt, bool authority)
        {
            if (S.Eliminated) return;
            RidePlatform(dt);

            S.Stun = Mathf.Max(0, S.Stun - dt);
            S.PunchCooldown = Mathf.Max(0, S.PunchCooldown - dt);
            S.GroundedGrace = S.Grounded ? 0.1f : Mathf.Max(0, S.GroundedGrace - dt);
            bool grounded = IsGrounded;

            // horizontal intent
            Vector3 wish = new Vector3(cmd.Move.x, 0, cmd.Move.y);
            if (wish.sqrMagnitude > 1f) wish.Normalize();
            if (S.Stun > 0) wish = Vector3.zero;
            float control = grounded ? 1f : AirControl;
            S.MoveVel = Vector3.MoveTowards(S.MoveVel, wish * MoveSpeed, Acceleration * control * dt);
            if (wish.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(wish, Vector3.up), TurnSpeed * dt);

            // jump / gravity
            if (grounded && S.VerticalVel < 0) S.VerticalVel = -2f;
            if (cmd.Jump && grounded && S.Stun <= 0)
            {
                S.VerticalVel = Mathf.Sqrt(-2f * Gravity * JumpHeight);
                S.GroundedGrace = 0; S.Grounded = false;
                S.Jumps++;
            }
            S.VerticalVel += Gravity * dt;

            // knockback decay
            float drag = grounded ? KnockDrag * 2f : KnockDrag * 0.5f;
            S.KnockVel = Vector3.MoveTowards(S.KnockVel, Vector3.zero, drag * S.KnockVel.magnitude * dt + 0.5f * dt);

            // punch
            if (cmd.Punch && S.PunchCooldown <= 0 && S.Stun <= 0)
            {
                S.PunchCooldown = PunchCooldown;
                S.PunchTimer = PunchWindup + 0.15f;
                S.PunchResolved = false;
                S.Punches++;
            }
            if (S.PunchTimer > 0)
            {
                S.PunchTimer -= dt;
                if (!S.PunchResolved && S.PunchTimer <= 0.15f) { S.PunchResolved = true; if (authority) ResolvePunch(); }
            }

            var flags = _cc.Move((S.MoveVel + S.KnockVel + Vector3.up * S.VerticalVel) * dt);
            if ((flags & CollisionFlags.Above) != 0 && S.VerticalVel > 0) S.VerticalVel = 0;

            S.Grounded = _cc.isGrounded;
            if (!S.WasGrounded && S.Grounded) S.Lands++;
            S.WasGrounded = S.Grounded;

            if (transform.position.y < KillHeight) S.Eliminated = true;
        }

        void ResolvePunch()
        {
            Vector3 centre = transform.position + Vector3.up * 0.9f + transform.forward * PunchRange * 0.6f;
            int n = Physics.OverlapSphereNonAlloc(centre, PunchRadius + PunchRange * 0.4f, Hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var other = Hits[i].GetComponentInParent<Fighter>();
                if (other == null || other == this || other.IsEliminated) continue;
                Vector3 dir = other.transform.position - transform.position; dir.y = 0;
                if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
                dir.Normalize();
                if (Vector3.Dot(dir, transform.forward) < 0.2f) continue; // must be in front
                other.ApplyKnockback(dir * PunchForce + Vector3.up * PunchLift);
            }
        }

        /// <summary>Push this fighter (host only). Upward component becomes vertical velocity.</summary>
        public void ApplyKnockback(Vector3 impulse, float stun = -1f)
        {
            float st = stun < 0 ? StunTime : stun;
            Edit((ref FighterState s) =>
            {
                s.KnockVel += new Vector3(impulse.x, 0, impulse.z);
                if (impulse.y > 0) { s.VerticalVel = Mathf.Max(s.VerticalVel, impulse.y); s.GroundedGrace = 0; s.Grounded = false; }
                s.Stun = Mathf.Max(s.Stun, st);
                s.Knocks++; s.LastKnock = impulse;
            });
        }

        /// <summary>Straight launch upward (bounce pads, host only). Keeps horizontal velocity.</summary>
        public void Launch(float upSpeed)
        {
            Edit((ref FighterState s) =>
            {
                s.VerticalVel = upSpeed; s.GroundedGrace = 0; s.Grounded = false;
                s.Launches++;
            });
        }

        delegate void StateEdit(ref FighterState s);

        // Writes straight through to the networked state, so a hit applied after this fighter already ticked isn't lost.
        void Edit(StateEdit edit)
        {
            if (S.Eliminated) return;
            if (Net != null && Net.Object != null && Net.Object.IsValid) S = Net.State;
            edit(ref S);
            if (Net != null && Net.Object != null && Net.Object.IsValid) Net.State = S;
        }

        /// <summary>Carried by moving/rotating platforms: stateless, uses the surface's velocity this tick.</summary>
        void RidePlatform(float dt)
        {
            if (!S.Grounded) return;
            if (!Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out var hit, 0.8f, ~0, QueryTriggerInteraction.Ignore)) return;
            var surface = hit.collider.GetComponentInParent<Gameplay.IMovingSurface>();
            if (surface == null) return;
            Vector3 delta = surface.VelocityAt(transform.position) * dt;
            if (delta.sqrMagnitude > 1e-8f) _cc.Move(delta);
            float yaw = surface.YawRate * dt;
            if (Mathf.Abs(yaw) > 0.0001f) transform.Rotate(0, yaw, 0, Space.World);
        }

        // ---- replicated events (called by NetworkFighter.Render on every peer) ----
        internal void RaisePunched() => Punched?.Invoke(this);
        internal void RaiseJumped() => Jumped?.Invoke(this);
        internal void RaiseLanded() => Landed?.Invoke(this);
        internal void RaiseLaunched() { Launched?.Invoke(this); AnyLaunched?.Invoke(this); }
        internal void RaiseKnocked(Vector3 imp) { Knocked?.Invoke(this, imp); AnyKnocked?.Invoke(this, imp); }
        internal void RaiseEliminated() => Eliminated?.Invoke(this);
    }
}
