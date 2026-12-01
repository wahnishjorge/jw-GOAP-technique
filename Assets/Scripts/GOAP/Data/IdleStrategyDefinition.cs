using UnityEngine;

namespace GoapSystem.Data
{
    [CreateAssetMenu(menuName = "GOAP/Strategies/Idle Strategy", fileName = "NewIdleStrategy")]
    public class IdleStrategyDefinition : StrategyDefinition
    {
        [SerializeField] float duration = 5f;

        public override IActionStrategy Build(GoapAgent agent) => new IdleStrategy(duration);
    }
}
