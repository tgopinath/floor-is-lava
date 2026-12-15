using System.Collections.Generic;
using FloorIsLava.Characters;
using UnityEngine;

namespace FloorIsLava.Gameplay
{
    public enum Vfx { Hit, Dust, Poof, Bounce, Confetti, Trail, Splash, Explosion, Debris, EruptionBurst }

    /// <summary>
    /// Pooled particle effects, built from code so they stay tiny and mobile-friendly
    /// (unlit additive/alpha particles, small bursts, no lights). Hooks itself to fighters and obstacles.
    /// </summary>
    public class VfxLibrary : MonoBehaviour
    {
        public Material StarMaterial;   // Kenney Particle Pack star (or soft dot fallback)
        public Material SmokeMaterial;  // Kenney Particle Pack smoke
        public Material SparkMaterial;  // Kenney Particle Pack spark / flare
        public Material FireMaterial;   // Kenney Particle Pack flame
        public int PoolSize = 6;

        readonly Dictionary<Vfx, List<ParticleSystem>> _pools = new();
        readonly Dictionary<Vfx, int> _next = new();

        public static VfxLibrary Instance { get; private set; }

        void Awake()
        {
            Instance = this;
            foreach (Vfx v in System.Enum.GetValues(typeof(Vfx)))
            {
                var list = new List<ParticleSystem>();
                int n = v == Vfx.Confetti ? 2 : PoolSize;
                for (int i = 0; i < n; i++) list.Add(Build(v));
                _pools[v] = list; _next[v] = 0;
            }
            Hazards.Impact += OnImpact;
            Hazards.Eruption += OnEruption;
        }

        void OnDestroy()
        {
            Hazards.Impact -= OnImpact;
            Hazards.Eruption -= OnEruption;
            if (Instance == this) Instance = null;
        }

        void OnZoneHit(Vector3 p, Fighter f) => Play(Vfx.Hit, p);
        void OnImpact(Vector3 p, bool fireball) { Play(fireball ? Vfx.Explosion : Vfx.Debris, p + Vector3.up * 0.3f); if (fireball) Play(Vfx.Debris, p); }
        void OnEruption(Vector3 crater) => Play(Vfx.EruptionBurst, crater + Vector3.up * 0.5f);

        void Start()
        {
            var m = MatchManager.Instance;
            if (m == null) return;
            m.FighterSpawned += Hook;
            foreach (var f in m.Fighters) Hook(f);
            m.RoundWon += w => { foreach (var f in m.Fighters) if (f != null && !f.IsEliminated) Play(Vfx.Confetti, f.transform.position + Vector3.up * 3f); };
            BuildAmbient();
        }

        void Hook(Fighter f)
        {
            f.Landed += x => Play(Vfx.Dust, x.transform.position);
            f.Jumped += x => { if (x.IsGrounded) Play(Vfx.Dust, x.transform.position); };
            f.Eliminated += x =>
            {
                float y = LavaSea.Instance != null ? LavaSea.Instance.Height : x.transform.position.y;
                var at = new Vector3(x.transform.position.x, y, x.transform.position.z);
                Play(Vfx.Splash, at); Play(Vfx.Poof, at + Vector3.up * 0.5f);
            };
            f.Knocked += (x, imp) => { Play(Vfx.Hit, x.transform.position + Vector3.up * 1.1f); if (imp.magnitude > 12f) Play(Vfx.Trail, x.transform.position + Vector3.up); };
        }

        public void Play(Vfx v, Vector3 pos, Color? tint = null)
        {
            var list = _pools[v];
            var ps = list[_next[v]];
            _next[v] = (_next[v] + 1) % list.Count;
            ps.transform.position = pos;
            if (tint.HasValue) { var main = ps.main; main.startColor = tint.Value; }
            ps.Clear(true);
            ps.Play(true);
        }

        ParticleSystem Build(Vfx v)
        {
            var go = new GameObject("VFX_" + v);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; var em = ps.emission; var sh = ps.shape; var col = ps.colorOverLifetime; var size = ps.sizeOverLifetime;
            var r = go.GetComponent<ParticleSystemRenderer>();
            main.playOnAwake = false; main.loop = false; main.simulationSpace = ParticleSystemSimulationSpace.World;
            em.rateOverTime = 0; col.enabled = true; size.enabled = true;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            Gradient fade = Fade(Color.white);

            switch (v)
            {
                case Vfx.Hit:
                    r.sharedMaterial = StarMaterial;
                    main.duration = 0.4f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.45f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 8f); main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.3f), Color.white);
                    main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 10) });
                    sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.2f;
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, 0));
                    col.color = fade;
                    break;
                case Vfx.Dust:
                    r.sharedMaterial = SmokeMaterial;
                    main.duration = 0.5f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 2.5f); main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
                    main.startColor = new Color(0.9f, 0.85f, 0.75f, 0.8f); main.gravityModifier = -0.05f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 8) });
                    sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 0.4f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.4f));
                    col.color = fade;
                    break;
                case Vfx.Poof:
                    r.sharedMaterial = SmokeMaterial;
                    main.duration = 1f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.2f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 7f); main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 24) });
                    sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.8f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.5f, 1, 1.5f));
                    col.color = fade;
                    break;
                case Vfx.Bounce:
                    r.sharedMaterial = SparkMaterial;
                    main.duration = 0.5f; main.startLifetime = 0.5f;
                    main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 6f); main.startSize = new ParticleSystem.MinMaxCurve(0.2f, 0.4f);
                    main.startColor = new Color(0.5f, 1f, 0.4f);
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 14) });
                    sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 25; sh.radius = 0.8f; sh.rotation = new Vector3(-90, 0, 0);
                    col.color = fade;
                    break;
                case Vfx.Confetti:
                    r.sharedMaterial = SparkMaterial;
                    main.duration = 2f; main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 10f); main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.3f);
                    main.gravityModifier = 0.4f;
                    var g = new Gradient();
                    g.SetKeys(new[] { new GradientColorKey(new Color(0.95f, 0.27f, 0.24f), 0), new GradientColorKey(new Color(0.97f, 0.77f, 0.19f), 0.33f),
                                      new GradientColorKey(new Color(0.25f, 0.66f, 0.96f), 0.66f), new GradientColorKey(new Color(0.36f, 0.73f, 0.27f), 1) },
                              new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 1) });
                    main.startColor = new ParticleSystem.MinMaxGradient(g) { mode = ParticleSystemGradientMode.RandomColor };
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 60), new ParticleSystem.Burst(0.4f, 40) });
                    sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 40; sh.rotation = new Vector3(-90, 0, 0);
                    size.enabled = false;
                    break;
                case Vfx.Trail:
                    r.sharedMaterial = SmokeMaterial;
                    main.duration = 0.6f; main.startLifetime = 0.4f; main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 0.8f);
                    main.startColor = new Color(1, 1, 1, 0.6f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.5f);
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 6), new ParticleSystem.Burst(0.1f, 4) });
                    sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 0.3f;
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0));
                    col.color = fade;
                    break;
                case Vfx.Splash:   // fighter falls into lava: molten droplets up + smoke
                    r.sharedMaterial = SparkMaterial;
                    main.duration = 0.8f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 10f); main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.25f), new Color(1f, 0.35f, 0.05f));
                    main.gravityModifier = 1.6f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 26) });
                    sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 30; sh.radius = 0.5f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 1, 1, 0.3f));
                    col.color = fade;
                    break;
                case Vfx.Explosion: // fireball impact
                    r.sharedMaterial = FireMaterial != null ? FireMaterial : SparkMaterial;
                    main.duration = 0.6f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(4f, 9f); main.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.4f), new Color(1f, 0.4f, 0.1f));
                    main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 22) });
                    sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.6f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.3f));
                    col.color = fade;
                    break;
                case Vfx.Debris:   // rock smash: dark dust and chips
                    r.sharedMaterial = SmokeMaterial;
                    main.duration = 0.9f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f); main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.35f, 0.3f, 0.3f, 0.9f), new Color(0.6f, 0.55f, 0.5f, 0.8f));
                    main.gravityModifier = 0.3f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 18) });
                    sh.shapeType = ParticleSystemShapeType.Hemisphere; sh.radius = 0.8f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.7f, 1, 1.4f));
                    col.color = fade;
                    break;
                case Vfx.EruptionBurst: // crater: fire column + smoke
                    r.sharedMaterial = FireMaterial != null ? FireMaterial : SparkMaterial;
                    main.duration = 1.2f; main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
                    main.startSpeed = new ParticleSystem.MinMaxCurve(8f, 16f); main.startSize = new ParticleSystem.MinMaxCurve(1.5f, 3.2f);
                    main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.85f, 0.3f), new Color(1f, 0.3f, 0.05f));
                    main.gravityModifier = 0.8f;
                    em.SetBursts(new[] { new ParticleSystem.Burst(0, 30), new ParticleSystem.Burst(0.2f, 20) });
                    sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 22; sh.radius = 1.6f; sh.rotation = new Vector3(-90, 0, 0);
                    size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.6f));
                    col.color = fade;
                    break;
            }
            return ps;
        }

        // ------------------------------------------------------------ looping ambience: crater smoke, rising embers, lava bubbles
        bool _ambientBuilt;
        void BuildAmbient()
        {
            if (_ambientBuilt) return;
            _ambientBuilt = true;
            if (Hazards.Instance != null && Hazards.Instance.Crater != null)
            {
                var smoke = Loop("Ambient_CraterSmoke", Hazards.Instance.Crater, SmokeMaterial, 4f, 5f, 2.5f, 5f, new Color(0.3f, 0.27f, 0.27f, 0.55f), 3f, 1.5f, -0.1f);
                var sh = smoke.shape; sh.shapeType = ParticleSystemShapeType.Circle; sh.radius = 2.2f; sh.rotation = new Vector3(-90, 0, 0);
                var fire = Loop("Ambient_CraterFire", Hazards.Instance.Crater, FireMaterial != null ? FireMaterial : SparkMaterial, 1.0f, 1.6f, 1.2f, 2.4f, new Color(1f, 0.6f, 0.2f), 8f, 2f, -0.2f);
                var fs = fire.shape; fs.shapeType = ParticleSystemShapeType.Circle; fs.radius = 2.0f; fs.rotation = new Vector3(-90, 0, 0);
            }
            if (LavaSea.Instance != null)
            {
                var embers = Loop("Ambient_Embers", LavaSea.Instance.transform, SparkMaterial, 3f, 6f, 0.08f, 0.18f, new Color(1f, 0.55f, 0.15f), 22f, 1.2f, -0.15f);
                var es = embers.shape; es.shapeType = ParticleSystemShapeType.Box; es.scale = new Vector3(60, 0.5f, 60);
                var bubbles = Loop("Ambient_LavaBubbles", LavaSea.Instance.transform, SparkMaterial, 0.4f, 0.8f, 0.4f, 0.9f, new Color(1f, 0.8f, 0.3f), 30f, 1.5f, 0.6f);
                var bs = bubbles.shape; bs.shapeType = ParticleSystemShapeType.Box; bs.scale = new Vector3(50, 0.1f, 50);
            }
        }

        ParticleSystem Loop(string name, Transform parent, Material mat, float life0, float life1, float size0, float size1, Color c, float rate, float speed, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main; main.loop = true; main.playOnAwake = true; main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life0, life1); main.startSize = new ParticleSystem.MinMaxCurve(size0, size1);
            main.startSpeed = speed; main.startColor = c; main.gravityModifier = gravity; main.maxParticles = 120;
            var em = ps.emission; em.rateOverTime = rate;
            var col = ps.colorOverLifetime; col.enabled = true; col.color = Fade(Color.white);
            var size = ps.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, 0.6f, 1, 1.2f));
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
            ps.Play();
            return ps;
        }

        static Gradient Fade(Color c)
        {
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(c, 0), new GradientColorKey(c, 1) },
                      new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, 0.6f), new GradientAlphaKey(0, 1) });
            return g;
        }
    }
}
