using System.Collections.Generic;
using UnityEngine;

namespace GoapSystem.Data
{
    // A "Holder" that groups one archetype's Belief/Action/Goal definitions into a single reusable
    // asset — e.g. one Profile for "NPC", another for "Enemy", another for "Pet" — instead of every
    // GoapAgent carrying its own three separate list fields. Strategies are deliberately NOT grouped
    // here: they stay in the shared, global Assets/GOAP/Strategies pool, since the same Idle/Wander/
    // Move/Attack strategy is often reused by more than one profile. The same Belief/Action/Goal
    // asset can likewise be referenced by more than one Profile if it genuinely applies to both (e.g.
    // a generic "IsHealthy" belief) — a Profile's lists are just "which assets this archetype uses,"
    // not exclusive ownership.
    public class GoapProfileDefinition : ScriptableObject
    {
        [SerializeField] string profileName;
        [SerializeField] List<BeliefDefinition> beliefDefinitions = new();
        [SerializeField] List<ActionDefinition> actionDefinitions = new();
        [SerializeField] List<GoalDefinition> goalDefinitions = new();

        public string ProfileName => string.IsNullOrEmpty(profileName) ? name : profileName;
        public IReadOnlyList<BeliefDefinition> BeliefDefinitions => beliefDefinitions;
        public IReadOnlyList<ActionDefinition> ActionDefinitions => actionDefinitions;
        public IReadOnlyList<GoalDefinition> GoalDefinitions => goalDefinitions;
    }
}
