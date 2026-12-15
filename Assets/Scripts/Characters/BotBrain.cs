using System.Collections.Generic;
using FloorIsLava.Gameplay;
using UnityEngine;

namespace FloorIsLava.Characters
{
    /// <summary>
    /// Floor Is Lava bot (runs on the host only).
    /// Priority 1 — stay above the lava: if the platform it's on will be flooded soon (or is unstable), it plans a path
    /// over the platform graph to the nearest safe higher platform and jumps across, platform by platform.
    /// Priority 2 — dodge: step out of a fireball/rock landing ring.
    /// Priority 3 — party: chase and push the nearest fighter on a nearby platform, without walking off edges.
    /// Skill changes reaction time, how early it climbs, and push accuracy.
    /// </summary>
    public class BotBrain : MonoBehaviour, IFighterInput
    {
        [Range(0, 1)] public float Skill = 0.6f;
        public float MaxGap = 3.0f;       // horizontal gap it will jump
        public float MaxRise = 1.7f;      // highest step up it will jump

        Fighter _target;
        CharacterController _cc;
        bool _runUp; int _runUps;
        PlatformInfo _next;
        float _retarget, _replan, _reaction, _wanderTimer;
        Vector2 _wander;
        readonly List<Hazards.Strike> _strikes = new();
        // TEMP DIAG summit
        public static bool DiagNoPunch; public static int DiagJumps, DiagMade, DiagMiss, DiagFellWaiting;
        public readonly System.Collections.Generic.Queue<string> DiagTrace = new(); string _dLast; bool _dPend; int _dLands; string _dInfo; bool _dOnT5; float _dT5Since;

        public FighterCommand Read(Fighter self, float dt)
        {
            var cmd = new FighterCommand();
            var match = MatchManager.Instance;
            if (match == null || !match.IsPlaying) return cmd;

            Vector3 pos = self.transform.position;
            var lava = LavaSea.Instance;
            float lookAhead = Mathf.Lerp(4f, 9f, Skill);
            float danger = lava != null ? lava.HeightWithin(lookAhead) : -99f;
            var here = Footing(self, pos);
            // TEMP DIAG summit
            if (_dPend && (self.S.Lands > _dLands || self.IsEliminated))
            {
                _dPend = false;
                var land = PlatformInfo.Under(pos);
                if (!self.IsEliminated && pos.y > 8.7f) DiagMade++;
                else { DiagMiss++; Debug.Log($"[FL] DIAG summit MISS {name} {_dInfo} -> landed y={pos.y:0.0} on={(land ? land.Kind + "@" + land.Top.y : "-")} elim={self.IsEliminated}"); }
            }
            if (!_dPend && here != null && here.Top.y > 7f && here.Top.y < 8f && here.Kind != PlatformKind.Summit) _dOnT5 = true;
            else if (here != null && here.Kind == PlatformKind.Summit) _dOnT5 = false;
            if (_dOnT5 && !_dPend && self.IsEliminated) { _dOnT5 = false; DiagFellWaiting++; Debug.Log($"[FL] DIAG fell from T5 without summit jump {name}"); }

            // ---- 1. climb if this platform is (about to be) lava, or if we're airborne/lost
            bool unsafeHere = here == null || here.Top.y < danger + 0.5f || here.Kind is PlatformKind.Collapsing or PlatformKind.Disappearing;
            _replan -= dt;
            // once airborne, stay committed to the jump's target (a mid-air replan could steer back to where we left)
            bool committed = !self.IsGrounded && _next != null && _next.Top.y >= danger + 0.3f;
            if (unsafeHere && !committed && (_replan <= 0 || _next == null || _next.Top.y < danger + 0.3f))
            {
                var hop = PlanNextHop(here, pos, danger);
                if (hop != _next) { _runUp = false; _runUps = 0; }
                _next = hop;
                _replan = Mathf.Lerp(0.8f, 0.3f, Skill);
            }
            if (!unsafeHere && !committed) { _next = null; _runUp = false; _runUps = 0; }

            Vector3 dir;
            if (_next != null)
            {
                Vector3 to = _next.Top - pos; to.y = 0;
                float dist = to.magnitude;
                dir = dist > 0.01f ? to / dist : self.transform.forward;
                float edgeGap = dist - _next.Radius;                       // distance to the next platform's edge
                float myEdge = here != null ? here.Radius - FlatDist(pos, here.Top) : 0f;
                float rise = _next.Top.y - pos.y;
                if (self.IsGrounded && rise > 0.35f)
                {
                    // step up: time the jump against the target's real lip (see RisingJump)
                    int j = RisingJump(self, pos, dir, _next, rise, dist, out float lip);
                    float along = Vector3.Dot(self.S.MoveVel, dir);
                    bool roomBehind = HasFloor(pos - dir * 0.8f, danger);
                    bool floorAhead = HasFloor(pos + dir * 0.7f, danger);
                    // too close / too slow to clear the lip from here: brake, back off for a run-up, then run in again
                    if (!_runUp && _runUps < 2 && (j < 0 || (j == 0 && !floorAhead)) && (roomBehind || along > 0.5f)) { _runUp = true; _runUps++; }
                    if (_runUp)
                    {
                        if (along > 0.5f) dir = Vector3.zero;                              // brake first
                        else if (lip < 2.8f && roomBehind) dir = -dir * 0.6f;               // back off
                        else _runUp = false;                                               // enough room (or none left): run in
                    }
                    if (!_runUp)
                    {
                        if (j == 1) cmd.Jump = true;                                       // the arc clears the lip
                        else if (!floorAhead && edgeGap > 0.2f) cmd.Jump = true;           // out of floor: best effort from the edge
                        else if (j < 0 && _runUps >= 2) cmd.Jump = true;                   // run-ups used up: best effort
                    }
                }
                else if (self.IsGrounded && myEdge < 0.9f && edgeGap > 0.2f)
                    cmd.Jump = true;                                                       // level or down: jump near our own edge
                if (cmd.Jump && _next.Kind == PlatformKind.Summit && here != null && here.Kind != PlatformKind.Summit && !_dPend)
                { _dPend = true; _dLands = self.S.Lands; DiagJumps++; _dInfo = $"from={here.Kind}@{here.Top.y} edgeGap={edgeGap:0.00} myEdge={myEdge:0.00} speed={self.PlanarSpeed:0.0} skill={Skill:0.00}"; }
                { string st = $"t={match.Elapsed:0.0} y={pos.y:0.00} here={(here ? here.Kind + "@" + here.Top.y : "-")} next={_next.Kind}@{_next.Top.y} gap={edgeGap:0.0} g={self.IsGrounded} jump={cmd.Jump} mv={dir.x:0.0},{dir.z:0.0}";
                  string key = st.Substring(st.IndexOf(" here")); if (key != _dLast || cmd.Jump) { _dLast = key; DiagTrace.Enqueue(st); if (DiagTrace.Count > 14) DiagTrace.Dequeue(); } }
                cmd.Move = new Vector2(dir.x, dir.z);
                return Dodge(self, cmd, pos);
            }

            // ---- 3. fight on safe ground
            _retarget -= dt;
            if (_retarget <= 0 || _target == null || _target.IsEliminated)
            {
                _target = match.NearestOpponent(self);
                _retarget = Random.Range(1.2f, 2.5f);
            }
            var targetPlat = _target != null ? PlatformInfo.Under(_target.transform.position) : null;
            float myEdgeRoom = here != null ? here.Radius - FlatDist(pos, here.Top) : 0f;
            if (_target != null && targetPlat == here && here != null)
            {
                dir = _target.transform.position - pos; dir.y = 0;
                float dist = dir.magnitude;
                dir = dist > 0.01f ? dir / dist : self.transform.forward;
                _reaction -= dt;
                // push only from a safe footing, and not every chance it gets
                bool warmup = lava != null && lava.Elapsed < lava.FirstRise;   // no shoving before the lava starts moving
                if (!warmup && dist < self.PunchRange + 0.5f && Vector3.Dot(self.transform.forward, dir) > 0.7f && _reaction <= 0 && myEdgeRoom > 1.2f)
                {
                    cmd.Punch = !DiagNoPunch && Random.value < Mathf.Lerp(0.15f, 0.55f, Skill);
                    _reaction = Mathf.Lerp(1.2f, 0.5f, Skill);
                }
                if (dist < 1.1f) dir *= 0.2f;
            }
            else
            {
                // drift towards the middle of our platform
                _wanderTimer -= dt;
                if (_wanderTimer <= 0) { _wander = Random.insideUnitCircle * 0.6f; _wanderTimer = 1.5f; }
                Vector3 c = here != null ? here.Top - pos : Vector3.zero; c.y = 0;
                dir = c.magnitude > 1f ? c.normalized : new Vector3(_wander.x, 0, _wander.y);
            }

            // never walk off into lava while fighting
            if (dir.sqrMagnitude > 0.01f && !HasFloor(pos + dir.normalized * 1.2f, danger))
            {
                Vector3 back = here != null ? here.Top - pos : -dir; back.y = 0;
                dir = back.normalized;
            }
            cmd.Move = new Vector2(dir.x, dir.z) * Mathf.Lerp(0.7f, 1f, Skill);
            return Dodge(self, cmd, pos);
        }

        /// <summary>Breadth-first search over platforms to the nearest one that stays above the lava; returns the first hop.</summary>
        PlatformInfo PlanNextHop(PlatformInfo here, Vector3 pos, float danger)
        {
            var all = PlatformInfo.All;
            if (here == null)
            {
                // lost (airborne/edge): head for the closest reachable platform above the lava
                PlatformInfo best = null; float bd = float.MaxValue;
                foreach (var p in all)
                {
                    if (p.Top.y < danger + 0.3f || p.Top.y > pos.y + MaxRise) continue;
                    float d = FlatDist(p.Top, pos) - p.Radius;
                    if (d < bd) { bd = d; best = p; }
                }
                return best;
            }
            var prev = new Dictionary<PlatformInfo, PlatformInfo> { [here] = null };
            var queue = new Queue<PlatformInfo>(); queue.Enqueue(here);
            PlatformInfo goal = null;
            while (queue.Count > 0)
            {
                var a = queue.Dequeue();
                if (a != here && a.Top.y >= danger + 0.6f && !(a.Kind is PlatformKind.Collapsing or PlatformKind.Disappearing)) { goal = a; break; }
                foreach (var b in all)
                {
                    if (prev.ContainsKey(b) || b.Top.y < danger - 0.2f) continue;
                    float gap = FlatDist(a.Top, b.Top) - a.Radius - b.Radius;
                    if (gap > MaxGap || b.Top.y - a.Top.y > MaxRise) continue;
                    prev[b] = a; queue.Enqueue(b);
                }
            }
            if (goal == null) return null;
            var hop = goal;
            while (prev[hop] != here && prev[hop] != null) hop = prev[hop];
            return hop;
        }

        /// <summary>
        /// Step-up jumps: measure where the target's side really is (rim rocks reach past its Radius, and the summit
        /// overhangs the step below it), then simulate the jump arc from the current speed. Jump when the arc clears
        /// the lip; brake or back up for a run-up when too close; keep running in when too far.
        /// Returns: 1 jump now; 2 it would clear, but past the top of the arc (keep running in); 0 it falls short; -1 too close.
        /// </summary>
        int RisingJump(Fighter self, Vector3 pos, Vector3 dir, PlatformInfo target, float rise, float dist, out float lip)
        {
            if (_cc == null) _cc = self.GetComponent<CharacterController>();
            float radius = _cc != null ? _cc.radius : 0.45f, step = _cc != null ? _cc.stepOffset : 0.35f, height = _cc != null ? _cc.height : 1.7f;

            // under an overhang of the target: a jump would only bump our head
            if (HitsTarget(pos + Vector3.up * (height - 0.1f), Vector3.up, 1.2f, target, out _)) { lip = 0; return -1; }

            lip = float.MaxValue;
            foreach (float h in new[] { 0.25f, 0.6f, 1.0f, 1.4f, height - 0.05f, rise - 0.08f })
            {
                if (h <= 0.05f) continue;
                if (HitsTarget(pos + Vector3.up * h, dir, dist + 1f, target, out float d)) lip = Mathf.Min(lip, d - radius);
            }
            if (lip == float.MaxValue) lip = dist - target.Radius - radius;   // nothing hit (target moving away?): use its radius
            lip = Mathf.Max(0, lip);

            // simulate the jump (same numbers as Fighter.Simulate)
            float g = -self.Gravity, vy = Mathf.Sqrt(2f * g * self.JumpHeight), apex = vy / g;
            float v = Vector3.Dot(self.S.MoveVel, dir), air = self.Acceleration * self.AirControl, need = rise - step + 0.15f;
            const float dt = 1f / 60f;
            float x = 0, y = 0;
            for (float t = dt; t < 1.2f; t += dt)
            {
                v = Mathf.MoveTowards(v, self.MoveSpeed, air * dt);
                x += v * dt; y += (vy - g * t) * dt;
                if (x < lip) continue;
                if (y < need) return t > apex ? 0 : -1;   // hits the side: falls short (too far/slow) or too close (still rising)
                return t <= apex + 0.05f ? 1 : 2;     // clears it: go when crossing at (or before) the top of the arc
            }
            return 0;
        }

        static readonly RaycastHit[] RayHits = new RaycastHit[16];
        static bool HitsTarget(Vector3 from, Vector3 dir, float len, PlatformInfo target, out float dist)
        {
            dist = float.MaxValue;
            int n = Physics.RaycastNonAlloc(from, dir, RayHits, len, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
                if (RayHits[i].distance < dist && RayHits[i].collider.GetComponentInParent<PlatformInfo>() == target) dist = RayHits[i].distance;
            return dist < float.MaxValue;
        }

        /// <summary>The platform we're standing on: the collider under our feet when grounded (the summit's rim reaches
        /// past its Radius, right over the step below it), else the nearest platform by position.</summary>
        static PlatformInfo Footing(Fighter self, Vector3 pos)
        {
            if (self.IsGrounded && Physics.Raycast(pos + Vector3.up * 0.4f, Vector3.down, out var hit, 1.0f, ~0, QueryTriggerInteraction.Ignore))
            {
                var p = hit.collider.GetComponentInParent<PlatformInfo>();
                if (p != null) return p;
            }
            return PlatformInfo.Under(pos);
        }

        FighterCommand Dodge(Fighter self, FighterCommand cmd, Vector3 pos)
        {
            var h = Hazards.Instance; var m = MatchManager.Instance;
            if (h == null || m == null || Skill < 0.3f) return cmd;
            float e = m.Elapsed;
            h.StrikesBetween(e, e + 1.2f, _strikes);
            foreach (var s in _strikes)
            {
                if (s.Land < e) continue;
                Vector3 away = pos - s.To; away.y = 0;
                float r = s.Fireball ? h.FireballRadius : h.RockRadius;
                if (away.magnitude < r + 0.4f && Mathf.Abs(pos.y - s.To.y) < 1.5f)
                {
                    away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.right;
                    cmd.Move = Vector2.ClampMagnitude(cmd.Move * 0.3f + new Vector2(away.x, away.z), 1f);
                    break;
                }
            }
            return cmd;
        }

        static float FlatDist(Vector3 a, Vector3 b) { a.y = 0; b.y = 0; return Vector3.Distance(a, b); }

        static bool HasFloor(Vector3 p, float lava) =>
            Physics.Raycast(p + Vector3.up * 1f, Vector3.down, out var hit, 6f, ~0, QueryTriggerInteraction.Ignore) && hit.point.y > lava + 0.3f;
    }
}
