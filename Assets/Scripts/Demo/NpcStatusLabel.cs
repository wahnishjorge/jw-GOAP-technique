using TMPro;
using UnityEngine;

namespace GoapSystem.Demo
{
    // Floating text above the NPC's head showing what it is doing right now: the current action,
    // with the goal that action is working towards underneath.
    public class NpcStatusLabel : MonoBehaviour
    {
        [SerializeField] GoapAgent agent;
        [SerializeField] TMP_Text label;

        void Reset()
        {
            agent = GetComponentInParent<GoapAgent>();
            label = GetComponent<TMP_Text>();
        }

        void LateUpdate()
        {
            if (agent == null || label == null) return;

            string action = agent.currentAction?.Name ?? "Thinking...";
            string goal = agent.currentGoal?.Name;

            label.text = goal == null
                ? $"<b>{action}</b>"
                : $"<b>{action}</b>\n<size=65%><color=#CCCCCC>Goal: {goal}</color></size>";
        }
    }
}
