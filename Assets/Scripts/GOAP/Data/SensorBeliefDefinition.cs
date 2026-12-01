using UnityEngine;

namespace GoapSystem.Data
{
    // A belief backed by one of the agent's Sensors (chase or attack range), e.g.
    // "PlayerInChaseRange". Also exposes the sensor's live target position as the belief's
    // Location, exactly like the hand-written BeliefFactory.AddSensorBelief did.
    [CreateAssetMenu(menuName = "GOAP/Beliefs/Sensor Belief", fileName = "NewSensorBelief")]
    public class SensorBeliefDefinition : BeliefDefinition
    {
        [SerializeField] GoapAgent.SensorSlot slot;

        public override AgentBelief Build(GoapAgent agent) =>
            BeliefFactory.BuildSensor(BeliefName, agent, agent.ResolveSensor(slot));
    }
}
