using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace FloorIsLava.Gameplay
{
    public enum PlatformKind { Island, Stone, Wood, Metal, Moving, Rotating, Collapsing, Disappearing, Summit }

    /// <summary>
    /// Marks a standable platform: its walkable top and radius. Used by bots to climb, and by hazards to pick targets.
    /// The list is sorted by position so every phone gets the same order.
    /// </summary>
    public class PlatformInfo : MonoBehaviour
    {
        public PlatformKind Kind;
        public float Radius = 2f;
        public bool Unstable => Kind is PlatformKind.Collapsing or PlatformKind.Disappearing or PlatformKind.Moving or PlatformKind.Rotating;

        public Vector3 Top => transform.position;

        static List<PlatformInfo> _all;
        public static IReadOnlyList<PlatformInfo> All
        {
            get
            {
                if (_all == null || _all.Any(p => p == null))
                    _all = FindObjectsByType<PlatformInfo>(FindObjectsSortMode.None)
                        .OrderBy(p => Mathf.Round(p.transform.position.y * 10)).ThenBy(p => Mathf.Round(p.transform.position.x * 10)).ThenBy(p => Mathf.Round(p.transform.position.z * 10)).ToList();
                return _all;
            }
        }
        void OnDestroy() => _all = null;

        public static PlatformInfo Under(Vector3 p)
        {
            PlatformInfo best = null; float bestD = float.MaxValue;
            foreach (var pl in All)
            {
                Vector3 d = p - pl.Top; float dy = d.y; d.y = 0;
                if (d.magnitude > pl.Radius + 0.6f || dy < -0.8f || dy > 2.5f) continue;
                float score = d.magnitude + Mathf.Abs(dy) * 2;
                if (score < bestD) { bestD = score; best = pl; }
            }
            return best;
        }
    }
}
