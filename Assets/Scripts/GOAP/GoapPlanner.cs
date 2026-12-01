using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GoapSystem
{
    public interface IGoapPlanner
    {
        ActionPlan Plan(GoapAgent agent, HashSet<AgentGoal> goals, AgentGoal mostRecentGoal = null);
    }

    // Regression planner: starting from a goal's desired effects, repeatedly replaces an
    // unresolved effect with the preconditions of an action that produces it, until every
    // remaining effect is already true given the current world state.
    //
    // This is a best-first (A*) search over "residual required effects" states rather than the
    // previous plain recursive backtracker: each state is expanded at most once at its best known
    // cost, so the planner no longer re-explores the same sub-goal from scratch down every branch.
    // The heuristic (remaining unresolved effect count) is admissible as long as every action's
    // Cost is >= 1, which holds for every action currently defined in GoapAgent.
    public class GoapPlanner : IGoapPlanner
    {
        const int MaxExpansions = 5000; // safety cap so a misconfigured action set can't hang the frame

        public ActionPlan Plan(GoapAgent agent, HashSet<AgentGoal> goals, AgentGoal mostRecentGoal = null)
        {
            // Order goals by priority, descending
            List<AgentGoal> orderedGoals = goals
                .Where(g => g.DesiredEffects.Any(b => !b.Evaluate()))
                .OrderByDescending(g => g == mostRecentGoal ? g.Priority - 0.01 : g.Priority)
                .ToList();

            // Try to solve each goal in order
            foreach (var goal in orderedGoals)
            {
                var result = FindPlan(goal.DesiredEffects, agent.actions);
                if (result != null)
                {
                    return new ActionPlan(goal, result.Value.Actions, result.Value.Cost);
                }
            }

            // Nothing to plan for (every goal checked is already satisfied — e.g. the agent only
            // asked whether a higher-priority goal had come up) isn't a failure, so stay quiet.
            if (orderedGoals.Count > 0)
            {
                Debug.LogWarning($"No plan found for: {string.Join(", ", orderedGoals.Select(g => g.Name))}");
            }
            return null;
        }

        (Stack<AgentAction> Actions, float Cost)? FindPlan(HashSet<AgentBelief> desiredEffects, HashSet<AgentAction> availableActions)
        {
            var startEffects = new HashSet<AgentBelief>(desiredEffects);
            startEffects.RemoveWhere(b => b.Evaluate());

            if (startEffects.Count == 0)
            {
                return (new Stack<AgentAction>(), 0f);
            }

            var startNode = new PlanNode(null, null, startEffects, 0f);

            // Best-known cost to reach a given residual-effects state, so we never expand the same
            // state twice unless we've found a cheaper way to reach it.
            var bestCostForState = new Dictionary<string, float> { [StateKey(startEffects)] = 0f };

            var open = new List<PlanNode> { startNode };
            int expansions = 0;

            while (open.Count > 0)
            {
                if (++expansions > MaxExpansions)
                {
                    Debug.LogWarning($"[GoapPlanner] Aborting search after {MaxExpansions} expansions; check for an unreachable goal or an unusually large action set.");
                    return null;
                }

                int bestIndex = IndexOfLowestPriority(open);
                PlanNode current = open[bestIndex];
                open.RemoveAt(bestIndex);

                if (current.RequiredEffects.Count == 0)
                {
                    return (BuildActionStack(current), current.Cost);
                }

                foreach (var action in availableActions)
                {
                    // Only consider actions that resolve at least one effect we still need.
                    if (!action.Effects.Any(current.RequiredEffects.Contains)) continue;

                    var nextEffects = new HashSet<AgentBelief>(current.RequiredEffects);
                    nextEffects.ExceptWith(action.Effects);
                    nextEffects.UnionWith(action.Preconditions);
                    nextEffects.RemoveWhere(b => b.Evaluate());

                    float nextCost = current.Cost + action.Cost;
                    string key = StateKey(nextEffects);

                    if (bestCostForState.TryGetValue(key, out float knownCost) && knownCost <= nextCost)
                    {
                        continue; // Already reached this residual goal state at least as cheaply.
                    }

                    bestCostForState[key] = nextCost;
                    open.Add(new PlanNode(current, action, nextEffects, nextCost));
                }
            }

            return null; // No sequence of actions satisfies the desired effects.
        }

        static int IndexOfLowestPriority(List<PlanNode> open)
        {
            int bestIndex = 0;
            float bestPriority = open[0].Cost + open[0].RequiredEffects.Count;

            for (int i = 1; i < open.Count; i++)
            {
                float priority = open[i].Cost + open[i].RequiredEffects.Count;
                if (priority < bestPriority)
                {
                    bestPriority = priority;
                    bestIndex = i;
                }
            }

            return bestIndex;
        }

        static Stack<AgentAction> BuildActionStack(PlanNode goalNode)
        {
            // Walk from the satisfied node back up to the root, collecting actions leaf-to-root...
            var chain = new List<AgentAction>();
            for (var node = goalNode; node.Parent != null; node = node.Parent)
            {
                chain.Add(node.Action);
            }

            // ...then push root-to-leaf, so the leaf action (the one immediately performable given
            // the current world state) ends up on top of the stack and is popped/executed first.
            chain.Reverse();

            var actionStack = new Stack<AgentAction>();
            foreach (var action in chain)
            {
                actionStack.Push(action);
            }

            return actionStack;
        }

        static string StateKey(HashSet<AgentBelief> effects)
        {
            if (effects.Count == 0) return string.Empty;
            return string.Join("|", effects.Select(b => b.Name).OrderBy(n => n, StringComparer.Ordinal));
        }

        class PlanNode
        {
            public PlanNode Parent { get; }
            public AgentAction Action { get; }
            public HashSet<AgentBelief> RequiredEffects { get; }
            public float Cost { get; }

            public PlanNode(PlanNode parent, AgentAction action, HashSet<AgentBelief> requiredEffects, float cost)
            {
                Parent = parent;
                Action = action;
                RequiredEffects = requiredEffects;
                Cost = cost;
            }
        }
    }

    public class ActionPlan
    {
        public AgentGoal AgentGoal { get; }
        public Stack<AgentAction> Actions { get; }
        public float TotalCost { get; set; }

        public ActionPlan(AgentGoal goal, Stack<AgentAction> actions, float totalCost)
        {
            AgentGoal = goal;
            Actions = actions;
            TotalCost = totalCost;
        }
    }
}
