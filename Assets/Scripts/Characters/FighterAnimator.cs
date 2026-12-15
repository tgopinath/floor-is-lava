using UnityEngine;

namespace FloorIsLava.Characters
{
    /// <summary>
    /// Drives the character's Animator (Speed, Grounded, Punch, Hit, Victory, Defeat) when the model has one,
    /// and adds procedural squash/stretch + lean on the visual root so even un-animated models read well.
    /// Parameters that the controller doesn't define are skipped.
    /// </summary>
    public class FighterAnimator : MonoBehaviour
    {
        public Fighter Fighter;
        public Animator Animator;
        public Transform VisualRoot;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int GroundedId = Animator.StringToHash("Grounded");
        static readonly int PunchId = Animator.StringToHash("Punch");
        static readonly int HitId = Animator.StringToHash("Hit");
        static readonly int VictoryId = Animator.StringToHash("Victory");
        static readonly int DefeatId = Animator.StringToHash("Defeat");

        Vector3 _baseScale = Vector3.one;
        float _squash, _punchKick;

        void Awake()
        {
            if (Fighter == null) Fighter = GetComponentInParent<Fighter>();
            if (Animator == null) Animator = GetComponentInChildren<Animator>();
            if (VisualRoot != null) _baseScale = VisualRoot.localScale;
            Fighter.Punched += _ => { Trigger(PunchId); _punchKick = 1f; };
            Fighter.Knocked += (_, __) => Trigger(HitId);
            Fighter.Jumped += _ => _squash = -0.18f;   // stretch
            Fighter.Landed += _ => _squash = 0.22f;    // squash
        }

        public void PlayVictory() => Trigger(VictoryId);
        public void PlayDefeat() => Trigger(DefeatId);

        void Trigger(int id)
        {
            if (Animator != null && Animator.runtimeAnimatorController != null && Has(id)) Animator.SetTrigger(id);
        }

        bool Has(int id)
        {
            foreach (var p in Animator.parameters) if (p.nameHash == id) return true;
            return false;
        }

        void LateUpdate()
        {
            if (Animator != null && Animator.runtimeAnimatorController != null)
            {
                if (Has(SpeedId)) Animator.SetFloat(SpeedId, Fighter.PlanarSpeed / Mathf.Max(0.01f, Fighter.MoveSpeed));
                if (Has(GroundedId)) Animator.SetBool(GroundedId, Fighter.IsGrounded);
            }
            if (VisualRoot == null) return;

            _squash = Mathf.MoveTowards(_squash, 0, Time.deltaTime * 1.6f);
            _punchKick = Mathf.MoveTowards(_punchKick, 0, Time.deltaTime * 5f);
            float s = _squash;
            VisualRoot.localScale = new Vector3(_baseScale.x * (1 + s * 0.6f), _baseScale.y * (1 - s), _baseScale.z * (1 + s * 0.6f));

            // lean into movement, recoil when stunned, lunge on punch
            float lean = Mathf.Clamp01(Fighter.PlanarSpeed / Fighter.MoveSpeed) * 8f + _punchKick * 14f - (Fighter.StunRemaining > 0 ? 18f : 0f);
            VisualRoot.localRotation = Quaternion.Euler(lean, 0, 0);
            VisualRoot.localPosition = new Vector3(0, 0, _punchKick * 0.25f);
        }
    }
}
