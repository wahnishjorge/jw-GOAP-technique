using UnityEngine;

namespace Animation
{
    public abstract class AnimationController : MonoBehaviour
    {
        const float k_crossfadeDuration = 0.1f;

        Animator animator;
        CountdownTimer timer;

        float animationLength;

        [HideInInspector] public int locomotionClip = Animator.StringToHash("Locomotion");
        [HideInInspector] public int speedHash = Animator.StringToHash("Speed");
        [HideInInspector] public int attackClip = Animator.StringToHash("Attack");

        void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            SetLocomotionClip();
            SetAttackClip();
            SetSpeedHash();
        }

        public void SetSpeed(float speed)
        {
            if (animator != null)
            {
                animator.SetFloat(speedHash, speed);
            }
        }
        public void Attack() => PlayAnimationUsingTimer(attackClip);

        void Update() => timer?.Tick(Time.deltaTime);

        void PlayAnimationUsingTimer(int clipHash)
        {
            if (animator == null)
            {
                return;
            }

            timer = new CountdownTimer(GetAnimationLength(clipHash));
            timer.OnTimerStart += () => animator.CrossFade(clipHash, k_crossfadeDuration);
            timer.OnTimerStop += () => animator.CrossFade(locomotionClip, k_crossfadeDuration);
            timer.Start();
        }

        public float GetAnimationLength(int hash)
        {
            if (animationLength > 0) return animationLength;

            if (animator == null) return 0f;

            if (animator.runtimeAnimatorController == null)
            {
                Debug.LogWarning($"[AnimationController] {gameObject.name}: Animator has no RuntimeAnimatorController assigned; cannot resolve animation length.", this);
                return 0f;
            }

            foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
            {
                if (Animator.StringToHash(clip.name) == hash)
                {
                    animationLength = clip.length;
                    return clip.length;
                }
            }

            Debug.LogWarning($"[AnimationController] {gameObject.name}: No animation clip matching hash {hash} was found on the assigned AnimatorController. Returning 0 instead of a negative duration.", this);
            return 0f;
        }

        protected abstract void SetLocomotionClip();
        protected abstract void SetAttackClip();
        protected abstract void SetSpeedHash();
    }
}
