using UnityEngine;

namespace GoapSystem.Data
{
    [CreateAssetMenu(menuName = "GOAP/Strategies/Attack Strategy", fileName = "NewAttackStrategy")]
    public class AttackStrategyDefinition : StrategyDefinition
    {
        public override IActionStrategy Build(GoapAgent agent) => new AttackStrategy(agent.Animations);
    }
}
