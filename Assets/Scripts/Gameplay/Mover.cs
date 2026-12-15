using UnityEngine;

namespace FloorIsLava.Gameplay
{
    /// <summary>
    /// Platform shuttling between its start and start+Offset: travel, pause, travel back, pause.
    /// Position is a function of network time; riders are carried (IMovingSurface).
    /// </summary>
    public class Mover : MonoBehaviour, IMovingSurface, ITimePosed
    {
        public Vector3 Offset = new(0, 0, 6);
        public float TravelSeconds = 3.5f;
        public float PauseSeconds = 1.2f;
        public float Phase;
        Vector3 _start, _vel;

        public float YawRate => 0;
        public Vector3 VelocityAt(Vector3 p) => _vel;

        void Awake() => _start = transform.position;

        public void Pose(float time)
        {
            float cycle = 2 * (TravelSeconds + PauseSeconds);
            float t = Mathf.Repeat(time + Phase, cycle);
            float x; float dir = 0;
            if (t < TravelSeconds) { x = Smooth(t / TravelSeconds); dir = 1; }
            else if (t < TravelSeconds + PauseSeconds) x = 1;
            else if (t < 2 * TravelSeconds + PauseSeconds) { x = 1 - Smooth((t - TravelSeconds - PauseSeconds) / TravelSeconds); dir = -1; }
            else x = 0;
            // velocity of the smoothstep motion
            float u = dir > 0 ? t / TravelSeconds : (t - TravelSeconds - PauseSeconds) / TravelSeconds;
            float dx = dir == 0 ? 0 : 6 * u * (1 - u) / TravelSeconds * dir;
            _vel = Offset * dx;
            transform.position = _start + Offset * x;
        }

        static float Smooth(float u) => u * u * (3 - 2 * u);

        void OnDrawGizmos() { Gizmos.color = Color.yellow; var s = Application.isPlaying ? _start : transform.position; Gizmos.DrawLine(s, s + Offset); }
    }
}
