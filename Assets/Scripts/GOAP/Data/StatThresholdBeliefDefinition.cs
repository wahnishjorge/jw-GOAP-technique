using System;
using UnityEngine;

namespace GoapSystem.Data
{
    public enum GoapStat { Health, Stamina, Sleepiness }
    public enum GoapComparison { LessThan, GreaterOrEqual }

    // A belief that compares one of the agent's stats against a threshold, e.g.
    // "AgentHealthLow" (Health < 30) or "AgentIsRested" (Stamina >= 50).
    [CreateAssetMenu(menuName = "GOAP/Beliefs/Stat Threshold Belief", fileName = "NewStatThresholdBelief")]
    public class StatThresholdBeliefDefinition : BeliefDefinition
    {
        [SerializeField] GoapStat stat;
        [SerializeField] GoapComparison comparison;
        [SerializeField] float threshold;

        public override AgentBelief Build(GoapAgent agent)
        {
            Func<float> currentValue = stat switch
            {
                GoapStat.Health => () => agent.health,
                GoapStat.Sleepiness => () => agent.sleepiness,
                _ => () => agent.stamina,
            };

            Func<bool> condition = comparison == GoapComparison.LessThan
                ? () => currentValue() < threshold
                : () => currentValue() >= threshold;

            return BeliefFactory.Build(BeliefName, condition);
        }
    }
}
