using UnityEngine;

namespace FloorIsLava.Audio
{
    /// <summary>All game sounds in one asset (Resources/FL_AudioBank), so any scene can play them.</summary>
    [CreateAssetMenu(menuName = "Floor Is Lava/Audio Bank")]
    public class AudioBank : ScriptableObject
    {
        public AudioClip PunchSwing;
        public AudioClip[] Hits;
        public AudioClip Whoosh, Jump, Land, KnockedOut;
        public AudioClip Eruption, FireballLaunch, FireballImpact, RockCrash, Sizzle, LavaRise, Warning, LavaBubbling;
        public AudioClip Count, Go, Victory, Defeat, Click;
        public AudioClip MenuMusic, BattleMusic;
        [Range(0, 1)] public float MusicVolume = 0.45f;
    }
}
