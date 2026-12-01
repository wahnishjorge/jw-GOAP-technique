using UnityEngine;

namespace GoapSystem.Data
{
    // A belief that always evaluates to the same fixed value, regardless of agent state.
    // Matches "Nothing" (always false, used by the low-priority Chill Out/idle goal) and
    // "AttackingPlayer" (always false, so the SeekAndDestroy goal never fully resolves and the
    // agent keeps attacking).
    [CreateAssetMenu(menuName = "GOAP/Beliefs/Constant Belief", fileName = "NewConstantBelief")]
    public class ConstantBeliefDefinition : BeliefDefinition
    {
        [SerializeField] bool value;

        public override AgentBelief Build(GoapAgent agent) => BeliefFactory.Build(BeliefName, () => value);
    }
}
