using System.Collections.Generic;
using System.Linq;
using GoapSystem.Data;
using UnityEditor.Experimental.GraphView;
using UnityEngine;

namespace GoapSystem
{
    // Computes a readable left-to-right layout for the GOAP graph.
    //
    // The graph is a set of plan chains: Belief -> Action (precondition) -> Belief (effect) -> ...
    // -> Goal (desired effect). Every node gets a column from its distance to the goals, so all
    // chains end in the rightmost (goal) column and every connection flows left to right. The
    // columns alternate between beliefs and actions. Each Strategy sits in the column just left of
    // the action(s) it drives, next to that action's precondition beliefs. Within a column, nodes
    // are placed level with the nodes they feed into, which keeps a chain on one row and keeps
    // edges from crossing. Nodes with no connections at all are stacked in a column on the far left.
    public static class GoapGraphAutoLayout
    {
        const float ColumnGap = 90f;
        const float RowGap = 24f;
        const float FallbackWidth = 220f;
        const float FallbackHeight = 90f;

        public static Dictionary<GoapNode, Vector2> Compute(IReadOnlyList<GoapNode> nodes, IEnumerable<Edge> edges)
        {
            var nodeSet = new HashSet<GoapNode>(nodes);
            var flowSucc = nodes.ToDictionary(n => n, _ => new List<GoapNode>());
            var strategyTargets = nodes.ToDictionary(n => n, _ => new List<GoapNode>());
            var connected = new HashSet<GoapNode>();

            foreach (var edge in edges)
            {
                if (!(edge.output?.node is GoapNode from) || !(edge.input?.node is GoapNode to)) continue;
                if (!nodeSet.Contains(from) || !nodeSet.Contains(to)) continue;

                connected.Add(from);
                connected.Add(to);

                if (from.Category == GoapNodeCategory.Strategy)
                    strategyTargets[from].Add(to);
                else
                    flowSucc[from].Add(to);
            }

            // ---- Columns: 0 = goals, odd = beliefs/strategies, even >= 2 = actions -------------------
            var column = new Dictionary<GoapNode, int>();
            var onStack = new HashSet<GoapNode>();

            int ColumnOf(GoapNode n)
            {
                if (column.TryGetValue(n, out int known)) return known;
                if (!onStack.Add(n)) return -1; // cycle: ignore this back edge

                int best = -1;
                foreach (var s in flowSucc[n])
                {
                    int c = ColumnOf(s);
                    if (c > best) best = c;
                }
                onStack.Remove(n);

                int result;
                switch (n.Category)
                {
                    case GoapNodeCategory.Goal: result = 0; break;
                    case GoapNodeCategory.Belief: result = best < 0 ? 1 : best + 1; if (result % 2 == 0) result++; break;
                    default: result = best < 0 ? 2 : best + 1; if (result % 2 == 1) result++; break; // Action
                }
                column[n] = result;
                return result;
            }

            var orphans = new List<GoapNode>();
            foreach (var n in nodes)
            {
                if (!connected.Contains(n)) { orphans.Add(n); continue; }
                if (n.Category != GoapNodeCategory.Strategy) ColumnOf(n);
            }
            foreach (var n in nodes)
            {
                if (n.Category != GoapNodeCategory.Strategy || !connected.Contains(n)) continue;
                var targets = strategyTargets[n].Where(column.ContainsKey).ToList();
                column[n] = targets.Count == 0 ? 1 : targets.Max(t => column[t]) + 1;
            }

            int maxColumn = column.Count == 0 ? -1 : column.Values.Max();
            int orphanColumn = maxColumn + 1;
            foreach (var n in orphans) column[n] = orphanColumn;
            if (orphans.Count > 0) maxColumn = orphanColumn;

            // ---- X: highest column on the left, sized to the widest node in each column -----------
            var columnX = new Dictionary<int, float>();
            float x = 0;
            for (int c = maxColumn; c >= 0; c--)
            {
                var inColumn = nodes.Where(n => column[n] == c).ToList();
                if (inColumn.Count == 0) continue;
                columnX[c] = x;
                x += inColumn.Max(Width) + ColumnGap;
            }

            // ---- Y: place each column from the goals leftwards, level with what it feeds ---------
            var positions = new Dictionary<GoapNode, Vector2>();

            for (int c = 0; c <= maxColumn; c++)
            {
                var inColumn = nodes.Where(n => column[n] == c).ToList();
                if (inColumn.Count == 0) continue;

                var desired = new Dictionary<GoapNode, float>();
                foreach (var n in inColumn)
                {
                    var targets = n.Category == GoapNodeCategory.Strategy ? strategyTargets[n] : flowSucc[n];
                    var placed = targets.Where(positions.ContainsKey).ToList();
                    if (placed.Count == 0) continue;

                    float centre = placed.Average(t => positions[t].y + Height(t) / 2f);
                    // A strategy plugs into the action's lower port, so it goes below the
                    // precondition beliefs that want the same row.
                    float bias = n.Category == GoapNodeCategory.Strategy ? 0.5f : 0f;
                    desired[n] = centre - Height(n) / 2f + bias;
                }

                var ordered = inColumn
                    .OrderBy(n => desired.ContainsKey(n) ? 0 : 1)
                    .ThenBy(n => desired.TryGetValue(n, out float d) ? d : 0f)
                    .ThenByDescending(GoalPriority)
                    .ThenBy(n => n.title)
                    .ToList();

                float cursor = 0;
                foreach (var n in ordered)
                {
                    float y = desired.TryGetValue(n, out float d) ? Mathf.Max(d, cursor) : cursor;
                    positions[n] = new Vector2(columnX[c], y);
                    cursor = y + Height(n) + RowGap;
                }
            }

            return positions;
        }

        public static bool HasValidSize(GoapNode n)
        {
            var r = n.layout;
            return !float.IsNaN(r.width) && !float.IsNaN(r.height) && r.width > 0 && r.height > 0;
        }

        static float Width(GoapNode n) => HasValidSize(n) ? n.layout.width : FallbackWidth;
        static float Height(GoapNode n) => HasValidSize(n) ? n.layout.height : FallbackHeight;

        static float GoalPriority(GoapNode n) =>
            n.Asset is GoalDefinition g ? g.Priority : 0f;
    }
}
