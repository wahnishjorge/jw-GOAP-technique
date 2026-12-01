using System;
using UnityEngine;

namespace GoapSystem
{
    // Small, stateless helpers that build individual AgentBelief instances. Used directly by
    // GoapAgent (for the plain-condition beliefs it still builds in code) and by the
    // GoapSystem.Data belief ScriptableObjects (Location/Sensor), so the null-check-and-warn
    // behaviour for an unassigned Transform/Sensor only lives in one place.
    public static class BeliefFactory
    {
        public static AgentBelief Build(string key, Func<bool> condition) =>
            new AgentBelief.Builder(key)
                .WithCondition(condition)
                .Build();

        public static AgentBelief BuildSensor(string key, GoapAgent agent, Sensor sensor)
        {
            if (sensor == null)
            {
                Debug.LogWarning($"[BeliefFactory] {agent.gameObject.name}: sensor for belief '{key}' is not assigned. Belief will always evaluate false until it is set.", agent);
                return Build(key, () => false);
            }

            return new AgentBelief.Builder(key)
                .WithCondition(() => sensor.IsTargetInRange)
                .WithLocation(() => sensor.TargetPosition)
                .Build();
        }

        public static AgentBelief BuildLocation(string key, GoapAgent agent, float distance, Transform location)
        {
            if (location == null)
            {
                Debug.LogWarning($"[BeliefFactory] {agent.gameObject.name}: location Transform for belief '{key}' is not assigned. Belief will always evaluate false until it is set.", agent);
                return Build(key, () => false);
            }

            // Snapshot the position once, same as the original AddLocationBelief: these are known
            // fixed points (doors, resting position, food shack), not something we expect to move
            // at runtime.
            Vector3 pos = location.position;
            return new AgentBelief.Builder(key)
                .WithCondition(() => agent.transform.position.IsWithinRangeOf(pos, distance))
                .WithLocation(() => pos)
                .Build();
        }
    }
}
