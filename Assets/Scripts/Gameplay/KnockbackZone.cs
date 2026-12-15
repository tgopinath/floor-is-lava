using System.Collections.Generic;
using FloorIsLava.Characters;
using UnityEngine;

namespace FloorIsLava.Gameplay
{
    /// <summary>Trigger volume that knocks fighters away. Put on (or under) an obstacle's moving part.</summary>
    [RequireComponent(typeof(Collider))]
    public class KnockbackZone : MonoBehaviour
    {
        public KnockMode Mode = KnockMode.Sweep;
        public float Force = 16f;
        public float Lift = 6f;
        public float Cooldown = 0.5f;

        readonly Dictionary<Fighter, float> _last = new();
        IRotatingPart _rot;

        public static System.Action<Vector3, Fighter> OnHit; // VFX/audio hook: hit point, victim

        void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            _rot = GetComponentInParent<IRotatingPart>();
        }

        void OnTriggerStay(Collider other) => TryKnock(other);
        void OnTriggerEnter(Collider other) => TryKnock(other);

        void TryKnock(Collider other)
        {
            if (!ArenaSync.ObstaclesLive) return; // only the host pushes fighters
            var f = other.GetComponentInParent<Fighter>();
            if (f == null || f.IsEliminated) return;
            if (_last.TryGetValue(f, out var t) && Time.time - t < Cooldown) return;
            _last[f] = Time.time;

            Vector3 fp = f.transform.position;
            Vector3 dir;
            switch (Mode)
            {
                case KnockMode.Up: dir = Vector3.zero; break;
                case KnockMode.Sweep when _rot != null:
                    Vector3 w = _rot.WorldAngularVelocityDeg * Mathf.Deg2Rad;
                    dir = Vector3.Cross(w, fp - _rot.Pivot);
                    dir.y = 0;
                    if (dir.sqrMagnitude < 0.01f) goto default;
                    dir.Normalize();
                    break;
                default:
                    dir = fp - transform.position; dir.y = 0;
                    dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : -f.transform.forward;
                    break;
            }
            f.ApplyKnockback(dir * Force + Vector3.up * Lift, 0.5f);
            OnHit?.Invoke(other.ClosestPoint(transform.position), f);
        }
    }
}
