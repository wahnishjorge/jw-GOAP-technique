using UnityEngine;

namespace GoapSystem.Data
{
    [CreateAssetMenu(menuName = "GOAP/Strategies/Wander Strategy", fileName = "NewWanderStrategy")]
    public class WanderStrategyDefinition : StrategyDefinition
    {
        [SerializeField] float wanderRadius = 10f;

        public override IActionStrategy Build(GoapAgent agent) => new WanderStrategy(agent.NavMeshAgent, wanderRadius);
    }
}
