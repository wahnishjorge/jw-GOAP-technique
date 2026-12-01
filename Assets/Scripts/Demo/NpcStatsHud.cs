using System.Linq;
using TMPro;
using UnityEngine;

namespace GoapSystem.Demo
{
    // The top-centre HUD panel: the NPC's health and stamina bars, plus its current goal, action
    // and the rest of its plan.
    public class NpcStatsHud : MonoBehaviour
    {
        const float MaxStat = 100f;

        [SerializeField] GoapAgent agent;

        [Header("Bars (fill is scaled horizontally)")]
        [SerializeField] RectTransform healthFill;
        [SerializeField] TMP_Text healthValue;
        [SerializeField] RectTransform staminaFill;
        [SerializeField] TMP_Text staminaValue;
        [SerializeField] RectTransform sleepinessFill;
        [SerializeField] TMP_Text sleepinessValue;

        [Header("Plan")]
        [SerializeField] TMP_Text goalText;
        [SerializeField] TMP_Text actionText;
        [SerializeField] TMP_Text planText;

        void Update()
        {
            if (agent == null) return;

            SetBar(healthFill, healthValue, agent.health);
            SetBar(staminaFill, staminaValue, agent.stamina);
            SetBar(sleepinessFill, sleepinessValue, agent.sleepiness);

            if (goalText != null) goalText.text = $"Goal: <b>{agent.currentGoal?.Name ?? "-"}</b>";
            if (actionText != null) actionText.text = $"Action: <b>{agent.currentAction?.Name ?? "-"}</b>";

            if (planText != null)
            {
                var remaining = agent.actionPlan?.Actions;
                planText.text = remaining == null || remaining.Count == 0 || agent.currentAction == null
                    ? "Next: -"
                    : "Next: " + string.Join("  >  ", remaining.Select(a => a.Name));
            }
        }

        static void SetBar(RectTransform fill, TMP_Text value, float stat)
        {
            float t = Mathf.Clamp01(stat / MaxStat);
            if (fill != null) fill.anchorMax = new Vector2(t, 1f);
            if (value != null) value.text = Mathf.RoundToInt(stat).ToString();
        }
    }
}
