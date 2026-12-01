using UnityEngine;

namespace GoapSystem.Data
{
    // Covers every MoveStrategy currently used by GoapAgent: moving to one of the agent's known
    // Transform locations (doors, resting position, food shack), or chasing a live Sensor target
    // (used by ChasePlayer, which needs the destination to keep tracking the player instead of
    // moving to a fixed point).
    [CreateAssetMenu(menuName = "GOAP/Strategies/Move Strategy", fileName = "NewMoveStrategy")]
    public class MoveStrategyDefinition : StrategyDefinition
    {
        public enum DestinationKind { FixedLocation, SensorTarget }

        [SerializeField] DestinationKind destinationKind = DestinationKind.FixedLocation;

        [Tooltip("Used when Destination Kind is Fixed Location.")]
        [SerializeField] GoapAgent.LocationSlot locationSlot;

        [Tooltip("Used when Destination Kind is Sensor Target — keeps tracking the sensor's current target instead of moving to a fixed point.")]
        [SerializeField] GoapAgent.SensorSlot sensorSlot;

        public override IActionStrategy Build(GoapAgent agent)
        {
            if (destinationKind == DestinationKind.SensorTarget)
            {
                return new MoveStrategy(agent.NavMeshAgent, () =>
                {
                    var sensor = agent.ResolveSensor(sensorSlot);
                    // Same fallback as the belief this used to be sourced from
                    // (AgentBelief.Location defaults to Vector3.zero when unset).
                    return sensor != null ? sensor.TargetPosition : Vector3.zero;
                }, arriveDistance: 2f); // stop short of the target rather than walking into it
            }

            return new MoveStrategy(agent.NavMeshAgent, () => agent.ResolveDestination(locationSlot));
        }
    }
}
