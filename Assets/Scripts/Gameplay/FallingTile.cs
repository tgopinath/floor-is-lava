using FloorIsLava.Characters;
using UnityEngine;

namespace FloorIsLava.Gameplay
{
    /// <summary>Collapsing platform: shakes when stood on, drops into the lava, comes back. State from ArenaSync's networked trigger tick.</summary>
    public class FallingTile : MonoBehaviour
    {
        public float ShakeTime = 0.8f;
        public float FallTime = 1.5f;
        public float RespawnTime = 5f;
        public Vector3 HalfSize = new(1.1f, 0.4f, 1.1f);
        [HideInInspector] public int Index = -1;
        public float CycleTime => ShakeTime + FallTime + RespawnTime;

        Vector3 _rest;
        Collider[] _solids;
        Renderer[] _renderers;
        bool _solid = true, _visible = true;
        static readonly Collider[] Hits = new Collider[8];

        void Awake()
        {
            _rest = transform.position;
            _solids = System.Array.FindAll(GetComponentsInChildren<Collider>(), c => !c.isTrigger);
            _renderers = GetComponentsInChildren<Renderer>();
        }

        /// <summary>Host: is a fighter standing on the tile?</summary>
        public bool StoodOn()
        {
            if (!_solid) return false;
            int n = Physics.OverlapBoxNonAlloc(_rest + Vector3.up * (HalfSize.y + 0.05f), HalfSize, Hits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++) if (Hits[i].GetComponentInParent<Fighter>() != null) return true;
            return false;
        }

        /// <summary>elapsed &lt; 0 = idle.</summary>
        public void Pose(float elapsed)
        {
            Vector3 pos = _rest; bool solid = true, visible = true;
            if (elapsed >= 0 && elapsed < CycleTime)
            {
                if (elapsed < ShakeTime)
                    pos = _rest + new Vector3(Mathf.Sin(elapsed * 70f), 0, Mathf.Cos(elapsed * 63f)) * 0.06f;
                else if (elapsed < ShakeTime + FallTime)
                {
                    float t = elapsed - ShakeTime;
                    pos = _rest + Vector3.down * (9f * t * t);
                    solid = t <= 0.2f;
                }
                else { solid = false; visible = false; }
            }
            transform.position = pos;
            if (solid != _solid) { _solid = solid; foreach (var c in _solids) c.enabled = solid; }
            if (visible != _visible) { _visible = visible; foreach (var r in _renderers) r.enabled = visible; }
        }
    }
}
