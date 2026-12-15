using FloorIsLava.Characters;
using FloorIsLava.Gameplay;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FloorIsLava.Audio
{
    /// <summary>
    /// One persistent audio player: music per scene (menu / battle, cross-faded) and pooled 2D sound effects.
    /// Fighter sounds come from replicated fighter events, so every phone hears the same fight.
    /// Sounds far from the camera's focus get quieter; your own fighter is always full volume.
    /// Mute is remembered (PlayerPrefs "kk_sound").
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        public static GameAudio Instance { get; private set; }
        public static bool Muted
        {
            get => PlayerPrefs.GetInt("kk_sound", 1) == 0;
            set { PlayerPrefs.SetInt("kk_sound", value ? 0 : 1); AudioListener.volume = value ? 0 : 1; }
        }

        AudioBank _bank;
        AudioSource _musicA, _musicB;
        AudioSource[] _pool;
        int _next;
        AudioClip _wantMusic;
        int _lastCount = -1;
        MatchManager.Phase _lastPhase = (MatchManager.Phase)(-1);
        MatchManager _hooked;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            if (Application.isBatchMode && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-kkHost") >= 0) return; // headless host: silent
            var go = new GameObject("GameAudio");
            DontDestroyOnLoad(go);
            go.AddComponent<GameAudio>();
        }

        void Awake()
        {
            Instance = this;
            _bank = Resources.Load<AudioBank>("FL_AudioBank");
            _musicA = MakeSource(true); _musicB = MakeSource(true);
            _pool = new AudioSource[12];
            for (int i = 0; i < _pool.Length; i++) _pool[i] = MakeSource(false);
            AudioListener.volume = Muted ? 0 : 1;
            SceneManager.sceneLoaded += OnScene;
            Hazards.Impact += OnImpact;
            Hazards.Eruption += OnEruption;
        }

        void OnDestroy()
        {
            SceneManager.sceneLoaded -= OnScene;
            Hazards.Impact -= OnImpact;
            Hazards.Eruption -= OnEruption;
            if (Instance == this) Instance = null;
        }

        AudioSource MakeSource(bool music)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = music; s.spatialBlend = 0; s.priority = music ? 0 : 128;
            return s;
        }

        void OnScene(Scene scene, LoadSceneMode mode)
        {
            if (_bank == null) return;
            _wantMusic = scene.name.StartsWith("Arena") ? _bank.BattleMusic : _bank.MenuMusic;
            _lastCount = -1; _lastPhase = (MatchManager.Phase)(-1); _hooked = null;
        }

        // ------------------------------------------------------------ public API
        /// <summary>Names of clips played since start (tests and debugging).</summary>
        public static readonly System.Collections.Generic.HashSet<string> Played = new();
        public static AudioClip CurrentMusic => Instance != null ? Instance._musicA.clip : null;

        public static void Play(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            var a = Instance;
            if (a == null || clip == null) return;
            Played.Add(clip.name);
            var s = a._pool[a._next]; a._next = (a._next + 1) % a._pool.Length;
            s.pitch = pitch; s.PlayOneShot(clip, volume);
        }

        public static void Click() { if (Instance != null) Play(Instance._bank.Click, 0.8f); }

        /// <summary>Volume by distance from what the camera follows (your fighter, or the action).</summary>
        static float Near(Fighter f, float baseVol)
        {
            if (f.IsLocalPlayer) return baseVol;
            var cam = Camera.main;
            if (cam == null) return baseVol;
            Vector3 focus = cam.transform.position + cam.transform.forward * 15f;
            float d = Vector3.Distance(focus, f.transform.position);
            return baseVol * Mathf.Clamp01(1.15f - d / 30f);
        }

        static float Vary(float amount = 0.08f) => 1f + Random.Range(-amount, amount);

        // ------------------------------------------------------------ hooks
        void Hook(Fighter f)
        {
            var b = _bank;
            f.Punched += x => Play(b.PunchSwing, Near(x, 0.6f), Vary(0.1f));
            f.Jumped += x => Play(b.Jump, Near(x, x.IsLocalPlayer ? 0.55f : 0.3f), Vary());
            f.Landed += x => { if (x.IsLocalPlayer) Play(b.Land, 0.35f, Vary()); };
            f.Knocked += (x, imp) =>
            {
                if (b.Hits != null && b.Hits.Length > 0) Play(b.Hits[Random.Range(0, b.Hits.Length)], Near(x, x.IsLocalPlayer ? 1f : 0.8f), Vary(0.12f));
                if (imp.magnitude > 12f) Play(b.Whoosh, Near(x, 0.5f), Vary());
            };
            f.Eliminated += x => { Play(b.Sizzle, x.IsLocalPlayer ? 1f : Near(x, 0.7f), Vary(0.06f)); Play(b.KnockedOut, x.IsLocalPlayer ? 0.8f : 0.45f, Vary(0.06f)); };
        }

        void OnImpact(Vector3 p, bool fireball) => Play(fireball ? _bank.FireballImpact : _bank.RockCrash, NearPoint(p, 0.9f), Vary(0.08f));
        void OnEruption(Vector3 crater) { Play(_bank.Eruption, 0.8f, Vary(0.05f)); Play(_bank.FireballLaunch, 0.5f, Vary(0.1f)); }

        static float NearPoint(Vector3 p, float baseVol)
        {
            var cam = Camera.main;
            if (cam == null) return baseVol;
            Vector3 focus = cam.transform.position + cam.transform.forward * 15f;
            return baseVol * Mathf.Clamp01(1.2f - Vector3.Distance(focus, p) / 35f);
        }

        void Update()
        {
            if (_bank == null) return;
            UpdateMusic();

            var m = MatchManager.Instance;
            if (m == null || !m.IsReady) return;
            if (_hooked != m)
            {
                _hooked = m;
                foreach (var f in m.Fighters) Hook(f);
                m.FighterSpawned += Hook;
                m.RoundWon += w => Play(m.LocalWon ? _bank.Victory : _bank.Defeat, 0.85f);
            }

            var lava = LavaSea.Instance;
            if (lava != null && m.State == MatchManager.Phase.Playing)
            {
                if (lava.Rising && !_wasRising) Play(_bank.LavaRise, 0.9f);
                if (!lava.Rising && lava.NextRiseIn > 0 && lava.NextRiseIn < 3f && !_warned) { Play(_bank.Warning, 0.7f); _warned = true; }
                if (lava.Rising) _warned = false;
                _wasRising = lava.Rising;
            }
            UpdateBubbling(lava != null && m.State != MatchManager.Phase.Waiting);

            if (m.State == MatchManager.Phase.Countdown)
            {
                int c = Mathf.CeilToInt(m.CountdownLeft);
                if (c != _lastCount && c > 0 && c <= 3) Play(_bank.Count, 0.7f);
                _lastCount = c;
            }
            if (m.State != _lastPhase)
            {
                if (m.State == MatchManager.Phase.Playing && _lastPhase == MatchManager.Phase.Countdown) Play(_bank.Go, 0.8f);
                _lastPhase = m.State;
            }
        }

        bool _wasRising, _warned;
        AudioSource _bubbling;
        void UpdateBubbling(bool on)
        {
            if (_bubbling == null) { _bubbling = MakeSource(true); _bubbling.clip = _bank.LavaBubbling; }
            float target = on && !Muted ? 0.35f : 0f;
            if (target > 0 && !_bubbling.isPlaying && _bubbling.clip != null) _bubbling.Play();
            _bubbling.volume = Mathf.MoveTowards(_bubbling.volume, target, Time.unscaledDeltaTime * 0.5f);
            if (_bubbling.volume <= 0 && _bubbling.isPlaying) _bubbling.Stop();
        }

        void UpdateMusic()
        {
            float target = _bank.MusicVolume;
            if (_lastPhase == MatchManager.Phase.Results) target *= 0.35f;
            if (_wantMusic != null && _musicA.clip != _wantMusic)
            {
                // swap: B fades out the old track, A starts the new one
                (_musicA, _musicB) = (_musicB, _musicA);
                _musicA.clip = _wantMusic; _musicA.volume = 0; _musicA.Play();
            }
            _musicA.volume = Mathf.MoveTowards(_musicA.volume, target, Time.unscaledDeltaTime * 0.6f);
            _musicB.volume = Mathf.MoveTowards(_musicB.volume, 0, Time.unscaledDeltaTime * 0.8f);
            if (_musicB.volume <= 0 && _musicB.isPlaying) _musicB.Stop();
        }
    }
}
