using UnityEngine;

namespace GoapSystem.Data
{
    // A belief that checks whether the agent is within range of one of its known-location
    // Transforms (resting position, food shack, doors), e.g. "AgentAtFoodShack".
    // Matches the null-check + Debug.LogWarning + always-false fallback behaviour BeliefFactory
    // has always used for an unassigned location Transform.
    [CreateAssetMenu(menuName = "GOAP/Beliefs/Location Belief", fileName = "NewLocationBelief")]
    public class LocationBeliefDefinition : BeliefDefinition
    {
        [SerializeField] GoapAgent.LocationSlot slot;
        [SerializeField] float range = 3f;

        public override AgentBelief Build(GoapAgent agent) =>
            BeliefFactory.BuildLocation(BeliefName, agent, range, agent.ResolveLocation(slot));
    }
}
