using UnityEngine;

namespace GoapSystem.Data
{
    // Base ScriptableObject for every kind of IActionStrategy this project knows how to author
    // as an asset. IActionStrategy instances are stateful (they hold a running CountdownTimer,
    // etc.), so the asset itself is only ever *configuration*: Build() creates a fresh runtime
    // strategy instance bound to a specific agent's NavMeshAgent/AnimationController/Sensors.
    public abstract class StrategyDefinition : ScriptableObject
    {
        public abstract IActionStrategy Build(GoapAgent agent);
    }
}
