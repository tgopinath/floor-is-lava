using FloorIsLava.Characters;
using UnityEngine;

namespace FloorIsLava.Gameplay
{
    /// <summary>
    /// The rising lava. Height is a pure function of time since the round started (same on every phone):
    /// it sits below the first ring, then rises in stages, each stage drowning one more level of platforms.
    /// Anything whose feet go below the surface is out (Fighter.KillHeight follows the surface).
    /// </summary>
    public class LavaSea : MonoBehaviour, ITimePosed
    {
        public static LavaSea Instance { get; private set; }

        public float StartHeight = -1.5f;
        public float FirstRise = 15f;       // seconds after GO
        public float StageEvery = 17f;
        public float RiseSeconds = 4f;
        public float[] StageHeights = { 1.0f, 2.6f, 4.1f, 5.6f, 7.1f, 8.3f };
        public const float KillMargin = 0.15f;

        public float Height { get; private set; }
        public float Elapsed { get; private set; }
        public int Stage => StageAt(Elapsed);
        public int StageCount => StageHeights.Length;
        public bool Rising { get; private set; }
        public float NextRiseIn { get; private set; }
        public float FinalStageTime => FirstRise + (StageHeights.Length - 1) * StageEvery + RiseSeconds;

        void Awake() { Instance = this; Height = StartHeight; Fighter.KillHeight = StartHeight + KillMargin; }
        void OnDestroy() { if (Instance == this) Instance = null; }

        int StageAt(float e) => e < FirstRise ? 0 : Mathf.Min(StageHeights.Length, 1 + Mathf.FloorToInt((e - FirstRise) / StageEvery));

        public float HeightAt(float e)
        {
            float h = StartHeight;
            for (int i = 0; i < StageHeights.Length; i++)
            {
                float t0 = FirstRise + i * StageEvery;
                if (e <= t0) break;
                float from = i == 0 ? StartHeight : StageHeights[i - 1];
                h = Mathf.Lerp(from, StageHeights[i], Mathf.SmoothStep(0, 1, (e - t0) / RiseSeconds));
            }
            return h;
        }

        /// <summary>Highest the lava will be within the next <paramref name="seconds"/> (bots plan with this).</summary>
        public float HeightWithin(float seconds) => HeightAt(Elapsed + seconds);

        public void Pose(float time)
        {
            var m = MatchManager.Instance;
            Elapsed = m != null ? m.ElapsedAt(time) : 0f;
            Height = HeightAt(Elapsed);
            var p = transform.position; p.y = Height; transform.position = p;
            Fighter.KillHeight = Height + KillMargin;

            Rising = false; NextRiseIn = -1;
            for (int i = 0; i < StageHeights.Length; i++)
            {
                float t0 = FirstRise + i * StageEvery;
                if (Elapsed < t0) { NextRiseIn = t0 - Elapsed; break; }
                if (Elapsed < t0 + RiseSeconds) { Rising = true; break; }
            }
        }
    }
}
