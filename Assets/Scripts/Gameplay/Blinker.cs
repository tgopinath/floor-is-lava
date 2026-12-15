using UnityEngine;

namespace FloorIsLava.Gameplay
{
    /// <summary>Disappearing platform: solid, blinks as a warning, gone, back. Driven by network time.</summary>
    public class Blinker : MonoBehaviour, ITimePosed
    {
        public float OnSeconds = 4f, WarnSeconds = 1.2f, OffSeconds = 2.2f, Phase;
        Collider[] _solids; Renderer[] _renderers;
        bool _solid = true, _visible = true;

        void Awake()
        {
            _solids = System.Array.FindAll(GetComponentsInChildren<Collider>(), c => !c.isTrigger);
            _renderers = GetComponentsInChildren<Renderer>();
        }

        public void Pose(float time)
        {
            float t = Mathf.Repeat(time + Phase, OnSeconds + WarnSeconds + OffSeconds);
            bool solid = t < OnSeconds + WarnSeconds;
            bool visible = t < OnSeconds || (solid && Mathf.Repeat(t * 8f, 1f) < 0.6f);
            if (solid != _solid) { _solid = solid; foreach (var c in _solids) c.enabled = solid; }
            if (visible != _visible) { _visible = visible; foreach (var r in _renderers) r.enabled = visible; }
        }
    }
}
