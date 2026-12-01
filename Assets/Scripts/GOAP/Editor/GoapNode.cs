using System;
using GoapSystem.Data;
using UnityEditor.Experimental.GraphView;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoapSystem
{
    public enum GoapNodeCategory { Belief, Action, Goal, Strategy }

    // Which "role" a port plays. Compatibility between two ports is decided by GoapGraphView
    // from a small allowed-pairs table over these roles (see GoapGraphView.AllowedPairs) rather
    // than by raw C# type, so a Belief's port can never be mistakenly wired straight to another
    // Belief's port, an Action to another Action, etc.
    public enum GoapPortRole
    {
        BeliefValue,
        ActionPrecondition,
        ActionEffect,
        ActionStrategySlot,
        GoalDesiredEffect,
        StrategyOutput,
    }

    // One GraphView node wrapping a single GoapSystem.Data asset (a Belief/Action/Goal/Strategy
    // definition). Builds whichever ports make sense for that asset's category, tints the node to
    // match the category's color from the GOAP presentation deck (GOAP_Presentation.pdf) — beliefs
    // = lavender, actions = blue, goals = green, strategies = amber — and marks combat-only assets
    // with a red border, matching that deck's "Combat-only (canFight)" legend.
    public class GoapNode : Node
    {
        public ScriptableObject Asset { get; }
        public GoapNodeCategory Category { get; }

        public Port BeliefIn { get; private set; }
        public Port BeliefOut { get; private set; }
        public Port Preconditions { get; private set; }
        public Port Effects { get; private set; }
        public Port StrategySlot { get; private set; }
        public Port DesiredEffects { get; private set; }
        public Port StrategyOut { get; private set; }

        public event Action<GoapNode> Selected;
        public event Action<GoapNode> Deselected;

        static readonly Color BeliefColor = new Color(0.55f, 0.42f, 0.80f);
        static readonly Color ActionColor = new Color(0.30f, 0.52f, 0.88f);
        static readonly Color GoalColor = new Color(0.27f, 0.66f, 0.42f);
        static readonly Color StrategyColor = new Color(0.85f, 0.62f, 0.20f);
        static readonly Color CombatColor = new Color(0.80f, 0.28f, 0.28f);

        public GoapNode(ScriptableObject asset)
        {
            Asset = asset;
            Category = CategoryOf(asset);

            title = DisplayName(asset, Category);

            BuildPorts();
            BuildSubtitle();
            ApplyColor();

            RefreshExpandedState();
            RefreshPorts();
        }

        public static GoapNodeCategory CategoryOf(ScriptableObject asset)
        {
            if (asset is BeliefDefinition) return GoapNodeCategory.Belief;
            if (asset is ActionDefinition) return GoapNodeCategory.Action;
            if (asset is GoalDefinition) return GoapNodeCategory.Goal;
            if (asset is StrategyDefinition) return GoapNodeCategory.Strategy;
            throw new ArgumentException($"Unsupported GOAP data asset type: {asset.GetType()}");
        }

        public static string DisplayName(ScriptableObject asset, GoapNodeCategory category)
        {
            switch (category)
            {
                case GoapNodeCategory.Belief: return ((BeliefDefinition)asset).BeliefName;
                case GoapNodeCategory.Action: return ((ActionDefinition)asset).ActionName;
                case GoapNodeCategory.Goal: return ((GoalDefinition)asset).GoalName;
                default: return asset.name;
            }
        }

        static Port MakePort(Direction direction, Port.Capacity capacity, GoapPortRole role, string label)
        {
            var port = Port.Create<Edge>(Orientation.Horizontal, direction, capacity, typeof(bool));
            port.portName = label;
            port.userData = role;
            return port;
        }

        void BuildPorts()
        {
            switch (Category)
            {
                case GoapNodeCategory.Belief:
                    BeliefIn = MakePort(Direction.Input, Port.Capacity.Multi, GoapPortRole.BeliefValue, "");
                    BeliefIn.portColor = BeliefColor;
                    inputContainer.Add(BeliefIn);

                    BeliefOut = MakePort(Direction.Output, Port.Capacity.Multi, GoapPortRole.BeliefValue, "");
                    BeliefOut.portColor = BeliefColor;
                    outputContainer.Add(BeliefOut);
                    break;

                case GoapNodeCategory.Action:
                    Preconditions = MakePort(Direction.Input, Port.Capacity.Multi, GoapPortRole.ActionPrecondition, "○ Preconditions");
                    Preconditions.portColor = BeliefColor;
                    inputContainer.Add(Preconditions);

                    StrategySlot = MakePort(Direction.Input, Port.Capacity.Single, GoapPortRole.ActionStrategySlot, "Strategy");
                    StrategySlot.portColor = StrategyColor;
                    inputContainer.Add(StrategySlot);

                    Effects = MakePort(Direction.Output, Port.Capacity.Multi, GoapPortRole.ActionEffect, "● Effects");
                    Effects.portColor = BeliefColor;
                    outputContainer.Add(Effects);
                    break;

                case GoapNodeCategory.Goal:
                    DesiredEffects = MakePort(Direction.Input, Port.Capacity.Multi, GoapPortRole.GoalDesiredEffect, "● Desired Effects");
                    DesiredEffects.portColor = BeliefColor;
                    inputContainer.Add(DesiredEffects);
                    break;

                case GoapNodeCategory.Strategy:
                    StrategyOut = MakePort(Direction.Output, Port.Capacity.Multi, GoapPortRole.StrategyOutput, "Strategy");
                    StrategyOut.portColor = StrategyColor;
                    outputContainer.Add(StrategyOut);
                    break;
            }
        }

        void BuildSubtitle()
        {
            string info;
            switch (Category)
            {
                case GoapNodeCategory.Action:
                    var a = (ActionDefinition)Asset;
                    info = $"Cost {a.Cost}" + (a.CombatOnly ? "  •  combat only" : "");
                    break;
                case GoapNodeCategory.Goal:
                    var g = (GoalDefinition)Asset;
                    info = $"Priority {g.Priority}" + (g.CombatOnly ? "  •  combat only" : "");
                    break;
                case GoapNodeCategory.Belief:
                    var b = (BeliefDefinition)Asset;
                    string kind = Asset.GetType().Name.Replace("BeliefDefinition", "");
                    info = b.CombatOnly ? $"{kind}  •  combat only" : kind;
                    break;
                case GoapNodeCategory.Strategy:
                    info = Asset.GetType().Name.Replace("StrategyDefinition", "");
                    break;
                default:
                    info = "";
                    break;
            }

            if (string.IsNullOrEmpty(info)) return;

            var label = new Label(info);
            label.style.fontSize = 10;
            label.style.color = new Color(1, 1, 1, 0.75f);
            label.style.marginLeft = 6;
            label.style.marginBottom = 4;
            titleContainer.Add(label);
        }

        void ApplyColor()
        {
            bool combatOnly;
            switch (Category)
            {
                case GoapNodeCategory.Belief: combatOnly = ((BeliefDefinition)Asset).CombatOnly; break;
                case GoapNodeCategory.Action: combatOnly = ((ActionDefinition)Asset).CombatOnly; break;
                case GoapNodeCategory.Goal: combatOnly = ((GoalDefinition)Asset).CombatOnly; break;
                default: combatOnly = false; break;
            }

            Color baseColor;
            switch (Category)
            {
                case GoapNodeCategory.Belief: baseColor = BeliefColor; break;
                case GoapNodeCategory.Action: baseColor = ActionColor; break;
                case GoapNodeCategory.Goal: baseColor = GoalColor; break;
                case GoapNodeCategory.Strategy: baseColor = StrategyColor; break;
                default: baseColor = Color.gray; break;
            }

            titleContainer.style.backgroundColor = baseColor;

            if (combatOnly)
            {
                style.borderTopColor = CombatColor;
                style.borderBottomColor = CombatColor;
                style.borderLeftColor = CombatColor;
                style.borderRightColor = CombatColor;
                style.borderTopWidth = 2;
                style.borderBottomWidth = 2;
                style.borderLeftWidth = 2;
                style.borderRightWidth = 2;
            }
        }

        public void RefreshTitleAndSubtitle()
        {
            title = DisplayName(Asset, Category);
        }

        public override void OnSelected()
        {
            base.OnSelected();
            Selected?.Invoke(this);
        }

        public override void OnUnselected()
        {
            base.OnUnselected();
            Deselected?.Invoke(this);
        }
    }
}
