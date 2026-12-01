using System.Collections.Generic;
using UnityEngine;

namespace GoapSystem.Data
{
    // Data-only description of an AgentAction: a name, a cost, which beliefs must already be
    // true (Preconditions), which beliefs it makes true (Effects), and which Strategy asset
    // performs the actual work. GoapAgent turns a list of these into real AgentAction instances
    // in SetupActions() at Start(), the same way it always built them by hand.
    [CreateAssetMenu(menuName = "GOAP/Action Definition", fileName = "NewActionDefinition")]
    public class ActionDefinition : ScriptableObject
    {
        [SerializeField] string actionName;
        [SerializeField] float cost = 1f;
        [SerializeField] StrategyDefinition strategy;
        [SerializeField] List<BeliefDefinition> preconditions = new();
        [SerializeField] List<BeliefDefinition> effects = new();

        [Tooltip("If checked, GoapAgent only registers this action when its own canFight toggle is on.")]
        [SerializeField] bool combatOnly;

        public string ActionName => string.IsNullOrWhiteSpace(actionName) ? name : actionName;
        public float Cost => cost;
        public StrategyDefinition Strategy => strategy;
        public IReadOnlyList<BeliefDefinition> Preconditions => preconditions;
        public IReadOnlyList<BeliefDefinition> Effects => effects;
        public bool CombatOnly => combatOnly;
    }
}
