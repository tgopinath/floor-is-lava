using System;
using System.Collections.Generic;
using FloorIsLava.Characters;
using UnityEngine;

namespace FloorIsLava.Gameplay
{
    /// <summary>
    /// Volcano eruptions (fireballs) and falling rocks. Every strike — when, from where, where it lands — is computed from
    /// the round's networked seed and the time since GO, so all phones show the same thing with no extra network traffic.
    /// A glowing ring (fireball) or dark ring (rock) marks the landing spot before impact. The host applies the knockback.
    /// </summary>
    public class Hazards : MonoBehaviour, ITimePosed
    {
        public static Hazards Instance { get; private set; }
        public static event Action<Vector3, bool> Impact;   // position, isFireball  (every phone)
        public static event Action<Vector3> Eruption;        // crater position      (every phone)

        public Transform Crater;
        public GameObject FireballPrefab, BoulderPrefab, RingPrefab, ShadowPrefab;
        public float FirstEruption = 9f, EruptionEvery = 12f, FlightTime = 2.2f, ArcHeight = 9f;
        public float FirstRock = 6f, RockEvery = 7.5f, FallTime = 1.4f, RockDrop = 18f;
        public float FireballRadius = 2.0f, FireballForce = 6.5f, FireballLift = 5f;
        public float RockRadius = 1.6f, RockForce = 6f, RockLift = 4f;

        public struct Strike { public float Launch, Land; public Vector3 From, To; public bool Fireball; }

        readonly List<GameObject> _fire = new(), _rocks = new(), _rings = new(), _shadows = new();
        readonly List<Strike> _active = new();
        float _lastRenderElapsed = -1;

        void Awake()
        {
            Instance = this;
            for (int i = 0; i < 10; i++) { _fire.Add(Spawn(FireballPrefab)); _rings.Add(Spawn(RingPrefab)); }
            for (int i = 0; i < 4; i++) { _rocks.Add(Spawn(BoulderPrefab)); _shadows.Add(Spawn(ShadowPrefab)); }
        }
        void OnDestroy() { if (Instance == this) Instance = null; }

        GameObject Spawn(GameObject prefab)
        {
            var g = prefab != null ? Instantiate(prefab, transform) : new GameObject("missing");
            foreach (var c in g.GetComponentsInChildren<Collider>()) Destroy(c);
            g.SetActive(false); return g;
        }

        // ------------------------------------------------------------ deterministic schedule
        int Seed => MatchManager.Instance != null ? MatchManager.Instance.RoundSeed : 1;

        /// <summary>All strikes whose warning or flight overlaps [e0, e1].</summary>
        public void StrikesBetween(float e0, float e1, List<Strike> into)
        {
            into.Clear();
            int k0 = Mathf.Max(0, Mathf.FloorToInt((e0 - FirstEruption - FlightTime - 2) / EruptionEvery));
            for (int k = k0; ; k++)
            {
                float launch = FirstEruption + k * EruptionEvery;
                if (launch > e1) break;
                int n = 3 + k % 3;
                for (int i = 0; i < n; i++)
                {
                    var s = new Strike { Fireball = true, Launch = launch + i * 0.25f, From = Crater.position };
                    s.Land = s.Launch + FlightTime;
                    if (s.Land + 0.1f < e0) continue;
                    s.To = Target(Seed * 31 + k * 7919 + i * 104729, s.Land);
                    into.Add(s);
                }
            }
            int r0 = Mathf.Max(0, Mathf.FloorToInt((e0 - FirstRock - FallTime - 2) / RockEvery));
            for (int k = r0; ; k++)
            {
                float land = FirstRock + k * RockEvery + FallTime;
                if (land - FallTime - 1.2f > e1) break;
                if (land + 0.1f < e0) continue;
                var to = Target(Seed * 17 + k * 6151 + 99991, land);
                into.Add(new Strike { Fireball = false, Land = land, Launch = land - FallTime, To = to, From = to + Vector3.up * RockDrop });
            }
        }

        Vector3 Target(int seed, float landTime)
        {
            var rnd = new System.Random(seed);
            var all = PlatformInfo.All;
            float lava = LavaSea.Instance != null ? LavaSea.Instance.HeightAt(landTime) : -99;
            // prefer platforms still above the lava when it lands
            for (int tries = 0; tries < 12; tries++)
            {
                var p = all[rnd.Next(all.Count)];
                if (p.Top.y < lava + 0.3f) continue;
                double a = rnd.NextDouble() * Math.PI * 2, r = Math.Sqrt(rnd.NextDouble()) * p.Radius * 0.7;
                return p.Top + new Vector3((float)(Math.Cos(a) * r), 0.02f, (float)(Math.Sin(a) * r));
            }
            return all[rnd.Next(all.Count)].Top;
        }

        // ------------------------------------------------------------ visuals (every phone)
        public void Pose(float time)
        {
            var m = MatchManager.Instance;
            bool live = m != null && m.IsReady && (m.State == MatchManager.Phase.Playing);
            float e = live ? m.ElapsedAt(time) : -100;
            if (live) StrikesBetween(e - 0.2f, e + 1.6f, _active); else _active.Clear();

            int fi = 0, ri = 0, rk = 0, sh = 0;
            foreach (var s in _active)
            {
                float warnFrom = s.Fireball ? s.Launch : s.Land - FallTime - 0.4f;
                if (e < warnFrom || e > s.Land) continue;
                float u = Mathf.InverseLerp(s.Launch, s.Land, e);
                if (s.Fireball)
                {
                    if (fi < _fire.Count) { var f = _fire[fi++]; f.SetActive(true); f.transform.position = Vector3.Lerp(s.From, s.To, u) + Vector3.up * ArcHeight * 4 * u * (1 - u); f.transform.Rotate(200 * Time.deltaTime, 90 * Time.deltaTime, 0); }
                    if (ri < _rings.Count) { var r = _rings[ri++]; r.SetActive(true); r.transform.position = s.To; r.transform.localScale = Vector3.one * (0.6f + 0.4f * u + 0.08f * Mathf.Sin(e * 18)); }
                }
                else
                {
                    if (e >= s.Launch && rk < _rocks.Count) { var b = _rocks[rk++]; b.SetActive(true); b.transform.position = s.From + (s.To - s.From) * (u * u); b.transform.Rotate(120 * Time.deltaTime, 0, 80 * Time.deltaTime); }
                    if (sh < _shadows.Count) { var r = _shadows[sh++]; r.SetActive(true); r.transform.position = s.To; r.transform.localScale = Vector3.one * Mathf.Lerp(0.4f, 1.1f, Mathf.InverseLerp(warnFrom, s.Land, e)); }
                }
            }
            for (; fi < _fire.Count; fi++) _fire[fi].SetActive(false);
            for (; ri < _rings.Count; ri++) _rings[ri].SetActive(false);
            for (; rk < _rocks.Count; rk++) _rocks[rk].SetActive(false);
            for (; sh < _shadows.Count; sh++) _shadows[sh].SetActive(false);
        }

        readonly List<Strike> _tmp = new();

        /// <summary>Every phone, per frame: fire impact/eruption events whose time was just passed (for VFX and sound).</summary>
        public void RenderEvents(float time)
        {
            var m = MatchManager.Instance;
            if (m == null || !m.IsReady || m.State != MatchManager.Phase.Playing) { _lastRenderElapsed = -1; return; }
            float e = m.ElapsedAt(time);
            if (_lastRenderElapsed < 0 || e < _lastRenderElapsed || e - _lastRenderElapsed > 1f) { _lastRenderElapsed = e; return; }
            StrikesBetween(_lastRenderElapsed, e, _tmp);
            foreach (var s in _tmp)
                if (s.Land > _lastRenderElapsed && s.Land <= e) Impact?.Invoke(s.To, s.Fireball);
            for (int k = 0; k < 64; k++)
            {
                float launch = FirstEruption + k * EruptionEvery;
                if (launch > e) break;
                if (launch > _lastRenderElapsed) Eruption?.Invoke(Crater.position);
            }
            _lastRenderElapsed = e;
        }

        static readonly Collider[] Hits = new Collider[16];

        /// <summary>Host, per tick: push fighters near strikes that landed during (e0, e1].</summary>
        public void HostTick(float e0, float e1)
        {
            if (e1 <= e0) return;
            StrikesBetween(e0, e1, _tmp);
            foreach (var s in _tmp)
            {
                if (!(s.Land > e0 && s.Land <= e1)) continue;
                float radius = s.Fireball ? FireballRadius : RockRadius;
                int n = Physics.OverlapSphereNonAlloc(s.To + Vector3.up * 0.8f, radius, Hits, ~0, QueryTriggerInteraction.Ignore);
                var done = new HashSet<Fighter>();
                for (int i = 0; i < n; i++)
                {
                    var f = Hits[i].GetComponentInParent<Fighter>();
                    if (f == null || f.IsEliminated || !done.Add(f)) continue;
                    Vector3 d = f.transform.position - s.To; d.y = 0;
                    d = d.sqrMagnitude > 0.01f ? d.normalized : f.transform.forward;
                    float k = 1f - Mathf.Clamp01(d.magnitude / radius) * 0.4f;
                    f.ApplyKnockback(d * (s.Fireball ? FireballForce : RockForce) * k + Vector3.up * (s.Fireball ? FireballLift : RockLift), 0.6f);
                }
            }
        }
    }
}
