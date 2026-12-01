using UnityEngine;

namespace Animation
{
    public class WorkerAnimationController : AnimationController
    {
        protected override void SetLocomotionClip()
        {
            locomotionClip = Animator.StringToHash("Locomotion");
        }

        protected override void SetAttackClip(){}

        protected override void SetSpeedHash()
        {
            speedHash = Animator.StringToHash("Speed");
        }
    }
}
