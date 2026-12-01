using UnityEngine;

namespace GoapSystem.Data
{
    // A belief that reads the agent's NavMeshAgent.hasPath, e.g. "AgentIdle" (expects false) or
    // "AgentMoving" (expects true).
    [CreateAssetMenu(menuName = "GOAP/Beliefs/NavMesh Path Belief", fileName = "NewNavMeshPathBelief")]
    public class NavMeshPathBeliefDefinition : BeliefDefinition
    {
        [SerializeField] bool expectedHasPath;

        public override AgentBelief Build(GoapAgent agent) =>
            BeliefFactory.Build(BeliefName, () => agent.NavMeshAgent.hasPath == expectedHasPath);
    }
}
