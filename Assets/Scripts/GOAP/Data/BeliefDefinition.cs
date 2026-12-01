using UnityEngine;

namespace GoapSystem.Data
{
    // Base ScriptableObject for every kind of belief this project knows how to author as an
    // asset. A concrete subclass below (Constant / StatThreshold / NavMeshPath / Location /
    // Sensor) turns itself into a real runtime AgentBelief for a specific GoapAgent instance via
    // Build(). The asset itself is agent-agnostic and shareable across every NPC that needs the
    // same belief; per-agent data (which Transform, which Sensor, current health/stamina) is
    // resolved from the GoapAgent passed into Build().
    public abstract class BeliefDefinition : ScriptableObject
    {
        [SerializeField] string beliefName;

        [Tooltip("If checked, GoapAgent only registers this belief when its own canFight toggle is on.")]
        [SerializeField] bool combatOnly;

        // Falls back to the asset's file name so a fresh asset still has a usable key before
        // you've bothered to type one in.
        public string BeliefName => string.IsNullOrWhiteSpace(beliefName) ? name : beliefName;
        public bool CombatOnly => combatOnly;

        public abstract AgentBelief Build(GoapAgent agent);
    }
}
