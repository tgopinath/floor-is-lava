using UnityEngine;

namespace FloorIsLava.Gameplay
{
    /// <summary>
    /// Follow camera that orbits around the volcano: it always sits on the outside of whoever it follows, looking in
    /// and slightly down, so the volcano never blocks the view and the lava below is visible. No camera stick needed.
    /// </summary>
    public class FollowCamera : MonoBehaviour
    {
        public Vector3 OrbitCentre;          // volcano axis
        public float Back = 10f, Up = 8.5f;  // distance outward and height above the target
        public float Smooth = 5f;
        public Transform OverrideTarget;

        void LateUpdate()
        {
            var m = MatchManager.Instance;
            Transform target = OverrideTarget;
            if (target == null && m != null)
            {
                var p = m.Player;
                if (p != null && !p.IsEliminated) target = p.transform;
                else if (m.Winner != null) target = m.Winner.transform;
                else if (p != null) { var n = m.NearestOpponent(p); if (n != null) target = n.transform; }
                else { foreach (var f in m.Fighters) if (f != null && !f.IsEliminated) { target = f.transform; break; } }
            }
            Vector3 focus = target != null ? target.position : OrbitCentre + new Vector3(0, 2, -16);
            bool celebrate = m != null && m.IsReady && m.State == MatchManager.Phase.Results;
            Vector3 want = Desired(focus, celebrate ? 0.6f : 1f);
            float k = 1 - Mathf.Exp(-Smooth * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, want, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(focus + Vector3.up * 1.2f - transform.position), k);
        }

        Vector3 Desired(Vector3 focus, float zoom)
        {
            Vector3 outward = focus - OrbitCentre; outward.y = 0;
            outward = outward.sqrMagnitude > 0.5f ? outward.normalized : Vector3.back;
            return focus + outward * Back * zoom + Vector3.up * Up * zoom;
        }

        public void SnapTo(Vector3 focus)
        {
            transform.position = Desired(focus, 1f);
            transform.rotation = Quaternion.LookRotation(focus + Vector3.up * 1.2f - transform.position);
        }
    }
}
