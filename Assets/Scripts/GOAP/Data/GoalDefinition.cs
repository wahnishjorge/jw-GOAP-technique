using System.Collections.Generic;
using UnityEngine;

namespace GoapSystem.Data
{
    // Data-only description of an AgentGoal: a name, a priority, and the beliefs that should
    // evaluate true once the goal is satisfied (DesiredEffects). GoapAgent turns a list of these
    // into real AgentGoal instances in SetupGoals() at Start().
    [CreateAssetMenu(menuName = "GOAP/Goal Definition", fileName = "NewGoalDefinition")]
    public class GoalDefinition : ScriptableObject
    {
        [SerializeField] string goalName;
        [SerializeField] float priority = 1f;
        [SerializeField] List<BeliefDefinition> desiredEffects = new();

        [Tooltip("If checked, GoapAgent only registers this goal when its own canFight toggle is on.")]
        [SerializeField] bool combatOnly;

        public string GoalName => string.IsNullOrWhiteSpace(goalName) ? name : goalName;
        public float Priority => priority;
        public IReadOnlyList<BeliefDefinition> DesiredEffects => desiredEffects;
        public bool CombatOnly => combatOnly;
    }
}
